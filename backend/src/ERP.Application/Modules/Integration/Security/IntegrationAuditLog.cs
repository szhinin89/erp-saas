using Microsoft.Extensions.Logging;

namespace ERP.Application.Modules.Integration.Security;

/// <summary>
/// ZH-PLATFORM-F2 (D1) — eventos de seguridad y auditoría de la integración como logs estructurados
/// (EventId 4300–4319, categoría <c>ERP.Integration.Security</c>). La correlación
/// (<c>correlation_id</c>/<c>request_id</c>) la añade el <c>LogContext</c> de la petición.
/// Nunca reciben secretos, verificadores, claves de firma ni tokens: solo identificadores
/// (<c>client_id</c>, actor técnico, tenant, empresa), la operación, el resultado y un motivo
/// cerrado (<see cref="IntegrationDenyReasons"/>).
/// </summary>
public static partial class IntegrationAuditLog
{
    public const string Category = "ERP.Integration.Security";

    [LoggerMessage(
        EventId = 4300,
        Level = LogLevel.Information,
        Message = "integration.token.issued client_id={ClientId} actor_id={ActorId} credential_version={CredentialVersion} scopes={Scopes} expires_at_utc={ExpiresAtUtc:O}"
    )]
    public static partial void TokenIssued(
        ILogger logger,
        string clientId,
        Guid actorId,
        int credentialVersion,
        string scopes,
        DateTime expiresAtUtc
    );

    [LoggerMessage(
        EventId = 4301,
        Level = LogLevel.Warning,
        Message = "integration.token.denied client_id={ClientId} reason={Reason} at_utc={AtUtc:O}"
    )]
    public static partial void TokenDenied(
        ILogger logger,
        string clientId,
        string reason,
        DateTime atUtc
    );

    [LoggerMessage(
        EventId = 4302,
        Level = LogLevel.Warning,
        Message = "integration.auth.rejected client_id={ClientId} reason={Reason} path={Path} at_utc={AtUtc:O}"
    )]
    public static partial void AuthenticationRejected(
        ILogger logger,
        string clientId,
        string reason,
        string path,
        DateTime atUtc
    );

    [LoggerMessage(
        EventId = 4303,
        Level = LogLevel.Warning,
        Message = "integration.scope.denied client_id={ClientId} actor_id={ActorId} required_scope={Scope} path={Path} at_utc={AtUtc:O}"
    )]
    public static partial void ScopeDenied(
        ILogger logger,
        string clientId,
        Guid actorId,
        string scope,
        string path,
        DateTime atUtc
    );

    [LoggerMessage(
        EventId = 4304,
        Level = LogLevel.Warning,
        Message = "integration.operation.rejected operation={Operation} client_id={ClientId} actor_id={ActorId} tenant_id={TenantId} company_id={CompanyId} reason={Reason} at_utc={AtUtc:O}"
    )]
    public static partial void OperationRejected(
        ILogger logger,
        string operation,
        string clientId,
        Guid actorId,
        Guid? tenantId,
        Guid? companyId,
        string reason,
        DateTime atUtc
    );

    [LoggerMessage(
        EventId = 4305,
        Level = LogLevel.Information,
        Message = "integration.operation.completed operation={Operation} client_id={ClientId} actor_id={ActorId} tenant_id={TenantId} company_id={CompanyId} result={Result} at_utc={AtUtc:O}"
    )]
    public static partial void OperationCompleted(
        ILogger logger,
        string operation,
        string clientId,
        Guid actorId,
        Guid? tenantId,
        Guid? companyId,
        string result,
        DateTime atUtc
    );

    [LoggerMessage(
        EventId = 4306,
        Level = LogLevel.Warning,
        Message = "integration.config.invalid setting={Setting} problem={Problem}"
    )]
    public static partial void ConfigurationInvalid(ILogger logger, string setting, string problem);

    [LoggerMessage(
        EventId = 4307,
        Level = LogLevel.Information,
        Message = "integration.config.state enabled={Enabled} clients={ValidClients} invalid_clients={InvalidClients}"
    )]
    public static partial void ConfigurationState(
        ILogger logger,
        bool enabled,
        int validClients,
        int invalidClients
    );

    [LoggerMessage(
        EventId = 4308,
        Level = LogLevel.Warning,
        Message = "integration.transport.rejected reason={Reason} path={Path} at_utc={AtUtc:O}"
    )]
    public static partial void TransportRejected(
        ILogger logger,
        string reason,
        string path,
        DateTime atUtc
    );

    // ── ZH-PLATFORM-F3: derechos comerciales ──────────────────────────────────────────────

    [LoggerMessage(
        EventId = 4309,
        Level = LogLevel.Information,
        Message = "integration.entitlements.published client_id={ClientId} actor_id={ActorId} tenant_id={TenantId} version={Version} outcome={Outcome} commercial_status={CommercialStatus} entitlements_changed={EntitlementsChanged} content_hash={ContentHash} at_utc={AtUtc:O}"
    )]
    public static partial void EntitlementsPublished(
        ILogger logger,
        string clientId,
        Guid actorId,
        Guid tenantId,
        long version,
        string outcome,
        string commercialStatus,
        bool entitlementsChanged,
        string contentHash,
        DateTime atUtc
    );

