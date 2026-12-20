using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Sales.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP.Infrastructure.Persistence.Configurations.Sales;

/// <summary>Correlativo interno de pedidos: una fila por (tenant, empresa). No es SRI.</summary>
public sealed class SalesOrderSequenceConfiguration : IEntityTypeConfiguration<SalesOrderSequence>
{
    public void Configure(EntityTypeBuilder<SalesOrderSequence> builder)
    {
        builder.ToTable(
            "sales_order_sequences",
            t =>
                t.HasCheckConstraint(
                    "chk_sales_order_sequences_current_seq_positive",
                    "\"current_seq\" >= 1"
                )
        );

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.CompanyId).HasColumnName("company_id").IsRequired();
        builder.Property(x => x.NextOrderNumber).HasColumnName("current_seq").IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();

        builder
            .HasOne<Company>()
            .WithMany()
            .HasForeignKey(x => x.CompanyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder
            .HasIndex(x => new { x.TenantId, x.CompanyId })
            .IsUnique()
            .HasDatabaseName("uq_sales_order_sequences_tenant_company");
    }
}
