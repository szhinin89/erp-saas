using ERP.Domain.Common;
using ERP.Domain.Modules.Inventory.Entities;
using ERP.Domain.Modules.Sales.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP.Infrastructure.Persistence.Configurations.Sales;

public sealed class SalesInvoiceDetailConfiguration : IEntityTypeConfiguration<SalesInvoiceDetail>
{
    public void Configure(EntityTypeBuilder<SalesInvoiceDetail> builder)
    {
        builder.ToTable("sales_invoice_details");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.InvoiceId).HasColumnName("invoice_id").IsRequired();

        builder.Property(x => x.ItemId).HasColumnName("item_id");
        builder.Property(x => x.WarehouseId).HasColumnName("warehouse_id");
        builder
            .Property(x => x.Description)
            .HasColumnName("description")
            .HasMaxLength(SalesInvoiceDetail.DescriptionMaxLen)
            .IsRequired();
        builder
            .Property(x => x.SnapshotSku)
            .HasColumnName("snapshot_sku")
            .HasMaxLength(SalesInvoiceDetail.SkuMaxLen);
        builder
            .Property(x => x.SnapshotItemName)
            .HasColumnName("snapshot_item_name")
            .HasMaxLength(SalesInvoiceDetail.ItemNameMaxLen);

        builder.Property(x => x.PackagingLevelId).HasColumnName("packaging_level_id");
        builder
            .Property(x => x.UomCode)
            .HasColumnName("uom_code")
            .HasMaxLength(SalesInvoiceDetail.UomCodeMaxLen)
            .IsRequired();
        builder
            .Property(x => x.BaseUomCode)
            .HasColumnName("base_uom_code")
            .HasMaxLength(SalesInvoiceDetail.UomCodeMaxLen)
            .IsRequired();
        builder
            .Property(x => x.ConversionFactor)
            .HasColumnName("conversion_factor")
            .HasColumnType("numeric(22,10)")
            .IsRequired();
        builder
            .Property(x => x.QuantityInBaseUom)
            .HasColumnName("quantity_in_base_uom")
            .HasColumnType(BaseUnitQuantity.ColumnType)
            .IsRequired();

        builder
            .Property(x => x.Quantity)
            .HasColumnName("quantity")
            .HasColumnType("numeric(20,6)")
            .IsRequired();
        builder
            .Property(x => x.UnitPrice)
            .HasColumnName("unit_price")
            .HasColumnType("numeric(18,6)")
            .IsRequired();
        builder
            .Property(x => x.DiscountPct)
            .HasColumnName("discount_pct")
            .HasColumnType("numeric(9,6)")
            .IsRequired();
        builder
            .Property(x => x.DiscountAmount)
            .HasColumnName("discount_amount")
            .HasColumnType(FiscalExactColumn.Type)
            .IsRequired();

        builder
            .Property(x => x.VatCode)
            .HasColumnName("vat_code")
            .HasMaxLength(SalesInvoiceDetail.VatCodeMaxLen)
            .IsRequired();
        builder
            .Property(x => x.VatRate)
            .HasColumnName("vat_rate")
            .HasColumnType("numeric(5,2)")
            .IsRequired();
        builder
            .Property(x => x.VatAmount)
            .HasColumnName("vat_amount")
            .HasColumnType(FiscalExactColumn.Type)
            .IsRequired();
        builder
            .Property(x => x.SnapshotVatName)
            .HasColumnName("snapshot_vat_name")
            .HasMaxLength(SalesInvoiceDetail.VatNameMaxLen);

        builder
            .Property(x => x.Notes)
            .HasColumnName("notes")
            .HasMaxLength(SalesInvoiceDetail.NotesMaxLen);
        builder.Property(x => x.SortOrder).HasColumnName("sort_order").IsRequired();
        builder.Property(x => x.IsFrozen).HasColumnName("is_frozen").IsRequired();

