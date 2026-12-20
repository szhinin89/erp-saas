using System.Security.Claims;
using ERP.API.Extensions;
using ERP.Application.Common;
using ERP.Application.Modules.Integration.Entitlements;
using ERP.Application.Modules.Integration.Security;
using ERP.Domain.CommercialEntitlements;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Options;

namespace ERP.API.Integration;

/// <summary>
/// ZH-PLATFORM-F3 — cumplimiento comercial de TODA acción de controlador en ManagedSaaS, en el
/// servidor y antes de la autorización RBAC y de leer el cuerpo (no evadible por URL ni API directa).
/// Usa la política canónica derivada del catálogo F1 (<see cref="CommercialOperationPolicy"/>): la
/// acción exige su capacidad acreditada, inferida (techo del permiso), compartida (cualquiera de las
/// declaradas) o de sesión con acceso completo, o con acceso limitado si es una consulta histórica,
/// continuidad o corrección declarada. Responde 403 con <c>COMMERCIAL_CAPABILITY_UNAVAILABLE</c> o
/// <c>COMMERCIAL_ACCESS_RESTRICTED</c>. Nunca concede: la autorización RBAC se evalúa después igual que
/// siempre. Standalone, tenant global o exento, peticiones anónimas y la API de integración no pasan
/// por aquí. Los procesos internos (worker, cadenas de MediatR) no atraviesan la frontera HTTP.
/// </summary>
public sealed class CommercialEntitlementMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger _logger;

    public CommercialEntitlementMiddleware(RequestDelegate next, ILoggerFactory loggerFactory)
    {
        _next = next;
        _logger = loggerFactory.CreateLogger(IntegrationAuditLog.Category);
    }

    public async Task InvokeAsync(
        HttpContext context,
        IDeploymentModeProvider mode,
        ICurrentTenant currentTenant,
        ICommercialAccessEvaluator commercial
    )
    {
        var action = context.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>();
        if (
            mode.Mode != DeploymentMode.ManagedSaaS
            || action is null
            || context.User.Identity?.IsAuthenticated != true
            || currentTenant.TenantId == Guid.Empty
        )
        {
            await _next(context);
            return;
        }

        var tenantId = currentTenant.TenantId;
        var snapshot = await commercial.GetSnapshotAsync(tenantId, context.RequestAborted);
        if (snapshot.IsUnrestricted)
        {
            await _next(context);
            return;
        }

        var handler = $"{action.ControllerName}.{action.ActionName}";
        var decision = commercial.Policy.EvaluateOperation(handler, snapshot);
        var userId = ResolveUserId(context.User);
        var state = ERP.Application.Modules.Integration.CommercialEntitlementSnapshot.StateName(snapshot.State);
        if (decision.IsAllowed)
        {
            if (decision.Kind == CommercialDecisionKind.AllowedLimited)
                IntegrationAuditLog.CommercialLimitedAccess(
                    _logger,
                    tenantId,
                    userId,
                    handler,
                    decision.Capability ?? "-",
                    state,
                    DateTime.UtcNow
                );
            await _next(context);
            return;
        }

        IntegrationAuditLog.CommercialAccessDenied(
            _logger,
            tenantId,
            userId,
            handler,
            decision.Capability ?? "-",
            decision.Kind.ToString(),
            state,
            DateTime.UtcNow
        );

        var code = decision.Kind == CommercialDecisionKind.AccessRestricted
            ? ApiResponseCodes.Commercial.AccessRestricted
            : ApiResponseCodes.Commercial.CapabilityUnavailable;
        context.Response.StatusCode = ApiErrorStatus.For(code);
        await context.Response.WriteAsJsonAsync(
            ResponseFactory.Error(context, context.RequestServices.GetRequiredService<IWebHostEnvironment>(), code),
            context
                .RequestServices.GetRequiredService<IOptions<Microsoft.AspNetCore.Mvc.JsonOptions>>()
                .Value.JsonSerializerOptions,
            context.RequestAborted
        );
    }

    private static Guid ResolveUserId(ClaimsPrincipal user) =>
        Guid.TryParse(
            user.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? user.FindFirst("sub")?.Value,
            out var id
        )
            ? id
            : Guid.Empty;
}
