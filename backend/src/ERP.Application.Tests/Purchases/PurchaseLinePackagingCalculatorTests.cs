using ERP.Application.Common;
using ERP.Application.Modules.Purchases.LinePreview;
using ERP.Domain.Common;
using ERP.Domain.Modules.Purchases.Entities;
using ERP.Domain.Modules.Purchases.Enums;
using ERP.Domain.Modules.SriCatalogs.Enums;
using FluentAssertions;

namespace ERP.Application.Tests.Purchases;

/// <summary>
/// ADR-053 §21 — vista previa de línea de compra (antes en el cliente): cantidad y costo a registrar
/// autoritativos, cambio de presentación, retorno al documento del proveedor y forma de guardado, con
/// conversión exacta (BaseUnitQuantity). Invariante: guardar → reabrir → guardar nunca altera lo que se
/// registra por conversión de presentación.
/// </summary>
public sealed class PurchaseLinePackagingCalculatorTests
{
    private static readonly Guid Unit = Guid.NewGuid();
    private static readonly Guid Paca = Guid.NewGuid();
    private static readonly Guid Six = Guid.NewGuid();
    private static readonly Guid Tercio = Guid.NewGuid();

    private static readonly Dictionary<Guid, decimal> Factors = new()
    {
        [Unit] = 1m,
        [Paca] = 12m,
        [Six] = 6m,
        [Tercio] = 0.333333m,
    };

    // Política de prueba: cantidad 4, precio de compra 4, costo unitario 6.
    private static readonly PurchaseLinePackagingContext Context = new(
        id => id is not { } level ? 1m : Factors.TryGetValue(level, out var f) ? f : null,
        Unit,
        QuantityDecimals: 4,
        PurchaseUnitPriceDecimals: 4,
        UnitCostDecimals: 6
    );

    private static PurchaseLinePreviewInput Manual(decimal quantity = 25m, decimal unitPrice = 2.1235m) =>
        new("1", Guid.NewGuid(), null, quantity, unitPrice, null, null, null, 0m, null, null, 0m, 0m,
            false, null, null, null, null);

    /// <summary>XML recién creada desde Recepción: 2 × $24 interpretada como PACA x12.</summary>
    private static PurchaseLinePreviewInput XmlFromReception() =>
        new("1", Guid.NewGuid(), Paca, 2m, 24m, 24m, null, null, 0m, null, null, 0m, 0m,
            true, 2m, 24m, Paca, 12m);

    private static PurchaseLinePreviewDto Calc(PurchaseLinePreviewInput input, PurchaseLinePreviewOperation? op = null)
    {
        var result = PurchaseLinePackagingCalculator.Calculate(input with { Operation = op }, Context);
        result.Error.Should().BeNull();
        return result.Line!;
    }

    /// <summary>Estado del formulario tras aplicar el resultado de una acción (lo que hace el cliente).</summary>
    private static PurchaseLinePreviewInput Applied(PurchaseLinePreviewInput input, PurchaseLinePreviewDto dto) =>
        input with
        {
            PackagingLevelId = dto.PackagingLevelId,
            Quantity = dto.Quantity.Value,
            UnitPrice = dto.UnitPrice.Value,
            QuantityInBaseUom = dto.QuantityInBaseUom,
            BaseUnitPrice = dto.BaseUnitPrice,
            BaseUnitPriceDivisor = dto.BaseUnitPriceDivisor,
            XmlOriginPackagingLevelId = dto.XmlOriginPackagingLevelId,
            XmlOriginFactor = dto.XmlOriginFactor,
            Operation = null,
        };

    private static PurchaseLinePreviewInput Select(PurchaseLinePreviewInput input, Guid? level) =>
        Applied(input, Calc(input, new(PurchaseLinePreviewOperationKind.ChangePackaging, level)));

    /// <summary>
    /// Guardar → reabrir: se persiste la forma de guardado; al reabrir, la cantidad base es la que deriva el
    /// guardado (cantidad × factor) y el precio base deja de ser autoritativo.
    /// </summary>
    private static PurchaseLinePreviewInput SaveAndReopen(PurchaseLinePreviewInput input)
    {
        var persistence = Calc(input).Persistence;
        var factor = Context.FactorOf(persistence.PackagingLevelId)!.Value;
        return input with
        {
            PackagingLevelId = persistence.PackagingLevelId,
            Quantity = persistence.Quantity.Value,
            UnitPrice = persistence.UnitPrice.Value,
            QuantityInBaseUom = BaseUnitQuantity.FromPresentation(persistence.Quantity.Value, factor),
            BaseUnitPrice = null,
            BaseUnitPriceDivisor = null,
        };
    }

