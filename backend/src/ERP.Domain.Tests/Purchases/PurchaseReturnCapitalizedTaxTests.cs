using ERP.Domain.Modules.Purchases.Entities;
using ERP.Domain.Modules.Purchases.Events;
using ERP.Domain.Modules.SriCatalogs.Enums;
using FluentAssertions;

namespace ERP.Domain.Tests.Purchases;

/// <summary>
/// ADR-054 — devolución de una línea cuyo costo inventariable capitalizó ICE/IRBPNR: los importes
/// fiscales devueltos se conservan completos, la parte capitalizada se informa por separado y la
/// diferencia de costo compara el costo histórico con el valor inventariable reconocido.
/// </summary>
public sealed class PurchaseReturnCapitalizedTaxTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    // Línea original C: 10 u × 1.50 = 15.00; ICE 10 % 1.50; IVA 2.48 sobre 16.50; IRBPNR 0.20.
    private static PurchaseReturn.OriginalLineSnapshot Original(bool capitalized) => new(
        OriginalQuantity: 10m, LineSubtotal: 15.00m, DiscountAmount: 0m, VatAmount: 2.48m, IceAmount: 1.50m,
        VatCode: "4", VatRate: 15m, IceCode: "3054", IceRate: 10m,
        Taxes:
        [
            new("2", "4", "IVA 15%", 15m, SriTaxCalculationType.Percentage, 16.50m, 2.48m),
            new("3", "3054", "ICE 10%", 10m, SriTaxCalculationType.Percentage, 15.00m, 1.50m),
            new("5", "5001", "IRBPNR", 0.02m, SriTaxCalculationType.Specific, 15.00m, 0.20m),
        ],
        NonRecoverableTaxesCapitalized: capitalized);

    private static (PurchaseReturn Return, PurchaseReturnAuthorizedEvent Event) Authorize(
        decimal quantity, decimal exitUnitCost, bool capitalized)
    {
        var originalDetailId = Guid.NewGuid();
        var purchaseReturn = PurchaseReturn.CreateDraft(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Defectuoso",
            [new PurchaseReturn.DraftLineInput(originalDetailId, Guid.NewGuid(), quantity, Guid.NewGuid())],
            UserId, Guid.NewGuid(), "hash-create");
        purchaseReturn.Authorize(
            "00000001",
            new Dictionary<Guid, PurchaseReturn.OriginalLineSnapshot> { [originalDetailId] = Original(capitalized) },
            balanceDueBeforeApplication: 100m, currencyCode: "USD", hasIssuedRetention: false, UserId,
            Guid.NewGuid(), "hash-authorize",
            purchaseReturn.Lines.ToDictionary(l => l.Id,
                l => new PurchaseReturn.InventoryExitValuation(exitUnitCost, l.Quantity * exitUnitCost)));
        return (purchaseReturn, purchaseReturn.DomainEvents.OfType<PurchaseReturnAuthorizedEvent>().Single());
    }

    [Fact]
    public void Total_return_at_the_capitalized_cost_has_zero_variance_and_full_fiscal_taxes()
    {
        // Costo inventariable unitario 1.65 + 0.02 IRBPNR = 1.67 (15.00 + 1.50 + 0.20 = 16.70 / 10).
        var (purchaseReturn, authorized) = Authorize(10m, 1.67m, capitalized: true);

        purchaseReturn.AuthorizedIceTotal.Should().Be(1.50m, "el ICE fiscal devuelto se conserva completo");
        purchaseReturn.AuthorizedIrbpnrTotal.Should().Be(0.20m);
        purchaseReturn.HistoricalCostTotal.Should().Be(16.70m);
        authorized.CapitalizedIceTotal.Should().Be(1.50m);
        authorized.CapitalizedIrbpnrTotal.Should().Be(0.20m);
        purchaseReturn.CostVarianceTotal.Should().Be(0m);
        purchaseReturn.AuthorizedGrandTotal.Should().Be(15.00m + 2.48m + 1.50m + 0.20m);
    }

    [Theory]
    [InlineData(1.70, 0.09)]   // costo vigente mayor: diferencia positiva (Debe)
    [InlineData(1.60, -0.21)]  // costo vigente menor: diferencia negativa (Haber)
    public void Partial_return_compares_historical_cost_with_capitalized_value(decimal exitUnitCost, decimal variance)
    {
        // 3/10: subtotal 4.50, ICE 0.45, IRBPNR 0.06 → valor inventariable reconocido 5.01.
        var (purchaseReturn, authorized) = Authorize(3m, exitUnitCost, capitalized: true);

        authorized.CapitalizedIceTotal.Should().Be(0.45m);
        authorized.CapitalizedIrbpnrTotal.Should().Be(0.06m);
        purchaseReturn.HistoricalCostTotal.Should().Be(3m * exitUnitCost);
        purchaseReturn.CostVarianceTotal.Should().Be(variance);
    }

    [Fact]
    public void Return_of_a_line_without_capitalization_keeps_the_previous_variance()
    {
        // Compra anterior a ADR-054: su Kardex no incluye ICE; la diferencia sigue siendo costo − subtotal.
        var (purchaseReturn, authorized) = Authorize(3m, 1.50m, capitalized: false);

        authorized.CapitalizedIceTotal.Should().Be(0m);
        authorized.CapitalizedIrbpnrTotal.Should().Be(0m);
        purchaseReturn.CostVarianceTotal.Should().Be(0m);
        purchaseReturn.AuthorizedIceTotal.Should().Be(0.45m);
    }
}
