using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ERP.Application.Modules.Integration.Catalog;
using ERP.Domain.CommercialEntitlements;
using ERP.Domain.Kernel.Capabilities;

namespace ERP.Application.Modules.Integration.Entitlements;

/// <summary>
/// ZH-PLATFORM-F3 (decisión E) — política de vigencia de las proyecciones. Valores aprobados por el
/// propietario: vigencia ordinaria 48 h (aceptada 1–72 h), publicación recomendada cada 6 h e inmediata
/// ante cambios, contingencia 72 h por defecto (0–168 h), tolerancia de reloj 5 min sobre la emisión.
/// </summary>
public static class EntitlementValidityPolicy
{
    public static readonly TimeSpan OrdinaryValidity = TimeSpan.FromHours(48);
    public static readonly TimeSpan MinValidity = TimeSpan.FromHours(1);
    public static readonly TimeSpan MaxValidity = TimeSpan.FromHours(72);
    public static readonly TimeSpan RecommendedPublicationInterval = TimeSpan.FromHours(6);
    public static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan DefaultContingency = TimeSpan.FromHours(72);
    public static readonly TimeSpan MaxContingency = TimeSpan.FromHours(168);
}

/// <summary>Motivos cerrados de rechazo de una proyección (<c>data.errors</c>).</summary>
public static class EntitlementRejectReasons
{
    public const string InvalidVersion = "invalid_version";
    public const string IncompatibleContract = "incompatible_contract";
    public const string InvalidFingerprint = "invalid_fingerprint";
    public const string InvalidStatus = "invalid_status";
    public const string InvalidCapabilities = "invalid_capabilities";
    public const string UnknownCapability = "unknown_capability";
    public const string NonCommercialCapability = "non_commercial_capability";
    public const string MissingDependency = "missing_dependency";
    public const string InvalidTimestamp = "invalid_timestamp";
    public const string IssuedInFuture = "issued_in_future";
    public const string AlreadyExpired = "already_expired";
    public const string InvalidValidity = "invalid_validity";
    public const string Stale = "version_stale";
    public const string Conflict = "version_conflict";
    public const string NotApplicable = "not_applicable";

    /// <summary>F4-A — falta un límite (omitido o <c>null</c>): nunca equivale a ilimitado.</summary>
    public const string MissingLimit = "missing_limit";

    /// <summary>F4-A — límite que no es un entero no negativo ni <c>"unlimited"</c>.</summary>
    public const string InvalidLimit = "invalid_limit";

    /// <summary>F4-A — límite inferior al consumo real del tenant: exige regularizar antes (D12).</summary>
    public const string LimitBelowUsage = "limit_below_usage";
}

/// <summary>
/// ZH-PLATFORM-F3 — valida una publicación contra el catálogo vigente del Kernel y la convierte en la
/// proyección candidata con sus hashes canónicos. Función pura (instante inyectado).
/// <para>
/// Integridad: la autenticidad y la autorización de la publicación las garantiza el canal
/// <c>IntegrationBearer</c> (JWT HMAC firmado, HTTPS, scope específico, ámbito de tenant y revalidación
/// por petición). El SHA-256 canónico NO autentica a nadie: identifica el contenido para la idempotencia
/// (reintento idéntico), detecta una misma versión con contenido distinto y permite a Platform conciliar
/// lo que el ERP conserva.
/// </para>
/// </summary>
public static partial class TenantEntitlementProjectionFactory
{
    private const string HashPrefix = "sha256:";
    private static readonly JsonSerializerOptions CanonicalJson = new(JsonSerializerDefaults.Web);

    [GeneratedRegex("^sha256:[0-9a-f]{64}$")]
    private static partial Regex FingerprintPattern();

