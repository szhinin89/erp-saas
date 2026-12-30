using ERP.Domain.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Pricing.Events;

namespace ERP.Domain.Modules.Pricing.Entities;

/// <summary>
/// PRICING-PRESENTATIONS-01 — precio neto específico de una presentación completa de un ítem (la caja, no
/// la unidad). <see cref="PriceListId"/> null = precio general; con valor = precio de esa lista. Solo guarda
/// precios fijados expresamente: nunca duplica <c>Item.BaseSalePrice</c> ni un precio derivado por factor.
/// La identidad comercial (empresa, ítem, presentación, lista) es inmutable y única con independencia de
/// <see cref="IsActive"/>: una configuración inactiva se reactiva, no se duplica.
/// </summary>
public sealed class PresentationPrice
    : AuditableEntity,
        ITenantScopedEntity,
        ICompanyOperationalEntity
{
    /// <summary>Límite superior (excluido) de la columna <c>numeric(18,6)</c>.</summary>
    public const decimal PriceLimit = 1_000_000_000_000m;

    public Guid CompanyId { get; private set; }
    public Guid ItemId { get; private set; }
    public Guid PackagingLevelId { get; private set; }
    public Guid? PriceListId { get; private set; }
    public decimal Price { get; private set; }
    public bool IsActive { get; private set; } = true;

    private PresentationPrice() { }

    /// <param name="priceDecimals">
    /// Escala vigente del precio de venta (<c>CompanyPrecisionPolicy</c>), resuelta por Application.
    /// </param>
    public static PresentationPrice Create(
        Guid tenantId,
        Guid companyId,
        Guid itemId,
        Guid packagingLevelId,
        Guid? priceListId,
        decimal price,
        int priceDecimals,
        Guid createdBy
    )
    {
        RequireId(tenantId, nameof(tenantId));
        RequireId(companyId, nameof(companyId));
        RequireId(itemId, nameof(itemId));
        RequireId(packagingLevelId, nameof(packagingLevelId));
        if (priceListId.HasValue)
            RequireId(priceListId.Value, nameof(priceListId));
        ValidatePrice(price, priceDecimals);

        var entity = new PresentationPrice
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            CompanyId = companyId,
            ItemId = itemId,
            PackagingLevelId = packagingLevelId,
            PriceListId = priceListId,
            Price = price,
            IsActive = true,
        };
        entity.SetCreated(createdBy);
        entity.RaiseDomainEvent(new PresentationPriceCreatedEvent(entity));
        return entity;
    }

    /// <inheritdoc cref="Create" path="/param[@name='priceDecimals']"/>
    public void ChangePrice(decimal price, int priceDecimals, Guid updatedBy)
    {
        ValidatePrice(price, priceDecimals);
        var oldPrice = Price;
        Price = price;
        SetUpdated(updatedBy);
        RaiseDomainEvent(new PresentationPriceUpdatedEvent(this, oldPrice));
    }

    public void Disable(Guid updatedBy)
    {
        if (!IsActive)
            throw new DomainRuleViolationException(
                "El precio de la presentación ya está deshabilitado."
            );
        IsActive = false;
        SetUpdated(updatedBy);
        RaiseDomainEvent(new PresentationPriceDisabledEvent(this));
    }

    public void Enable(Guid updatedBy)
    {
        if (IsActive)
            throw new DomainRuleViolationException("El precio de la presentación ya está activo.");
        IsActive = true;
        SetUpdated(updatedBy);
        RaiseDomainEvent(new PresentationPriceEnabledEvent(this));
    }

    private static void RequireId(Guid value, string name)
    {
        if (value == Guid.Empty)
            throw new ArgumentException($"{name} requerido.", name);
    }

    /// <summary>Importe admisible: se rechaza, nunca se redondea.</summary>
    /// <inheritdoc cref="Create" path="/param[@name='priceDecimals']"/>
    public static void ValidatePrice(decimal price, int priceDecimals)
    {
        if (price < 0)
            throw new DomainRuleViolationException(
                "El precio de la presentación no puede ser negativo."
            );
        if (!DecimalScale.Fits(price, priceDecimals))
            throw new DomainRuleViolationException(
                $"El precio de la presentación admite hasta {priceDecimals} decimales."
            );
        if (price >= PriceLimit)
            throw new DomainRuleViolationException(
                "El precio de la presentación excede el valor máximo permitido."
            );
    }
}
