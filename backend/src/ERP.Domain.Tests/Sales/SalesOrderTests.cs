using ERP.Domain.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.Events;
using ERP.Domain.Modules.Sales.ValueObjects;
using ERP.Domain.Modules.SriCatalogs.Enums;
using FluentAssertions;

namespace ERP.Domain.Tests.Sales;

/// <summary>PEDIDOS-VENTA-V1 F1 — reglas del agregado Orden de Pedido en borrador.</summary>
public sealed class SalesOrderTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Company = Guid.NewGuid();

    /// <summary>F1-B — fuente única del estado operativo: un borrador nunca es facturado y una anulada vuelve a sin facturar.</summary>
    [Theory]
    [InlineData(SalesOrderStatus.Draft, null, SalesOrderOperationalState.NotInvoiced)]
    [InlineData(SalesOrderStatus.Draft, SalesInvoiceStatus.Draft, SalesOrderOperationalState.InvoicingInProgress)]
    [InlineData(SalesOrderStatus.Draft, SalesInvoiceStatus.Authorized, SalesOrderOperationalState.Invoiced)]
    [InlineData(SalesOrderStatus.Draft, SalesInvoiceStatus.Cancelled, SalesOrderOperationalState.NotInvoiced)]
    [InlineData(SalesOrderStatus.Cancelled, null, SalesOrderOperationalState.Cancelled)]
    public void El_estado_operativo_combina_pedido_y_factura_vigente(
        SalesOrderStatus status,
        SalesInvoiceStatus? invoice,
        SalesOrderOperationalState expected
    ) => SalesOrderOperationalStates.Of(status, invoice).Should().Be(expected);
    private static readonly Guid Branch = Guid.NewGuid();
    private static readonly Guid User = Guid.NewGuid();

    private static SalesOrderHeader Header(string? notes = null) =>
        new(
            new DateOnly(2026, 11, 27),
            Guid.NewGuid(),
            "Cliente Uno",
            "1710034065",
            PaymentTermSnapshot.Create(Guid.NewGuid(), "Contado", 1, 0),
            notes
        );

    private static SalesOrderTaxData Tax(
        string code,
        decimal taxableBase,
        decimal amount,
        string rateCode = "4",
        decimal rate = 15m
    ) =>
        new(code, rateCode, $"Impuesto {code}", rate, SriTaxCalculationType.Percentage, taxableBase, amount);

    private static SalesOrderLineAmounts Amounts(decimal taxableBase, decimal vat, decimal discount = 0m) =>
        new(discount, taxableBase, taxableBase + vat, [Tax("2", taxableBase, vat)], 3m);

    private static SalesOrderLineData Line(
        decimal quantity = 3m,
        decimal price = 20m,
        decimal discount = 0m,
        decimal factor = 1m,
        Guid? id = null,
        SalesOrderLineAmounts? amounts = null
    ) =>
        new(
            id,
            Guid.NewGuid(),
            "SKU",
            "Producto",
            "Producto",
            Guid.NewGuid(),
            "Principal",
            null,
            "unit",
            "unit",
            factor,
            quantity,
            price,
            discount,
            "4",
            amounts ?? Amounts(60m, 9m),
            null,
            null,
            null,
            null,
            QuantityDecimals: 4
        );

    private static SalesOrder NewOrder(params SalesOrderLineData[] lines) =>
        SalesOrder.CreateDraft(
            Tenant,
            Company,
            Branch,
            "PED-00000001",
            Header(),
            lines.Length == 0 ? [Line()] : lines,
            new ClientRequestKey(Guid.NewGuid(), new string('A', 64)),
            User
        );

    [Fact]
    public void Nace_en_borrador_con_alcance_propio_en_cabecera_y_lineas()
    {
        var order = NewOrder();

        order.Status.Should().Be(SalesOrderStatus.Draft);
        order.Lines.Should().ContainSingle();
        order.Lines[0].CompanyId.Should().Be(Company);
        order.Lines[0].BranchId.Should().Be(Branch);
        order.Lines[0].TenantId.Should().Be(Tenant);
        order.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<SalesOrderDraftCreatedEvent>();
    }

    [Fact]
    public void Conserva_los_importes_e_impuestos_recibidos_y_deriva_los_totales()
    {
        var withSpecial = new SalesOrderLineAmounts(
            6m,
            54m,
            71.31m,
            [Tax("3", 54m, 8m, "3023"), Tax("2", 54m, 9.3m), Tax("5", 54m, 0.01m, "5001")],
            3m
        );
        var order = NewOrder(
            Line(amounts: withSpecial),
            Line(amounts: Amounts(10m, 1.5m)),
            Line(amounts: new(0m, 5m, 5m, [Tax("2", 5m, 0m, "0", 0m)], 3m))
        );

        order.Lines[0].Taxes.Select(t => t.TaxCode).Should().Equal("2", "3", "5");
        order.Lines[0].Taxes.Should().OnlyContain(t => t.CompanyId == Company && t.BranchId == Branch);
        var totals = order.Totals;
        totals.Subtotal.Should().Be(75m);
        totals.TotalDiscount.Should().Be(6m);
        totals.TaxableBase.Should().Be(69m);
        totals.TotalTax.Should().Be(18.81m);
        totals.TotalAmount.Should().Be(87.81m);
        order.TotalAmount.Should().Be(87.81m);
        totals.Taxes.Select(t => (t.TaxCode, t.TaxRateCode, t.TaxableBase, t.TaxAmount))
            .Should()
            .Equal(
                ("2", "0", 5m, 0m),
                ("2", "4", 64m, 10.8m),
                ("3", "3023", 54m, 8m),
                ("5", "5001", 54m, 0.01m)
            );
    }

    [Fact]
    public void Editar_sustituye_los_impuestos_de_la_linea_conservando_su_identidad()
    {
        var order = NewOrder(Line(amounts: new(0m, 60m, 74m, [Tax("2", 60m, 9m), Tax("3", 60m, 5m)], 3m)));
        var id = order.Lines[0].Id;
        var vatId = order.Lines[0].Taxes[0].Id;
        order.ClearDomainEvents();

        order.UpdateDraft(Header(), [Line(id: id, amounts: Amounts(80m, 12m))], User);

        order.Lines[0].Id.Should().Be(id);
        order.Lines[0].Taxes.Should().ContainSingle().Which.Id.Should().Be(vatId);
        order.TotalAmount.Should().Be(92m);
        var edit = order.DomainEvents.OfType<SalesOrderDraftUpdatedEvent>().Single();
        edit.Previous!.TotalAmount.Should().Be(74m);
        edit.Previous.Taxes.Should().HaveCount(2);
        edit.Current.Lines[0].TaxInclusiveTotal.Should().Be(92m);
    }

    [Fact]
    public void Rechaza_una_linea_sin_impuestos_calculados_o_incoherente()
    {
        foreach (
            var amounts in new SalesOrderLineAmounts[]
            {
                new(0m, 60m, 60m, [], 3m),
                new(0m, 60m, 59m, [Tax("2", 60m, 9m)], 3m),
                new(0m, 60m, 78m, [Tax("2", 60m, 9m), Tax("2", 60m, 9m)], 3m),
            }
        )
            FluentActions
                .Invoking(() => NewOrder(Line(amounts: amounts)))
                .Should()
                .Throw<DomainRuleViolationException>();
    }

    [Fact]
    public void La_cantidad_base_aplica_factor_y_precision()
    {
        var order = NewOrder(Line(quantity: 2.5m, factor: 12m));

        order.Lines[0].QuantityInBaseUom.Should().Be(30m);
        order.Lines[0].UomCode.Should().Be("UNIT");
    }

    [Fact]
    public void Editar_conserva_la_identidad_de_las_lineas_que_permanecen()
    {
        var order = NewOrder(Line(), Line());
        var kept = order.Lines[0].Id;
        var dropped = order.Lines[1].Id;
        order.ClearDomainEvents();

        order.UpdateDraft(Header("nota"), [Line(), Line(quantity: 9m, id: kept)], User);

        order.Lines.Should().HaveCount(2);
        order.Lines.Select(l => l.Id).Should().Contain(kept).And.NotContain(dropped);
        order.Lines[1].Id.Should().Be(kept);
        order.Lines[1].SortOrder.Should().Be(2);
        var edit = order.DomainEvents.Should().ContainSingle()
            .Which.Should().BeOfType<SalesOrderDraftUpdatedEvent>().Subject;
        edit.Previous!.Notes.Should().BeNull();
        edit.Current.Notes.Should().Be("nota");
        edit.Previous.Lines.Should().HaveCount(2);
    }

    [Fact]
    public void Rechaza_lineas_ajenas_repetidas_o_un_pedido_sin_lineas()
    {
        var order = NewOrder();
        var id = order.Lines[0].Id;

        FluentActions.Invoking(() => order.UpdateDraft(Header(), [Line(id: Guid.NewGuid())], User))
            .Should().Throw<DomainRuleViolationException>();
        FluentActions.Invoking(() => order.UpdateDraft(Header(), [Line(id: id), Line(id: id)], User))
            .Should().Throw<DomainRuleViolationException>();
        FluentActions.Invoking(() => order.UpdateDraft(Header(), [], User))
            .Should().Throw<DomainRuleViolationException>();
    }

    [Theory]
    [InlineData(0, 10, 0, 1)]
    [InlineData(1, -1, 0, 1)]
    [InlineData(1, 10, 101, 1)]
    [InlineData(1, 10, 0, 0)]
    public void Rechaza_valores_fuera_de_rango(int quantity, int price, int discount, int factor) =>
        FluentActions
            .Invoking(() => NewOrder(Line(quantity, price, discount, factor)))
            .Should().Throw<DomainRuleViolationException>();

    [Fact]
    public void Cancelar_exige_motivo_conserva_las_lineas_y_es_terminal()
    {
        var order = NewOrder();

        FluentActions.Invoking(() => order.Cancel("  ", User))
            .Should().Throw<DomainRuleViolationException>();
        order.ClearDomainEvents();
        order.Cancel(" Cliente desiste ", User);

        order.Status.Should().Be(SalesOrderStatus.Cancelled);
        order.CancelledReason.Should().Be("Cliente desiste");
        order.CancelledBy.Should().Be(User);
        order.Lines.Should().ContainSingle();
        order.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<SalesOrderCancelledEvent>();
        FluentActions.Invoking(() => order.Cancel("otra", User))
            .Should().Throw<DomainRuleViolationException>();
        FluentActions.Invoking(() => order.UpdateDraft(Header(), [Line()], User))
            .Should().Throw<DomainRuleViolationException>();
    }

    [Fact]
    public void Facturar_y_liberar_quedan_en_el_historial_sin_cambiar_el_pedido()
    {
        var order = NewOrder();
        var total = order.TotalAmount;
        order.ClearDomainEvents();

        order.RecordInvoiceLinked("DRAFT-1", User);
        order.RecordInvoiceReleased("DRAFT-1", " No procede ", User);

        order.Status.Should().Be(SalesOrderStatus.Draft);
        order.TotalAmount.Should().Be(total);
        var events = order.DomainEvents.Cast<SalesOrderAuditEvent>().ToList();
        events.Select(e => e.Action).Should().Equal("InvoiceLinked", "InvoiceReleased");
        events[0].Reason.Should().Be("Factura DRAFT-1");
        events[1].Reason.Should().Be("Factura DRAFT-1: No procede");
    }

    [Fact]
    public void El_vinculo_con_la_factura_exige_motivo_y_su_cierre_es_irreversible()
    {
        var order = NewOrder();
        var link = SalesOrderInvoiceLink.Create(order, Guid.NewGuid(), User);

        FluentActions.Invoking(() => link.Release(" ", User))
            .Should().Throw<DomainRuleViolationException>();
        link.IsOpen.Should().BeTrue();
        link.Release("No procede", User);

        link.IsOpen.Should().BeFalse();
        link.IsReleased.Should().BeTrue();
        link.ClosedBy.Should().Be(User);
        link.CloseReason.Should().Be("No procede");
        link.OrderId.Should().Be(order.Id);
        link.BranchId.Should().Be(order.BranchId);
        FluentActions.Invoking(() => link.Release("otra", User))
            .Should().Throw<DomainRuleViolationException>();
        FluentActions.Invoking(() => link.CloseAsInvoiceCancelled(User))
            .Should().Throw<DomainRuleViolationException>();
    }

    [Fact]
    public void Solo_existen_los_estados_alcanzables_en_borrador() =>
        Enum.GetNames<SalesOrderStatus>().Should().Equal("Draft", "Cancelled");

    [Fact]
    public void La_numeracion_propia_formatea_PED_y_ocho_digitos()
    {
        var sequence = SalesOrderSequence.Create(Tenant, Company);

        sequence.CaptureNextOrderNumber().Should().Be("PED-00000001");
        sequence.CaptureNextOrderNumber().Should().Be("PED-00000002");
        sequence.NextOrderNumber.Should().Be(3);
    }
}