    private static void ShouldPersist(PurchaseLinePreviewDto dto, string mode, decimal quantity, decimal price, Guid? level) =>
        (dto.Persistence.Mode, dto.Persistence.Quantity.Value, dto.Persistence.UnitPrice.Value, dto.Persistence.PackagingLevelId)
            .Should().Be((mode, quantity, price, level));

    [Fact]
    public void Xml_sin_editar_registra_24_a_2_y_se_guarda_en_la_unidad_del_documento()
    {
        var dto = Calc(XmlFromReception());

        dto.QuantityInBaseUom.Should().Be(new ExactDecimal(24m));
        dto.BaseUnitCost.Value.Should().Be(2m);
        dto.EditedFromOrigin.Should().BeFalse();
        ShouldPersist(dto, "document", 2m, 24m, Paca);
    }

    [Fact]
    public void Elegir_la_presentacion_en_una_xml_sin_editar_reinterpreta_el_documento()
    {
        var asUnit = Select(XmlFromReception(), Unit);
        Calc(asUnit).QuantityInBaseUom.Value.Should().Be(2m);

        var asPaca = Select(asUnit, Paca);
        Calc(asPaca).QuantityInBaseUom.Value.Should().Be(24m);
        Calc(asPaca).EditedFromOrigin.Should().BeFalse();
    }

    [Fact]
    public void Xml_editada_a_23_se_guarda_en_unidad_base_y_no_deriva_al_guardar_y_reabrir()
    {
        var line = Applied(XmlFromReception(), Calc(XmlFromReception(), new(PurchaseLinePreviewOperationKind.RegisteredQuantity, Value: 23m)));
        ShouldPersist(Calc(line), "base", 23m, 2m, Unit);

        for (var round = 0; round < 5; round++)
        {
            line = SaveAndReopen(line);
            var dto = Calc(line);
            dto.QuantityInBaseUom.Value.Should().Be(23m);
            dto.BaseUnitCost.Value.Should().Be(2m);
            // Reabierta en la presentación base (factor 1): se guarda tal cual, 23 × $2.
            ShouldPersist(dto, "presentation", 23m, 2m, Unit);
        }
    }

    [Fact]
    public void Xml_editada_exacta_en_la_presentacion_conserva_la_presentacion()
    {
        var edited = Applied(XmlFromReception(), Calc(XmlFromReception(), new(PurchaseLinePreviewOperationKind.RegisteredQuantity, Value: 36m)));
        ShouldPersist(Calc(edited), "presentation", 3m, 24m, Paca);

        var reopened = Calc(SaveAndReopen(edited));
        reopened.QuantityInBaseUom.Value.Should().Be(36m);
        reopened.EditedFromOrigin.Should().BeTrue();
    }

    [Fact]
    public void Cambiar_de_presentacion_una_xml_editada_no_sobrescribe_lo_registrado()
    {
        var line = SaveAndReopen(Applied(XmlFromReception(), Calc(XmlFromReception(), new(PurchaseLinePreviewOperationKind.RegisteredQuantity, Value: 23m))));
        foreach (var level in new[] { Six, Paca, Unit })
        {
            line = Select(line, level);
            Calc(line).QuantityInBaseUom.Value.Should().Be(23m);
        }
    }

    [Fact]
    public void Volver_al_documento_restaura_24_en_la_presentacion_de_origen()
    {
        var reopened = SaveAndReopen(Applied(XmlFromReception(), Calc(XmlFromReception(), new(PurchaseLinePreviewOperationKind.RegisteredQuantity, Value: 23m))));
        var reset = Calc(reopened, new(PurchaseLinePreviewOperationKind.ResetToSupplierOrigin));

        (reset.Quantity.Value, reset.UnitPrice.Value, reset.PackagingLevelId, reset.ConversionFactor)
            .Should().Be((2m, 24m, Paca, 12m));
        reset.QuantityInBaseUom.Value.Should().Be(24m);
        reset.EditedFromOrigin.Should().BeFalse();
        ShouldPersist(reset, "document", 2m, 24m, Paca);
    }

