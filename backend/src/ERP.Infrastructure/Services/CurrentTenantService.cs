using ERP.Application.Common;
using Microsoft.AspNetCore.Http;

namespace ERP.Infrastructure.Services;

public class CurrentTenantService : ICurrentTenant
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public CurrentTenantService(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public Guid TenantId
    {
        get
        {
            // ZH-PLATFORM-F5-B1 — ejecución financiera validada: prioridad sobre la petición.
            if (FinancialExecutionContext.Current is { } financial)
                return financial.TenantId;

            var claim = _httpContextAccessor.HttpContext?.User.FindFirst("tenant_id")?.Value;

            if (Guid.TryParse(claim, out var id))
                return id;

            return JobTenantContext.Current;
        }
    }

    public string? Slug
    {
        get
        {
            if (FinancialExecutionContext.Current is not null)
                return null;

            var claim = _httpContextAccessor.HttpContext?.User.FindFirst("tenant_slug")?.Value;
            return string.IsNullOrWhiteSpace(claim) ? null : claim;
        }
    }
}