    [LoggerMessage(
        EventId = 4310,
        Level = LogLevel.Warning,
        Message = "commercial.access.denied tenant_id={TenantId} user_id={UserId} handler={Handler} capability={Capability} decision={Decision} effective_state={EffectiveState} at_utc={AtUtc:O}"
    )]
    public static partial void CommercialAccessDenied(
        ILogger logger,
        Guid tenantId,
        Guid userId,
        string handler,
        string capability,
        string decision,
        string effectiveState,
        DateTime atUtc
    );

    [LoggerMessage(
        EventId = 4311,
        Level = LogLevel.Information,
        Message = "commercial.access.limited tenant_id={TenantId} user_id={UserId} handler={Handler} capability={Capability} effective_state={EffectiveState} at_utc={AtUtc:O}"
    )]
    public static partial void CommercialLimitedAccess(
        ILogger logger,
        Guid tenantId,
        Guid userId,
        string handler,
        string capability,
        string effectiveState,
        DateTime atUtc
    );

    [LoggerMessage(
        EventId = 4312,
        Level = LogLevel.Information,
        Message = "deployment.mode.resolved mode={Mode} configured={Configured} persisted={Persisted} contingency_hours={ContingencyHours} exempt_tenants={ExemptTenants}"
    )]
    public static partial void DeploymentModeResolved(
        ILogger logger,
        string mode,
        string configured,
        string persisted,
        double contingencyHours,
        int exemptTenants
    );

    [LoggerMessage(
        EventId = 4313,
        Level = LogLevel.Critical,
        Message = "deployment.mode.config_mismatch configured={Configured} persisted={Persisted} action={Action}"
    )]
    public static partial void DeploymentModeMismatch(
        ILogger logger,
        string configured,
        string persisted,
        string action
    );

    [LoggerMessage(
        EventId = 4314,
        Level = LogLevel.Warning,
        Message = "commercial.entitlements.contingency tenant_id={TenantId} version={Version} expired_at_utc={ExpiresAtUtc:O} contingency_until_utc={ContingencyUntilUtc:O}"
    )]
    public static partial void EntitlementsInContingency(
        ILogger logger,
        Guid tenantId,
        long version,
        DateTime expiresAtUtc,
        DateTime contingencyUntilUtc
    );

    [LoggerMessage(
        EventId = 4315,
        Level = LogLevel.Warning,
        Message = "commercial.entitlements.cache_unverified tenant_id={TenantId} reason={Reason}"
    )]
    public static partial void EntitlementsCacheUnverified(ILogger logger, Guid tenantId, string reason);

    [LoggerMessage(
        EventId = 4316,
        Level = LogLevel.Critical,
        Message = "deployment.mode.released previous={Previous} released_by={ReleasedBy} at_utc={AtUtc:O}"
    )]
    public static partial void DeploymentModeReleased(
        ILogger logger,
        string previous,
        string releasedBy,
        DateTime atUtc
    );

    /// <summary>ZH-PLATFORM-F5-A — una política financiera rechazó una identidad que no es Financial.</summary>
    [LoggerMessage(
        EventId = 4317,
        Level = LogLevel.Warning,
        Message = "integration.finance.identity_denied client_id={ClientId} actor_id={ActorId} reason={Reason} path={Path} at_utc={AtUtc:O}"
    )]
    public static partial void FinancialIdentityDenied(
        ILogger logger,
        string clientId,
        Guid actorId,
        string reason,
        string path,
        DateTime atUtc
    );

    /// <summary>
    /// ZH-PLATFORM-F5-B1 — resultado de una ejecución financiera automatizada: actor técnico
    /// (<c>client_id</c>, <c>actor_id</c>) y actor operativo (<c>operator_user_id</c>) por separado.
    /// </summary>
    [LoggerMessage(
        EventId = 4318,
        Level = LogLevel.Information,
        Message = "integration.finance.execution operation={Operation} client_id={ClientId} actor_id={ActorId} operator_user_id={OperatorUserId} tenant_id={TenantId} company_id={CompanyId} result={Result} at_utc={AtUtc:O}"
    )]
    public static partial void FinancialExecution(
        ILogger logger,
        string operation,
        string clientId,
        Guid actorId,
        Guid? operatorUserId,
        Guid? tenantId,
        Guid? companyId,
        string result,
        DateTime atUtc
    );
}

/// <summary>Motivos cerrados de rechazo (nunca texto libre con datos de la petición).</summary>
public static class IntegrationDenyReasons
{
    public const string Disabled = "integration_disabled";
    public const string InvalidClient = "invalid_client";
    public const string ClientDisabled = "client_disabled";
    public const string InvalidSecret = "invalid_secret";
    public const string CredentialRevoked = "credential_version_revoked";
    public const string RateLimited = "rate_limited";
    public const string InvalidToken = "invalid_token";
    public const string OutOfScope = "out_of_scope";
    public const string NotFound = "not_found";
    public const string TenantCreationNotAllowed = "tenant_creation_not_allowed";
    public const string TenantInactive = "tenant_inactive";
    public const string CreatorUnknown = "creator_unknown";
    public const string CreatorInactive = "creator_inactive";
    public const string CreatorGlobal = "creator_global_account";
    public const string CreatorForeignTenant = "creator_not_member_of_tenant";
    public const string HttpsRequired = "https_required";

    // ZH-PLATFORM-F5-A — frontera financiera.
    public const string NotFinancialIdentity = "not_financial_identity";
    public const string FinanceContextInvalid = "finance_context_invalid";
}
