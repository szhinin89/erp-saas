using ERP.Domain.Provisioning;
using ERP.Domain.Tenants.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP.Infrastructure.Persistence.Configurations.Provisioning;

/// <summary>
/// ZH-PLATFORM-F4-B — solicitud idempotente de aprovisionamiento: única por cliente técnico y clave;
/// como mucho un aprovisionamiento por tenant. Sin borrado en cascada ni datos sensibles.
/// </summary>
public sealed class TenantProvisioningConfiguration : IEntityTypeConfiguration<TenantProvisioning>
{
    internal const string StageCheck =
        "IN ('Registered', 'TenantCreated', 'EntitlementsPublished', 'AdministratorReady', 'InvitationIssued', "
        + "'CredentialsEstablished', 'Activated')";

    public void Configure(EntityTypeBuilder<TenantProvisioning> builder)
    {
        builder.ToTable(
            "tenant_provisionings",
            t =>
            {
                t.HasCheckConstraint("ck_tenant_provisionings_stage", "stage " + StageCheck);
                t.HasCheckConstraint("ck_tenant_provisionings_attempts", "attempt_count >= 1");
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_tenant_provisionings");
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.ClientId).HasColumnName("client_id").HasMaxLength(128).IsRequired();
        builder.Property(x => x.IdempotencyKey).HasColumnName("idempotency_key").IsRequired();
        builder.Property(x => x.RequestHash).HasColumnName("request_hash").HasMaxLength(80).IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id");
        builder.Property(x => x.CompanyId).HasColumnName("company_id");
        builder.Property(x => x.AdministratorUserId).HasColumnName("administrator_user_id");
        builder
            .Property(x => x.Stage)
            .HasColumnName("stage")
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(x => x.AttemptCount).HasColumnName("attempt_count").IsRequired();
        builder.Property(x => x.LastFailureCode).HasColumnName("last_failure_code").HasMaxLength(200);
        builder.Property(x => x.LastFailureAtUtc).HasColumnName("last_failure_at_utc");
        builder.Property(x => x.CredentialsEstablishedAtUtc).HasColumnName("credentials_established_at_utc");
        builder.Property(x => x.ActivatedAtUtc).HasColumnName("activated_at_utc");
        builder.Property(x => x.CreatedByActorId).HasColumnName("created_by_actor_id").IsRequired();
        builder.Property(x => x.CorrelationId).HasColumnName("correlation_id").HasMaxLength(128);
        builder.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
        builder.Property(x => x.UpdatedAtUtc).HasColumnName("updated_at_utc").IsRequired();

        builder
            .HasIndex(x => new { x.ClientId, x.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("ux_tenant_provisionings_client_key");
        builder
            .HasIndex(x => x.TenantId)
            .IsUnique()
            .HasFilter("tenant_id IS NOT NULL")
            .HasDatabaseName("ux_tenant_provisionings_tenant");

        builder
            .HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .HasConstraintName("fk_tenant_provisionings_tenant")
            .OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>ZH-PLATFORM-F4-B — invitaciones: solo el hash del token; como mucho una viva por aprovisionamiento.</summary>
public sealed class TenantProvisioningInvitationConfiguration : IEntityTypeConfiguration<TenantProvisioningInvitation>
{
    public void Configure(EntityTypeBuilder<TenantProvisioningInvitation> builder)
    {
        builder.ToTable(
            "tenant_provisioning_invitations",
            t => t.HasCheckConstraint("ck_tenant_provisioning_invitations_validity", "expires_at_utc > created_at_utc")
        );
        builder.HasKey(x => x.Id).HasName("pk_tenant_provisioning_invitations");
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.ProvisioningId).HasColumnName("provisioning_id").IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(x => x.TokenHash).HasColumnName("token_hash").HasMaxLength(128).IsRequired();
        builder.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
        builder.Property(x => x.ExpiresAtUtc).HasColumnName("expires_at_utc").IsRequired();
        builder.Property(x => x.ConsumedAtUtc).HasColumnName("consumed_at_utc");
        builder.Property(x => x.RevokedAtUtc).HasColumnName("revoked_at_utc");
        builder.Property(x => x.IssuedByClientId).HasColumnName("issued_by_client_id").HasMaxLength(128).IsRequired();
        builder.Property(x => x.IssuedByActorId).HasColumnName("issued_by_actor_id").IsRequired();

        builder.HasIndex(x => x.TokenHash).IsUnique().HasDatabaseName("ux_tenant_provisioning_invitations_token_hash");
        builder
            .HasIndex(x => x.ProvisioningId)
            .IsUnique()
            .HasFilter("consumed_at_utc IS NULL AND revoked_at_utc IS NULL")
            .HasDatabaseName("ux_tenant_provisioning_invitations_live");

        builder
            .HasOne<TenantProvisioning>()
            .WithMany()
            .HasForeignKey(x => x.ProvisioningId)
            .HasConstraintName("fk_tenant_provisioning_invitations_provisioning")
            .OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>ZH-PLATFORM-F4-B — auditoría persistente de solo inserción del aprovisionamiento.</summary>
public sealed class TenantProvisioningEventConfiguration : IEntityTypeConfiguration<TenantProvisioningEvent>
{
    public void Configure(EntityTypeBuilder<TenantProvisioningEvent> builder)
    {
        builder.ToTable(
            "tenant_provisioning_events",
            t =>
            {
                t.HasCheckConstraint("ck_tenant_provisioning_events_stage", "stage " + TenantProvisioningConfiguration.StageCheck);
                t.HasCheckConstraint("ck_tenant_provisioning_events_outcome", "outcome IN ('success', 'failure')");
                t.HasCheckConstraint("ck_tenant_provisioning_events_actor", "actor_kind IN ('integration', 'user')");
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_tenant_provisioning_events");
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.ProvisioningId).HasColumnName("provisioning_id").IsRequired();
        builder.Property(x => x.EventType).HasColumnName("event_type").HasMaxLength(64).IsRequired();
        builder
            .Property(x => x.Stage)
            .HasColumnName("stage")
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(x => x.Outcome).HasColumnName("outcome").HasMaxLength(16).IsRequired();
        builder.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(200);
        builder.Property(x => x.ActorKind).HasColumnName("actor_kind").HasMaxLength(16).IsRequired();
        builder.Property(x => x.ActorId).HasColumnName("actor_id").IsRequired();
        builder.Property(x => x.ClientId).HasColumnName("client_id").HasMaxLength(128);
        builder.Property(x => x.TenantId).HasColumnName("tenant_id");
        builder.Property(x => x.CompanyId).HasColumnName("company_id");
        builder.Property(x => x.CorrelationId).HasColumnName("correlation_id").HasMaxLength(128);
        builder.Property(x => x.OccurredAtUtc).HasColumnName("occurred_at_utc").IsRequired();

        builder
            .HasIndex(x => new { x.ProvisioningId, x.OccurredAtUtc })
            .HasDatabaseName("ix_tenant_provisioning_events_provisioning");

        builder
            .HasOne<TenantProvisioning>()
            .WithMany()
            .HasForeignKey(x => x.ProvisioningId)
            .HasConstraintName("fk_tenant_provisioning_events_provisioning")
            .OnDelete(DeleteBehavior.Restrict);
    }
}
