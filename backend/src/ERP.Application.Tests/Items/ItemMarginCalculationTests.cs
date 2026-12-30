using ERP.Application.Modules.Items.UseCases.Profitability;
using FluentAssertions;

namespace ERP.Application.Tests.Items;

/// <summary>PRICING-PRESENTATIONS-01 F3-B2-C03 — cero es un precio válido; sin precio configurado no hay utilidad.</summary>
public sealed class ItemMarginCalculationTests
{
    public static TheoryData<decimal, decimal?, decimal, decimal?, string> Cases => new()
    {
        { 15m, 0m, -15m, null, "NEGATIVO" },
        { 0m, 0m, 0m, null, "CERO" },
        { 15m, 10m, -5m, -50m, "NEGATIVO" },
        { 15m, 15m, 0m, 0m, "CERO" },
        { 15m, 16m, 1m, 6.25m, "BAJO" },
        { 15m, 30m, 15m, 50m, "SALUDABLE" },
        { 15m, null, 0m, null, "SIN_PRECIO" },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void Utilidad_margen_y_estado(decimal cost, decimal? price, decimal amount, decimal? percent, string status) =>
        GetItemProfitabilityHandler.CalcMargin(cost, price, 2, 2).Should().Be((amount, percent, status));
}
