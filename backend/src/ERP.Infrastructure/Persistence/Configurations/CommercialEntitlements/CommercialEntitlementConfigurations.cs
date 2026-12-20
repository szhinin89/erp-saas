using ERP.Domain.CommercialEntitlements;
using ERP.Domain.Tenants.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP.Infrastructure.Persistence.Configurations.CommercialEntitlements;

/// <summary>
/// ZH-PLATFORM-F3 — última proyección válida de derechos comerciales por tenant (una fila por tenant,
/// FK a <c>tenants</c>, sin borrado en cascada: los datos comerciales nunca eliminan un tenant ni al
/// revés). La escribe <c>TenantEntitlementProjectionStore</c> con SQL atómico y guarda de versión.
/// </summary>
public sealed class TenantEntitlementProjectionConfiguration
    : IEntityTypeConfiguration<TenantEntitlementProjection>
{
    /// <summary>F4-A — límites no negativos; <c>NULL</c> = ilimitado explícito (la publicación exige los cuatro).</summary>
    internal const string LimitsCheck =
        "(max_companies IS NULL OR max_companies >= 0) AND (max_users IS NULL OR max_users >= 0) "
        + "AND (max_branches IS NULL OR max_branches >= 0) AND (max_warehouses IS NULL OR max_warehouses >= 0)";

    public void Configure(EntityTypeBuilder<TenantEntitlementProjection> builder)
    {
        builder.ToTable(
            "tenant_entitlement_projections",
            t =>
            {
                t.HasCheckConstraint("ck_tenant_entitlement_projections_version", "version > 0");
                t.HasCheckConstraint(
                    "ck_tenant_entitlement_projections_validity",
                    "expires_at_utc > issued_at_utc"
                );
                t.HasCheckConstraint(
                    "ck_tenant_entitlement_projections_status",
                    "commercial_status IN ('Active', 'Restricted', 'Suspended')"
                );
                t.HasCheckConstraint("ck_tenant_entitlement_projections_limits", LimitsCheck);
            }
        );
        builder.HasKey(x => x.TenantId).HasName("pk_tenant_entitlement_projections");
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").ValueGeneratedNever();
        builder.Property(x => x.Version).HasColumnName("version").IsRequired();
        builder
            .Property(x => x.CatalogContractVersion)
            .HasColumnName("catalog_contract_version")
            .HasMaxLength(16)
            .IsRequired();
        builder
            .Property(x => x.CatalogFingerprint)
            .HasColumnName("catalog_fingerprint")
            .HasMaxLength(80)
            .IsRequired();
        builder
            .Property(x => x.CommercialStatus)
            .HasColumnName("commercial_status")
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired();
        builder.Property(x => x.Capabilities).HasColumnName("capabilities").HasColumnType("text[]").IsRequired();
        builder
            .Property(x => x.HistoricalCapabilities)
            .HasColumnName("historical_capabilities")
            .HasColumnType("text[]")
            .IsRequired();
        builder.Property(x => x.MaxCompanies).HasColumnName("max_companies");
        builder.Property(x => x.MaxUsers).HasColumnName("max_users");
        builder.Property(x => x.MaxBranches).HasColumnName("max_branches");
        builder.Property(x => x.MaxWarehouses).HasColumnName("max_warehouses");
        builder.Ignore(x => x.Limits);
        builder.Property(x => x.IssuedAtUtc).HasColumnName("issued_at_utc").IsRequired();
        builder.Property(x => x.ExpiresAtUtc).HasColumnName("expires_at_utc").IsRequired();
        builder.Property(x => x.ReceivedAtUtc).HasColumnName("received_at_utc").IsRequired();
        builder.Property(x => x.ContentHash).HasColumnName("content_hash").HasMaxLength(80).IsRequired();
        builder.Property(x => x.EntitlementHash).HasColumnName("entitlement_hash").HasMaxLength(80).IsRequired();
        builder
            .Property(x => x.PublishedByClientId)
            .HasColumnName("published_by_client_id")
            .HasMaxLength(128)
            .IsRequired();
        builder.Property(x => x.PublishedByActorId).HasColumnName("published_by_actor_id").IsRequired();
        builder.Property(x => x.CorrelationId).HasColumnName("correlation_id").HasMaxLength(128);

        builder
            .HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .HasConstraintName("fk_tenant_entitlement_projections_tenant")
            .OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>ZH-PLATFORM-F3 — historial de solo inserción de los cambios efectivos de derechos.</summary>
public sealed class TenantEntitlementProjectionChangeConfiguration
    : IEntityTypeConfiguration<TenantEntitlementProjectionChange>
{
    public void Configure(EntityTypeBuilder<TenantEntitlementProjectionChange> builder)
    {
        builder.ToTable(
            "tenant_entitlement_projection_changes",
            t =>
            {
                t.HasCheckConstraint(
                    "ck_tenant_entitlement_projection_changes_status",
                    "commercial_status IN ('Active', 'Restricted', 'Suspended')"
                );
                t.HasCheckConstraint(
                    "ck_tenant_entitlement_projection_changes_limits",
                    TenantEntitlementProjectionConfiguration.LimitsCheck
                );
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_tenant_entitlement_projection_changes");
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.Version).HasColumnName("version").IsRequired();
        builder.Property(x => x.PreviousVersion).HasColumnName("previous_version");
        builder
            .Property(x => x.CommercialStatus)
            .HasColumnName("commercial_status")
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired();
        builder.Property(x => x.Capabilities).HasColumnName("capabilities").HasColumnType("text[]").IsRequired();
        builder.Property(x => x.MaxCompanies).HasColumnName("max_companies");
        builder.Property(x => x.MaxUsers).HasColumnName("max_users");
        builder.Property(x => x.MaxBranches).HasColumnName("max_branches");
        builder.Property(x => x.MaxWarehouses).HasColumnName("max_warehouses");
        builder.Property(x => x.PreviousEntitlementHash).HasColumnName("previous_entitlement_hash").HasMaxLength(80);
        builder.Property(x => x.EntitlementHash).HasColumnName("entitlement_hash").HasMaxLength(80).IsRequired();
        builder.Property(x => x.ContentHash).HasColumnName("content_hash").HasMaxLength(80).IsRequired();
        builder.Property(x => x.IssuedAtUtc).HasColumnName("issued_at_utc").IsRequired();
        builder.Property(x => x.ExpiresAtUtc).HasColumnName("expires_at_utc").IsRequired();
        builder.Property(x => x.ReceivedAtUtc).HasColumnName("received_at_utc").IsRequired();
        builder
            .Property(x => x.PublishedByClientId)
            .HasColumnName("published_by_client_id")
            .HasMaxLength(128)
            .IsRequired();
        builder.Property(x => x.PublishedByActorId).HasColumnName("published_by_actor_id").IsRequired();
        builder.Property(x => x.CorrelationId).HasColumnName("correlation_id").HasMaxLength(128);

        builder
            .HasIndex(x => new { x.TenantId, x.Version })
            .IsUnique()
            .HasDatabaseName("ux_tenant_entitlement_projection_changes_tenant_version");

        builder
            .HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .HasConstraintName("fk_tenant_entitlement_projection_changes_tenant")
            .OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>
/// ZH-PLATFORM-F3 — marca persistente de modalidad (fila única id = 1). <c>Standalone</c> = marca liberada
/// por <c>deployment-mode-release</c> (se conserva como evidencia).
/// </summary>
public sealed class DeploymentModeStateConfiguration : IEntityTypeConfiguration<DeploymentModeState>
{
    public void Configure(EntityTypeBuilder<DeploymentModeState> builder)
    {
        builder.ToTable(
            "deployment_mode_state",
            t =>
            {
                t.HasCheckConstraint("ck_deployment_mode_state_singleton", "id = 1");
                t.HasCheckConstraint("ck_deployment_mode_state_mode", "mode IN ('Standalone', 'ManagedSaaS')");
            }
        );
        builder.HasKey(x => x.Id).HasName("pk_deployment_mode_state");
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.Mode).HasColumnName("mode").HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(x => x.LockedAtUtc).HasColumnName("locked_at_utc").IsRequired();
        builder.Property(x => x.LockedBy).HasColumnName("locked_by").HasMaxLength(64).IsRequired();
    }
}
