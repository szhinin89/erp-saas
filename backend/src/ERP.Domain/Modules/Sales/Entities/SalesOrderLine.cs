using ERP.Domain.Common;
using ERP.Domain.Exceptions;

namespace ERP.Domain.Modules.Sales.Entities;

/// <summary>
/// Valores comerciales de una línea, ya resueltos y validados por Application con los servicios
/// oficiales (ítem, presentación, precio, impuestos y precisión de la empresa). <see cref="Id"/>
/// identifica una línea existente del mismo pedido; null crea una nueva.
/// </summary>
public sealed record SalesOrderLineData(
    Guid? Id,
    Guid ItemId,
    string? ItemSku,
    string? ItemName,
    string Description,
    Guid? WarehouseId,
    string? WarehouseName,
    Guid? PackagingLevelId,
    string UomCode,
    string BaseUomCode,
    decimal ConversionFactor,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountPct,
    string VatCode,
    SalesOrderLineAmounts Amounts,
    decimal? ListPrice,
    Guid? PriceListId,
    string? PriceListName,
    string? Notes,
    int QuantityDecimals
);

/// <summary>
/// Línea de la Orden de Pedido. Conserva los valores comerciales y tributarios registrados al
/// guardar: nunca se recalculan al consultar ni al cancelar. Son referenciales; los valores legales
/// los fija la factura (ADR-049).
/// </summary>
public sealed class SalesOrderLine : ITenantScopedEntity, ICompanyOperationalEntity
{
    public const int DescriptionMaxLen = 500;
    public const int NotesMaxLen = 500;
    public const int UomCodeMaxLen = 20;
    public const int TaxCodeMaxLen = 10;
    public const int SkuMaxLen = 80;
    public const int NameMaxLen = 300;

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid CompanyId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid OrderId { get; private set; }
    public int SortOrder { get; private set; }

    public Guid ItemId { get; private set; }
    public string? ItemSku { get; private set; }
    public string? ItemName { get; private set; }
    public string Description { get; private set; } = null!;

    /// <summary>Obligatoria para un producto con inventario; null para un servicio.</summary>
    public Guid? WarehouseId { get; private set; }
    public string? WarehouseName { get; private set; }

    public Guid? PackagingLevelId { get; private set; }
    public string UomCode { get; private set; } = null!;
    public string BaseUomCode { get; private set; } = null!;
    public decimal ConversionFactor { get; private set; }
    public decimal Quantity { get; private set; }
    public decimal QuantityInBaseUom { get; private set; }

    public decimal UnitPrice { get; private set; }
    public decimal DiscountPct { get; private set; }
    public string VatCode { get; private set; } = null!;

    /// <summary>Trazabilidad del precio resuelto al guardar (precio de lista y lista aplicada).</summary>
    public decimal? ListPrice { get; private set; }
    public Guid? PriceListId { get; private set; }
    public string? PriceListName { get; private set; }

    public string? Notes { get; private set; }

    // ── Importes registrados (calculados por el resolutor oficial) ─
    public decimal DiscountAmount { get; private set; }

    /// <summary>Base imponible: cantidad por precio menos descuento.</summary>
    public decimal TaxableBase { get; private set; }

    /// <summary>Base más impuestos de la línea.</summary>
    public decimal TaxInclusiveTotal { get; private set; }

    private readonly List<SalesOrderLineTax> _taxes = new();
    public IReadOnlyList<SalesOrderLineTax> Taxes =>
        _taxes.OrderBy(t => t.TaxCode, StringComparer.Ordinal).ToList();

    public SalesOrderLineAmounts Amounts =>
        new(DiscountAmount, TaxableBase, TaxInclusiveTotal, Taxes.Select(t => t.ToData()).ToList(), QuantityInBaseUom);

    private SalesOrderLine() { }

    internal static SalesOrderLine Create(
        SalesOrder order,
        int sortOrder,
        SalesOrderLineData data
    )
    {
        var line = new SalesOrderLine
        {
            Id = Guid.NewGuid(),
            TenantId = order.TenantId,
            CompanyId = order.CompanyId,
            BranchId = order.BranchId,
            OrderId = order.Id,
        };
        line.Apply(sortOrder, data);
        return line;
    }

