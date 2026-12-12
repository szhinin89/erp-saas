using System.Security.Cryptography;
using System.Text.Json;
using ERP.Domain.Kernel.Capabilities;
using ERP.Domain.Kernel.Navigation;

namespace ERP.Application.Modules.Integration.Catalog;

/// <summary>
/// ZH-PLATFORM-F1 — proyección pura del catálogo funcional al contrato v1. Recibe las piezas del
/// <see cref="ERP.Domain.Kernel.KernelRegistry"/> y las operaciones HTTP reales; no accede a datos,
/// no consulta estados comerciales ni depende de ZH Platform. Mismo input ⇒ mismo JSON y mismo
/// fingerprint (orden ordinal explícito en todas las colecciones).
/// </summary>
public static class IntegrationCatalogBuilder
{
    /// <summary>Versión del contrato; un cambio incompatible exige una versión nueva.</summary>
    public const string ContractVersion = "1.0";

    private const string FingerprintPrefix = "sha256:";

    public const string AccreditedResolution = "accredited";
    public const string InferredResolution = "inferred";
    public const string SharedResolution = "shared";
    public const string AmbiguousResolution = "ambiguous";
    public const string UnresolvedResolution = "unresolved";

    private static readonly JsonSerializerOptions FingerprintJson = new(JsonSerializerDefaults.Web);

