using ERP.Domain.Access.Entities;
using ERP.Domain.FinancialIntegration;
using ERP.Domain.Modules.Company.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP.Infrastructure.Persistence.Configurations.FinancialIntegration;

/// <summary>
/// ZH-PLATFORM-F5-C — correlación operación externa de cobro ↔ intención del motor de Finanzas. Unicidad GLOBAL
/// por <c>external_operation_id</c> (una operación nunca genera dos cobros ni se redirige a otra empresa) y por
/// <c>client_request_id</c>. Sin borrado en cascada ni datos sensibles.
/// </summary>
public sealed class FinancialCollectionCorrelationConfiguration
    : IEntityTypeConfiguration<FinancialCollectionCorrelation>
{
    public void Configure(EntityTypeBuilder<FinancialCollectionCorrelation> builder)
    {
        builder.ToTable(
            "financial_collection_correlations",
            t => t.HasCheckConstraint("ck_financial_collection_correlations_attempts", "attempt_count >= 1")
        );
        builder.HasKey(x => x.Id).HasName("pk_financial_collection_correlations");
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder
            .Property(x => x.ExternalOperationId)
            .HasColumnName("external_operation_id")
            .HasMaxLength(FinancialCollectionCorrelation.ExternalOperationIdMaxLength)
            .IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.CompanyId).HasColumnName("company_id").IsRequired();
        builder.Property(x => x.InvoiceCorrelationId).HasColumnName("invoice_correlation_id").IsRequired();
        builder.Property(x => x.SalesInvoiceId).HasColumnName("sales_invoice_id").IsRequired();
        builder.Property(x => x.ReceivableId).HasColumnName("receivable_id").IsRequired();
        builder.Property(x => x.ClientRequestId).HasColumnName("client_request_id").IsRequired();
        builder.Property(x => x.RequestFingerprint).HasColumnName("request_fingerprint").HasMaxLength(80).IsRequired();
        builder.Property(x => x.TechnicalClientId).HasColumnName("technical_client_id").HasMaxLength(128).IsRequired();
        builder.Property(x => x.TechnicalActorId).HasColumnName("technical_actor_id").IsRequired();
        builder.Property(x => x.OperatorUserId).HasColumnName("operator_user_id").IsRequired();
        builder.Property(x => x.AttemptCount).HasColumnName("attempt_count").IsRequired();
        builder.Property(x => x.LastFailureCode).HasColumnName("last_failure_code").HasMaxLength(200);
        builder.Property(x => x.LastFailureAtUtc).HasColumnName("last_failure_at_utc");
        builder.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
        builder.Property(x => x.UpdatedAtUtc).HasColumnName("updated_at_utc").IsRequired();

        builder
            .HasIndex(x => x.ExternalOperationId)
            .IsUnique()
            .HasDatabaseName("ux_financial_collection_correlations_external_operation");
        builder
            .HasIndex(x => x.ClientRequestId)
            .IsUnique()
            .HasDatabaseName("ux_financial_collection_correlations_client_request");
        builder
            .HasIndex(x => new { x.TenantId, x.CompanyId, x.ReceivableId })
            .HasDatabaseName("ix_financial_collection_correlations_company_receivable");

        builder.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_financial_collection_correlations_company");
        builder.HasOne<FinancialInvoiceCorrelation>().WithMany().HasForeignKey(x => x.InvoiceCorrelationId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_financial_collection_correlations_invoice_correlation");
        builder.HasOne<IdentityUser>().WithMany().HasForeignKey(x => x.OperatorUserId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_financial_collection_correlations_operator");
    }
}