    [Fact]
    public void Manual_25_en_paca_x12_registra_25_exactas_y_se_guarda_en_unidad_base()
    {
        var line = Select(Manual(), Paca);
        var dto = Calc(line);

        dto.QuantityInBaseUom.Value.Should().Be(25m);
        // Costo que registra el dominio: base de costo a centavos (25 × 2.1235 = 53.0875 → 53.09) ÷ 25.
        dto.BaseUnitCost.Value.Should().Be(2.1236m);
        dto.PresentationQuantityIsExact.Should().BeFalse();
        ShouldPersist(dto, "base", 25m, 2.1235m, null);

        for (var round = 0; round < 3; round++)
        {
            line = SaveAndReopen(line);
            Calc(line).QuantityInBaseUom.Value.Should().Be(25m);
            ShouldPersist(Calc(line), "presentation", 25m, 2.1235m, null);
        }
    }

    [Fact]
    public void Manual_24_en_paca_x12_conserva_la_presentacion()
    {
        var line = Select(Manual(24m), Paca);
        ShouldPersist(Calc(line), "presentation", 2m, 25.482m, Paca);

        var reopened = Calc(SaveAndReopen(SaveAndReopen(line)));
        reopened.QuantityInBaseUom.Value.Should().Be(24m);
        // 2 × 25.482 = 50.964 → base de costo 50.96 ÷ 24 (fórmula de la línea de compra).
        reopened.BaseUnitCost.Value.Should().Be(2.123333m);
        ShouldPersist(reopened, "presentation", 2m, 25.482m, Paca);
    }

    [Fact]
    public void Ciclos_de_presentacion_no_producen_deriva()
    {
        var manual = Manual();
        for (var cycle = 0; cycle < 5; cycle++)
            foreach (var level in new Guid?[] { Paca, Six, Paca, null })
            {
                manual = Select(manual, level);
                Calc(manual).QuantityInBaseUom.Value.Should().Be(25m);
            }
        (manual.Quantity, manual.UnitPrice).Should().Be((25m, 2.1235m));
        ShouldPersist(Calc(manual), "presentation", 25m, 2.1235m, null);

        var xml = Applied(XmlFromReception(), Calc(XmlFromReception(), new(PurchaseLinePreviewOperationKind.RegisteredQuantity, Value: 23m)));
        for (var cycle = 0; cycle < 5; cycle++)
            foreach (var level in new[] { Six, Unit, Paca })
            {
                xml = Select(xml, level);
                xml.QuantityInBaseUom!.Value.Value.Should().Be(23m);
                (xml.BaseUnitPrice!.Value.Value / xml.BaseUnitPriceDivisor!.Value.Value).Should().Be(2m);
            }
    }

    [Fact]
    public void El_costo_a_registrar_fija_el_precio_base_y_deriva_el_de_la_presentacion()
    {
        var withPaca = Select(Manual(24m), Paca);
        var dto = Calc(withPaca, new(PurchaseLinePreviewOperationKind.RegisteredUnitCost, Value: 1.9m));

        dto.UnitPrice.Value.Should().Be(22.8m);
        dto.BaseUnitCost.Value.Should().Be(1.9m);
    }

    [Fact]
    public void El_costo_a_registrar_incluye_descuento_y_costos_asignados()
    {
        // (1 × 10 × 0.9 + 1) ÷ 1 = 10.
        var dto = Calc(Manual(1m, 10m) with { DiscountPct = 10m, FreightAllocated = 1m });
        dto.BaseUnitCost.Value.Should().Be(10m);
    }

    [Fact]
    public void Xml_50_sixpack_a_6_registra_300_a_1_sin_diferencia_con_el_documento()
    {
        var dto = Calc(new PurchaseLinePreviewInput("1", Guid.NewGuid(), Six, 50m, 6m, null, null, null, 0m, null, null, 0m, 0m,
            true, 50m, 6m, Six, 6m));

        dto.QuantityInBaseUom.Value.Should().Be(300m);
        dto.BaseUnitCost.Value.Should().Be(1m);
        dto.EditedFromOrigin.Should().BeFalse();
        dto.OriginBaseQuantity!.Value.Value.Should().Be(300m);
    }

