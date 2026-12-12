using ERP.Application.Modules.Integration.Catalog;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Routing;

namespace ERP.API.Services;

/// <summary>
/// ZH-PLATFORM-F1 — operaciones HTTP reales protegidas por políticas <c>perm:*</c>, leídas de los
/// metadatos de enrutamiento de ASP.NET Core (<see cref="IActionDescriptorCollectionProvider"/>):
/// la misma fuente con la que el framework atiende y autoriza cada petición, sin lista paralela ni
/// persistencia. Las acciones sin política <c>perm:</c> (p. ej. integración, autenticación) no
/// forman parte del catálogo. Solo lectura; no altera políticas ni rutas.
/// <para>
/// Se registra en <c>AddErpHostCore</c> (común a API y worker) porque el handler de Application
/// que lo consume también se registra ahí. El worker no tiene MVC: recibe una colección vacía de
/// proveedores y devuelve una lista vacía (allí nunca se atiende esta consulta).
/// </para>
/// </summary>
public sealed class ActionDescriptorIntegrationOperationSource : IIntegrationOperationSource
{
    private const string PermissionPolicyPrefix = "perm:";

    private readonly IActionDescriptorCollectionProvider? _actions;

    public ActionDescriptorIntegrationOperationSource(
        IEnumerable<IActionDescriptorCollectionProvider> actions
    ) => _actions = actions.FirstOrDefault();

    public IReadOnlyList<IntegrationOperationDescriptor> GetOperations()
    {
        var operations = new List<IntegrationOperationDescriptor>();
        if (_actions is null)
            return operations;

        foreach (var action in _actions.ActionDescriptors.Items.OfType<ControllerActionDescriptor>())
        {
            var template = action.AttributeRouteInfo?.Template;
            if (string.IsNullOrWhiteSpace(template))
                continue;

            var permissions = action
                .EndpointMetadata.OfType<IAuthorizeData>()
                .Select(a => a.Policy)
                .Where(p => p is not null && p.StartsWith(PermissionPolicyPrefix, StringComparison.Ordinal))
                .Select(p => p![PermissionPolicyPrefix.Length..])
                .Distinct(StringComparer.Ordinal)
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToList();
            if (permissions.Count == 0)
                continue;

            var methods = action
                .EndpointMetadata.OfType<IHttpMethodMetadata>()
                .SelectMany(m => m.HttpMethods)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var handler = $"{action.ControllerName}.{action.ActionName}";

            foreach (var method in methods)
                operations.Add(new IntegrationOperationDescriptor(method, template, handler, permissions));
        }

        return operations;
    }

    /// <summary>
    /// ZH-PLATFORM-F3 — todas las acciones con ruta de atributo (con o sin <c>perm:*</c>), para el mapa
    /// y la cobertura del cumplimiento comercial. Misma fuente que <see cref="GetOperations"/>.
    /// </summary>
    public IReadOnlyList<EndpointActionDescriptor> GetActions()
    {
        var actions = new List<EndpointActionDescriptor>();
        if (_actions is null)
            return actions;

        foreach (var action in _actions.ActionDescriptors.Items.OfType<ControllerActionDescriptor>())
        {
            var template = action.AttributeRouteInfo?.Template;
            if (string.IsNullOrWhiteSpace(template))
                continue;

            var permissions = action
                .EndpointMetadata.OfType<IAuthorizeData>()
                .Select(a => a.Policy)
                .Where(p => p is not null && p.StartsWith(PermissionPolicyPrefix, StringComparison.Ordinal))
                .Select(p => p![PermissionPolicyPrefix.Length..])
                .Distinct(StringComparer.Ordinal)
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToList();
            var methods = action
                .EndpointMetadata.OfType<IHttpMethodMetadata>()
                .SelectMany(m => m.HttpMethods)
                .Select(m => m.ToUpperInvariant())
                .Distinct(StringComparer.Ordinal)
                .OrderBy(m => m, StringComparer.Ordinal)
                .ToList();

            actions.Add(
                new EndpointActionDescriptor(
                    $"{action.ControllerName}.{action.ActionName}",
                    methods,
                    template,
                    permissions
                )
            );
        }

        return actions;
    }
}
