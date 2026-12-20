using ERP.Domain.Modules.Sales.Entities;
using ERP.Infrastructure.Audit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP.Infrastructure.Persistence.Configurations.Sales;

public sealed class SalesOrderAuditConfiguration : IEntityTypeConfiguration<SalesOrderAudit>
{
    public void Configure(EntityTypeBuilder<SalesOrderAudit> builder)
    {
        builder.ConfigureAuditBase("sales_order_audits");

        builder.Property(x => x.CompanyId).HasColumnName("company_id").IsRequired();
        builder.Property(x => x.BranchId).HasColumnName("branch_id").IsRequired();
        builder
            .Property(x => x.OrderNumber)
            .HasColumnName("order_number")
            .HasMaxLength(SalesOrder.OrderNumberMaxLen)
            .IsRequired();
        builder
            .Property(x => x.TotalAmount)
            .HasColumnName("total_amount")
            .HasColumnType("numeric(18,2)")
            .IsRequired();
        builder
            .Property(x => x.PreviousSnapshot)
            .HasColumnName("previous_snapshot")
            .HasColumnType("jsonb");
        builder
            .Property(x => x.NewSnapshot)
            .HasColumnName("new_snapshot")
            .HasColumnType("jsonb")
            .IsRequired();
    }
}
