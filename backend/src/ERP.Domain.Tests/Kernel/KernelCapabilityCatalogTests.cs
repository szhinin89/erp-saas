using ERP.Domain.Kernel;
using ERP.Domain.Kernel.Capabilities;
using ERP.Domain.Kernel.Navigation;
using ERP.Domain.Kernel.Permissions;
using FluentAssertions;

namespace ERP.Domain.Tests.Kernel;

/// <summary>
/// ZH-PLATFORM-F1 — integridad del catálogo funcional dentro de <see cref="KernelRegistry"/>:
/// cobertura de pantallas, claves estables, dependencias válidas y acíclicas, permisos compartidos
/// y separación entre capacidades comerciales, dependencias operativas y procesos internos.
/// </summary>
public sealed class KernelCapabilityCatalogTests
{
    private static readonly StringComparer Ordinal = StringComparer.Ordinal;

    private static IEnumerable<NavigationItemDefinition> Screens =>
        KernelRegistry.Navigation.Where(n => n.PermissionKey is not null);

    // Clave → tipo. Fija la lista: añadir, renombrar o reclasificar una capacidad publicada
    // exige actualizar esta prueba de forma consciente (estabilidad de claves, D01).
    private static readonly Dictionary<string, CapabilityKind> ExpectedCapabilities = new(Ordinal)
    {
        ["accounting.automatic-posting"] = CapabilityKind.InternalProcess,
        ["accounting.base-configuration"] = CapabilityKind.OperationalDependency,
        ["accounting.chart-of-accounts"] = CapabilityKind.Commercial,
        ["accounting.journal"] = CapabilityKind.Commercial,
        ["accounting.posting-monitor"] = CapabilityKind.OperationalDependency,
        ["accounting.reports"] = CapabilityKind.Commercial,
        ["admin.audit-trail"] = CapabilityKind.InternalProcess,
        ["admin.security"] = CapabilityKind.OperationalDependency,
        ["admin.users-and-profiles"] = CapabilityKind.OperationalDependency,
        ["customers.advances"] = CapabilityKind.Commercial,
        ["customers.management"] = CapabilityKind.Commercial,
        ["customers.receivables"] = CapabilityKind.Commercial,
        ["customers.receivables-ledger"] = CapabilityKind.InternalProcess,
        ["employees.management"] = CapabilityKind.Commercial,
        ["expenses.documents"] = CapabilityKind.Commercial,
        ["inventory.adjustments"] = CapabilityKind.Commercial,
        ["inventory.reports"] = CapabilityKind.Commercial,
        ["inventory.stock"] = CapabilityKind.Commercial,
        ["inventory.stock-movements"] = CapabilityKind.InternalProcess,
        ["inventory.transfers"] = CapabilityKind.Commercial,
        ["products.catalog"] = CapabilityKind.Commercial,
        ["products.pricing"] = CapabilityKind.Commercial,
        ["purchases.invoices"] = CapabilityKind.Commercial,
        ["purchases.reports"] = CapabilityKind.Commercial,
        ["sales.invoicing"] = CapabilityKind.Commercial,
        ["sales.orders"] = CapabilityKind.Commercial,
        ["sales.reports"] = CapabilityKind.Commercial,
        ["settings.catalogs"] = CapabilityKind.OperationalDependency,
        ["settings.communications"] = CapabilityKind.OperationalDependency,
        ["settings.document-sequences"] = CapabilityKind.InternalProcess,
        ["settings.documents"] = CapabilityKind.OperationalDependency,
        ["settings.initial-load"] = CapabilityKind.OperationalDependency,
        ["settings.organization"] = CapabilityKind.OperationalDependency,
        ["settings.system"] = CapabilityKind.OperationalDependency,
        ["sri.configuration"] = CapabilityKind.OperationalDependency,
        ["sri.electronic-issuance"] = CapabilityKind.InternalProcess,
        ["sri.monitoring"] = CapabilityKind.OperationalDependency,
        ["suppliers.credits"] = CapabilityKind.Commercial,
        ["suppliers.management"] = CapabilityKind.Commercial,
        ["suppliers.payables"] = CapabilityKind.Commercial,
        ["suppliers.payables-ledger"] = CapabilityKind.InternalProcess,
        ["suppliers.payments"] = CapabilityKind.Commercial,
        ["treasury.banks"] = CapabilityKind.Commercial,
        ["treasury.cash"] = CapabilityKind.Commercial,
        ["treasury.cash-movements"] = CapabilityKind.InternalProcess,
    };

