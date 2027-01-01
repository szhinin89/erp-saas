using ERP.Application.Common.Interfaces;
using ERP.Application.Common.Services;
using ERP.Application.Modules.Accounting.UseCases.AccountingPeriods;
using ERP.Domain.Modules.Accounting.Entities;
using ERP.Infrastructure.Persistence;
using ERP.Infrastructure.Seeding.Steps;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace ERP.API.Tests.Support;

/// <summary><see cref="TimeProvider"/> con un instante fijo, para probar la frontera de fecha.</summary>
internal sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => utcNow;
}

/// <summary>
/// Preparación de períodos contables de los fixtures HTTP con el mismo <see cref="ICompanyClock"/> que
/// usa la API bajo prueba: fechas operativas y ejercicio sembrado nunca difieren por el día UTC.
/// </summary>
internal static class FiscalPeriodTestData
{
    /// <summary>Días hacia atrás que los escenarios usan como fecha de documento o de stock inicial.</summary>
    private const int BackdatedDays = 2;

    /// <summary>
    /// Bootstrap contable oficial en el ejercicio del "hoy" de la empresa, más el ejercicio anterior
    /// cuando los documentos retrofechados del escenario caen en él (primeros días de enero).
    /// </summary>
    public static async Task BootstrapAccountingAsync(
        ErpDbContext db, ICompanyClock clock, CompanyBootstrapContext context)
    {
        await new AccountingBootstrapStep(db, clock, NullLogger<AccountingBootstrapStep>.Instance)
            .ExecuteAsync(context);
        var today = await clock.TodayAsync(context.CompanyId, context.TenantId);
        await EnsurePeriodsAsync(db, context.TenantId, context.CompanyId, today.AddDays(-BackdatedDays));
    }

    /// <summary>Agrega el ejercicio de <paramref name="date"/> si la empresa aún no lo tiene.</summary>
    public static async Task EnsurePeriodsAsync(ErpDbContext db, Guid tenantId, Guid companyId, DateOnly date)
    {
        var periods = await db.AccountingPeriods.IgnoreQueryFilters()
            .Where(p => p.TenantId == tenantId && p.CompanyId == companyId).ToListAsync();
        db.AccountingPeriods.AddRange(MissingPeriods(periods, tenantId, companyId, date));
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Períodos que faltan para contabilizar en <paramref name="date"/>: anual antes de
    /// <see cref="AccountingPeriodStructure.MonthlyFromFiscalYear"/>, mensuales desde entonces.
    /// </summary>
    public static List<AccountingPeriod> MissingPeriods(
        IEnumerable<AccountingPeriod> existing, Guid tenantId, Guid companyId, DateOnly date)
    {
        var periods = existing.ToList();
        if (periods.Any(p => p.FiscalYear == date.Year))
            return [];

        IReadOnlyList<AccountingPeriodStructure.Slot> slots = date.Year >= AccountingPeriodStructure.MonthlyFromFiscalYear
            ? AccountingPeriodStructure.MonthlyLayout(date.Year)
            : [new(date.Year, 1, new DateOnly(date.Year, 1, 1), new DateOnly(date.Year, 12, 31))];

        // Un ejercicio anterior se valida de diciembre a enero: cada período debe ser contiguo al siguiente.
        if (periods.Any(p => p.FiscalYear > date.Year))
            slots = slots.Reverse().ToList();
        var missing = new List<AccountingPeriod>();
        foreach (var slot in slots)
        {
            AccountingPeriodStructure.Validate(periods, slot).Should().BeNull();
            var period = AccountingPeriod.Create(tenantId, companyId, slot.FiscalYear, slot.PeriodNumber,
                slot.StartDate, slot.EndDate, Guid.NewGuid());
            periods.Add(period);
            missing.Add(period);
        }
        return missing;
    }
}
