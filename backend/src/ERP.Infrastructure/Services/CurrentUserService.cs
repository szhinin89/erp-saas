using System.Security.Claims;
using ERP.Application.Common;
using Microsoft.AspNetCore.Http;

namespace ERP.Infrastructure.Services;

public class CurrentUserService : ICurrentUser
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public CurrentUserService(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public Guid UserId
    {
        get
        {
            // ZH-PLATFORM-F5-B1 — ejecución financiera validada: el actor operativo es la identidad de
            // servicio configurada, nunca el principal técnico ni una identidad de la petición.
            if (FinancialExecutionContext.Current is { } financial)
                return financial.OperatorUserId;

            var claim =
                _httpContextAccessor.HttpContext?.User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                ?? _httpContextAccessor.HttpContext?.User.FindFirst("sub")?.Value;

            return Guid.TryParse(claim, out var id) ? id : Guid.Empty;
        }
    }

    public bool IsAuthenticated =>
        FinancialExecutionContext.Current is not null
        || (_httpContextAccessor.HttpContext?.User.Identity?.IsAuthenticated ?? false);

    public string? Username =>
        FinancialExecutionContext.Current is { } financial
            ? financial.OperatorUsername
            : _httpContextAccessor.HttpContext?.User.FindFirst("username")?.Value;

    public string? Email =>
        FinancialExecutionContext.Current is not null
            ? null
            : _httpContextAccessor.HttpContext?.User.FindFirst(ClaimTypes.Email)?.Value;

    /// <summary>
    /// Nombre visible completo, leído de <c>ClaimTypes.Name</c> (claim vigente, emitida por
    /// <c>AccessTokenService</c>). El fallback a <c>ClaimTypes.GivenName</c> es únicamente de
    /// compatibilidad transitoria con tokens ya emitidos antes de esta corrección — esa claim
    /// representaba erróneamente el nombre completo (semánticamente es "solo el nombre") y deja
    /// de emitirse en tokens nuevos. Retirar el fallback una vez expiren los tokens antiguos
    /// (≤ Jwt:ExpirationMinutes desde el despliegue de este cambio).
    /// </summary>
    public string? FullName =>
        FinancialExecutionContext.Current is { } financial
            ? financial.OperatorFullName
            : _httpContextAccessor.HttpContext?.User.FindFirst(ClaimTypes.Name)?.Value
                ?? _httpContextAccessor.HttpContext?.User.FindFirst(ClaimTypes.GivenName)?.Value;

    /// <summary>En una ejecución financiera, el rol de la membresía de la identidad de servicio (nunca Admin).</summary>
    public string? Role =>
        FinancialExecutionContext.Current is { } financial
            ? financial.OperatorRole
            : _httpContextAccessor.HttpContext?.User.FindFirst(ClaimTypes.Role)?.Value;
}
