using ERP.Application.Common;
using ERP.Application.Common.Interfaces;
using ERP.Application.Items.UseCases.AddItemVariant;
using ERP.Application.Items.UseCases.AttributeDefinitions;
using ERP.Application.Items.UseCases.AttributeGroups;
using ERP.Application.Items.UseCases.Brands;
using ERP.Application.Items.UseCases.CategoryNodes;
using ERP.Application.Modules.Items.UseCases;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Enums;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Items.ValueObjects;
using ERP.Domain.Tenants.Entities;
using ERP.Infrastructure.Persistence;
using ERP.Infrastructure.Persistence.Interceptors;
using ERP.Infrastructure.Persistence.Repositories.Items;
using ERP.Infrastructure.Seeding.Steps;
using FluentAssertions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Npgsql;
using Testcontainers.PostgreSql;

namespace ERP.Infrastructure.Tests.Persistence.Items;

/// <summary>Un contenedor con la baseline completa; cada prueba crea su propio tenant y empresas.</summary>
public sealed class ItemCatalogCompanyScopeFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder().WithImage("postgres:16-alpine").Build();
    private static int _ruc;

    public Guid Actor { get; } = Guid.NewGuid();

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        await using var db = Context(Guid.Empty, Guid.Empty);
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync() => await _postgres.DisposeAsync();

    public ErpDbContext Context(Guid tenant, Guid company) => new(
        new DbContextOptionsBuilder<ErpDbContext>().UseNpgsql(_postgres.GetConnectionString())
            .AddInterceptors(new CompanyTenantInterceptor(), new NewChildEntityTrackingInterceptor()).Options,
        Tenant(tenant), Mock.Of<IPublisher>(), Company(company));

    public static ICurrentTenant Tenant(Guid id) => Mock.Of<ICurrentTenant>(x => x.TenantId == id);

    public static ICurrentCompany Company(Guid id) =>
        Mock.Of<ICurrentCompany>(x => x.CompanyId == id && x.HasCompanyContext == (id != Guid.Empty));

    public ICurrentUser User => Mock.Of<ICurrentUser>(x => x.UserId == Actor);

    /// <summary>Tenant con las empresas A y B.</summary>
    public async Task<(Guid Tenant, Guid A, Guid B)> TenantWithTwoCompaniesAsync()
    {
        await using var db = Context(Guid.Empty, Guid.Empty);
        var tenant = ERP.Domain.Tenants.Entities.Tenant.Create("Catalogs", $"ic-{Guid.NewGuid():N}"[..16], Actor);
        var a = NewCompany(tenant.Id, "Catalogs A");
        var b = NewCompany(tenant.Id, "Catalogs B");
        db.Tenants.Add(tenant);
        db.Companies.AddRange(a, b);
        await db.SaveChangesAsync();
        return (tenant.Id, a.Id, b.Id);
    }

    private Company NewCompany(Guid tenant, string name) => ERP.Domain.Modules.Company.Entities.Company.CreateManaged(
        tenant, $"179{Interlocked.Increment(ref _ruc):D7}001", name, createdBy: Actor);
}

