using ERP.Domain.Modules.Pricing.Entities;

namespace ERP.Domain.Modules.Pricing.Interfaces;

/// <summary>
/// Precios específicos por presentación de la empresa operativa. Sin contexto de tenant o empresa no
/// devuelve registros ni admite altas; nunca recurre a otra empresa.
/// </summary>
public interface IPresentationPriceRepository
{
    Task<PresentationPrice?> GetByIdAsync(Guid tenantId, Guid id, CancellationToken ct = default);

    /// <summary>
    /// Busca por identidad comercial sin filtrar por IsActive — para comprobar unicidad y reactivar en vez
    /// de duplicar. <paramref name="priceListId"/> null busca exclusivamente el precio general.
    /// </summary>
    Task<PresentationPrice?> FindByKeyAsync(
        Guid tenantId,
        Guid itemId,
        Guid packagingLevelId,
        Guid? priceListId,
        CancellationToken ct = default
    );

    /// <summary>Todas las configuraciones del ítem (activas e inactivas, generales y por lista).</summary>
    Task<IReadOnlyList<PresentationPrice>> GetByItemAsync(
        Guid tenantId,
        Guid itemId,
        CancellationToken ct = default
    );

    /// <summary>
    /// Lectura batch en una sola consulta, sin seguimiento: precios ACTIVOS de las presentaciones indicadas,
    /// el general y los de las listas candidatas <paramref name="priceListIds"/>. No decide cuál prevalece.
    /// </summary>
    Task<IReadOnlyList<PresentationPrice>> GetActiveByPresentationsAsync(
        Guid tenantId,
        IReadOnlyCollection<(Guid ItemId, Guid PackagingLevelId)> presentations,
        IReadOnlyCollection<Guid> priceListIds,
        CancellationToken ct = default
    );

    /// <summary>Versión de concurrencia (<c>xmin</c>) de una configuración ya cargada.</summary>
    uint GetRowVersion(PresentationPrice price);

    /// <summary>
    /// Fija la versión que el cliente leyó: si la fila cambió desde entonces, <see cref="SaveChangesAsync"/>
    /// falla por concurrencia sin escribir nada.
    /// </summary>
    void SetExpectedRowVersion(PresentationPrice price, uint rowVersion);

    Task AddAsync(PresentationPrice price, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}