    [Fact]
    public void Registry_counts_reconcile_modules_categories_and_screens()
    {
        // 100 entradas = 32 categorías (contenedores) + 68 pantallas, incluidas
        // /settings/labels y /labels/print dentro de la categoría Sistema existente y, desde
        // SALES-POS-WORKSPACE-01, Facturas de venta (/sales/invoices) junto al Punto de venta (/sales).
        KernelRegistry.Modules.Should().HaveCount(13);
        KernelRegistry.Navigation.Should().HaveCount(100);
        KernelRegistry.Navigation.Count(n => n.PermissionKey is null).Should().Be(32);
        Screens.Should().HaveCount(68);
        Screens.Select(n => n.RoutePath).Should().Contain("/suppliers/credits");
    }

    [Fact]
    public void Pos_and_invoice_history_are_distinct_stable_screens_with_the_same_access_contract()
    {
        // SALES-POS-WORKSPACE-01: Punto de venta e historial de facturas son pantallas distintas con
        // identificadores fijos, el mismo permiso, la misma capacidad y entitlement externo.
        var expected = new Dictionary<string, Guid>(Ordinal)
        {
            ["/sales"] = Guid.Parse("d1000000-0000-4000-9000-000000000001"),
            ["/sales/invoices"] = Guid.Parse("d1000000-0000-4000-9000-000000000006"),
        };
        var screens = Screens.Where(s => expected.ContainsKey(s.RoutePath)).ToList();

        screens.Should().HaveCount(2);
        screens.ToDictionary(s => s.RoutePath, s => s.Id, Ordinal).Should().BeEquivalentTo(expected);
        screens.Select(s => s.Id).Should().OnlyHaveUniqueItems();
        screens.Should().OnlyContain(s =>
            s.PermissionKey == SalesPermissions.View
            && s.FeatureKey == ErpCapabilities.SalesInvoicing
            && s.RequiresExternalEntitlement);
    }

    [Fact]
    public void Real_registry_satisfies_every_catalog_rule()
    {
        CapabilityCatalogValidator
            .Validate(
                KernelRegistry.Modules,
                KernelRegistry.Navigation,
                KernelRegistry.Permissions,
                KernelRegistry.Capabilities
            )
            .Should()
            .BeEmpty();
    }

    [Fact]
    public void Capability_keys_are_unique_stable_and_follow_module_area_convention()
    {
        var keys = KernelRegistry.Capabilities.Select(c => c.Key).ToList();
        keys.Should().OnlyHaveUniqueItems();
        keys.Should().BeInAscendingOrder(Ordinal);
        KernelRegistry
            .Capabilities.ToDictionary(c => c.Key, c => c.Kind, Ordinal)
            .Should()
            .BeEquivalentTo(ExpectedCapabilities);

        var modules = KernelRegistry.Modules.Select(m => m.Code).ToHashSet(Ordinal);
        foreach (var c in KernelRegistry.Capabilities)
        {
            CapabilityCatalogValidator.IsValidKey(c.Key).Should().BeTrue(c.Key);
            modules.Should().Contain(c.ModuleCode, c.Key);
            c.Key.Should().StartWith(c.ModuleCode + ".");
        }
    }

    [Fact]
    public void Every_screen_has_one_existing_capability_and_containers_have_none()
    {
        var keys = KernelRegistry.Capabilities.Select(c => c.Key).ToHashSet(Ordinal);

        foreach (var screen in Screens)
            keys.Should().Contain(screen.FeatureKey!, screen.RoutePath);

        KernelRegistry
            .Navigation.Where(n => n.PermissionKey is null)
            .Should()
            .OnlyContain(n => n.FeatureKey == null && !n.RequiresExternalEntitlement);
    }

