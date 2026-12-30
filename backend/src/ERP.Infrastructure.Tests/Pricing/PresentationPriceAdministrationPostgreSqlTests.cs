using ERP.Application.Access.Authorization;
using ERP.Application.Common;
using ERP.Application.Common.Services;
using ERP.Application.Items;
using ERP.Application.Items.UseCases.ItemPackagingLevels;
using ERP.Application.Items.DTOs;
using ERP.Application.Modules.Pricing.DTOs;
using ERP.Application.Modules.Pricing.UseCases.PresentationPrices;
using ERP.Application.Modules.Pricing.UseCases.PriceListItems;
using ERP.Domain.Audit;
using ERP.Domain.Exceptions;
using ERP.Domain.Kernel.Permissions;
using ERP.Domain.MasterData.Interfaces;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Pricing.Entities;
using ERP.Infrastructure.Audit;
using ERP.Infrastructure.Persistence;
using ERP.Infrastructure.Persistence.Repositories.Items;
using ERP.Infrastructure.Persistence.Repositories.Pricing;
using ERP.Infrastructure.Persistence.Repositories.Purchases;
using ERP.Infrastructure.Tests.Audit;
using ERP.Infrastructure.Tests.TestData;
using FluentAssertions;
using FluentAssertions.Equivalency;
using Microsoft.EntityFrameworkCore;
using Moq;
using static ERP.Infrastructure.Tests.Pricing.PresentationPricePostgreSqlTests;

namespace ERP.Infrastructure.Tests.Pricing;

