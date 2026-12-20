using System.Globalization;
using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;
using ERP.Application.Modules.Integration.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;
using Microsoft.IdentityModel.Tokens;

namespace ERP.Infrastructure.Integration;

public enum IntegrationClientKind
{
    Administrative,
    Financial,
}

/// <summary>Cliente técnico validado. Solo contiene verificadores, nunca secretos.</summary>
public sealed record IntegrationClient(
    string ClientId,
    Guid ActorId,
    bool Enabled,
    int CredentialVersion,
    IntegrationClientKind Kind,
    IReadOnlySet<string> Scopes,
    IntegrationAccessScope AccessScope,
    IReadOnlyList<IntegrationSecretVerifier> SecretVerifiers,
    IntegrationFinancialScope? Financial = null
);

public sealed record IntegrationSecretVerifier(byte[] Sha256, DateTime? NotAfterUtc)
{
    public bool IsCurrent(DateTime nowUtc) => NotAfterUtc is null || nowUtc <= NotAfterUtc.Value;
}

/// <summary>
/// Configuración de integración ya validada. Una sección ausente, deshabilitada o inválida produce
/// <see cref="Disabled"/>: el esquema técnico rechaza todo y el resto del ERP no se ve afectado.
/// </summary>
public sealed class IntegrationSecuritySnapshot
{
    public static readonly IntegrationSecuritySnapshot Disabled = new(
        false,
        null,
        null,
        null,
        new Dictionary<string, IntegrationClient>(StringComparer.Ordinal),
        DefaultTokenRequestsPerIpPerMinute,
        DefaultTokenRequestsPerClientPerWindow,
        DefaultTokenFailuresPerClientAndIpPerWindow,
        DefaultTokenClientWindowMinutes
    );

    public const int DefaultTokenRequestsPerIpPerMinute = 10;
    public const int DefaultTokenRequestsPerClientPerWindow = 10;
    public const int DefaultTokenFailuresPerClientAndIpPerWindow = 5;
    public const int DefaultTokenClientWindowMinutes = 10;

    public IntegrationSecuritySnapshot(
        bool enabled,
        SymmetricSecurityKey? signingKey,
        SymmetricSecurityKey? previousSigningKey,
        DateTime? previousSigningKeyNotAfterUtc,
        IReadOnlyDictionary<string, IntegrationClient> clients,
        int tokenRequestsPerIpPerMinute,
        int tokenRequestsPerClientPerWindow,
        int tokenFailuresPerClientAndIpPerWindow,
        int tokenClientWindowMinutes
    )
    {
        Enabled = enabled && signingKey is not null;
        SigningKey = signingKey;
        PreviousSigningKey = previousSigningKey;
        PreviousSigningKeyNotAfterUtc = previousSigningKeyNotAfterUtc;
        Clients = clients;
        TokenRequestsPerIpPerMinute = tokenRequestsPerIpPerMinute;
        TokenRequestsPerClientPerWindow = tokenRequestsPerClientPerWindow;
        TokenFailuresPerClientAndIpPerWindow = tokenFailuresPerClientAndIpPerWindow;
        TokenClientWindowMinutes = tokenClientWindowMinutes;
    }

    public bool Enabled { get; }
    public SymmetricSecurityKey? SigningKey { get; }
    public SymmetricSecurityKey? PreviousSigningKey { get; }
    public DateTime? PreviousSigningKeyNotAfterUtc { get; }
    public IReadOnlyDictionary<string, IntegrationClient> Clients { get; }
    public int TokenRequestsPerIpPerMinute { get; }
    public int TokenRequestsPerClientPerWindow { get; }
    public int TokenFailuresPerClientAndIpPerWindow { get; }
    public int TokenClientWindowMinutes { get; }

    /// <summary>Claves que validan firmas ahora: la vigente y, dentro de su transición, la anterior.</summary>
    public IReadOnlyList<SecurityKey> ValidationKeys(DateTime nowUtc)
    {
        if (!Enabled || SigningKey is null)
            return [];
        if (PreviousSigningKey is not null && nowUtc <= PreviousSigningKeyNotAfterUtc)
            return [SigningKey, PreviousSigningKey];
        return [SigningKey];
    }
}