    [Fact]
    public void Kinds_are_separated_internal_processes_have_no_screens_and_only_commercial_screens_require_entitlement()
    {
        var byKey = KernelRegistry.Capabilities.ToDictionary(c => c.Key, Ordinal);

        foreach (var screen in Screens)
            screen
                .RequiresExternalEntitlement.Should()
                .Be(byKey[screen.FeatureKey!].Kind == CapabilityKind.Commercial, screen.RoutePath);

        var internals = KernelRegistry
            .Capabilities.Where(c => c.Kind == CapabilityKind.InternalProcess)
            .ToList();
        internals.Should().HaveCount(8);
        foreach (var c in internals)
        {
            Screens.Should().NotContain(s => s.FeatureKey == c.Key, c.Key);
            c.OperationPermissionKeys.Should().BeEmpty();
            c.EvidenceTypes.Should().NotBeEmpty();
            c.Requires.Should().BeEmpty();
        }

        // Ninguna dependencia operativa o interna arrastra una capacidad comercial.
        foreach (var c in KernelRegistry.Capabilities.Where(c => c.Kind != CapabilityKind.Commercial))
            c.Requires.Concat(c.Conditional)
                .Should()
                .OnlyContain(d => byKey[d].Kind != CapabilityKind.Commercial, c.Key);
    }

    [Fact]
    public void Minimal_accounting_configuration_is_an_operational_dependency_not_the_whole_module()
    {
        var baseConfiguration = Screens
            .Where(s => s.FeatureKey == ErpCapabilities.AccountingBaseConfiguration)
            .Select(s => s.RoutePath)
            .OrderBy(r => r, Ordinal);

        baseConfiguration
            .Should()
            .Equal(
                "/accounting/configuration/operational-mode",
                "/accounting/configuration/periods",
                "/accounting/configuration/posting-rules",
                "/accounting/configuration/sales-collection-destinations"
            );

        var byKey = KernelRegistry.Capabilities.ToDictionary(c => c.Key, Ordinal);
        byKey[ErpCapabilities.AccountingBaseConfiguration]
            .Kind.Should()
            .Be(CapabilityKind.OperationalDependency);
        foreach (
            var key in new[]
            {
                ErpCapabilities.AccountingJournal,
                ErpCapabilities.AccountingChartOfAccounts,
                ErpCapabilities.AccountingReports,
            }
        )
            byKey[key].Kind.Should().Be(CapabilityKind.Commercial);

        // Toda capacidad comercial que genera asientos exige la configuración mínima y el proceso.
        foreach (
            var key in new[]
            {
                ErpCapabilities.SalesInvoicing,
                ErpCapabilities.PurchasesInvoices,
                ErpCapabilities.ExpensesDocuments,
                ErpCapabilities.SuppliersPayments,
                ErpCapabilities.SuppliersCredits,
                ErpCapabilities.CustomersReceivables,
                ErpCapabilities.CustomersAdvances,
                ErpCapabilities.TreasuryCash,
                ErpCapabilities.InventoryAdjustments,
            }
        )
            byKey[key]
                .Requires.Should()
                .Contain(
                    [ErpCapabilities.AccountingBaseConfiguration, ErpCapabilities.AccountingAutomaticPosting],
                    key
                );
    }

    [Fact]
    public void Shared_permissions_are_the_ones_inventoried_in_F1_1()
    {
        var accessShared = Screens
            .GroupBy(s => s.PermissionKey!, Ordinal)
            .Where(g => g.Count() > 1)
            .ToDictionary(g => g.Key, g => g.Count(), Ordinal);
        accessShared
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, int>(Ordinal)
                {
                    [AccountingPermissions.View] = 6,
                    [PurchasePermissions.View] = 4,
                    [SalesPermissions.View] = 5,
                    [CatalogPermissions.Manage] = 4,
                    [CajaPermissions.View] = 3,
                    [MasterDataPermissions.BusinessPartnersView] = 2,
                    [FinancePermissions.View] = 2,
                    [AccessPermissions.ProfilesView] = 2,
                    [InventoryPermissions.ItemsView] = 2,
                    [InventoryPermissions.StockView] = 2,
                }
            );

