using ERP.Application.Modules.Integration.Catalog;
using ERP.Domain.Kernel.Capabilities;
using ERP.Domain.Kernel.Navigation;

namespace ERP.Application.Modules.Integration.Entitlements;

/// <summary>Origen de la regla comercial de una acción HTTP.</summary>
public enum CommercialRuleSource
{
    /// <summary>Gobernada por una dependencia operativa o proceso interno: nunca se restringe.</summary>
    NonCommercial = 0,

    /// <summary>Capacidad funcional acreditada por evidencia F1.</summary>
    Accredited = 1,

    /// <summary>Inferida por permiso exclusivo: se aplica el techo del permiso (sin evidencia funcional).</summary>
    Inferred = 2,

    /// <summary>Genuinamente compartida: basta cualquiera de sus capacidades compartidas declaradas.</summary>
    Shared = 3,

    /// <summary>Ambigua: exige todas sus candidatas comerciales (fail-closed).</summary>
    Ambiguous = 4,

    /// <summary>Permisos sin capacidad: fuera del catálogo comercial.</summary>
    Unresolved = 5,

    /// <summary>Sin <c>perm:*</c>, declarada en <c>SessionHandlersCsv</c>.</summary>
    Session = 6,

    /// <summary>Sin <c>perm:*</c>, exenta (<see cref="CommercialEnforcementExemptions"/>).</summary>
    Exempt = 7,

    /// <summary>Sin <c>perm:*</c> y sin clasificar: se deniega (la prueba de cobertura exige que no exista).</summary>
    Unclassified = 8,
}

public sealed record CommercialOperationRule(
    string Handler,
    CommercialRuleSource Source,
    IReadOnlyList<string> Capabilities
);

public enum CommercialDecisionKind
{
    Allowed = 0,

    /// <summary>Permitida como consulta histórica, continuidad o corrección de una capacidad limitada.</summary>
    AllowedLimited = 1,

    /// <summary>Ninguna capacidad que la habilita está contratada ni fue contratada.</summary>
    CapabilityUnavailable = 2,

    /// <summary>La capacidad está limitada y la acción no es una excepción comercial.</summary>
    AccessRestricted = 3,
}

public readonly record struct CommercialDecision(CommercialDecisionKind Kind, string? Capability)
{
    public bool IsAllowed => Kind is CommercialDecisionKind.Allowed or CommercialDecisionKind.AllowedLimited;

    public static readonly CommercialDecision Allow = new(CommercialDecisionKind.Allowed, null);
}

/// <summary>
/// ZH-PLATFORM-F3 — política comercial canónica de las acciones HTTP, derivada UNA vez del catálogo
/// F1 (<see cref="IntegrationCatalogBuilder"/>: misma resolución accredited/inferred/shared/ambiguous)
/// y de las declaraciones de <see cref="ERP.Domain.Kernel.KernelRegistry"/>; no mantiene otro inventario. Inmutable y sin
/// datos: la evalúa <see cref="ICommercialAccessEvaluator"/> con el snapshot del tenant.
/// <list type="bullet">
/// <item>Permiso: disponible si alguna capacidad que lo contiene es no comercial o de acceso completo,
/// o si es limitada y el permiso lo usa una de sus acciones de excepción (techo del permiso).</item>
/// <item>Acción: además del techo de permiso, su capacidad gobernante (acreditada, inferida, compartida o
/// de sesión) debe tener acceso completo, o acceso limitado y la acción figurar en sus listas de
/// consulta histórica, continuidad o corrección. Una acción compartida exige solo una de sus capacidades
/// compartidas declaradas (nunca ANY/ALL sobre todas las candidatas).</item>
/// </list>
/// </summary>
public sealed class CommercialOperationPolicy
{
    private readonly Dictionary<string, CommercialOperationRule> _rules;
    private readonly Dictionary<string, CapabilityDefinition> _capabilities;
    private readonly Dictionary<string, string[]> _permissionCapabilities;
    private readonly Dictionary<string, HashSet<string>> _limitedPermissions;
    private readonly Dictionary<string, NavigationItemDefinition> _screensByRoute;
    private readonly IReadOnlyList<string> _permissionUniverse;

