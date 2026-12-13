namespace ERP.Domain.Provisioning;

/// <summary>
/// ZH-PLATFORM-F4-B — etapas confirmadas del aprovisionamiento automatizado, en orden. Cada etapa se
/// confirma en su propia transacción; la etapa persistida es la evidencia desde la que se reanuda. No
/// sustituye los estados administrativos, operativos ni comerciales del tenant y de la empresa.
/// </summary>
public enum TenantProvisioningStage
{
    Registered = 0,
    TenantCreated = 1,
    EntitlementsPublished = 2,
    AdministratorReady = 3,
    InvitationIssued = 4,
    CredentialsEstablished = 5,
    Activated = 6,
}

/// <summary>
/// ZH-PLATFORM-F4-B — solicitud idempotente de aprovisionamiento de un cliente ManagedSaaS (una fila
/// por cliente técnico y clave idempotente). Guarda solo identificadores, el hash canónico de la
/// solicitud y la etapa confirmada: nunca contraseñas, tokens ni el contenido de la solicitud.
/// La escribe <c>TenantProvisioningStore</c> con SQL atómico bajo bloqueo de fila.
/// </summary>
public sealed class TenantProvisioning
{
    public Guid Id { get; private set; }
    public string ClientId { get; private set; } = null!;
    public Guid IdempotencyKey { get; private set; }
    public string RequestHash { get; private set; } = null!;
    public Guid? TenantId { get; private set; }
    public Guid? CompanyId { get; private set; }
    public Guid? AdministratorUserId { get; private set; }
    public TenantProvisioningStage Stage { get; private set; }
    public int AttemptCount { get; private set; }
    public string? LastFailureCode { get; private set; }
    public DateTime? LastFailureAtUtc { get; private set; }
    public DateTime? CredentialsEstablishedAtUtc { get; private set; }
    public DateTime? ActivatedAtUtc { get; private set; }
    public Guid CreatedByActorId { get; private set; }
    public string? CorrelationId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    private TenantProvisioning() { }

    public static TenantProvisioning Register(
        string clientId,
        Guid idempotencyKey,
        string requestHash,
        Guid actorId,
        string? correlationId,
        DateTime nowUtc
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            IdempotencyKey = idempotencyKey,
            RequestHash = requestHash,
            Stage = TenantProvisioningStage.Registered,
            AttemptCount = 1,
            CreatedByActorId = actorId,
            CorrelationId = correlationId,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc,
        };

    public bool HasReached(TenantProvisioningStage stage) => Stage >= stage;

    /// <summary>Avanza la etapa (nunca retrocede) y conserva los recursos ya asociados.</summary>
    public void Advance(
        TenantProvisioningStage stage,
        DateTime nowUtc,
        Guid? tenantId = null,
        Guid? companyId = null,
        Guid? administratorUserId = null
    )
    {
        if (stage < Stage)
            throw new InvalidOperationException("Invariante violada: la etapa de aprovisionamiento no puede retroceder.");
        Stage = stage;
        TenantId ??= tenantId;
        CompanyId ??= companyId;
        AdministratorUserId ??= administratorUserId;
        if (stage == TenantProvisioningStage.CredentialsEstablished)
            CredentialsEstablishedAtUtc ??= nowUtc;
        if (stage == TenantProvisioningStage.Activated)
            ActivatedAtUtc ??= nowUtc;
        LastFailureCode = null;
        LastFailureAtUtc = null;
        UpdatedAtUtc = nowUtc;
    }
}

