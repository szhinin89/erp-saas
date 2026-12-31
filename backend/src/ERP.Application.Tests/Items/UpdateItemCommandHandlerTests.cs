using ERP.Application.Common.Services;
using ERP.Application.Common;
using ERP.Application.Common.Persistence;
using ERP.Application.Items.UseCases.UpdateItem;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Items.ValueObjects;
using FluentAssertions;
using Moq;

namespace ERP.Application.Tests.Items;

/// <summary>
/// Regresión: UpdateItemCommandHandler debe hacer merge incremental de los VOs
/// (SaleConfig/TaxConfig), nunca reconstrucción destructiva. Un Update parcial jamás
/// puede resetear IsFavorite a un valor no enviado por el cliente.
/// </summary>
public sealed class UpdateItemCommandHandlerTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid ItemTypeId = Guid.NewGuid();

    private static Item CreateItem(bool isFavorite, decimal? baseSalePrice = 10m)
    {
        var item = Item.Create(
            TenantId,
            "SKU-001",
            "Item de prueba",
            "Descripción de prueba",
            ItemTypeId,
            "UNIT",
            ItemTaxConfig.Create("10", "10"),
            ItemSaleConfig.Create(isFavorite: isFavorite),
            ItemStockConfig.Create(),
            UserId,
            baseSalePrice: baseSalePrice,
            companyId: Guid.NewGuid()
        );
        return item;
    }

    private (UpdateItemCommandHandler handler, Mock<IItemRepository> repo) BuildHandler(Item item)
    {
        var repo = new Mock<IItemRepository>();
        repo.Setup(r => r.GetByIdWithSpecialTaxConfigurationsAsync(item.Id, TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(item);
        repo.Setup(r =>
                r.ExistsBySkuAsync(
                    It.IsAny<string>(),
                    TenantId,
                    item.Id,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(false);
        repo.Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var categoryRepo = new Mock<ICategoryNodeRepository>();
        var itemTypeRepo = new Mock<IItemTypeRepository>();
        itemTypeRepo
            .Setup(r => r.GetByIdAsync(TenantId, ItemTypeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ItemTypeDefinition.Create(TenantId, Guid.NewGuid(), "FISICO", "Físico", 1, UserId));

        var tenant = new Mock<ICurrentTenant>();
        tenant.SetupGet(t => t.TenantId).Returns(TenantId);

        var user = new Mock<ICurrentUser>();
        user.SetupGet(u => u.UserId).Returns(UserId);

        var sri = new Mock<ISriCatalogResolver>();
        sri.Setup(s =>
                s.ResolveUomsAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(new Dictionary<string, SriUomInfo>());

        sri.Setup(x => x.ResolveVatRatesAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, SriVatInfo> { ["4"] = new("Venta", 15), ["0"] = new("Compra", 0) });
        var dbEx = new Mock<IDatabaseExceptionTranslator>();

        var handler = new UpdateItemCommandHandler(
            repo.Object,
            categoryRepo.Object,
            Mock.Of<IItemCatalogRepository>(),
            itemTypeRepo.Object,
            tenant.Object,
            user.Object,
            sri.Object,
            dbEx.Object,
            Mock.Of<ICurrentCompany>(c => c.CompanyId == Guid.NewGuid()),
            Mock.Of<ICompanyClock>(),
            CreateItemCommandHandlerTests.SpecialTaxCatalog()
        );

        return (handler, repo);
    }

    private static UpdateItemCommand ValidCommand(Guid id, decimal baseSalePrice) =>
        new(
            Id: id,
            SKU: "SKU-001",
            ShortName: "Item de prueba",
            Description: "Descripción de prueba",
            DefaultUomCode: "UNIT",
            BaseSalePrice: baseSalePrice, SaleVatCode: "4", PurchaseVatCode: "0"
        );

    [Fact]
    public async Task Update_sin_IsFavorite_preserva_el_valor_existente()
    {
        // Caso 1: item creado con IsFavorite=true, editado sin tocar ese campo.
        var item = CreateItem(isFavorite: true);
        var (handler, _) = BuildHandler(item);

        var result = await handler.Handle(ValidCommand(item.Id, 15m), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        item.SaleConfig.IsFavorite.Should()
            .BeTrue("un Update que no envía IsFavorite no debe resetearlo");
    }

    // ADR-053 §18 / ADR-032 — editar el ICE/IRBPNR reconfigura la misma fila por impuesto; quitarlo
    // la desactiva (nunca se borra) y volver a gravar el ítem la reactiva.
    [Fact]
    public async Task Editar_los_impuestos_especiales_reconfigura_desactiva_y_reactiva_sin_borrar()
    {
        var item = CreateItem(isFavorite: false);
        var (handler, _) = BuildHandler(item);
        Task<ERP.Application.Common.Result<ERP.Application.Items.DTOs.ItemDto>> Save(string? ice, string? irbpnr) =>
            handler.Handle(ValidCommand(item.Id, 10m) with { ExciseTaxCode = ice, IrbpnrCode = irbpnr }, CancellationToken.None);
        (string, string, bool)[] Rows() =>
            item.SpecialTaxConfigurations.Select(c => (c.SriTaxCategoryCode, c.TaxCatalogCode, c.IsActive))
                .OrderBy(r => r.SriTaxCategoryCode).ToArray();

        (await Save("3031", "5001")).IsSuccess.Should().BeTrue();
        Rows().Should().Equal(("3", "3031", true), ("5", "5001", true));
        var iceRow = item.SpecialTaxConfigurations.Single(c => c.SriTaxCategoryCode == "3");

        (await Save("3053", null)).IsSuccess.Should().BeTrue();
        Rows().Should().Equal(("3", "3053", true), ("5", "5001", false));
        item.SpecialTaxConfigurations.Single(c => c.SriTaxCategoryCode == "3").Should().BeSameAs(iceRow);

        (await Save(null, "5001")).IsSuccess.Should().BeTrue();
        Rows().Should().Equal(("3", "3053", false), ("5", "5001", true));
        item.SpecialTaxConfigurations.Should().HaveCount(2, "una fila por impuesto: nada se borra");
    }

    // Configuración histórica no operable (anterior a la regla): editar el ítem sin cambiarla la conserva;
    // nunca se modifica automáticamente ni bloquea la edición de otros datos.
    [Fact]
    public async Task Una_configuracion_historica_no_operable_se_conserva_al_editar_otros_datos()
    {
        var item = CreateItem(isFavorite: false);
        item.ReplaceSpecialTaxConfigurations([("3", "3600")], UserId);
        var (handler, _) = BuildHandler(item);

        var kept = await handler.Handle(
            ValidCommand(item.Id, 12m) with { ExciseTaxCode = "3600" }, CancellationToken.None);
        kept.IsSuccess.Should().BeTrue(kept.Error);
        item.BaseSalePrice.Should().Be(12m);
        item.SpecialTaxConfigurations.Single().Should().Match<ItemSpecialTaxConfiguration>(c =>
            c.TaxCatalogCode == "3600" && c.IsActive);

        var removed = await handler.Handle(ValidCommand(item.Id, 12m), CancellationToken.None);
        removed.IsSuccess.Should().BeTrue();
        item.SpecialTaxConfigurations.Single().IsActive.Should().BeFalse("quitarla es una decisión explícita");

        var reselected = await handler.Handle(
            ValidCommand(item.Id, 12m) with { ExciseTaxCode = "3600" }, CancellationToken.None);
        reselected.IsSuccess.Should().BeFalse("volver a elegir una tarifa no operable es configuración nueva");
    }

    [Fact]
    public async Task Editar_con_un_impuesto_especial_no_operable_no_modifica_el_item()
    {
        var item = CreateItem(isFavorite: false);
        var (handler, repo) = BuildHandler(item);

        var result = await handler.Handle(
            ValidCommand(item.Id, 10m) with { ExciseTaxCode = "3600" }, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        item.SpecialTaxConfigurations.Should().BeEmpty();
        repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Update_parcial_de_precio_no_pierde_IsFavorite()
    {
        // Caso 2: Update parcial (solo precio) no debe perder ningún otro campo ya persistido.
        var item = CreateItem(isFavorite: true, baseSalePrice: 10m);
        var (handler, _) = BuildHandler(item);

        var result = await handler.Handle(ValidCommand(item.Id, 99.99m), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        item.BaseSalePrice.Should().Be(99.99m);
        item.SaleConfig.IsFavorite.Should().BeTrue();
    }
}