    public static IReadOnlyList<string> Validate(
        TenantEntitlementsPublishRequest request,
        IReadOnlyList<CapabilityDefinition> catalog,
        DateTime nowUtc
    )
    {
        var errors = new List<string>();
        if (request.Version <= 0)
            errors.Add(EntitlementRejectReasons.InvalidVersion);
        if (!IsCompatibleContract(request.CatalogContractVersion))
            errors.Add(EntitlementRejectReasons.IncompatibleContract);
        if (request.CatalogFingerprint is null || !FingerprintPattern().IsMatch(request.CatalogFingerprint))
            errors.Add(EntitlementRejectReasons.InvalidFingerprint);
        if (ParseStatus(request.CommercialStatus) is null)
            errors.Add(EntitlementRejectReasons.InvalidStatus);

        ValidateCapabilities(request.Capabilities, catalog, errors);
        ValidateLimits(request.Limits, errors);
        ValidateDates(request, nowUtc, errors);
        return errors;
    }

    /// <summary>F4-A — los cuatro límites son obligatorios: entero no negativo o <c>"unlimited"</c>.</summary>
    private static void ValidateLimits(TenantEntitlementLimitsDto? limits, List<string> errors)
    {
        foreach (var resource in CommercialLimits.Resources)
        {
            var name = CommercialLimits.Name(resource);
            var value = limits?.For(resource);
            if (value is null)
                errors.Add($"{EntitlementRejectReasons.MissingLimit}:{name}");
            else if (value.Value.IsInvalid)
                errors.Add($"{EntitlementRejectReasons.InvalidLimit}:{name}");
        }
    }

    /// <summary>Límites de dominio de una solicitud ya validada (<c>null</c> = ilimitado).</summary>
    public static CommercialLimits ToLimits(TenantEntitlementLimitsDto limits) =>
        new(
            limits.Companies!.Value.ToDomain(),
            limits.Users!.Value.ToDomain(),
            limits.Branches!.Value.ToDomain(),
            limits.Warehouses!.Value.ToDomain()
        );

    private static void ValidateCapabilities(
        IReadOnlyList<string>? capabilities,
        IReadOnlyList<CapabilityDefinition> catalog,
        List<string> errors
    )
    {
        if (capabilities is null || capabilities.Any(string.IsNullOrWhiteSpace)
            || capabilities.Distinct(StringComparer.Ordinal).Count() != capabilities.Count)
        {
            errors.Add(EntitlementRejectReasons.InvalidCapabilities);
            return;
        }

        var byKey = catalog.ToDictionary(c => c.Key, StringComparer.Ordinal);
        var requested = capabilities.ToHashSet(StringComparer.Ordinal);
        foreach (var key in capabilities)
        {
            if (!byKey.TryGetValue(key, out var capability))
            {
                errors.Add($"{EntitlementRejectReasons.UnknownCapability}:{key}");
                continue;
            }
            if (capability.Kind != CapabilityKind.Commercial)
            {
                errors.Add($"{EntitlementRejectReasons.NonCommercialCapability}:{key}");
                continue;
            }
            // El ERP es la autoridad de las dependencias (D04): las obligatorias comerciales deben venir.
            foreach (
                var dependency in capability.Requires.Where(d =>
                    byKey.TryGetValue(d, out var target) && target.Kind == CapabilityKind.Commercial
                    && !requested.Contains(d)
                )
            )
                errors.Add($"{EntitlementRejectReasons.MissingDependency}:{key}->{dependency}");
        }
    }

    private static void ValidateDates(TenantEntitlementsPublishRequest request, DateTime nowUtc, List<string> errors)
    {
        if (request.IssuedAtUtc.Kind != DateTimeKind.Utc || request.ExpiresAtUtc.Kind != DateTimeKind.Utc)
        {
            errors.Add(EntitlementRejectReasons.InvalidTimestamp);
            return;
        }
        if (request.IssuedAtUtc > nowUtc + EntitlementValidityPolicy.ClockSkew)
            errors.Add(EntitlementRejectReasons.IssuedInFuture);
        if (request.ExpiresAtUtc <= nowUtc)
            errors.Add(EntitlementRejectReasons.AlreadyExpired);
        var validity = request.ExpiresAtUtc - request.IssuedAtUtc;
        if (validity < EntitlementValidityPolicy.MinValidity || validity > EntitlementValidityPolicy.MaxValidity)
            errors.Add(EntitlementRejectReasons.InvalidValidity);
    }

