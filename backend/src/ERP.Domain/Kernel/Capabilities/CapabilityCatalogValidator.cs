using System.Text.RegularExpressions;
using ERP.Domain.Kernel.Navigation;

namespace ERP.Domain.Kernel.Capabilities;

/// <summary>
/// ZH-PLATFORM-F1 — reglas de integridad del catálogo funcional (capacidades ↔ módulos ↔
/// pantallas ↔ permisos). Función pura: recibe las piezas del <see cref="KernelRegistry"/> (o
/// datos sintéticos en pruebas) y devuelve las violaciones. No se ejecuta en el arranque ni en
/// ninguna petición: las pruebas del Kernel la exigen vacía, de modo que el comportamiento en
/// tiempo de ejecución del ERP no cambia.
/// </summary>
public static partial class CapabilityCatalogValidator
{
    [GeneratedRegex("^[a-z]+(-[a-z]+)*\\.[a-z]+(-[a-z]+)*$")]
    private static partial Regex KeyPattern();

    [GeneratedRegex("^[A-Z][A-Za-z0-9]*(\\.[A-Z][A-Za-z0-9]*)?$")]
    private static partial Regex HandlerPattern();

    public static bool IsValidKey(string key) => KeyPattern().IsMatch(key);

    public static bool IsValidHandler(string handler) => HandlerPattern().IsMatch(handler);