/// <summary>
/// PRICING-PRESENTATIONS-01 F3-A — administración de precios por presentación con los handlers y repositorios
/// reales sobre PostgreSQL: reglas, aislamiento, concurrencia, auditoría, ciclo de vida y carreras.
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class PresentationPriceAdministrationPostgreSqlTests(PresentationPricePostgreSqlTests.Fixture f)
    : IClassFixture<PresentationPricePostgreSqlTests.Fixture>
{
    private const string Conflict = ApiResponseCodes.Common.ConcurrencyConflict;
    private const string Duplicate = ApiResponseCodes.Common.UniqueViolation;
    private const string Invalid = ApiResponseCodes.Common.ValidationError;
    private const string Missing = ApiResponseCodes.Common.NotFound;

    // ── Administración ────────────────────────────────────────────────────

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Ciclo_completo_conserva_la_identidad_versiona_y_audita(bool withList)
    {
        var p = await f.NewPresentationAsync(f.A);
        Guid? list = withList ? f.A.ListId : null;

        var created = Ok(await Create(f.A, p, list, 0m)); // cero es un precio válido
        (created.ItemId, created.PackagingLevelId, created.PriceListId, created.Price, created.IsActive)
            .Should().Be((p.ItemId, p.LevelId, list, 0m, true));
        var updated = Ok(await Update(f.A, p.ItemId, created, 20.15m));
        var disabled = Ok(await SetActive(f.A, p.ItemId, updated, false));
        disabled.IsActive.Should().BeFalse();

        // Inactivo: se informa, no se duplica y se reactiva el mismo registro con su precio.
        Ok(await List(f.A, p.ItemId)).Should().ContainSingle().Which.Should().BeEquivalentTo(disabled, Exactly);
        (await Create(f.A, p, list, 9m)).Code.Should().Be(Duplicate);
        var enabled = Ok(await SetActive(f.A, p.ItemId, disabled, true));
        (enabled.Id, enabled.Price, enabled.IsActive).Should().Be((created.Id, 20.15m, true));
        (await Create(f.A, p, list, 9m)).Code.Should().Be(Duplicate);

        new[] { created, updated, disabled, enabled }.Select(x => x.RowVersion).Should().OnlyHaveUniqueItems();
        enabled.LastModifiedAt.Should().BeAfter(created.CreatedAt);
        await using var s = f.Scope(f.A);
        (await s.Db.PresentationPriceAudits.CountAsync(a => a.EntityId == created.Id)).Should().Be(4);
    }

    [Theory]
    [InlineData("-0.01")]
    [InlineData("10.001")]
    [InlineData("1000000000000")]
    public async Task Un_importe_invalido_se_rechaza_sin_redondear_ni_persistir(string value)
    {
        var price = decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
        var p = await f.NewPresentationAsync(f.A);
        var existing = Ok(await Create(f.A, p, null, 10m));

        await FluentActions.Awaiting(() => Create(f.A, p, f.A.ListId, price))
            .Should().ThrowAsync<DomainRuleViolationException>();
        await FluentActions.Awaiting(() => Update(f.A, p.ItemId, existing, price))
            .Should().ThrowAsync<DomainRuleViolationException>();

        Ok(await List(f.A, p.ItemId)).Should().ContainSingle().Which.Should().BeEquivalentTo(existing, Exactly);
    }

    [Fact]
    public async Task El_mayor_importe_admitido_se_guarda_exacto()
    {
        var p = await f.NewPresentationAsync(f.A);
        Ok(await Create(f.A, p, null, 999_999_999_999.99m)).Price.Should().Be(999_999_999_999.99m);
        Ok(await List(f.A, p.ItemId)).Single().Price.Should().Be(999_999_999_999.99m);
    }

    [Fact]
    public async Task La_presentacion_y_la_lista_deben_ser_propias_y_vigentes()
    {
        var p = await f.NewPresentationAsync(f.A);
        var other = await f.NewPresentationAsync(f.A);
        Guid baseLevel;
        await using (var s = f.Scope(f.A))
            baseLevel = await s.Db.ItemPackagingLevels
                .Where(l => l.ItemId == p.ItemId && l.IsBaseUnit).Select(l => l.Id).SingleAsync();

        (await Create(f.A, p with { LevelId = other.LevelId }, null, 1m)).Code.Should().Be(Invalid);
        (await Create(f.A, p with { LevelId = baseLevel }, null, 1m)).Error.Should().Contain("presentación base");
        (await Create(f.A, p, f.A.UnassignedListId, 1m)).Error.Should().Contain("no está asignado");
        (await Create(f.A, p, f.B.ListId, 1m)).Error.Should().Contain("no existe o no está activa");
        (await Create(f.A, p, Guid.NewGuid(), 1m)).Code.Should().Be(Invalid);
        Ok(await List(f.A, p.ItemId)).Should().BeEmpty();
    }

    [Fact]
    public async Task Una_lista_o_presentacion_inactiva_solo_admite_desactivar_sus_precios()
    {
        Owner owner;
        await using (var seed = f.Context())
            (owner, _) = await PresentationPricePostgreSqlTests.Fixture.SeedAsync(seed, firstRuc: 7);
        await using var scope = f.Scope(owner);
        var db = scope.Db;
        var p = await f.NewPresentationAsync(owner);
        var general = Ok(await Create(owner, p, null, 5m));
        var listed = Ok(await Create(owner, p, owner.ListId, 4m));
        (await db.PriceLists.SingleAsync(x => x.Id == owner.ListId)).Disable(f.Actor);
        await db.SaveChangesAsync();

        (await Update(owner, p.ItemId, listed, 3m)).Error.Should().Contain("no existe o no está activa");
        listed = Ok(await SetActive(owner, p.ItemId, listed, false));
        (await SetActive(owner, p.ItemId, listed, true)).Code.Should().Be(Invalid);

        (await db.ItemPackagingLevels.SingleAsync(x => x.Id == p.LevelId)).Disable(f.Actor);
        await db.SaveChangesAsync();
        (await Update(owner, p.ItemId, general, 3m)).Error.Should().Contain("está inactiva");
        general = Ok(await SetActive(owner, p.ItemId, general, false));
        (await SetActive(owner, p.ItemId, general, true)).Code.Should().Be(Invalid);
    }

    [Fact]
    public async Task Otra_empresa_u_otro_tenant_no_ven_ni_modifican_los_precios()
    {
        var p = await f.NewPresentationAsync(f.A);
        var price = Ok(await Create(f.A, p, null, 5m));

        foreach (var stranger in new[] { f.B, f.C })
        {
            (await List(stranger, p.ItemId)).Code.Should().Be(Missing);
            (await Create(stranger, p, null, 1m)).Code.Should().Be(Missing);
            (await Update(stranger, p.ItemId, price, 1m)).Code.Should().Be(Missing);
            (await SetActive(stranger, p.ItemId, price, false)).Code.Should().Be(Missing);
            // Ni a través de un ítem propio.
            var own = await f.NewPresentationAsync(stranger);
            (await Update(stranger, own.ItemId, price, 1m)).Code.Should().Be(Missing);
        }
        var sibling = await f.NewPresentationAsync(f.A);
        (await Update(f.A, sibling.ItemId, price, 1m)).Code.Should().Be(Missing);
        Ok(await List(f.A, p.ItemId)).Single().Should().BeEquivalentTo(price, Exactly);
    }

    [Fact]
    public async Task Una_version_obsoleta_se_rechaza_en_cada_mutacion()
    {
        var p = await f.NewPresentationAsync(f.A);
        var stale = Ok(await Create(f.A, p, null, 5m));
        var current = Ok(await Update(f.A, p.ItemId, stale, 6m));

        (await Update(f.A, p.ItemId, stale, 7m)).Code.Should().Be(Conflict);
        (await SetActive(f.A, p.ItemId, stale, false)).Code.Should().Be(Conflict);
        Ok(await List(f.A, p.ItemId)).Single().Should().BeEquivalentTo(current, Exactly);
    }

    [Fact]
    public async Task Los_precios_de_lista_exigen_el_permiso_de_pricing_de_cada_operacion()
    {
        var p = await f.NewPresentationAsync(f.A);
        var general = Ok(await Create(f.A, p, null, 5m, permissions: []));
        var listed = Ok(await Create(f.A, p, f.A.ListId, 4m, PricingPermissions.Create));
        var second = await f.NewPresentationAsync(f.A);

        const string forbidden = ApiResponseCodes.Common.Forbidden;
        (await Create(f.A, second, f.A.ListId, 4m, PricingPermissions.View, PricingPermissions.Update, PricingPermissions.Delete)).Code.Should().Be(forbidden);
        (await Update(f.A, p.ItemId, listed, 3m, PricingPermissions.View, PricingPermissions.Create, PricingPermissions.Delete)).Code.Should().Be(forbidden);
        (await SetActive(f.A, p.ItemId, listed, false, PricingPermissions.View, PricingPermissions.Update)).Code.Should().Be(forbidden);
        listed = Ok(await SetActive(f.A, p.ItemId, listed, false, PricingPermissions.Delete));
        (await SetActive(f.A, p.ItemId, listed, true, PricingPermissions.Delete)).Code.Should().Be(forbidden);
        listed = Ok(await SetActive(f.A, p.ItemId, listed, true, PricingPermissions.Update));

        Ok(await List(f.A, p.ItemId, permissions: [])).Select(x => x.Id).Should().Equal(general.Id);
        Ok(await List(f.A, p.ItemId, PricingPermissions.View)).Select(x => x.Id).Should().BeEquivalentTo([general.Id, listed.Id]);
    }

    [Fact]
    public async Task Si_la_auditoria_falla_no_queda_ningun_cambio()
    {
        var p = await f.NewPresentationAsync(f.A);
        var general = Ok(await Create(f.A, p, null, 5m));
        var listed = Ok(await Create(f.A, p, f.A.ListId, 4m));
        await using (var s = f.Scope(f.A, failAudit: true))
        {
            await Fails(() => new Handlers(s.Db, f.A).Prices().Handle(new UpdatePresentationPriceCommand(p.ItemId, general.Id, 9m, general.RowVersion), default));
        }
        await using (var s = f.Scope(f.A, failAudit: true))
            await Fails(() => new Handlers(s.Db, f.A).Assignments().Handle(new SetItemPriceListsCommand(p.ItemId, []), default));

        Ok(await List(f.A, p.ItemId)).Should().BeEquivalentTo([general, listed], Exactly);
        (await AssignmentIsActive(p.ItemId, f.A.ListId)).Should().BeTrue();

        static Task Fails(Func<Task> act) => act.Should().ThrowAsync<InvalidOperationException>().WithMessage("Fallo de auditoría*");
    }

    // ── Ciclo de vida de listas y presentaciones ──────────────────────────

    [Fact]
    public async Task Retirar_de_la_lista_desactiva_sus_precios_y_reasignar_no_los_reactiva()
    {
        var p = await f.NewPresentationAsync(f.A);
        Ok(await Assign(f.A, p.ItemId, f.A.ListId, f.A.UnassignedListId));
        var general = Ok(await Create(f.A, p, null, 5m));
        var kept = Ok(await Create(f.A, p, f.A.UnassignedListId, 3m));
        var listed = Ok(await Create(f.A, p, f.A.ListId, 4m));
        await using (var s = f.Scope(f.A))
        {
            s.Db.PricingRules.Add(PricingRule.Create(f.A.TenantId, f.A.CompanyId, f.A.ListId, p.ItemId,
                ERP.Domain.Modules.Pricing.Enums.PricingRuleType.PercentDiscount, 5m, f.Actor));
            await s.Db.SaveChangesAsync();
        }

        Ok(await Assign(f.A, p.ItemId, f.A.UnassignedListId));

        var after = Ok(await List(f.A, p.ItemId)).ToDictionary(x => x.Id);
        after[general.Id].Should().BeEquivalentTo(general, Exactly);
        after[kept.Id].Should().BeEquivalentTo(kept, Exactly);
        after[listed.Id].IsActive.Should().BeFalse();
        await using (var s = f.Scope(f.A))
        {
            (await s.Db.PricingRules.SingleAsync(r => r.ItemId == p.ItemId)).IsActive.Should().BeFalse();
            (await s.Db.PresentationPriceAudits.CountAsync(a => a.EntityId == listed.Id)).Should().Be(2);
        }
        (await SetActive(f.A, p.ItemId, after[listed.Id], true)).Code.Should().Be(Invalid, "ya no está asignado");

        Ok(await Assign(f.A, p.ItemId, f.A.ListId, f.A.UnassignedListId));
        var reassigned = Ok(await List(f.A, p.ItemId)).Single(x => x.Id == listed.Id);
        reassigned.Should().BeEquivalentTo(after[listed.Id], Exactly);
        Ok(await SetActive(f.A, p.ItemId, reassigned, true)).Price.Should().Be(4m);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Una_presentacion_con_precios_conserva_su_identidad_comercial(bool active)
    {
        var p = await f.NewPresentationAsync(f.A);
        var price = Ok(await Create(f.A, p, null, 5m));
        if (!active)
            Ok(await SetActive(f.A, p.ItemId, price, false));

        (await Packaging(f.A, p, box: null)).Error.Should().Contain("No se puede quitar");
        (await Packaging(f.A, p, b => b with { BaseQuantity = 24m })).Error.Should().Contain("tiene precios configurados");
        (await Packaging(f.A, p, b => b with { UomCode = "PK" })).Error.Should().Contain("tiene precios configurados");
        (await Packaging(f.A, p, b => b with { IsBaseUnit = true, BaseQuantity = 1m }, baseIsBase: false)).Error
            .Should().Contain("tiene precios configurados");

        // Nombre, código de barras y peso no forman parte de su identidad comercial.
        Ok(await Packaging(f.A, p, b => b with { Name = "CAJA NUEVA", Barcode = $"B{p.ItemId:N}"[..14], Weight = 1.5m }));
        await using var scope = f.Scope(f.A);
        var db = scope.Db;
        var box = await db.ItemPackagingLevels.AsNoTracking().SingleAsync(l => l.Id == p.LevelId);
        (box.Name, box.BaseQuantity, box.UomCode).Should().Be(("CAJA NUEVA", 12m, "CJ"));
        (await db.PresentationPrices.CountAsync(x => x.PackagingLevelId == p.LevelId)).Should().Be(1);
    }

    [Fact]
    public async Task Sin_precios_la_presentacion_se_modifica_y_se_quita_como_antes()
    {
        var p = await f.NewPresentationAsync(f.A);
        Ok(await Packaging(f.A, p, b => b with { BaseQuantity = 24m, UomCode = "PK" }));
        Ok(await Packaging(f.A, p, box: null));
    }

    // ── Carreras ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task Activar_un_precio_mientras_se_retira_la_lista_nunca_deja_un_precio_activo_sin_asignacion(
        bool create, bool priceFirst)
    {
        var p = await f.NewPresentationAsync(f.A);
        PresentationPriceDto? inactive = create ? null
            : Ok(await SetActive(f.A, p.ItemId, Ok(await Create(f.A, p, f.A.ListId, 4m)), false));
        Result<PresentationPriceDto> price = null!;
        async Task Price() => price = inactive is null
            ? await Create(f.A, p, f.A.ListId, 4m)
            : await SetActive(f.A, p.ItemId, inactive, true);
        async Task Unassign() => Ok(await Assign(f.A, p.ItemId));

        await Race(p.ItemId, priceFirst ? [Price, Unassign] : [Unassign, Price]);

        price.IsSuccess.Should().Be(priceFirst, price.Error);
        (await AssignmentIsActive(p.ItemId, f.A.ListId)).Should().BeFalse();
        Ok(await List(f.A, p.ItemId)).Should().NotContain(x => x.IsActive);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task Crear_un_precio_mientras_cambia_la_presentacion_respeta_el_orden_de_llegada(
        bool remove, bool priceFirst)
    {
        var p = await f.NewPresentationAsync(f.A);
        Result<PresentationPriceDto> price = null!;
        Result<ItemDetailDto> packaging = null!;
        async Task Price() => price = await Create(f.A, p, null, 4m);
        async Task Change() => packaging = remove
            ? await Packaging(f.A, p, box: null)
            : await Packaging(f.A, p, b => b with { BaseQuantity = 24m });

        await Race(p.ItemId, priceFirst ? [Price, Change] : [Change, Price]);

        packaging.IsSuccess.Should().Be(!priceFirst, packaging.Error);
        price.IsSuccess.Should().Be(priceFirst || !remove, price.Error);
        await using var scope = f.Scope(f.A);
        var db = scope.Db;
        var level = await db.ItemPackagingLevels.AsNoTracking().SingleOrDefaultAsync(l => l.Id == p.LevelId);
        level?.BaseQuantity.Should().Be(priceFirst ? 12m : 24m);
        (level is null).Should().Be(remove && !priceFirst);
    }

    [Fact]
    public async Task Dos_altas_y_dos_actualizaciones_simultaneas_dejan_un_solo_ganador()
    {
        var p = await f.NewPresentationAsync(f.A);
        var creates = new Result<PresentationPriceDto>[2];
        await Race(p.ItemId, async () => creates[0] = await Create(f.A, p, null, 1m), async () => creates[1] = await Create(f.A, p, null, 2m));
        creates.Select(r => r.Code == Duplicate).Should().Equal(false, true);
        var price = Ok(creates[0]);

        var updates = new Result<PresentationPriceDto>[2];
        await Race(p.ItemId, async () => updates[0] = await Update(f.A, p.ItemId, price, 3m), async () => updates[1] = await Update(f.A, p.ItemId, price, 4m));
        updates.Select(r => r.Code == Conflict).Should().Equal(false, true);
        Ok(await List(f.A, p.ItemId)).Single().Price.Should().Be(3m);
    }

    [Fact]
    public async Task El_bloqueo_es_solo_del_item_afectado()
    {
        var blocked = await f.NewPresentationAsync(f.A);
        var free = await f.NewPresentationAsync(f.A);
        await using var db = f.Context();
        await using var tx = await db.Database.BeginTransactionAsync();
        await LockRow(db, blocked.ItemId);

        Ok(await Create(f.A, free, f.A.ListId, 1m).WaitAsync(TimeSpan.FromSeconds(20)));
        Ok(await List(f.A, blocked.ItemId).WaitAsync(TimeSpan.FromSeconds(20)));
    }

    /// <summary>
    /// Retiene la fila del ítem, encola las operaciones en orden —cada una esperando ya el bloqueo— y la libera:
    /// se ejecutan en ese orden, tras haber empezado todas antes de que ninguna confirmara.
    /// </summary>
    private async Task Race(Guid itemId, params Func<Task>[] operations)
    {
        await using var db = f.Context();
        await using var monitor = f.Context();
        await using var tx = await db.Database.BeginTransactionAsync();
        await LockRow(db, itemId);
        var running = new List<Task>();
        foreach (var operation in operations)
        {
            running.Add(Task.Run(operation));
            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (await Waiting() < running.Count)
            {
                DateTime.UtcNow.Should().BeBefore(deadline, "la operación debe esperar el bloqueo del ítem");
                running.Should().NotContain(t => t.IsCompleted, "ninguna operación puede adelantarse al bloqueo");
                await Task.Delay(20);
            }
        }
        await tx.CommitAsync();
        await Task.WhenAll(running).WaitAsync(TimeSpan.FromSeconds(30));

        Task<int> Waiting() => monitor.Database
            .SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM pg_stat_activity WHERE wait_event_type = 'Lock' AND datname = current_database()")
            .SingleAsync();
    }

    private static Task LockRow(ErpDbContext db, Guid itemId) =>
        db.Database.ExecuteSqlAsync($"SELECT 1 FROM items WHERE id = {itemId} FOR UPDATE");

    // ── Handlers reales ───────────────────────────────────────────────────

    private static readonly string[] AllPricing =
        [PricingPermissions.View, PricingPermissions.Create, PricingPermissions.Update, PricingPermissions.Delete];

    /// <summary>PostgreSQL guarda microsegundos; la respuesta de la mutación conserva los ticks de .NET.</summary>
    private static EquivalencyOptions<PresentationPriceDto> Exactly(EquivalencyOptions<PresentationPriceDto> options) =>
        options.Using<DateTime>(x => x.Subject.Should().BeCloseTo(x.Expectation, TimeSpan.FromMilliseconds(1))).WhenTypeIs<DateTime>();

    private static T Ok<T>(Result<T> result)
    {
        result.IsSuccess.Should().BeTrue(result.Error);
        return result.Value!;
    }

    private async Task<T> With<T>(Owner owner, Func<Handlers, Task<T>> run)
    {
        await using var s = f.Scope(owner);
        return await run(new Handlers(s.Db, owner));
    }

    private Task<Result<PresentationPriceDto>> Create(Owner o, Presentation p, Guid? list, decimal price) =>
        Create(o, p, list, price, AllPricing);

    private Task<Result<PresentationPriceDto>> Create(Owner o, Presentation p, Guid? list, decimal price, params string[] permissions) =>
        With(o, h => h.Prices(permissions).Handle(new CreatePresentationPriceCommand(p.ItemId, p.LevelId, list, price), default));

    private Task<Result<PresentationPriceDto>> Update(Owner o, Guid item, PresentationPriceDto x, decimal price) =>
        Update(o, item, x, price, AllPricing);

    private Task<Result<PresentationPriceDto>> Update(Owner o, Guid item, PresentationPriceDto x, decimal price, params string[] permissions) =>
        With(o, h => h.Prices(permissions).Handle(new UpdatePresentationPriceCommand(item, x.Id, price, x.RowVersion), default));

    private Task<Result<PresentationPriceDto>> SetActive(Owner o, Guid item, PresentationPriceDto x, bool active) =>
        SetActive(o, item, x, active, AllPricing);

    private Task<Result<PresentationPriceDto>> SetActive(Owner o, Guid item, PresentationPriceDto x, bool active, params string[] permissions) =>
        With(o, h => h.Prices(permissions).Handle(new SetPresentationPriceActiveCommand(item, x.Id, active, x.RowVersion), default));

    private Task<Result<IReadOnlyList<PresentationPriceDto>>> List(Owner o, Guid item) => List(o, item, AllPricing);

    private Task<Result<IReadOnlyList<PresentationPriceDto>>> List(Owner o, Guid item, params string[] permissions) =>
        With(o, h => h.Query(permissions).Handle(new GetItemPresentationPricesQuery(item), default));

    private Task<Result<IReadOnlyList<Guid>>> Assign(Owner o, Guid item, params Guid[] lists) =>
        With(o, h => h.Assignments().Handle(new SetItemPriceListsCommand(item, lists), default));

    private async Task<Result<ItemDetailDto>> Packaging(
        Owner o, Presentation p, Func<PackagingLevelInput, PackagingLevelInput>? box, bool baseIsBase = true)
    {
        Guid unit;
        await using (var s = f.Scope(f.A))
            unit = await s.Db.ItemPackagingLevels.Where(l => l.ItemId == p.ItemId && l.Level == 1).Select(l => l.Id).SingleAsync();
        List<PackagingLevelInput> levels = [new(unit, "UNIDAD", 1, 1m, "UNIT", IsBaseUnit: baseIsBase)];
        if (box is not null)
            levels.Add(box(new(p.LevelId, "CAJA", 2, 12m, "CJ")));
        return await With(o, h => h.Packaging().Handle(new ReplaceItemPackagingLevelsCommand(p.ItemId, levels), default));
    }

    private async Task<bool> AssignmentIsActive(Guid item, Guid list)
    {
        await using var scope = f.Scope(f.A);
        var db = scope.Db;
        return await db.PriceListItems.Where(a => a.ItemId == item && a.PriceListId == list).Select(a => a.IsActive).SingleAsync();
    }

    private sealed class Handlers(ErpDbContext db, Owner owner)
    {
        private readonly FixedCurrentCompany _company = new(() => owner.CompanyId);
        private readonly FixedCurrentTenant _tenant = new(() => owner.TenantId);
        private readonly ICurrentUser _user = Mock.Of<ICurrentUser>(x => x.UserId == Guid.NewGuid());
        private readonly UnitOfWork _unitOfWork = new(db);

        private IOperationalContext Context => Mock.Of<IOperationalContext>(x =>
            x.TenantId == owner.TenantId && x.CompanyId == owner.CompanyId && x.UserId == _user.UserId && x.Role == "User");

        private static IRuntimePermissionAuthorizer Authorizer(string[] granted)
        {
            var mock = new Mock<IRuntimePermissionAuthorizer>();
            mock.Setup(x => x.IsAuthorizedAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string key, Guid _, string _, CancellationToken _) => granted.Contains(key));
            return mock.Object;
        }

        public PresentationPriceCommandHandler Prices(params string[] granted) => new(
            new ItemRepository(db), new PriceListRepository(db, _company), new PriceListItemRepository(db, _company),
            new PresentationPriceRepository(db, _company), new EfAuditReader<PresentationPriceAudit>(db),
            StandardPrecisionPolicyProvider.Instance, Authorizer(granted), _unitOfWork, Context);

        public GetItemPresentationPricesHandler Query(string[] granted) => new(
            new ItemRepository(db), new PresentationPriceRepository(db, _company),
            new EfAuditReader<PresentationPriceAudit>(db), Authorizer(granted), Context);

        public SetItemPriceListsHandler Assignments() => new(
            new ItemRepository(db), new PriceListRepository(db, _company), new PriceListItemRepository(db, _company),
            new PricingRuleRepository(db, _company), new PresentationPriceRepository(db, _company), _unitOfWork,
            _tenant, _company, _user);

        public ReplaceItemPackagingLevelsCommandHandler Packaging()
        {
            var catalog = new Mock<ISriCatalogResolver>();
            catalog.Setup(x => x.ResolveUomsAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Dictionary<string, SriUomInfo>());
            catalog.Setup(x => x.ResolveVatRatesAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Dictionary<string, SriVatInfo>());
            catalog.Setup(x => x.ResolveIceRatesAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Dictionary<string, SriIceInfo>());
            return new(new ItemRepository(db), new PurchaseInvoiceRepository(db, _company), _tenant, _user, catalog.Object,
                Mock.Of<IItemTypeRepository>(), Mock.Of<IBusinessPartnerRepository>(), StandardPrecisionPolicyProvider.Instance,
                new PresentationPriceRepository(db, _company), _unitOfWork);
        }
    }
}