/// <summary>Resultado de revalidar un token técnico contra la configuración vigente.</summary>
public sealed record IntegrationPrincipalCheck(IntegrationClient? Client, string? DenyReason)
{
    public bool IsValid => Client is not null && DenyReason is null;
}

/// <summary>
/// ZH-PLATFORM-F2 — registro de clientes técnicos a partir de la configuración del despliegue (sin
/// tablas). Valida la sección completa al arrancar y en cada recarga de la configuración:
/// ante cualquier problema global (indicador, límite o instante no convertible, clave ausente, corta o
/// igual a la humana, tenants protegidos ausentes o inválidos) la integración queda deshabilitada; un cliente inválido se descarta sin afectar a los demás. Nunca
/// lanza ni detiene el arranque del ERP, y nunca registra valores secretos (solo el nombre del ajuste).
/// </summary>
public sealed partial class IntegrationClientRegistry : IDisposable
{
    private const int MinimumKeyBytes = 32;
    private const string Wildcard = "*";

    private readonly IConfiguration _configuration;
    private readonly ILogger _logger;
    private readonly IDisposable? _subscription;
    private volatile IntegrationSecuritySnapshot _current;

    public IntegrationClientRegistry(IConfiguration configuration, ILoggerFactory loggerFactory)
    {
        _configuration = configuration;
        _logger = loggerFactory.CreateLogger(IntegrationAuditLog.Category);
        _current = Load();
        // OBS-01: no se usa IOptionsMonitor. Con él, un valor no convertible lanza dentro del callback de
        // recarga ANTES de notificar (la instantánea anterior y sus credenciales seguirían vigentes) y al
        // arrancar haría fallar la resolución del registro. Aquí cada recarga enlaza la sección de nuevo
        // bajo control propio y siempre sustituye la instantánea.
        _subscription = ChangeToken.OnChange(configuration.GetReloadToken, () => _current = Load());
    }

    public IntegrationSecuritySnapshot Current => _current;

    public void Dispose() => _subscription?.Dispose();

    /// <summary>
    /// Revalidación por petición de un token técnico ya verificado criptográficamente: el cliente debe
    /// existir, estar habilitado, conservar la misma versión de credencial y el mismo actor.
    /// </summary>
    public IntegrationPrincipalCheck Check(ClaimsPrincipal principal)
    {
        var snapshot = _current;
        if (!snapshot.Enabled)
            return new(null, IntegrationDenyReasons.Disabled);

        var clientId = principal.FindFirst(IntegrationTokenConstants.ClientIdClaim)?.Value;
        if (clientId is null || !snapshot.Clients.TryGetValue(clientId, out var client))
            return new(null, IntegrationDenyReasons.InvalidClient);
        if (!client.Enabled)
            return new(null, IntegrationDenyReasons.ClientDisabled);

        var version = principal.FindFirst(IntegrationTokenConstants.CredentialVersionClaim)?.Value;
        if (version != client.CredentialVersion.ToString(CultureInfo.InvariantCulture))
            return new(null, IntegrationDenyReasons.CredentialRevoked);

        var subject = principal.FindFirst(IntegrationTokenConstants.SubjectClaim)?.Value;
        if (!Guid.TryParse(subject, out var actorId) || actorId != client.ActorId)
            return new(null, IntegrationDenyReasons.InvalidToken);

        return new(client, null);
    }

    /// <summary>
    /// Scope efectivo: debe figurar en el token, seguir concedido en la configuración vigente (retirar un
    /// scope surte efecto sin esperar al vencimiento del token) y pertenecer a la familia del tipo de
    /// identidad (ZH-PLATFORM-F5-A: un scope financiero nunca vale para una identidad administrativa ni al
    /// revés, aunque una configuración futura lo permitiera por error).
    /// </summary>
    public bool HasScope(ClaimsPrincipal principal, string scope)
    {
        var check = Check(principal);
        return check.IsValid
            && AllowedScopes(check.Client!.Kind).Contains(scope, StringComparer.Ordinal)
            && check.Client.Scopes.Contains(scope)
            && principal.HasClaim(IntegrationTokenConstants.ScopeClaim, scope);
    }

