using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Pricing.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP.Infrastructure.Persistence.Configurations.Pricing;

public sealed class PresentationPriceConfiguration : IEntityTypeConfiguration<PresentationPrice>
{
    public void Configure(EntityTypeBuilder<PresentationPrice> builder)
    {
        builder.ToTable(
            "presentation_prices",
            t => t.HasCheckConstraint("ck_presentation_prices_price_non_negative", "price >= 0")
        );

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.CompanyId).HasColumnName("company_id").IsRequired();
        builder.Property(x => x.ItemId).HasColumnName("item_id").IsRequired();
        builder.Property(x => x.PackagingLevelId).HasColumnName("packaging_level_id").IsRequired();
        builder.Property(x => x.PriceListId).HasColumnName("price_list_id");
        builder
            .Property(x => x.Price)
            .HasColumnName("price")
            .HasColumnType("numeric(18,6)")
            .IsRequired();
        builder.Property(x => x.IsActive).HasColumnName("is_active").IsRequired();

        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by");

        builder
            .Property<uint>("xmin")
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .IsRequired()
            .ValueGeneratedOnAddOrUpdate()
            .IsConcurrencyToken();

        builder
            .HasOne<Item>()
            .WithMany()
            .HasForeignKey(x => new { x.ItemId, x.TenantId, x.CompanyId })
            .HasPrincipalKey(x => new { x.Id, x.TenantId, x.CompanyId })
            .HasConstraintName("fk_presentation_prices_item")
            .OnDelete(DeleteBehavior.Restrict);

        // CompanyId es propiedad shadow de ItemPackagingLevel: claves por nombre.
        builder
            .HasOne<ItemPackagingLevel>()
            .WithMany()
            .HasForeignKey("PackagingLevelId", "ItemId", "TenantId", "CompanyId")
            .HasPrincipalKey("Id", "ItemId", "TenantId", "CompanyId")
            .HasConstraintName("fk_presentation_prices_packaging_level")
            .OnDelete(DeleteBehavior.Restrict);

        // Lista null (precio general): MATCH SIMPLE omite las dos FK siguientes.
        builder
            .HasOne<PriceList>()
            .WithMany()
            .HasForeignKey(x => new { x.PriceListId, x.TenantId, x.CompanyId })
            .HasPrincipalKey(x => new { x.Id, x.TenantId, x.CompanyId })
            .HasConstraintName("fk_presentation_prices_price_list")
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<PriceListItem>()
            .WithMany()
            .HasForeignKey(x => new { x.PriceListId, x.ItemId, x.TenantId, x.CompanyId })
            .HasPrincipalKey(x => new { x.PriceListId, x.ItemId, x.TenantId, x.CompanyId })
            .HasConstraintName("fk_presentation_prices_price_list_item")
            .OnDelete(DeleteBehavior.Restrict);

        builder
            .HasIndex(x => new { x.ItemId, x.TenantId, x.CompanyId })
            .HasDatabaseName("ix_presentation_prices_item");
        builder
            .HasIndex(x => new { x.PackagingLevelId, x.ItemId, x.TenantId, x.CompanyId })
            .HasDatabaseName("ix_presentation_prices_packaging_level");
        builder
            .HasIndex(x => new { x.PriceListId, x.TenantId, x.CompanyId })
            .HasDatabaseName("ix_presentation_prices_price_list");
        builder
            .HasIndex(x => new { x.PriceListId, x.ItemId, x.TenantId, x.CompanyId })
            .HasDatabaseName("ix_presentation_prices_price_list_item");

        // Unicidad independiente de is_active: una configuración inactiva conserva su identidad.
        builder
            .HasIndex(x => new { x.TenantId, x.CompanyId, x.ItemId, x.PackagingLevelId })
            .IsUnique()
            .HasDatabaseName("uq_presentation_prices_general")
            .HasFilter("price_list_id IS NULL");
        builder
            .HasIndex(x => new
            {
                x.TenantId,
                x.CompanyId,
                x.ItemId,
                x.PackagingLevelId,
                x.PriceListId,
            })
            .IsUnique()
            .HasDatabaseName("uq_presentation_prices_price_list")
            .HasFilter("price_list_id IS NOT NULL");
    }
}
