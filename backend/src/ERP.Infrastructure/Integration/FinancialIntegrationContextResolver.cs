using ERP.Application.Common;
using ERP.Application.Modules.Integration.Finance;
using ERP.Application.Modules.Integration.Security;
using ERP.Domain.Modules.Company.Enums;
using ERP.Domain.Modules.Company.Interfaces;
using ERP.Infrastructure.Services;

namespace ERP.Infrastructure.Integration;

/// <summary>
/// ZH-PLATFORM-F5-A — resuelve el contexto facturador de la identidad <c>Financial</c>:
/// <list type="number">
/// <item>Coherencia con la persistencia, identidad operativa (F5-B1) y sesión de caja dedicada mediante
/// <see cref="FinancialContextValidator"/> (configuración inválida si falla).</item>
/// <item>Precondiciones operativas (indisponibilidad si fallan): las del validador y el checklist existente
/// de company-readiness (<see cref="ICompanyOperationalReadinessResolver"/>) para esa sucursal y esa caja,
/// evaluado con tenant y empresa explícitos (<see cref="JobExecutionContext"/>, el mecanismo existente de
/// contexto acotado): <c>ICurrentTenant</c>/<c>ICurrentCompany</c> no se sustituyen globalmente y, si el
/// contexto ambiente no coincide exactamente con el ámbito, se aborta sin evaluar (fail-closed).</item>
/// </list>
/// Solo lectura: sin tracking, sin SaveChanges, sin abrir cajas, crear sesiones ni consumir secuenciales.
/// </summary>
internal sealed class FinancialIntegrationContextResolver : IFinancialIntegrationContextResolver
{
    private static readonly ReadinessBlockingArea[] SalesAreas =
    [
        ReadinessBlockingArea.Sales,
        ReadinessBlockingArea.CashRegister,
    ];

    private readonly FinancialContextValidator _validator;
    private readonly ICompanyOperationalReadinessResolver _readiness;
    private readonly ICurrentTenant _currentTenant;
    private readonly ICurrentCompany _currentCompany;
    private readonly TimeProvider _clock;

    public FinancialIntegrationContextResolver(
        FinancialContextValidator validator,
        ICompanyOperationalReadinessResolver readiness,
        ICurrentTenant currentTenant,
        ICurrentCompany currentCompany,
        TimeProvider clock
    )
    {
        _validator = validator;
        _readiness = readiness;
        _currentTenant = currentTenant;
        _currentCompany = currentCompany;
        _clock = clock;
    }

    public async Task<FinancialIntegrationContextResolution> ResolveAsync(
        IntegrationFinancialScope scope,
        CancellationToken cancellationToken
    )
    {
        var validation = await _validator.ValidateAsync(scope, cancellationToken);
        if (validation.Snapshot is not { } context)
            return FinancialIntegrationContextResolution.Invalid(validation.InvalidReason!);

        var blocking = new List<string>(context.BlockingCodes);
        var warnings = new List<string>();

        var readiness = await EvaluateReadinessAsync(scope.TenantId, scope.CompanyId, scope.BranchId, cancellationToken);
        ReadinessBlockingArea[] areas = context.EmissionPoint.EmissionType == EmissionType.Electronic
            ? [.. SalesAreas, ReadinessBlockingArea.ElectronicInvoicing]
            : SalesAreas;
        foreach (var item in readiness.Sections.SelectMany(s => s.Items))
        {
            if (!item.BlockingAreas.Any(areas.Contains))
                continue;
            if (item.Status == ReadinessStatus.Missing)
                blocking.Add(item.Code);
            else if (item.Status == ReadinessStatus.Warning)
                warnings.Add(item.Code);
        }

        // La caja configurada, evaluada con el punto de esa caja (mismas precondiciones que
        // OpenCashSession/AuthorizeSales). Una caja inactiva no figura en el checklist.
        var register = context.CashRegister;
        var registerReadiness = readiness.CashRegisters.FirstOrDefault(r => r.CashRegisterId == register.Id);
        if (registerReadiness is not null && registerReadiness.OperationalStatus != ReadinessStatus.Ready)
        {
            blocking.Add(FinancialContextCodes.CashRegisterNotReady);
            blocking.AddRange(registerReadiness.RequirementCodes);
        }
        else if (registerReadiness is null && register.IsActive)
        {
            blocking.Add(FinancialContextCodes.CashRegisterNotReady);
        }

        var distinctBlocking = blocking.Distinct(StringComparer.Ordinal).ToList();
        return FinancialIntegrationContextResolution.Valid(
            new IntegrationFinancialContextDto(
                scope.TenantId,
                scope.CompanyId,
                context.Company.LegalName,
                context.Company.TaxIdentificationNumber,
                scope.BranchId,
                context.Branch.Code,
                context.Branch.Name,
                register.Id,
                register.Code,
                register.Name,
                context.EmissionPoint.Id,
                context.Establishment.Code,
                context.EmissionPoint.Code,
                context.EmissionPoint.EmissionType.ToString(),
                distinctBlocking.Count == 0
                    ? FinancialContextAvailability.Available
                    : FinancialContextAvailability.Unavailable,
                (registerReadiness?.FiscalStatus ?? ReadinessFiscalStatus.NotApplicable).ToString(),
                distinctBlocking,
                warnings.Distinct(StringComparer.Ordinal).Except(distinctBlocking, StringComparer.Ordinal).ToList(),
                _clock.GetUtcNow().UtcDateTime,
                context.Operator.Id,
                context.CashSessionStatus
            )
        );
    }

    private async Task<CompanyOperationalReadinessResult> EvaluateReadinessAsync(
        Guid tenantId,
        Guid companyId,
        Guid branchId,
        CancellationToken cancellationToken
    )
    {
        using var _ = JobExecutionContext.Begin(tenantId, companyId);

        // Ningún dato de la petición (claim de tenant, X-Company-Id) puede sustituir el ámbito: si el
        // contexto ambiente no es exactamente el del contexto facturador, no se evalúa nada.
        if (_currentTenant.TenantId != tenantId || _currentCompany.CompanyId != companyId)
            throw new InvalidOperationException(
                "Financial integration context isolation failed: ambient tenant/company differs from the configured scope."
            );

        return await _readiness.GetAsync(tenantId, companyId, branchId, cancellationToken);
    }
}
