using System.Globalization;
using ERP.Application.Modules.Integration.Entitlements;
using ERP.Application.Modules.Integration.Security;
using ERP.Domain.CommercialEntitlements;
using ERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace ERP.Infrastructure.CommercialEntitlements;

/// <summary>
/// ZH-PLATFORM-F3 — configuración protegida de despliegue (solo el operador de infraestructura; ningún
/// formulario ni perfil del ERP la lee o escribe):
/// <list type="bullet">
/// <item><c>Erp:DeploymentMode</c>: <c>Standalone</c> o <c>ManagedSaaS</c> (exacto, sensible a mayúsculas).
/// Ausente = Standalone (instalaciones existentes sin cambios).</item>
/// <item><c>CommercialEntitlements:ContingencyHours</c>: entero 0–168; ausente = 72.</item>
/// <item><c>CommercialEntitlements:ExemptTenantIds</c>: tenants propios de ZH sin techo comercial; cada
/// uno debe figurar en <c>Integration:ProtectedTenantIds</c>.</item>
/// </list>
/// </summary>
public static class DeploymentModeConfiguration
{
    public const string ModeKey = "Erp:DeploymentMode";
    public const string ContingencyHoursKey = "CommercialEntitlements:ContingencyHours";
    public const string ExemptTenantIdsKey = "CommercialEntitlements:ExemptTenantIds";
    public const string ProtectedTenantIdsKey = "Integration:ProtectedTenantIds";

    /// <summary>Resultado de leer la modalidad configurada: ausente, válida o inválida.</summary>
    public readonly record struct ConfiguredMode(bool Present, DeploymentMode? Mode)
    {
        public bool IsInvalid => Present && Mode is null;

        public override string ToString() => !Present ? "absent" : Mode?.ToString() ?? "invalid";
    }

    public static ConfiguredMode ReadMode(IConfiguration configuration)
    {
        var raw = configuration[ModeKey];
        if (string.IsNullOrEmpty(raw))
            return new ConfiguredMode(false, null);
        return raw switch
        {
            nameof(DeploymentMode.Standalone) => new ConfiguredMode(true, DeploymentMode.Standalone),
            nameof(DeploymentMode.ManagedSaaS) => new ConfiguredMode(true, DeploymentMode.ManagedSaaS),
            _ => new ConfiguredMode(true, null),
        };
    }

    /// <summary>Contingencia configurada o un error cerrado (no se corrige en silencio).</summary>
    public static (TimeSpan? Value, string? Error) ReadContingency(IConfiguration configuration)
    {
        var raw = configuration[ContingencyHoursKey];
        if (string.IsNullOrEmpty(raw))
            return (EntitlementValidityPolicy.DefaultContingency, null);
        if (!int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var hours))
            return (null, "not_an_integer");
        var value = TimeSpan.FromHours(hours);
        return value > EntitlementValidityPolicy.MaxContingency ? (null, "out_of_range") : (value, null);
    }

    public static (IReadOnlySet<Guid>? Value, string? Error) ReadExemptTenants(IConfiguration configuration)
    {
        var exempt = ReadGuids(configuration, ExemptTenantIdsKey);
        if (exempt is null)
            return (null, "invalid_guid");
        if (exempt.Count == 0)
            return (exempt, null);
        var protectedTenants = ReadGuids(configuration, ProtectedTenantIdsKey);
        if (protectedTenants is null || !exempt.IsSubsetOf(protectedTenants))
            return (null, "not_protected_tenant");
        return exempt.Contains(Guid.Empty) ? (null, "global_tenant") : (exempt, null);
    }

    private static HashSet<Guid>? ReadGuids(IConfiguration configuration, string key)
    {
        var values = configuration.GetSection(key).GetChildren().Select(c => c.Value).ToList();
        var result = new HashSet<Guid>();
        foreach (var value in values)
        {
            if (!Guid.TryParseExact(value, "D", out var id))
                return null;
            result.Add(id);
        }
        return result;
    }
}