    public static IntegrationCatalogDto Build(
        IReadOnlyList<ModuleDefinition> modules,
        IReadOnlyList<NavigationItemDefinition> navigation,
        IReadOnlyList<CapabilityDefinition> capabilities,
        IReadOnlyList<IntegrationOperationDescriptor> operations
    )
    {
        var ordinal = StringComparer.Ordinal;
        var moduleOrder = modules
            .GroupBy(m => m.Code, ordinal)
            .ToDictionary(g => g.Key, g => g.First().SortOrder, ordinal);
        int ModuleSort(string code) =>
            moduleOrder.TryGetValue(code, out var sort) ? sort : int.MaxValue;

        var moduleDtos = modules
            .OrderBy(m => m.SortOrder)
            .ThenBy(m => m.Code, ordinal)
            .Select(m => new IntegrationCatalogModuleDto(m.Code, $"app.nav.group.{m.Code}", m.SortOrder))
            .ToList();

        var orderedNavigation = navigation
            .OrderBy(n => ModuleSort(n.GroupCode))
            .ThenBy(n => n.GroupCode, ordinal)
            .ThenBy(n => n.RoutePath, ordinal)
            .ToList();

        var categoryDtos = orderedNavigation
            .Where(n => n.PermissionKey is null)
            .Select(n => new IntegrationCatalogCategoryDto(
                n.Id,
                n.GroupCode,
                n.ParentItemId,
                n.LabelKey,
                n.Label,
                n.SortOrder
            ))
            .ToList();

        var screenDtos = orderedNavigation
            .Where(n => n.PermissionKey is not null)
            .Select(n => new IntegrationCatalogScreenDto(
                n.Id,
                n.GroupCode,
                n.ParentItemId,
                n.RoutePath,
                n.LabelKey,
                n.Label,
                n.SortOrder,
                n.FeatureKey,
                n.RequiresExternalEntitlement,
                n.PermissionKey!,
                Sorted(n.RelatedActionPermissionKeys ?? Array.Empty<string>())
                    .Where(k => k != n.PermissionKey)
                    .ToList()
            ))
            .ToList();

        // Capacidad → pantallas/permisos y permiso → pantallas, derivados de las pantallas.
        var capabilityPermissions = capabilities
            .GroupBy(c => c.Key, ordinal)
            .ToDictionary(
                g => g.Key,
                g => new SortedSet<string>(g.First().OperationPermissionKeys, ordinal),
                ordinal
            );
        var capabilityScreens = capabilityPermissions.Keys.ToDictionary(
            k => k,
            _ => new List<Guid>(),
            ordinal
        );
        var permissionScreens = new Dictionary<string, List<Guid>>(ordinal);

        foreach (var screen in screenDtos)
        {
            var screenPermissions = screen.ActionPermissions.Prepend(screen.AccessPermission).ToList();
            foreach (var key in screenPermissions)
                Bucket(permissionScreens, key).Add(screen.Id);

            if (screen.Capability is null || !capabilityPermissions.TryGetValue(screen.Capability, out var set))
                continue;
            set.UnionWith(screenPermissions);
            capabilityScreens[screen.Capability].Add(screen.Id);
        }

        var permissionCapabilities = new Dictionary<string, SortedSet<string>>(ordinal);
        foreach (var (capability, keys) in capabilityPermissions)
        {
            foreach (var key in keys)
            {
                if (!permissionCapabilities.TryGetValue(key, out var caps))
                    permissionCapabilities[key] = caps = new SortedSet<string>(ordinal);
                caps.Add(capability);
            }
        }

        var declaredHandlers = capabilities
            .SelectMany(c => c.Handlers.Select(h => (Handler: h, c.Key)))
            .GroupBy(x => x.Handler, ordinal)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Key).OrderBy(k => k, ordinal).First(), ordinal);
        var sharedHandlers = capabilities
            .SelectMany(c => c.SharedHandlers.Select(h => (Handler: h, c.Key)))
            .GroupBy(x => x.Handler, ordinal)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Key).ToHashSet(ordinal), ordinal);

        var operationDtos = operations
            .Select(o =>
            {
                var keys = Sorted(o.PermissionKeys);
                var candidates = keys.SelectMany(k =>
                        permissionCapabilities.TryGetValue(k, out var c) ? c : Enumerable.Empty<string>()
                    )
                    .Distinct(ordinal)
                    .OrderBy(c => c, ordinal)
                    .ToList();
                var (functional, shared, resolution) = Resolve(o.Handler, candidates, declaredHandlers, sharedHandlers);
                var method = o.HttpMethod.ToUpperInvariant();
                var route = "/" + o.Route.TrimStart('/');
                return new IntegrationCatalogOperationDto(
                    $"{method} {route}",
                    method,
                    route,
                    o.Handler,
                    keys,
                    functional,
                    shared,
                    candidates.Where(c => c != functional && !shared.Contains(c, StringComparer.Ordinal)).ToList(),
                    resolution
                );
            })
            .GroupBy(o => o.Id, ordinal)
            .Select(g => g.OrderBy(o => o.Handler, ordinal).First())
            .OrderBy(o => o.Route, ordinal)
            .ThenBy(o => o.HttpMethod, ordinal)
            .ToList();

        var permissionOperations = new Dictionary<string, List<string>>(ordinal);
        foreach (var op in operationDtos)
        {
            foreach (var key in op.Permissions)
                Bucket(permissionOperations, key).Add(op.Id);
        }

        // Solo permisos en uso (pantallas, capacidades u operaciones reales): las constantes del
        // registro sin ningún uso no se publican.
        var permissionDtos = permissionScreens
            .Keys
            .Concat(permissionCapabilities.Keys)
            .Concat(permissionOperations.Keys)
            .Distinct(ordinal)
            .OrderBy(k => k, ordinal)
            .Select(key =>
            {
                var screens = permissionScreens.TryGetValue(key, out var s) ? s : new List<Guid>();
                var caps = permissionCapabilities.TryGetValue(key, out var c)
                    ? c.ToList()
                    : new List<string>();
                var ops = permissionOperations.TryGetValue(key, out var o) ? o : new List<string>();
                return new IntegrationCatalogPermissionDto(
                    key,
                    screens.Distinct().ToList(),
                    caps,
                    ops,
                    screens.Distinct().Count() > 1,
                    caps.Count > 1
                );
            })
            .ToList();

        var capabilityDtos = capabilities
            .GroupBy(c => c.Key, ordinal)
            .Select(g => g.First())
            .OrderBy(c => c.Key, ordinal)
            .Select(c => new IntegrationCatalogCapabilityDto(
                c.Key,
                c.ModuleCode,
                KindName(c.Kind),
                c.Label,
                c.Description,
                c.SortOrder,
                capabilityScreens[c.Key],
                capabilityPermissions[c.Key].ToList(),
                Sorted(c.Requires),
                Sorted(c.Conditional)
            ))
            .ToList();

        var draft = new IntegrationCatalogDto(
            ContractVersion,
            string.Empty,
            moduleDtos,
            categoryDtos,
            screenDtos,
            capabilityDtos,
            permissionDtos,
            operationDtos
        );

        return draft with { Fingerprint = ComputeFingerprint(draft) };
    }

    /// <summary>SHA-256 (hex minúsculas) del JSON del catálogo con <c>Fingerprint</c> vacío.</summary>
    public static string ComputeFingerprint(IntegrationCatalogDto catalog)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(
            catalog with { Fingerprint = string.Empty },
            FingerprintJson
        );
        return FingerprintPrefix + Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    /// <summary>
    /// Relación funcional de una operación con sus candidatas. Se busca evidencia primero para la
    /// acción exacta y luego para su controlador; en cada nivel, una declaración propia
    /// (<c>HandlersCsv</c>) acredita la capacidad y una compartida (<c>SharedHandlersCsv</c>) marca la
    /// operación como compartida, siempre restringidas a las candidatas por permisos. Una compartida que
    /// deja menos de dos propietarias candidatas nunca se convierte en acreditada: detiene la búsqueda
    /// (prevalece sobre el controlador) y la relación la deciden los permisos. Sin evidencia efectiva, una
    /// única candidata queda como inferida; varias, como ambiguas.
    /// </summary>
    private static (string? Functional, IReadOnlyList<string> Shared, string Resolution) Resolve(
        string handler,
        List<string> candidates,
        Dictionary<string, string> declaredHandlers,
        Dictionary<string, HashSet<string>> sharedHandlers
    )
    {
        var controller = handler.Split('.')[0];
        foreach (var level in new[] { handler, controller })
        {
            if (
                declaredHandlers.TryGetValue(level, out var capability)
                && candidates.Contains(capability, StringComparer.Ordinal)
            )
                return (capability, [], AccreditedResolution);

            if (sharedHandlers.TryGetValue(level, out var owners))
            {
                var shared = candidates.Where(owners.Contains).ToList();
                if (shared.Count > 1)
                    return (null, shared, SharedResolution);

                // Declarada compartida pero con menos de dos propietarias candidatas: no acredita una
                // relación exclusiva ni cede ante una declaración más general; deciden los permisos.
                return ByPermissions(candidates);
            }
        }

        return ByPermissions(candidates);
    }

    private static (string? Functional, IReadOnlyList<string> Shared, string Resolution) ByPermissions(
        List<string> candidates
    ) =>
        candidates.Count switch
        {
            1 => (candidates[0], [], InferredResolution),
            0 => (null, [], UnresolvedResolution),
            _ => (null, [], AmbiguousResolution),
        };

    public static string KindName(CapabilityKind kind) =>
        kind switch
        {
            CapabilityKind.Commercial => "commercial",
            CapabilityKind.OperationalDependency => "operationalDependency",
            CapabilityKind.InternalProcess => "internalProcess",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };

    private static List<string> Sorted(IEnumerable<string> values) =>
        values.Distinct(StringComparer.Ordinal).OrderBy(v => v, StringComparer.Ordinal).ToList();

    private static List<T> Bucket<T>(Dictionary<string, List<T>> map, string key)
    {
        if (!map.TryGetValue(key, out var list))
            map[key] = list = new List<T>();
        return list;
    }
}