    /// <summary>
    /// ZH-PLATFORM-F5-A — contexto facturador vigente de una identidad <c>Financial</c> revalidada en esta
    /// petición; null si el token no es válido ahora o la identidad no es financiera.
    /// </summary>
    public IntegrationFinancialScope? FinancialScope(ClaimsPrincipal principal)
    {
        var check = Check(principal);
        return check.IsValid && check.Client!.Kind == IntegrationClientKind.Financial
            ? check.Client.Financial
            : null;
    }

    private static IReadOnlyList<string> AllowedScopes(IntegrationClientKind kind) =>
        kind == IntegrationClientKind.Administrative
            ? IntegrationScopes.Administrative
            : IntegrationScopes.Financial;

    private IntegrationSecuritySnapshot Load()
    {
        var options = new IntegrationOptions();
        try
        {
            _configuration.GetSection(IntegrationOptions.SectionName).Bind(options);
        }
        catch (InvalidOperationException ex)
        {
            // Solo los instantes se convierten en el binder (el resto es texto). El mensaje del binder cita
            // el valor: se registra únicamente la ruta del ajuste.
            Invalid(BinderSettingPath(ex.Message), "invalid_utc_instant");
            return DisabledBecauseInvalid();
        }

        // Dentro de una lista, el binder DESCARTA en silencio el elemento que no puede convertir (no lanza):
        // se contrasta lo configurado con lo enlazado para no perder ni ocultar un verificador o un cliente.
        var section = _configuration.GetSection(IntegrationOptions.SectionName);
        if (section.GetSection("Clients").GetChildren().Count() != options.Clients.Count)
        {
            Invalid("Integration:Clients", "element_not_bindable");
            return DisabledBecauseInvalid();
        }
        for (var i = 0; i < options.Clients.Count; i++)
        {
            var configured = section.GetSection($"Clients:{i}:SecretHashes").GetChildren().Count();
            if (configured == options.Clients[i].SecretHashes.Count)
                continue;
            Invalid($"Integration:Clients:{i}:SecretHashes", "invalid_utc_instant");
            options.Clients[i].SecretHashes = []; // el cliente queda inválido (sin verificadores)
        }

        try
        {
            return Build(options);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Invalid("Integration", "unexpected_" + ex.GetType().Name);
            return DisabledBecauseInvalid();
        }
    }

    private static string BinderSettingPath(string message)
    {
        var match = BinderPathPattern().Match(message);
        return match.Success ? match.Groups["path"].Value : IntegrationOptions.SectionName;
    }