/// <summary>
/// ZH-PLATFORM-F3 — modalidad efectiva del proceso. Nace con la configuración (fail-closed: una
/// configuración inválida o ManagedSaaS se trata como ManagedSaaS) y la fija
/// <see cref="DeploymentModeGuard"/> al arrancar con la marca persistente. Singleton e inmutable tras
/// la inicialización.
/// </summary>
public sealed class DeploymentModeProvider : IDeploymentModeProvider
{
    private volatile State _state;

    public DeploymentModeProvider(IConfiguration configuration)
    {
        var configured = DeploymentModeConfiguration.ReadMode(configuration);
        var mode = configured.Mode == DeploymentMode.Standalone || !configured.Present
            ? DeploymentMode.Standalone
            : DeploymentMode.ManagedSaaS;
        var (contingency, _) = DeploymentModeConfiguration.ReadContingency(configuration);
        var (exempt, _) = DeploymentModeConfiguration.ReadExemptTenants(configuration);
        _state = new State(
            mode,
            contingency ?? TimeSpan.Zero,
            exempt ?? new HashSet<Guid>()
        );
    }

    public DeploymentMode Mode => _state.Mode;
    public TimeSpan Contingency => _state.Contingency;
    public IReadOnlySet<Guid> ExemptTenantIds => _state.Exempt;

    internal void Initialize(DeploymentMode mode, TimeSpan contingency, IReadOnlySet<Guid> exempt) =>
        _state = new State(mode, contingency, exempt);

    private sealed record State(DeploymentMode Mode, TimeSpan Contingency, IReadOnlySet<Guid> Exempt);
}

/// <summary>
/// ZH-PLATFORM-F3 — resuelve la modalidad al arrancar (API y worker, tras las migraciones) contra la
/// marca persistente <c>deployment_mode_state</c>:
/// <list type="table">
/// <item>ausente o Standalone, sin marca → Standalone (comportamiento actual).</item>
/// <item>ManagedSaaS sin marca → escribe la marca → ManagedSaaS.</item>
/// <item>ManagedSaaS con marca → ManagedSaaS.</item>
/// <item>ausente o inválida con marca → ManagedSaaS y log crítico: nunca baja a Standalone.</item>
/// <item>Standalone con marca → no arranca (conflicto explícito; solo lo resuelve
/// <c>deployment-mode-release</c>).</item>
/// <item>inválida sin marca → no arranca.</item>
/// </list>
/// En ManagedSaaS una contingencia o exención inválida impide arrancar: son decisiones de
/// infraestructura y no se sustituyen por valores por defecto.
/// </summary>
public sealed class DeploymentModeGuard
{
    public const string ReleaseCommand = "deployment-mode-release";

    private readonly ErpDbContext _db;
    private readonly DeploymentModeProvider _provider;
    private readonly IConfiguration _configuration;
    private readonly ILogger _logger;
    private readonly TimeProvider _clock;

    public DeploymentModeGuard(
        ErpDbContext db,
        DeploymentModeProvider provider,
        IConfiguration configuration,
        ILoggerFactory loggerFactory,
        TimeProvider clock
    )
    {
        _db = db;
        _provider = provider;
        _configuration = configuration;
        _clock = clock;
        _logger = loggerFactory.CreateLogger(IntegrationAuditLog.Category);
    }

