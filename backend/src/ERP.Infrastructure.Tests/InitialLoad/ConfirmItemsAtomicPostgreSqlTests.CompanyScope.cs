using ERP.Application.Common;
using ERP.Application.Items.UseCases.CreateItem;
using ERP.Application.Items.UseCases.UpdateItem;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Items.Entities;
using ERP.Infrastructure.Persistence;
using FluentAssertions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.Infrastructure.Tests.InitialLoad;

/// <summary>ITEM-CATALOG-COMPANY-SCOPE-01: importación y alta/edición de ítems con dos empresas del mismo tenant.</summary>
public sealed partial class ConfirmItemsAtomicPostgreSqlTests
{
    /// <summary>Cambia el contexto a una empresa nueva del mismo tenant, con su propio tipo Physical.</summary>
    private async Task SwitchToNewCompanyAsync()
    {
        var company = Company.CreateManaged(
            _tenant, Interlocked.Increment(ref _nextTaxNumber) + "001", "Segunda S.A.", createdBy: _user);
        _company = company.Id;
        await using var scope = _services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var type = ItemTypeDefinition.Create(_tenant, _company, "Physical", "Físico", 1, _user);
        _type = type.Id;
        db.Companies.Add(company);
        db.Set<ItemTypeDefinition>().Add(type);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Catalogos_de_otra_empresa_del_tenant_no_se_reutilizan_ni_generan_sufijo()
    {
        var first = await UploadedBatchAsync(("FIRST", "Van Camps", "Van Camps"));
        await ValidateAsync(first);
        (await ConfirmAsync(first)).IsSuccess.Should().BeTrue();
        var (firstCompany, firstType) = (_company, _type);
        await SwitchToNewCompanyAsync();

        // Mismo nombre, SKU y barcode; "Existing Brand" existe solo en la primera empresa.
        var second = await UploadedBatchAsync(
            ("FIRST", "Van Camps", "Van Camps"), ("SECOND", "Existing Category", "Existing Brand"));
        (await ValidateAsync(second)).Value!.IssueRows.Should().Be(0);
        var result = await ConfirmAsync(second);

        result.IsSuccess.Should().BeTrue(result.Error);
        await using var scope = _services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var brands = await db.Set<Brand>().ToListAsync();
        var categories = await db.Set<ItemCategoryNode>().ToListAsync();
        brands.Select(b => b.Code).Should().BeEquivalentTo("VANCAMPS", "EXISTINGBRAND");
        categories.Select(c => c.Code).Should().BeEquivalentTo("VANCAMPS", "EXISTINGCATEGORY");
        brands.Should().OnlyContain(b => b.CompanyId == _company && b.Id != _brand);
        categories.Should().OnlyContain(c => c.CompanyId == _company && c.Id != _category);
        var items = await db.Items.ToListAsync();
        items.Should().HaveCount(2).And.OnlyContain(i => i.ItemTypeId == _type && i.ItemTypeId != firstType);
        items.Should().OnlyContain(i => brands.Any(b => b.Id == i.BrandId) && categories.Any(c => c.Id == i.CategoryNodeId));
        (await db.Set<Brand>().IgnoreQueryFilters().CountAsync(b => b.CompanyId == firstCompany)).Should().Be(2);
    }

    [Fact]
    public async Task Alta_y_edicion_rechazan_catalogos_de_otra_empresa()
    {
        var (foreignType, foreignCategory, foreignBrand) = (_type, _category, _brand);
        await SwitchToNewCompanyAsync();
        await using var scope = _services.CreateAsyncScope();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        CreateItemCommand Create(string sku, Guid? type = null, Guid? category = null, Guid? brand = null) => new(
            SKU: sku, ShortName: sku, Description: sku, ItemTypeId: type ?? _type, DefaultUomCode: "19",
            BaseSalePrice: 1m, SaleVatCode: "4", PurchaseVatCode: "0", Barcodes: [new("BC-" + sku, "Internal", true)],
            CategoryNodeId: category, BrandId: brand);
        var own = await mediator.Send(new ERP.Application.Items.UseCases.Brands.CreateBrandCommand("OWN", "Propia"));
        var ownCategory = await mediator.Send(
            new ERP.Application.Items.UseCases.CategoryNodes.CreateCategoryNodeCommand(null, "OWN", "Propia", null, "Category"));

        (await mediator.Send(Create("T", foreignType, ownCategory.Value!.Id, own.Value!.Id))).Error
            .Should().StartWith("El tipo de ítem seleccionado no existe.");
        (await mediator.Send(Create("C", null, foreignCategory, own.Value.Id))).Code.Should().Be(ApiResponseCodes.Common.NotFound);
        (await mediator.Send(Create("B", null, ownCategory.Value.Id, foreignBrand))).Code.Should().Be(ApiResponseCodes.Common.NotFound);
        var created = await mediator.Send(Create("OK", null, ownCategory.Value.Id, own.Value.Id));
        created.IsSuccess.Should().BeTrue(created.Error);

        UpdateItemCommand Update(Guid? category, Guid? brand) => new(
            Id: created.Value!.Id, SKU: "OK", ShortName: "OK", Description: "OK", DefaultUomCode: "19", BaseSalePrice: 1m,
            SaleVatCode: "4", PurchaseVatCode: "0", CategoryNodeId: category, BrandId: brand);
        (await mediator.Send(Update(foreignCategory, own.Value.Id))).Error.Should().Be("La categoría seleccionada no existe.");
        (await mediator.Send(Update(ownCategory.Value.Id, foreignBrand))).Error.Should().Be("La marca seleccionada no existe.");
        (await mediator.Send(Update(ownCategory.Value.Id, own.Value.Id))).IsSuccess.Should().BeTrue();
    }
}
