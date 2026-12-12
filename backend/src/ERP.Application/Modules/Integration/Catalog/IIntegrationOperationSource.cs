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
/// Puerto de lectura de las operaciones HTTP protegidas por permiso. La implementación vive en la
/// capa API (metadatos de enrutamiento de ASP.NET Core), de modo que el catálogo refleja los
/// endpoints realmente expuestos sin mantener una lista paralela. Sin acceso a datos.
/// </summary>
public interface IIntegrationOperationSource
{
    IReadOnlyList<IntegrationOperationDescriptor> GetOperations();
}
