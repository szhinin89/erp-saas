namespace ERP.Infrastructure.Integration;

/// <summary>
/// ZH-PLATFORM-F2 — parámetros fijos del token técnico <c>IntegrationBearer</c>. Emisor y audiencia
/// propios (distintos de los de sesión humana <c>Jwt:Issuer</c>/<c>Jwt:Audience</c>), vigencia fija de
/// 10 minutos y tolerancia de reloj de 30 segundos. No son configurables: el ERP emite y valida.
/// </summary>
public static class IntegrationTokenConstants
{
    public const string AuthenticationScheme = "IntegrationBearer";
    public const string Issuer = "zh-erp-integration";
    public const string Audience = "zh-erp-integration-api";
    public const string Algorithm = Microsoft.IdentityModel.Tokens.SecurityAlgorithms.HmacSha256;

    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(30);

    /// <summary>Claims (sin mapeo de nombres en la validación).</summary>
    public const string SubjectClaim = "sub";
    public const string ClientIdClaim = "client_id";
    public const string CredentialVersionClaim = "cver";
    public const string ScopeClaim = "scp";
    public const string TokenIdClaim = "jti";

    public const string TokenType = "Bearer";
}
