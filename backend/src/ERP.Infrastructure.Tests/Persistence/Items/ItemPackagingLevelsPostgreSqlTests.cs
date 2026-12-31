using ERP.Application.Common;
using ERP.Application.Items.UseCases.ItemPackagingLevels;
using ERP.Domain.MasterData.Interfaces;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Items.ValueObjects;
using ERP.Domain.Tenants.Entities;
using ERP.Infrastructure.Persistence;
using ERP.Infrastructure.Persistence.Repositories.Items;
using ERP.Infrastructure.Persistence.Repositories.Pricing;
using ERP.Infrastructure.Persistence.Repositories.Purchases;
using ERP.Infrastructure.Tests.TestData;
using FluentAssertions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Moq;
using Testcontainers.PostgreSql;

namespace ERP.Infrastructure.Tests.Persistence.Items;

/// <summary>
/// OV-OBS-03 — guardar las presentaciones de un ítem cuyas presentaciones se cargan en orden distinto
/// al de su nivel (CAJA con id menor que UNIDAD) devolvía HTTP 500 por el intercambio de niveles bajo
/// <c>uq_item_packaging_level</c>. Base PostgreSQL desechable con la baseline oficial.
/// </summary>
public sealed class ItemPackagingLevelsPostgreSqlTests : IAsyncLifetime
{
    // Ids elegidos para que EF cargue CAJA (nivel 2) antes que UNIDAD (nivel 1).
    private static readonly Guid CajaId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid UnidadId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .Build();
    private readonly Guid _actor = Guid.NewGuid();
    private Guid _tenant;
    private Guid _company;
    private Guid _item;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        await using var db = Context();
        await db.Database.MigrateAsync();
        var tenant = Tenant.Create("Packaging", $"pkg-{Guid.NewGuid():N}"[..16], _actor);
        var company = Company.CreateManaged(tenant.Id, "1790012345001", "Packaging company", createdBy: _actor);
        _tenant = tenant.Id;
        _company = company.Id;
        db.Tenants.Add(tenant);
        db.Companies.Add(company);
        await db.SaveChangesAsync();

