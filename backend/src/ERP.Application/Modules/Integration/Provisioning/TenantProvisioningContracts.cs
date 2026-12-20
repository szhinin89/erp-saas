using ERP.Application.Modules.Integration.Entitlements;
using ERP.Domain.Provisioning;

namespace ERP.Application.Modules.Integration.Provisioning;

/// <summary>
/// ZH-PLATFORM-F4-B — solicitud de aprovisionamiento integral de un cliente ManagedSaaS
/// (<c>POST /api/integration/v1/provisioning</c>). <see cref="IdempotencyKey"/> la genera Platform: la
/// misma clave con el mismo contenido recupera o continúa el mismo proceso; con otro contenido es un
/// conflicto. Sin contraseñas: el administrador establece sus credenciales con la invitación.
/// </summary>
public sealed record TenantProvisioningRequest(
    Guid IdempotencyKey,
    TenantProvisioningTenantDto? Tenant,
    TenantProvisioningCompanyDto? Company,
    TenantProvisioningAdministratorDto? Administrator,
    TenantEntitlementsPublishRequest? Entitlements
);

public sealed record TenantProvisioningTenantDto(string Name, string Slug, string? PreferredLanguage = "es");

/// <summary>Primera empresa: mismos datos y reglas que el alta de empresa por integración.</summary>
public sealed record TenantProvisioningCompanyDto(
    string TaxId,
    string LegalName,
    string MainAddress,
    string? TradeName = null,
    string? Email = null,
    string? Phone = null,
    string CountryCode = "ECU",
    string Timezone = "America/Guayaquil",
    string CurrencyCode = "USD"
);

/// <summary>Administrador inicial: identidad nueva (nunca se adopta una existente).</summary>
public sealed record TenantProvisioningAdministratorDto(
    string Username,
    string Email,
    string FirstName,
    string LastName
);

/// <summary>Estado de un aprovisionamiento. Nunca incluye el token de invitación ni su hash.</summary>
public sealed record TenantProvisioningStatusDto(
    Guid Id,
    string Stage,
    Guid? TenantId,
    Guid? CompanyId,
    Guid? AdministratorUserId,
    bool OperationalAccessEnabled,
    string InvitationStatus,
    DateTime? InvitationExpiresAtUtc,
    int AttemptCount,
    string? LastFailureCode,
    DateTime? LastFailureAtUtc,
    DateTime? CredentialsEstablishedAtUtc,
    DateTime? ActivatedAtUtc,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc
);

/// <summary>
/// Respuesta de la emisión de la invitación: ÚNICO lugar donde viaja el token en claro (con
/// <c>Cache-Control: no-store</c>). Platform lo entrega al administrador; el ERP no lo vuelve a mostrar.
/// </summary>
public sealed record TenantProvisioningInvitationDto(
    Guid ProvisioningId,
    Guid InvitationId,
    Guid AdministratorUserId,
    string Token,
    DateTime ExpiresAtUtc
);

/// <summary>Nombres de contrato de las etapas y del estado de la invitación.</summary>
public static class TenantProvisioningNames
{
    public static string Stage(TenantProvisioningStage stage) =>
        stage switch
        {
            TenantProvisioningStage.Registered => "registered",
            TenantProvisioningStage.TenantCreated => "tenant_created",
            TenantProvisioningStage.EntitlementsPublished => "entitlements_published",
            TenantProvisioningStage.AdministratorReady => "administrator_ready",
            TenantProvisioningStage.InvitationIssued => "invitation_issued",
            TenantProvisioningStage.CredentialsEstablished => "credentials_established",
            TenantProvisioningStage.Activated => "activated",
            _ => throw new ArgumentOutOfRangeException(nameof(stage), stage, null),
        };

    public static string Invitation(TenantProvisioningInvitation? invitation, DateTime nowUtc) =>
        invitation switch
        {
            null => "none",
            { ConsumedAtUtc: not null } => "accepted",
            { RevokedAtUtc: not null } => "revoked",
            _ when invitation.ExpiresAtUtc <= nowUtc => "expired",
            _ => "pending",
        };
}