    private CommercialOperationPolicy(
        Dictionary<string, CommercialOperationRule> rules,
        Dictionary<string, CapabilityDefinition> capabilities,
        Dictionary<string, string[]> permissionCapabilities,
        Dictionary<string, HashSet<string>> limitedPermissions,
        Dictionary<string, NavigationItemDefinition> screensByRoute,
        IReadOnlyList<string> permissionUniverse
    )
    {
        _rules = rules;
        _capabilities = capabilities;
        _permissionCapabilities = permissionCapabilities;
        _limitedPermissions = limitedPermissions;
        _screensByRoute = screensByRoute;
        _permissionUniverse = permissionUniverse;
    }

    public IReadOnlyDictionary<string, CommercialOperationRule> Rules => _rules;

    public static CommercialOperationPolicy Build(
        IntegrationCatalogDto catalog,
        IReadOnlyList<CapabilityDefinition> capabilities,
        IReadOnlyList<NavigationItemDefinition> navigation,
        IReadOnlyList<string> permissions,
        IReadOnlyList<EndpointActionDescriptor> actions
    )
    {
        var ordinal = StringComparer.Ordinal;
        var byKey = capabilities.ToDictionary(c => c.Key, ordinal);
        bool IsCommercial(string key) =>
            byKey.TryGetValue(key, out var c) && c.Kind == CapabilityKind.Commercial;

        var permissionCapabilities = catalog
            .Capabilities.SelectMany(c => c.Permissions.Select(p => (Permission: p, c.Key)))
            .GroupBy(x => x.Permission, ordinal)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Key).Distinct(ordinal).ToArray(), ordinal);

        var rules = new Dictionary<string, CommercialOperationRule>(ordinal);
        foreach (var op in catalog.Operations)
        {
            if (rules.ContainsKey(op.Handler))
                continue;
            rules[op.Handler] = PermissionRule(op, IsCommercial);
        }

        foreach (var action in actions.Where(a => a.PermissionKeys.Count == 0))
        {
            if (rules.ContainsKey(action.Handler))
                continue;
            var owners = capabilities
                .Where(c => c.SessionHandlers.Any(h => Matches(action.Handler, h)))
                .Select(c => c.Key)
                .OrderBy(k => k, ordinal)
                .ToList();
            rules[action.Handler] = owners.Count > 0
                ? new CommercialOperationRule(action.Handler, CommercialRuleSource.Session, owners)
                : CommercialEnforcementExemptions.TryGet(action.Handler, out _)
                    ? new CommercialOperationRule(action.Handler, CommercialRuleSource.Exempt, [])
                    : new CommercialOperationRule(action.Handler, CommercialRuleSource.Unclassified, []);
        }

        // Permisos que una capacidad limitada conserva: los de sus acciones de excepción.
        var limitedPermissions = capabilities.ToDictionary(c => c.Key, _ => new HashSet<string>(ordinal), ordinal);
        foreach (var op in catalog.Operations)
        {
            if (!rules.TryGetValue(op.Handler, out var rule))
                continue;
            foreach (var capability in rule.Capabilities)
                if (byKey.TryGetValue(capability, out var definition) && IsLimitedHandler(definition, op.Handler))
                    limitedPermissions[capability].UnionWith(op.Permissions);
        }

        var screens = navigation
            .Where(n => n.PermissionKey is not null)
            .GroupBy(n => n.RoutePath, ordinal)
            .ToDictionary(g => g.Key, g => g.First(), ordinal);

        return new CommercialOperationPolicy(
            rules,
            byKey,
            permissionCapabilities,
            limitedPermissions,
            screens,
            permissions.Distinct(ordinal).OrderBy(p => p, ordinal).ToList()
        );
    }

    private static CommercialOperationRule PermissionRule(
        IntegrationCatalogOperationDto op,
        Func<string, bool> isCommercial
    )
    {
        (CommercialRuleSource Source, IReadOnlyList<string> Caps) resolved = op.Resolution switch
        {
            IntegrationCatalogBuilder.AccreditedResolution => (CommercialRuleSource.Accredited, [op.FunctionalCapability!]),
            IntegrationCatalogBuilder.InferredResolution => (CommercialRuleSource.Inferred, [op.FunctionalCapability!]),
            IntegrationCatalogBuilder.SharedResolution => (CommercialRuleSource.Shared, op.SharedCapabilities),
            IntegrationCatalogBuilder.AmbiguousResolution => (CommercialRuleSource.Ambiguous, op.RelatedCapabilities),
            _ => (CommercialRuleSource.Unresolved, []),
        };

        // Una dependencia operativa o proceso interno entre las capacidades gobernantes la hace siempre
        // disponible (salvo la ambigua, que se evalúa solo por sus candidatas comerciales).
        if (resolved.Source is not CommercialRuleSource.Ambiguous and not CommercialRuleSource.Unresolved
            && resolved.Caps.Any(c => !isCommercial(c)))
            return new CommercialOperationRule(op.Handler, CommercialRuleSource.NonCommercial, resolved.Caps);

        return new CommercialOperationRule(
            op.Handler,
            resolved.Source,
            resolved.Source == CommercialRuleSource.Ambiguous
                ? resolved.Caps.Where(isCommercial).ToList()
                : resolved.Caps
        );
    }

    /// <summary>Entrada <c>Controlador</c> (todas sus acciones) o <c>Controlador.Accion</c> (exacta).</summary>
    public static bool Matches(string handler, string declared) =>
        declared.Contains('.', StringComparison.Ordinal)
            ? string.Equals(handler, declared, StringComparison.Ordinal)
            : handler.StartsWith(declared + ".", StringComparison.Ordinal);

    public static bool IsLimitedHandler(CapabilityDefinition capability, string handler) =>
        capability.LimitedAccessHandlers.Any(h => Matches(handler, h));

    public CommercialOperationRule? RuleFor(string handler) =>
        _rules.TryGetValue(handler, out var rule) ? rule : null;

    public CommercialDecision EvaluateOperation(string handler, CommercialEntitlementSnapshot snapshot)
    {
        if (snapshot.IsUnrestricted)
            return CommercialDecision.Allow;

        var rule = RuleFor(handler);
        if (rule is null)
            return new CommercialDecision(CommercialDecisionKind.CapabilityUnavailable, null);

        switch (rule.Source)
        {
            case CommercialRuleSource.NonCommercial:
            case CommercialRuleSource.Unresolved:
            case CommercialRuleSource.Exempt:
                return CommercialDecision.Allow;
            case CommercialRuleSource.Unclassified:
                return new CommercialDecision(CommercialDecisionKind.CapabilityUnavailable, null);
            case CommercialRuleSource.Ambiguous:
                return EvaluateAll(rule, snapshot);
            default:
                return EvaluateAny(rule, snapshot);
        }
    }

    private CommercialDecision EvaluateAny(CommercialOperationRule rule, CommercialEntitlementSnapshot snapshot)
    {
        string? limited = null;
        foreach (var key in rule.Capabilities)
        {
            if (!_capabilities.TryGetValue(key, out var capability))
                continue;
            var access = snapshot.AccessFor(capability);
            if (access == CapabilityAccess.Full)
                return CommercialDecision.Allow;
            if (access == CapabilityAccess.Limited)
            {
                if (IsLimitedHandler(capability, rule.Handler))
                    return new CommercialDecision(CommercialDecisionKind.AllowedLimited, key);
                limited ??= key;
            }
        }

        return limited is not null
            ? new CommercialDecision(CommercialDecisionKind.AccessRestricted, limited)
            : new CommercialDecision(
                CommercialDecisionKind.CapabilityUnavailable,
                rule.Capabilities.Count > 0 ? rule.Capabilities[0] : null
            );
    }

    private CommercialDecision EvaluateAll(CommercialOperationRule rule, CommercialEntitlementSnapshot snapshot)
    {
        foreach (var key in rule.Capabilities)
        {
            if (!_capabilities.TryGetValue(key, out var capability))
                continue;
            var access = snapshot.AccessFor(capability);
            if (access == CapabilityAccess.None)
                return new CommercialDecision(CommercialDecisionKind.CapabilityUnavailable, key);
            if (access == CapabilityAccess.Limited)
                return new CommercialDecision(CommercialDecisionKind.AccessRestricted, key);
        }

        return CommercialDecision.Allow;
    }

    /// <summary>Techo comercial de un permiso en tiempo de ejecución (RBAC sigue siendo obligatorio).</summary>
    public bool IsPermissionAllowed(string permission, CommercialEntitlementSnapshot snapshot)
    {
        if (snapshot.IsUnrestricted || !_permissionCapabilities.TryGetValue(permission, out var keys))
            return true;

        foreach (var key in keys)
        {
            if (!_capabilities.TryGetValue(key, out var capability))
                continue;
            var access = snapshot.AccessFor(capability);
            if (access == CapabilityAccess.Full)
                return true;
            if (access == CapabilityAccess.Limited && _limitedPermissions[key].Contains(permission))
                return true;
        }

        return false;
    }

    /// <summary>
    /// ¿Puede asignarse (concederse) el permiso a un perfil? Solo dentro de capacidades contratadas
    /// operativas o no comerciales: el acceso limitado no admite nuevas asignaciones.
    /// </summary>
    public bool IsPermissionAssignable(string permission, CommercialEntitlementSnapshot snapshot)
    {
        if (snapshot.IsUnrestricted || !_permissionCapabilities.TryGetValue(permission, out var keys))
            return true;

        return keys.Any(key =>
            _capabilities.TryGetValue(key, out var capability)
            && snapshot.AccessFor(capability) == CapabilityAccess.Full
        );
    }

    /// <summary>Universo de permisos que el techo comercial admite (para el Admin del tenant).</summary>
    public IReadOnlyList<string> AllowedPermissions(CommercialEntitlementSnapshot snapshot) =>
        _permissionUniverse.Where(p => IsPermissionAllowed(p, snapshot)).ToList();

    /// <summary>
    /// Visibilidad comercial de una pantalla (ruta): completa si su capacidad lo es; limitada solo si su
    /// permiso de acceso lo usa una consulta histórica o excepción de la capacidad. Rutas sin pantalla
    /// (contenedores) no se restringen aquí.
    /// </summary>
    public bool IsScreenAvailable(string routePath, CommercialEntitlementSnapshot snapshot)
    {
        if (snapshot.IsUnrestricted || !_screensByRoute.TryGetValue(routePath, out var screen))
            return true;
        if (screen.FeatureKey is null || !_capabilities.TryGetValue(screen.FeatureKey, out var capability))
            return true;

        return snapshot.AccessFor(capability) switch
        {
            CapabilityAccess.Full => true,
            CapabilityAccess.Limited => _limitedPermissions[capability.Key].Contains(screen.PermissionKey!),
            _ => false,
        };
    }

    /// <summary>Acceso a una capacidad por clave (desconocida → completo: no es comercial).</summary>
    public CapabilityAccess CapabilityAccessFor(string capabilityKey, CommercialEntitlementSnapshot snapshot) =>
        _capabilities.TryGetValue(capabilityKey, out var capability)
            ? snapshot.AccessFor(capability)
            : CapabilityAccess.Full;
}
