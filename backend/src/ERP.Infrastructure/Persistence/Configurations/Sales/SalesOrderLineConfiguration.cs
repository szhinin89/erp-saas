using ERP.Domain.Common;
using ERP.Domain.Modules.Inventory.Entities;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Sales.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP.Infrastructure.Persistence.Configurations.Sales;

public sealed class SalesOrderLineConfiguration : IEntityTypeConfiguration<SalesOrderLine>
{
    public void Configure(EntityTypeBuilder<SalesOrderLine> builder)
    {
        builder.ToTable(
            "sales_order_lines",
            t =>
            {
                t.HasCheckConstraint(
                    "chk_sales_order_lines_quantities",
                    "\"quantity\" > 0 AND \"quantity_in_base_uom\" > 0 AND \"conversion_factor\" > 0"
                );
                t.HasCheckConstraint("chk_sales_order_lines_price", "\"unit_price\" >= 0");
                t.HasCheckConstraint(
                    "chk_sales_order_lines_amounts",
                    "\"discount_amount\" >= 0 AND \"taxable_base\" >= 0 AND \"tax_inclusive_total\" >= \"taxable_base\""
                );
                t.HasCheckConstraint(
                    "chk_sales_order_lines_discount",
                    "\"discount_pct\" >= 0 AND \"discount_pct\" <= 100"
                );
            }
        );

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.CompanyId).HasColumnName("company_id").IsRequired();
        builder.Property(x => x.BranchId).HasColumnName("branch_id").IsRequired();
        builder.Property(x => x.OrderId).HasColumnName("order_id").IsRequired();
        builder.Property(x => x.SortOrder).HasColumnName("sort_order").IsRequired();

        builder.Property(x => x.ItemId).HasColumnName("item_id").IsRequired();
        builder
            .Property(x => x.ItemSku)
            .HasColumnName("item_sku")
            .HasMaxLength(SalesOrderLine.SkuMaxLen);
        builder
            .Property(x => x.ItemName)
            .HasColumnName("item_name")
            .HasMaxLength(SalesOrderLine.NameMaxLen);
        builder
            .Property(x => x.Description)
            .HasColumnName("description")
            .HasMaxLength(SalesOrderLine.DescriptionMaxLen)
            .IsRequired();
        builder.Property(x => x.WarehouseId).HasColumnName("warehouse_id");
        builder
            .Property(x => x.WarehouseName)
            .HasColumnName("warehouse_name")
            .HasMaxLength(SalesOrderLine.NameMaxLen);
        builder.Property(x => x.PackagingLevelId).HasColumnName("packaging_level_id");
        builder
            .Property(x => x.UomCode)
            .HasColumnName("uom_code")
            .HasMaxLength(SalesOrderLine.UomCodeMaxLen)
            .IsRequired();
        builder
            .Property(x => x.BaseUomCode)
            .HasColumnName("base_uom_code")
            .HasMaxLength(SalesOrderLine.UomCodeMaxLen)
            .IsRequired();

        // Escalas técnicas (data-standards.md): cantidades, precios/factor, % operativo, derivados.
        builder
            .Property(x => x.ConversionFactor)
            .HasColumnName("conversion_factor")
            .HasColumnType("numeric(22,10)")
            .IsRequired();
        builder
            .Property(x => x.Quantity)
            .HasColumnName("quantity")
            .HasColumnType("numeric(20,6)")
            .IsRequired();
        builder
            .Property(x => x.QuantityInBaseUom)
            .HasColumnName("quantity_in_base_uom")
            .HasColumnType(BaseUnitQuantity.ColumnType)
            .IsRequired();
        builder
            .Property(x => x.UnitPrice)
            .HasColumnName("unit_price")
            .HasColumnType("numeric(22,10)")
            .IsRequired();
        builder
            .Property(x => x.DiscountPct)
            .HasColumnName("discount_pct")
            .HasColumnType("numeric(9,6)")
            .IsRequired();
        builder
            .Property(x => x.ListPrice)
            .HasColumnName("list_price")
            .HasColumnType("numeric(22,10)");

        builder
            .Property(x => x.VatCode)
            .HasColumnName("vat_code")
            .HasMaxLength(SalesOrderLine.TaxCodeMaxLen)
            .IsRequired();
        builder.Property(x => x.PriceListId).HasColumnName("price_list_id");
        builder
            .Property(x => x.PriceListName)
            .HasColumnName("price_list_name")
            .HasMaxLength(SalesOrderLine.NameMaxLen);
        builder
            .Property(x => x.Notes)
            .HasColumnName("notes")
            .HasMaxLength(SalesOrderLine.NotesMaxLen);

        builder
            .Property(x => x.DiscountAmount)
            .HasColumnName("discount_amount")
            .HasColumnType(FiscalExactColumn.Type)
            .IsRequired();
        builder
            .Property(x => x.TaxableBase)
            .HasColumnName("taxable_base")
            .HasColumnType(FiscalExactColumn.Type)
            .IsRequired();
        builder
            .Property(x => x.TaxInclusiveTotal)
            .HasColumnName("tax_inclusive_total")
            .HasColumnType(FiscalExactColumn.Type)
            .IsRequired();
        builder.Ignore(x => x.Amounts);

        builder
            .HasMany(x => x.Taxes)
            .WithOne()
            .HasForeignKey(x => x.OrderLineId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(x => x.Taxes).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder
            .HasOne<Item>()
            .WithMany()
            .HasForeignKey(x => x.ItemId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(x => x.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.OrderId).HasDatabaseName("ix_sales_order_lines_order");
        builder
            .HasIndex(x => new { x.TenantId, x.CompanyId })
            .HasDatabaseName("ix_sales_order_lines_tenant_company");
        builder.HasIndex(x => x.ItemId).HasDatabaseName("ix_sales_order_lines_item");
        builder.HasIndex(x => x.WarehouseId).HasDatabaseName("ix_sales_order_lines_warehouse");
    }
}
