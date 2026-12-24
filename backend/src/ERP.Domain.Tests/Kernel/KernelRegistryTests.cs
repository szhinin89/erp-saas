using ERP.Domain.Kernel;
using FluentAssertions;

namespace ERP.Domain.Tests.Kernel;

/// <summary>
/// Invariantes del Platform Kernel: <see cref="KernelRegistry"/> es la única fuente de
/// verdad de permisos/navegación/módulos. Estos tests garantizan que la derivación por
/// reflexión produce un catálogo consistente (sin duplicados, sin huérfanos, sin
/// fragmentos legacy).
/// </summary>
public sealed class KernelRegistryTests
{
    // "sales", "purchases", "finance" y "cash" son vocabulario de negocio vigente y sancionado
    // en erp-core-freeze.md (Nivel 1) — Sales/Accounting como módulos ERP, Purchases y Finance
    // como permisos compartidos de Finance, y rutas reales "/cash",
    // "/cash/registers" (Caja, fusionada en SalesModule desde NAVIGATION-OPERATING-CYCLES-03).
    // No son fragmentos legacy: solo se bloquean aquí los nombres realmente retirados y sin
    // ningún uso actual en el Kernel ("purchasing" → sucedido por "purchases",
    // "products."/"inventory.products" → sucedido por "items."). "expenses" sigue siendo
    // vocabulario vigente de las pantallas de Gastos (ahora dentro del grupo "suppliers").
    private static readonly string[] LegacyFragments =
    [
        "purchasing",
        "inventory.products",
        "products.",
    ];

