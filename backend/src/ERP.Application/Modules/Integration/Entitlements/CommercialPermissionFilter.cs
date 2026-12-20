using ERP.Application.Modules.Session.DTOs;

namespace ERP.Application.Modules.Integration.Entitlements;

/// <summary>
/// ZH-PLATFORM-F3 — aplica el techo comercial a las claves de permiso que se exponen a la interfaz
/// (sesión y permisos propios). Sin restricción (Standalone o tenant exento) no cambia nada: el Admin
/// conserva <c>*</c>. Con techo, el comodín del Admin se sustituye por la lista concreta de permisos que
/// el techo admite, y la de un usuario con perfil se filtra; las asignaciones RBAC no se modifican.
/// </summary>
public static class CommercialPermissionFilter
{
    public const string Wildcard = "*";

    public static IReadOnlyList<string> Apply(
        IReadOnlyList<string> keys,
        CommercialEntitlementSnapshot snapshot,
        ICommercialAccessEvaluator commercial
    )
    {
        if (snapshot.IsUnrestricted)
            return keys;

        var policy = commercial.Policy;
        return keys.Contains(Wildcard, StringComparer.Ordinal)
            ? policy.AllowedPermissions(snapshot)
            : keys.Where(k => policy.IsPermissionAllowed(k, snapshot)).ToList();
    }

    public static SessionCommercialDto ToSession(CommercialEntitlementSnapshot snapshot) =>
        new(TenantEntitlementStatusMapper.StateName(snapshot.State), snapshot.AllowsNewOperations);
}