    internal IntegrationSecuritySnapshot Build(IntegrationOptions options)
    {
        if (!TryParseFlag(options.Enabled, "Integration:Enabled", out var enabled))
            return DisabledBecauseInvalid();
        if (!enabled)
        {
            IntegrationAuditLog.ConfigurationState(_logger, false, 0, 0);
            return IntegrationSecuritySnapshot.Disabled;
        }

        var humanKey = _configuration["Jwt:SecretKey"];
        var signingKey = ReadKey(options.SigningKey, "Integration:SigningKey", humanKey);
        if (signingKey is null)
            return DisabledBecauseInvalid();

        SymmetricSecurityKey? previousKey = null;
        DateTime? previousNotAfter = null;
        if (!string.IsNullOrWhiteSpace(options.PreviousSigningKey))
        {
            previousKey = ReadKey(options.PreviousSigningKey, "Integration:PreviousSigningKey", humanKey);
            if (previousKey is null)
                return DisabledBecauseInvalid();
            if (options.PreviousSigningKeyNotAfterUtc is null)
            {
                Invalid("Integration:PreviousSigningKeyNotAfterUtc", "required_with_previous_key");
                return DisabledBecauseInvalid();
            }
            if (!TryNormalizeInstant(options.PreviousSigningKeyNotAfterUtc.Value, out previousNotAfter))
            {
                Invalid("Integration:PreviousSigningKeyNotAfterUtc", "invalid_utc_instant");
                return DisabledBecauseInvalid();
            }
            if (previousKey.Key.AsSpan().SequenceEqual(signingKey.Key))
            {
                Invalid("Integration:PreviousSigningKey", "equal_to_signing_key");
                return DisabledBecauseInvalid();
            }
        }

        if (!TryParseGuids(options.ProtectedTenantIds, out var protectedTenants)
            || protectedTenants.Contains(Guid.Empty))
        {
            Invalid("Integration:ProtectedTenantIds", "invalid_guid");
            return DisabledBecauseInvalid();
        }

        // OBS-03: sin tenants propios de ZH declarados no hay protección que aplicar; la integración no
        // se habilita, ni con comodines ni con listas explícitas.
        if (protectedTenants.Count == 0)
        {
            Invalid("Integration:ProtectedTenantIds", "required");
            return DisabledBecauseInvalid();
        }

        if (!TryParseLimit(options.TokenRequestsPerIpPerMinute, "Integration:TokenRequestsPerIpPerMinute",
                IntegrationSecuritySnapshot.DefaultTokenRequestsPerIpPerMinute, out var perIp)
            || !TryParseLimit(options.TokenRequestsPerClientPerWindow, "Integration:TokenRequestsPerClientPerWindow",
                IntegrationSecuritySnapshot.DefaultTokenRequestsPerClientPerWindow, out var perClient)
            || !TryParseLimit(options.TokenFailuresPerClientAndIpPerWindow, "Integration:TokenFailuresPerClientAndIpPerWindow",
                IntegrationSecuritySnapshot.DefaultTokenFailuresPerClientAndIpPerWindow, out var failures)
            || !TryParseLimit(options.TokenClientWindowMinutes, "Integration:TokenClientWindowMinutes",
                IntegrationSecuritySnapshot.DefaultTokenClientWindowMinutes, out var windowMinutes))
            return DisabledBecauseInvalid();

        var candidates = new List<IntegrationClient>();
        var invalidClients = 0;
        for (var i = 0; i < options.Clients.Count; i++)
        {
            var client = BuildClient(options.Clients[i], i, protectedTenants);
            if (client is null)
                invalidClients++;
            else
                candidates.Add(client);
        }

        // Identificadores y actores repetidos invalidan a todos los implicados: nunca se elige uno.
        var duplicated = candidates
            .GroupBy(c => c.ClientId, StringComparer.Ordinal)
            .Where(g => g.Count() > 1)
            .SelectMany(g => g)
            .Concat(candidates.GroupBy(c => c.ActorId).Where(g => g.Count() > 1).SelectMany(g => g))
            .ToHashSet();
        foreach (var client in duplicated)
            Invalid($"Integration:Clients[{client.ClientId}]", "duplicated_client_or_actor");
        var clients = candidates
            .Where(c => !duplicated.Contains(c))
            .ToDictionary(c => c.ClientId, StringComparer.Ordinal);
        invalidClients += duplicated.Count;

        IntegrationAuditLog.ConfigurationState(_logger, true, clients.Count, invalidClients);
        return new IntegrationSecuritySnapshot(
            true,
            signingKey,
            previousKey,
            previousNotAfter,
            clients,
            perIp,
            perClient,
            failures,
            windowMinutes
        );
    }