        var actionShared = Screens
            .SelectMany(s => (s.RelatedActionPermissionKeys ?? []).Select(k => (Key: k, s.RoutePath)))
            .GroupBy(x => x.Key, Ordinal)
            .Where(g => g.Select(x => x.RoutePath).Distinct().Count() > 1)
            .Select(g => g.Key);
        actionShared
            .Should()
            .BeEquivalentTo(
                MasterDataPermissions.BusinessPartnersConfigureCompany,
                MasterDataPermissions.BusinessPartnersCreate,
                MasterDataPermissions.BusinessPartnersDisable,
                MasterDataPermissions.BusinessPartnersUpdate,
                CajaPermissions.Manage,
                PurchasePermissions.Create,
                PurchasePermissions.Update
            );
    }

    [Fact]
    public void Validator_rejects_unknown_self_and_cyclic_dependencies()
    {
        var (modules, nav, perms) = SyntheticKernel();
        var a = Capability("demo.alpha", CapabilityKind.Commercial, requires: ["demo.beta"]);
        var b = Capability("demo.beta", CapabilityKind.Commercial, conditional: ["demo.alpha"]);
        var c = Capability("demo.gamma", CapabilityKind.Commercial, requires: ["demo.gamma", "demo.missing"]);

        var errors = CapabilityCatalogValidator.Validate(
            modules,
            Navigation(nav, ("/demo/a", "demo.alpha", true), ("/demo/b", "demo.beta", true), ("/demo/c", "demo.gamma", true)),
            perms,
            [a, b, c]
        );

        errors.Should().Contain(e => e.StartsWith("Dependencia cíclica") && e.Contains("demo.alpha") && e.Contains("demo.beta"));
        errors.Should().Contain("demo.gamma: depende de sí misma");
        errors.Should().Contain("demo.gamma: depende de la capacidad inexistente 'demo.missing'");
    }

    [Fact]
    public void Validator_rejects_invalid_keys_modules_kinds_and_screen_links()
    {
        var (modules, nav, perms) = SyntheticKernel();
        var badKey = Capability("Demo_Bad", CapabilityKind.Commercial);
        var unknownModule = Capability("ghost.area", CapabilityKind.Commercial);
        var internalWithScreen = Capability("demo.internal", CapabilityKind.InternalProcess);
        var operational = Capability("demo.operational", CapabilityKind.OperationalDependency, requires: ["demo.commercial"]);
        var commercial = Capability("demo.commercial", CapabilityKind.Commercial, operationPermissions: ["no.such.permission"]);
        var noScreens = Capability("demo.empty", CapabilityKind.Commercial);

        var errors = CapabilityCatalogValidator.Validate(
            modules,
            Navigation(
                nav,
                ("/demo/internal", "demo.internal", false),
                ("/demo/operational", "demo.operational", true),
                ("/demo/commercial", "demo.commercial", true),
                ("/demo/orphan", null, false),
                ("/demo/unknown", "demo.unknown", true)
            ),
            perms,
            [badKey, unknownModule, internalWithScreen, operational, commercial, noScreens]
        );

        errors.Should().Contain("Demo_Bad: la clave no cumple la convención modulo.area");
        errors.Should().Contain("ghost.area: el módulo 'ghost' no existe en el Kernel");
        errors.Should().Contain("demo.internal: un proceso interno no puede tener pantallas");
        errors.Should().Contain("demo.internal: un proceso interno debe declarar tipos de evidencia");
        errors.Should().Contain(e => e.StartsWith("demo.operational: una capacidad OperationalDependency no puede depender"));
        errors.Should().Contain(e => e.StartsWith("/demo/operational: RequiresExternalEntitlement debe ser False"));
        errors.Should().Contain("demo.commercial: permiso de operación inexistente 'no.such.permission'");
        errors.Should().Contain("demo.empty: una capacidad Commercial debe tener al menos una pantalla");
        errors.Should().Contain("/demo/orphan: pantalla sin FeatureKey");
        errors.Should().Contain("/demo/unknown: FeatureKey inexistente 'demo.unknown'");
    }

    [Fact]
    public void Declared_http_handlers_are_the_F1_1_evidence_and_never_overlap()
    {
        // Acciones/controladores que acreditan la capacidad funcional de operaciones con permisos
        // compartidos o múltiples (OBS-01). Fijado: cambiarlo exige revisar la evidencia.
        KernelRegistry
            .Capabilities.Where(c => c.Handlers.Count > 0)
            .ToDictionary(c => c.Key, c => string.Join(",", c.Handlers), Ordinal)
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, string>(Ordinal)
                {
                    [ErpCapabilities.AccountingBaseConfiguration] =
                        "Accounting.GetAccountingPeriodById,Accounting.GetAccountingPeriodClosureReadiness,"
                        + "Accounting.GetAccountingPeriods,Accounting.GetFiscalYearClosings,Accounting.GetOperationalPolicy,"
                        + "Accounting.GetPostingFactCatalog,Accounting.GetPostingRuleById,Accounting.GetPostingRules",
                    // ZH-PLATFORM-F3: la consulta de asientos por documento de origen se acredita al diario (mismo
                    // caso de uso y DTO que la lista de asientos; sin pantalla propia).
                    [ErpCapabilities.AccountingJournal] =
                        "Accounting.GetJournalEntries,Accounting.GetJournalEntriesBySource,Accounting.GetJournalEntryById",
                    [ErpCapabilities.AccountingReports] = "AccountingReports",
                    [ErpCapabilities.CustomersAdvances] = "CustomerAdvance",
                    [ErpCapabilities.CustomersManagement] = "BusinessPartnerRoles.UpdateCustomerConfig,CompanyBpSalesSettings",
                    [ErpCapabilities.CustomersReceivables] = "SalesReceivables",
                    [ErpCapabilities.EmployeesManagement] = "Employees",
                    [ErpCapabilities.InventoryReports] = "Stock.GetReport",
                    [ErpCapabilities.InventoryStock] = "Kardex,Stock",
                    [ErpCapabilities.PurchasesInvoices] = "PurchaseCreditNote,PurchaseReception,PurchaseReturn,Purchases",
                    [ErpCapabilities.PurchasesReports] = "Purchases.GetSupplierReport",
                    [ErpCapabilities.SalesInvoicing] =
                        "Pricing.GetCustomerPriceListContext,Sales,SalesOrders.GetByInvoice,SalesReturn",
                    [ErpCapabilities.SalesOrders] = "SalesOrders",
                    [ErpCapabilities.SalesReports] = "Sales.GetDailyReport",
                    [ErpCapabilities.SettingsInitialLoad] = "InitialLoad",
                    [ErpCapabilities.SuppliersCredits] = "SupplierCredit",
                    [ErpCapabilities.SuppliersManagement] =
                        "BusinessPartnerRoles.UpdateSupplierConfig,CompanyBpPurchaseSettings,"
                        + "SupplierExpenseSubcategories,SupplierRetentionDefaults",
                }
            );

        // Ningún controlador compartido se asigna entero a una capacidad.
        var declared = KernelRegistry.Capabilities.SelectMany(c => c.Handlers).ToList();
        declared.Should().OnlyHaveUniqueItems();
        declared.Should().NotContain(["BusinessPartners", "BusinessPartnerRoles", "Accounting"]);

        // Operaciones genuinamente compartidas, declaradas en cada capacidad que las usa.
        var shared = KernelRegistry
            .Capabilities.SelectMany(c => c.SharedHandlers.Select(h => (Handler: h, c.Key)))
            .GroupBy(x => x.Handler, Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Key).Order(Ordinal).ToArray(), Ordinal);
        var partnerOwners = new[] { ErpCapabilities.CustomersManagement, ErpCapabilities.SuppliersManagement };
        var accountOwners = new[]
        {
            ErpCapabilities.AccountingBaseConfiguration,
            ErpCapabilities.AccountingChartOfAccounts,
            ErpCapabilities.AccountingJournal,
            ErpCapabilities.AccountingReports,
        };
        shared.Should().BeEquivalentTo(
            new Dictionary<string, string[]>(Ordinal)
            {
                ["BusinessPartners"] = partnerOwners,
                ["BusinessPartnerContacts"] = partnerOwners,
                ["BusinessPartnerLocations"] = partnerOwners,
                ["BusinessPartnerRoles"] = partnerOwners,
                ["Accounting.GetAccounts"] = accountOwners,
                ["Accounting.GetAccountById"] = accountOwners,
                ["Accounting.GetAccountByCode"] = accountOwners,
            },
            o => o.WithStrictOrdering()
        );
    }

    [Fact]
    public void Validator_rejects_contradictory_or_single_owner_shared_declarations()
    {
        var (modules, nav, perms) = SyntheticKernel();
        var errors = CapabilityCatalogValidator.Validate(
            modules,
            Navigation(nav, ("/demo/a", "demo.alpha", true), ("/demo/b", "demo.beta", true)),
            perms,
            [
                Capability("demo.alpha", CapabilityKind.Commercial, handlers: ["Mixed"], sharedHandlers: ["Mixed", "Lonely"]),
                Capability("demo.beta", CapabilityKind.Commercial, sharedHandlers: ["Mixed"]),
            ]
        );

        errors.Should().Contain("Acción HTTP 'Mixed' declarada a la vez como propia y como compartida");
        errors.Should().Contain("Acción HTTP compartida 'Lonely' declarada en una sola capacidad: demo.alpha");
    }

    [Fact]
    public void Validator_rejects_invalid_duplicated_or_internal_handler_declarations()
    {
        var (modules, nav, perms) = SyntheticKernel();
        var errors = CapabilityCatalogValidator.Validate(
            modules,
            Navigation(nav, ("/demo/a", "demo.alpha", true), ("/demo/b", "demo.beta", true)),
            perms,
            [
                Capability("demo.alpha", CapabilityKind.Commercial, handlers: ["Demo", "bad handler"]),
                Capability("demo.beta", CapabilityKind.Commercial, handlers: ["Demo"]),
                Capability("demo.internal", CapabilityKind.InternalProcess, handlers: ["Other.Get"]),
            ]
        );

        errors.Should().Contain("demo.alpha: acción HTTP 'bad handler' no cumple Controlador o Controlador.Accion");
        errors.Should().Contain("Acción HTTP 'Demo' declarada en varias capacidades: demo.alpha, demo.beta");
        errors.Should().Contain("demo.internal: un proceso interno no declara acciones HTTP");
    }

    // ── ZH-PLATFORM-F3: acciones de sesión y excepciones de capacidad limitada ─────────────

    [Fact]
    public void Validator_rejects_commercial_exceptions_outside_commercial_capabilities_or_overlapping()
    {
        var (modules, nav, perms) = SyntheticKernel();
        var errors = CapabilityCatalogValidator.Validate(
            modules,
            Navigation(nav, ("/demo/a", "demo.alpha", true), ("/demo/b", "demo.dep", false)),
            perms,
            [
                Capability("demo.alpha", CapabilityKind.Commercial, handlers: ["Demo.Get"]) with
                {
                    SessionHandlers = ["Demo.Get", "bad handler"],
                    HistoryHandlers = ["Demo.List"],
                    CorrectionHandlers = ["Demo.List"],
                },
                Capability("demo.dep", CapabilityKind.OperationalDependency) with { HistoryHandlers = ["Dep.List"] },
            ]
        );

        errors.Should().Contain("demo.dep: solo una capacidad comercial declara acciones de sesión o excepciones comerciales");
        errors.Should().Contain("demo.alpha: la acción de sesión 'Demo.Get' ya es evidencia F1 (HandlersCsv/SharedHandlersCsv)");
        errors.Should().Contain("demo.alpha: 'Demo.List' figura en más de una lista de excepciones comerciales");
        errors.Should().Contain("demo.alpha: SessionHandlersCsv 'bad handler' no cumple Controlador o Controlador.Accion");
    }

    [Fact]
    public void Registry_declares_commercial_exceptions_only_on_commercial_capabilities()
    {
        var limited = KernelRegistry.Capabilities.Where(c =>
            c.SessionHandlers.Count + c.HistoryHandlers.Count + c.ContinuityHandlers.Count + c.CorrectionHandlers.Count > 0
        );
        limited.Should().OnlyContain(c => c.Kind == CapabilityKind.Commercial);

        // Decisión A: las correcciones vinculadas (devoluciones, notas de crédito, anulaciones y reversos)
        // se declaran expresamente; ninguna crea una venta o compra nueva independiente.
        var byKey = KernelRegistry.Capabilities.ToDictionary(c => c.Key);
        byKey[ErpCapabilities.SalesInvoicing].CorrectionHandlers.Should().Contain("SalesReturn.CreateDraft")
            .And.NotContain("Sales.CreateDraft");
        byKey[ErpCapabilities.PurchasesInvoices].CorrectionHandlers.Should().Contain("PurchaseCreditNote.CreateDraft")
            .And.NotContain("Purchases.CreateDraft");
        KernelRegistry.Capabilities.SelectMany(c => c.LimitedAccessHandlers).Should()
            .NotContain(["Sales.CreateDraft", "Sales.AuthorizeInvoice", "Purchases.CreateDraft", "Purchases.ConfirmPurchase", "SalesOrders.Create"]);

        // Decisión B: la consulta histórica no incluye consultas que preparan operaciones nuevas.
        byKey[ErpCapabilities.SalesInvoicing].HistoryHandlers.Should()
            .NotContain(["Sales.Calculate", "Sales.SearchItems", "Sales.GetItemPricing", "Sales.PreviewRepricing"]);
    }

    [Fact]
    public void Validator_rejects_duplicate_keys()
    {
        var (modules, nav, perms) = SyntheticKernel();
        var errors = CapabilityCatalogValidator.Validate(
            modules,
            Navigation(nav, ("/demo/a", "demo.alpha", true)),
            perms,
            [Capability("demo.alpha", CapabilityKind.Commercial), Capability("demo.alpha", CapabilityKind.Commercial)]
        );

        errors.Should().Contain("Clave de capacidad duplicada: demo.alpha");
    }

    private static (List<ModuleDefinition>, List<NavigationItemDefinition>, List<string>) SyntheticKernel() =>
        ([new ModuleDefinition("demo", Guid.NewGuid(), "", 1)], [], ["demo.view"]);

    private static List<NavigationItemDefinition> Navigation(
        List<NavigationItemDefinition> seed,
        params (string Route, string? Feature, bool Entitlement)[] screens
    ) =>
        seed.Concat(
                screens.Select(
                    (s, i) =>
                        new NavigationItemDefinition(
                            Guid.NewGuid(),
                            Guid.Empty,
                            "demo",
                            s.Route,
                            "label",
                            "demo.view",
                            i,
                            FeatureKey: s.Feature,
                            RequiresExternalEntitlement: s.Entitlement
                        )
                )
            )
            .ToList();

    private static CapabilityDefinition Capability(
        string key,
        CapabilityKind kind,
        string[]? requires = null,
        string[]? conditional = null,
        string[]? operationPermissions = null,
        string[]? handlers = null,
        string[]? sharedHandlers = null
    ) =>
        new(
            key,
            key.Contains('.') ? key[..key.IndexOf('.')] : key,
            kind,
            "Etiqueta",
            "",
            0,
            requires ?? [],
            conditional ?? [],
            operationPermissions ?? [],
            [],
            handlers ?? [],
            sharedHandlers ?? []
        );
}
