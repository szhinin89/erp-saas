using System.Reflection;
using System.Text.Json;
using ERP.Application.Common;
using ERP.Application.Modules.Integration;
using ERP.Application.Modules.Integration.Catalog;
using ERP.Domain.Kernel;
using ERP.Domain.Kernel.Capabilities;
using ERP.Domain.Kernel.Permissions;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.Application.Tests.Integration;

/// <summary>
/// ZH-PLATFORM-F1 — contrato v1 del catálogo funcional: versión, fingerprint y orden deterministas,
/// trazabilidad a <see cref="KernelRegistry"/>, permisos compartidos, separación de procesos
/// internos y ausencia de acceso a datos o de restricciones comerciales activas.
/// </summary>
public sealed class IntegrationCatalogTests
{
    private const string UnknownPermission = "no.capability.permission";

    // Operaciones con la forma real (método, ruta, Controller.Action, permisos perm:*) de los
    // endpoints del ERP; cubren cada caso de resolución funcional (OBS-01).
    private static readonly IntegrationOperationDescriptor[] Operations =
    [
        new("POST", "api/v1/supplier-payments", "SupplierPayments.Register", [SupplierPaymentsPermissions.Create]),
        new("GET", "api/v1/finance/supplier-credits", "SupplierCredit.GetList", [FinancePermissions.View]),
        new("GET", "api/v1/finance/customer-advances", "CustomerAdvance.GetList", [FinancePermissions.View]),
        new("POST", "api/v1/finance/customer-advances/{id:guid}/applications", "CustomerAdvance.Apply", [FinancePermissions.CustomerAdvancesApply]),
        new("PUT", "api/v1/pricing/{id:guid}", "Pricing.Update", [PricingPermissions.Update]),
        new("POST", "api/v1/finance/collections", "FinancePayments.RegisterCollection", [FinancePermissions.Create]),
        new("GET", "api/v1/master/business-partners", "BusinessPartners.GetAll", [MasterDataPermissions.BusinessPartnersView]),
        new("GET", "api/v1/purchases", "Purchases.GetList", [PurchasePermissions.View]),
        new("GET", "api/v1/purchases/report", "Purchases.GetSupplierReport", [PurchasePermissions.View]),
        new("POST", "api/v1/sales/orders/{id:guid}/invoice", "SalesOrders.Invoice", [SalesPermissions.Create, SalesOrderPermissions.Invoice]),
        new("GET", "api/v1/unmapped", "Demo.Get", [UnknownPermission]),
    ];

    private static IReadOnlyList<IntegrationOperationDescriptor> RealPermissionOperations =>
        Operations.Where(o => !o.PermissionKeys.Contains(UnknownPermission)).ToList();

    private static IntegrationCatalogDto Build(IReadOnlyList<IntegrationOperationDescriptor>? operations = null) =>
        IntegrationCatalogBuilder.Build(
            KernelRegistry.Modules,
            KernelRegistry.Navigation,
            KernelRegistry.Capabilities,
            operations ?? Operations
        );

    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private static string Json(IntegrationCatalogDto catalog) => JsonSerializer.Serialize(catalog, WebJson);

    [Fact]
    public void Contract_is_versioned_and_carries_a_content_fingerprint()
    {
        var catalog = Build();

        catalog.ContractVersion.Should().Be("1.0");
        catalog.Fingerprint.Should().MatchRegex("^sha256:[0-9a-f]{64}$");
        IntegrationCatalogBuilder.ComputeFingerprint(catalog).Should().Be(catalog.Fingerprint);
    }

    [Fact]
    public void Same_input_in_any_order_produces_identical_json_and_fingerprint()
    {
        var first = Build();
        var shuffled = IntegrationCatalogBuilder.Build(
            KernelRegistry.Modules.Reverse().ToList(),
            KernelRegistry.Navigation.Reverse().ToList(),
            KernelRegistry.Capabilities.Reverse().ToList(),
            Operations.Reverse().Append(Operations[0]).ToList()
        );

        Json(shuffled).Should().Be(Json(first));
        shuffled.Fingerprint.Should().Be(first.Fingerprint);
        first.Capabilities.Select(c => c.Key).Should().BeInAscendingOrder(StringComparer.Ordinal);
        first.Permissions.Select(p => p.Key).Should().BeInAscendingOrder(StringComparer.Ordinal);
        first.Operations.Select(o => o.Route).Should().BeInAscendingOrder(StringComparer.Ordinal);
    }

