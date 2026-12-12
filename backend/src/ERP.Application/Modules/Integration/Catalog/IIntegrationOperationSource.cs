namespace ERP.Application.Modules.Integration.Catalog;

/// <summary>
/// ZH-PLATFORM-F1 — operación HTTP real del ERP: método, plantilla de ruta, acción que la atiende
/// (<c>Controller.Action</c>) y claves de permiso exigidas por sus políticas <c>perm:*</c>.
/// </summary>
public sealed record IntegrationOperationDescriptor(
    string HttpMethod,
    string Route,
    string Handler,
    IReadOnlyList<string> PermissionKeys
);

/// <summary>
/// ZH-PLATFORM-F3 — acción de controlador real (con o sin política <c>perm:*</c>): base de la cobertura
/// del cumplimiento comercial. <see cref="PermissionKeys"/> vacío = acción protegida solo por sesión,
/// anónima o con otra política.
/// </summary>
public sealed record EndpointActionDescriptor(
    string Handler,
    IReadOnlyList<string> HttpMethods,
    string Route,
    IReadOnlyList<string> PermissionKeys
);

/// <summary>
/// Puerto de lectura de las operaciones HTTP protegidas por permiso. La implementación vive en la
/// capa API (metadatos de enrutamiento de ASP.NET Core), de modo que el catálogo refleja los
/// endpoints realmente expuestos sin mantener una lista paralela. Sin acceso a datos.
/// </summary>
public interface IIntegrationOperationSource
{
    IReadOnlyList<IntegrationOperationDescriptor> GetOperations();

    /// <summary>
    /// ZH-PLATFORM-F3 — todas las acciones de controlador con ruta de atributo, de la misma fuente que
    /// <see cref="GetOperations"/> (incluidas las que no declaran <c>perm:*</c>).
    /// </summary>
    IReadOnlyList<EndpointActionDescriptor> GetActions();
}