/// <summary>
/// ZH-PLATFORM-F4-B — invitación del administrador inicial: finalidad propia (no es recuperación de
/// contraseña), un solo uso, revocable y con caducidad. Solo se persiste el hash del token.
/// </summary>
public sealed class TenantProvisioningInvitation
{
    /// <summary>Caducidad inicial de la invitación.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    public Guid Id { get; private set; }
    public Guid ProvisioningId { get; private set; }
    public Guid UserId { get; private set; }
    public string TokenHash { get; private set; } = null!;
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }
    public DateTime? ConsumedAtUtc { get; private set; }
    public DateTime? RevokedAtUtc { get; private set; }
    public string IssuedByClientId { get; private set; } = null!;
    public Guid IssuedByActorId { get; private set; }

    private TenantProvisioningInvitation() { }

    public static TenantProvisioningInvitation Issue(
        Guid provisioningId,
        Guid userId,
        string tokenHash,
        string clientId,
        Guid actorId,
        DateTime nowUtc
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            ProvisioningId = provisioningId,
            UserId = userId,
            TokenHash = tokenHash,
            CreatedAtUtc = nowUtc,
            ExpiresAtUtc = nowUtc.Add(Lifetime),
            IssuedByClientId = clientId,
            IssuedByActorId = actorId,
        };

    public bool IsUsableAt(DateTime nowUtc) =>
        ConsumedAtUtc is null && RevokedAtUtc is null && ExpiresAtUtc > nowUtc;
}

/// <summary>
/// ZH-PLATFORM-F4-B — auditoría persistente de solo inserción del aprovisionamiento: solicitudes,
/// etapas, fallos, reintentos, invitaciones, aceptación y activación. Nunca contiene contraseñas, tokens,
/// hashes de credenciales ni datos personales: solo identificadores, motivos cerrados y la correlación.
/// Los fallos se registran fuera de la transacción revertida, de modo que sobreviven al rollback.
/// </summary>
public sealed class TenantProvisioningEvent
{
    public const string ActorIntegration = "integration";
    public const string ActorUser = "user";

    public Guid Id { get; private set; }
    public Guid ProvisioningId { get; private set; }
    public string EventType { get; private set; } = null!;
    public TenantProvisioningStage Stage { get; private set; }
    public string Outcome { get; private set; } = null!;
    public string? Reason { get; private set; }
    public string ActorKind { get; private set; } = null!;
    public Guid ActorId { get; private set; }
    public string? ClientId { get; private set; }
    public Guid? TenantId { get; private set; }
    public Guid? CompanyId { get; private set; }
    public string? CorrelationId { get; private set; }
    public DateTime OccurredAtUtc { get; private set; }

    private TenantProvisioningEvent() { }

    public static TenantProvisioningEvent Record(
        TenantProvisioning provisioning,
        string eventType,
        string outcome,
        string? reason,
        string actorKind,
        Guid actorId,
        string? clientId,
        string? correlationId,
        DateTime nowUtc
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            ProvisioningId = provisioning.Id,
            EventType = eventType,
            Stage = provisioning.Stage,
            Outcome = outcome,
            Reason = reason is { Length: > 200 } ? reason[..200] : reason,
            ActorKind = actorKind,
            ActorId = actorId,
            ClientId = clientId,
            TenantId = provisioning.TenantId,
            CompanyId = provisioning.CompanyId,
            CorrelationId = correlationId,
            OccurredAtUtc = nowUtc,
        };
}

/// <summary>Tipos de evento estables de la auditoría del aprovisionamiento.</summary>
public static class TenantProvisioningEvents
{
    public const string Requested = "provisioning.requested";
    public const string Resumed = "provisioning.resumed";
    public const string IdempotencyConflict = "provisioning.idempotency_conflict";
    public const string StageCompleted = "provisioning.stage_completed";
    public const string StageFailed = "provisioning.stage_failed";
    public const string InvitationIssued = "provisioning.invitation_issued";
    public const string InvitationRevoked = "provisioning.invitation_revoked";
    public const string InvitationAccepted = "provisioning.invitation_accepted";
    public const string InvitationRejected = "provisioning.invitation_rejected";
    public const string Activated = "provisioning.activated";
    public const string ActivationReplayed = "provisioning.activation_replayed";
    public const string ActivationRejected = "provisioning.activation_rejected";

    public const string Success = "success";
    public const string Failure = "failure";
}