    [Fact]
    public void Fingerprint_changes_when_the_content_changes()
    {
        var baseline = Build();
        var changed = Build([.. Operations, new("DELETE", "api/v1/extra", "Demo.Delete", [PricingPermissions.Delete])]);

        changed.Fingerprint.Should().NotBe(baseline.Fingerprint);
    }

    [Fact]
    public void Catalog_covers_and_traces_the_whole_registry()
    {
        var catalog = Build(RealPermissionOperations);

        catalog.Modules.Should().HaveCount(KernelRegistry.Modules.Count);
        catalog.Categories.Should().HaveCount(32);
        catalog.Screens.Should().HaveCount(65);
        catalog.Capabilities.Select(c => c.Key)
            .Should()
            .BeEquivalentTo(KernelRegistry.Capabilities.Select(c => c.Key));
        // Publica exactamente los permisos asignables en pantallas más los de operación declarados,
        // todos existentes en el registro.
        catalog.Permissions.Select(p => p.Key)
            .Should()
            .BeSubsetOf(KernelRegistry.Permissions)
            .And.Contain(KernelRegistry.AssignablePermissionKeys);

        var navigation = KernelRegistry.Navigation.ToDictionary(n => n.Id);
        foreach (var screen in catalog.Screens)
        {
            var source = navigation[screen.Id];
            screen.Route.Should().Be(source.RoutePath);
            screen.AccessPermission.Should().Be(source.PermissionKey);
            screen.Capability.Should().Be(source.FeatureKey);
            screen.Label.Should().NotBeNullOrWhiteSpace();
        }

        var payments = catalog.Capabilities.Single(c => c.Key == ErpCapabilities.SuppliersPayments);
        payments.Kind.Should().Be("commercial");
        payments.Permissions.Should().BeEquivalentTo(
            SupplierPaymentsPermissions.View,
            SupplierPaymentsPermissions.Create,
            SupplierPaymentsPermissions.Reverse
        );
        payments.Requires.Should().Contain(ErpCapabilities.AccountingBaseConfiguration);
        payments.Conditional.Should().BeEquivalentTo(ErpCapabilities.TreasuryCash, ErpCapabilities.TreasuryBanks);

        catalog.Capabilities.Single(c => c.Key == ErpCapabilities.ProductsPricing)
            .Permissions.Should()
            .Contain([PricingPermissions.Create, PricingPermissions.Update, PricingPermissions.Delete]);
    }

    [Fact]
    public void Shared_permissions_are_explicit_and_do_not_merge_capabilities()
    {
        var catalog = Build();
        var permissions = catalog.Permissions.ToDictionary(p => p.Key);

        var finance = permissions[FinancePermissions.View];
        finance.SharedAcrossCapabilities.Should().BeTrue();
        finance.Capabilities.Should().Equal(ErpCapabilities.CustomersAdvances, ErpCapabilities.SuppliersCredits);
        finance.Screens.Should().HaveCount(2);

        permissions[MasterDataPermissions.BusinessPartnersView]
            .Capabilities.Should()
            .Equal(ErpCapabilities.CustomersManagement, ErpCapabilities.SuppliersManagement);

        var create = permissions[SupplierPaymentsPermissions.Create];
        create.SharedAcrossCapabilities.Should().BeFalse();
        create.Capabilities.Should().Equal(ErpCapabilities.SuppliersPayments);

        // Constantes del registro sin uso (ni pantalla, ni capacidad, ni endpoint) no se publican.
        permissions.Should().NotContainKey(FinancePermissions.Delete);
        permissions.Should().NotContainKey(InitialProfileBundles.BillerName);
    }

