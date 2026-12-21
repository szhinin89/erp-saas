using ERP.Domain.Modules.Finance.Entities;
using ERP.Domain.Modules.Sales.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP.Infrastructure.Persistence.Configurations.Sales;

/// <summary>
/// SALES-RETURN-CUSTOMER-ADVANCE-01 (B04) — anticipos aplicados por una factura. FK compuestas de
/// alcance: la factura y el anticipo pertenecen al mismo tenant y empresa que la fila; un anticipo
/// aparece una sola vez por factura.
/// </summary>
public sealed class SalesInvoiceAdvanceApplicationConfiguration
    : IEntityTypeConfiguration<SalesInvoiceAdvanceApplication>
{
    public void Configure(EntityTypeBuilder<SalesInvoiceAdvanceApplication> builder)
    {
        builder.ToTable(
            "sales_invoice_advance_applications",
            t =>
            {
                t.HasCheckConstraint(
                    "chk_sales_invoice_advance_applications_amount_positive",
                    "\"amount\" > 0"
                );
                t.HasCheckConstraint(
                    "chk_sales_invoice_advance_applications_sort_order",
                    "\"sort_order\" >= 1"
                );
            }
        );

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.CompanyId).HasColumnName("company_id").IsRequired();
        builder.Property(x => x.InvoiceId).HasColumnName("sales_invoice_id").IsRequired();
        builder
            .Property(x => x.CustomerAdvanceId)
            .HasColumnName("customer_advance_id")
            .IsRequired();
        builder
            .Property(x => x.Amount)
            .HasColumnName("amount")
            .HasColumnType("numeric(18,2)")
            .IsRequired();
        builder.Property(x => x.SortOrder).HasColumnName("sort_order").IsRequired();

        builder
            .HasOne<CustomerAdvance>()
            .WithMany()
            .HasForeignKey(x => new
            {
                x.CustomerAdvanceId,
                x.TenantId,
                x.CompanyId,
            })
            .HasPrincipalKey(x => new
            {
                x.Id,
                x.TenantId,
                x.CompanyId,
            })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_sales_invoice_advance_applications_advance_scope");

        builder
            .HasIndex(x => new { x.InvoiceId, x.CustomerAdvanceId })
            .IsUnique()
            .HasDatabaseName("uq_sales_invoice_advance_applications_invoice_advance");
        builder
            .HasIndex(x => new { x.TenantId, x.CustomerAdvanceId })
            .HasDatabaseName("ix_sales_invoice_advance_applications_tenant_advance");
    }
}
