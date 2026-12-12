namespace ERP.Application.Modules.Integration.Catalog;

/// <summary>
/// ZH-PLATFORM-F1 — contrato v1 del catálogo funcional del ERP expuesto en
/// <c>GET /api/integration/v1/catalog</c>. Proyección de solo lectura de
/// <see cref="ERP.Domain.Kernel.KernelRegistry"/> y de las operaciones HTTP reales; sin datos de
/// tenants, empresas ni usuarios. Todas las colecciones tienen orden determinista y
/// <see cref="Fingerprint"/> es el SHA-256 del contenido (con <see cref="Fingerprint"/> vacío).
/// </summary>
public sealed record IntegrationCatalogDto(
    string ContractVersion,
    string Fingerprint,
    IReadOnlyList<IntegrationCatalogModuleDto> Modules,
    IReadOnlyList<IntegrationCatalogCategoryDto> Categories,
    IReadOnlyList<IntegrationCatalogScreenDto> Screens,
    IReadOnlyList<IntegrationCatalogCapabilityDto> Capabilities,
    IReadOnlyList<IntegrationCatalogPermissionDto> Permissions,
    IReadOnlyList<IntegrationCatalogOperationDto> Operations
);

/// <summary>Módulo del Kernel (<c>[Module]</c>).</summary>
public sealed record IntegrationCatalogModuleDto(string Code, string LabelKey, int SortOrder);

/// <summary>Categoría: ítem contenedor de navegación (sin permiso propio).</summary>
public sealed record IntegrationCatalogCategoryDto(
    Guid Id,
    string ModuleCode,
    Guid? ParentId,
    string LabelKey,
    string Label,
    int SortOrder
);

/// <summary>
/// Pantalla/formulario: ítem de navegación con permiso de acceso. <see cref="Capability"/> es su
/// <c>FeatureKey</c>; <see cref="RequiresExternalEntitlement"/> indica si es comercializable.
/// </summary>
public sealed record IntegrationCatalogScreenDto(
    Guid Id,
    string ModuleCode,
    Guid? CategoryId,
    string Route,
    string LabelKey,
    string Label,
    int SortOrder,
    string? Capability,
    bool RequiresExternalEntitlement,
    string AccessPermission,
    IReadOnlyList<string> ActionPermissions
);

/// <summary>
/// Capacidad. <see cref="Kind"/>: <c>commercial</c>, <c>operationalDependency</c> o
/// <c>internalProcess</c>. <see cref="Permissions"/> = permisos de sus pantallas (acceso + acciones)
/// más los permisos de operación declarados. <see cref="Requires"/> son dependencias obligatorias;
/// <see cref="Conditional"/>, dependencias que solo aplican a una modalidad de la operación.
/// </summary>
public sealed record IntegrationCatalogCapabilityDto(
    string Key,
    string ModuleCode,
    string Kind,
    string Label,
    string Description,
    int SortOrder,
    IReadOnlyList<Guid> Screens,
    IReadOnlyList<string> Permissions,
    IReadOnlyList<string> Requires,
    IReadOnlyList<string> Conditional
);

/// <summary>
/// Permiso operativo existente con sus relaciones. Se publican los permisos usados por alguna
/// pantalla, capacidad u operación real. Un permiso con más de una capacidad
/// (<see cref="SharedAcrossCapabilities"/>) no concede todas ellas (decisión F1 D02).
/// </summary>
public sealed record IntegrationCatalogPermissionDto(
    string Key,
    IReadOnlyList<Guid> Screens,
    IReadOnlyList<string> Capabilities,
    IReadOnlyList<string> Operations,
    bool SharedAcrossScreens,
    bool SharedAcrossCapabilities
);

/// <summary>
/// Operación HTTP real del ERP protegida por permisos <c>perm:*</c>. Las capacidades candidatas son
/// las que exponen en sus pantallas alguno de los permisos exigidos. <see cref="Resolution"/>:
/// <list type="bullet">
/// <item><c>accredited</c>: <see cref="FunctionalCapability"/> acreditada por evidencia declarada
/// (<c>HandlersCsv</c>, acción o controlador) entre las candidatas.</item>
/// <item><c>inferred</c>: única candidata por permiso exclusivo, sin evidencia declarada; relación
/// funcional todavía no acreditada.</item>
/// <item><c>shared</c>: operación genuinamente compartida (<c>SharedHandlersCsv</c>) por
/// <see cref="SharedCapabilities"/>; sin capacidad funcional principal.</item>
/// <item><c>ambiguous</c>: varias candidatas sin evidencia; <c>unresolved</c>: ninguna candidata.</item>
/// </list>
/// <see cref="RelatedCapabilities"/>: candidatas restantes, relacionadas solo indirectamente por
/// permisos compartidos o adicionales. Ninguna de estas relaciones es una regla de autorización: el
/// acceso depende solo de los permisos RBAC; el cumplimiento comercial (ANY/ALL) es F3.
/// </summary>
public sealed record IntegrationCatalogOperationDto(
    string Id,
    string HttpMethod,
    string Route,
    string Handler,
    IReadOnlyList<string> Permissions,
    string? FunctionalCapability,
    IReadOnlyList<string> SharedCapabilities,
    IReadOnlyList<string> RelatedCapabilities,
    string Resolution
);