    [Fact]
    public void Shared_permission_operations_resolve_their_functional_capability_only_with_declared_evidence()
    {
        var operations = Build().Operations.ToDictionary(o => o.Id);

        // finance.view es compartido: la capacidad funcional la acredita el controlador declarado y la
        // otra capacidad queda solo como relacionada.
        var supplierCredits = operations["GET /api/v1/finance/supplier-credits"];
        supplierCredits.FunctionalCapability.Should().Be(ErpCapabilities.SuppliersCredits);
        supplierCredits.FunctionalBasis.Should().Be("declaredHandler");
        supplierCredits.RelatedCapabilities.Should().Equal(ErpCapabilities.CustomersAdvances);
        supplierCredits.Resolution.Should().Be("resolved");

        var customerAdvances = operations["GET /api/v1/finance/customer-advances"];
        customerAdvances.FunctionalCapability.Should().Be(ErpCapabilities.CustomersAdvances);
        customerAdvances.FunctionalBasis.Should().Be("declaredHandler");
        customerAdvances.RelatedCapabilities.Should().Equal(ErpCapabilities.SuppliersCredits);

        // La acción declarada prevalece sobre su controlador.
        operations["GET /api/v1/purchases/report"].FunctionalCapability.Should().Be(ErpCapabilities.PurchasesReports);
        operations["GET /api/v1/purchases"].FunctionalCapability.Should().Be(ErpCapabilities.PurchasesInvoices);
        operations["GET /api/v1/purchases"].RelatedCapabilities.Should().Equal(ErpCapabilities.PurchasesReports);

        // Permisos múltiples: la capacidad del permiso adicional queda relacionada, no funcional.
        var invoiceOrder = operations["POST /api/v1/sales/orders/{id:guid}/invoice"];
        invoiceOrder.FunctionalCapability.Should().Be(ErpCapabilities.SalesOrders);
        invoiceOrder.RelatedCapabilities.Should().Equal(ErpCapabilities.SalesInvoicing);
    }

    [Fact]
    public void Exclusive_permissions_resolve_and_unaccredited_or_unknown_relations_are_not_presented_as_functional()
    {
        var operations = Build().Operations.ToDictionary(o => o.Id);

        foreach (
            var (id, capability) in new[]
            {
                ("POST /api/v1/supplier-payments", ErpCapabilities.SuppliersPayments),
                ("POST /api/v1/finance/collections", ErpCapabilities.CustomersReceivables),
                ("PUT /api/v1/pricing/{id:guid}", ErpCapabilities.ProductsPricing),
            }
        )
        {
            operations[id].FunctionalCapability.Should().Be(capability, id);
            operations[id].FunctionalBasis.Should().Be("exclusivePermission", id);
            operations[id].RelatedCapabilities.Should().BeEmpty(id);
        }

        // Permiso exclusivo y acción declarada concordantes: prevalece la evidencia declarada.
        var apply = operations["POST /api/v1/finance/customer-advances/{id:guid}/applications"];
        apply.FunctionalCapability.Should().Be(ErpCapabilities.CustomersAdvances);
        apply.FunctionalBasis.Should().Be("declaredHandler");
        apply.RelatedCapabilities.Should().BeEmpty();

        // Maestro de socios compartido sin acreditación: ninguna capacidad funcional.
        var partners = operations["GET /api/v1/master/business-partners"];
        partners.Resolution.Should().Be("ambiguous");
        partners.FunctionalCapability.Should().BeNull();
        partners.FunctionalBasis.Should().BeNull();
        partners.RelatedCapabilities.Should().Equal(ErpCapabilities.CustomersManagement, ErpCapabilities.SuppliersManagement);

        var unknown = operations["GET /api/v1/unmapped"];
        unknown.Resolution.Should().Be("unresolved");
        unknown.FunctionalCapability.Should().BeNull();
        unknown.RelatedCapabilities.Should().BeEmpty();

        // Invariantes: la funcional nunca se repite como relacionada y la base existe si y solo si hay funcional.
        foreach (var op in operations.Values)
        {
            op.RelatedCapabilities.Should().NotContain(op.FunctionalCapability ?? string.Empty);
            (op.FunctionalBasis is null).Should().Be(op.FunctionalCapability is null, op.Id);
        }

        operations.Should().HaveCount(Operations.Length, "las operaciones duplicadas se consolidan por método y ruta");
    }

    [Fact]
    public void A_declared_handler_never_overrides_the_permissions_of_the_operation()
    {
        // SupplierCredit está declarado para suppliers.credits, pero esta operación solo exige un permiso
        // exclusivo de suppliers.payments: la declaración no aplica porque no es candidata.
        var op = Build([new("POST", "api/v1/finance/supplier-credits/x", "SupplierCredit.Demo", [SupplierPaymentsPermissions.Create])])
            .Operations.Single();

        op.FunctionalCapability.Should().Be(ErpCapabilities.SuppliersPayments);
        op.FunctionalBasis.Should().Be("exclusivePermission");
    }

