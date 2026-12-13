namespace ERP.Application.Modules.Integration.Security;

/// <summary>
/// ZH-PLATFORM-F2 — identidad técnica que ejecuta la petición de integración en curso. Se resuelve del
/// token <c>IntegrationBearer</c> ya validado y de la configuración vigente del cliente. Sin identidad
/// técnica válida: <see cref="IsAuthenticated"/> es false y <see cref="Scope"/> es
/// <see cref="IntegrationAccessScope.None"/> (todo se deniega).
/// </summary>
public interface IIntegrationCallerContext
{
    bool IsAuthenticated { get; }

    /// <summary>Identificador público del cliente técnico (<c>client_id</c>); vacío sin identidad.</summary>
    string ClientId { get; }

    /// <summary>Actor técnico estable del cliente: se persiste en <c>CreatedBy</c>/<c>UpdatedBy</c>.</summary>
    Guid ActorId { get; }

    IntegrationAccessScope Scope { get; }

    /// <summary>
    /// ZH-PLATFORM-F5-A — contexto facturador configurado si la identidad vigente es <c>Financial</c>;
    /// null para cualquier otra (administrativa, humana o ausente).
    /// </summary>
    IntegrationFinancialScope? Financial => null;

    /// <summary>
    /// ZH-PLATFORM-F5-B1 (F5B1-01) — misma validación de scope que las políticas de F2/F5-A: el scope figura en
    /// el token, sigue concedido en la configuración vigente del cliente y pertenece a la familia de su tipo de
    /// identidad. False sin identidad técnica vigente.
    /// </summary>
    bool HasScope(string scope) => false;
}
