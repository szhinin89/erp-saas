using ERP.Application.Modules.Integration.Security;
using ERP.Infrastructure.Integration;

namespace ERP.API.Integration;

/// <summary>
/// ZH-PLATFORM-F2 — <see cref="IIntegrationCallerContext"/> de la petición HTTP: identidad técnica del
/// token <c>IntegrationBearer</c> ya validado, revalidada contra la configuración vigente. Cualquier otra
/// identidad (sesión humana, anónimo, cliente revocado) obtiene <see cref="IntegrationAccessScope.None"/>.
/// </summary>
public sealed class HttpIntegrationCallerContext : IIntegrationCallerContext
{
    private readonly IntegrationClient? _client;
    private readonly IntegrationClientRegistry _registry;
    private readonly System.Security.Claims.ClaimsPrincipal? _principal;

    public HttpIntegrationCallerContext(
        IHttpContextAccessor httpContextAccessor,
        IntegrationClientRegistry registry
    )
    {
        _registry = registry;
        var user = httpContextAccessor.HttpContext?.User;
        if (user?.Identity?.IsAuthenticated == true
            && user.Identity.AuthenticationType == IntegrationTokenConstants.AuthenticationScheme)
        {
            var check = registry.Check(user);
            _client = check.IsValid ? check.Client : null;
            _principal = _client is null ? null : user;
        }
    }

    /// <summary>
    /// F5B1-01 — reutiliza <see cref="IntegrationClientRegistry.HasScope"/> (token + configuración vigente +
    /// familia del tipo), revalidado en el momento de la llamada.
    /// </summary>
    public bool HasScope(string scope) => _principal is not null && _registry.HasScope(_principal, scope);

    public bool IsAuthenticated => _client is not null;
    public string ClientId => _client?.ClientId ?? string.Empty;
    public Guid ActorId => _client?.ActorId ?? Guid.Empty;
    public IntegrationAccessScope Scope => _client?.AccessScope ?? IntegrationAccessScope.None;

    /// <summary>ZH-PLATFORM-F5-A — solo de la configuración vigente de una identidad Financial.</summary>
    public IntegrationFinancialScope? Financial =>
        _client is { Kind: IntegrationClientKind.Financial } ? _client.Financial : null;
}
