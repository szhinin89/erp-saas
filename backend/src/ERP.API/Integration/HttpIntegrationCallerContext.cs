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

    public HttpIntegrationCallerContext(
        IHttpContextAccessor httpContextAccessor,
        IntegrationClientRegistry registry
    )
    {
        var user = httpContextAccessor.HttpContext?.User;
        if (user?.Identity?.IsAuthenticated == true
            && user.Identity.AuthenticationType == IntegrationTokenConstants.AuthenticationScheme)
        {
            var check = registry.Check(user);
            _client = check.IsValid ? check.Client : null;
        }
    }

    public bool IsAuthenticated => _client is not null;
    public string ClientId => _client?.ClientId ?? string.Empty;
    public Guid ActorId => _client?.ActorId ?? Guid.Empty;
    public IntegrationAccessScope Scope => _client?.AccessScope ?? IntegrationAccessScope.None;
}
