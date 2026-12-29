using ERP.Domain.Audit;
using ERP.Domain.Common;
using ERP.Domain.Modules.Pricing.Entities;

namespace ERP.Domain.Modules.Pricing.Events;

/// <summary>Datos comunes de los eventos de <see cref="PresentationPrice"/>.</summary>
public abstract class PresentationPriceEvent : BaseDomainEvent, IAuditEvent
{
    public Guid CompanyId { get; }
    public Guid PresentationPriceId { get; }
    public Guid ItemId { get; }
    public Guid PackagingLevelId { get; }
    public Guid? PriceListId { get; }

    /// <summary>Precio previo a la operación; null solo en el alta.</summary>
    public decimal? OldPrice { get; }
    public decimal NewPrice { get; }

    private readonly string _action;

    protected PresentationPriceEvent(PresentationPrice price, string action, decimal? oldPrice)
    {
        TenantId = price.TenantId;
        CompanyId = price.CompanyId;
        PresentationPriceId = price.Id;
        ItemId = price.ItemId;
        PackagingLevelId = price.PackagingLevelId;
        PriceListId = price.PriceListId;
        OldPrice = oldPrice;
        NewPrice = price.Price;
        _action = action;
    }

    Guid IAuditEvent.EntityId => PresentationPriceId;
    string IAuditEvent.Action => _action;
    string? IAuditEvent.Reason => null;
}

/// <summary>Se levanta cuando <c>PresentationPrice.Create()</c> registra un precio específico.</summary>
public sealed class PresentationPriceCreatedEvent(PresentationPrice price)
    : PresentationPriceEvent(price, "Created", null);

/// <summary>Se levanta cuando <c>PresentationPrice.ChangePrice()</c> modifica el precio.</summary>
public sealed class PresentationPriceUpdatedEvent(PresentationPrice price, decimal oldPrice)
    : PresentationPriceEvent(price, "Updated", oldPrice);

/// <summary>Se levanta cuando <c>PresentationPrice.Disable()</c> desactiva el precio.</summary>
public sealed class PresentationPriceDisabledEvent(PresentationPrice price)
    : PresentationPriceEvent(price, "Disabled", price.Price);

/// <summary>Se levanta cuando <c>PresentationPrice.Enable()</c> reactiva el precio.</summary>
public sealed class PresentationPriceEnabledEvent(PresentationPrice price)
    : PresentationPriceEvent(price, "Enabled", price.Price);