    private IntegrationClient? BuildClient(
        IntegrationClientOptions options,
        int index,
        HashSet<Guid> protectedTenants
    )
    {
        var setting = $"Integration:Clients:{index}";
        if (options.ClientId is null || !ClientIdPattern().IsMatch(options.ClientId))
            return InvalidClient(setting, "client_id_format");
        setting = $"Integration:Clients[{options.ClientId}]";

        if (!Guid.TryParse(options.ActorId, out var actorId) || actorId == Guid.Empty)
            return InvalidClient(setting, "actor_id");
        if (!int.TryParse(options.CredentialVersion, NumberStyles.None, CultureInfo.InvariantCulture, out var credentialVersion)
            || credentialVersion < 1)
            return InvalidClient(setting, "credential_version");
        if (!TryParseFlag(options.Enabled, setting + ":Enabled", out var clientEnabled))
            return null;
        // Solo el nombre exacto: un valor numérico ("0") no selecciona una familia de scopes.
        if (options.Kind is null
            || !Enum.GetNames<IntegrationClientKind>().Contains(options.Kind, StringComparer.Ordinal)
            || !Enum.TryParse<IntegrationClientKind>(options.Kind, ignoreCase: false, out var kind))
            return InvalidClient(setting, "kind");

        var allowedScopes = AllowedScopes(kind);
        if (options.Scopes.Any(s => !allowedScopes.Contains(s, StringComparer.Ordinal)))
            return InvalidClient(setting, "scope_not_allowed_for_kind");

        if (!TryParseScope(options.TenantScope, out var allTenants, out var tenantIds))
            return InvalidClient(setting, "tenant_scope");
        if (!TryParseGuids(options.ExcludedTenantIds, out var excludedTenants))
            return InvalidClient(setting, "excluded_tenant_ids");
        if (!TryParseScope(options.CompanyScope, out var allCompanies, out var companyIds))
            return InvalidClient(setting, "company_scope");

        var verifiers = new List<IntegrationSecretVerifier>();
        foreach (var hash in options.SecretHashes)
        {
            if (hash.Sha256 is null || !Sha256HexPattern().IsMatch(hash.Sha256))
                return InvalidClient(setting, "secret_hash_format");
            DateTime? notAfter = null;
            if (hash.NotAfterUtc is not null && !TryNormalizeInstant(hash.NotAfterUtc.Value, out notAfter))
                return InvalidClient(setting, "secret_not_after_invalid_utc_instant");
            verifiers.Add(new(Convert.FromHexString(hash.Sha256), notAfter));
        }
        if (verifiers.Count == 0)
            return InvalidClient(setting, "secret_hash_missing");

        IntegrationAccessScope accessScope;
        IntegrationFinancialScope? financial = null;
        if (kind == IntegrationClientKind.Administrative)
        {
            // ZH-PLATFORM-F5-A — separación estricta: una identidad administrativa no declara contexto
            // facturador (su ámbito administrativo no cambia).
            if (options.Finance is { IsEmpty: false })
                return InvalidClient(setting, "finance_context_not_allowed_for_kind");
            // Una identidad administrativa nunca nombra un tenant propio de ZH (se rechaza la
            // configuración, además de denegarse en ejecución) ni declara a la vez permitir y excluir.
            if (tenantIds.Any(protectedTenants.Contains))
                return InvalidClient(setting, "protected_tenant_in_administrative_scope");
            if (tenantIds.Any(excludedTenants.Contains))
                return InvalidClient(setting, "tenant_both_allowed_and_excluded");
            accessScope = new IntegrationAccessScope(
                allTenants,
                tenantIds,
                excludedTenants,
                allCompanies,
                companyIds,
                protectedTenants
            );
        }
        else
        {
            // Identidad financiera (F5-A): un único tenant protegido de ZH y una única empresa facturadora
            // explícita, sin comodines ni exclusiones. Su ámbito administrativo es vacío: solo opera sobre
            // el contexto facturador declarado en Finance (sucursal, caja y punto de emisión explícitos).
            // No se elimina la protección del tenant de ZH: sigue fuera de todo ámbito administrativo.
            if (allTenants || allCompanies || tenantIds.Count != 1 || companyIds.Count != 1
                || excludedTenants.Count > 0 || !protectedTenants.Contains(tenantIds[0]))
                return InvalidClient(setting, "financial_scope_must_target_zh_issuer");
            if (!TryParseFinanceContext(options.Finance, out var branchId, out var cashRegisterId, out var emissionPointId, out var operatorUserId))
                return InvalidClient(setting, "finance_context");
            // La identidad operativa nunca coincide con el actor técnico: auditoría separada (F5-B1).
            if (operatorUserId == actorId)
                return InvalidClient(setting, "finance_operator_equals_technical_actor");
            accessScope = IntegrationAccessScope.None;
            financial = new IntegrationFinancialScope(
                tenantIds[0],
                companyIds[0],
                branchId,
                cashRegisterId,
                emissionPointId,
                operatorUserId
            );
        }

        return new IntegrationClient(
            options.ClientId,
            actorId,
            clientEnabled,
            credentialVersion,
            kind,
            options.Scopes.ToHashSet(StringComparer.Ordinal),
            accessScope,
            verifiers,
            financial
        );
    }

