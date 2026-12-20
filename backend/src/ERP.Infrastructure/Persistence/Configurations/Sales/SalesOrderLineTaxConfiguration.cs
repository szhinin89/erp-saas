using ERP.Domain.Modules.Sales.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP.Infrastructure.Persistence.Configurations.Sales;

public sealed class SalesOrderLineTaxConfiguration : IEntityTypeConfiguration<SalesOrderLineTax>
{
    public void Configure(EntityTypeBuilder<SalesOrderLineTax> builder)
    {
        builder.ToTable(
            "sales_order_line_taxes",
            t =>
                t.HasCheckConstraint(
                    "chk_sales_order_line_taxes_amounts",
                    "\"taxable_base\" >= 0 AND \"tax_amount\" >= 0"
                )
        );

        builder.HasKey(x => x.Id);
        // El dominio asigna el id: una fila nueva en una línea existente debe insertarse.
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever().IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.CompanyId).HasColumnName("company_id").IsRequired();
        builder.Property(x => x.BranchId).HasColumnName("branch_id").IsRequired();
        builder.Property(x => x.OrderLineId).HasColumnName("order_line_id").IsRequired();
        builder
            .Property(x => x.TaxCode)
            .HasColumnName("tax_code")
            .HasMaxLength(SalesOrderLineTax.TaxCodeMaxLen)
            .IsRequired();
        builder
            .Property(x => x.TaxRateCode)
            .HasColumnName("tax_rate_code")
            .HasMaxLength(SalesOrderLineTax.TaxCodeMaxLen)
            .IsRequired();
        builder
            .Property(x => x.TaxName)
            .HasColumnName("tax_name")
            .HasMaxLength(SalesOrderLineTax.TaxNameMaxLen)
            .IsRequired();
        builder.Property(x => x.Rate).HasColumnName("rate").HasColumnType("numeric(10,4)");
        builder
            .Property(x => x.CalculationType)
            .HasColumnName("calculation_type")
            .HasConversion<int>()
            .IsRequired();
        builder
            .Property(x => x.TaxableBase)
            .HasColumnName("taxable_base")
            .HasColumnType(FiscalExactColumn.Type)
            .IsRequired();
        builder
            .Property(x => x.TaxAmount)
            .HasColumnName("tax_amount")
            .HasColumnType(FiscalExactColumn.Type)
            .IsRequired();

        builder
            .HasIndex(x => new { x.OrderLineId, x.TaxCode })
            .IsUnique()
            .HasDatabaseName("uq_sales_order_line_taxes_line_code");
        builder
            .HasIndex(x => new { x.TenantId, x.CompanyId })
            .HasDatabaseName("ix_sales_order_line_taxes_tenant_company");
    }
}
