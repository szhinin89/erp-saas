using ERP.Application.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Pricing.Entities;
using ERP.Domain.Modules.Pricing.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Persistence.Repositories.Pricing;

public sealed class PresentationPriceRepository : IPresentationPriceRepository
{
    private const string RowVersionProperty = "xmin";

    private readonly ErpDbContext _context;
    private readonly ICurrentCompany _company;

    public PresentationPriceRepository(ErpDbContext context, ICurrentCompany company)
    {
        _context = context;
        _company = company;
    }

    private IQueryable<PresentationPrice> Scoped(Guid tenantId) =>
        _context.PresentationPrices.ForOperationalScope(tenantId, _company);

    public Task<PresentationPrice?> GetByIdAsync(
        Guid tenantId,
        Guid id,
        CancellationToken ct = default
    ) => Scoped(tenantId).FirstOrDefaultAsync(x => x.Id == id, ct);

    public Task<PresentationPrice?> FindByKeyAsync(
        Guid tenantId,
        Guid itemId,
        Guid packagingLevelId,
        Guid? priceListId,
        CancellationToken ct = default
    ) =>
        Scoped(tenantId)
            .FirstOrDefaultAsync(
                x =>
                    x.ItemId == itemId
                    && x.PackagingLevelId == packagingLevelId
                    && x.PriceListId == priceListId,
                ct
            );

    public async Task<IReadOnlyList<PresentationPrice>> GetByItemAsync(
        Guid tenantId,
        Guid itemId,
        CancellationToken ct = default
    ) =>
        await Scoped(tenantId)
            .Where(x => x.ItemId == itemId)
            .OrderBy(x => x.PackagingLevelId)
            .ThenBy(x => x.PriceListId)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<PresentationPrice>> GetActiveByPresentationsAsync(
        Guid tenantId,
        IReadOnlyCollection<(Guid ItemId, Guid PackagingLevelId)> presentations,
        IReadOnlyCollection<Guid> priceListIds,
        CancellationToken ct = default
    )
    {
        if (presentations.Count == 0)
            return [];

        var requested = presentations.ToHashSet();
        var itemIds = requested.Select(x => x.ItemId).Distinct().ToArray();
        var levelIds = requested.Select(x => x.PackagingLevelId).Distinct().ToArray();
        var rows = await Scoped(tenantId)
            .AsNoTracking()
            .Where(x =>
                x.IsActive
                && itemIds.Contains(x.ItemId)
                && levelIds.Contains(x.PackagingLevelId)
                && (x.PriceListId == null || priceListIds.Contains(x.PriceListId.Value))
            )
            .ToListAsync(ct);
        // Un par solicitado con la presentación de otro ítem no devuelve nada.
        return rows.Where(x => requested.Contains((x.ItemId, x.PackagingLevelId))).ToList();
    }

    public uint GetRowVersion(PresentationPrice price) =>
        _context.Entry(price).Property<uint>(RowVersionProperty).CurrentValue;

    public void SetExpectedRowVersion(PresentationPrice price, uint rowVersion) =>
        _context.Entry(price).Property<uint>(RowVersionProperty).OriginalValue = rowVersion;

    public Task AddAsync(PresentationPrice price, CancellationToken ct = default)
    {
        if (
            !_company.HasCompanyContext
            || price.CompanyId != _company.CompanyId
            || price.TenantId != _context.FilterTenantId
        )
            throw new DomainRuleViolationException(
                "El precio de la presentación no pertenece a la empresa actual."
            );
        return _context.PresentationPrices.AddAsync(price, ct).AsTask();
    }

    public Task SaveChangesAsync(CancellationToken ct = default) => _context.SaveChangesAsync(ct);
}
