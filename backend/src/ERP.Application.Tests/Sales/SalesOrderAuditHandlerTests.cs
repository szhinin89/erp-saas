using ERP.Application.Audit;
using ERP.Application.Common.Idempotency;
using ERP.Application.Modules.Sales.EventHandlers;
using ERP.Domain.Audit;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Events;
using FluentAssertions;
using Moq;

namespace ERP.Application.Tests.Sales;

/// <summary>
/// Cada evento de la Orden de Pedido produce exactamente un registro de auditoría con los valores
/// anteriores y nuevos, legible después como fotografía comercial.
/// </summary>
public sealed class SalesOrderAuditHandlerTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid CompanyId = Guid.NewGuid();
    private static readonly Guid BranchId = Guid.NewGuid();
    private static readonly Guid OrderId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();

    private static SalesOrderSnapshot Snapshot(decimal total) =>
        new(
            "Draft",
            new DateOnly(2026, 11, 27),
            Guid.NewGuid(),
            "Cliente",
            Guid.NewGuid(),
            "Contado",
            null,
            total, total, 0m, [],
            [new(Guid.NewGuid(), Guid.NewGuid(), "Producto", null, "UNIT", 1m, total, 0m, total, total, null)]
        );

    private static (SalesOrderAuditHandler Handler, List<SalesOrderAudit> Saved) Build()
    {
        var saved = new List<SalesOrderAudit>();
        var audit = new Mock<IAuditService>();
        audit
            .Setup(a => a.RecordAsync(It.IsAny<SalesOrderAudit>(), It.IsAny<CancellationToken>()))
            .Callback((SalesOrderAudit record, CancellationToken _) => saved.Add(record));
        var context = new Mock<IAuditContext>();
        context.SetupGet(c => c.Actor)
            .Returns(new AuditActor(TenantId, UserId, "tester", null, null, null, null, null,
                AuditSource.UserAction));
        return (new SalesOrderAuditHandler(audit.Object, context.Object), saved);
    }

    [Fact]
    public async Task El_alta_no_tiene_valores_anteriores()
    {
        var (handler, saved) = Build();

        await handler.Handle(
            new SalesOrderDraftCreatedEvent(OrderId, TenantId, CompanyId, BranchId, "PED-00000001",
                UserId, Snapshot(10m)),
            default
        );

        var record = saved.Should().ContainSingle().Subject;
        record.Action.Should().Be("Created");
        record.EntityId.Should().Be(OrderId);
        record.CompanyId.Should().Be(CompanyId);
        record.BranchId.Should().Be(BranchId);
        record.OrderNumber.Should().Be("PED-00000001");
        record.UserId.Should().Be(UserId);
        record.TotalAmount.Should().Be(10m);
        record.PreviousSnapshot.Should().BeNull();
    }

    [Fact]
    public async Task La_edicion_guarda_antes_y_despues_legibles()
    {
        var (handler, saved) = Build();
        var previous = Snapshot(10m);
        var current = Snapshot(25m);

        await handler.Handle(
            new SalesOrderDraftUpdatedEvent(OrderId, TenantId, CompanyId, BranchId, "PED-00000001",
                UserId, previous, current),
            default
        );

        var record = saved.Should().ContainSingle().Subject;
        record.Action.Should().Be("Updated");
        CanonicalRequestFingerprint.Deserialize<SalesOrderSnapshot>(record.PreviousSnapshot!)
            .Should().BeEquivalentTo(previous);
        CanonicalRequestFingerprint.Deserialize<SalesOrderSnapshot>(record.NewSnapshot)
            .Should().BeEquivalentTo(current);
    }

    [Fact]
    public async Task La_cancelacion_registra_el_motivo()
    {
        var (handler, saved) = Build();

        await handler.Handle(
            new SalesOrderCancelledEvent(OrderId, TenantId, CompanyId, BranchId, "PED-00000001",
                UserId, Snapshot(10m), Snapshot(10m), "Cliente desiste"),
            default
        );

        var record = saved.Should().ContainSingle().Subject;
        record.Action.Should().Be("Cancelled");
        record.Reason.Should().Be("Cliente desiste");
    }
}