        // ── SALES-HISTORICAL-PRICING-SNAPSHOT-01 — snapshot comercial histórico, aditivo
        // (solo columnas nuevas sobre sales_invoice_details, ninguna existente se toca). Tipos
        // numeric alineados a las columnas hermanas ya existentes en esta misma entidad:
        // ListPriceAtSale/UnitCostAtSale/TotalCostAtSale siguen el mismo numeric(18,6) que
        // UnitPrice/DiscountAmount (docs/architecture/data-standards.md — "Precios unitarios").
        builder
            .Property(x => x.WarehouseName)
            .HasColumnName("warehouse_name")
            .HasMaxLength(SalesInvoiceDetail.WarehouseNameMaxLen);
        builder
            .Property(x => x.UnitCostAtSale)
            .HasColumnName("unit_cost_at_sale")
            .HasColumnType("numeric(22,10)");
        builder
            .Property(x => x.TotalCostAtSale)
            .HasColumnName("total_cost_at_sale")
            .HasColumnType("numeric(18,6)");
        builder
            .Property(x => x.ListPriceAtSale)
            .HasColumnName("list_price_at_sale")
            .HasColumnType("numeric(18,6)");
        builder.Property(x => x.PriceListId).HasColumnName("price_list_id");
        builder
            .Property(x => x.PriceListName)
            .HasColumnName("price_list_name")
            .HasMaxLength(SalesInvoiceDetail.PriceListNameMaxLen);
        builder
            .Property(x => x.PricingSource)
            .HasColumnName("pricing_source")
            .HasMaxLength(SalesInvoiceDetail.PricingSourceMaxLen);
        builder
            .Property(x => x.DiscountSource)
            .HasColumnName("discount_source")
            .HasMaxLength(SalesInvoiceDetail.DiscountSourceMaxLen);
        builder
            .Property(x => x.DiscountDescription)
            .HasColumnName("discount_description")
            .HasMaxLength(SalesInvoiceDetail.DiscountDescriptionMaxLen);
        // SALES-PRICING-TRACEABILITY-SNAPSHOT-07B — aditiva, mismo patrón que las columnas de
        // snapshot de arriba (nullable, sin backfill para filas existentes).
        builder
            .Property(x => x.SelectionSource)
            .HasColumnName("selection_source")
            .HasMaxLength(SalesInvoiceDetail.SelectionSourceMaxLen);

        builder.Ignore(x => x.LineSubtotal);
        builder.Ignore(x => x.TaxableBase);
        builder.Ignore(x => x.TaxInclusiveTotal);
        builder.Ignore(x => x.IrbpnrCode);
        builder.Ignore(x => x.IrbpnrRate);
        builder.Ignore(x => x.SnapshotIrbpnrName);
        // TAX-LINE-SSOT-ICE-IRBPNR-01 (ADR-032 §3.3, Fase 3) — Ice* pasan a legacy compatibility
        // mirror computado desde _taxes (mismo tratamiento que Irbpnr* arriba). Las columnas
        // físicas ice_code/ice_rate/ice_amount/ice_calculation_type/snapshot_ice_name NO se
        // eliminan en esta fase (ADR-032 §7, Fase 7 pendiente) — quedan huérfanas, ya no mapeadas.
        builder.Ignore(x => x.IceCode);
        builder.Ignore(x => x.IceRate);
        builder.Ignore(x => x.IceAmount);
        builder.Ignore(x => x.SnapshotIceName);
        builder.Ignore(x => x.IceCalculationType);
        builder.Ignore(x => x.IrbpnrAmount);

        builder
            .HasIndex(x => new { x.TenantId, x.InvoiceId })
            .HasDatabaseName("ix_sales_invoice_details_tenant_invoice");

        builder
            .HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(x => x.WarehouseId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // SALES-HISTORICAL-PRICING-SNAPSHOT-01 — FK opcional a PriceList (Pricing Engine v2,
        // ADR-021): solo referencia informativa del snapshot, nunca gobierna el precio de la
        // línea (ya congelado en UnitPrice/ListPriceAtSale).
        builder
            .HasOne<ERP.Domain.Modules.Pricing.Entities.PriceList>()
            .WithMany()
            .HasForeignKey(x => x.PriceListId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // TAX-LINE-SSOT-ICE-IRBPNR-01 (ADR-032 §3.3)
        builder
            .HasMany(x => x.Taxes)
            .WithOne()
            .HasForeignKey(x => x.SalesInvoiceDetailId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