    /// <summary>
    /// Sucursal, caja, punto de emisión e identidad operativa (F5-B1): ids explícitos, no vacíos y
    /// distintos entre sí; nunca comodín.
    /// </summary>
    private static bool TryParseFinanceContext(
        IntegrationFinanceContextOptions? finance,
        out Guid branchId,
        out Guid cashRegisterId,
        out Guid emissionPointId,
        out Guid operatorUserId
    )
    {
        branchId = cashRegisterId = emissionPointId = operatorUserId = Guid.Empty;
        return finance is not null
            && Guid.TryParse(finance.BranchId, out branchId)
            && Guid.TryParse(finance.CashRegisterId, out cashRegisterId)
            && Guid.TryParse(finance.EmissionPointId, out emissionPointId)
            && Guid.TryParse(finance.OperatorUserId, out operatorUserId)
            && branchId != Guid.Empty
            && cashRegisterId != Guid.Empty
            && emissionPointId != Guid.Empty
            && operatorUserId != Guid.Empty
            && new HashSet<Guid> { branchId, cashRegisterId, emissionPointId, operatorUserId }.Count == 4;
    }

    private SymmetricSecurityKey? ReadKey(string? base64, string setting, string? humanKey)
    {
        if (string.IsNullOrWhiteSpace(base64))
        {
            Invalid(setting, "missing");
            return null;
        }

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(base64);
        }
        catch (FormatException)
        {
            Invalid(setting, "not_base64");
            return null;
        }

        if (bytes.Length < MinimumKeyBytes)
        {
            Invalid(setting, "shorter_than_32_bytes");
            return null;
        }

        // Separación criptográfica: nunca la misma clave que firma sesiones humanas.
        if (humanKey is not null
            && (base64 == humanKey || bytes.AsSpan().SequenceEqual(Encoding.UTF8.GetBytes(humanKey))))
        {
            Invalid(setting, "equal_to_human_jwt_key");
            return null;
        }

        return new SymmetricSecurityKey(bytes);
    }

    /// <summary>
    /// Instante de configuración (contrato temporal ADR-034): UTC con zona explícita, p. ej.
    /// <c>2026-12-12T15:00:00Z</c> o con desplazamiento. El binder entrega un valor con zona como hora
    /// local; se vuelve a UTC. Un valor sin zona es ambiguo e inválido: nunca se adivina la zona.
    /// </summary>
    private static bool TryNormalizeInstant(DateTime value, out DateTime? utc)
    {
        utc = value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => null,
        };
        return utc is not null;
    }

    /// <summary>Indicador <c>true</c>/<c>false</c>; ausente = false; cualquier otro texto es inválido.</summary>
    private bool TryParseFlag(string? text, string setting, out bool value)
    {
        value = false;
        if (string.IsNullOrWhiteSpace(text))
            return true;
        if (bool.TryParse(text.Trim(), out value))
            return true;
        Invalid(setting, "invalid_boolean");
        return false;
    }

    /// <summary>Entero positivo; ausente = valor por defecto; cualquier otro texto es inválido.</summary>
    private bool TryParseLimit(string? text, string setting, int fallback, out int value)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            value = fallback;
            return true;
        }
        if (int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value) && value > 0)
            return true;
        Invalid(setting, "invalid_positive_integer");
        return false;
    }

    private static bool TryParseScope(List<string> values, out bool wildcard, out List<Guid> ids)
    {
        ids = [];
        wildcard = values.Count == 1 && values[0] == Wildcard;
        if (wildcard)
            return true;
        if (values.Count == 0 || !TryParseGuids(values, out var set) || set.Contains(Guid.Empty))
            return false;
        ids = [.. set];
        return true;
    }

    private static bool TryParseGuids(IEnumerable<string> values, out HashSet<Guid> ids)
    {
        ids = [];
        foreach (var value in values)
        {
            if (!Guid.TryParse(value, out var id))
                return false;
            ids.Add(id);
        }
        return true;
    }

    private IntegrationSecuritySnapshot DisabledBecauseInvalid()
    {
        IntegrationAuditLog.ConfigurationState(_logger, false, 0, 0);
        return IntegrationSecuritySnapshot.Disabled;
    }

    private IntegrationClient? InvalidClient(string setting, string problem)
    {
        Invalid(setting, problem);
        return null;
    }

    private void Invalid(string setting, string problem) =>
        IntegrationAuditLog.ConfigurationInvalid(_logger, setting, problem);

    // "Failed to convert configuration value '…' at 'Integration:…' to type …": solo la ruta.
    [GeneratedRegex(" at '(?<path>Integration[^']*)'", RegexOptions.CultureInvariant)]
    private static partial Regex BinderPathPattern();

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]{2,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex ClientIdPattern();

    [GeneratedRegex("^[0-9a-fA-F]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex Sha256HexPattern();
}
