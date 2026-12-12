using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using ERP.Application.Modules.Integration.Security;
using ERP.Infrastructure.Integration;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Tokens;

namespace ERP.API.Tests.Support;

/// <summary>
/// ZH-PLATFORM-F2 — material de prueba del esquema <c>IntegrationBearer</c>: claves, clientes técnicos
/// y la configuración <c>Integration:*</c> en memoria. Valores solo de prueba (derivados de textos fijos),
/// nunca usados fuera de los tests.
/// </summary>
internal static class IntegrationTestSecurity
{
    public static readonly byte[] SigningKeyBytes = SHA256.HashData("erp-tests-integration-signing-key"u8);
    public static readonly byte[] PreviousSigningKeyBytes = SHA256.HashData("erp-tests-integration-previous-key"u8);
    public static readonly byte[] ForeignKeyBytes = SHA256.HashData("erp-tests-integration-foreign-key"u8);
    public static string SigningKey => Convert.ToBase64String(SigningKeyBytes);
    public static string PreviousSigningKey => Convert.ToBase64String(PreviousSigningKeyBytes);

    public const string AdminClientId = "zh-platform-admin";
    public const string AdminSecret = "zhis_test-admin-secret-0123456789abcdefghijklmnopqrstuv";
    public static readonly Guid AdminActorId = Guid.Parse("7a1f0c2e-0000-4000-8000-00000000a001");

    /// <summary>Protegido de prueba (tenant propio de ZH) si el fixture no aporta uno real.</summary>
    public static readonly Guid DefaultProtectedTenantId = Guid.Parse("7a1f0c2e-0000-4000-8000-0000000000f0");

    public static string Verifier(string secret) => IntegrationCredentialGenerator.ComputeVerifier(secret);

    /// <summary>Cliente administrativo con comodín y todos los scopes administrativos.</summary>
    public static Dictionary<string, string?> WildcardAdminSettings(Guid? protectedTenantId = null)
    {
        var settings = BaseSettings(protectedTenantId ?? DefaultProtectedTenantId);
        AddClient(
            settings,
            0,
            AdminClientId,
            AdminActorId,
            AdminSecret,
            IntegrationScopes.Administrative,
            tenantScope: ["*"],
            companyScope: ["*"]
        );
        return settings;
    }

    public static Dictionary<string, string?> BaseSettings(params Guid[] protectedTenantIds)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Integration:Enabled"] = "true",
            ["Integration:SigningKey"] = SigningKey,
        };
        for (var i = 0; i < protectedTenantIds.Length; i++)
            settings[$"Integration:ProtectedTenantIds:{i}"] = protectedTenantIds[i].ToString();
        return settings;
    }

    public static void AddClient(
        Dictionary<string, string?> settings,
        int index,
        string clientId,
        Guid actorId,
        string secret,
        IEnumerable<string> scopes,
        IReadOnlyList<string> tenantScope,
        IReadOnlyList<string> companyScope,
        int credentialVersion = 1,
        bool enabled = true,
        string kind = "Administrative",
        IReadOnlyList<string>? excludedTenantIds = null
    )
    {
        var p = $"Integration:Clients:{index}";
        settings[$"{p}:ClientId"] = clientId;
        settings[$"{p}:ActorId"] = actorId.ToString();
        settings[$"{p}:Enabled"] = enabled ? "true" : "false";
        settings[$"{p}:CredentialVersion"] = credentialVersion.ToString(System.Globalization.CultureInfo.InvariantCulture);
        settings[$"{p}:Kind"] = kind;
        settings[$"{p}:SecretHashes:0:Sha256"] = Verifier(secret);
        var i = 0;
        foreach (var scope in scopes)
            settings[$"{p}:Scopes:{i++}"] = scope;
        for (var t = 0; t < tenantScope.Count; t++)
            settings[$"{p}:TenantScope:{t}"] = tenantScope[t];
        for (var c = 0; c < companyScope.Count; c++)
            settings[$"{p}:CompanyScope:{c}"] = companyScope[c];
        for (var e = 0; e < (excludedTenantIds?.Count ?? 0); e++)
            settings[$"{p}:ExcludedTenantIds:{e}"] = excludedTenantIds![e];
    }

    /// <summary>Token técnico firmado a mano (para probar firma, emisor, audiencia, vigencia y revocación).</summary>
    public static string CreateToken(
        string clientId,
        Guid actorId,
        IEnumerable<string> scopes,
        int credentialVersion = 1,
        byte[]? key = null,
        string issuer = IntegrationTokenConstants.Issuer,
        string audience = IntegrationTokenConstants.Audience,
        DateTime? expiresUtc = null,
        DateTime? notBeforeUtc = null
    )
    {
        var claims = new List<Claim>
        {
            new("sub", actorId.ToString()),
            new("client_id", clientId),
            new("cver", credentialVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new("jti", Guid.NewGuid().ToString("N")),
        };
        claims.AddRange(scopes.Select(s => new Claim("scp", s)));
        var expires = expiresUtc ?? DateTime.UtcNow.AddMinutes(10);
        var token = new JwtSecurityToken(
            issuer,
            audience,
            claims,
            notBefore: notBeforeUtc ?? expires.AddMinutes(-10),
            expires: expires,
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(key ?? SigningKeyBytes),
                SecurityAlgorithms.HmacSha256
            )
        );
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public static string AdminToken(IEnumerable<string>? scopes = null) =>
        CreateToken(AdminClientId, AdminActorId, scopes ?? IntegrationScopes.Administrative);

    /// <summary>Cliente HTTPS (la integración rechaza HTTP) sin cookies.</summary>
    public static HttpClient HttpsClient(WebApplicationFactory<Program> app, string? bearer = null)
    {
        var client = app.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                HandleCookies = false,
                AllowAutoRedirect = false,
            }
        );
        if (bearer is not null)
            client.DefaultRequestHeaders.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", bearer);
        return client;
    }
}