    [Fact]
    public void Con_factor_fraccionario_la_cantidad_base_es_exacta_sin_redondear()
    {
        var dto = Calc(Manual(1.5m, 3m) with { PackagingLevelId = Tercio });

        dto.QuantityInBaseUom.Value.Should().Be(0.4999995m);
        dto.PresentationQuantity.Value.Should().Be(1.5m);
        dto.PresentationQuantityIsExact.Should().BeTrue();
        ShouldPersist(dto, "presentation", 1.5m, 3m, Tercio);
    }

    [Fact]
    public void Una_presentacion_ajena_al_item_se_informa_por_linea()
    {
        var result = PurchaseLinePackagingCalculator.Calculate(Manual() with { PackagingLevelId = Guid.NewGuid() }, Context);

        result.Line.Should().BeNull();
        result.Error.Should().Contain("no pertenece al ítem");
    }

    [Fact]
    public void La_cantidad_a_registrar_fuera_de_la_escala_de_cantidad_se_rechaza()
    {
        var result = PurchaseLinePackagingCalculator.Calculate(
            Manual() with { Operation = new(PurchaseLinePreviewOperationKind.RegisteredQuantity, Value: 1.12345m) },
            Context
        );

        result.Error.Should().Contain("hasta 4 decimales");
    }
    // ── ADR-054: costo inventariable con impuestos no recuperables ─────────

    private static PurchaseLinePreviewDto Inventoriable(PurchaseLinePreviewInput input, bool inventoriable,
        decimal? icePercentage, PurchaseLineXmlDocument? document = null)
    {
        var result = PurchaseLinePackagingCalculator.Calculate(
            input, Context with { Inventoriable = inventoriable, IcePercentage = icePercentage, Document = document });
        result.Error.Should().BeNull();
        return result.Line!;
    }

    // Línea del XML: 24 × 0.60 con descuento declarado 0.02 (porcentaje informado 0.10, que recalculado daría
    // 0.0144); ICE específico 1.23 e IRBPNR 0.48; base de la fila de IVA 14.38 + 1.23 = 15.61.
    private static readonly PurchaseLineXmlDocument IceXmlDocument =
        new(24m, 0.60m, 0.10m, 0.02m, new PurchaseLineXmlTaxes(15.61m, 1.23m, 0.48m));

    private static PurchaseLinePreviewInput IceXmlLine() =>
        new("1", Guid.NewGuid(), null, 24m, 0.60m, null, null, null, 0.10m, null, null, 0m, 0m,
            true, 24m, 0.60m, null, null, PurchaseReceptionLineId: Guid.NewGuid());

    /// <summary>La misma línea construida como la guarda el borrador (ReceptionTaxHelper): autoridad del dominio.</summary>
    private static PurchaseInvoiceDetail SavedIceXmlLine(bool matchesDocument)
    {
        var line = PurchaseInvoiceDetail.Create(Guid.NewGuid(), Guid.NewGuid(), "Bebida", 24m, 0.60m, "4", "UNIT",
            itemId: Guid.NewGuid(), discountPct: 0.10m, purchaseReceptionLineId: Guid.NewGuid(),
            unitCostDecimals: 6, exactDiscountAmount: matchesDocument ? 0.02m : null);
        var vatBase = matchesDocument ? 15.61m : line.OperationalCostBase + 1.23m;
        line.ReplaceTaxes([
            PurchaseInvoiceDetailTax.Create(line.Id, line.TenantId, "2", "4", "IVA 15%", 15m,
                SriTaxCalculationType.Percentage, vatBase, 2.34m, PurchaseTaxSource.Xml),
            PurchaseInvoiceDetailTax.Create(line.Id, line.TenantId, "3", "3053", "ICE específico", 0m,
                SriTaxCalculationType.Specific, 14.38m, 1.23m, PurchaseTaxSource.Xml),
            PurchaseInvoiceDetailTax.Create(line.Id, line.TenantId, "5", "5001", "IRBPNR", 0.02m,
                SriTaxCalculationType.Specific, 24m, 0.48m, PurchaseTaxSource.Xml),
        ]);
        line.ApplyTaxes("4", 15m, "IVA 15%", "3053", 0m, "ICE específico", SriTaxCalculationType.Specific, 1.23m);
        return line;
    }

    [Fact]
    public void Manual_ICE_is_added_to_the_inventoriable_cost_but_not_to_the_purchase_cost()
    {
        // OV-03 producto C: 10 × 1.50, ICE 10 % → compra 1.50 c/u; inventariable 16.50 / 10 = 1.65.
        var line = Inventoriable(Manual(10m, 1.50m) with { IceCode = "3054" }, inventoriable: true, icePercentage: 10m);

        line.BaseUnitCost.Value.Should().Be(1.50m, "el costo de compra editable no incluye impuestos");
        line.InventoriableUnitCost.Value.Should().Be(1.65m);
        line.PresentationUnitCost.Value.Should().Be(1.65m);
    }