/// <summary>
/// ITEM-CATALOG-COMPANY-SCOPE-01: marcas, categorías, tipos de ítem, grupos y definiciones de atributos
/// pertenecen a Tenant + Company. Handlers, repositorios, filtros y restricciones reales sobre PostgreSQL.
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class ItemCatalogCompanyScopePostgreSqlTests(ItemCatalogCompanyScopeFixture f)
    : IClassFixture<ItemCatalogCompanyScopeFixture>
{
    private sealed record Catalog(
        Guid Tenant, Guid Company, Guid Brand, Guid Category, Guid Type, Guid Group, Guid Attribute, Guid Item, Guid Variant);

    /// <summary>Catálogo completo de una empresa creado con los casos de uso; los códigos son iguales en todas.</summary>
    private async Task<Catalog> SeedAsync(Guid tenant, Guid company)
    {
        await using var db = f.Context(tenant, company);
        var brand = (await CreateBrand(db, tenant, company, "SAME")).Value!.Id;
        var category = (await CreateCategory(db, tenant, company, "SAME", null)).Value!.Id;
        var type = (await CreateType(db, tenant, company, "SAME")).Value!.Id;
        var group = (await CreateGroup(db, tenant, company, "SAME")).Value!.Id;
        var attribute = (await CreateAttribute(db, tenant, company, group, "SAME")).Value!.Id;

        var item = Item.Create(tenant, "SAME", "Item", "Item", type, "UNIT", ItemTaxConfig.Create("4", "4"),
            ItemSaleConfig.Create(), ItemStockConfig.Create(), f.Actor, category, brand, companyId: company);
        var variant = item.AddVariant([(attribute, "L")], "SAME-L", 0, f.Actor);
        await new ItemRepository(db).AddAsync(item);
        await db.SaveChangesAsync();
        return new(tenant, company, brand, category, type, group, attribute, item.Id, variant.Id);
    }

    private Task<Result<ERP.Application.Items.DTOs.BrandDto>> CreateBrand(ErpDbContext db, Guid t, Guid c, string code) =>
        new CreateBrandCommandHandler(new ItemCatalogRepository(db), ItemCatalogCompanyScopeFixture.Tenant(t),
            ItemCatalogCompanyScopeFixture.Company(c), f.User).Handle(new(code, "Marca"), default);

    private Task<Result<ERP.Application.Items.DTOs.CategoryNodeDto>> CreateCategory(
        ErpDbContext db, Guid t, Guid c, string code, Guid? parent) =>
        new CreateCategoryNodeCommandHandler(new CategoryNodeRepository(db), Depth(), ItemCatalogCompanyScopeFixture.Tenant(t),
            ItemCatalogCompanyScopeFixture.Company(c), f.User).Handle(new(parent, code, "Categoría", null, "Category"), default);

    private Task<Result<ItemTypeDto>> CreateType(ErpDbContext db, Guid t, Guid c, string code) =>
        new CreateItemTypeHandler(new ItemTypeRepository(db), ItemCatalogCompanyScopeFixture.Tenant(t),
            ItemCatalogCompanyScopeFixture.Company(c), f.User).Handle(new(code, "Tipo"), default);

    private Task<Result<ERP.Application.Items.DTOs.AttributeGroupDto>> CreateGroup(ErpDbContext db, Guid t, Guid c, string code) =>
        new CreateAttributeGroupCommandHandler(new AttributeGroupRepository(db), ItemCatalogCompanyScopeFixture.Tenant(t),
            ItemCatalogCompanyScopeFixture.Company(c), f.User).Handle(new(code, "Grupo"), default);

    private static Task<Result<ERP.Application.Items.DTOs.AttributeDefinitionDto>> CreateAttribute(
        ErpDbContext db, Guid t, Guid c, Guid group, string code) =>
        new CreateAttributeDefinitionCommandHandler(new AttributeDefinitionRepository(db), new AttributeGroupRepository(db),
            ItemCatalogCompanyScopeFixture.Tenant(t), ItemCatalogCompanyScopeFixture.Company(c))
            .Handle(new(group, code, "Atributo", AttributeDataType.Text, IsVariantAxis: true), default);

    private static ICatalogConfigurationResolver Depth()
    {
        var depth = new Mock<ICatalogConfigurationResolver>();
        depth.Setup(x => x.ResolveMaxCategoryDepthAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(3);
        return depth.Object;
    }

    [Fact]
    public async Task Same_codes_live_in_each_company_and_reads_never_cross()
    {
        var (tenant, a, b) = await f.TenantWithTwoCompaniesAsync();
        var (otherTenant, c, _) = await f.TenantWithTwoCompaniesAsync();
        var catalogs = new[] { await SeedAsync(tenant, a), await SeedAsync(tenant, b), await SeedAsync(otherTenant, c) };

        foreach (var own in catalogs)
        {
            await using var db = f.Context(own.Tenant, own.Company);
            (await new ItemCatalogRepository(db).GetBrandsAsync(own.Tenant)).Select(x => x.Id).Should().Equal(own.Brand);
            (await new CategoryNodeRepository(db).GetAllAsync(own.Tenant, true)).Select(x => x.Id).Should().Equal(own.Category);
            (await new ItemTypeRepository(db).ListAsync(own.Tenant, false)).Select(x => x.Id).Should().Equal(own.Type);
            (await new AttributeGroupRepository(db).GetAllAsync(own.Tenant, default)).Select(x => x.Id).Should().Equal(own.Group);
            (await new AttributeDefinitionRepository(db).GetAllAsync(own.Tenant, null, default)).Select(x => x.Id)
                .Should().Equal(own.Attribute);
        }

        await using var noCompany = f.Context(tenant, Guid.Empty);
        (await noCompany.Brands.CountAsync() + await noCompany.ItemCategoryNodes.CountAsync() + await noCompany.ItemTypes.CountAsync()
            + await noCompany.AttributeGroups.CountAsync() + await noCompany.AttributeDefinitions.CountAsync())
            .Should().Be(0, "sin empresa el filtro es fail-closed");
    }

    [Fact]
    public async Task Duplicate_codes_inside_a_company_are_rejected_by_use_cases_and_by_postgresql()
    {
        var (tenant, a, _) = await f.TenantWithTwoCompaniesAsync();
        var own = await SeedAsync(tenant, a);
        await using (var db = f.Context(tenant, a))
        {
            (await CreateBrand(db, tenant, a, "same")).IsSuccess.Should().BeFalse();
            (await CreateCategory(db, tenant, a, "same", null)).IsSuccess.Should().BeFalse();
            (await CreateType(db, tenant, a, "SAME")).IsSuccess.Should().BeFalse();
            (await CreateGroup(db, tenant, a, "same")).IsSuccess.Should().BeFalse();
            (await CreateAttribute(db, tenant, a, own.Group, "same")).IsSuccess.Should().BeFalse();
            // La unicidad de atributos sigue siendo por grupo.
            var group = (await CreateGroup(db, tenant, a, "OTHER")).Value!.Id;
            (await CreateAttribute(db, tenant, a, group, "SAME")).IsSuccess.Should().BeTrue();
        }

        object[] duplicates =
        [
            Brand.Create(tenant, a, "SAME", "X", f.Actor),
            ItemCategoryNode.Create(tenant, a, "SAME", "X", CategoryNodeLevel.Category, f.Actor),
            ItemTypeDefinition.Create(tenant, a, "SAME", "X", 0, f.Actor),
            AttributeGroup.Create(tenant, a, "SAME", "X"),
            AttributeDefinition.Create(tenant, a, own.Group, "SAME", "X", AttributeDataType.Text),
        ];
        foreach (var duplicate in duplicates)
        {
            await using var db = f.Context(tenant, a);
            db.Add(duplicate);
            var save = () => db.SaveChangesAsync();
            (await save.Should().ThrowAsync<DbUpdateException>(duplicate.GetType().Name))
                .WithInnerException<PostgresException>().Which.SqlState.Should().Be(PostgresErrorCodes.UniqueViolation);
        }
    }

    [Fact]
    public async Task Another_company_catalog_cannot_be_read_or_modified()
    {
        var (tenant, a, b) = await f.TenantWithTwoCompaniesAsync();
        var foreign = await SeedAsync(tenant, a);
        await using var db = f.Context(tenant, b);
        var brands = new ItemCatalogRepository(db);
        var nodes = new CategoryNodeRepository(db);
        var types = new ItemTypeRepository(db);
        var groups = new AttributeGroupRepository(db);
        var attributes = new AttributeDefinitionRepository(db);
        var t = ItemCatalogCompanyScopeFixture.Tenant(tenant);

        var codes = new[]
        {
            (await new GetBrandByIdQueryHandler(brands).Handle(new(foreign.Brand), default)).Code,
            (await new UpdateBrandCommandHandler(brands, f.User).Handle(new(foreign.Brand, "X", "X"), default)).Code,
            (await new EnableBrandCommandHandler(brands, f.User).Handle(new(foreign.Brand), default)).Code,
            (await new DisableBrandCommandHandler(brands, f.User).Handle(new(foreign.Brand), default)).Code,
            (await new GetCategoryNodeByIdQueryHandler(nodes).Handle(new(foreign.Category), default)).Code,
            (await new UpdateCategoryNodeCommandHandler(nodes, t, f.User).Handle(new(foreign.Category, "X", "X", null, 0), default)).Code,
            (await new EnableCategoryNodeCommandHandler(nodes, f.User).Handle(new(foreign.Category), default)).Code,
            (await new DisableCategoryNodeCommandHandler(nodes, f.User).Handle(new(foreign.Category), default)).Code,
            (await new GetItemTypeByIdHandler(types, t).Handle(new(foreign.Type), default)).Code,
            (await new UpdateItemTypeHandler(types, t, f.User).Handle(new(foreign.Type, "X", 0), default)).Code,
            (await new ToggleItemTypeHandler(types, t, f.User).Handle(new(foreign.Type), default)).Code,
            (await new GetAttributeGroupByIdQueryHandler(groups, t).Handle(new(foreign.Group), default)).Code,
            (await new UpdateAttributeGroupCommandHandler(groups, t, f.User).Handle(new(foreign.Group, "X"), default)).Code,
            (await new EnableAttributeGroupCommandHandler(groups, t, f.User).Handle(new(foreign.Group), default)).Code,
            (await new DisableAttributeGroupCommandHandler(groups, t, f.User).Handle(new(foreign.Group), default)).Code,
            (await new GetAttributeDefinitionByIdQueryHandler(attributes, t).Handle(new(foreign.Attribute), default)).Code,
            (await new UpdateAttributeDefinitionCommandHandler(attributes, t, f.User)
                .Handle(new(foreign.Attribute, "X", true, null, false, 0), default)).Code,
            (await new EnableAttributeDefinitionCommandHandler(attributes, t, f.User).Handle(new(foreign.Attribute), default)).Code,
            (await new DisableAttributeDefinitionCommandHandler(attributes, t, f.User).Handle(new(foreign.Attribute), default)).Code,
        };

        codes.Should().OnlyContain(code => code == ApiResponseCodes.Common.NotFound);
        await using var owner = f.Context(tenant, a);
        (await owner.Brands.SingleAsync()).Should().Match<Brand>(x => x.Name == "Marca" && x.IsActive);
        (await owner.ItemTypes.SingleAsync()).Should().Match<ItemTypeDefinition>(x => x.Name == "Tipo" && x.IsActive);
    }

    [Fact]
    public async Task Use_cases_reject_references_to_another_company()
    {
        var (tenant, a, b) = await f.TenantWithTwoCompaniesAsync();
        var foreign = await SeedAsync(tenant, a);
        var own = await SeedAsync(tenant, b);
        await using var db = f.Context(tenant, b);

        (await CreateCategory(db, tenant, b, "CHILD", foreign.Category)).Code.Should().Be(ApiResponseCodes.Common.NotFound);
        (await CreateAttribute(db, tenant, b, foreign.Group, "CHILD")).Code.Should().Be(ApiResponseCodes.Common.NotFound);
        var variants = new AddItemVariantCommandHandler(new ItemRepository(db), new AttributeDefinitionRepository(db),
            ItemCatalogCompanyScopeFixture.Tenant(tenant), f.User);
        (await variants.Handle(new(own.Item, [new(own.Attribute, "M"), new(foreign.Attribute, "M")], "MIXED"), default))
            .Code.Should().Be(ApiResponseCodes.Common.NotFound);
        (await variants.Handle(new(own.Item, [new(own.Attribute, "M")], "OWN-M"), default)).IsSuccess.Should().BeTrue();

        await using var verify = f.Context(tenant, b);
        (await verify.ItemVariants.CountAsync()).Should().Be(2);
        (await verify.ItemCategoryNodes.CountAsync()).Should().Be(1);
        (await verify.ItemVariantAttributes.Select(x => EF.Property<Guid>(x, "CompanyId")).Distinct().ToListAsync())
            .Should().Equal(b);
    }

    [Theory]
    [InlineData("UPDATE items SET brand_id = {0} WHERE id = {1}", "brand", "item")]
    [InlineData("UPDATE items SET category_node_id = {0} WHERE id = {1}", "category", "item")]
    [InlineData("UPDATE items SET item_type_id = {0} WHERE id = {1}", "type", "item")]
    [InlineData("UPDATE item_category_nodes SET \"ParentId\" = {0} WHERE \"Id\" = {1}", "category", "category")]
    [InlineData("UPDATE attribute_definitions SET group_id = {0} WHERE id = {1}", "group", "attribute")]
    [InlineData("UPDATE item_variant_attributes SET attribute_definition_id = {0} WHERE variant_id = {1}", "attribute", "variant")]
    [InlineData("UPDATE item_variant_attributes SET variant_id = {0} WHERE variant_id = {1}", "variant", "variant")]
    public async Task Postgresql_rejects_references_to_another_company(string sql, string target, string row)
    {
        var (tenant, a, b) = await f.TenantWithTwoCompaniesAsync();
        var foreign = await SeedAsync(tenant, a);
        var own = await SeedAsync(tenant, b);
        static Guid Pick(Catalog c, string key) => key switch
        {
            "brand" => c.Brand,
            "category" => c.Category,
            "type" => c.Type,
            "group" => c.Group,
            "attribute" => c.Attribute,
            "item" => c.Item,
            _ => c.Variant,
        };
        await using var db = f.Context(tenant, b);
        var update = () => db.Database.ExecuteSqlRawAsync(sql, Pick(foreign, target), Pick(own, row));
        (await update.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.ForeignKeyViolation);
    }

    [Fact]
    public async Task Hierarchy_belongs_to_the_company_and_deleting_a_variant_still_cascades_to_its_attributes()
    {
        var (tenant, a, b) = await f.TenantWithTwoCompaniesAsync();
        foreach (var company in new[] { a, b })
        {
            var own = await SeedAsync(tenant, company);
            await using var db = f.Context(tenant, company);
            var child = (await CreateCategory(db, tenant, company, "CHILD", own.Category)).Value!;
            var leaf = (await CreateCategory(db, tenant, company, "LEAF", child.Id)).Value!;
            leaf.Path.Should().Be($"/{own.Category}/{child.Id}/{leaf.Id}");
            (await CreateCategory(db, tenant, company, "DEEP", leaf.Id)).IsSuccess.Should().BeFalse("profundidad máxima 3");
            (await new CategoryNodeRepository(db).GetDescendantsByPathAsync(tenant, "/")).Should().HaveCount(3);

            await db.Database.ExecuteSqlRawAsync("DELETE FROM item_variants WHERE id = {0}", own.Variant);
            (await db.ItemVariantAttributes.CountAsync()).Should().Be(0);
            (await db.AttributeDefinitions.CountAsync()).Should().Be(1);
        }
    }

    [Fact]
    public async Task Bootstrap_is_independent_and_idempotent_per_company()
    {
        var (tenant, a, b) = await f.TenantWithTwoCompaniesAsync();
        foreach (var company in new[] { a, a, b, b })
        {
            await using var db = f.Context(Guid.Empty, Guid.Empty);
            await new InventoryBootstrapStep(db, NullLogger<InventoryBootstrapStep>.Instance)
                .ExecuteAsync(new CompanyBootstrapContext(tenant, company, f.Actor));
        }

        var ids = new List<Guid>();
        foreach (var company in new[] { a, b })
        {
            await using var db = f.Context(tenant, company);
            var types = await db.ItemTypes.OrderBy(x => x.SortOrder).ToListAsync();
            types.Select(x => x.Code).Should().Equal("Physical", "Service", "Digital", "Kit", "Bundle");
            types.Should().OnlyContain(x => x.IsSystemSeeded && x.IsActive);
            var brand = await db.Brands.SingleAsync();
            (brand.Code, brand.IsSystemSeeded).Should().Be((Brand.NoAplicaCode, true));
            var category = await db.ItemCategoryNodes.SingleAsync();
            (category.Code, category.IsSystemSeeded, category.Path)
                .Should().Be((ItemCategoryNode.NoAplicaCode, true, $"/{category.Id}"));
            ids.AddRange([.. types.Select(x => x.Id), brand.Id, category.Id]);
        }
        ids.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task Clean_install_matches_the_model()
    {
        await using var db = f.Context(Guid.Empty, Guid.Empty);
        db.Database.HasPendingModelChanges().Should().BeFalse();
        (await db.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
        (await db.Database.GetAppliedMigrationsAsync()).Should().Equal("20261101012214_InitialProductionBaseline");
    }
}
