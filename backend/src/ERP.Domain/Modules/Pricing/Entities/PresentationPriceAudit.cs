using ERP.Domain.Audit;
using ERP.Domain.Common;

namespace ERP.Domain.Modules.Pricing.Entities;

/// <summary>
/// Auditoría de dominio de <see cref="PresentationPrice"/>: identidad comercial y precio anterior/nuevo.
/// Append-only — nunca se edita ni se borra.
/// </summary>
public sealed class PresentationPriceAudit : AuditRecordBase, ICompanyOperationalEntity
{
    public Guid CompanyId { get; private set; }
    public Guid ItemId { get; private set; }
    public Guid PackagingLevelId { get; private set; }
    public Guid? PriceListId { get; private set; }
    public decimal? OldPrice { get; private set; }
    public decimal NewPrice { get; private set; }

    private PresentationPriceAudit() { }

    public static PresentationPriceAudit Create(
        AuditActor actor,
        Guid companyId,
        Guid presentationPriceId,
        Guid itemId,
        Guid packagingLevelId,
        Guid? priceListId,
        string action,
        decimal? oldPrice,
        decimal newPrice,
        string? reason = null
    )
    {
        if (companyId == Guid.Empty)
            throw new ArgumentException("companyId requerido.", nameof(companyId));

        var audit = new PresentationPriceAudit
        {
            CompanyId = companyId,
            ItemId = itemId,
            PackagingLevelId = packagingLevelId,
            PriceListId = priceListId,
            OldPrice = oldPrice,
            NewPrice = newPrice,
        };
        audit.SetCommon(actor, presentationPriceId, action, reason);
        return audit;
    }
}