    [Fact]
    public void XML_line_uses_the_document_discount_base_and_taxes_exactly_like_the_saved_line()
    {
        var line = Inventoriable(IceXmlLine(), inventoriable: true, icePercentage: null, IceXmlDocument);
        var saved = SavedIceXmlLine(matchesDocument: true);

        // Base 15.61 − 1.23 = 14.38 (descuento declarado 0.02, no 0.0144); + 1.23 + 0.48 = 16.09 / 24.
        saved.TaxableBase.Should().Be(14.38m);
        line.BaseUnitCost.Value.Should().Be(saved.InventoriableCostsOf(false).LandedUnitCost);
        line.InventoriableUnitCost.Value.Should().Be(saved.InventoriableCostsOf(true).LandedUnitCost);
        line.InventoriableUnitCost.Value.Should().Be(0.670417m);
    }

    [Fact]
    public void Edited_XML_line_keeps_the_declared_taxes_on_the_operational_base_like_the_saved_line()
    {
        var edited = IceXmlLine() with { Quantity = 20m };
        var line = Inventoriable(edited, inventoriable: true, icePercentage: null, IceXmlDocument);
        var saved = SavedIceXmlLine(matchesDocument: false);
        var savedEdited = PurchaseInvoiceDetail.Create(Guid.NewGuid(), Guid.NewGuid(), "Bebida", 20m, 0.60m, "4", "UNIT",
            itemId: Guid.NewGuid(), discountPct: 0.10m, purchaseReceptionLineId: Guid.NewGuid(), unitCostDecimals: 6);

        // Editada: descuento por porcentaje y base operativa (20 × 0.60 − 0.012 = 11.99); impuestos del XML.
        var expected = PurchaseInvoiceDetail.InventoriableCostsOf(savedEdited.OperationalCostBase, 0m,
            saved.IceAmount, saved.IrbpnrAmount, true, 20m, 6).LandedUnitCost;
        line.InventoriableUnitCost.Value.Should().Be(expected);
        line.InventoriableUnitCost.Value.Should().Be(Math.Round((11.99m + 1.23m + 0.48m) / 20m, 6));
    }

    [Fact]
    public void XML_breakdown_line_uses_its_allocated_taxes()
    {
        var line = Inventoriable(
            Manual(12m, 0.60m) with
            {
                AllocatedSubtotal = 7.20m, AllocatedDiscount = 0.01m,
                AllocatedIceAmount = 0.62m, AllocatedIrbpnrAmount = 0.24m,
            },
            inventoriable: true, icePercentage: null);

        // 7.19 + 0.62 + 0.24 = 8.05 / 12.
        line.InventoriableUnitCost.Value.Should().Be(Math.Round(8.05m / 12m, 6));
    }

    [Fact]
    public void Freight_and_discount_are_part_of_both_costs_and_ICE_is_computed_on_the_net_base()
    {
        var line = Inventoriable(Manual(10m, 1.50m) with { IceCode = "3054", DiscountPct = 10m, FreightAllocated = 0.50m },
            inventoriable: true, icePercentage: 10m);

        // Base 13.50; ICE 1.35; flete 0.50 → compra 14.00 / 10; inventariable 15.35 / 10.
        line.BaseUnitCost.Value.Should().Be(1.40m);
        line.InventoriableUnitCost.Value.Should().Be(1.535m);
    }

    [Fact]
    public void Non_inventory_item_keeps_the_purchase_cost_as_inventoriable_cost()
    {
        var line = Inventoriable(Manual(10m, 1.50m) with { IceCode = "3054" }, inventoriable: false, icePercentage: 10m);

        line.InventoriableUnitCost.Value.Should().Be(line.BaseUnitCost.Value);
    }

    [Fact]
    public void Line_without_non_recoverable_taxes_has_equal_purchase_and_inventoriable_cost()
    {
        var line = Inventoriable(Manual(), inventoriable: true, icePercentage: null);

        line.BaseUnitCost.Value.Should().Be(2.1236m);
        line.InventoriableUnitCost.Value.Should().Be(2.1236m);
    }
}
