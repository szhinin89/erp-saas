namespace ERP.Application.Modules.Integration.Security;

/// <summary>
/// ZH-PLATFORM-F5-A — contexto facturador de una identidad técnica <c>Financial</c>: el tenant protegido
/// de ZH, su única empresa facturadora, la sucursal, la caja y el punto de emisión asociado a esa caja.
/// ZH-PLATFORM-F5-B1 — y la identidad operativa de servicio (<see cref="OperatorUserId"/>) que actúa en las
/// operaciones automatizadas. Se construye exclusivamente desde la configuración protegida del cliente
/// (nunca desde la petición) y cada consulta o ejecución lo revalida contra la persistencia antes de usarlo.
/// No concede acceso administrativo ni a endpoints operativos ordinarios.
/// </summary>
public sealed record IntegrationFinancialScope(
    Guid TenantId,
    Guid CompanyId,
    Guid BranchId,
    Guid CashRegisterId,
    Guid EmissionPointId,
    Guid OperatorUserId
);
