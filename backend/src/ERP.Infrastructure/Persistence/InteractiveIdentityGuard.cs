using ERP.Domain.Access.Entities;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Persistence;

/// <summary>
/// ZH-PLATFORM-F5-B1 — punto central de persistencia de credenciales y accesos interactivos: refresh tokens
/// (login, login global, refresh, reautenticación, cambio de empresa, modo operador), <c>UserSession</c>,
/// membresías y roles globales nunca se persisten para una identidad de servicio. Complementa la exclusión
/// de las búsquedas interactivas (<c>AccessRepository.GetUserByUsernameAsync</c>/<c>GetUserByEmailAsync</c>)
/// y el invariante de contraseña de <see cref="IdentityUser"/>; un intento es un error de programación o un
/// ataque, por eso falla cerrado con excepción y no con una respuesta de negocio.
/// </summary>
internal static class InteractiveIdentityGuard
{
    public static async Task EnsureNotServiceAsync(
        ErpDbContext db,
        Guid userId,
        CancellationToken cancellationToken
    )
    {
        var tracked = db.IdentityUsers.Local.FirstOrDefault(u => u.Id == userId);
        var isService = tracked is not null
            ? tracked.IsService
            : await db.IdentityUsers.AnyAsync(
                u => u.Id == userId && u.Kind == IdentityUserKind.Service,
                cancellationToken
            );
        if (isService)
            throw new InvalidOperationException(
                "Una identidad de servicio no recibe sesiones, tokens, membresías ni roles globales fuera de su aprovisionamiento protegido."
            );
    }
}
