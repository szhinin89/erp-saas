using ERP.Domain.Common;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.ValueObjects;
using ERP.Domain.Modules.SriCatalogs.Enums;
using ERP.Infrastructure.Persistence.Repositories.Sales;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Tests.Persistence.Sales;

/// <summary>
/// ADR-053 §21 sobre PostgreSQL 16 real con la baseline: toda columna de cantidad en unidad base es
/// <c>numeric(28,16)</c> y conserva el producto exacto cantidad × factor sin redondearlo.
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class BaseUnitQuantityPostgreSqlTests(SalesWarehouseA6Fixture f)
    : IClassFixture<SalesWarehouseA6Fixture>
{

    [Fact]
    public async Task Pricing_carga_presentaciones_persistidas_en_contexto_nuevo()
    {
        await using (var write = f.Context())
        {
            var item = await write.Items.SingleAsync(i => i.Id == f.ItemId);
            item.ReplacePackagingLevels(
                [("UNIDAD", 1, 1m, "UNIT", null, null, true, true, true),
                 ("CAJA", 2, 12m, "CAJA", null, null, false, false, false)], Guid.NewGuid());
            await write.SaveChangesAsync();
        }
        await using var read = f.Context();
        var loaded = await new ERP.Infrastructure.Persistence.Repositories.Items.ItemRepository(read)
            .GetByIdForSalesPricingAsync(f.ItemId, f.TenantId);
        loaded.Should().NotBeNull();
        loaded!.PackagingLevels.Should().Contain(p => p.UomCode == "CAJA" && p.BaseQuantity == 12m);
        read.Entry(loaded).Collection(i => i.SpecialTaxConfigurations).IsLoaded.Should().BeTrue();
    }

    public static TheoryData<string, string> BaseQuantityColumns =>
        new()
        {
            { "current_stocks", "quantity" },
            { "current_stocks", "reserved_quantity" },
            { "stock_movements", "quantity" },
            { "stock_movements", "previous_quantity" },
            { "stock_movements", "result_quantity" },
            { "sale_cost_obligations", "PendingQuantity" },
            { "sale_cost_obligations", "ResolvedQuantity" },
            { "sale_cost_obligations", "ReturnedQuantity" },
            { "sale_cost_allocations", "PendingQuantity" },
            { "sale_cost_allocations", "ResolvedQuantity" },
            { "stock_adjustment_lines", "quantity_in_base_uom" },
            { "stock_adjustment_lines", "current_stock_before" },
            { "stock_adjustment_lines", "current_stock_after" },
            { "purchase_invoice_details", "quantity_in_base_uom" },
            { "sales_invoice_details", "quantity_in_base_uom" },
            { "sales_order_lines", "quantity_in_base_uom" },
            { "sales_return_details", "quantity_in_base_uom" },
        };

    [Theory]
    [MemberData(nameof(BaseQuantityColumns))]
    public async Task La_baseline_crea_la_columna_con_la_escala_de_cantidad_base(
        string table,
        string column
    )
    {
        await using var db = f.Context();
        var type = await db
            .Database.SqlQueryRaw<string>(
                """
                SELECT format('numeric(%s,%s)', numeric_precision, numeric_scale) AS "Value"
                FROM information_schema.columns
                WHERE table_schema = current_schema() AND table_name = {0} AND column_name = {1}
                """,
                table,
                column
            )
            .SingleAsync();

        type.Should().Be(BaseUnitQuantity.ColumnType);
    }

    [Fact]
    public async Task La_cantidad_base_exacta_se_persiste_y_relee_sin_redondeo()
    {
        await using var db = f.Context();
        var order = SalesOrder.CreateDraft(
            f.TenantId,
            f.CompanyId,
            f.BranchId,
            $"T-{Guid.NewGuid():N}"[..12],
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
                    null, f.ItemId, "A6-PRODUCT", "A6 product", "A6 product", f.WarehouseA, "A",
                    null, "TER", "UNIT", 0.3333333333m, 1.123456m, 1m, 0m, "10",
                    new(
                        0m,
                        1.12m,
                        1.23m,
                        [new("2", "10", "IVA", 10m, SriTaxCalculationType.Percentage, 1.12m, 0.11m)],
                        0.3744853332958848m
                    ),
                    null, null, null, null
                ),
            ],
            new ClientRequestKey(Guid.NewGuid(), new string('B', 64)),
            Guid.NewGuid()
        );
        db.SalesOrders.Add(order);
        await db.SaveChangesAsync();

        await using var read = f.Context();
        var line = (await new SalesOrderRepository(read, f.Company)
            .GetByIdAsync(f.TenantId, f.BranchId, order.Id))!.Lines.Single();

        line.ConversionFactor.Should().Be(0.3333333333m);
        line.QuantityInBaseUom.Should().Be(0.3744853332958848m);
    }
}
