namespace ERP.API.Integration;

/// <summary>
/// ZH-PLATFORM-F5-A — en <c>/api/integration/v1/finance</c> el contexto operativo nunca viene de la
/// petición: se descartan <c>X-Company-Id</c> y <c>X-Branch-Id</c> antes de autenticar, de modo que
/// <c>ICurrentCompany</c>/<c>ICurrentBranch</c> no puedan desviar el ámbito configurado de la identidad
/// financiera (el resolver además aborta si el contexto ambiente no coincide exactamente). Las rutas
/// humanas y el resto de <c>/api/integration</c> (F2–F4) no cambian.
/// </summary>
public sealed class FinancialIntegrationContextIsolationMiddleware
{
    public static readonly PathString FinancePrefix = "/api/integration/v1/finance";

    private static readonly string[] ContextHeaders = ["X-Company-Id", "X-Branch-Id"];

    private readonly RequestDelegate _next;

    public FinancialIntegrationContextIsolationMiddleware(RequestDelegate next) => _next = next;

    public Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments(FinancePrefix))
        {
            foreach (var header in ContextHeaders)
                context.Request.Headers.Remove(header);
        }
        return _next(context);
    }
}
