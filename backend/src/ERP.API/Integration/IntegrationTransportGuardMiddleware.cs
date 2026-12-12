using ERP.API.Extensions;
using ERP.Application.Common;
using ERP.Application.Modules.Integration.Security;
using Microsoft.Extensions.Options;

namespace ERP.API.Integration;

/// <summary>
/// ZH-PLATFORM-F2 — la frontera <c>/api/integration</c> solo acepta HTTPS. Una petición HTTP se rechaza
/// con <c>403 INTEGRATION_HTTPS_REQUIRED</c> antes de autenticar, leer el cuerpo o redirigir: nunca se
/// procesan credenciales ni tokens recibidos en claro y nunca se invita a reenviarlos.
/// <para>
/// <c>Request.IsHttps</c> refleja <c>X-Forwarded-Proto</c> únicamente si lo envía un proxy declarado en
/// <c>ForwardedHeaders</c> (<see cref="Hosting.TrustedProxyForwardedHeaders"/>, primer middleware). Sin
/// proxies declarados el encabezado se ignora. Se registra antes de <c>UseHttpsRedirection</c> y de
/// <c>UseAuthentication</c>; las rutas humanas no cambian.
/// </para>
/// </summary>
public sealed class IntegrationTransportGuardMiddleware
{
    public static readonly PathString IntegrationPrefix = "/api/integration";

    private readonly RequestDelegate _next;
    private readonly ILogger _logger;

    public IntegrationTransportGuardMiddleware(RequestDelegate next, ILoggerFactory loggerFactory)
    {
        _next = next;
        _logger = loggerFactory.CreateLogger(IntegrationAuditLog.Category);
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Path.StartsWithSegments(IntegrationPrefix) || context.Request.IsHttps)
        {
            await _next(context);
            return;
        }

        IntegrationAuditLog.TransportRejected(
            _logger,
            IntegrationDenyReasons.HttpsRequired,
            context.Request.Path.Value ?? "-",
            DateTime.UtcNow
        );

        const string code = ApiResponseCodes.Integration.HttpsRequired;
        context.Response.StatusCode = ApiErrorStatus.For(code);
        await context.Response.WriteAsJsonAsync(
            ResponseFactory.Error(
                context,
                context.RequestServices.GetRequiredService<IWebHostEnvironment>(),
                code
            ),
            context
                .RequestServices.GetRequiredService<IOptions<Microsoft.AspNetCore.Mvc.JsonOptions>>()
                .Value.JsonSerializerOptions,
            context.RequestAborted
        );
    }
}
