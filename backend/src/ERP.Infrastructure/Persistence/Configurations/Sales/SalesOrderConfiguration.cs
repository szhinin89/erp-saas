using ERP.Domain.MasterData.Entities;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP.Infrastructure.Persistence.Configurations.Sales;

public sealed class SalesOrderConfiguration : IEntityTypeConfiguration<SalesOrder>
{
    public void Configure(EntityTypeBuilder<SalesOrder> builder)
    {
        builder.ToTable(
            "sales_orders",
            t =>
            {
                t.HasCheckConstraint("chk_sales_orders_status", "\"status\" IN (1, 4)");
                t.HasCheckConstraint(
                    "chk_sales_orders_cancellation",
                    "(\"status\" = 4) = (\"cancelled_reason\" IS NOT NULL AND \"cancelled_at\" IS NOT NULL AND \"cancelled_by\" IS NOT NULL)"
                );
            }
        );

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.CompanyId).HasColumnName("company_id").IsRequired();
        builder.Property(x => x.BranchId).HasColumnName("branch_id").IsRequired();

        builder
            .Property(x => x.OrderNumber)
            .HasColumnName("order_number")
            .HasMaxLength(SalesOrder.OrderNumberMaxLen)
            .IsRequired();
        builder.Property(x => x.OrderDate).HasColumnName("order_date").IsRequired();
        builder.Property(x => x.CustomerId).HasColumnName("customer_id").IsRequired();
        builder
            .Property(x => x.CustomerName)
            .HasColumnName("customer_name")
            .HasMaxLength(SalesOrder.CustomerNameMaxLen)
            .IsRequired();
        builder
            .Property(x => x.CustomerTaxId)
            .HasColumnName("customer_tax_id")
            .HasMaxLength(SalesOrder.CustomerTaxIdMaxLen)
            .IsRequired();
        builder.Property(x => x.PaymentTermId).HasColumnName("payment_term_id").IsRequired();
        builder
            .Property(x => x.PaymentTermName)
            .HasColumnName("payment_term_name")
            .HasMaxLength(PaymentTermSnapshot.NameMaxLen)
            .IsRequired();
        builder
            .Property(x => x.PaymentTermInstallments)
            .HasColumnName("payment_term_installments")
            .IsRequired();
        builder
            .Property(x => x.PaymentTermDaysBetween)
            .HasColumnName("payment_term_days_between")
            .IsRequired();
        builder
            .Property(x => x.Notes)
            .HasColumnName("notes")
            .HasMaxLength(SalesOrder.NotesMaxLen);
        builder.Property(x => x.Status).HasColumnName("status").HasConversion<int>().IsRequired();
        builder
            .Property(x => x.CancelledReason)
            .HasColumnName("cancelled_reason")
            .HasMaxLength(SalesOrder.ReasonMaxLen);
        builder.Property(x => x.CancelledAt).HasColumnName("cancelled_at");
        builder.Property(x => x.CancelledBy).HasColumnName("cancelled_by");

        builder.Property(x => x.ClientRequestId).HasColumnName("client_request_id").IsRequired();
        builder
            .Property(x => x.RequestPayloadHash)
            .HasColumnName("request_payload_hash")
            .HasMaxLength(ERP.Domain.Common.ClientRequestKey.PayloadHashLength)
            .IsRequired();

        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by");

        // Token de concurrencia (xid de PostgreSQL), expuesto para el contrato de edición.
        builder
            .Property(x => x.RowVersion)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .IsRequired()
            .ValueGeneratedOnAddOrUpdate()
            .IsConcurrencyToken();

        builder.Ignore(x => x.TotalAmount);

        builder
            .HasMany(x => x.Lines)
            .WithOne()
            .HasForeignKey(x => x.OrderId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(x => x.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder
            .HasOne<BusinessPartner>()
            .WithMany()
            .HasForeignKey(x => x.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<PaymentTerm>()
            .WithMany()
            .HasForeignKey(x => x.PaymentTermId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<Company>()
            .WithMany()
            .HasForeignKey(x => x.CompanyId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<ERP.Domain.Branches.Entities.Branch>()
            .WithMany()
            .HasForeignKey(x => x.BranchId)
            .OnDelete(DeleteBehavior.Restrict);

        builder
            .HasIndex(x => new
            {
                x.TenantId,
                x.CompanyId,
                x.OrderNumber,
            })
            .IsUnique()
            .HasDatabaseName("uq_sales_orders_tenant_company_number");
        builder
            .HasIndex(x => new { x.TenantId, x.ClientRequestId })
            .IsUnique()
            .HasDatabaseName("uq_sales_orders_tenant_client_request");
        builder
            .HasIndex(x => new
            {
                x.TenantId,
                x.CompanyId,
                x.Status,
                x.OrderDate,
            })
            .HasDatabaseName("ix_sales_orders_tenant_company_status_date");
        builder
            .HasIndex(x => new { x.TenantId, x.CustomerId })
            .HasDatabaseName("ix_sales_orders_tenant_customer");
    }
}
