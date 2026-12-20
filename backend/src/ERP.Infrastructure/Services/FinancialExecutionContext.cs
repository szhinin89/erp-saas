namespace ERP.Infrastructure.Services;

/// <summary>
/// ZH-PLATFORM-F5-B1 — estado validado de una ejecución financiera automatizada: ámbito ERP (tenant,
/// empresa, sucursal), actor operativo (identidad de servicio) y actor técnico (cliente de integración),
/// siempre por separado. Solo lo construye <see cref="Integration.FinancialOperationExecutor"/> tras
/// revalidar configuración, credenciales, estado y autorizaciones.
/// </summary>
internal sealed record FinancialExecutionState(
    Guid TenantId,
    Guid CompanyId,
    Guid BranchId,
    Guid OperatorUserId,
    string OperatorUsername,
    string OperatorFullName,
    string OperatorRole,
    string TechnicalClientId,
    Guid TechnicalActorId,
    Guid? FinancialCorrelationId = null
);

/// <summary>
/// ZH-PLATFORM-F5-B1 — contexto de ejecución financiera acotado al flujo asíncrono que lo abre
/// (<see cref="AsyncLocal{T}"/>): no se comparte entre solicitudes concurrentes, no se anida y desaparece al
/// cerrar el ámbito. Mientras está activo, <see cref="CurrentTenantService"/>, <see cref="CurrentCompanyService"/>,
/// <see cref="CurrentBranchService"/> y <see cref="CurrentUserService"/> lo leen con prioridad sobre
/// claims, encabezados y contextos de job; no modifica el principal técnico ni emite credenciales humanas.
/// </summary>
internal static class FinancialExecutionContext
{
    private static readonly AsyncLocal<FinancialExecutionState?> _current = new();

    public static FinancialExecutionState? Current => _current.Value;

    public static IDisposable Begin(FinancialExecutionState state)
    {
        if (_current.Value is not null)
            throw new InvalidOperationException("No se admiten ejecuciones financieras anidadas.");
        _current.Value = state;
        return new Scope();
    }

    private sealed class Scope : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            _current.Value = null;
        }
    }
}

/// <summary>
/// ZH-PLATFORM-F5-B2 — adaptador de <see cref="ERP.Application.Modules.Sales.Services.ISalesDraftIntegrationLink"/>:
/// la correlación financiera solo existe dentro de una ejecución financiera validada que la exige; fuera de ella
/// (toda venta ordinaria) es null.
/// </summary>
internal sealed class FinancialExecutionSalesDraftLink : ERP.Application.Modules.Sales.Services.ISalesDraftIntegrationLink
{
    public Guid? CurrentFinancialCorrelationId => FinancialExecutionContext.Current?.FinancialCorrelationId;
}
