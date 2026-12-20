using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using ERP.Application.Common;
using ERP.Application.Modules.Integration.Security;
using ERP.Infrastructure.Services;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using StackExchange.Redis;

namespace ERP.Infrastructure.Integration;

/// <summary>
/// ZH-PLATFORM-F2 — emisión de tokens técnicos <c>IntegrationBearer</c> con credenciales de cliente.
/// <list type="bullet">
/// <item>Límites con la ventana atómica distribuida existente (<see cref="DistributedFixedWindowRateLimit"/>;
/// Redis entre instancias, memoria sin él), con el patrón reserva/devolución de SEC-A01: (1) intentos
/// fallidos por par identidad + IP, reservados antes de verificar y devueltos si las credenciales son
/// válidas (cuentan igual exista o no el cliente: no revelan cuáles existen); (2) emisiones por
/// identidad técnica, contadas solo tras credenciales válidas, de modo que un tercero sin el secreto no
/// agota la cuota de la identidad legítima. El límite por IP lo aplica la política
/// <c>integration-token-ip</c> antes de llegar aquí.</item>
/// <item>El secreto se compara como SHA-256 en tiempo constante contra los verificadores vigentes; un
/// cliente desconocido recorre la misma comparación contra un verificador ficticio.</item>
/// <item>Todo fallo de credenciales responde <c>INTEGRATION_INVALID_CLIENT</c>; el motivo real solo
/// queda en el log de seguridad. Nunca se registran el secreto, el verificador ni el token.</item>
/// </list>
/// </summary>
public sealed class IntegrationTokenService : IIntegrationTokenService
{
    private const int MaxCredentialLength = 512;
    private const string KeyPrefix = "erp:integration:token:";
    private static readonly byte[] DummyVerifier = SHA256.HashData("zh-integration-dummy"u8);

    private readonly IntegrationClientRegistry _registry;
    private readonly IDistributedCache _cache;
    private readonly IConnectionMultiplexer? _redis;
    private readonly ILogger _logger;

    public IntegrationTokenService(
        IntegrationClientRegistry registry,
        IDistributedCache cache,
        ILoggerFactory loggerFactory,
        IConnectionMultiplexer? redis = null
    )
    {
        _registry = registry;
        _cache = cache;
        _redis = redis;
        _logger = loggerFactory.CreateLogger(IntegrationAuditLog.Category);
    }

    public async Task<Result<IntegrationTokenDto>> IssueAsync(
        string? clientId,
        string? clientSecret,
        string? remoteIp,
        CancellationToken cancellationToken
    )
    {
        var now = DateTime.UtcNow;
        var snapshot = _registry.Current;
        var loggedClientId = Sanitize(clientId);

        if (!snapshot.Enabled)
            return Deny(loggedClientId, IntegrationDenyReasons.Disabled, now);

        // OBS-02 — intentos fallidos por par identidad + IP: se reserva un cupo ANTES de verificar (un
        // ataque concurrente no supera el límite) y se devuelve si las credenciales son válidas. Así,
        // las credenciales incorrectas desde otra IP no consumen la cuota de la identidad legítima.
        var window = TimeSpan.FromMinutes(snapshot.TokenClientWindowMinutes);
        var clientKey = Fingerprint(clientId ?? string.Empty);
        var failureReservation = await DistributedFixedWindowRateLimit.TryReserveAllAsync(
            _cache,
            _redis,
            [
                (
                    $"{KeyPrefix}fail:{Fingerprint($"{clientId}\n{(string.IsNullOrWhiteSpace(remoteIp) ? "unknown" : remoteIp.Trim())}")}",
                    snapshot.TokenFailuresPerClientAndIpPerWindow
                ),
            ],
            window,
            now,
            cancellationToken
        );
        if (failureReservation is null)
            return RateLimited(loggedClientId, now);

        IntegrationClient? client = null;
        if (clientId is not null)
            snapshot.Clients.TryGetValue(clientId, out client);
        var secretOk = VerifySecret(client, clientSecret, now);

        // El intento fallido conserva su reserva (cuenta como fallo del par identidad + IP).
        if (client is null)
            return Deny(loggedClientId, IntegrationDenyReasons.InvalidClient, now);
        if (!secretOk)
            return Deny(loggedClientId, IntegrationDenyReasons.InvalidSecret, now);
        if (!client.Enabled)
            return Deny(loggedClientId, IntegrationDenyReasons.ClientDisabled, now);

        await ReleaseAsync(failureReservation);

        // Emisiones por identidad técnica: solo las cuenta quien conoce el secreto.
        var issued = await DistributedFixedWindowRateLimit.TryAcquireAsync(
            _cache,
            _redis,
            $"{KeyPrefix}issued:{clientKey}",
            snapshot.TokenRequestsPerClientPerWindow,
            window,
            cancellationToken
        );
        if (!issued)
            return RateLimited(loggedClientId, now);

        var expires = now.Add(IntegrationTokenConstants.Lifetime);
        var scopes = client.Scopes.Order(StringComparer.Ordinal).ToArray();
        var token = CreateToken(snapshot.SigningKey!, client, scopes, now, expires);
        var grantedScopes = string.Join(' ', scopes);

        IntegrationAuditLog.TokenIssued(
            _logger,
            client.ClientId,
            client.ActorId,
            client.CredentialVersion,
            grantedScopes,
            expires
        );
        return Result<IntegrationTokenDto>.Success(
            new IntegrationTokenDto(
                token,
                IntegrationTokenConstants.TokenType,
                (int)IntegrationTokenConstants.Lifetime.TotalSeconds,
                expires,
                scopes
            )
        );
    }

