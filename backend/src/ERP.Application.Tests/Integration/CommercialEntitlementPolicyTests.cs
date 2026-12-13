using ERP.Application.Modules.Integration;
using ERP.Application.Modules.Integration.Catalog;
using ERP.Application.Modules.Integration.Entitlements;
using ERP.Application.Tests.TestSupport;
using ERP.Domain.CommercialEntitlements;
using ERP.Domain.Kernel;
using ERP.Domain.Kernel.Capabilities;
using FluentAssertions;

namespace ERP.Application.Tests.Integration;

/// <summary>
/// ZH-PLATFORM-F3 — núcleo del cumplimiento comercial sin infraestructura: vigencia y contingencia
/// (decisión E), validación y hash canónico de la proyección y política canónica derivada del catálogo
/// F1 real (planes personalizados, operaciones compartidas, inferidas, de sesión, excepciones de
/// consulta histórica, continuidad y corrección, decisiones A–C).
/// </summary>
public sealed class CommercialEntitlementPolicyTests
{
    private static readonly DateTime Now = new(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Contingency = TimeSpan.FromHours(72);

    // Operaciones reales (método, ruta, acción y permisos tal como los publica GET catalog).
    private static readonly IReadOnlyList<IntegrationOperationDescriptor> Operations =
    [
        new("GET", "api/v1/accounting/accounts", "Accounting.GetAccounts", ["accounting.view"]),
        new("GET", "api/v1/accounting/reports/trial-balance", "AccountingReports.GetTrialBalanceReport", ["accounting.view"]),
        new("GET", "api/v1/master/business-partners", "BusinessPartners.Search", ["masterdata.businesspartners.view"]),
        new("PATCH", "api/v1/master/business-partners/{bpId:guid}/roles/{roleId:guid}/customer-config", "BusinessPartnerRoles.UpdateCustomerConfig", ["masterdata.businesspartners.update"]),
        new("POST", "api/v1/pricing/price-lists", "Pricing.CreatePriceList", ["pricing.create"]),
        new("GET", "api/v1/purchases", "Purchases.GetList", ["purchases.view"]),
        new("POST", "api/v1/purchases", "Purchases.CreateDraft", ["purchases.create"]),
        new("POST", "api/v1/ride/regenerate", "Ride.Regenerate", ["ride.regenerate"]),
        new("GET", "api/v1/sales", "Sales.GetList", ["sales.view"]),
        new("POST", "api/v1/sales", "Sales.CreateDraft", ["sales.create"]),
        new("POST", "api/v1/sales/calculate", "Sales.Calculate", ["sales.view"]),
        new("POST", "api/v1/sales/orders", "SalesOrders.Create", ["sales.orders.create"]),
        new("GET", "api/v1/sales/report", "Sales.GetDailyReport", ["sales.view"]),
        new("POST", "api/v1/sales/returns", "SalesReturn.CreateDraft", ["sales.create"]),
    ];

    private static readonly IReadOnlyList<EndpointActionDescriptor> Actions =
    [
        new("SalesOrders.Calculate", ["POST"], "api/v1/sales/orders/calculate", []),
        new("Retentions.GetRidePdf", ["GET"], "api/v1/retentions/{id:guid}/ride/pdf", []),
        new("Session.GetContext", ["GET"], "api/v1/session/context", []),
        new("Mystery.Unlisted", ["GET"], "api/v1/mystery", []),
    ];

    private static readonly CommercialOperationPolicy Policy = new CommercialOperationPolicyProvider(
        new CommercialAccessTestDoubles.FixedOperations(Operations, Actions)
    ).Policy;

    private static TenantEntitlementProjection Projection(
        CommercialStatus status,
        string[] capabilities,
        string[]? historical = null,
        DateTime? expiresAt = null
    ) =>
        TenantEntitlementProjection.Create(
            Guid.NewGuid(),
            1,
            "1.0",
            "sha256:" + new string('a', 64),
            status,
            capabilities,
            historical ?? capabilities,
            new CommercialLimits(null, null, null, null),
            Now.AddHours(-1),
            expiresAt ?? Now.AddHours(47),
            Now,
            "sha256:c",
            "sha256:e",
            "platform",
            Guid.NewGuid(),
            null
        );

    private static CommercialEntitlementSnapshot Snapshot(
        CommercialStatus status,
        string[] capabilities,
        string[]? historical = null
    ) => CommercialEntitlementSnapshot.Evaluate(Projection(status, capabilities, historical), Now, Contingency);

    private static CommercialDecisionKind Decide(string handler, CommercialEntitlementSnapshot snapshot) =>
        Policy.EvaluateOperation(handler, snapshot).Kind;

    // ── Vigencia y contingencia (decisión E) ─────────────────────────────────────────────

    [Fact]
    public void Vigencia_contingencia_y_vencimiento_se_evaluan_con_el_reloj()
    {
        var caps = new[] { ErpCapabilities.ProductsCatalog };
        CommercialEntitlementSnapshot.Evaluate(Projection(CommercialStatus.Active, caps), Now, Contingency)
            .State.Should().Be(CommercialAccessState.Active);
        CommercialEntitlementSnapshot.Evaluate(Projection(CommercialStatus.Active, caps, expiresAt: Now.AddHours(-1)), Now, Contingency)
            .State.Should().Be(CommercialAccessState.Contingency);
        var expired = CommercialEntitlementSnapshot.Evaluate(
            Projection(CommercialStatus.Active, caps, expiresAt: Now.AddHours(-73)),
            Now,
            Contingency
        );
        expired.State.Should().Be(CommercialAccessState.Expired);
        expired.AllowsNewOperations.Should().BeFalse();

        // Contingencia 0: vencida = sin contingencia.
        CommercialEntitlementSnapshot.Evaluate(Projection(CommercialStatus.Active, caps, expiresAt: Now.AddMinutes(-1)), Now, TimeSpan.Zero)
            .State.Should().Be(CommercialAccessState.Expired);
    }

    [Fact]
    public void Suspension_expresa_nunca_se_suaviza_por_contingencia_ni_vencimiento()
    {
        var caps = new[] { ErpCapabilities.ProductsCatalog };
        foreach (var expiresAt in new[] { Now.AddHours(10), Now.AddHours(-1), Now.AddHours(-500) })
            CommercialEntitlementSnapshot.Evaluate(Projection(CommercialStatus.Suspended, caps, expiresAt: expiresAt), Now, Contingency)
                .State.Should().Be(CommercialAccessState.Suspended);
    }

    [Fact]
    public void Proyeccion_ausente_no_concede_ningun_derecho_comercial()
    {
        var missing = CommercialEntitlementSnapshot.Evaluate(null, Now, Contingency);
        missing.State.Should().Be(CommercialAccessState.Missing);
        foreach (var capability in KernelRegistry.Capabilities.Where(c => c.Kind == CapabilityKind.Commercial))
            missing.AccessFor(capability).Should().Be(CapabilityAccess.None, capability.Key);
        foreach (var capability in KernelRegistry.Capabilities.Where(c => c.Kind != CapabilityKind.Commercial))
            missing.AccessFor(capability).Should().Be(CapabilityAccess.Full, capability.Key);
        Decide("Sales.GetList", missing).Should().Be(CommercialDecisionKind.CapabilityUnavailable);
        Decide("Accounting.GetAccounts", missing).Should().Be(CommercialDecisionKind.Allowed);
    }

    // ── Validación y hash canónico ────────────────────────────────────────────────────────

    private static TenantEntitlementsPublishRequest Request(
        long version = 5,
        string status = "active",
        string[]? capabilities = null,
        DateTime? issued = null,
        DateTime? expires = null,
        string contract = "1.0"
    ) =>
        new(
            version,
            contract,
            "sha256:" + new string('b', 64),
            status,
            capabilities ?? [ErpCapabilities.ProductsCatalog, ErpCapabilities.CustomersManagement, ErpCapabilities.SalesInvoicing],
            issued ?? Now,
            expires ?? Now.AddHours(48),
            // ZH-PLATFORM-F4-A: los cuatro límites son obligatorios (ilimitados explícitos).
            new TenantEntitlementLimitsDto(
                CommercialLimitValue.Unlimited,
                CommercialLimitValue.Unlimited,
                CommercialLimitValue.Unlimited,
                CommercialLimitValue.Unlimited
            )
        );

    [Fact]
    public void Validacion_acepta_una_proyeccion_correcta_y_rechaza_cada_motivo_cerrado()
    {
        Validate(Request()).Should().BeEmpty();
        Validate(Request(version: 0)).Should().Contain(EntitlementRejectReasons.InvalidVersion);
        Validate(Request(contract: "2.0")).Should().Contain(EntitlementRejectReasons.IncompatibleContract);
        Validate(Request(status: "trial")).Should().Contain(EntitlementRejectReasons.InvalidStatus);
        Validate(Request(capabilities: ["nope.nope"])).Should().Contain(e => e.StartsWith(EntitlementRejectReasons.UnknownCapability));
        Validate(Request(capabilities: [ErpCapabilities.AccountingAutomaticPosting]))
            .Should().Contain(e => e.StartsWith(EntitlementRejectReasons.NonCommercialCapability));
        Validate(Request(capabilities: [ErpCapabilities.SalesOrders]))
            .Should().Contain($"{EntitlementRejectReasons.MissingDependency}:{ErpCapabilities.SalesOrders}->{ErpCapabilities.SalesInvoicing}");
        Validate(Request(capabilities: [ErpCapabilities.ProductsCatalog, ErpCapabilities.ProductsCatalog]))
            .Should().Contain(EntitlementRejectReasons.InvalidCapabilities);
        Validate(Request(issued: Now.AddMinutes(6), expires: Now.AddHours(30))).Should().Contain(EntitlementRejectReasons.IssuedInFuture);
        Validate(Request(issued: Now.AddMinutes(4), expires: Now.AddHours(30))).Should().BeEmpty("tolerancia de reloj de 5 minutos");
        Validate(Request(issued: Now.AddHours(-49), expires: Now.AddMinutes(-1))).Should().Contain(EntitlementRejectReasons.AlreadyExpired);
        Validate(Request(expires: Now.AddMinutes(59))).Should().Contain(EntitlementRejectReasons.InvalidValidity);
        Validate(Request(expires: Now.AddHours(72))).Should().BeEmpty("72 horas es el máximo aceptado");
        Validate(Request(expires: Now.AddHours(73))).Should().Contain(EntitlementRejectReasons.InvalidValidity);
        Validate(Request(issued: DateTime.SpecifyKind(Now, DateTimeKind.Local))).Should().Contain(EntitlementRejectReasons.InvalidTimestamp);
    }

    private static IReadOnlyList<string> Validate(TenantEntitlementsPublishRequest request) =>
        TenantEntitlementProjectionFactory.Validate(request, KernelRegistry.Capabilities, Now);

    [Fact]
    public void Hash_canonico_identifica_el_contenido_independientemente_del_orden_y_del_recibo()
    {
        var tenant = Guid.NewGuid();
        var a = TenantEntitlementProjectionFactory.Build(tenant, Request(), Now, "platform", Guid.NewGuid(), "c1");
        var reordered = TenantEntitlementProjectionFactory.Build(
            tenant,
            Request(capabilities: [ErpCapabilities.SalesInvoicing, ErpCapabilities.ProductsCatalog, ErpCapabilities.CustomersManagement]),
            Now.AddMinutes(3),
            "platform",
            Guid.NewGuid(),
            "c2"
        );
        reordered.ContentHash.Should().Be(a.ContentHash);
        a.ContentHash.Should().MatchRegex("^sha256:[0-9a-f]{64}$");

        var changed = TenantEntitlementProjectionFactory.Build(tenant, Request(status: "suspended"), Now, "platform", Guid.NewGuid(), null);
        changed.ContentHash.Should().NotBe(a.ContentHash);
        changed.EntitlementHash.Should().NotBe(a.EntitlementHash);

        // Una renovación (solo vigencia) cambia el contenido pero no los derechos efectivos.
        var renewed = TenantEntitlementProjectionFactory.Build(tenant, Request(version: 6, expires: Now.AddHours(40)), Now, "platform", Guid.NewGuid(), null);
        renewed.ContentHash.Should().NotBe(a.ContentHash);
        renewed.EntitlementHash.Should().Be(a.EntitlementHash);

        // Precisión de PostgreSQL: instantes con ticks sub-microsegundo producen el mismo hash.
        var ticks = TenantEntitlementProjectionFactory.Build(tenant, Request(issued: Now.AddTicks(3)), Now, "platform", Guid.NewGuid(), null);
        ticks.ContentHash.Should().Be(a.ContentHash);
    }

    // ── Planes personalizados sobre la política canónica ─────────────────────────────────

    private static readonly string[] InvoicingPlan =
    [
        ErpCapabilities.ProductsCatalog,
        ErpCapabilities.CustomersManagement,
        ErpCapabilities.SalesInvoicing,
    ];

    [Fact]
    public void Facturacion_sin_reportes_contables_ni_pedidos_ni_listas_de_precios()
    {
        var snapshot = Snapshot(CommercialStatus.Active, InvoicingPlan);
        Decide("Sales.CreateDraft", snapshot).Should().Be(CommercialDecisionKind.Allowed);
        Decide("Sales.Calculate", snapshot).Should().Be(CommercialDecisionKind.Allowed);
        Decide("AccountingReports.GetTrialBalanceReport", snapshot).Should().Be(CommercialDecisionKind.CapabilityUnavailable);
        Decide("Sales.GetDailyReport", snapshot).Should().Be(CommercialDecisionKind.CapabilityUnavailable,
            "sales.view es compartido: la acción acreditada a Reportes de ventas exige esa capacidad");
        Decide("SalesOrders.Create", snapshot).Should().Be(CommercialDecisionKind.CapabilityUnavailable);
        Decide("SalesOrders.Calculate", snapshot).Should().Be(CommercialDecisionKind.CapabilityUnavailable, "acción de sesión de Pedidos");
        Decide("Pricing.CreatePriceList", snapshot).Should().Be(CommercialDecisionKind.CapabilityUnavailable);
        Policy.IsPermissionAllowed("pricing.create", snapshot).Should().BeFalse();

        // Consulta de cuentas compartida con la configuración contable mínima: siempre disponible.
        Decide("Accounting.GetAccounts", snapshot).Should().Be(CommercialDecisionKind.Allowed);
    }

    [Fact]
    public void Compras_sin_ventas_y_proveedores_independientes_de_clientes()
    {
        var snapshot = Snapshot(
            CommercialStatus.Active,
            [ErpCapabilities.ProductsCatalog, ErpCapabilities.SuppliersManagement, ErpCapabilities.PurchasesInvoices]
        );
        Decide("Purchases.CreateDraft", snapshot).Should().Be(CommercialDecisionKind.Allowed);
        Decide("Sales.GetList", snapshot).Should().Be(CommercialDecisionKind.CapabilityUnavailable);
        Decide("BusinessPartners.Search", snapshot).Should().Be(CommercialDecisionKind.Allowed, "maestro compartido");
        Decide("BusinessPartnerRoles.UpdateCustomerConfig", snapshot).Should().Be(CommercialDecisionKind.CapabilityUnavailable,
            "configuración particular de clientes");
        Decide("Retentions.GetRidePdf", snapshot).Should().Be(CommercialDecisionKind.Allowed, "retenciones de compras");
    }

    // ── Decisiones A, B y C ───────────────────────────────────────────────────────────────

    [Fact]
    public void Capacidad_retirada_conserva_consulta_historica_y_correcciones_vinculadas_sin_operaciones_nuevas()
    {
        var snapshot = Snapshot(
            CommercialStatus.Active,
            [ErpCapabilities.ProductsCatalog, ErpCapabilities.CustomersManagement],
            historical: InvoicingPlan
        );

        Decide("Sales.GetList", snapshot).Should().Be(CommercialDecisionKind.AllowedLimited);
        Decide("SalesReturn.CreateDraft", snapshot).Should().Be(CommercialDecisionKind.AllowedLimited, "decisión A");
        Decide("Ride.Regenerate", snapshot).Should().Be(CommercialDecisionKind.AllowedLimited, "continuidad");
        Decide("Sales.CreateDraft", snapshot).Should().Be(CommercialDecisionKind.AccessRestricted);
        Decide("Sales.Calculate", snapshot).Should().Be(CommercialDecisionKind.AccessRestricted,
            "decisión B: una consulta que prepara una operación nueva no es histórica aunque use sales.view");

        // Techo de permiso: sales.create sigue disponible solo porque lo exige una corrección vinculada; la
        // acción concreta la restringe la política de operaciones. No se puede conceder de nuevo.
        Policy.IsPermissionAllowed("sales.create", snapshot).Should().BeTrue();
        Policy.IsPermissionAssignable("sales.create", snapshot).Should().BeFalse();
        Policy.IsPermissionAllowed("sales.orders.create", snapshot).Should().BeFalse();
    }

    [Fact]
    public void Restriccion_suspension_y_vencimiento_conservan_consulta_continuidad_y_correcciones()
    {
        foreach (var status in new[] { CommercialStatus.Restricted, CommercialStatus.Suspended })
        {
            var snapshot = Snapshot(status, InvoicingPlan);
            Decide("Sales.GetList", snapshot).Should().Be(CommercialDecisionKind.AllowedLimited, status.ToString());
            Decide("SalesReturn.CreateDraft", snapshot).Should().Be(CommercialDecisionKind.AllowedLimited, status.ToString());
            Decide("Sales.CreateDraft", snapshot).Should().Be(CommercialDecisionKind.AccessRestricted, status.ToString());
            Decide("Accounting.GetAccounts", snapshot).Should().Be(CommercialDecisionKind.Allowed, "dependencia operativa");
        }

        var expired = CommercialEntitlementSnapshot.Evaluate(
            Projection(CommercialStatus.Active, InvoicingPlan, expiresAt: Now.AddHours(-100)),
            Now,
            Contingency
        );
        Decide("Sales.CreateDraft", expired).Should().Be(CommercialDecisionKind.AccessRestricted);
        Decide("Sales.GetList", expired).Should().Be(CommercialDecisionKind.AllowedLimited);
    }

    [Fact]
    public void Administrador_queda_bajo_el_techo_y_recuperar_no_concede_permisos_nuevos()
    {
        var snapshot = Snapshot(CommercialStatus.Active, InvoicingPlan);
        var admin = Policy.AllowedPermissions(snapshot);
        admin.Should().Contain(["sales.create", "sales.view"]);
        admin.Should().NotContain(["pricing.create", "purchases.create", "sales.orders.create"]);

        // Las claves del techo son el universo del Kernel filtrado; no se inventan permisos.
        admin.Should().OnlyContain(p => KernelRegistry.Permissions.Contains(p));
    }

    [Fact]
    public void Acciones_sin_perm_se_clasifican_exentas_de_sesion_o_se_deniegan()
    {
        var snapshot = Snapshot(CommercialStatus.Active, InvoicingPlan);
        Policy.RuleFor("Session.GetContext")!.Source.Should().Be(CommercialRuleSource.Exempt);
        Policy.RuleFor("SalesOrders.Calculate")!.Source.Should().Be(CommercialRuleSource.Session);
        Policy.RuleFor("Mystery.Unlisted")!.Source.Should().Be(CommercialRuleSource.Unclassified);
        Decide("Session.GetContext", snapshot).Should().Be(CommercialDecisionKind.Allowed);
        Decide("Mystery.Unlisted", snapshot).Should().Be(CommercialDecisionKind.CapabilityUnavailable);
        Decide("Mystery.Unlisted", CommercialEntitlementSnapshot.Unrestricted).Should().Be(CommercialDecisionKind.Allowed);
    }

    [Fact]
    public void Standalone_no_construye_ni_aplica_restricciones()
    {
        var snapshot = CommercialEntitlementSnapshot.Unrestricted;
        foreach (var op in Operations)
            Decide(op.Handler, snapshot).Should().Be(CommercialDecisionKind.Allowed);
        Policy.IsPermissionAllowed("pricing.create", snapshot).Should().BeTrue();
        Policy.IsPermissionAssignable("pricing.create", snapshot).Should().BeTrue();
    }
}