    public async Task<DeploymentMode> EnsureAsync(string host, CancellationToken cancellationToken = default)
    {
        var configured = DeploymentModeConfiguration.ReadMode(_configuration);
        var stored = await _db.DeploymentModeStates.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        // Una marca liberada (Standalone) se conserva como evidencia, pero ya no fija la modalidad.
        var marker = stored?.Mode == DeploymentMode.ManagedSaaS ? stored : null;

        DeploymentMode mode;
        if (marker is not null)
        {
            if (configured.Mode == DeploymentMode.Standalone)
            {
                IntegrationAuditLog.DeploymentModeMismatch(_logger, configured.ToString(), marker.Mode.ToString(), "refuse_start");
                throw new InvalidOperationException(
                    $"{DeploymentModeConfiguration.ModeKey}=Standalone, pero esta base de datos está marcada como ManagedSaaS. "
                        + $"Solo la operación fuera de línea '{ReleaseCommand}' del propietario de infraestructura puede liberarla."
                );
            }
            if (configured.Mode != DeploymentMode.ManagedSaaS)
                IntegrationAuditLog.DeploymentModeMismatch(_logger, configured.ToString(), marker.Mode.ToString(), "keep_managed_saas");
            mode = DeploymentMode.ManagedSaaS;
        }
        else if (configured.IsInvalid)
        {
            IntegrationAuditLog.DeploymentModeMismatch(_logger, configured.ToString(), "none", "refuse_start");
            throw new InvalidOperationException(
                $"{DeploymentModeConfiguration.ModeKey} no es válido: use exactamente 'Standalone' o 'ManagedSaaS'."
            );
        }
        else if (configured.Mode == DeploymentMode.ManagedSaaS)
        {
            await _db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO deployment_mode_state (id, mode, locked_at_utc, locked_by)
                VALUES ({DeploymentModeState.SingletonId}, {DeploymentMode.ManagedSaaS.ToString()}, {_clock.GetUtcNow().UtcDateTime}, {host})
                ON CONFLICT (id) DO UPDATE SET mode = EXCLUDED.mode, locked_at_utc = EXCLUDED.locked_at_utc,
                    locked_by = EXCLUDED.locked_by
                WHERE deployment_mode_state.mode <> EXCLUDED.mode
                """,
                cancellationToken
            );
            mode = DeploymentMode.ManagedSaaS;
        }
        else
        {
            mode = DeploymentMode.Standalone;
        }

        var contingency = TimeSpan.Zero;
        IReadOnlySet<Guid> exempt = new HashSet<Guid>();
        if (mode == DeploymentMode.ManagedSaaS)
        {
            var (contingencyValue, contingencyError) = DeploymentModeConfiguration.ReadContingency(_configuration);
            if (contingencyError is not null)
                throw new InvalidOperationException(
                    $"{DeploymentModeConfiguration.ContingencyHoursKey} inválido ({contingencyError}): entero entre 0 y 168."
                );
            var (exemptValue, exemptError) = DeploymentModeConfiguration.ReadExemptTenants(_configuration);
            if (exemptError is not null)
                throw new InvalidOperationException(
                    $"{DeploymentModeConfiguration.ExemptTenantIdsKey} inválido ({exemptError}): cada tenant exento debe figurar en {DeploymentModeConfiguration.ProtectedTenantIdsKey}."
                );
            contingency = contingencyValue!.Value;
            exempt = exemptValue!;
        }

        _provider.Initialize(mode, contingency, exempt);
        IntegrationAuditLog.DeploymentModeResolved(
            _logger,
            mode.ToString(),
            configured.ToString(),
            marker?.Mode.ToString() ?? (mode == DeploymentMode.ManagedSaaS ? "created" : "none"),
            contingency.TotalHours,
            exempt.Count
        );
        return mode;
    }

    /// <summary>
    /// Operación explícita fuera de línea (<c>deployment-mode-release</c>): libera la marca ManagedSaaS
    /// (la fila se conserva con modo Standalone, quién y cuándo; nunca se borra). No es accesible desde
    /// la API; la ejecuta el propietario de infraestructura con confirmación.
    /// </summary>
    public async Task<bool> ReleaseAsync(string releasedBy, CancellationToken cancellationToken = default)
    {
        var marker = await _db.DeploymentModeStates.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (marker is null || marker.Mode != DeploymentMode.ManagedSaaS)
            return false;
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE deployment_mode_state
            SET mode = {DeploymentMode.Standalone.ToString()}, locked_at_utc = {_clock.GetUtcNow().UtcDateTime}, locked_by = {releasedBy}
            WHERE id = {DeploymentModeState.SingletonId}
            """,
            cancellationToken
        );
        IntegrationAuditLog.DeploymentModeReleased(_logger, marker.Mode.ToString(), releasedBy, _clock.GetUtcNow().UtcDateTime);
        return true;
    }
}