    internal void Apply(int sortOrder, SalesOrderLineData data)
    {
        if (data.ItemId == Guid.Empty)
            throw new DomainRuleViolationException("Cada línea del pedido requiere un ítem.");
        if (string.IsNullOrWhiteSpace(data.Description))
            throw new DomainRuleViolationException("La descripción de la línea es obligatoria.");
        if (data.Quantity <= 0)
            throw new DomainRuleViolationException("La cantidad debe ser mayor a cero.");
        if (data.UnitPrice < 0)
            throw new DomainRuleViolationException("El precio no puede ser negativo.");
        if (data.DiscountPct is < 0 or > 100)
            throw new DomainRuleViolationException("El descuento debe estar entre 0 y 100.");
        if (data.ConversionFactor <= 0)
            throw new DomainRuleViolationException(
                "El factor de conversión debe ser mayor a cero."
            );
        if (string.IsNullOrWhiteSpace(data.VatCode))
            throw new DomainRuleViolationException("El código IVA es obligatorio.");
        if (string.IsNullOrWhiteSpace(data.UomCode) || string.IsNullOrWhiteSpace(data.BaseUomCode))
            throw new DomainRuleViolationException("La unidad de medida es obligatoria.");

        var quantityInBaseUom = Math.Round(
            data.Quantity * data.ConversionFactor,
            data.QuantityDecimals,
            MidpointRounding.AwayFromZero
        );
        if (quantityInBaseUom <= 0)
            throw new DomainRuleViolationException(
                "La cantidad en unidad base debe ser mayor a cero."
            );

        var amounts = data.Amounts;
        if (amounts.Taxes.Count == 0)
            throw new DomainRuleViolationException("La línea requiere sus impuestos calculados.");
        if (amounts.Taxes.Select(t => t.TaxCode).Distinct().Count() != amounts.Taxes.Count)
            throw new DomainRuleViolationException("Un impuesto de la línea está repetido.");
        if (
            amounts.DiscountAmount < 0
            || amounts.TaxableBase < 0
            || amounts.TaxInclusiveTotal < amounts.TaxableBase
        )
            throw new DomainRuleViolationException("Los importes de la línea no son coherentes.");

        SortOrder = sortOrder;
        ItemId = data.ItemId;
        ItemSku = Clean(data.ItemSku);
        ItemName = Clean(data.ItemName);
        Description = data.Description.Trim();
        WarehouseId = data.WarehouseId;
        WarehouseName = Clean(data.WarehouseName);
        PackagingLevelId = data.PackagingLevelId;
        UomCode = data.UomCode.Trim().ToUpperInvariant();
        BaseUomCode = data.BaseUomCode.Trim().ToUpperInvariant();
        ConversionFactor = data.ConversionFactor;
        Quantity = data.Quantity;
        QuantityInBaseUom = quantityInBaseUom;
        UnitPrice = data.UnitPrice;
        DiscountPct = data.DiscountPct;
        VatCode = data.VatCode.Trim();
        ListPrice = data.ListPrice;
        PriceListId = data.PriceListId;
        PriceListName = Clean(data.PriceListName);
        Notes = Clean(data.Notes);
        DiscountAmount = amounts.DiscountAmount;
        TaxableBase = amounts.TaxableBase;
        TaxInclusiveTotal = amounts.TaxInclusiveTotal;
        SyncTaxes(amounts.Taxes);
    }

    /// <summary>Actualiza por código de impuesto: agrega los nuevos y quita los que ya no aplican.</summary>
    private void SyncTaxes(IReadOnlyList<SalesOrderTaxData> taxes)
    {
        _taxes.RemoveAll(t => taxes.All(d => d.TaxCode != t.TaxCode));
        foreach (var data in taxes)
        {
            var existing = _taxes.FirstOrDefault(t => t.TaxCode == data.TaxCode);
            if (existing is null)
                _taxes.Add(SalesOrderLineTax.Create(this, data));
            else
                existing.Apply(data);
        }
    }

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
