using ERP.Domain.Common;
using ERP.Domain.Modules.Labels.Entities;
using ERP.Infrastructure.Audit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
namespace ERP.Infrastructure.Persistence.Configurations.Labels;

internal static class LabelMapping
{
    public static void Columns<T>(EntityTypeBuilder<T> b) where T : class
    {
        foreach (var property in b.Metadata.GetProperties())
            property.SetColumnName(property.Name switch { "GapXMm" => "gap_x_mm", "GapYMm" => "gap_y_mm", _ => System.Text.RegularExpressions.Regex.Replace(property.Name, "([a-z0-9])([A-Z])", "$1_$2").ToLowerInvariant() });
    }
    public static void Common<T>(EntityTypeBuilder<T> b, string table) where T : AuditableEntity, ICompanyOperationalEntity
    {
        b.ToTable(table);
        b.HasKey(x => x.Id);
        b.Property(x => x.TenantId).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        b.Property(x => x.CompanyId).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        b.HasAlternateKey(x => new { x.TenantId, x.CompanyId, x.Id });
        Columns(b);
        b.Property<uint>("xmin").HasColumnType("xid").ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();
    }
}
public sealed class LabelTemplateConfiguration : IEntityTypeConfiguration<LabelTemplate>
{
    public void Configure(EntityTypeBuilder<LabelTemplate> b)
    {
        LabelMapping.Common(b, "label_templates");
        b.Property(x => x.Name).HasMaxLength(150).IsRequired();
        b.Property(x => x.NormalizedName).HasMaxLength(150).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.CompanyId, x.NormalizedName }).IsUnique();
        b.HasOne<LabelTemplateVersion>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.CompanyId, TemplateId = x.Id, x.CurrentPublishedVersionId })
            .HasPrincipalKey(x => new { x.TenantId, x.CompanyId, x.TemplateId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        LabelMapping.Columns(b);
        b.ToTable(t => t.HasCheckConstraint("ck_label_template_numbers", "last_version_number > 0 AND (draft_version_number IS NULL OR draft_version_number > 0)"));
    }
}
public sealed class LabelTemplateVersionConfiguration : IEntityTypeConfiguration<LabelTemplateVersion>
{
    public void Configure(EntityTypeBuilder<LabelTemplateVersion> b)
    {
        LabelMapping.Common(b, "label_template_versions");
        b.HasAlternateKey(x => new { x.TenantId, x.CompanyId, x.TemplateId, x.Id });
        b.HasOne<LabelTemplate>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId, x.TemplateId })
            .HasPrincipalKey(x => new { x.TenantId, x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.CompanyId, x.TemplateId, x.VersionNumber }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.CompanyId, x.TemplateId }).IsUnique().HasFilter("NOT is_published");
        b.Property(x => x.DefinitionJson).HasColumnType("jsonb").IsRequired();
        b.Property(x => x.WidthMm).HasPrecision(5, 2);
        b.Property(x => x.HeightMm).HasPrecision(5, 2);
        LabelMapping.Columns(b);
        b.ToTable(t => {
            t.HasCheckConstraint("ck_label_version_number", "version_number > 0 AND schema_version = 1");
            t.HasCheckConstraint("ck_label_version_size", "width_mm BETWEEN 10 AND 500 AND height_mm BETWEEN 10 AND 500");
            t.HasCheckConstraint("ck_label_publication", "(is_published AND published_at IS NOT NULL AND published_by IS NOT NULL) OR (NOT is_published AND published_at IS NULL AND published_by IS NULL)");
        });
    }
}
public sealed class LabelPaperFormatConfiguration : IEntityTypeConfiguration<LabelPaperFormat>
{
    public void Configure(EntityTypeBuilder<LabelPaperFormat> b)
    {
        LabelMapping.Common(b, "label_paper_formats");
        b.Property(x => x.Name).HasMaxLength(150).IsRequired();
        b.Property(x => x.NormalizedName).HasMaxLength(150).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.CompanyId, x.NormalizedName }).IsUnique();
        foreach (var name in new[] { "WidthMm", "HeightMm", "LeftMm", "TopMm", "RightMm", "BottomMm", "GapXMm", "GapYMm" })
            b.Property<decimal>(name).HasPrecision(5, 2);
        LabelMapping.Columns(b);
        b.ToTable(t => t.HasCheckConstraint("ck_label_paper_geometry",
            "width_mm BETWEEN 10 AND 500 AND height_mm BETWEEN 10 AND 500 AND left_mm >= 0 AND top_mm >= 0 AND right_mm >= 0 AND bottom_mm >= 0 AND left_mm + right_mm < width_mm AND top_mm + bottom_mm < height_mm AND columns > 0 AND rows > 0 AND gap_x_mm >= 0 AND gap_y_mm >= 0 AND (NOT is_roll OR (rows = 1 AND columns = 1))"));
    }
}
public sealed class LabelContextDefaultConfiguration : IEntityTypeConfiguration<LabelContextDefault>
{
    public void Configure(EntityTypeBuilder<LabelContextDefault> b)
    {
        LabelMapping.Common(b, "label_context_defaults");
        b.Property(x => x.Context).HasConversion<int>();
        b.Property(x => x.ProfileName).HasMaxLength(100).IsRequired();
        b.Property(x => x.IsActive).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.CompanyId, x.Context }).IsUnique();
        b.HasOne<LabelTemplate>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId, x.TemplateId })
            .HasPrincipalKey(x => new { x.TenantId, x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<LabelPaperFormat>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId, x.PaperFormatId })
            .HasPrincipalKey(x => new { x.TenantId, x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        LabelMapping.Columns(b);
        b.ToTable(t => t.HasCheckConstraint("ck_label_default_profile", "context BETWEEN 0 AND 3 AND dpi IN (203, 300)"));
    }
}
public sealed class LabelConfigurationAuditConfiguration : IEntityTypeConfiguration<LabelConfigurationAudit>
{
    public void Configure(EntityTypeBuilder<LabelConfigurationAudit> b)
    {
        b.ConfigureAuditBase("label_configuration_audit");
        b.Property(x => x.CompanyId).IsRequired();
        b.Property(x => x.Resource).HasMaxLength(40).IsRequired();
        LabelMapping.Columns(b);
    }
}
