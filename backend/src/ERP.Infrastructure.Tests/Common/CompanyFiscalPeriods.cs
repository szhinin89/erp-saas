using ERP.Application.Modules.Accounting.UseCases.AccountingPeriods;
using ERP.Domain.Modules.Accounting.Entities;
using ERP.Infrastructure.Persistence;
using ERP.Infrastructure.Persistence.Services;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Tests.Common;

/// <summary>
/// Suites con documentos de fecha fija cuyas reversas/aplicaciones se fechan con el "hoy" real de la
/// empresa (<see cref="CompanyClock"/>): el ejercicio de ese día debe existir además del ejercicio del
/// documento, sin mover las fechas fijas del escenario.
/// </summary>
internal static class CompanyFiscalPeriods
{
    /// <summary>
    /// Agrega los ejercicios que faltan desde el último sembrado hasta el del día de la empresa
    /// (ninguno si ya están en el mismo ejercicio).
    /// </summary>
    public static async Task EnsureThroughTodayAsync(
        ErpDbContext db, Guid tenantId, Guid companyId, Guid createdBy)
    {
        var today = await new CompanyClock(db).TodayAsync(companyId, tenantId);
        var lastYear = await db.AccountingPeriods.IgnoreQueryFilters()
            .Where(p => p.TenantId == tenantId && p.CompanyId == companyId)
            .MaxAsync(p => p.FiscalYear);

        for (var year = lastYear + 1; year <= today.Year; year++)
        {
            IReadOnlyList<AccountingPeriodStructure.Slot> slots = year >= AccountingPeriodStructure.MonthlyFromFiscalYear
                ? AccountingPeriodStructure.MonthlyLayout(year)
                : [new(year, 1, new DateOnly(year, 1, 1), new DateOnly(year, 12, 31))];
            db.AccountingPeriods.AddRange(slots.Select(s => AccountingPeriod.Create(
                tenantId, companyId, s.FiscalYear, s.PeriodNumber, s.StartDate, s.EndDate, createdBy)));
        }
        await db.SaveChangesAsync();
    }
}
