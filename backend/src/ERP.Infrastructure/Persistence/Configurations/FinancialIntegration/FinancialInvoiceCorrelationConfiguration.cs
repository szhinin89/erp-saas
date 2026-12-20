using ERP.Domain.Access.Entities;
using ERP.Domain.FinancialIntegration;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Sales.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP.Infrastructure.Persistence.Configurations.FinancialIntegration;

/// <summary>
/// ZH-PLATFORM-F5-B2 — correlación obligación externa ↔ factura. Unicidad GLOBAL por
/// <c>external_operation_id</c> (una obligación nunca genera dos facturas ni se redirige a otra empresa), y
/// como mucho una correlación por factura. Sin borrado en cascada ni datos sensibles.
/// </summary>
public sealed class FinancialInvoiceCorrelationConfiguration : IEntityTypeConfiguration<FinancialInvoiceCorrelation>
{
    internal const string StatusCheck = "IN ('Received', 'DraftCreated', 'Authorized', 'Rejected')";

    public void Configure(EntityTypeBuilder<FinancialInvoiceCorrelation> builder)
    {
        builder.ToTable(
            "financial_invoice_correlations",
            t =>
            {
                t.HasCheckConstraint("ck_financial_invoice_correlations_status", "status " + StatusCheck);
                t.HasCheckConstraint("ck_financial_invoice_correlations_attempts", "attempt_count >= 1");
                t.HasCheckConstraint(
                    "ck_financial_invoice_correlations_invoice",
                    "(status IN ('Received', 'Rejected') AND sales_invoice_id IS NULL) "
                        + "OR (status IN ('DraftCreated', 'Authorized') AND sales_invoice_id IS NOT NULL)"
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_financial_invoice_correlations");
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder
            .Property(x => x.ExternalOperationId)
            .HasColumnName("external_operation_id")
            .HasMaxLength(FinancialInvoiceCorrelation.ExternalOperationIdMaxLength)
            .IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.CompanyId).HasColumnName("company_id").IsRequired();
        builder.Property(x => x.BranchId).HasColumnName("branch_id").IsRequired();
        builder.Property(x => x.CashRegisterId).HasColumnName("cash_register_id").IsRequired();
        builder.Property(x => x.EmissionPointId).HasColumnName("emission_point_id").IsRequired();
        builder.Property(x => x.TechnicalClientId).HasColumnName("technical_client_id").HasMaxLength(128).IsRequired();
        builder.Property(x => x.TechnicalActorId).HasColumnName("technical_actor_id").IsRequired();
        builder.Property(x => x.OperatorUserId).HasColumnName("operator_user_id").IsRequired();
        builder.Property(x => x.RequestFingerprint).HasColumnName("request_fingerprint").HasMaxLength(80).IsRequired();
        builder.Property(x => x.SalesInvoiceId).HasColumnName("sales_invoice_id");
        builder
            .Property(x => x.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(x => x.AttemptCount).HasColumnName("attempt_count").IsRequired();
        builder.Property(x => x.LastFailureCode).HasColumnName("last_failure_code").HasMaxLength(200);
        builder.Property(x => x.LastFailureAtUtc).HasColumnName("last_failure_at_utc");
        builder.Property(x => x.LeaseId).HasColumnName("lease_id");
        builder.Property(x => x.LeaseExpiresAtUtc).HasColumnName("lease_expires_at_utc");
        builder.Property(x => x.AuthorizedAtUtc).HasColumnName("authorized_at_utc");
        builder.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
        builder.Property(x => x.UpdatedAtUtc).HasColumnName("updated_at_utc").IsRequired();

        builder
            .HasIndex(x => x.ExternalOperationId)
            .IsUnique()
            .HasDatabaseName("ux_financial_invoice_correlations_external_operation");
        builder
            .HasIndex(x => x.SalesInvoiceId)
            .IsUnique()
            .HasFilter("sales_invoice_id IS NOT NULL")
            .HasDatabaseName("ux_financial_invoice_correlations_sales_invoice");
        builder
            .HasIndex(x => new { x.TenantId, x.CompanyId, x.Status })
            .HasDatabaseName("ix_financial_invoice_correlations_company_status");

        builder.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_financial_invoice_correlations_company");
        builder.HasOne<SalesInvoice>().WithMany().HasForeignKey(x => x.SalesInvoiceId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_financial_invoice_correlations_sales_invoice");
        builder.HasOne<IdentityUser>().WithMany().HasForeignKey(x => x.OperatorUserId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_financial_invoice_correlations_operator");
    }
}
