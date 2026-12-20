using ERP.Domain.MasterData.Entities;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Sales.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP.Infrastructure.Persistence.Configurations.Sales;

public sealed class SalesOrderInvoiceLinkConfiguration
    : IEntityTypeConfiguration<SalesOrderInvoiceLink>
{
    public void Configure(EntityTypeBuilder<SalesOrderInvoiceLink> builder)
    {
        builder.ToTable(
            "sales_order_invoice_links",
            t =>
            {
                t.HasCheckConstraint(
                    "chk_sales_order_invoice_links_closure",
                    "(\"closed_at\" IS NULL AND \"closed_by\" IS NULL AND \"closure\" IS NULL AND \"close_reason\" IS NULL) OR (\"closed_at\" IS NOT NULL AND \"closed_by\" IS NOT NULL AND \"closure\" IN (1, 2) AND \"close_reason\" IS NOT NULL)"
                );
            }
        );

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.CompanyId).HasColumnName("company_id").IsRequired();
        builder.Property(x => x.BranchId).HasColumnName("branch_id").IsRequired();
        builder.Property(x => x.OrderId).HasColumnName("order_id").IsRequired();
        builder.Property(x => x.InvoiceId).HasColumnName("invoice_id").IsRequired();
        builder.Property(x => x.LinkedAt).HasColumnName("linked_at").IsRequired();
        builder.Property(x => x.LinkedBy).HasColumnName("linked_by").IsRequired();
        builder.Property(x => x.ClosedAt).HasColumnName("closed_at");
        builder.Property(x => x.ClosedBy).HasColumnName("closed_by");
        builder.Property(x => x.Closure).HasColumnName("closure").HasConversion<int?>();
        builder
            .Property(x => x.CloseReason)
            .HasColumnName("close_reason")
            .HasMaxLength(SalesOrderInvoiceLink.ReasonMaxLen);
        builder.Ignore(x => x.IsOpen);
        builder.Ignore(x => x.IsReleased);

        builder
            .HasOne<SalesOrder>()
            .WithMany()
            .HasForeignKey(x => x.OrderId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_sales_order_invoice_links_order");
        builder
            .HasOne<SalesInvoice>()
            .WithMany()
            .HasForeignKey(x => x.InvoiceId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_sales_order_invoice_links_invoice");

        builder
            .HasIndex(x => x.InvoiceId)
            .IsUnique()
            .HasDatabaseName("uq_sales_order_invoice_links_invoice");
        // Un solo vínculo vigente por pedido; los cerrados se conservan como historial.
        builder
            .HasIndex(x => x.OrderId)
            .IsUnique()
            .HasFilter("\"closed_at\" IS NULL")
            .HasDatabaseName("uq_sales_order_invoice_links_open_order");
        builder
            .HasIndex(x => new { x.TenantId, x.CompanyId })
            .HasDatabaseName("ix_sales_order_invoice_links_tenant_company");
    }
}
