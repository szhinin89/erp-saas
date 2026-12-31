using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Items.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP.Infrastructure.Persistence.Configurations.Items;

public sealed class ItemCategoryNodeConfiguration : IEntityTypeConfiguration<ItemCategoryNode>
{
    public void Configure(EntityTypeBuilder<ItemCategoryNode> builder)
    {
        builder.ToTable("item_category_nodes");

        builder.HasKey(e => e.Id);
        builder.HasAlternateKey(e => new { e.Id, e.TenantId, e.CompanyId });
        builder
            .HasOne<Company>()
            .WithMany()
            .HasForeignKey(e => e.CompanyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(e => e.Code).HasMaxLength(20).IsRequired();
        builder.Property(e => e.Name).HasMaxLength(120).IsRequired();
        builder.Property(e => e.Description).HasMaxLength(500);
        builder.Property(e => e.Path).HasMaxLength(500).IsRequired().HasDefaultValue("/");
        builder.Property(e => e.Level).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(e => e.SortOrder).HasDefaultValue(0);
        builder
            .Property(e => e.IsSystemSeeded)
            .HasColumnName("is_system_seeded")
            .IsRequired()
            .HasDefaultValue(false);

        builder
            .HasOne<ItemCategoryNode>()
            .WithMany()
            .HasForeignKey(e => new { e.ParentId, e.TenantId, e.CompanyId })
            .HasPrincipalKey(e => new { e.Id, e.TenantId, e.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => new { e.TenantId, e.CompanyId, e.Code }).IsUnique();
        builder.HasIndex(e => new { e.TenantId, e.CompanyId, e.ParentId });
        builder.HasIndex(e => new { e.TenantId, e.CompanyId, e.Path });
        builder.HasIndex(e => new { e.TenantId, e.CompanyId, e.IsActive });
    }
}
