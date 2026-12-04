using ERP.Domain.Common;
using ERP.Domain.Modules.Inventory.Entities;
using ERP.Domain.Modules.Inventory.Enums;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Interfaces;
using ERP.Domain.Modules.Sales.ValueObjects;
using ERP.Domain.Modules.SriCatalogs.Enums;
using ERP.Infrastructure.Persistence;
using ERP.Infrastructure.Persistence.Repositories;
using ERP.Infrastructure.Persistence.Repositories.Sales;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ERP.Infrastructure.Tests.Persistence.Sales;

/// <summary>
/// PEDIDOS-VENTA-V1 F1 sobre PostgreSQL 16 real: numeración propia, restricciones físicas,
/// concurrencia optimista, atomicidad, alcance y protección de bodegas referenciadas (A-2).
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class SalesOrderPersistencePostgreSqlTests(SalesWarehouseA6Fixture f)
    : IClassFixture<SalesWarehouseA6Fixture>
{
    private readonly Guid _actor = Guid.NewGuid();

    [Fact]
    public async Task El_correlativo_comercial_conserva_la_baseline_y_la_columna_fisica()
    {
        await using var db = f.Context();
        db.Database.HasPendingModelChanges().Should().BeFalse();
        (await db.Database.GetAppliedMigrationsAsync())
            .Should().Equal("20261101012214_InitialProductionBaseline");
        (await db.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
        var entity = db.Model.FindEntityType(typeof(SalesOrderSequence))!;
        var table = Microsoft.EntityFrameworkCore.Metadata.StoreObjectIdentifier.Table(
            "sales_order_sequences", null);
        entity.FindProperty(nameof(SalesOrderSequence.NextOrderNumber))!
            .GetColumnName(table).Should().Be("current_seq");
    }

    private SalesOrder NewOrder(
        string number,
        Guid? warehouseId = null,
        Guid? itemId = null,
        Guid? clientRequestId = null
    ) =>
        SalesOrder.CreateDraft(
            f.TenantId,
            f.CompanyId,
            f.BranchId,
            number,
            new SalesOrderHeader(
                f.Today,
                f.CustomerId,
                "A6 Customer",
                "1710034065",
                PaymentTermSnapshot.Create(f.Term.Id, f.Term.Name, 1, 0),
                null
            ),
            [
                new SalesOrderLineData(
                    null, itemId ?? f.ItemId, "A6-PRODUCT", "A6 product", "A6 product",
                    warehouseId ?? f.WarehouseA, "A", null, "UNIT", "UNIT", 1m, 2.5m, 1.2345678912m,
                    0m, "10", Amounts(2.47m, 0.25m), null, null, null, null, QuantityDecimals: 4
                ),
            ],
            new ClientRequestKey(clientRequestId ?? Guid.NewGuid(), new string('A', 64)),
            _actor
        );

    private static SalesOrderLineAmounts Amounts(decimal taxableBase, decimal vat) =>
        new(
            0m,
            taxableBase,
            taxableBase + vat,
            [new("2", "10", "IVA", 10m, SriTaxCalculationType.Percentage, taxableBase, vat)],
            2.5m
        );

    /// <summary>Reproduce la unidad de trabajo del alta: transacción, número, pedido y commit.</summary>
    private async Task<string> CreateAsync(bool commit = true)
    {
        await using var db = f.Context();
        await using var tx = await db.Database.BeginTransactionAsync();
        var number = await new SalesOrderSequenceRepository(db).CaptureNextAsync(f.TenantId, f.CompanyId);
        db.SalesOrders.Add(NewOrder(number));
        await db.SaveChangesAsync();
        if (commit)
            await tx.CommitAsync();
        else
            await tx.RollbackAsync();
        return number;
    }

    private static int Value(string number) =>
        int.Parse(number[4..], System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task Capturas_concurrentes_producen_numeros_unicos_y_consecutivos()
    {
        var first = Value(await CreateAsync());

        var numbers = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => CreateAsync()));

        numbers.Select(Value).Order().Should().Equal(Enumerable.Range(first + 1, 20));
        await using var db = f.Context();
        (await db.SalesOrderSequences.CountAsync(s => s.CompanyId == f.CompanyId)).Should().Be(1);
    }

    [Fact]
    public async Task Un_rollback_no_consume_numero_ni_deja_filas()
    {
        var before = Value(await CreateAsync());
        await using var db = f.Context();
        var orders = await db.SalesOrders.CountAsync();

        var discarded = await CreateAsync(commit: false);
        var next = await CreateAsync();

        Value(discarded).Should().Be(before + 1);
        next.Should().Be(discarded);
        (await db.SalesOrders.CountAsync()).Should().Be(orders + 1);
    }

    [Fact]
    public async Task Una_linea_invalida_revierte_pedido_lineas_y_numeracion()
    {
        await CreateAsync();
        await using var read = f.Context();
        var before = (
            Orders: await read.SalesOrders.CountAsync(),
            Lines: await read.SalesOrderLines.CountAsync(),
            Sequence: await read.SalesOrderSequences.AsNoTracking().Select(s => s.NextOrderNumber).SingleAsync()
        );

        await using var db = f.Context();
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            var number = await new SalesOrderSequenceRepository(db).CaptureNextAsync(f.TenantId, f.CompanyId);
            db.SalesOrders.Add(NewOrder(number, itemId: Guid.NewGuid()));
            await FluentActions.Awaiting(() => db.SaveChangesAsync()).Should().ThrowAsync<DbUpdateException>();
            await tx.RollbackAsync();
        }

        (await read.SalesOrders.CountAsync()).Should().Be(before.Orders);
        (await read.SalesOrderLines.CountAsync()).Should().Be(before.Lines);
        (await read.SalesOrderSequences.AsNoTracking().Select(s => s.NextOrderNumber).SingleAsync())
            .Should().Be(before.Sequence);
    }

    [Fact]
    public async Task La_numeracion_exige_la_transaccion_del_alta()
    {
        await using var db = f.Context();

        await FluentActions
            .Awaiting(() => new SalesOrderSequenceRepository(db).CaptureNextAsync(f.TenantId, f.CompanyId))
            .Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task La_numeracion_no_usa_ni_altera_las_secuencias_fiscales()
    {
        await using var db = f.Context();
        var fiscal = await db.DocumentSequences.IgnoreQueryFilters().CountAsync();

        await CreateAsync();

        (await db.DocumentSequences.IgnoreQueryFilters().CountAsync()).Should().Be(fiscal);
    }

    [Theory]
    [InlineData(true, "uq_sales_orders_tenant_company_number")]
    [InlineData(false, "uq_sales_orders_tenant_client_request")]
    public async Task La_base_impide_numero_o_intencion_duplicados(bool sameNumber, string constraint)
    {
        var requestId = Guid.NewGuid();
        var number = $"T-{Guid.NewGuid():N}"[..12];
        await using var db = f.Context();
        db.SalesOrders.Add(NewOrder(number, clientRequestId: requestId));
        await db.SaveChangesAsync();

        await using var other = f.Context();
        other.SalesOrders.Add(
            sameNumber
                ? NewOrder(number)
                : NewOrder($"T-{Guid.NewGuid():N}"[..12], clientRequestId: requestId)
        );

        var error = await FluentActions.Awaiting(() => other.SaveChangesAsync())
            .Should().ThrowAsync<DbUpdateException>();
        error.Which.InnerException.Should().BeOfType<PostgresException>()
            .Which.ConstraintName.Should().Be(constraint);
    }

    [Theory]
    [InlineData("UPDATE sales_orders SET status = 2 WHERE id = {0}", "chk_sales_orders_status")]
    [InlineData("UPDATE sales_orders SET status = 4 WHERE id = {0}", "chk_sales_orders_cancellation")]
    [InlineData("UPDATE sales_order_lines SET quantity = 0 WHERE order_id = {0}", "chk_sales_order_lines_quantities")]
    [InlineData("UPDATE sales_order_lines SET unit_price = -1 WHERE order_id = {0}", "chk_sales_order_lines_price")]
    [InlineData("UPDATE sales_order_lines SET discount_pct = 101 WHERE order_id = {0}", "chk_sales_order_lines_discount")]
    [InlineData("UPDATE sales_order_lines SET taxable_base = -1 WHERE order_id = {0}", "chk_sales_order_lines_amounts")]
    [InlineData("UPDATE sales_order_line_taxes SET tax_amount = -1 WHERE order_line_id IN (SELECT id FROM sales_order_lines WHERE order_id = {0})", "chk_sales_order_line_taxes_amounts")]
    public async Task Las_restricciones_fisicas_protegen_el_pedido(string sql, string constraint)
    {
        await using var db = f.Context();
        var order = NewOrder($"T-{Guid.NewGuid():N}"[..12]);
        db.SalesOrders.Add(order);
        await db.SaveChangesAsync();

        var error = await FluentActions
            .Awaiting(() => db.Database.ExecuteSqlRawAsync(sql, order.Id))
            .Should().ThrowAsync<PostgresException>();

        error.Which.ConstraintName.Should().Be(constraint);
    }

    [Fact]
    public async Task Los_valores_conservan_la_escala_de_cantidades_y_precios()
    {
        await using var db = f.Context();
        var order = NewOrder($"T-{Guid.NewGuid():N}"[..12]);
        db.SalesOrders.Add(order);
        await db.SaveChangesAsync();

        await using var read = f.Context();
        var line = (await new SalesOrderRepository(read, f.Company)
            .GetByIdAsync(f.TenantId, f.BranchId, order.Id))!.Lines.Single();

        line.UnitPrice.Should().Be(1.2345678912m);
        line.Quantity.Should().Be(2.5m);
        line.QuantityInBaseUom.Should().Be(2.5m);
    }

    [Fact]
    public async Task Los_impuestos_se_guardan_se_sincronizan_al_editar_y_se_van_con_la_linea()
    {
        await using var db = f.Context();
        var order = NewOrder($"T-{Guid.NewGuid():N}"[..12]);
        db.SalesOrders.Add(order);
        await db.SaveChangesAsync();
        var lineId = order.Lines.Single().Id;
        var header = new SalesOrderHeader(
            order.OrderDate,
            order.CustomerId,
            order.CustomerName,
            order.CustomerTaxId,
            PaymentTermSnapshot.Create(f.Term.Id, f.Term.Name, 1, 0),
            null
        );
        var template = new SalesOrderLineData(
            lineId, f.ItemId, "A6-PRODUCT", "A6 product", "A6 product", f.WarehouseA, "A", null,
            "UNIT", "UNIT", 1m, 2.5m, 1m, 0m, "10",
            new(0m, 2.50m, 2.90m,
                [
                    new("2", "10", "IVA", 10m, SriTaxCalculationType.Percentage, 2.50m, 0.28m),
                    new("3", "3023", "ICE", 10m, SriTaxCalculationType.Percentage, 2.50m, 0.12m),
                ], 2.5m),
            null, null, null, null, QuantityDecimals: 4
        );

        await using (var edit = f.Context())
        {
            var stored = (await new SalesOrderRepository(edit, f.Company)
                .GetByIdAsync(f.TenantId, f.BranchId, order.Id))!;
            stored.UpdateDraft(header, [template], _actor);
            await edit.SaveChangesAsync();
        }

        await using (var read = f.Context())
        {
            var line = (await new SalesOrderRepository(read, f.Company)
                .GetByIdAsync(f.TenantId, f.BranchId, order.Id))!.Lines.Single();
            line.Id.Should().Be(lineId);
            line.Taxes.Select(t => (t.TaxCode, t.TaxAmount)).Should().Equal(("2", 0.28m), ("3", 0.12m));
            line.TaxInclusiveTotal.Should().Be(2.90m);
        }

        await using (var replace = f.Context())
        {
            var stored = (await new SalesOrderRepository(replace, f.Company)
                .GetByIdAsync(f.TenantId, f.BranchId, order.Id))!;
            stored.UpdateDraft(header, [template with { Id = null }], _actor);
            await replace.SaveChangesAsync();
        }

        await using var after = f.Context();
        (await after.SalesOrderLineTaxes.CountAsync(t => t.OrderLineId == lineId)).Should().Be(0);
    }

    [Fact]
    public async Task Una_escritura_concurrente_sobre_la_misma_version_falla()
    {
        await using var db = f.Context();
        var order = NewOrder($"T-{Guid.NewGuid():N}"[..12]);
        db.SalesOrders.Add(order);
        await db.SaveChangesAsync();

        await using var first = f.Context();
        await using var second = f.Context();
        var a = (await new SalesOrderRepository(first, f.Company).GetByIdAsync(f.TenantId, f.BranchId, order.Id))!;
        var b = (await new SalesOrderRepository(second, f.Company).GetByIdAsync(f.TenantId, f.BranchId, order.Id))!;
        a.RowVersion.Should().BeGreaterThan(0u).And.Be(b.RowVersion);
        a.Cancel("primero", _actor);
        b.Cancel("segundo", _actor);
        await first.SaveChangesAsync();

        await FluentActions.Awaiting(() => second.SaveChangesAsync())
            .Should().ThrowAsync<DbUpdateConcurrencyException>();
        a.RowVersion.Should().NotBe(b.RowVersion);
    }

    [Fact]
    public async Task El_repositorio_solo_devuelve_pedidos_de_su_empresa_y_sucursal()
    {
        await using var db = f.Context();
        var order = NewOrder($"T-{Guid.NewGuid():N}"[..12]);
        db.SalesOrders.Add(order);
        await db.SaveChangesAsync();
        var repository = new SalesOrderRepository(db, f.Company);
        var otherCompany = new SalesOrderRepository(db,
            Moq.Mock.Of<ERP.Application.Common.ICurrentCompany>(c =>
                c.CompanyId == Guid.NewGuid() && c.HasCompanyContext));
        var noCompany = new SalesOrderRepository(db,
            Moq.Mock.Of<ERP.Application.Common.ICurrentCompany>(c => c.HasCompanyContext == false));

        (await repository.GetByIdAsync(f.TenantId, f.BranchId, order.Id)).Should().NotBeNull();
        (await repository.GetByIdAsync(Guid.NewGuid(), f.BranchId, order.Id)).Should().BeNull();
        (await repository.GetByIdAsync(f.TenantId, Guid.NewGuid(), order.Id)).Should().BeNull();
        (await otherCompany.GetByIdAsync(f.TenantId, f.BranchId, order.Id)).Should().BeNull();
        (await noCompany.GetByIdAsync(f.TenantId, f.BranchId, order.Id)).Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Una_bodega_referenciada_solo_por_un_pedido_no_puede_cambiar_de_sucursal(bool cancelled)
    {
        await using var db = f.Context();
        var code = $"P{Guid.NewGuid():N}"[..8];
        var warehouse = Warehouse.Create(f.TenantId, f.BranchId, code, code, null, null, null, null,
            null, null, null, null, null, _actor, f.CompanyId);
        db.Warehouses.Add(warehouse);
        await db.SaveChangesAsync();
        var repository = new WarehouseRepository(db, f.Company);
        (await repository.GetBranchChangeBlockerAsync(f.TenantId, f.CompanyId, warehouse.Id))
            .Should().Be(WarehouseBranchChangeBlocker.None);

        var order = NewOrder($"T-{Guid.NewGuid():N}"[..12], warehouseId: warehouse.Id);
        if (cancelled)
            order.Cancel("sin uso", _actor);
        db.SalesOrders.Add(order);
        await db.SaveChangesAsync();

        (await repository.GetBranchChangeBlockerAsync(f.TenantId, f.CompanyId, warehouse.Id))
            .Should().Be(WarehouseBranchChangeBlocker.Documents);
    }
}
