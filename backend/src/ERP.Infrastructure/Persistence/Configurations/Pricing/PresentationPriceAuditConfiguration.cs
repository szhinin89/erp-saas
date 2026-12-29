using ERP.Domain.Modules.Pricing.Entities;
using ERP.Infrastructure.Audit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP.Infrastructure.Persistence.Configurations.Pricing;

public sealed class PresentationPriceAuditConfiguration
    : IEntityTypeConfiguration<PresentationPriceAudit>
{
    public void Configure(EntityTypeBuilder<PresentationPriceAudit> builder)
    {
        builder.ConfigureAuditBase("presentation_price_audit");

        builder.Property(x => x.CompanyId).HasColumnName("company_id").IsRequired();
        builder.Property(x => x.ItemId).HasColumnName("item_id").IsRequired();
        builder.Property(x => x.PackagingLevelId).HasColumnName("packaging_level_id").IsRequired();
        builder.Property(x => x.PriceListId).HasColumnName("price_list_id");
        builder.Property(x => x.OldPrice).HasColumnName("old_price").HasColumnType("numeric(18,6)");
        builder
            .Property(x => x.NewPrice)
            .HasColumnName("new_price")
            .HasColumnType("numeric(18,6)")
            .IsRequired();

        builder
            .HasIndex(x => new
            {
                x.TenantId,
                x.ItemId,
                x.OccurredAtUtc,
            })
            .HasDatabaseName("ix_presentation_price_audit_item_occurred_at");
    }
}
