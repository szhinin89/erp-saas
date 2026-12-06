using ERP.Application.Common;
using ERP.Application.Modules.Purchases.LinePreview;
using ERP.Domain.Common;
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
}