/// <summary>Motivos cerrados de rechazo (auditoría y <c>data.errors</c>).</summary>
public static class TenantProvisioningReasons
{
    public const string IdempotencyConflict = "idempotency_conflict";
    public const string SlugUnavailable = "tenant_slug_unavailable";
    public const string AdministratorIdentityUnavailable = "administrator_identity_unavailable";
    public const string AdministratorNotReady = "administrator_not_ready";
    public const string CredentialsAlreadyEstablished = "credentials_already_established";
    public const string CredentialsPending = "credentials_pending";
    public const string AdministratorInactive = "administrator_inactive";
    public const string MembershipInvalid = "administrator_membership_invalid";
    public const string CompanyInactive = "company_inactive";
    public const string TenantMissing = "tenant_missing";
    public const string EntitlementsUnavailable = "entitlements_unavailable";
    public const string LimitBelowUsage = "limit_below_usage";
    public const string InvitationInvalid = "invitation_invalid";
    public const string ProvisioningIncomplete = "provisioning_incomplete";
    public const string EntitlementsExpired = "entitlements_expired";
}

/// <summary>
/// ZH-PLATFORM-F4-B — persistencia del aprovisionamiento (PostgreSQL). Las escrituras de etapa se
/// hacen dentro de la transacción del llamador; <see cref="LockAsync"/> la exige. Los eventos de fallo
/// se escriben sin transacción ambiente (tras el rollback), por lo que sobreviven a él.
/// </summary>
public interface ITenantProvisioningStore
{
    Task<TenantProvisioning?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    Task<TenantProvisioning?> FindByKeyAsync(string clientId, Guid idempotencyKey, CancellationToken cancellationToken = default);

    /// <summary>Inserta la solicitud; false si otra con el mismo cliente y clave ganó la carrera.</summary>
    Task<bool> TryRegisterAsync(TenantProvisioning provisioning, CancellationToken cancellationToken = default);

    /// <summary><c>SELECT … FOR UPDATE</c> de la fila (lectura fresca, sin caché ni tracker).</summary>
    Task<TenantProvisioning?> LockAsync(Guid id, CancellationToken cancellationToken = default);

    Task SaveStageAsync(TenantProvisioning provisioning, CancellationToken cancellationToken = default);

    /// <summary>Fallo de una etapa (intentos +1, último código); se confirma de inmediato.</summary>
    Task RecordFailureAsync(Guid id, string failureCode, DateTime nowUtc, CancellationToken cancellationToken = default);

    /// <summary>Reintento de una solicitud existente (intentos +1).</summary>
    Task RecordAttemptAsync(Guid id, DateTime nowUtc, CancellationToken cancellationToken = default);

    /// <summary>¿Tiene el tenant un aprovisionamiento automatizado sin activar?</summary>
    Task<bool> HasPendingForTenantAsync(Guid tenantId, CancellationToken cancellationToken = default);

    Task AppendEventAsync(TenantProvisioningEvent provisioningEvent, CancellationToken cancellationToken = default);

    Task<TenantProvisioningInvitation?> GetLatestInvitationAsync(Guid provisioningId, CancellationToken cancellationToken = default);

    Task<TenantProvisioningInvitation?> FindInvitationByHashAsync(string tokenHash, CancellationToken cancellationToken = default);

    /// <summary>Revoca las invitaciones vivas del aprovisionamiento; devuelve cuántas.</summary>
    Task<int> RevokeLiveInvitationsAsync(Guid provisioningId, DateTime nowUtc, CancellationToken cancellationToken = default);

    Task AddInvitationAsync(TenantProvisioningInvitation invitation, CancellationToken cancellationToken = default);

    /// <summary>Consumo atómico: solo una llamada concurrente obtiene true (vigente, no usada, no revocada).</summary>
    Task<bool> TryConsumeInvitationAsync(Guid invitationId, DateTime nowUtc, CancellationToken cancellationToken = default);
}
