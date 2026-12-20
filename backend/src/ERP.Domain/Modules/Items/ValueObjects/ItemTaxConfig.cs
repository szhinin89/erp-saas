using ERP.Domain.Common;

namespace ERP.Domain.Modules.Items.ValueObjects;

/// <summary>
/// IVA de venta y de compra del ítem. Los impuestos especiales (ICE, IRBPNR) se configuran solo en
/// <see cref="ERP.Domain.Modules.Items.Entities.ItemSpecialTaxConfiguration"/> (ADR-032, fuente única).
/// </summary>
public sealed class ItemTaxConfig
{
    public string? SaleVatCode { get; private set; }
    public string? PurchaseVatCode { get; private set; }

    private ItemTaxConfig() { }

    public static ItemTaxConfig Create(string? saleVatCode, string? purchaseVatCode)
    {
        return new ItemTaxConfig
        {
            SaleVatCode = OptionalCode.Normalize(saleVatCode),
            PurchaseVatCode = OptionalCode.Normalize(purchaseVatCode),
        };
    }
}