        await using var seed = Context();
        var type = ItemTypeDefinition.Create(_tenant, _company, "PKG", "Packaging", 0, _actor);
        var item = Item.Create(_tenant, "PKG-001", "Producto", "Producto", type.Id, "UNIT",
            ItemTaxConfig.Create("4", "4"), ItemSaleConfig.Create(), ItemStockConfig.Create(), _actor,
            companyId: _company);
        _item = item.Id;
        seed.ItemTypes.Add(type);
        seed.Items.Add(item);
        await seed.SaveChangesAsync();
        AddLevel(seed, ItemPackagingLevel.Create(_item, _tenant, UnidadId, "UNIDAD X1", 1, 1m, "UNIT",
            null, null, isBaseUnit: true, isPurchaseDefault: true, isSaleDefault: true, _actor));
        AddLevel(seed, ItemPackagingLevel.Create(_item, _tenant, CajaId, "CAJA x12", 2, 12m, "CJ",
            null, null, isBaseUnit: false, isPurchaseDefault: false, isSaleDefault: false, _actor));
        await seed.SaveChangesAsync();
    }

    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    [Fact]
    public async Task Reversed_load_order_is_returned_by_level_and_a_third_presentation_keeps_existing_identities()
    {
        await using (var probe = Context())
        {
            var loaded = await new ItemRepository(probe).GetByIdAsync(_item, _tenant);
            loaded!.PackagingLevels.Select(p => p.Id).Should().Equal([CajaId, UnidadId],
                "la precondición reproduce el orden inverso al nivel");
        }

        await using var db = Context();
        var result = await Handler(db).Handle(Command(
            Existing(UnidadId, "UNIDAD X1", 1, 1m, "UNIT", baseUnit: true, purchase: true, sale: true),
            Existing(CajaId, "CAJA x12", 2, 12m, "CJ"),
            new PackagingLevelInput(null, "FRACCION 1/3", 3, 0.333333m, "FRC")), default);

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.PackagingLevels.Select(p => p.Level).Should().Equal(1, 2, 3);
        var rows = await Rows();
        rows.Should().HaveCount(3);
        rows.Single(r => r.Id == UnidadId).Should().Be(new Row(UnidadId, "UNIDAD X1", 1, 1m, true, true, true, true));
        rows.Single(r => r.Id == CajaId).Should().Be(new Row(CajaId, "CAJA x12", 2, 12m, false, false, false, true));
        var fraction = rows.Single(r => r.Id != UnidadId && r.Id != CajaId);
        fraction.Level.Should().Be(3);
        fraction.BaseQuantity.Should().Be(0.333333m);
    }

    [Fact]
    public async Task Editing_an_existing_presentation_and_saving_repeatedly_keep_identity_level_and_flags()
    {
        await using (var edit = Context())
        {
            var result = await Handler(edit).Handle(Command(
                Existing(UnidadId, "UNIDAD X1", 1, 1m, "UNIT", baseUnit: true, purchase: true, sale: true),
                Existing(CajaId, "CAJA x24", 2, 24m, "CJ")), default);
            result.IsSuccess.Should().BeTrue(result.Error);
        }

        for (var attempt = 0; attempt < 2; attempt++)
        {
            await using var again = Context();
            var unchanged = await Handler(again).Handle(Command(
                Existing(UnidadId, "UNIDAD X1", 1, 1m, "UNIT", baseUnit: true, purchase: true, sale: true),
                Existing(CajaId, "CAJA x24", 2, 24m, "CJ")), default);
            unchanged.IsSuccess.Should().BeTrue(unchanged.Error);
        }

        (await Rows()).Should().BeEquivalentTo([
            new Row(UnidadId, "UNIDAD X1", 1, 1m, true, true, true, true),
            new Row(CajaId, "CAJA x24", 2, 24m, false, false, false, true),
        ]);
    }

    public static TheoryData<string, string> Rejections => new()
    {
        { "swap", "No se puede cambiar el nivel de la presentación" },
        { "occupied", "El nivel 2 ya pertenece a otra presentación" },
        { "scale", "admite hasta 6 decimales" },
    };

    [Theory]
    [MemberData(nameof(Rejections))]
    public async Task Rejected_saves_return_validation_failure_without_partial_effects(string scenario, string message)
    {
        var before = await Rows();
        var itemAudit = await ItemUpdatedAt();
        PackagingLevelInput[] levels = scenario switch
        {
            // Carga útil del frontend anterior: niveles renumerados por posición.
            "swap" => [
                Existing(CajaId, "CAJA x12", 1, 12m, "CJ"),
                Existing(UnidadId, "UNIDAD X1", 2, 1m, "UNIT", baseUnit: true, purchase: true, sale: true),
                new(null, "FRACCION 1/3", 3, 0.333333m, "FRC"),
            ],
            "occupied" => [
                Existing(UnidadId, "UNIDAD X1", 1, 1m, "UNIT", baseUnit: true, purchase: true, sale: true),
                Existing(CajaId, "CAJA x12", 2, 12m, "CJ"),
                new(null, "FRACCION 1/3", 2, 0.333333m, "FRC"),
            ],
            // Política de prueba: conversionFactorDecimals = 6; 7 decimales directamente en backend.
            _ => [
                Existing(UnidadId, "UNIDAD X1", 1, 1m, "UNIT", baseUnit: true, purchase: true, sale: true),
                Existing(CajaId, "CAJA x12", 2, 12m, "CJ"),
                new(null, "FRACCION 1/3", 3, 0.3333333m, "FRC"),
            ],
        };

        await using var db = Context();
        var result = await Handler(db).Handle(Command(levels), default);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain(message);
        (await Rows()).Should().BeEquivalentTo(before);
        (await ItemUpdatedAt()).Should().Be(itemAudit);
    }

    [Fact]
    public async Task Baseline_matches_the_ef_model_and_creates_the_uom_quantity_index()
    {
        await using var db = Context();
        db.Database.HasPendingModelChanges().Should().BeFalse();
        var indexes = await db.Database.SqlQueryRaw<string>(
            "SELECT indexdef AS \"Value\" FROM pg_indexes WHERE tablename = 'item_packaging_levels' "
            + "AND indexname LIKE 'uq_item_packaging_uom%'").ToListAsync();
        indexes.Should().Equal(
            "CREATE UNIQUE INDEX uq_item_packaging_uom_base_quantity ON public.item_packaging_levels "
            + "USING btree (item_id, uom_code, base_quantity)");
    }

    [Fact]
    public async Task Same_uom_with_different_factors_is_accepted_keeping_existing_identities()
    {
        // OV-OBS-03: Unidad x1 + Caja x6 + Caja x12 + Caja x24, todas las cajas con la UoM "CJ".
        await using var db = Context();
        var result = await Handler(db).Handle(Command(
            Existing(UnidadId, "UNIDAD X1", 1, 1m, "UNIT", baseUnit: true, purchase: true, sale: true),
            Existing(CajaId, "CAJA x12", 2, 12m, "CJ"),
            new PackagingLevelInput(null, "CAJA x6", 3, 6m, "CJ"),
            new PackagingLevelInput(null, "CAJA x24", 4, 24m, "CJ")), default);

        result.IsSuccess.Should().BeTrue(result.Error);
        var rows = await Rows();
        rows.Select(r => (r.Name, r.Level, r.BaseQuantity)).Should().Equal(
            ("UNIDAD X1", 1, 1m), ("CAJA x12", 2, 12m), ("CAJA x6", 3, 6m), ("CAJA x24", 4, 24m));
        rows[0].Id.Should().Be(UnidadId);
        rows[1].Id.Should().Be(CajaId);
        rows[0].Should().Match<Row>(r => r.IsBaseUnit && r.IsPurchaseDefault && r.IsSaleDefault);
    }

    [Theory]
    [InlineData("12")]
    [InlineData("12.000")]
    [InlineData("12.0000000000")]
    public async Task Same_uom_and_numerically_equal_factor_is_a_duplicate_for_validator_and_index(string factor)
    {
        var quantity = decimal.Parse(factor, System.Globalization.CultureInfo.InvariantCulture);
        var command = Command(
            Existing(UnidadId, "UNIDAD X1", 1, 1m, "UNIT", baseUnit: true, purchase: true, sale: true),
            Existing(CajaId, "CAJA x12", 2, 12m, "CJ"),
            new PackagingLevelInput(null, "OTRA CAJA x12", 3, quantity, "cj"));
        var before = await Rows();

        var validation = await new ReplaceItemPackagingLevelsCommandValidator().ValidateAsync(command);
        validation.Errors.Should().ContainSingle(e =>
            e.ErrorMessage == ReplaceItemPackagingLevelsCommandValidator.DuplicateUomQuantityMessage);

        // Sin la validación (handler directo), el índice de la baseline lo rechaza en una sola sentencia.
        await using var db = Context();
        var bypass = () => Handler(db).Handle(command, default);
        (await bypass.Should().ThrowAsync<DbUpdateException>())
            .WithInnerException<Npgsql.PostgresException>()
            .Which.ConstraintName.Should().Be("uq_item_packaging_uom_base_quantity");
        (await Rows()).Should().BeEquivalentTo(before);
    }

    [Fact]
    public async Task An_inactive_presentation_still_holds_its_uom_and_factor()
    {
        await using (var disable = Context())
        {
            var caja = await disable.ItemPackagingLevels.SingleAsync(p => p.Id == CajaId);
            caja.Disable(_actor);
            await disable.SaveChangesAsync();
        }

        await using var db = Context();
        AddLevel(db, ItemPackagingLevel.Create(_item, _tenant, null, "CAJA x12 nueva", 3, 12.00m, "CJ",
            null, null, isBaseUnit: false, isPurchaseDefault: false, isSaleDefault: false, _actor));
        var insert = () => db.SaveChangesAsync();

        (await insert.Should().ThrowAsync<DbUpdateException>())
            .WithInnerException<Npgsql.PostgresException>()
            .Which.ConstraintName.Should().Be("uq_item_packaging_uom_base_quantity");
        var rows = await Rows();
        rows.Should().HaveCount(2);
        rows.Single(r => r.Id == CajaId).IsActive.Should().BeFalse();
    }

    private sealed record Row(
        Guid Id, string Name, int Level, decimal BaseQuantity, bool IsBaseUnit, bool IsPurchaseDefault,
        bool IsSaleDefault, bool IsActive);

    private async Task<List<Row>> Rows()
    {
        await using var db = Context();
        return await db.ItemPackagingLevels.AsNoTracking().Where(p => p.ItemId == _item)
            .OrderBy(p => p.Level)
            .Select(p => new Row(p.Id, p.Name, p.Level, p.BaseQuantity, p.IsBaseUnit, p.IsPurchaseDefault,
                p.IsSaleDefault, p.IsActive))
            .ToListAsync();
    }

    private async Task<DateTime?> ItemUpdatedAt()
    {
        await using var db = Context();
        return (await db.Items.AsNoTracking().SingleAsync(i => i.Id == _item)).UpdatedAt;
    }

    private ReplaceItemPackagingLevelsCommand Command(params PackagingLevelInput[] levels) => new(_item, levels);

    private static PackagingLevelInput Existing(Guid id, string name, int level, decimal baseQuantity, string uom,
        bool baseUnit = false, bool purchase = false, bool sale = false) =>
        new(id, name, level, baseQuantity, uom, IsBaseUnit: baseUnit, IsPurchaseDefault: purchase,
            IsSaleDefault: sale);

    private void AddLevel(ErpDbContext db, ItemPackagingLevel level)
    {
        db.ItemPackagingLevels.Add(level);
        db.Entry(level).Property<Guid>("CompanyId").CurrentValue = _company;
    }

    private ReplaceItemPackagingLevelsCommandHandler Handler(ErpDbContext db)
    {
        var company = Mock.Of<ICurrentCompany>(x =>
            x.CompanyId == _company && x.HasCompanyContext == true && x.IsAuthenticated == true);
        var catalog = new Mock<ISriCatalogResolver>();
        catalog.Setup(x => x.ResolveUomsAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, SriUomInfo>());
        catalog.Setup(x => x.ResolveVatRatesAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, SriVatInfo>());
        catalog.Setup(x => x.ResolveIceRatesAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, SriIceInfo>());
        return new ReplaceItemPackagingLevelsCommandHandler(
            new ItemRepository(db),
            new PurchaseInvoiceRepository(db, company),
            Mock.Of<ICurrentTenant>(x => x.TenantId == _tenant),
            Mock.Of<ICurrentUser>(x => x.UserId == _actor),
            catalog.Object,
            Mock.Of<IItemTypeRepository>(),
            Mock.Of<IBusinessPartnerRepository>(),
            StandardPrecisionPolicyProvider.Instance,
            new PresentationPriceRepository(db, company),
            new UnitOfWork(db));
    }

    private ErpDbContext Context() => new(
        new DbContextOptionsBuilder<ErpDbContext>().UseNpgsql(_postgres.GetConnectionString()).Options,
        Mock.Of<ICurrentTenant>(x => x.TenantId == _tenant),
        Mock.Of<IPublisher>(),
        Mock.Of<ICurrentCompany>(x =>
            x.CompanyId == _company && x.HasCompanyContext == true && x.IsAuthenticated == true));
}