    public static IReadOnlyList<string> Validate(
        IReadOnlyList<ModuleDefinition> modules,
        IReadOnlyList<NavigationItemDefinition> navigation,
        IReadOnlyList<string> permissions,
        IReadOnlyList<CapabilityDefinition> capabilities
    )
    {
        var errors = new List<string>();
        var moduleCodes = modules.Select(m => m.Code).ToHashSet(StringComparer.Ordinal);
        var permissionSet = permissions.ToHashSet(StringComparer.Ordinal);

        foreach (var dup in capabilities.GroupBy(c => c.Key).Where(g => g.Count() > 1))
            errors.Add($"Clave de capacidad duplicada: {dup.Key}");

        var byKey = capabilities
            .GroupBy(c => c.Key, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        var screensByCapability = navigation
            .Where(n => n.PermissionKey is not null && n.FeatureKey is not null)
            .ToLookup(n => n.FeatureKey!, StringComparer.Ordinal);

        foreach (var c in capabilities)
        {
            if (!IsValidKey(c.Key))
                errors.Add($"{c.Key}: la clave no cumple la convención modulo.area");
            else if (!moduleCodes.Contains(c.ModuleCode))
                errors.Add($"{c.Key}: el módulo '{c.ModuleCode}' no existe en el Kernel");

            if (string.IsNullOrWhiteSpace(c.Label))
                errors.Add($"{c.Key}: sin etiqueta");

            foreach (var dep in c.Requires.Concat(c.Conditional))
            {
                if (dep == c.Key)
                    errors.Add($"{c.Key}: depende de sí misma");
                else if (!byKey.TryGetValue(dep, out var target))
                    errors.Add($"{c.Key}: depende de la capacidad inexistente '{dep}'");
                else if (c.Kind != CapabilityKind.Commercial && target.Kind == CapabilityKind.Commercial)
                    errors.Add(
                        $"{c.Key}: una capacidad {c.Kind} no puede depender de la capacidad comercial '{dep}'"
                    );
            }

            foreach (var dep in c.Requires.Intersect(c.Conditional, StringComparer.Ordinal))
                errors.Add($"{c.Key}: '{dep}' figura como obligatoria y condicional");

            foreach (var perm in c.OperationPermissionKeys)
                if (!permissionSet.Contains(perm))
                    errors.Add($"{c.Key}: permiso de operación inexistente '{perm}'");

            var hasScreens = screensByCapability[c.Key].Any();
            if (c.Kind == CapabilityKind.InternalProcess)
            {
                if (hasScreens)
                    errors.Add($"{c.Key}: un proceso interno no puede tener pantallas");
                if (c.OperationPermissionKeys.Count > 0)
                    errors.Add($"{c.Key}: un proceso interno no expone permisos de operación");
                if (c.EvidenceTypes.Count == 0)
                    errors.Add($"{c.Key}: un proceso interno debe declarar tipos de evidencia");
            }
            else if (!hasScreens)
            {
                errors.Add($"{c.Key}: una capacidad {c.Kind} debe tener al menos una pantalla");
            }
        }

        foreach (var item in navigation)
        {
            if (item.PermissionKey is null)
            {
                if (item.FeatureKey is not null || item.RequiresExternalEntitlement)
                    errors.Add($"{item.RoutePath}: un contenedor no lleva FeatureKey ni RequiresExternalEntitlement");
                continue;
            }

            if (item.FeatureKey is null)
            {
                errors.Add($"{item.RoutePath}: pantalla sin FeatureKey");
                continue;
            }

            if (!byKey.TryGetValue(item.FeatureKey, out var capability))
            {
                errors.Add($"{item.RoutePath}: FeatureKey inexistente '{item.FeatureKey}'");
                continue;
            }

            var expected = capability.Kind == CapabilityKind.Commercial;
            if (item.RequiresExternalEntitlement != expected)
                errors.Add(
                    $"{item.RoutePath}: RequiresExternalEntitlement debe ser {expected} para la capacidad {capability.Kind} '{capability.Key}'"
                );
        }

        foreach (var c in capabilities.Where(c => c.Handlers.Count + c.SharedHandlers.Count > 0))
        {
            if (c.Kind == CapabilityKind.InternalProcess)
                errors.Add($"{c.Key}: un proceso interno no declara acciones HTTP");
            foreach (var handler in c.Handlers.Concat(c.SharedHandlers).Where(h => !IsValidHandler(h)))
                errors.Add($"{c.Key}: acción HTTP '{handler}' no cumple Controlador o Controlador.Accion");
        }

        // Una acción compartida se declara en al menos dos capacidades y nunca también como propia.
        var exclusiveHandlers = capabilities.SelectMany(c => c.Handlers).ToHashSet(StringComparer.Ordinal);
        foreach (
            var shared in capabilities
                .SelectMany(c => c.SharedHandlers.Select(h => (Handler: h, c.Key)))
                .GroupBy(x => x.Handler, StringComparer.Ordinal)
        )
        {
            if (shared.Count() < 2)
                errors.Add($"Acción HTTP compartida '{shared.Key}' declarada en una sola capacidad: {shared.First().Key}");
            if (exclusiveHandlers.Contains(shared.Key))
                errors.Add($"Acción HTTP '{shared.Key}' declarada a la vez como propia y como compartida");
        }

        foreach (
            var dup in capabilities
                .SelectMany(c => c.Handlers.Select(h => (Handler: h, c.Key)))
                .GroupBy(x => x.Handler, StringComparer.Ordinal)
                .Where(g => g.Count() > 1)
        )
            errors.Add($"Acción HTTP '{dup.Key}' declarada en varias capacidades: {string.Join(", ", dup.Select(x => x.Key))}");

        ValidateCommercialExceptions(capabilities, errors);

        foreach (var cycle in FindCycles(byKey))
            errors.Add($"Dependencia cíclica: {cycle}");

        return errors;
    }

    /// <summary>
    /// ZH-PLATFORM-F3 — acciones de sesión y excepciones de capacidad limitada: solo en capacidades
    /// comerciales, con formato válido, sin repetir una acción en dos listas de la misma capacidad y sin
    /// declarar como acción de sesión una que ya es evidencia F1 (propia o compartida). La existencia
    /// real de cada acción y su pertenencia a la capacidad las verifica la prueba de cobertura de la API.
    /// </summary>
    private static void ValidateCommercialExceptions(
        IReadOnlyList<CapabilityDefinition> capabilities,
        List<string> errors
    )
    {
        var f1Handlers = capabilities
            .SelectMany(c => c.Handlers.Concat(c.SharedHandlers))
            .ToHashSet(StringComparer.Ordinal);

        foreach (var c in capabilities)
        {
            var lists = new (string Name, IReadOnlyList<string> Handlers)[]
            {
                ("SessionHandlersCsv", c.SessionHandlers),
                ("HistoryHandlersCsv", c.HistoryHandlers),
                ("ContinuityHandlersCsv", c.ContinuityHandlers),
                ("CorrectionHandlersCsv", c.CorrectionHandlers),
            };
            if (c.Kind != CapabilityKind.Commercial && lists.Any(l => l.Handlers.Count > 0))
                errors.Add($"{c.Key}: solo una capacidad comercial declara acciones de sesión o excepciones comerciales");

            foreach (var (name, handlers) in lists)
            foreach (var handler in handlers.Where(h => !IsValidHandler(h)))
                errors.Add($"{c.Key}: {name} '{handler}' no cumple Controlador o Controlador.Accion");

            foreach (var handler in c.SessionHandlers.Where(f1Handlers.Contains))
                errors.Add($"{c.Key}: la acción de sesión '{handler}' ya es evidencia F1 (HandlersCsv/SharedHandlersCsv)");

            foreach (
                var dup in c.LimitedAccessHandlers
                    .GroupBy(h => h, StringComparer.Ordinal)
                    .Where(g => g.Count() > 1)
            )
                errors.Add($"{c.Key}: '{dup.Key}' figura en más de una lista de excepciones comerciales");
        }
    }

    private static List<string> FindCycles(
        IReadOnlyDictionary<string, CapabilityDefinition> byKey
    )
    {
        var state = new Dictionary<string, int>(StringComparer.Ordinal); // 1 = en curso, 2 = cerrado
        var path = new List<string>();
        var cycles = new List<string>();

        void Visit(string key)
        {
            state[key] = 1;
            path.Add(key);
            var capability = byKey[key];
            foreach (
                var dep in capability
                    .Requires.Concat(capability.Conditional)
                    .Where(byKey.ContainsKey)
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(d => d, StringComparer.Ordinal)
            )
            {
                state.TryGetValue(dep, out var s);
                if (s == 1)
                    cycles.Add(string.Join(" → ", path.SkipWhile(p => p != dep).Append(dep)));
                else if (s == 0)
                    Visit(dep);
            }
            path.RemoveAt(path.Count - 1);
            state[key] = 2;
        }

        foreach (var key in byKey.Keys.OrderBy(k => k, StringComparer.Ordinal))
            if (!state.ContainsKey(key))
                Visit(key);

        return cycles;
    }
}
