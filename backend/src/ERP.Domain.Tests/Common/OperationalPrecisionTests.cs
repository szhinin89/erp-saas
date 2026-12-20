using System.Globalization;
using ERP.Domain.Common;
using ERP.Domain.Modules.Inventory.Entities;
using ERP.Domain.Modules.Purchases.Entities;
using ERP.Domain.Modules.Sales.Entities;
using FluentAssertions;

namespace ERP.Domain.Tests.Common;

/// <summary>
/// ERP-PRECISION-OPERATIONAL-05B — la escala operativa del costo unitario la resuelve Application
/// desde CompanyPrecisionPolicy y la pasa al dominio. ADR-053 §21 — la cantidad en unidad base es el
/// producto exacto de cantidad y factor (<see cref="BaseUnitQuantity"/>): no depende de la política.
/// </summary>
public sealed class OperationalPrecisionTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid CompanyId = Guid.NewGuid();

    // ── Sales: QuantityInBaseUom (ADR-053 §21: producto exacto, nunca redondeado) ────

    [Theory]
    [InlineData("1.1234567", "1", "1.1234567")]
    [InlineData("1.5", "0.333333", "0.4999995")]
    [InlineData("1.123456", "0.3333333333", "0.3744853332958848")]
    public void Sales_QuantityInBaseUom_es_el_producto_exacto_de_cantidad_y_factor(
        string quantity,
        string factor,
        string expected
    )
    {
        var line = SalesInvoiceDetail.Create(
            Guid.NewGuid(),
            TenantId,
            "Prod",
            decimal.Parse(quantity, CultureInfo.InvariantCulture),
            1m,
            "10",
            "UNIT",
            conversionFactor: decimal.Parse(factor, CultureInfo.InvariantCulture)
        );

        line.QuantityInBaseUom.Should().Be(decimal.Parse(expected, CultureInfo.InvariantCulture));
        // La cantidad capturada nunca se altera.
        line.Quantity.Should().Be(decimal.Parse(quantity, CultureInfo.InvariantCulture));
    }

    // ── Purchases: QuantityInBaseUom + LandedUnitCost ───────────────────────

    private static PurchaseInvoiceDetail PurchaseLine(int? unitCostDecimals = null) =>
        PurchaseInvoiceDetail.Create(
            Guid.NewGuid(),
            TenantId,
            "Prod",
            1m,
            1m,
            "10",
            "CAJA",
            conversionFactor: 3m,
            unitCostDecimals: unitCostDecimals ?? FiscalPrecision.UnitCost
        );

    [Fact]
    public void Purchase_sin_precision_configurada_conserva_LandedUnitCost_de_6_decimales()
    {
        var line = PurchaseLine();

        line.QuantityInBaseUom.Should().Be(3m);
        line.LandedUnitCost.Should().Be(0.333333m);
    }

    [Theory]
    [InlineData(2, 0.33)]
    [InlineData(10, 0.3333333333)]
    public void Purchase_LandedUnitCost_respeta_unitCostDecimals_configurado(
        int decimals,
        double expected
    )
    {
        var line = PurchaseLine(unitCostDecimals: decimals);

        line.LandedUnitCost.Should().Be((decimal)expected);
        // TotalLineCost es derivado: conserva su escala fija (FiscalPrecision.UnitCost).
        line.TotalLineCost.Should().Be(1m);
    }

    [Fact]
    public void Purchase_LandedUnitCost_se_recalcula_con_la_precision_tras_ApplyDiscount_y_ApplyUnitCostPrecision()
    {
        var inv = PurchaseInvoice.CreateDraft(
            TenantId,
            CompanyId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Proveedor",
            "1234567890001",
            "01",
            "001-001-000000123",
            DateOnly.FromDateTime(DateTime.UtcNow),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Contado",
            1,
            0
        );
        inv.ReplaceLines([PurchaseLine()], Guid.NewGuid());
        inv.Lines[0].LandedUnitCost.Should().Be(0.333333m);

        // Application carga el agregado y fija la escala de la empresa antes de operar.
        inv.ApplyUnitCostPrecision(10);
        inv.Lines[0].LandedUnitCost.Should().Be(0.3333333333m);

        // Un recálculo posterior (descuento global) respeta la escala fijada.
        inv.ApplyGlobalDiscount(10m, Guid.NewGuid());
        inv.Lines[0].LandedUnitCost.Should().Be(0.3m);
    }

    // ── Inventory: StockAdjustmentLine ──────────────────────────────────────

    private static StockAdjustmentLine AdjustmentLine(int? unitCostDecimals) =>
        StockAdjustmentLine.Create(
            TenantId,
            CompanyId,
            Guid.NewGuid(),
            "Item",
            null,
            "UNIT",
            "UNIT",
            1m,
            1.1234567m,
            1.123456789012m,
            null,
            0,
            default,
            unitCostDecimals ?? FiscalPrecision.UnitCost
        );

    [Fact]
    public void StockAdjustmentLine_sin_precision_configurada_conserva_costo_de_6_decimales_y_cantidad_base_exacta()
    {
        var line = AdjustmentLine(null);

        line.QuantityInBaseUom.Should().Be(1.1234567m);
        line.UnitCostBase.Should().Be(1.123457m);
    }

    [Fact]
    public void StockAdjustmentLine_respeta_unitCostDecimals_configurado()
    {
        var line = AdjustmentLine(10);

        line.QuantityInBaseUom.Should().Be(1.1234567m);
        line.UnitCostBase.Should().Be(1.1234567890m);
    }

    [Fact]
    public void StockAdjustmentLine_ApplyExecutionResult_redondea_el_costo_resuelto_a_la_escala_recibida()
    {
        var line = AdjustmentLine(10);

        line.ApplyExecutionResult(0m, 1.123457m, 2.123456789012m, totalCost: 2.39m, unitCostDecimals: 8);

        line.UnitCostBase.Should().Be(2.12345679m);
        line.TotalCost.Should().Be(2.39m, "el total es el importe canónico del Kardex, no cantidad × costo");
    }
}