    /// <summary>Mismo major que el contrato del catálogo vigente (<c>1.x</c>).</summary>
    public static bool IsCompatibleContract(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
            return false;
        var major = IntegrationCatalogBuilder.ContractVersion.Split('.')[0];
        var parts = version.Split('.');
        return parts.Length == 2 && parts[0] == major && parts[1].Length > 0 && parts[1].All(char.IsAsciiDigit);
    }

    public static CommercialStatus? ParseStatus(string? value) =>
        value switch
        {
            "active" => CommercialStatus.Active,
            "restricted" => CommercialStatus.Restricted,
            "suspended" => CommercialStatus.Suspended,
            _ => null,
        };

    public static string StatusName(CommercialStatus status) =>
        status switch
        {
            CommercialStatus.Active => "active",
            CommercialStatus.Restricted => "restricted",
            CommercialStatus.Suspended => "suspended",
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };

    /// <summary>
    /// Proyección candidata (ya validada) con sus hashes canónicos. Los instantes se normalizan a la
    /// precisión de PostgreSQL (microsegundos) para que un reintento idéntico produzca el mismo hash.
    /// </summary>
    public static TenantEntitlementProjection Build(
        Guid tenantId,
        TenantEntitlementsPublishRequest request,
        DateTime receivedAtUtc,
        string clientId,
        Guid actorId,
        string? correlationId
    )
    {
        var status = ParseStatus(request.CommercialStatus)!.Value;
        var capabilities = request.Capabilities.Distinct(StringComparer.Ordinal).OrderBy(c => c, StringComparer.Ordinal).ToArray();
        var issued = ToMicroseconds(request.IssuedAtUtc);
        var expires = ToMicroseconds(request.ExpiresAtUtc);
        var limits = ToLimits(request.Limits!);

        var content = new CanonicalContent(
            tenantId,
            request.Version,
            request.CatalogContractVersion,
            request.CatalogFingerprint,
            StatusName(status),
            capabilities,
            CanonicalLimits(limits),
            issued,
            expires
        );

        return TenantEntitlementProjection.Create(
            tenantId,
            request.Version,
            request.CatalogContractVersion,
            request.CatalogFingerprint,
            status,
            capabilities,
            capabilities,
            limits,
            issued,
            expires,
            ToMicroseconds(receivedAtUtc),
            Hash(JsonSerializer.SerializeToUtf8Bytes(content, CanonicalJson)),
            EntitlementHash(status, capabilities, limits),
            clientId,
            actorId,
            correlationId
        );
    }

    /// <summary>
    /// Hash del contenido efectivo (estado + capacidades + límites F4-A), sin vigencia: un cambio de
    /// límites es un cambio efectivo (historial e invalidación), una renovación no.
    /// </summary>
    public static string EntitlementHash(
        CommercialStatus status,
        IEnumerable<string> capabilities,
        CommercialLimits limits
    ) =>
        Hash(
            Encoding.UTF8.GetBytes(
                StatusName(status)
                    + "\n"
                    + string.Join("\n", capabilities.OrderBy(c => c, StringComparer.Ordinal))
                    + "\nlimits:"
                    + string.Join(";", CanonicalLimits(limits))
            )
        );

    /// <summary>Forma canónica estable de los límites: <c>recurso=valor</c> en orden fijo.</summary>
    private static string[] CanonicalLimits(CommercialLimits limits) =>
        CommercialLimits
            .Resources.Select(r =>
                CommercialLimits.Name(r)
                + "="
                + (limits.For(r)?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? CommercialLimitValue.UnlimitedToken)
            )
            .ToArray();

    public static DateTime ToMicroseconds(DateTime value) =>
        new(value.Ticks - value.Ticks % 10, DateTimeKind.Utc);

    private static string Hash(byte[] bytes) => HashPrefix + Convert.ToHexStringLower(SHA256.HashData(bytes));

    private sealed record CanonicalContent(
        Guid TenantId,
        long Version,
        string CatalogContractVersion,
        string CatalogFingerprint,
        string CommercialStatus,
        string[] Capabilities,
        string[] Limits,
        DateTime IssuedAtUtc,
        DateTime ExpiresAtUtc
    );
}