    [Fact]
    public void Internal_processes_are_separated_from_commercial_capabilities()
    {
        var catalog = Build();
        var internals = catalog.Capabilities.Where(c => c.Kind == "internalProcess").ToList();

        internals.Should().HaveCount(8);
        internals.Should().OnlyContain(c => c.Screens.Count == 0 && c.Permissions.Count == 0);
        catalog.Capabilities.Select(c => c.Kind)
            .Distinct()
            .Should()
            .BeEquivalentTo("commercial", "operationalDependency", "internalProcess");
        catalog.Screens.Where(s => s.RequiresExternalEntitlement)
            .Should()
            .OnlyContain(s => catalog.Capabilities.Single(c => c.Key == s.Capability).Kind == "commercial");
        catalog.Capabilities.Single(c => c.Key == ErpCapabilities.SalesInvoicing)
            .Requires.Should()
            .Contain([ErpCapabilities.AccountingAutomaticPosting, ErpCapabilities.SriElectronicIssuance, ErpCapabilities.InventoryStockMovements]);
    }

    [Fact]
    public void Internal_process_evidence_types_exist_in_the_ERP_code()
    {
        var typeNames = new[] { typeof(KernelRegistry).Assembly, typeof(IntegrationCatalogBuilder).Assembly }
            .SelectMany(a => a.GetTypes())
            .Select(t => t.Name.Split('`')[0]) // IAuditWriter`1 → IAuditWriter
            .ToHashSet(StringComparer.Ordinal);

        foreach (var capability in KernelRegistry.Capabilities.Where(c => c.Kind == CapabilityKind.InternalProcess))
        {
            foreach (var evidence in capability.EvidenceTypes)
                typeNames.Should().Contain(evidence, $"{capability.Key} declara la evidencia {evidence}");
        }
    }

    [Fact]
    public void Contract_exposes_no_tenant_company_or_user_data()
    {
        var json = Json(Build());

        foreach (var forbidden in new[] { "\"tenantId\"", "\"companyId\"", "\"userId\"", "\"branchId\"" })
            json.Should().NotContain(forbidden);
    }

    [Fact]
    public async Task Handler_is_read_only_system_scoped_and_matches_the_builder()
    {
        typeof(GetIntegrationCatalogQuery).Should().Implement<IPlatformScopedRequest>();
        typeof(ICompanyScopedRequest).IsAssignableFrom(typeof(GetIntegrationCatalogQuery)).Should().BeFalse();
        typeof(ITenantScopedRequest).IsAssignableFrom(typeof(GetIntegrationCatalogQuery)).Should().BeFalse();

        // Única dependencia: el puerto de operaciones (sin repositorios, DbContext ni clientes externos).
        typeof(GetIntegrationCatalogQueryHandler)
            .GetConstructors()
            .Single()
            .GetParameters()
            .Select(p => p.ParameterType)
            .Should()
            .Equal(typeof(IIntegrationOperationSource));

        var handler = new GetIntegrationCatalogQueryHandler(new FixedOperationSource(Operations));
        var result = await handler.Handle(new GetIntegrationCatalogQuery(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value?.Fingerprint.Should().Be(Build().Fingerprint);
    }

    [Fact]
    public async Task Commercial_metadata_activates_no_restriction_and_needs_no_Platform()
    {
        var services = new ServiceCollection();
        services.AddApplication();

        services
            .Single(d => d.ServiceType == typeof(IExternalEntitlementService))
            .ImplementationType.Should()
            .Be<NoOpExternalEntitlementService>();

        var noOp = new NoOpExternalEntitlementService();
        foreach (var capability in KernelRegistry.Capabilities)
            (await noOp.IsFeatureEnabledAsync(Guid.NewGuid(), capability.Key)).Should().BeTrue();

        // Sin operaciones disponibles (p. ej. host sin MVC) el catálogo sigue construyéndose.
        Build([]).Screens.Should().HaveCount(65);
    }

    private sealed class FixedOperationSource(IReadOnlyList<IntegrationOperationDescriptor> operations)
        : IIntegrationOperationSource
    {
        public IReadOnlyList<IntegrationOperationDescriptor> GetOperations() => operations;
    }
}
