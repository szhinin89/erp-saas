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
        new("GET", "api/v1/master/business-partners", "BusinessPartners.Search", [MasterDataPermissions.BusinessPartnersView]),
        new("PATCH", "api/v1/master/business-partners/{bpId:guid}/roles/{roleId:guid}/customer-config", "BusinessPartnerRoles.UpdateCustomerConfig", [MasterDataPermissions.BusinessPartnersUpdate]),
        new("PATCH", "api/v1/master/business-partners/{bpId:guid}/roles/{roleId:guid}/supplier-config", "BusinessPartnerRoles.UpdateSupplierConfig", [MasterDataPermissions.BusinessPartnersUpdate]),
        new("GET", "api/v1/accounting/accounts", "Accounting.GetAccounts", [AccountingPermissions.View]),
        new("GET", "api/v1/accounting/accounting-periods", "Accounting.GetAccountingPeriods", [AccountingPermissions.View]),
        new("GET", "api/v1/accounting/journal-entries", "Accounting.GetJournalEntries", [AccountingPermissions.View]),
        new("GET", "api/v1/accounting/journal-entries/by-source/{sourceModule}/{sourceDocumentId:guid}", "Accounting.GetJournalEntriesBySource", [AccountingPermissions.View]),
        new("GET", "api/v1/pricing/customers/{customerId:guid}/price-list-context", "Pricing.GetCustomerPriceListContext", [SalesPermissions.View]),
        new("GET", "api/v1/sales/orders/by-invoice/{invoiceId:guid}", "SalesOrders.GetByInvoice", [SalesPermissions.View]),
        new("GET", "api/v1/purchases", "Purchases.GetList", [PurchasePermissions.View]),
        new("GET", "api/v1/purchases/report", "Purchases.GetSupplierReport", [PurchasePermissions.View]),
        new("POST", "api/v1/sales/orders/{id:guid}/invoice", "SalesOrders.Invoice", [SalesPermissions.Create, SalesOrderPermissions.Invoice]),
        new("GET", "api/v1/unmapped", "Demo.Get", [UnknownPermission]),
    ];

    private static IReadOnlyList<IntegrationOperationDescriptor> RealPermissionOperations =>
        Operations.Where(o => !o.PermissionKeys.Contains(UnknownPermission)).ToList();

    /// <summary>Pantallas autorizadas del registro (con permiso de acceso): única fuente del recuento.</summary>
    private static IReadOnlyList<Guid> RegistryScreenIds =>
        KernelRegistry.Navigation.Where(n => n.PermissionKey is not null).Select(n => n.Id).ToList();

    /// <summary>El catálogo publica exactamente las pantallas autorizadas del registro, sin duplicados.</summary>
    private static void ShouldReconcileWithRegistryScreens(IReadOnlyList<IntegrationCatalogScreenDto> screens)
    {
        RegistryScreenIds.Should().OnlyHaveUniqueItems();
        screens.Select(s => s.Id).Should().OnlyHaveUniqueItems().And.BeEquivalentTo(RegistryScreenIds);
    }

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
        ShouldReconcileWithRegistryScreens(catalog.Screens);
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

    private static Dictionary<string, IntegrationCatalogOperationDto> OperationsById() =>
        Build().Operations.ToDictionary(o => o.Id);

    private static void ShouldBe(
        IntegrationCatalogOperationDto op,
        string resolution,
        string? functional,
        string[] shared,
        string[] related
    )
    {
        op.Resolution.Should().Be(resolution, op.Id);
        op.FunctionalCapability.Should().Be(functional, op.Id);
        op.SharedCapabilities.Should().Equal(shared, op.Id);
        op.RelatedCapabilities.Should().Equal(related, op.Id);
    }

    [Fact]
    public void Shared_permission_operations_are_accredited_only_with_declared_evidence()
    {
        var ops = OperationsById();

        // finance.view compartido: cada controlador acredita su capacidad; la otra queda relacionada.
        ShouldBe(ops["GET /api/v1/finance/supplier-credits"], "accredited", ErpCapabilities.SuppliersCredits, [], [ErpCapabilities.CustomersAdvances]);
        ShouldBe(ops["GET /api/v1/finance/customer-advances"], "accredited", ErpCapabilities.CustomersAdvances, [], [ErpCapabilities.SuppliersCredits]);

        // La acción declarada prevalece sobre el controlador; permisos múltiples dejan la otra relacionada.
        ShouldBe(ops["GET /api/v1/purchases/report"], "accredited", ErpCapabilities.PurchasesReports, [], [ErpCapabilities.PurchasesInvoices]);
        ShouldBe(ops["GET /api/v1/purchases"], "accredited", ErpCapabilities.PurchasesInvoices, [], [ErpCapabilities.PurchasesReports]);
        ShouldBe(ops["POST /api/v1/sales/orders/{id:guid}/invoice"], "accredited", ErpCapabilities.SalesOrders, [], [ErpCapabilities.SalesInvoicing]);

        // Contabilidad: lecturas de configuración y de asientos acreditadas por su pantalla real.
        ShouldBe(ops["GET /api/v1/accounting/accounting-periods"], "accredited", ErpCapabilities.AccountingBaseConfiguration, [],
            [ErpCapabilities.AccountingChartOfAccounts, ErpCapabilities.AccountingJournal, ErpCapabilities.AccountingReports]);
        ops["GET /api/v1/accounting/journal-entries"].FunctionalCapability.Should().Be(ErpCapabilities.AccountingJournal);

        // Ventas: contexto de lista de precios y origen de la factura pertenecen a la facturación.
        ShouldBe(ops["GET /api/v1/pricing/customers/{customerId:guid}/price-list-context"], "accredited", ErpCapabilities.SalesInvoicing, [],
            [ErpCapabilities.CustomersReceivables, ErpCapabilities.SalesReports]);
        ShouldBe(ops["GET /api/v1/sales/orders/by-invoice/{invoiceId:guid}"], "accredited", ErpCapabilities.SalesInvoicing, [],
            [ErpCapabilities.CustomersReceivables, ErpCapabilities.SalesReports]);
    }

    [Fact]
    public void Genuinely_shared_operations_are_distinguished_from_unknown_ones()
    {
        var ops = OperationsById();
        var partners = new[] { ErpCapabilities.CustomersManagement, ErpCapabilities.SuppliersManagement };

        // Maestro único: compartido, sin asignarlo a Clientes ni a Proveedores.
        ShouldBe(ops["GET /api/v1/master/business-partners"], "shared", null, partners, []);
        // Configuración específica de rol: acreditada a su capacidad.
        ShouldBe(ops["PATCH /api/v1/master/business-partners/{bpId:guid}/roles/{roleId:guid}/customer-config"],
            "accredited", ErpCapabilities.CustomersManagement, [], [ErpCapabilities.SuppliersManagement]);
        ShouldBe(ops["PATCH /api/v1/master/business-partners/{bpId:guid}/roles/{roleId:guid}/supplier-config"],
            "accredited", ErpCapabilities.SuppliersManagement, [], [ErpCapabilities.CustomersManagement]);
        // Consulta de cuentas: compartida por las capacidades contables que la usan.
        ShouldBe(ops["GET /api/v1/accounting/accounts"], "shared", null,
            [ErpCapabilities.AccountingBaseConfiguration, ErpCapabilities.AccountingChartOfAccounts, ErpCapabilities.AccountingJournal, ErpCapabilities.AccountingReports], []);

        // ZH-PLATFORM-F3: la consulta de asientos por documento de origen tiene evidencia real (mismo caso
        // de uso y DTO que la lista acreditada del diario; sin pantalla consumidora): acreditada al diario.
        ShouldBe(ops["GET /api/v1/accounting/journal-entries/by-source/{sourceModule}/{sourceDocumentId:guid}"], "accredited", ErpCapabilities.AccountingJournal, [],
            [ErpCapabilities.AccountingBaseConfiguration, ErpCapabilities.AccountingChartOfAccounts, ErpCapabilities.AccountingReports]);
        // Sin evidencia ni permisos: sin resolver (la ambigüedad se sigue probando con datos sintéticos).
        ShouldBe(ops["GET /api/v1/unmapped"], "unresolved", null, [], []);
    }

    [Fact]
    public void Exclusive_permissions_are_reported_as_inferred_not_accredited()
    {
        var ops = OperationsById();

        foreach (
            var (id, capability) in new[]
            {
                ("POST /api/v1/supplier-payments", ErpCapabilities.SuppliersPayments),
                ("POST /api/v1/finance/collections", ErpCapabilities.CustomersReceivables),
                ("PUT /api/v1/pricing/{id:guid}", ErpCapabilities.ProductsPricing),
            }
        )
            ShouldBe(ops[id], "inferred", capability, [], []);

        // Permiso exclusivo y evidencia declarada concordantes: acreditada.
        ShouldBe(ops["POST /api/v1/finance/customer-advances/{id:guid}/applications"], "accredited", ErpCapabilities.CustomersAdvances, [], []);

        foreach (var op in ops.Values)
        {
            op.RelatedCapabilities.Should().NotContain(op.FunctionalCapability ?? string.Empty, op.Id);
            op.RelatedCapabilities.Should().NotIntersectWith(op.SharedCapabilities, op.Id);
            (op.FunctionalCapability is null).Should().Be(op.Resolution is "shared" or "ambiguous" or "unresolved", op.Id);
        }

        ops.Should().HaveCount(Operations.Length, "las operaciones duplicadas se consolidan por método y ruta");
    }

    [Fact]
    public void A_declared_handler_never_overrides_the_permissions_of_the_operation()
    {
        // SupplierCredit está declarado para suppliers.credits, pero esta operación solo exige un permiso
        // exclusivo de suppliers.payments: la declaración no aplica y la relación queda inferida.
        var op = Build([new("POST", "api/v1/finance/supplier-credits/x", "SupplierCredit.Demo", [SupplierPaymentsPermissions.Create])])
            .Operations.Single();

        ShouldBe(op, "inferred", ErpCapabilities.SuppliersPayments, [], []);
    }

    [Fact]
    public void A_shared_declaration_never_becomes_an_accredited_exclusive_relation()
    {
        // Accounting.GetAccounts es compartida (4 capacidades contables). Con un permiso que solo expone
        // el plan de cuentas queda una única propietaria candidata: la relación es inferida, no acreditada.
        var single = Build([new("GET", "api/v1/accounting/accounts", "Accounting.GetAccounts", [AccountingPermissions.Create])])
            .Operations.Single();
        ShouldBe(single, "inferred", ErpCapabilities.AccountingChartOfAccounts, [], []);

        // Una propietaria candidata junto a candidatas ajenas: ambigua, nunca acreditada.
        var mixed = Build([new("GET", "api/v1/accounting/accounts", "Accounting.GetAccounts", [AccountingPermissions.Create, FinancePermissions.Create])])
            .Operations.Single();
        ShouldBe(mixed, "ambiguous", null, [], [ErpCapabilities.AccountingChartOfAccounts, ErpCapabilities.CustomersReceivables]);
    }

    [Fact]
    public void A_shared_action_keeps_precedence_over_an_exclusive_controller_declaration()
    {
        // Controlador declarado propio de anticipos y su acción, compartida con saldos de proveedores.
        var capabilities = KernelRegistry
            .Capabilities.Select(c => c.Key switch
            {
                ErpCapabilities.CustomersAdvances => c with
                {
                    Handlers = [.. c.Handlers, "DemoFinance"],
                    SharedHandlers = ["DemoFinance.Lookup"],
                },
                ErpCapabilities.SuppliersCredits => c with { SharedHandlers = ["DemoFinance.Lookup"] },
                _ => c,
            })
            .ToList();
        IntegrationCatalogOperationDto Resolve(string permission) =>
            IntegrationCatalogBuilder
                .Build(KernelRegistry.Modules, KernelRegistry.Navigation, capabilities,
                    [new("GET", "api/v1/demo-finance/lookup", "DemoFinance.Lookup", [permission])])
                .Operations.Single();

        // Ambas propietarias candidatas: compartida.
        ShouldBe(Resolve(FinancePermissions.View), "shared", null,
            [ErpCapabilities.CustomersAdvances, ErpCapabilities.SuppliersCredits], []);
        // Una sola propietaria candidata: la acción compartida prevalece y no deja que el controlador
        // la acredite; la relación queda inferida por el permiso exclusivo.
        ShouldBe(Resolve(FinancePermissions.CustomerAdvancesApply), "inferred", ErpCapabilities.CustomersAdvances, [], []);
    }

    // ── Representación de planes personalizados (solo catálogo; no es un motor de planes ni F3) ──

    private static HashSet<string> RequiredClosure(IntegrationCatalogDto catalog, params string[] selection)
    {
        var byKey = catalog.Capabilities.ToDictionary(c => c.Key);
        var closure = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>(selection);
        while (pending.Count > 0)
        {
            var key = pending.Pop();
            if (closure.Add(key))
                foreach (var dep in byKey[key].Requires)
                    pending.Push(dep);
        }
        return closure;
    }

    private static string KindOf(IntegrationCatalogDto catalog, string key) =>
        catalog.Capabilities.Single(c => c.Key == key).Kind;

    [Fact]
    public void Custom_plans_can_combine_individual_capabilities_with_their_mandatory_dependencies()
    {
        var catalog = Build();
        var ops = catalog.Operations.ToDictionary(o => o.Id);
        string[] accountingCommercial = [ErpCapabilities.AccountingJournal, ErpCapabilities.AccountingChartOfAccounts, ErpCapabilities.AccountingReports];

        // 1. Facturación sin contabilidad comercial: solo la configuración mínima (operativa) y procesos internos.
        var invoicing = RequiredClosure(catalog, ErpCapabilities.SalesInvoicing);
        invoicing.Should().NotIntersectWith(accountingCommercial);
        invoicing.Should().Contain([ErpCapabilities.AccountingBaseConfiguration, ErpCapabilities.AccountingAutomaticPosting]);
        ops["GET /api/v1/accounting/accounts"].SharedCapabilities.Should().Contain(ErpCapabilities.AccountingBaseConfiguration,
            "la consulta de cuentas necesaria para configurar destinos no exige contabilidad comercial");

        // 2. Compras sin Ventas.
        RequiredClosure(catalog, ErpCapabilities.PurchasesInvoices).Should().NotContain(k => k.StartsWith("sales.", StringComparison.Ordinal));

        // 3. Ventas sin administración de listas de precios y 4. Facturación sin Pedidos.
        invoicing.Should().NotContain([ErpCapabilities.ProductsPricing, ErpCapabilities.SalesOrders]);
        ops["GET /api/v1/pricing/customers/{customerId:guid}/price-list-context"].FunctionalCapability.Should().Be(ErpCapabilities.SalesInvoicing);
        ops["GET /api/v1/sales/orders/by-invoice/{invoiceId:guid}"].FunctionalCapability.Should().Be(ErpCapabilities.SalesInvoicing);

        // 5. Clientes y proveedores, cada uno por separado, sobre el maestro común.
        RequiredClosure(catalog, ErpCapabilities.CustomersManagement).Should().NotContain(ErpCapabilities.SuppliersManagement);
        RequiredClosure(catalog, ErpCapabilities.SuppliersManagement).Should().NotContain(ErpCapabilities.CustomersManagement);
        ops["GET /api/v1/master/business-partners"].SharedCapabilities
            .Should().Contain([ErpCapabilities.CustomersManagement, ErpCapabilities.SuppliersManagement]);

        // 6. Toda combinación cierra sobre capacidades existentes; procesos internos y dependencias
        //    operativas nunca arrastran capacidades comerciales.
        var all = catalog.Capabilities.Select(c => c.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var capability in catalog.Capabilities)
        {
            var closure = RequiredClosure(catalog, capability.Key);
            closure.Should().BeSubsetOf(all);
            if (capability.Kind != "commercial")
                closure.Where(k => KindOf(catalog, k) == "commercial").Should().BeEmpty(capability.Key);
        }
    }

    [Fact]
    public void Commercial_capabilities_that_cannot_be_contracted_alone_are_exactly_the_functional_dependencies()
    {
        // Combinaciones no independientes por dependencias funcionales reales del ERP (se documentan).
        var catalog = Build();
        var dependent = catalog
            .Capabilities.Where(c => c.Kind == "commercial")
            .ToDictionary(
                c => c.Key,
                c => RequiredClosure(catalog, c.Key)
                    .Where(k => k != c.Key && KindOf(catalog, k) == "commercial")
                    .Order(StringComparer.Ordinal)
                    .ToArray()
            )
            .Where(x => x.Value.Length > 0)
            .ToDictionary(x => x.Key, x => string.Join(",", x.Value));

        dependent.Should().BeEquivalentTo(new Dictionary<string, string>
        {
            [ErpCapabilities.CustomersAdvances] = "customers.management",
            [ErpCapabilities.CustomersReceivables] = "customers.management,products.catalog,sales.invoicing",
            [ErpCapabilities.ExpensesDocuments] = "suppliers.management",
            [ErpCapabilities.InventoryAdjustments] = "inventory.stock,products.catalog",
            [ErpCapabilities.InventoryReports] = "inventory.stock,products.catalog",
            [ErpCapabilities.InventoryStock] = "products.catalog",
            [ErpCapabilities.InventoryTransfers] = "inventory.stock,products.catalog",
            [ErpCapabilities.ProductsPricing] = "products.catalog",
            [ErpCapabilities.PurchasesInvoices] = "products.catalog,suppliers.management",
            [ErpCapabilities.PurchasesReports] = "products.catalog,purchases.invoices,suppliers.management",
            [ErpCapabilities.SalesInvoicing] = "customers.management,products.catalog",
            [ErpCapabilities.SalesOrders] = "customers.management,products.catalog,sales.invoicing",
            [ErpCapabilities.SalesReports] = "customers.management,products.catalog,sales.invoicing",
            [ErpCapabilities.SuppliersCredits] = "suppliers.management",
            [ErpCapabilities.SuppliersPayables] = "suppliers.management",
            [ErpCapabilities.SuppliersPayments] = "suppliers.management",
        });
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
    public async Task Standalone_default_restricts_nothing_and_needs_no_Platform()
    {
        // ZH-PLATFORM-F3: sin infraestructura registrada (Standalone) el puerto único es el adaptador
        // sin restricciones; el ManagedSaaS lo sustituye Infrastructure según la modalidad.
        var services = new ServiceCollection();
        services.AddApplication();

        services
            .Single(d => d.ServiceType == typeof(IExternalEntitlementService))
            .ImplementationType.Should()
            .Be<StandaloneEntitlementService>();

        var snapshot = await new StandaloneEntitlementService().GetSnapshotAsync(Guid.NewGuid());
        snapshot.IsUnrestricted.Should().BeTrue();
        foreach (var capability in KernelRegistry.Capabilities)
            snapshot.AccessFor(capability).Should().Be(CapabilityAccess.Full);

        // Sin operaciones disponibles (p. ej. host sin MVC) el catálogo sigue construyéndose.
        ShouldReconcileWithRegistryScreens(Build([]).Screens);
    }

    private sealed class FixedOperationSource(IReadOnlyList<IntegrationOperationDescriptor> operations)
        : IIntegrationOperationSource
    {
        public IReadOnlyList<IntegrationOperationDescriptor> GetOperations() => operations;

        public IReadOnlyList<EndpointActionDescriptor> GetActions() => [];
    }
}
