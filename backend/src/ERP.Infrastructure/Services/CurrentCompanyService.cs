using ERP.Application.Common;
using Microsoft.AspNetCore.Http;

namespace ERP.Infrastructure.Services;

public sealed class CurrentCompanyService : ICurrentCompany
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public CurrentCompanyService(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public Guid CompanyId
    {
        get
        {
            // ZH-PLATFORM-F5-B1 — ejecución financiera validada: prioridad sobre X-Company-Id.
            if (FinancialExecutionContext.Current is { } financial)
                return financial.CompanyId;

            var header = _httpContextAccessor
                .HttpContext?.Request.Headers["X-Company-Id"]
                .FirstOrDefault();

            if (Guid.TryParse(header, out var id) && id != Guid.Empty)
                return id;

            return JobCompanyContext.Current;
        }
    }

    public bool IsAuthenticated =>
        FinancialExecutionContext.Current is not null
        || (
            _httpContextAccessor.HttpContext?.User.Identity?.IsAuthenticated
            ?? false || JobCompanyContext.Current != Guid.Empty
        );

    public bool HasCompanyContext => CompanyId != Guid.Empty;
}
