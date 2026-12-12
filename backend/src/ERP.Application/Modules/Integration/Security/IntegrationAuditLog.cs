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
}