    [Fact]
    public void Permissions_have_no_duplicate_values()
    {
        var permissions = KernelRegistry.Permissions;

        permissions.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Navigation_permission_keys_exist_in_Permissions_registry()
    {
        var allowed = new HashSet<string>(KernelRegistry.Permissions, StringComparer.Ordinal);

        var orphanKeys = KernelRegistry
            .Navigation.Where(n => n.PermissionKey is not null)
            .Select(n => n.PermissionKey!)
            .Where(key => !allowed.Contains(key))
            .Distinct()
            .ToList();

        orphanKeys
            .Should()
            .BeEmpty(
                "todo permiso referenciado por navegación debe existir en KernelRegistry.Permissions"
            );
    }

    [Fact]
    public void Navigation_items_have_unique_ids_and_route_paths()
    {
        var navigation = KernelRegistry.Navigation;

        navigation.Select(n => n.Id).Should().OnlyHaveUniqueItems();
        navigation.Select(n => (n.GroupId, n.RoutePath)).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Modules_settings_group_preserves_legacy_guid()
    {
        var settings = KernelRegistry.Modules.Single(m => m.Code == "settings");

        settings.GroupId.Should().Be(Guid.Parse("f2d0ca10-0000-4000-8000-000000000008"));
    }

    [Fact]
    public void Navigation_items_preserve_legacy_guid_for_company_and_has_no_companies_screen()
    {
        var byRoute = KernelRegistry.Navigation.ToDictionary(n => n.RoutePath, n => n.Id);

        byRoute["/settings/company"]
            .Should()
            .Be(Guid.Parse("00000000-0000-4000-8000-000000000101"));
        byRoute.Should().NotContainKey("/companies");
    }

    [Fact]
    public void Navigation_company_is_a_direct_child_of_enterprise_group_and_keeps_assignable_permissions()
    {
        // "Datos de la empresa" (empresa activa) es la única pantalla de configuración de empresa:
        // cuelga directo de "Empresa" y conserva asignables CompanyView, CompaniesView y CompaniesUpdate.
        var navigation = KernelRegistry.Navigation;
        var enterpriseGroupId = Guid.Parse("7eabb75d-1ccf-4a4a-a4ee-46a082a7e90d");

        var company = navigation.Single(n => n.RoutePath == "/settings/company");
        company.Id.Should().Be(Guid.Parse("00000000-0000-4000-8000-000000000101"));
        company.ParentItemId.Should().Be(enterpriseGroupId);
        // "Datos de la empresa" es el primero del grupo con el mismo criterio del menú
        // (SortOrder y, en empate, RoutePath): sin empate de SortOrder con ningún hermano.
        var enterpriseChildren = navigation
            .Where(n => n.ParentItemId == enterpriseGroupId)
            .OrderBy(n => n.SortOrder)
            .ThenBy(n => n.RoutePath, StringComparer.Ordinal)
            .ToList();
        enterpriseChildren.First().RoutePath.Should().Be("/settings/company");
        enterpriseChildren.Count(n => n.SortOrder == company.SortOrder).Should().Be(1);
        company
            .PermissionKey.Should()
            .Be(ERP.Domain.Kernel.Permissions.SettingsPermissions.CompanyView);
        KernelRegistry
            .AssignablePermissionKeys.Should()
            .Contain(
                new[]
                {
                    ERP.Domain.Kernel.Permissions.SettingsPermissions.CompanyView,
                    ERP.Domain.Kernel.Permissions.SettingsPermissions.CompaniesView,
                    ERP.Domain.Kernel.Permissions.SettingsPermissions.CompaniesUpdate,
                }
            );
    }

    [Fact]
    public void Navigation_separates_point_of_sale_and_sales_invoice_list_with_same_access()
    {
        // SALES-POS-WORKSPACE-01: /sales conserva el Id, permisos y acciones relacionadas del
        // ítem existente como «Punto de venta»; /sales/invoices es un ítem propio con el mismo
        // permiso, capability y entitlement, sin acciones relacionadas nuevas.
        var navigation = KernelRegistry.Navigation;
        var pos = navigation.Single(n => n.RoutePath == "/sales");
        var invoices = navigation.Single(n => n.RoutePath == "/sales/invoices");

        pos.Id.Should().Be(Guid.Parse("d1000000-0000-4000-9000-000000000001"));
        pos.LabelKey.Should().Be("app.nav.item.sales.pos");
        pos.RelatedActionPermissionKeys.Should().BeEquivalentTo(
            ERP.Domain.Kernel.Permissions.SalesPermissions.Create,
            ERP.Domain.Kernel.Permissions.SalesPermissions.Update,
            ERP.Domain.Kernel.Permissions.RidePermissions.View,
            ERP.Domain.Kernel.Permissions.RidePermissions.Regenerate);

        invoices.Id.Should().Be(Guid.Parse("d1000000-0000-4000-9000-000000000006"));
        invoices.Id.Should().NotBe(pos.Id);
        invoices.LabelKey.Should().Be("app.nav.item.sales.invoices");
        invoices.RelatedActionPermissionKeys.Should().BeNullOrEmpty();

        foreach (var item in new[] { pos, invoices })
        {
            item.PermissionKey.Should().Be(ERP.Domain.Kernel.Permissions.SalesPermissions.View);
            item.FeatureKey.Should().Be(ERP.Domain.Kernel.Capabilities.ErpCapabilities.SalesInvoicing);
            item.RequiresExternalEntitlement.Should().BeTrue();
            item.ParentItemId.Should().Be(Guid.Parse("e4000000-0000-4000-9000-000000000010"));
        }
    }

    [Fact]
    public void Navigation_contains_sales_returns_list_but_not_purchase_returns_or_credit_note_subpaths()
    {
        var navigation = KernelRegistry.Navigation;

        // MENU-MODULE-REORG-01: reparentado bajo el contenedor "Operación" de cada módulo
        // (antes "Documentos") — mismo Id/ruta/permiso, solo cambia el ParentId.
        var salesReturns = navigation.SingleOrDefault(n => n.RoutePath == "/sales/returns");
        salesReturns
            .Should()
            .NotBeNull("el listado de devoluciones de venta debe estar en el menú");
        salesReturns!.ParentItemId.Should().Be(Guid.Parse("e4000000-0000-4000-9000-000000000010"));
        salesReturns.PermissionKey.Should().Be(ERP.Domain.Kernel.Permissions.SalesPermissions.View);

        // PURCHASE-RETURNS-REMOVE-FROM-MAIN-MENU-01 — la devolución de mercadería es un flujo
        // dentro de "Notas de crédito de compra" (tipo Return), no un módulo principal para el
        // usuario: ya no es un ítem de menú (ni el listado ni ningún sub-path). La ruta y la
        // lógica de PurchaseReturn siguen existiendo/funcionando como acceso técnico/secundario
        // (ej. botón "Ver devolución vinculada" desde el detalle de NC) — solo se retiró del menú.
        navigation.Should().NotContain(n => n.RoutePath.StartsWith("/purchases/returns"));

        navigation.Should().NotContain(n => n.RoutePath == "/sales/returns/new");
        navigation.Should().NotContain(n => n.RoutePath.StartsWith("/sales/returns/"));

        // PURCHASE-CREDIT-NOTE-ENTRY-SCREEN-DUAL-MODE-01 — mismo patrón: el menú apunta
        // exclusivamente al listado ("Nueva" es un botón dentro de esa pantalla), nunca directo a
        // /new ni a un detalle /{id}.
        var purchaseCreditNotes = navigation.SingleOrDefault(n =>
            n.RoutePath == "/purchases/credit-notes"
        );
        purchaseCreditNotes
            .Should()
            .NotBeNull("el listado de notas de crédito de compra debe estar en el menú");
        purchaseCreditNotes!
            .ParentItemId.Should()
            .Be(Guid.Parse("e3000000-0000-4000-9000-000000000010"));
        purchaseCreditNotes
            .PermissionKey.Should()
            .Be(ERP.Domain.Kernel.Permissions.PurchasePermissions.View);
        navigation.Should().NotContain(n => n.RoutePath == "/purchases/credit-notes/new");
        navigation.Should().NotContain(n => n.RoutePath.StartsWith("/purchases/credit-notes/"));
    }

    [Fact]
    public void Modules_no_longer_contains_finance_or_reports_groups()
    {
        // MENU-MODULE-REORG-01: "finance" y "reports" se disolvieron — sus ítems se movieron a
        // Ventas/Compras/Inventario.
        // NAVIGATION-OPERATING-CYCLES-03: "masterdata" ("Clientes y proveedores") también se
        // disolvió — sus ítems se redistribuyeron en "customers"/"suppliers".
        // MAPA-MENU-ERP-SSOT-01: "purchases" y "expenses" vuelven a ser módulos de nivel superior
        // propios (separados de "suppliers", que ya no los concentra) — el árbol objetivo los
        // lista como tiles independientes del launcher. "payables" y "caja" siguen sin existir
        // como módulo propio: Cuentas por pagar vive dentro de "suppliers" y Caja dentro del
        // nuevo módulo "treasury".
        var modules = KernelRegistry.Modules;

        modules.Should().NotContain(m => m.Code == "finance");
        modules.Should().NotContain(m => m.Code == "reports");
        modules.Should().NotContain(m => m.Code == "masterdata");
        modules.Should().NotContain(m => m.Code == "payables");
        modules.Should().NotContain(m => m.Code == "caja");
        modules.Should().Contain(m => m.Code == "customers");
        modules.Should().Contain(m => m.Code == "suppliers");
        modules.Should().Contain(m => m.Code == "purchases");
        modules.Should().Contain(m => m.Code == "expenses");
        modules.Should().Contain(m => m.Code == "treasury");
        modules.Should().Contain(m => m.Code == "sri");
    }

    [Fact]
    public void Navigation_contains_finance_receivables_and_supplier_credits_moved_into_customers_and_suppliers()
    {
        var navigation = KernelRegistry.Navigation;
        var financePermission = ERP.Domain.Kernel.Permissions.FinancePermissions.View;

        // NAVIGATION-OPERATING-CYCLES-03: cuentas por cobrar es ciclo cliente, no ciclo venta —
        // se movió de Ventas → Operación a Clientes, como ítem plano (sin contenedor padre).
        var receivables = navigation.SingleOrDefault(n => n.RoutePath == "/finance/receivables");
        receivables.Should().NotBeNull("cuentas por cobrar debe estar en el menú");
        receivables!.PermissionKey.Should().Be(ERP.Domain.Kernel.Permissions.SalesPermissions.View);
        receivables.GroupCode.Should().Be("customers");
        // NAV-HIERARCHY-UNIFY-01: ya no queda suelta bajo el módulo — se anida bajo la categoría
        // contenedora "Cuentas por cobrar" (Nivel 2).
        receivables.ParentItemId.Should().Be(Guid.Parse("aea32545-8fbc-4c99-9495-6d2873282dd9"));

        // MAPA-MENU-ERP-SSOT-01: Créditos de proveedor se reagrupó bajo "Cuentas por pagar"
        // (relación financiera con el proveedor, junto a Cuentas por pagar/Pagos a proveedores) —
        // antes vivía dentro de "Compras", que ahora es su propio módulo separado.
        // URLS-MENU-ALIGNMENT-01: /finance/supplier-credits -> /suppliers/credits (misma
        // pantalla/Id, URL coherente con el módulo Proveedores).
        var supplierCredits = navigation.SingleOrDefault(n => n.RoutePath == "/suppliers/credits");
        supplierCredits.Should().NotBeNull("créditos de proveedor debe estar en el menú");
        supplierCredits!.PermissionKey.Should().Be(financePermission);
        supplierCredits.GroupCode.Should().Be("suppliers");
        supplierCredits
            .ParentItemId.Should()
            .Be(Guid.Parse("40aa3390-e353-4cd4-92fb-3b4f01bee262"));

        navigation.Should().NotContain(n => n.RoutePath == "/finance/supplier-credits");
        navigation.Should().NotContain(n => n.RoutePath == "/suppliers/credits/:id");
        navigation
            .Should()
            .NotContain(n =>
                n.RoutePath.StartsWith("/suppliers/credits/", StringComparison.Ordinal)
            );

        var paymentTerms = navigation.Single(n => n.Id == Guid.Parse("a1000000-0000-4000-9000-000000000103"));
        paymentTerms.RoutePath.Should().Be("/settings/catalogs/payment-terms");
        paymentTerms.GroupCode.Should().Be("settings");
        paymentTerms.ParentItemId.Should().Be(Guid.Parse("9c7a1e20-0000-4000-8000-000000000001"));
        paymentTerms.PermissionKey.Should().Be(ERP.Domain.Kernel.Permissions.MasterDataPermissions.PaymentTermsView);
        navigation.Should().NotContain(n => n.RoutePath.Contains("credit-terms") || n.RoutePath == "/suppliers/commercial-terms-group");
        KernelRegistry.AssignablePermissionKeys.Should().Contain(new[] {
            ERP.Domain.Kernel.Permissions.FinancePermissions.View,
            ERP.Domain.Kernel.Permissions.FinancePermissions.Create,
            ERP.Domain.Kernel.Permissions.FinancePermissions.Update,
            ERP.Domain.Kernel.Permissions.MasterDataPermissions.PaymentTermsManage
        });
    }

    [Fact]
    public void Navigation_no_longer_contains_the_legacy_purchases_only_payables_screen()
    {
        // PAYABLES-LEGACY-CLEANUP-13 — /finance/payables (PurchasePayablesController, solo
        // Compras) fue eliminado por completo; la única pantalla de CxP viva es la genérica
        // /payables (PayablesModule.List, AccountsPayable, Compras + Gastos). Guard de regresión:
        // si alguien reintrodujera el NavItem legacy, este test lo detecta.
        var navigation = KernelRegistry.Navigation;

        navigation.Should().NotContain(n => n.RoutePath == "/finance/payables");

        var payables = navigation.Where(n => n.RoutePath == "/payables").ToList();
        payables.Should().ContainSingle("debe existir exactamente una pantalla de CxP genérica");
        payables[0]
            .PermissionKey.Should()
            .Be(ERP.Domain.Kernel.Permissions.PayablesPermissions.View);
        payables[0]
            .GroupCode.Should()
            .Be("suppliers", "NAVIGATION-OPERATING-CYCLES-03: CxP vive en el ciclo proveedor");
    }

    [Fact]
    public void Navigation_supplier_payments_lives_next_to_payables_in_the_suppliers_group()
    {
        // NAVIGATION-MENU-CLEANUP-PAYABLES-EXPENSES-01 — "Pagos a proveedores" consume
        // AccountsPayable igual que la pantalla genérica de Cuentas por Pagar: debe compartir su
        // grupo. NAVIGATION-OPERATING-CYCLES-03: ese grupo es ahora "suppliers" (ciclo
        // proveedor completo), no el antiguo "payables" aislado.
        var navigation = KernelRegistry.Navigation;

        navigation.Should().NotContain(n => n.RoutePath == "/finance/payables");
        navigation.Should().NotContain(n => n.RoutePath == "/api/v1/purchase-payables");

        var supplierPayments = navigation.Where(n => n.RoutePath == "/supplier-payments").ToList();
        supplierPayments
            .Should()
            .ContainSingle("debe existir exactamente un ítem de Pagos a proveedores");
        supplierPayments[0]
            .PermissionKey.Should()
            .Be(ERP.Domain.Kernel.Permissions.SupplierPaymentsPermissions.View);
        supplierPayments[0]
            .GroupCode.Should()
            .Be(
                "suppliers",
                "Pagos a proveedores debe vivir en el ciclo proveedor, junto a Cuentas por pagar"
            );

        var payables = navigation.Single(n => n.RoutePath == "/payables");
        payables
            .GroupCode.Should()
            .Be(
                supplierPayments[0].GroupCode,
                "ambos ítems deben compartir el mismo grupo — 'junto a', no anidados entre sí"
            );
        // NAV-HIERARCHY-UNIFY-01: ambos se anidan bajo la misma categoría "Cuentas por pagar" —
        // siguen siendo hermanos entre sí (ninguno es contenedor del otro), solo que ahora ese
        // contenedor común es explícito en vez de ser el módulo directamente.
        supplierPayments[0]
            .ParentItemId.Should()
            .Be(
                payables.ParentItemId,
                "son ítems hermanos bajo la misma categoría, no uno contenedor del otro"
            );
        payables.ParentItemId.Should().Be(Guid.Parse("40aa3390-e353-4cd4-92fb-3b4f01bee262"));
    }

    [Fact]
    public void Navigation_suppliers_group_contains_exactly_the_supplier_cycle_screens()
    {
        // MAPA-MENU-ERP-SSOT-01: Compras y Gastos se separaron a sus propios módulos de nivel
        // superior — "suppliers" queda con Proveedores + Cuentas por pagar (+ Pagos a
        // proveedores + Créditos de proveedor). Sin catálogos transversales.
        var navigation = KernelRegistry.Navigation;

        var suppliersRoutes = navigation
            .Where(n => n.GroupCode == "suppliers")
            .Select(n => n.RoutePath)
            .ToList();

        // URLS-MENU-ALIGNMENT-01: realineadas bajo /suppliers/* (Payables/SupplierPayments no
        // cambian, fuera del alcance explícito de ese ticket).
        suppliersRoutes
            .Should()
            .BeEquivalentTo(
                new[]
                {
                    "/suppliers/management-group",
                    "/suppliers",
                    "/payables/group",
                    "/payables",
                    "/supplier-payments",
                    "/suppliers/credits",
                }
            );
    }

    [Fact]
    public void Navigation_purchases_group_contains_exactly_the_purchase_cycle_screens()
    {
        // MAPA-MENU-ERP-SSOT-01: "Compras" — separado de "suppliers" a su propio módulo de nivel
        // superior. Mismas rutas/permisos/Ids que tenía dentro de "suppliers".
        var navigation = KernelRegistry.Navigation;

        var purchasesRoutes = navigation
            .Where(n => n.GroupCode == "purchases")
            .Select(n => n.RoutePath)
            .ToList();

        purchasesRoutes
            .Should()
            .BeEquivalentTo(
                new[]
                {
                    "/purchases/operation-group",
                    "/purchases",
                    "/purchases/reception",
                    // PURCHASE-RETURNS-REMOVE-FROM-MAIN-MENU-01 — "Devoluciones de compra" ya no es
                    // ítem de menú; la ruta sigue existiendo como acceso técnico/secundario.
                    // PURCHASE-CREDIT-NOTE-ENTRY-SCREEN-DUAL-MODE-01 — listado de notas de crédito de
                    // compra; "Nueva" es un botón dentro de esa pantalla, nunca una entrada de menú propia.
                    "/purchases/credit-notes",
                    "/purchases/reports-group",
                    "/reportes/compras",
                }
            );
    }

    [Fact]
    public void Navigation_expenses_group_contains_exactly_the_expense_cycle_screens()
    {
        // MAPA-MENU-ERP-SSOT-01: "Gastos" — separado de "suppliers" a su propio módulo de nivel
        // superior. Mismas rutas/permisos/Ids que tenía dentro de "suppliers".
        var navigation = KernelRegistry.Navigation;

        var expensesRoutes = navigation
            .Where(n => n.GroupCode == "expenses")
            .Select(n => n.RoutePath)
            .ToList();

        expensesRoutes
            .Should()
            .BeEquivalentTo(
                new[] { "/expenses/group", "/expenses/documents", "/expenses/categories" }
            );
    }

    [Fact]
    public void Navigation_treasury_group_contains_exactly_the_treasury_screens()
    {
        // MAPA-MENU-ERP-SSOT-01: nuevo módulo "Caja y Bancos" — Caja (movida desde "sales") + Bancos
        // (Destinos financieros, movido desde "settings").
        var navigation = KernelRegistry.Navigation;

        var treasuryRoutes = navigation
            .Where(n => n.GroupCode == "treasury")
            .Select(n => n.RoutePath)
            .ToList();

        treasuryRoutes
            .Should()
            .BeEquivalentTo(
                new[]
                {
                    "/treasury/cash/group",
                    "/treasury/cash",
                    // TREASURY-CASH-MOVEMENT-REASONS-ADMIN-03
                    "/treasury/cash/movement-reasons",
                    // ZH-CASH-FUNDING-REQUEST-API-02E-D
                    "/treasury/cash/funding-requests",
                    "/treasury/cash/configuration-group",
                    "/treasury/cash/registers",
                    "/treasury/banks/group",
                    // TREASURY-BANK-ACCOUNTS-01
                    "/treasury/banks/accounts",
                }
            );
    }

    [Fact]
    public void Navigation_cash_funding_requests_lives_under_Caja_with_its_own_permission()
    {
        // ZH-CASH-FUNDING-REQUEST-API-02E-D — bandeja propia bajo Caja (no bajo Cuentas por pagar),
        // visible con caja.funding-requests.view; entregar/rechazar es una acción relacionada.
        var navigation = KernelRegistry.Navigation;
        var item = navigation.Single(n => n.RoutePath == "/treasury/cash/funding-requests");
        var cajaGroup = navigation.Single(n => n.RoutePath == "/treasury/cash/group");

        item.PermissionKey.Should()
            .Be(ERP.Domain.Kernel.Permissions.CajaPermissions.FundingRequestsView);
        item.RelatedActionPermissionKeys.Should()
            .BeEquivalentTo(
                new[] { ERP.Domain.Kernel.Permissions.CajaPermissions.FundingRequestsFulfill }
            );
        item.ParentItemId.Should().Be(cajaGroup.Id);
        item.LabelKey.Should().Be("app.nav.item.caja.fundingRequests");
        cajaGroup
            .PermissionKeysAnyJson.Should()
            .Contain(ERP.Domain.Kernel.Permissions.CajaPermissions.FundingRequestsView);
        navigation
            .Where(n => n.GroupCode == "suppliers")
            .Should()
            .NotContain(n => n.RoutePath.Contains("funding"));
        KernelRegistry
            .Permissions.Should()
            .Contain(
                new[]
                {
                    ERP.Domain.Kernel.Permissions.CajaPermissions.FundingRequestsView,
                    ERP.Domain.Kernel.Permissions.CajaPermissions.FundingRequestsFulfill,
                }
            );
    }

    [Fact]
    public void Navigation_sri_group_contains_exactly_the_electronic_document_screens()
    {
        // MAPA-MENU-ERP-SSOT-01: nuevo módulo "SRI/Comprobantes electrónicos" — Monitor (movido
        // desde "sales") + Facturación electrónica (movida desde "settings").
        var navigation = KernelRegistry.Navigation;

        var sriRoutes = navigation
            .Where(n => n.GroupCode == "sri")
            .Select(n => n.RoutePath)
            .ToList();

        sriRoutes
            .Should()
            .BeEquivalentTo(
                new[]
                {
                    "/sri/electronic-documents/group",
                    "/sri/electronic-documents/monitor",
                    "/sri/configuration/group",
                    "/sri/configuration/electronic-invoicing",
                }
            );
    }

    [Fact]
    public void Navigation_customers_group_contains_exactly_the_customer_cycle_screens()
    {
        // NAVIGATION-OPERATING-CYCLES-03 — el grupo "customers" concentra el ciclo cliente
        // (Clientes + Cuentas por cobrar). No existe pantalla real de "Cobros de clientes"
        // distinta de Cuentas por cobrar — no se inventa.
        var navigation = KernelRegistry.Navigation;

        var customersRoutes = navigation
            .Where(n => n.GroupCode == "customers")
            .Select(n => n.RoutePath)
            .ToList();

        // NAV-HIERARCHY-UNIFY-01: 2 categorías nuevas — Gestión de clientes/Cuentas por cobrar —
        // para que ambas pantallas dejen de quedar sueltas bajo el módulo.
        // URLS-MENU-ALIGNMENT-01: /masterdata/customers -> /customers (Cuentas por cobrar no
        // cambia, fuera del alcance de ese ticket).
        customersRoutes
            .Should()
            .BeEquivalentTo(
                new[]
                {
                    "/customers/management-group",
                    "/customers",
                    "/finance/receivables/group",
                    "/finance/receivables",
                    // CUSTOMER-ADVANCES-V1 CA-F6: dentro de la categoría Cuentas por cobrar.
                    "/finance/customer-advances",
                }
            );
    }

    [Fact]
    public void Navigation_contains_sales_stock_and_purchases_reports_moved_into_their_modules()
    {
        // MENU-MODULE-REORG-01: los 3 reportes salieron del módulo "reports" (retirado) y ahora
        // viven dentro de "Reportes" en su propio módulo de negocio — mismas rutas/permisos.
        var navigation = KernelRegistry.Navigation;

        var salesReport = navigation.SingleOrDefault(n => n.RoutePath == "/reportes/ventas");
        salesReport.Should().NotBeNull("el reporte de ventas debe estar en el menú");
        salesReport!.PermissionKey.Should().Be(ERP.Domain.Kernel.Permissions.SalesPermissions.View);
        salesReport.GroupCode.Should().Be("sales");
        salesReport.ParentItemId.Should().Be(Guid.Parse("e4000000-0000-4000-9000-000000000030"));

        var stockReport = navigation.SingleOrDefault(n => n.RoutePath == "/reportes/stock");
        stockReport.Should().NotBeNull("el reporte de stock debe estar en el menú");
        stockReport!
            .PermissionKey.Should()
            .Be(ERP.Domain.Kernel.Permissions.InventoryPermissions.StockView);
        stockReport.GroupCode.Should().Be("inventory");
        stockReport.ParentItemId.Should().Be(Guid.Parse("e2000000-0000-4000-9000-000000000030"));

        var purchasesReport = navigation.SingleOrDefault(n => n.RoutePath == "/reportes/compras");
        purchasesReport.Should().NotBeNull("el reporte de compras debe estar en el menú");
        purchasesReport!
            .PermissionKey.Should()
            .Be(ERP.Domain.Kernel.Permissions.PurchasePermissions.View);
        // MAPA-MENU-ERP-SSOT-01: "Compras" es ahora su propio módulo de nivel superior, separado
        // de "suppliers" — mismo Id de contenedor, distinto GroupCode.
        purchasesReport.GroupCode.Should().Be("purchases");
        purchasesReport
            .ParentItemId.Should()
            .Be(Guid.Parse("e3000000-0000-4000-9000-000000000030"));

        navigation
            .Should()
            .NotContain(n =>
                n.RoutePath.StartsWith("/reportes/", StringComparison.Ordinal)
                && n.RoutePath != "/reportes/ventas"
                && n.RoutePath != "/reportes/stock"
                && n.RoutePath != "/reportes/compras"
            );
    }

    [Fact]
    public void Navigation_products_module_contains_the_former_inventory_catalog_items()
    {
        // MENU-MODULE-REORG-01: "Productos y servicios" es ahora un módulo propio (antes un
        // contenedor dentro de "inventory") — mismos Ids/rutas/permisos, sin contenedor padre.
        var navigation = KernelRegistry.Navigation;

        // URLS-MENU-ALIGNMENT-01: realineadas bajo /products/* (antes /inventory/* y /catalog/*).
        var productsRoutes = new[]
        {
            "/products/items",
            "/products/item-types",
            "/products/categories",
            "/products/brands",
            "/products/attribute-groups",
            "/products/attribute-definitions",
        };

        // NAV-HIERARCHY-UNIFY-01: ahora se anidan bajo la categoría "Catálogo de productos" — ya no
        // son ítems de primer nivel sueltos bajo el módulo.
        var managementGroupId = Guid.Parse("911bc892-ff7a-43d0-b0ff-ff75a747adbe");
        foreach (var route in productsRoutes)
        {
            var item = navigation.Single(n => n.RoutePath == route);
            item.GroupCode.Should().Be("products", $"'{route}' debe pertenecer al módulo products");
            item.ParentItemId.Should()
                .Be(managementGroupId, $"'{route}' debe estar bajo la categoría Catálogo de productos");
        }

        var productsModule = KernelRegistry.Modules.Single(m => m.Code == "products");
        productsModule.Icon.Should().Be("📦");
    }

    [Fact]
    public void Navigation_sales_and_inventory_expose_their_top_level_containers()
    {
        // NAV-CONSOLIDATION-A01: sales has two containers; inventory keeps configuration.
        var navigation = KernelRegistry.Navigation;

        foreach (var (groupCode, expectedCount) in new[] { ("sales", 2), ("inventory", 3) })
        {
            var containers = navigation
                .Where(n => n.GroupCode == groupCode && n.ParentItemId is null)
                .ToList();

            containers
                .Should()
                .HaveCount(
                    expectedCount,
                    $"'{groupCode}' debe exponer exactamente {expectedCount} contenedores de primer nivel"
                );
        }
    }

    [Fact]
    public void Navigation_sales_orders_has_its_own_permissions_and_does_not_alter_billing()
    {
        // PEDIDOS-VENTA-V1 F1: «Gestión de Ventas» bajo el grupo Ventas, con permisos propios.
        var navigation = KernelRegistry.Navigation;
        var operation = navigation.Single(n => n.RoutePath == "/sales/operation-group");
        var orders = navigation.Single(n => n.RoutePath == "/sales/orders");

        orders.GroupCode.Should().Be("sales");
        orders.ParentItemId.Should().Be(operation.Id);
        orders.LabelKey.Should().Be("app.nav.item.sales.orders");
        orders.PermissionKey.Should().Be(ERP.Domain.Kernel.Permissions.SalesOrderPermissions.View);
        orders.RelatedActionPermissionKeys.Should()
            .Equal(
                "sales.orders.create",
                "sales.orders.update",
                "sales.orders.invoice",
                "sales.orders.selection.release"
            );
        operation.PermissionKeysAnyJson.Should()
            .Contain("sales.view").And.Contain("sales.orders.view");
        KernelRegistry.Permissions.Where(p => p.StartsWith("sales.orders.", StringComparison.Ordinal))
            .Should()
            .BeEquivalentTo(
                [
                    "sales.orders.view",
                    "sales.orders.create",
                    "sales.orders.update",
                    "sales.orders.invoice",
                    "sales.orders.selection.release",
                ],
                "las claves de fases posteriores no se declaran todavía");
        KernelRegistry.AssignablePermissionKeys.Should()
            .Contain(
                [
                    "sales.orders.view",
                    "sales.orders.create",
                    "sales.orders.update",
                    "sales.orders.invoice",
                    "sales.orders.selection.release",
                ]);

        var invoices = navigation.Single(n => n.RoutePath == "/sales");
        invoices.PermissionKey.Should().Be(ERP.Domain.Kernel.Permissions.SalesPermissions.View);
        invoices.RelatedActionPermissionKeys.Should()
            .NotContain(k => k.StartsWith("sales.orders.", StringComparison.Ordinal));
    }

    [Fact]
    public void Navigation_sales_group_follows_operacion_reportes_order()
    {
        // NAV-CONSOLIDATION-A01: sales configuration is removed with its only child.
        var expectedContainerOrder = new[]
        {
            "/sales/operation-group",
            "/sales/reports-group",
        };

        var actualContainerOrder = KernelRegistry
            .Navigation.Where(n => n.GroupCode == "sales" && n.ParentItemId is null)
            .OrderBy(n => n.SortOrder)
            .Select(n => n.RoutePath)
            .ToArray();

        actualContainerOrder.Should().Equal(expectedContainerOrder);

        KernelRegistry
            .Navigation.Should()
            .NotContain(n =>
                n.GroupCode == "sales" && n.RoutePath.StartsWith("/cash", StringComparison.Ordinal)
            );
        KernelRegistry
            .Navigation.Should()
            .NotContain(n =>
                n.GroupCode == "sales" && n.RoutePath == "/electronic-documents/monitor"
            );
    }

    [Fact]
    public void Navigation_treasury_group_follows_caja_bancos_order_with_nested_cash_configuration()
    {
        // MAPA-MENU-ERP-SSOT-01: Caja (movida desde "sales") y Bancos (movido desde "settings")
        // — mismos Ids que tenían en sus módulos de origen.
        var expectedContainerOrder = new[] { "/treasury/cash/group", "/treasury/banks/group" };

        var actualContainerOrder = KernelRegistry
            .Navigation.Where(n => n.GroupCode == "treasury" && n.ParentItemId is null)
            .OrderBy(n => n.SortOrder)
            .Select(n => n.RoutePath)
            .ToArray();

        actualContainerOrder.Should().Equal(expectedContainerOrder);

        var cajaSessions = KernelRegistry.Navigation.Single(n => n.RoutePath == "/treasury/cash");
        cajaSessions.GroupCode.Should().Be("treasury");
        cajaSessions.ParentItemId.Should().Be(Guid.Parse("f5000000-0000-4000-9000-000000000010"));

        var cajaConfigGroupId = Guid.Parse("f5000000-0000-4000-9000-000000000030");
        var cajaRegisters = KernelRegistry.Navigation.Single(n =>
            n.RoutePath == "/treasury/cash/registers"
        );
        cajaRegisters.GroupCode.Should().Be("treasury");
        cajaRegisters.ParentItemId.Should().Be(cajaConfigGroupId);

        var bankAccounts = KernelRegistry.Navigation.Single(n =>
            n.RoutePath == "/treasury/banks/accounts"
        );
        bankAccounts.GroupCode.Should().Be("treasury");
        bankAccounts.ParentItemId.Should().Be(Guid.Parse("f5000000-0000-4000-9000-000000000040"));
    }

    [Fact]
    public void Navigation_operational_preferences_has_only_the_settings_entry()
    {
        var entries = KernelRegistry.Navigation
            .Where(n => n.RoutePath.StartsWith("/settings/operations", StringComparison.Ordinal))
            .ToList();
        entries.Should().ContainSingle();
        entries[0].RoutePath.Should().Be("/settings/operations");
        entries[0].GroupCode.Should().Be("settings");
        entries[0].RelatedActionPermissionKeys.Should().Contain(
            ERP.Domain.Kernel.Permissions.OperationalPreferencesPermissions.Configure);
        entries[0].ParentItemId.Should().Be(Guid.Parse("5ece43ac-3228-445b-9bd8-cf86baef2fa8"));
        KernelRegistry.Navigation.Should().NotContain(n =>
            n.RoutePath == "/sales/configuration-group" || n.RoutePath == "/purchases/configuration-group");
    }

    [Theory]
    [InlineData("/inventory/configuration-group", "/inventory/adjustment-reasons", "inventory.adjustment-reasons.view")]
    [InlineData("/treasury/cash/configuration-group", "/treasury/cash/registers", "caja.view")]
    public void Navigation_remaining_configuration_groups_require_their_child_permission(
        string groupRoute, string childRoute, string permission)
    {
        var group = KernelRegistry.Navigation.Single(n => n.RoutePath == groupRoute);
        var child = KernelRegistry.Navigation.Single(n => n.RoutePath == childRoute);
        child.ParentItemId.Should().Be(group.Id);
        child.PermissionKey.Should().Be(permission);
        System.Text.Json.JsonSerializer.Deserialize<string[]>(group.PermissionKeysAnyJson!)
            .Should().BeEquivalentTo(new[] { permission });
        KernelRegistry.Navigation.Where(n => n.ParentItemId == group.Id)
            .Should().ContainSingle().Which.Should().Be(child);
    }

    [Fact]
    public void Navigation_containers_have_registered_children()
    {
        var navigation = KernelRegistry.Navigation;
        foreach (var group in navigation.Where(n => n.PermissionKey is null))
        {
            var children = navigation.Where(n => n.ParentItemId == group.Id).ToList();
            children.Should().NotBeEmpty($"{group.RoutePath} debe tener hijos");
        }
    }

    [Fact]
    public void Navigation_does_not_contain_retired_financial_destinations_screen()
    {
        // FINANCIAL-DESTINATION-TO-BANK-ACCOUNT-MIGRATION-01: legacy treasury destination y su
        // pantalla fueron retirados — CompanyBankAccount es ahora el único SSOT.
        var navigation = KernelRegistry.Navigation;

        navigation.Should().NotContain(n => n.RoutePath == "/settings/financial-destinations");
        navigation
            .Should()
            .NotContain(n => n.RoutePath == "/treasury/banks/financial-destinations");
    }

    [Fact]
    public void Navigation_contains_admin_access_sessions_and_leaves_other_modules_untouched()
    {
        var navigation = KernelRegistry.Navigation;

        var accessSessions = navigation.SingleOrDefault(n =>
            n.RoutePath == "/admin/access/sessions"
        );
        accessSessions.Should().NotBeNull("sesiones de usuario debe estar en el menú Admin");
        accessSessions!.GroupCode.Should().Be("admin");
        accessSessions
            .PermissionKey.Should()
            .Be(ERP.Domain.Kernel.Permissions.AccessPermissions.SessionsView);
        // ADMIN-SESSIONS-ACTIVITY-POLISH-01: reordenado antes de Actividad (SortOrder 45 → 40).
        // ADMINISTRATION-CLEAN-ACCESS-01: "Asignación de permisos" se insertó en SortOrder 30,
        // corriendo Sesiones/Actividad un paso (40 → 50).
        accessSessions.SortOrder.Should().Be(50);

        navigation.Should().NotContain(n => n.RoutePath == "/rrhh");
    }

    [Fact]
    public void Navigation_contains_settings_communications_email_with_communications_view_permission()
    {
        var navigation = KernelRegistry.Navigation;

        var communicationsEmail = navigation.SingleOrDefault(n =>
            n.RoutePath == "/settings/communications/email"
        );
        communicationsEmail
            .Should()
            .NotBeNull(
                "correo SMTP debe estar en el menú de Configuración (COMMUNICATIONS-SETTINGS-UI-01B)"
            );
        communicationsEmail!.GroupCode.Should().Be("settings");
        communicationsEmail
            .PermissionKey.Should()
            .Be(ERP.Domain.Kernel.Permissions.CommunicationsPermissions.View);
        communicationsEmail.SortOrder.Should().Be(70);
    }

    [Fact]
    public void Navigation_contains_document_sequences_under_settings_document_flows_group()
    {
        // DOCUMENT-SEQUENCES-NAV-01: la pantalla /settings/document-sequences debe ser alcanzable
        // desde Configuración > Documentos > Numeración de documentos con el permiso existente del controller.
        var navigation = KernelRegistry.Navigation;
        var manage = ERP.Domain.Kernel.Permissions.SettingsPermissions.DocumentSequencesManage;

        var group = navigation.Single(n => n.RoutePath == "/settings/document-flows/group");
        group.GroupCode.Should().Be("settings");
        group.PermissionKeysAnyJson.Should().Contain(manage);

        var sequences = navigation.SingleOrDefault(n =>
            n.RoutePath == "/settings/document-sequences"
        );
        sequences
            .Should()
            .NotBeNull("Numeración de documentos debe estar en el menú de Configuración");
        sequences!.GroupCode.Should().Be("settings");
        sequences.ParentItemId.Should().Be(group.Id);
        sequences.PermissionKey.Should().Be(manage);
        KernelRegistry.AssignablePermissionKeys.Should().Contain(manage);
    }

    [Fact]
    public void Navigation_contains_settings_catalogs_banks_with_dedicated_permissions()
    {
        // BANK-CATALOG-01: Configuración > Catálogos > Bancos — permisos dedicados
        // (settings.catalogs.banks.*), no reusa AccountingPermissions/SettingsPermissions
        // genéricos de ningún otro catálogo.
        var navigation = KernelRegistry.Navigation;

        var catalogsGroup = navigation.SingleOrDefault(n =>
            n.RoutePath == "/settings/catalogs/group"
        );
        catalogsGroup
            .Should()
            .NotBeNull("el contenedor Catálogos debe estar en el menú de Configuración");
        catalogsGroup!.GroupCode.Should().Be("settings");
        catalogsGroup.ParentItemId.Should().BeNull();

        var banks = navigation.SingleOrDefault(n => n.RoutePath == "/settings/catalogs/banks");
        banks.Should().NotBeNull("Bancos debe estar en el menú de Configuración > Catálogos");
        banks!.GroupCode.Should().Be("settings");
        banks.ParentItemId.Should().Be(catalogsGroup.Id);
        banks
            .PermissionKey.Should()
            .Be(ERP.Domain.Kernel.Permissions.SettingsPermissions.BanksView);
        banks
            .RelatedActionPermissionKeys.Should()
            .BeEquivalentTo(
                new[]
                {
                    ERP.Domain.Kernel.Permissions.SettingsPermissions.BanksCreate,
                    ERP.Domain.Kernel.Permissions.SettingsPermissions.BanksUpdate,
                    ERP.Domain.Kernel.Permissions.SettingsPermissions.BanksManage,
                }
            );
    }

    [Fact]
    public void Navigation_contains_settings_operational_preferences_with_settings_operations_view_permission()
    {
        var navigation = KernelRegistry.Navigation;

        var operationalPreferences = navigation.SingleOrDefault(n =>
            n.RoutePath == "/settings/operations"
        );
        operationalPreferences
            .Should()
            .NotBeNull(
                "Parámetros generales debe estar en el menú de Configuración (NAV-CONFIG-FIX-01)"
            );
        operationalPreferences!.GroupCode.Should().Be("settings");
        operationalPreferences
            .PermissionKey.Should()
            .Be(ERP.Domain.Kernel.Permissions.OperationalPreferencesPermissions.View);
        operationalPreferences.SortOrder.Should().Be(80);
    }

    [Fact]
    public void Navigation_admin_users_and_roles_use_the_permission_that_actually_gates_the_screen()
    {
        // ADMIN-PERM-ALIGN-01: el ítem de menú debe exigir el mismo permiso que la pantalla/API
        // real, nunca AdminPermissions.UsersView/RolesView (legacy, sin efecto — ver
        // AdminPermissions.cs), para que "aparece en el menú" y "puede entrar" coincidan siempre.
        var navigation = KernelRegistry.Navigation;

        var users = navigation.Single(n => n.RoutePath == "/access/users");
        users
            .PermissionKey.Should()
            .Be(
                ERP.Domain.Kernel.Permissions.AccessPermissions.MembershipsView,
                "el permiso del menú debe coincidir con el que exige CompanyUserMembershipsController"
            );

        var roles = navigation.Single(n => n.RoutePath == "/admin/roles");
        roles
            .PermissionKey.Should()
            .Be(
                ERP.Domain.Kernel.Permissions.AccessPermissions.ProfilesView,
                "el permiso del menú debe coincidir con el que exigen las mutaciones de AccessProfilesController"
            );
    }

    [Fact]
    public void Navigation_and_permissions_no_longer_expose_the_removed_admin_security_matrix()
    {
        // Guard de regresión: una pantalla de administración que no autorizaba nada se retiró;
        // ni su ruta ni sus permisos deben reaparecer en el registro.
        KernelRegistry.Navigation.Should().NotContain(n => n.RoutePath == "/admin/security");
        KernelRegistry.Permissions.Should().NotContain("admin.delegation.view");
        KernelRegistry.Permissions.Should().NotContain("admin.delegation.configure");
        KernelRegistry
            .AssignablePermissionKeys.Should()
            .NotContain(new[] { "admin.delegation.view", "admin.delegation.configure" });
    }

    [Fact]
    public void Navigation_admin_permissions_assignment_item_exists_with_profiles_permission()
    {
        // ADMINISTRATION-CLEAN-ACCESS-01: nueva pantalla, extraída de la sección de permisos que
        // vivía embebida en el formulario de Perfiles. Reutiliza el mismo permiso que ya exigen
        // GET/PUT .../profiles/{id}/permissions en AccessProfilesController — sin permiso nuevo.
        var navigation = KernelRegistry.Navigation;

        var permissionsAssignment = navigation.Single(n => n.RoutePath == "/admin/permissions");
        permissionsAssignment.GroupCode.Should().Be("admin");
        permissionsAssignment
            .PermissionKey.Should()
            .Be(ERP.Domain.Kernel.Permissions.AccessPermissions.ProfilesView);
        permissionsAssignment.SortOrder.Should().Be(30);
        // NAV-HIERARCHY-UNIFY-01: se anida bajo la categoría "Usuarios y roles".
        permissionsAssignment
            .ParentItemId.Should()
            .Be(Guid.Parse("bd7b2326-c77b-4534-ad6f-a7edb19827d6"));
    }

    [Fact]
    public void Navigation_admin_group_has_exactly_five_screens_and_two_categories()
    {
        // ADMINISTRATION-CLEAN-ACCESS-01: Usuarios, Perfiles, Asignación de permisos, Seguridad
        // administrativa, Sesiones de usuario, Actividad — ni más ni menos, y ninguna pantalla
        // visible sin permiso (guard contra rutas huérfanas o NavItems sin gate).
        // NAV-HIERARCHY-UNIFY-01: ahora viven bajo 2 categorías contenedoras (Usuarios y roles /
        // Seguridad) — ninguna queda como ítem plano de primer nivel.
        var adminItems = KernelRegistry.Navigation.Where(n => n.GroupCode == "admin").ToList();

        var screens = adminItems.Where(n => n.PermissionKey != null).ToList();
        var categories = adminItems.Where(n => n.PermissionKey is null).ToList();

        screens.Should().HaveCount(5);
        screens
            .Should()
            .OnlyContain(
                n => n.ParentItemId != null,
                "ninguna pantalla debe quedar suelta bajo el módulo"
            );
        categories.Should().HaveCount(2);
        categories
            .Should()
            .OnlyContain(
                n => n.ParentItemId == null,
                "las categorías son el único nivel de primer orden"
            );
    }

    [Fact]
    public void Navigation_admin_group_has_no_companies_screen()
    {
        KernelRegistry
            .Navigation.Where(n => n.GroupCode == "admin")
            .Should()
            .NotContain(n => n.RoutePath == "/companies");
    }

    [Fact]
    public void Navigation_admin_group_follows_the_requested_menu_order()
    {
        // ADMIN-SESSIONS-ACTIVITY-POLISH-01 / ADMINISTRATION-CLEAN-ACCESS-01: Usuarios, Perfiles,
        // Asignación de permisos, Sesiones de usuario, Actividad — en
        // ese orden. NAV-HIERARCHY-UNIFY-01: ahora agrupadas en 2 categorías (Usuarios y roles /
        // Seguridad); se verifica el orden dentro de cada categoría por separado.
        var usersRolesGroupId = Guid.Parse("bd7b2326-c77b-4534-ad6f-a7edb19827d6");
        var securityGroupId = Guid.Parse("09671d4f-1687-44cd-8d26-c8f0c245957b");

        var usersRolesOrder = KernelRegistry
            .Navigation.Where(n => n.GroupCode == "admin" && n.ParentItemId == usersRolesGroupId)
            .OrderBy(n => n.SortOrder)
            .Select(n => n.RoutePath)
            .ToArray();
        usersRolesOrder.Should().Equal("/access/users", "/admin/roles", "/admin/permissions");

        var securityOrder = KernelRegistry
            .Navigation.Where(n => n.GroupCode == "admin" && n.ParentItemId == securityGroupId)
            .OrderBy(n => n.SortOrder)
            .Select(n => n.RoutePath)
            .ToArray();
        securityOrder
            .Should()
            .Equal("/admin/access/sessions", "/admin/activity");

        var topLevelOrder = KernelRegistry
            .Navigation.Where(n => n.GroupCode == "admin" && n.ParentItemId is null)
            .OrderBy(n => n.SortOrder)
            .Select(n => n.RoutePath)
            .ToArray();
        topLevelOrder.Should().Equal("/access/users-roles-group", "/admin/security-group");
    }

    [Fact]
    public void Permissions_and_routes_have_no_legacy_module_fragments()
    {
        var keys = KernelRegistry
            .Permissions.Concat(KernelRegistry.Navigation.Select(n => n.RoutePath))
            .Concat(KernelRegistry.Modules.Select(m => m.Code));

        foreach (var key in keys)
        {
            foreach (var fragment in LegacyFragments)
            {
                key.Should()
                    .NotContain(
                        fragment,
                        $"'{key}' no debe contener el fragmento legacy '{fragment}'"
                    );
            }
        }
    }

    [Fact]
    public void Navigation_contains_accounting_journal_entries_chart_of_accounts_and_reports_as_independent_items()
    {
        // ACCOUNTING-MODULE-MENU-STRUCTURE-FIX-10D: reemplaza el ítem único "Contabilidad" (hub
        // de tarjetas, ACCOUNTING-NAV-VISIBILITY-FIX-10C) por tres ítems planos independientes —
        // mismo criterio que ProductsModule. El hub /accounting sigue existiendo como landing
        // opcional, pero ya no es la única navegación del módulo: el menú expone las 3 pantallas
        // reales directamente, cada una con su propia ruta ya implementada.
        var navigation = KernelRegistry.Navigation;
        var accountingPermission = ERP.Domain.Kernel.Permissions.AccountingPermissions.View;

        var journalEntries = navigation.SingleOrDefault(n =>
            n.RoutePath == "/accounting/journal-entries"
        );
        journalEntries.Should().NotBeNull("Asientos contables debe estar en el menú principal");
        journalEntries!.GroupCode.Should().Be("accounting");
        journalEntries.PermissionKey.Should().Be(accountingPermission);

        var chartOfAccounts = navigation.SingleOrDefault(n =>
            n.RoutePath == "/accounting/chart-of-accounts"
        );
        chartOfAccounts.Should().NotBeNull("Plan de cuentas debe estar en el menú principal");
        chartOfAccounts!.GroupCode.Should().Be("accounting");
        chartOfAccounts.PermissionKey.Should().Be(accountingPermission);

        var reports = navigation.SingleOrDefault(n => n.RoutePath == "/accounting/reports");
        reports.Should().NotBeNull("Reportes debe estar en el menú principal");
        reports!.GroupCode.Should().Be("accounting");
        reports.PermissionKey.Should().Be(accountingPermission);

        // El hub de tarjetas ya no se registra como ítem de menú — sigue existiendo como
        // página React (AccountingHubPage.tsx, alcanzable por URL directa), pero no aparece en
        // el menú lateral: la navegación real ahora entra por los 3 ítems de arriba.
        navigation.Should().NotContain(n => n.RoutePath == "/accounting");
    }

    [Fact]
    public void Modules_contains_accounting_module()
    {
        var modules = KernelRegistry.Modules;

        modules.Should().Contain(m => m.Code == "accounting");
    }

    // ── ADMIN-PERMISSIONS-SSOT-KERNEL-02 ────────────────────────────────────────────────

    [Fact]
    public void AssignablePermissionKeys_is_a_subset_of_the_full_permissions_registry()
    {
        // El catálogo de permisos asignables (menú + acciones relacionadas) nunca debe exponer
        // una clave que no exista realmente en KernelRegistry.Permissions.
        var allPermissions = new HashSet<string>(
            KernelRegistry.Permissions,
            StringComparer.Ordinal
        );

        KernelRegistry
            .AssignablePermissionKeys.Should()
            .OnlyContain(k => allPermissions.Contains(k));
    }

    [Fact]
    public void AssignablePermissionKeys_contains_every_navitem_permission_with_a_real_permission_key()
    {
        // Completitud: todo NavItem con Permission propio (no contenedor OR) debe estar
        // representado en el set — garantiza que un [NavItem] nuevo aparece automáticamente en
        // el catálogo sin tocar el handler que lo construye.
        var itemPermissions = KernelRegistry
            .Navigation.Where(n => n.PermissionKey is not null)
            .Select(n => n.PermissionKey!);

        foreach (var key in itemPermissions)
            KernelRegistry.AssignablePermissionKeys.Should().Contain(key);
    }

    [Fact]
    public void Navigation_supplier_payments_declares_create_and_reverse_as_related_actions()
    {
        // Ejemplo literal del ticket: supplier-payments.view viene del NavItem;
        // supplier-payments.create y .reverse deben aparecer como acciones relacionadas.
        var item = KernelRegistry.Navigation.Single(n => n.RoutePath == "/supplier-payments");

        item.PermissionKey.Should()
            .Be(ERP.Domain.Kernel.Permissions.SupplierPaymentsPermissions.View);
        item.RelatedActionPermissionKeys.Should()
            .BeEquivalentTo(
                new[]
                {
                    ERP.Domain.Kernel.Permissions.SupplierPaymentsPermissions.Create,
                    ERP.Domain.Kernel.Permissions.SupplierPaymentsPermissions.Reverse,
                }
            );
    }

    [Fact]
    public void Navigation_items_without_a_direct_permission_only_use_the_OR_container_pattern()
    {
        // Cada NavItem debe tener algún gate de permiso: o un Permission propio, o un
        // PermissionsAnyCsv (contenedor visual). Nunca ninguno de los dos.
        KernelRegistry
            .Navigation.Should()
            .OnlyContain(n =>
                n.PermissionKey != null || !string.IsNullOrEmpty(n.PermissionKeysAnyJson)
            );
    }

    [Fact]
    public void No_screen_with_a_real_permission_is_a_top_level_item_in_the_migrated_modules()
    {
        // NAV-HIERARCHY-UNIFY-01: en suppliers/customers/products/accounting/settings/admin,
        // todo ítem de primer nivel del módulo (ParentItemId == null) debe ser una categoría
        // contenedora (sin Permission propio) — ninguna pantalla real puede quedar suelta
        // directamente bajo el módulo. sales/inventory ya cumplían esta regla antes de este
        // ticket (ver Navigation_sales_and_inventory_expose_their_top_level_containers).
        var migratedModules = new[]
        {
            "suppliers",
            "customers",
            "products",
            "accounting",
            "settings",
            "admin",
            "employees",
        };

        var strayScreens = KernelRegistry
            .Navigation.Where(n =>
                migratedModules.Contains(n.GroupCode)
                && n.ParentItemId == null
                && n.PermissionKey != null
            )
            .Select(n => n.RoutePath)
            .ToList();

        strayScreens
            .Should()
            .BeEmpty(
                "ninguna pantalla real debe quedar suelta directamente bajo el módulo (debe vivir dentro de una categoría)"
            );
    }

    [Fact]
    public void Navigation_employees_module_sits_after_suppliers_with_its_two_screens()
    {
        // EMP-E7 (contrato Empleados V1 §18): módulo propio, contenedor visible con cualquiera de
        // los dos permisos de consulta y cada pantalla con el suyo.
        var module = KernelRegistry.Modules.Single(m => m.Code == "employees");
        var suppliers = KernelRegistry.Modules.Single(m => m.Code == "suppliers");
        var purchases = KernelRegistry.Modules.Single(m => m.Code == "purchases");
        module.SortOrder.Should().Be(25).And.BeGreaterThan(suppliers.SortOrder).And.BeLessThan(purchases.SortOrder);

        var items = KernelRegistry.Navigation.Where(n => n.GroupCode == "employees").ToList();
        var container = items.Single(n => n.PermissionKey is null);
        container.ParentItemId.Should().BeNull();
        container.PermissionKeysAnyJson.Should()
            .Contain(ERP.Domain.Kernel.Permissions.EmployeesPermissions.View)
            .And.Contain(ERP.Domain.Kernel.Permissions.EmployeesPermissions.CatalogsView);

        var screens = items.Where(n => n.PermissionKey is not null).ToList();
        screens.Select(n => (n.RoutePath, n.PermissionKey)).Should().BeEquivalentTo(
            new[]
            {
                ("/employees", ERP.Domain.Kernel.Permissions.EmployeesPermissions.View),
                ("/employees/catalogs", ERP.Domain.Kernel.Permissions.EmployeesPermissions.CatalogsView),
            });
        screens.Should().OnlyContain(n => n.ParentItemId == container.Id);
    }

    [Fact]
    public void Known_legacy_permissions_are_never_assignable_via_the_catalog()
    {
        // admin.roles.view / admin.users.view (legacy documentados), logistics.carriers.view y
        // finance.delete (huérfanos, sin NavItem ni controller real) no deben colarse en el
        // catálogo — por construcción, ya que nada los referencia desde un NavItem ni desde
        // RelatedActionPermissionsCsv.
        var legacyKeys = new[]
        {
            "admin.roles.view",
            "admin.users.view",
            "logistics.carriers.view",
            "finance.delete",
        };

        foreach (var key in legacyKeys)
            KernelRegistry.AssignablePermissionKeys.Should().NotContain(key);
    }
}