    private static bool VerifySecret(IntegrationClient? client, string? secret, DateTime now)
    {
        var presented = SHA256.HashData(
            Encoding.UTF8.GetBytes(
                secret is { Length: > 0 and <= MaxCredentialLength } ? secret : string.Empty
            )
        );
        if (client is null)
        {
            // Mismo trabajo que con un cliente real: el tiempo no revela si el clientId existe.
            _ = CryptographicOperations.FixedTimeEquals(presented, DummyVerifier);
            return false;
        }

        var match = false;
        foreach (var verifier in client.SecretVerifiers)
            match |= verifier.IsCurrent(now)
                && CryptographicOperations.FixedTimeEquals(presented, verifier.Sha256);
        return match && secret is { Length: > 0 and <= MaxCredentialLength };
    }

    private static string CreateToken(
        SymmetricSecurityKey key,
        IntegrationClient client,
        IReadOnlyList<string> scopes,
        DateTime now,
        DateTime expires
    )
    {
        var claims = new List<Claim>
        {
            new(IntegrationTokenConstants.SubjectClaim, client.ActorId.ToString()),
            new(IntegrationTokenConstants.ClientIdClaim, client.ClientId),
            new(
                IntegrationTokenConstants.CredentialVersionClaim,
                client.CredentialVersion.ToString(CultureInfo.InvariantCulture)
            ),
            new(IntegrationTokenConstants.TokenIdClaim, Guid.NewGuid().ToString("N")),
            new(
                JwtRegisteredClaimNames.Iat,
                new DateTimeOffset(now).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
                ClaimValueTypes.Integer64
            ),
        };
        claims.AddRange(scopes.Select(s => new Claim(IntegrationTokenConstants.ScopeClaim, s)));

        var token = new JwtSecurityToken(
            issuer: IntegrationTokenConstants.Issuer,
            audience: IntegrationTokenConstants.Audience,
            claims: claims,
            notBefore: now,
            expires: expires,
            signingCredentials: new SigningCredentials(key, IntegrationTokenConstants.Algorithm)
        );
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private Result<IntegrationTokenDto> RateLimited(string clientId, DateTime now)
    {
        IntegrationAuditLog.TokenDenied(_logger, clientId, IntegrationDenyReasons.RateLimited, now);
        return Result<IntegrationTokenDto>.Failure(
            "Demasiadas solicitudes de token.",
            ApiResponseCodes.Common.RateLimited
        );
    }

    // Una devolución que falla deja el cupo consumido hasta que vence la ventana (lado seguro, SEC-A01).
    private async Task ReleaseAsync(WindowReservation reservation)
    {
        try
        {
            await DistributedFixedWindowRateLimit.ReleaseAllAsync(
                _cache,
                _redis,
                reservation,
                DateTime.UtcNow,
                CancellationToken.None
            );
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            IntegrationAuditLog.ConfigurationInvalid(_logger, "Integration:TokenFailureRelease", "store_unavailable");
        }
    }

    private static string Fingerprint(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private Result<IntegrationTokenDto> Deny(string clientId, string reason, DateTime now)
    {
        IntegrationAuditLog.TokenDenied(_logger, clientId, reason, now);
        return Result<IntegrationTokenDto>.Failure(
            "Credenciales de integración no válidas.",
            ApiResponseCodes.Integration.InvalidClient
        );
    }

    /// <summary>El clientId lo envía el solicitante: se acota y se limpia antes de registrarlo.</summary>
    private static string Sanitize(string? clientId)
    {
        if (string.IsNullOrEmpty(clientId))
            return "-";
        var trimmed = clientId.Length > 64 ? clientId[..64] : clientId;
        return new string(trimmed.Select(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '-' ? c : '?').ToArray());
    }
}
