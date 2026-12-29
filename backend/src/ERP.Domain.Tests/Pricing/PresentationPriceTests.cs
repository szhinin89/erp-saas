using ERP.Domain.Audit;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Pricing.Entities;
using ERP.Domain.Modules.Pricing.Events;
using FluentAssertions;

namespace ERP.Domain.Tests.Pricing;

/// <summary>PRICING-PRESENTATIONS-01 F1 — reglas de dominio del precio específico por presentación.</summary>
public sealed class PresentationPriceTests
{
    private static readonly Guid Actor = Guid.NewGuid();

    private static PresentationPrice New(decimal price = 10.5m, Guid? list = null, int decimals = 4) =>
        PresentationPrice.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), list, price, decimals, Actor);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Create_registra_identidad_precio_y_evento(bool withList)
    {
        Guid? list = withList ? Guid.NewGuid() : null;

        var price = New(10.5m, list);

        price.IsActive.Should().BeTrue();
        price.Price.Should().Be(10.5m);
        price.PriceListId.Should().Be(list);
        price.CreatedBy.Should().Be(Actor);
        var e = price.DomainEvents.Should().ContainSingle().Which
            .Should().BeOfType<PresentationPriceCreatedEvent>().Subject;
        e.OldPrice.Should().BeNull();
        e.NewPrice.Should().Be(10.5m);
        ((IAuditEvent)e).EntityId.Should().Be(price.Id);
        ((IAuditEvent)e).Action.Should().Be("Created");
    }

    [Fact]
    public void Precio_cero_es_valido_y_negativo_se_rechaza_sin_cambiar_el_estado()
    {
        New(0m).Price.Should().Be(0m);
        ((Action)(() => New(-0.0001m))).Should().Throw<DomainRuleViolationException>();

        var price = New();
        price.ClearDomainEvents();
        ((Action)(() => price.ChangePrice(-1m, 4, Actor))).Should().Throw<DomainRuleViolationException>();
        price.Price.Should().Be(10.5m);
        price.UpdatedAt.Should().BeNull();
        price.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void Un_precio_fuera_de_la_escala_vigente_se_rechaza_y_no_se_redondea()
    {
        ((Action)(() => New(1.23456m, decimals: 4))).Should().Throw<DomainRuleViolationException>();
        ((Action)(() => New().ChangePrice(1.234m, 2, Actor))).Should().Throw<DomainRuleViolationException>();
        New(1.23000m, decimals: 2).Price.Should().Be(1.23m);
    }

    [Fact]
    public void La_identidad_vacia_se_rechaza()
    {
        var id = Guid.NewGuid();
        var none = Guid.Empty;
        Action[] invalid =
        [
            () => PresentationPrice.Create(none, id, id, id, null, 1m, 2, Actor),
            () => PresentationPrice.Create(id, none, id, id, null, 1m, 2, Actor),
            () => PresentationPrice.Create(id, id, none, id, null, 1m, 2, Actor),
            () => PresentationPrice.Create(id, id, id, none, null, 1m, 2, Actor),
            () => PresentationPrice.Create(id, id, id, id, none, 1m, 2, Actor),
        ];
        foreach (var act in invalid)
            act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Modificar_desactivar_y_reactivar_conservan_la_identidad_y_levantan_su_evento()
    {
        var price = New(list: Guid.NewGuid());
        var identity = (price.Id, price.TenantId, price.CompanyId, price.ItemId, price.PackagingLevelId, price.PriceListId);
        price.ClearDomainEvents();

        price.ChangePrice(12m, 4, Actor);
        price.Disable(Actor);
        price.Enable(Actor);

        (price.Id, price.TenantId, price.CompanyId, price.ItemId, price.PackagingLevelId, price.PriceListId)
            .Should().Be(identity);
        price.IsActive.Should().BeTrue();
        price.UpdatedBy.Should().Be(Actor);
        price.DomainEvents.Cast<PresentationPriceEvent>()
            .Select(e => (((IAuditEvent)e).Action, e.OldPrice, e.NewPrice))
            .Should().Equal(("Updated", 10.5m, 12m), ("Disabled", 12m, 12m), ("Enabled", 12m, 12m));
    }

    [Fact]
    public void Desactivar_o_reactivar_dos_veces_se_rechaza()
    {
        var price = New();
        ((Action)(() => price.Enable(Actor))).Should().Throw<DomainRuleViolationException>();
        price.Disable(Actor);
        ((Action)(() => price.Disable(Actor))).Should().Throw<DomainRuleViolationException>();
    }

    [Fact]
    public void La_identidad_comercial_no_tiene_setters_publicos() =>
        typeof(PresentationPrice).GetProperties()
            .Where(p => p.DeclaringType == typeof(PresentationPrice))
            .Should().OnlyContain(p => p.SetMethod == null || !p.SetMethod.IsPublic);
}
