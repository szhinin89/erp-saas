namespace ERP.Application.Access.DTOs;

/// <summary>
/// ADMIN-PERMISSIONS-SSOT-KERNEL-02 / NAV-HIERARCHY-UNIFY-01 — catálogo de permisos asignables,
/// derivado 100% de <see cref="ERP.Domain.Kernel.KernelRegistry"/> (mismo origen que el menú
/// server-driven, sin catálogo paralelo). Jerarquía de 4 niveles: Grupo (módulo) → Categoría →
/// Pantalla → Acciones, igual que el árbol que arma <c>NavigationBuilder</c> para el menú —
/// <see cref="PermissionCatalogCategoryDto"/> se deriva de los mismos ítems contenedor
/// (<c>ParentItemId == null</c>, sin <c>Permission</c> propio) que ya agrupan visualmente el
/// menú lateral. <c>LabelKey</c> en grupo/categoría/ítem sigue el mismo patrón que
/// <c>SessionMenuGroupDto</c>/<c>SessionMenuItemDto</c> — el frontend ya sabe traducirlo vía
/// <c>t()</c>. Las acciones (<see cref="PermissionCatalogActionDto"/>) sí llevan texto plano
/// (no hay infraestructura i18n por verbo de permiso).
/// </summary>
public sealed record PermissionCatalogDto(IReadOnlyList<PermissionCatalogGroupDto> Groups);

public sealed record PermissionCatalogGroupDto(
    string Code,
    string LabelKey,
    int SortOrder,
    IReadOnlyList<PermissionCatalogCategoryDto> Categories
);

public sealed record PermissionCatalogCategoryDto(
    Guid Id,
    string LabelKey,
    int SortOrder,
    IReadOnlyList<PermissionCatalogItemDto> Items
);

/// <summary>
/// <see cref="FeatureKey"/>/<see cref="RequiresExternalEntitlement"/>: capacidad del catálogo F1 de la
/// pantalla. ZH-PLATFORM-F3: <see cref="CommercialAccess"/> (<c>full</c>, <c>limited</c> o <c>none</c>)
/// refleja el techo comercial del tenant; en Standalone o en un tenant exento siempre es <c>full</c>.
/// El catálogo no oculta pantallas: una asignación conservada de una capacidad no disponible sigue
/// visible, pero no puede concederse de nuevo (<see cref="PermissionCatalogActionDto.CommerciallyAssignable"/>).
/// </summary>
public sealed record PermissionCatalogItemDto(
    Guid Id,
    string LabelKey,
    string Route,
    string Permission,
    int SortOrder,
    IReadOnlyList<PermissionCatalogActionDto> Actions,
    string? FeatureKey = null,
    bool RequiresExternalEntitlement = false,
    string CommercialAccess = "full"
);

/// <summary>
/// <see cref="CommerciallyAssignable"/> (ZH-PLATFORM-F3): false si el techo comercial del tenant no
/// admite conceder este permiso; revocarlo siempre está permitido.
/// </summary>
public sealed record PermissionCatalogActionDto(
    string Code,
    string Label,
    string Description,
    int SortOrder,
    bool CommerciallyAssignable = true
);
