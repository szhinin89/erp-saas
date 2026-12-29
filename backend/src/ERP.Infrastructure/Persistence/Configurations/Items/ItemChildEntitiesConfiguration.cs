using ERP.Domain.Modules.Items.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP.Infrastructure.Persistence.Configurations.Items;

public sealed class ItemImageConfiguration : IEntityTypeConfiguration<ItemImage>
{
    public void Configure(EntityTypeBuilder<ItemImage> builder)
    {
        builder.ToTable("item_images");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ItemId).HasColumnName("item_id").IsRequired();
        builder.Property(x => x.VariantId).HasColumnName("variant_id");
        builder.Property(x => x.StorageObjectId).HasColumnName("storage_object_id").IsRequired();
        builder.Property(x => x.AltText).HasColumnName("alt_text").HasMaxLength(200);
        builder.Property(x => x.IsMain).HasColumnName("is_main").IsRequired();
        builder.Property(x => x.IsEcommerce).HasColumnName("is_ecommerce").IsRequired();
        builder.Property(x => x.SortOrder).HasColumnName("sort_order").IsRequired();
        builder.Property(x => x.IsActive).HasColumnName("is_active").IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by");

        builder.HasIndex(x => x.ItemId).HasDatabaseName("ix_item_images_item");
    }
}

public sealed class ItemUnitConversionConfiguration : IEntityTypeConfiguration<ItemUnitConversion>
{
    public void Configure(EntityTypeBuilder<ItemUnitConversion> builder)
    {
        builder.ToTable("item_unit_conversions");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ItemId).HasColumnName("item_id").IsRequired();
        builder
            .Property(x => x.FromUomCode)
            .HasColumnName("from_uom_code")
            .HasMaxLength(10)
            .IsRequired();
        builder
            .Property(x => x.ToUomCode)
            .HasColumnName("to_uom_code")
            .HasMaxLength(10)
            .IsRequired();
        builder
            .Property(x => x.Factor)
            .HasColumnName("factor")
            .HasColumnType("numeric(18,10)")
            .IsRequired();
        builder.Property(x => x.IsActive).HasColumnName("is_active").IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by");

        builder
            .HasIndex(x => new
            {
                x.ItemId,
                x.FromUomCode,
                x.ToUomCode,
            })
            .IsUnique()
            .HasDatabaseName("uq_item_unit_conversion");
    }
}

public sealed class ItemSubstituteConfiguration : IEntityTypeConfiguration<ItemSubstitute>
{
    public void Configure(EntityTypeBuilder<ItemSubstitute> builder)
    {
        builder.ToTable("item_substitutes");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ItemId).HasColumnName("item_id").IsRequired();
        builder.Property(x => x.SubstituteItemId).HasColumnName("substitute_item_id").IsRequired();
        builder.Property(x => x.Priority).HasColumnName("priority").IsRequired();
        builder.Property(x => x.Note).HasColumnName("note").HasMaxLength(200);
        builder.Property(x => x.IsActive).HasColumnName("is_active").IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by");

        builder
            .HasIndex(x => new { x.ItemId, x.SubstituteItemId })
            .IsUnique()
            .HasDatabaseName("uq_item_substitute");
    }
}

public sealed class ItemPackagingLevelConfiguration : IEntityTypeConfiguration<ItemPackagingLevel>
{
    public void Configure(EntityTypeBuilder<ItemPackagingLevel> builder)
    {
        builder.ToTable("item_packaging_levels");
        builder.Property<Guid>("CompanyId").HasColumnName("company_id").IsRequired();

        builder.HasKey(x => x.Id);
        // PRICING-PRESENTATIONS-01: destino de la FK compuesta de presentation_prices.
        builder.HasAlternateKey("Id", "ItemId", "TenantId", "CompanyId");
        // El Id lo genera siempre el dominio. Sin esto, EF adjunta como Modified (no Added) una presentación
        // agregada por navegación a un ítem ya persistido y no puede fijar CompanyId, parte de la clave alternativa.
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ItemId).HasColumnName("item_id").IsRequired();
        builder.Property(x => x.Name).HasColumnName("name").HasMaxLength(50).IsRequired();
        builder.Property(x => x.Level).HasColumnName("level").IsRequired();
        builder
            .Property(x => x.BaseQuantity)
            .HasColumnName("base_quantity")
            .HasColumnType("numeric(18,10)")
            .IsRequired();
        builder.Property(x => x.UomCode).HasColumnName("uom_code").HasMaxLength(10).IsRequired();
        builder.Property(x => x.Barcode).HasColumnName("barcode").HasMaxLength(100);
        builder
            .Property(x => x.Weight)
            .HasColumnName("weight")
            .HasPrecision(10, ItemPrecision.PackagingWeight);
        builder.Property(x => x.IsBaseUnit).HasColumnName("is_base_unit").IsRequired();
        builder
            .Property(x => x.IsPurchaseDefault)
            .HasColumnName("is_purchase_default")
            .IsRequired();
        builder.Property(x => x.IsSaleDefault).HasColumnName("is_sale_default").IsRequired();
        builder.Property(x => x.IsActive).HasColumnName("is_active").IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by");

        builder
            .HasIndex(x => new { x.ItemId, x.Level })
            .IsUnique()
            .HasDatabaseName("uq_item_packaging_level");

        // OV-OBS-03 — una presentación por producto + unidad + factor (Caja x6, x12 y x24 conviven);
        // sin filtro por estado: una presentación inactiva conserva su identidad.
        builder
            .HasIndex(x => new { x.ItemId, x.UomCode, x.BaseQuantity })
            .IsUnique()
            .HasDatabaseName("uq_item_packaging_uom_base_quantity");

        builder
            .HasIndex("TenantId", "CompanyId", "Barcode")
            .IsUnique()
            .HasDatabaseName("ix_item_packaging_levels_barcode")
            .HasFilter("barcode IS NOT NULL");
    }
}

/// <summary>TAX-LINE-SSOT-ICE-IRBPNR-01 (ADR-032 §3.2).</summary>
public sealed class ItemSpecialTaxConfigurationConfiguration
    : IEntityTypeConfiguration<ItemSpecialTaxConfiguration>
{
    public void Configure(EntityTypeBuilder<ItemSpecialTaxConfiguration> builder)
    {
        builder.ToTable("item_special_tax_configurations");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ItemId).HasColumnName("item_id").IsRequired();
        builder
            .Property(x => x.SriTaxCategoryCode)
            .HasColumnName("sri_tax_category_code")
            .HasMaxLength(ItemSpecialTaxConfiguration.SriTaxCategoryCodeMaxLen)
            .IsRequired();
        builder
            .Property(x => x.TaxCatalogCode)
            .HasColumnName("tax_catalog_code")
            .HasMaxLength(ItemSpecialTaxConfiguration.TaxCatalogCodeMaxLen)
            .IsRequired();
        builder.Property(x => x.IsActive).HasColumnName("is_active").IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by");

        builder
            .HasIndex(x => new { x.ItemId, x.SriTaxCategoryCode })
            .IsUnique()
            .HasDatabaseName("uq_item_special_tax_configuration");
        builder
            .HasIndex(x => x.TenantId)
            .HasDatabaseName("ix_item_special_tax_configurations_tenant");
    }
}
