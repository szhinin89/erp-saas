using ERP.Application.Access.Authorization;
using ERP.Application.Common;
using ERP.Application.Common.Services;
using ERP.Application.Items.Commercial;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Companies.UseCases.PrecisionPolicy;
using ERP.Application.Modules.Labels;
using ERP.Application.Modules.Pricing.DTOs;
using ERP.Application.Modules.Pricing.Services;
using ERP.Application.Modules.Sales.Commercial;
using ERP.Application.Modules.Sales.Services;
using ERP.Application.Modules.Sales.UseCases;
using ERP.Application.Tests.TestSupport;
using ERP.Domain.Kernel.Permissions;
using ERP.Domain.Modules.Company.Interfaces;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Items.ValueObjects;
using ERP.Domain.Modules.Labels.ValueObjects;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.SriCatalogs.Enums;
using FluentAssertions;
using Moq;

namespace ERP.Application.Tests.Labels;

/// <summary>LABELS-L3-C.1 — fachadas de lectura de Ítems/Sales y proveedor comercial de Labels.</summary>
public sealed class LabelCommercialDataTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Guid User = Guid.NewGuid();
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly EffectivePrecisionPolicyDto Policy =
        new("StandardCommercial", 2, 4, 4, 2, 6, 6, 6, 0.01m, false, null, null, 2, 2, 2, 2, 2, 2);

    private readonly Mock<IItemRepository> repository = new(MockBehavior.Strict);
    private readonly Mock<IItemCatalogRepository> catalog = new(MockBehavior.Strict);
    private readonly Mock<IPricingResolver> pricing = new(MockBehavior.Strict);
    private readonly Mock<ISriTaxResolver> taxes = new();
    private readonly Mock<ICompanySpecialTaxResponsibilityRepository> responsibility = new();
    private readonly Mock<ICompanyPrecisionPolicyProvider> precision = new();
    private readonly Mock<ICurrentTenant> tenant = new();
    private readonly Mock<ICurrentCompany> company = new();
    private readonly List<Item> items = [];

    public LabelCommercialDataTests()
    {
        tenant.SetupGet(x => x.TenantId).Returns(Tenant);
        company.SetupGet(x => x.CompanyId).Returns(Company);
        precision.Setup(x => x.GetEffectiveAsync(It.IsAny<CancellationToken>())).ReturnsAsync(Policy);
        responsibility.Setup(x => x.GetResponsibleSriTaxCategoryCodesAsync(Company, Tenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(["3", "5"]);
        taxes.Setup(x => x.GetVatRateWithNameAsync("4", It.IsAny<CancellationToken>())).ReturnsAsync(new TaxRateResult(15m, "IVA 15%"));
        taxes.Setup(x => x.GetIrbpnrCatalogEntryAsync("5001", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SriTaxCatalogEntry("5001", "IRBPNR", null, 0.02m, SriTaxCalculationType.Specific));
        taxes.Setup(x => x.GetIceCatalogEntryAsync("3053", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SriTaxCatalogEntry("3053", "ICE específico", null, 0.10m, SriTaxCalculationType.Specific));
        repository.Setup(x => x.GetByIdsWithCommercialIdentityAsync(It.IsAny<IReadOnlyCollection<Guid>>(), Tenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<Guid> ids, Guid _, CancellationToken _) => items.Where(i => ids.Contains(i.Id)).ToList());
    }

    // ── Datos ───────────────────────────────────────────────────────────────────────────

    private Item Product(string sku, decimal? price = 1.25m, Guid? brandId = null, bool forSale = true,
        string? ice = null, string? irbpnr = null, string? barcode = "0012345678905", string barcodeType = "EAN13")
    {
        var item = Item.Create(Tenant, sku, $"Nombre {sku}", $"Descripción {sku}", Guid.NewGuid(), "UNIT",
            ItemTaxConfig.Create("4", "4"), ItemSaleConfig.Create(isForSale: forSale), ItemStockConfig.Create(), Actor,
            brandId: brandId, baseSalePrice: price, companyId: Company);
        var variant = item.AddVariant([], sku, 0, Actor);
        if (barcode is not null)
            variant.AddBarcode(barcode, barcodeType, Tenant, Actor, isPrimary: true);
        item.ReplacePackagingLevels([
            ("Unidad", 1, 1m, "UNIT", null, null, true, true, true),
            ("Caja x12", 2, 12m, "CAJA", "7861234567897", null, false, false, false),
        ], Actor);
        var special = new List<(string, string)>();
        if (ice is not null) special.Add(("3", ice));
        if (irbpnr is not null) special.Add(("5", irbpnr));
        if (special.Count > 0) item.ReplaceSpecialTaxConfigurations(special, Actor);
        items.Add(item);
        return item;
    }

    private static Guid Box(Item item) => item.PackagingLevels.Single(p => !p.IsBaseUnit).Id;
    private static Guid Unit(Item item) => item.PackagingLevels.Single(p => p.IsBaseUnit).Id;

    private static PricingResult Price(Item item, decimal unitPrice, Guid? listId = null) =>
        new(item.Id, listId, listId is null ? "PVP" : "MAYOR", "Lista", "USD", unitPrice, null, unitPrice);

    /// <summary>Sin precio propio de presentación: el proporcional oficial (Caja x12). Ausente = ítem sin precio base.</summary>
    private static IReadOnlyDictionary<PresentationPriceKey, Result<PresentationPricingResult>> Proportional(
        IReadOnlyCollection<PresentationPriceKey> keys, IEnumerable<PricingResult> prices) =>
        PresentationPricingTestDouble.Proportional(new(keys), prices.ToDictionary(p => p.ItemId), presentationFactor: 12m);

    private void DefaultPrices(params (Item Item, decimal Price)[] values) =>
        pricing.Setup(x => x.ResolveManyPresentationsAsync(It.IsAny<PresentationPricingBatchContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PresentationPricingBatchContext batch, CancellationToken _) =>
                Proportional(batch.Presentations, values.Select(v => Price(v.Item, v.Price))));

    /// <summary>Precio neto propio de cada presentación, sin relación con el precio base ni el factor.</summary>
    private static IReadOnlyDictionary<PresentationPriceKey, Result<PresentationPricingResult>> Own(
        Guid? listId, params (Item Item, Guid? Level, decimal Net)[] values) =>
        values.ToDictionary(v => new PresentationPriceKey(v.Item.Id, v.Level), v => Result<PresentationPricingResult>.Success(
            new(v.Item.Id, v.Level, 1.25m, v.Level is null ? 1m : 12m, v.Net, listId, "LISTA", "Lista", "USD", null,
                listId is null ? PresentationPriceOrigin.GeneralPresentationPrice : PresentationPriceOrigin.ListPresentationPrice,
                null, null, listId is null ? v.Net : null)));

    private ItemCommercialIdentityReader ItemsReader() => new(repository.Object, catalog.Object, tenant.Object);

    private SalesPresentationPriceReader PriceReader() => new(repository.Object, pricing.Object, taxes.Object,
        responsibility.Object, precision.Object, tenant.Object, company.Object);

    /// <summary>La misma línea que construye la factura para la presentación, calculada por su motor oficial.</summary>
    private async Task<decimal> InvoiceTotal(decimal unitPrice, decimal factor, string? ice, string? irbpnr)
    {
        var line = SalesInvoiceDetail.Create(Guid.NewGuid(), Tenant, "Línea", 1m, unitPrice, "4", "CAJA",
            iceCode: ice, conversionFactor: factor, baseUomCode: "UNIT");
        (await SalesLineTaxResolver.ResolveTaxesAsync(line, taxes.Object, irbpnr, default)).Should().BeNull();
        return SalesInvoiceDetail.CalculateDocument([line], SalesFiscalScale.From(Policy)).Total;
    }

    // ── Ítems ───────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Items_resolves_base_unit_and_active_presentation_in_order_with_one_batch_read()
    {
        var brand = Brand.Create(Tenant, Company, "ACME", "Acme", Actor);
        catalog.Setup(x => x.GetBrandsAsync(Tenant, It.IsAny<CancellationToken>())).ReturnsAsync([brand]);
        var a = Product("A-1", brandId: brand.Id);
        var b = Product("B-1");
        var refs = new ItemSelectionReference[] { new(b.Id, null, Box(b)), new(a.Id, null, null), new(a.Id, a.Variants[0].Id, Unit(a)), new(b.Id, null, Box(b)) };

        var result = await ItemsReader().ReadAsync(refs, includeBrand: true, default);

        result.Select(r => r.Identity!.ItemId).Should().Equal(b.Id, a.Id, a.Id, b.Id);
        var unit = result[1].Identity!;
        unit.Should().BeEquivalentTo(new { Name = "Nombre A-1", Sku = "A-1", Brand = "Acme", PresentationName = "Unidad", BaseQuantity = 1m, PackagingLevelId = (Guid?)null });
        unit.Barcode.Should().Be(new ItemRegisteredBarcode("0012345678905", "EAN13"));
        result[2].Identity!.Barcode!.Value.Should().Be("0012345678905");
        result[0].Identity!.Should().BeEquivalentTo(new { PresentationName = "Caja x12", BaseQuantity = 12m, Brand = (string?)null });
        repository.Verify(x => x.GetByIdsWithCommercialIdentityAsync(
            It.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 2), Tenant, It.IsAny<CancellationToken>()), Times.Once);
        catalog.Verify(x => x.GetBrandsAsync(Tenant, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Items_rejects_foreign_inactive_and_incompatible_references_explicitly()
    {
        var a = Product("A-2");
        var b = Product("B-2");
        var inactive = Product("C-2");
        inactive.Disable(Actor);
        var disabledBox = Product("D-2");
        disabledBox.PackagingLevels.Single(p => !p.IsBaseUnit).Disable(Actor);
        var refs = new ItemSelectionReference[]
        {
            new(Guid.NewGuid(), null, null),            // otra empresa/tenant o inexistente: mismo rechazo
            new(inactive.Id, null, null),
            new(a.Id, b.Variants[0].Id, null),           // variante de otro producto
            new(a.Id, null, Box(b)),                     // presentación de otro producto
            new(disabledBox.Id, null, Box(disabledBox)), // presentación inactiva
        };

        var result = await ItemsReader().ReadAsync(refs, includeBrand: false, default);

        result.Should().OnlyContain(r => r.Identity == null && r.Error != null);
        result[0].Error.Should().Be(ItemCommercialIdentityReader.NotFound);
        result[1].Error.Should().Contain("inactivo");
        result[2].Error.Should().Contain("variante");
        result[3].Error.Should().Contain("presentación");
        result[4].Error.Should().Contain("presentación");
        catalog.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Items_never_substitutes_the_unit_barcode_for_a_presentation_nor_infers_its_symbology()
    {
        var item = Product("A-3");
        var result = (await ItemsReader().ReadAsync([new(item.Id, null, Box(item))], false, default)).Single().Identity!;
        result.Barcode.Should().BeNull();
        result.BarcodeIssue.Should().Contain("tipo registrado");
    }

    [Fact]
    public async Task Items_does_not_pick_an_arbitrary_barcode_and_ignores_the_no_brand_sentinel()
    {
        var none = Brand.CreateSystemSeeded(Tenant, Company, Brand.NoAplicaCode, "No aplica", Actor);
        catalog.Setup(x => x.GetBrandsAsync(Tenant, It.IsAny<CancellationToken>())).ReturnsAsync([none]);
        var item = Product("A-4", brandId: none.Id, barcode: null);
        item.Variants[0].AddBarcode("ABC-1", "Code128", Tenant, Actor);
        item.Variants[0].AddBarcode("ABC-2", "Code128", Tenant, Actor);
        var result = (await ItemsReader().ReadAsync([new(item.Id, null, null)], true, default)).Single().Identity!;
        result.Brand.Should().BeNull();
        result.Barcode.Should().BeNull();
        result.BarcodeIssue.Should().Contain("ninguno principal");
    }

    // ── Precio ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Price_distinguishes_a_valid_zero_price_from_an_absent_price()
    {
        var free = Product("Z-1", price: 0m);
        var missing = Product("Z-2", price: null);
        DefaultPrices((free, 0m)); // el resolver oficial falla para ítems sin BaseSalePrice

        var result = await PriceReader().ReadAsync([new(free.Id, null), new(missing.Id, null)], null, default);

        result[0].Price.Should().Be(new SalesPresentationPrice(0m, "USD"));
        result[1].Price.Should().BeNull();
        result[1].Error.Should().Be(SalesPresentationPriceReader.MissingPrice);
    }

    [Fact]
    public async Task Presentation_price_follows_ADR_053_and_matches_the_official_invoice_line_with_specific_taxes()
    {
        var item = Product("P-1", irbpnr: "5001");
        DefaultPrices((item, 1.25m));

        var result = await PriceReader().ReadAsync([new(item.Id, Box(item)), new(item.Id, null)], null, default);

        var presentationUnitPrice = SalesLineCommercialRules.PresentationUnitPrice(1.25m, 12m, Policy.SalesUnitPriceDecimals);
        var box = result[0].Price!.Total;
        box.Should().Be(await InvoiceTotal(presentationUnitPrice, 12m, null, "5001"));
        result[1].Price!.Total.Should().Be(await InvoiceTotal(1.25m, 1m, null, "5001"));
        // IRBPNR por cada unidad base de la caja; nunca el PVP final de la unidad × factor.
        box.Should().NotBe(result[1].Price!.Total * 12m);
    }

    [Fact]
    public async Task Base_unit_price_matches_the_official_sale_price_quotation_including_specific_ice()
    {
        var item = Product("P-2", ice: "3053", irbpnr: "5001");
        DefaultPrices((item, 3.40m));
        var official = await new QuoteSaleUnitPriceHandler(taxes.Object, responsibility.Object, precision.Object,
            tenant.Object, company.Object).Handle(new([new("4", "3053", "5001", 3.40m, null)]), default);

        var result = await PriceReader().ReadAsync([new(item.Id, null)], null, default);

        official.IsSuccess.Should().BeTrue(official.Error);
        official.Value!.Single().IceAmount.Should().BePositive();
        result.Single().Price!.Total.Should().Be(official.Value!.Single().Total);
    }

    [Fact]
    public async Task Special_taxes_apply_only_when_the_company_is_responsible()
    {
        responsibility.Setup(x => x.GetResponsibleSriTaxCategoryCodesAsync(Company, Tenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<string>());
        var item = Product("P-3", irbpnr: "5001");
        DefaultPrices((item, 1.25m));
        var result = await PriceReader().ReadAsync([new(item.Id, null)], null, default);
        result.Single().Price!.Total.Should().Be(await InvoiceTotal(1.25m, 1m, null, null));
        taxes.Verify(x => x.GetIrbpnrCatalogEntryAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Own_presentation_prices_are_quoted_as_resolved_without_multiplying_by_the_factor_again(bool explicitList)
    {
        Guid? listId = explicitList ? Guid.NewGuid() : null;
        var item = Product("O-1", ice: "3053", irbpnr: "5001");
        var free = Product("O-2");
        var prices = Own(listId, (item, Box(item), 11.40m), (item, null, 1.10m), (free, Box(free), 0m));
        if (listId is { } list)
            pricing.Setup(x => x.ResolveManyPresentationsForPriceListAsync(It.IsAny<IReadOnlyCollection<PresentationPriceKey>>(), list,
                It.IsAny<CancellationToken>())).ReturnsAsync(prices);
        else
            pricing.Setup(x => x.ResolveManyPresentationsAsync(It.IsAny<PresentationPricingBatchContext>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(prices);

        var result = await PriceReader().ReadAsync(
            [new(item.Id, Box(item)), new(free.Id, Box(free)), new(item.Id, null), new(item.Id, Box(item))], listId, default);

        // Impuestos específicos por las 12 unidades base; el precio neto, tal como se resolvió.
        var box = await InvoiceTotal(11.40m, 12m, "3053", "5001");
        result.Select(r => r.Price!.Total).Should().Equal(box, 0m, await InvoiceTotal(1.10m, 1m, "3053", "5001"), box);
    }

    [Fact]
    public async Task Invalid_presentations_and_resolution_errors_affect_only_their_own_reference()
    {
        var item = Product("E-1");
        var other = Product("E-2");
        var failing = Product("E-3");
        var disabled = Product("E-4");
        disabled.PackagingLevels.Single(p => !p.IsBaseUnit).Disable(Actor);
        var prices = Own(null, (item, null, 1.25m)).ToDictionary();
        prices[new(failing.Id)] = Result<PresentationPricingResult>.ValidationFailure("Precio no resoluble.");
        pricing.Setup(x => x.ResolveManyPresentationsAsync(It.IsAny<PresentationPricingBatchContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(prices);

        var result = await PriceReader().ReadAsync([new(item.Id, Box(other)), new(disabled.Id, Box(disabled)), new(failing.Id, null),
            new(Guid.NewGuid(), null), new(item.Id, null)], null, default);

        result.Take(4).Should().OnlyContain(r => r.Price == null);
        result[0].Error.Should().Contain("no pertenece al ítem o está inactiva");
        result[1].Error.Should().Contain("no pertenece al ítem o está inactiva");
        result[2].Error.Should().Be("Precio no resoluble.");
        result[3].Error.Should().Contain("no existe en la empresa");
        result[4].Error.Should().BeNull();
    }

    [Fact]
    public async Task Default_list_is_resolved_in_one_batch_and_tax_catalog_once_per_code()
    {
        var products = Enumerable.Range(0, 5).Select(i => Product($"N-{i}", irbpnr: "5001")).ToArray();
        DefaultPrices(products.Select(p => (p, 1.25m)).ToArray());
        var refs = products.SelectMany(p => new SalesPresentationPriceReference[] { new(p.Id, null), new(p.Id, Box(p)), new(p.Id, null) }).ToArray();

        var result = await PriceReader().ReadAsync(refs, null, default);

        result.Should().HaveCount(15).And.OnlyContain(r => r.Price != null);
        pricing.Verify(x => x.ResolveManyPresentationsAsync(
            It.Is<PresentationPricingBatchContext>(c => c.Presentations.Count == 10 && c.CustomerId == null),
            It.IsAny<CancellationToken>()), Times.Once);
        pricing.VerifyNoOtherCalls();
        repository.Verify(x => x.GetByIdsWithCommercialIdentityAsync(It.IsAny<IReadOnlyCollection<Guid>>(), Tenant,
            It.IsAny<CancellationToken>()), Times.Once);
        taxes.Verify(x => x.GetVatRateWithNameAsync("4", It.IsAny<CancellationToken>()), Times.Once);
        taxes.Verify(x => x.GetIrbpnrCatalogEntryAsync("5001", It.IsAny<CancellationToken>()), Times.Once);
        responsibility.Verify(x => x.GetResponsibleSriTaxCategoryCodesAsync(Company, Tenant, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Explicit_list_is_resolved_in_one_batch_preserving_the_official_result()
    {
        var listId = Guid.NewGuid();
        var a = Product("L-1");
        var b = Product("L-2", price: null);
        pricing.Setup(x => x.ResolveManyPresentationsForPriceListAsync(It.IsAny<IReadOnlyCollection<PresentationPriceKey>>(), listId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<PresentationPriceKey> keys, Guid _, CancellationToken _) =>
                Proportional(keys, [Price(a, 0.99m, listId)]));

        var result = await PriceReader().ReadAsync([new(a.Id, null), new(b.Id, null), new(a.Id, Box(a))], listId, default);

        result[0].Price!.Total.Should().Be(await InvoiceTotal(0.99m, 1m, null, null));
        result[1].Error.Should().Be(SalesPresentationPriceReader.MissingPrice);
        result[2].Price!.Total.Should().Be(await InvoiceTotal(
            SalesLineCommercialRules.PresentationUnitPrice(0.99m, 12m, 2), 12m, null, null));
        pricing.Verify(x => x.ResolveManyPresentationsForPriceListAsync(
            It.Is<IReadOnlyCollection<PresentationPriceKey>>(keys => keys.Count == 3), listId, It.IsAny<CancellationToken>()), Times.Once);
        pricing.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Price_is_not_quoted_for_products_not_for_sale()
    {
        var item = Product("S-1", forSale: false);
        DefaultPrices();
        var result = await PriceReader().ReadAsync([new(item.Id, null)], null, default);
        result.Single().Error.Should().Contain("no está habilitado para venta");
        pricing.VerifyNoOtherCalls();
    }

    // ── Proveedor Labels ────────────────────────────────────────────────────────────────

    private readonly Mock<IItemCommercialIdentityReader> itemsFacade = new(MockBehavior.Strict);
    private readonly Mock<ISalesPresentationPriceReader> pricesFacade = new(MockBehavior.Strict);
    private readonly Mock<ILabelLogoSource> logos = new(MockBehavior.Strict);
    private readonly Mock<IRuntimePermissionAuthorizer> authorizer = new();
    private readonly Mock<ILabelBarcodeEncoder> encoder = new();
    private readonly HashSet<string> granted = [LabelsPermissions.Generate, InventoryPermissions.ItemsView, PricingPermissions.View];

    private LabelCommercialDataProvider Provider()
    {
        var context = new Mock<IOperationalContext>();
        context.SetupGet(x => x.IsAuthenticated).Returns(true);
        context.SetupGet(x => x.HasTenant).Returns(true);
        context.SetupGet(x => x.HasCompany).Returns(true);
        context.SetupGet(x => x.TenantId).Returns(Tenant);
        context.SetupGet(x => x.CompanyId).Returns(Company);
        context.SetupGet(x => x.UserId).Returns(User);
        context.SetupGet(x => x.Role).Returns("User");
        authorizer.Setup(x => x.IsAuthorizedAsync(It.IsAny<string>(), User, "User", It.IsAny<CancellationToken>()))
            .ReturnsAsync((string key, Guid _, string _, CancellationToken _) => granted.Contains(key));
        var fonts = new Mock<ILabelFontCatalog>();
        fonts.SetupGet(x => x.Families).Returns(["Arial"]);
        return new(context.Object, authorizer.Object, fonts.Object, itemsFacade.Object, pricesFacade.Object, logos.Object, encoder.Object);
    }

    private static string Definition(params string[] parts)
    {
        var elements = parts.Select((part, i) =>
        {
            var common = $"\"id\":\"{Guid.NewGuid()}\",\"xMm\":0,\"yMm\":{i * 10},\"widthMm\":40,\"heightMm\":8";
            return part switch
            {
                "Barcode" => $"{{{common},\"type\":\"Barcode\",\"field\":\"barcode.value\",\"showText\":false}}",
                "Logo" => $"{{{common},\"type\":\"Logo\"}}",
                "Line" => $"{{{common},\"type\":\"Line\",\"strokeMm\":0.2,\"orientation\":\"Horizontal\"}}",
                _ => $"{{{common},\"type\":\"Text\",\"field\":\"{part}\",\"fontFamily\":\"Arial\",\"fontSizePt\":8,\"alignment\":\"Left\",\"bold\":false,\"overflow\":\"{(part == "price.final" ? "Reject" : "Wrap")}\"}}",
            };
        });
        return $"{{\"schemaVersion\":1,\"widthMm\":60,\"heightMm\":{Math.Max(10, parts.Length * 10)},\"elements\":[{string.Join(",", elements)}]}}";
    }

    private static ItemCommercialIdentity Identity(Guid itemId, ItemRegisteredBarcode? barcode = null, string? issue = null) =>
        new(itemId, Guid.NewGuid(), null, "Nombre", "SKU-1", "Marca", "Unidad", 1m, barcode, issue);

    private static LabelCommercialSelection Row(Guid? item = null, int copies = 1) =>
        new(Guid.NewGuid(), item ?? Guid.NewGuid(), null, null, copies);

    [Fact]
    public async Task Template_without_price_or_barcode_resolves_only_its_fields_without_price_access()
    {
        granted.Remove(PricingPermissions.View);
        var rows = new[] { Row(copies: 3), Row() };
        itemsFacade.Setup(x => x.ReadAsync(It.IsAny<IReadOnlyList<ItemSelectionReference>>(), false, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<ItemSelectionReference> refs, bool _, CancellationToken _) =>
                refs.Select(r => new ItemCommercialIdentityResult(Identity(r.ItemId, issue: "sin barcode"), null)).ToArray());

        var result = await Provider().ResolveAsync(new(LabelContext.Items, Definition("product.name", "Line"), rows), default);

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.Rows.Select(r => (r.SelectionId, r.Copies)).Should().Equal(rows.Select(r => (r.SelectionId, r.Copies)));
        result.Value.Rows[0].Data.Should().Be(new LabelProductData(ProductName: "Nombre"));
        result.Value.Logo.Should().BeNull();
        pricesFacade.VerifyNoOtherCalls();
        logos.VerifyNoOtherCalls();
        authorizer.Verify(x => x.IsAuthorizedAsync(PricingPermissions.View, It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Price_barcode_and_logo_come_only_from_their_owning_domains()
    {
        var listId = Guid.NewGuid();
        var row = Row();
        var logo = new LabelLogo(new byte[] { 1 }, 10, 10);
        itemsFacade.Setup(x => x.ReadAsync(It.IsAny<IReadOnlyList<ItemSelectionReference>>(), true, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ItemCommercialIdentityResult(Identity(row.ItemId, new("0012345678905", "EAN13")), null)]);
        pricesFacade.Setup(x => x.ReadAsync(It.IsAny<IReadOnlyList<SalesPresentationPriceReference>>(), listId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new SalesPresentationPriceResult(new(0m, "USD"), null)]);
        logos.Setup(x => x.GetAsync(Tenant, Company, It.IsAny<CancellationToken>())).ReturnsAsync(logo);

        var result = await Provider().ResolveAsync(new(LabelContext.Central,
            Definition("product.brand", "presentation.baseQuantity", "price.final", "Barcode", "Logo"), [row], listId), default);

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.Rows.Single().Data.Should().Be(new LabelProductData(Brand: "Marca", BaseQuantity: 1m,
            FinalPrice: new LabelPrice(0m, "USD "), Barcode: new LabelBarcodeData("0012345678905", "EAN13")));
        result.Value.Logo.Should().BeSameAs(logo);
    }

    [Fact]
    public async Task Missing_price_or_barcode_rejects_every_affected_row_without_excluding_rows()
    {
        var rows = new[] { Row(), Row(), Row() };
        itemsFacade.Setup(x => x.ReadAsync(It.IsAny<IReadOnlyList<ItemSelectionReference>>(), false, It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new ItemCommercialIdentityResult(Identity(rows[0].ItemId, new("1", "Code128")), null),
                new ItemCommercialIdentityResult(Identity(rows[1].ItemId, issue: "La presentación no tiene código de barras registrado."), null),
                new ItemCommercialIdentityResult(null, ItemCommercialIdentityReader.NotFound),
            ]);
        pricesFacade.Setup(x => x.ReadAsync(It.IsAny<IReadOnlyList<SalesPresentationPriceReference>>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new SalesPresentationPriceResult(null, SalesPresentationPriceReader.MissingPrice),
                new SalesPresentationPriceResult(new(1m, "USD"), null),
                new SalesPresentationPriceResult(null, "El producto no existe en la empresa."),
            ]);

        var result = await Provider().ResolveAsync(new(LabelContext.Items, Definition("price.final", "Barcode"), rows), default);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("Fila 1: " + SalesPresentationPriceReader.MissingPrice)
            .And.Contain("Fila 2: La presentación no tiene código de barras registrado.")
            .And.Contain("Fila 3: " + ItemCommercialIdentityReader.NotFound);
    }

    [Theory]
    [InlineData(LabelsPermissions.Generate, "product.name")]
    [InlineData(InventoryPermissions.ItemsView, "product.name")]
    [InlineData(PricingPermissions.View, "price.final")]
    public async Task Authorization_is_checked_before_any_commercial_read(string denied, string field)
    {
        granted.Remove(denied);
        var result = await Provider().ResolveAsync(new(LabelContext.Items, Definition(field), [Row()]), default);
        result.IsSuccess.Should().BeFalse();
        result.Code.Should().Be(ApiResponseCodes.Common.Forbidden);
        itemsFacade.VerifyNoOtherCalls();
        pricesFacade.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Limits_identity_and_context_are_validated_before_authorization_or_reads()
    {
        var duplicate = Row();
        var invalid = new (LabelContext Context, LabelCommercialSelection[] Rows)[]
        {
            (LabelContext.Items, Enumerable.Range(0, LabelComposer.MaxRows + 1).Select(_ => Row()).ToArray()),
            (LabelContext.Items, [Row(copies: LabelComposer.MaxCopies), Row()]),
            (LabelContext.Items, [Row(copies: 0)]),
            (LabelContext.Items, [duplicate, duplicate]),
            (LabelContext.Items, [Row(item: Guid.Empty)]),
            (LabelContext.Purchases, [Row()]),
            (LabelContext.Inventory, [Row()]),
        };
        foreach (var (context, rows) in invalid)
            (await Provider().ResolveAsync(new(context, Definition("product.name"), rows), default)).IsSuccess.Should().BeFalse();
        authorizer.VerifyNoOtherCalls();
        itemsFacade.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Cancellation_is_propagated()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await FluentActions.Awaiting(() => Provider().ResolveAsync(new(LabelContext.Items, Definition("product.name"), [Row()]), cancelled.Token))
            .Should().ThrowAsync<OperationCanceledException>();
        await FluentActions.Awaiting(() => PriceReader().ReadAsync([new(Guid.NewGuid(), null)], null, cancelled.Token))
            .Should().ThrowAsync<OperationCanceledException>();
        await FluentActions.Awaiting(() => ItemsReader().ReadAsync([new(Guid.NewGuid(), null, null)], false, cancelled.Token))
            .Should().ThrowAsync<OperationCanceledException>();
        itemsFacade.VerifyNoOtherCalls();
        repository.Verify(x => x.GetByIdsWithCommercialIdentityAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
