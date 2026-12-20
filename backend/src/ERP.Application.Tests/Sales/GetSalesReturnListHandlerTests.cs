using ERP.Application.Common;
using ERP.Application.Modules.Sales.UseCases;
using ERP.Domain.Modules.ElectronicDocuments.Enums;
using ERP.Domain.Modules.ElectronicDocuments.Interfaces;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Interfaces;
using FluentAssertions;
using Moq;

namespace ERP.Application.Tests.Sales;

/// <summary>
/// ADR-053 — el listado de Devoluciones de Venta expone la identificación comercial y fiscal (NC SRI,
/// factura de origen, cliente) y el estado electrónico real, resueltos con UNA lectura en lote por
/// página para las facturas y otra para los documentos electrónicos — nunca una consulta por fila.
/// </summary>
public sealed class GetSalesReturnListHandlerTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid CompanyId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();

    private static SalesReturn CreateReturn(Guid invoiceId, string returnNumber, string? creditNote)
    {
        var r = SalesReturn.CreateDraft(
            TenantId,
            CompanyId,
            invoiceId,
            Guid.NewGuid(),
            returnNumber,
            "Devolución",
            UserId
        );
        if (creditNote is not null)
            r.SetCreditNoteDocumentNumber(creditNote);
        return r;
    }

    private static (string, string, string, string, Guid, Guid, DateOnly, DateTime) Invoice(
        string number,
        string customer,
        string taxId
    ) => (number, customer, taxId, "05", Guid.NewGuid(), UserId, new DateOnly(2026, 12, 7), DateTime.UtcNow);

    [Fact]
    public async Task Lista_identifica_NC_factura_cliente_y_estado_SRI_con_lecturas_en_lote()
    {
        var invoice011 = Guid.NewGuid();
        var invoice012 = Guid.NewGuid();
        var nc003 = CreateReturn(invoice011, "DEV-1cef7f35e2", "001-001-000000003");
        var nc004 = CreateReturn(invoice012, "DEV-b57d9432b3", "001-001-000000004");
        var draft = CreateReturn(invoice012, "DEV-draft", null);
        var items = new List<SalesReturn> { nc003, nc004, draft };

        var returns = new Mock<ISalesReturnRepository>();
        returns
            .Setup(r => r.GetPagedAsync(TenantId, "0000004", null, 1, 25, It.IsAny<CancellationToken>()))
            .ReturnsAsync((items, items.Count));

        var invoices = new Mock<ISalesInvoiceRepository>(MockBehavior.Strict);
        invoices
            .Setup(r =>
                r.GetReceivableSummariesByIdsAsync(
                    TenantId,
                    It.Is<IReadOnlyCollection<Guid>>(ids =>
                        ids.Count == 2 && ids.Contains(invoice011) && ids.Contains(invoice012)
                    ),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                new Dictionary<Guid, (string, string, string, string, Guid, Guid, DateOnly, DateTime)>
                {
                    [invoice011] = Invoice("001-001-000000011", "Cliente Once", "1710034065"),
                    [invoice012] = Invoice("001-001-000000012", "Cliente Doce", "0912345678001"),
                }
            );

        var edocs = new Mock<IElectronicDocumentRepository>(MockBehavior.Strict);
        edocs
            .Setup(r =>
                r.GetCurrentStatesBySourcesAsync(
                    TenantId,
                    "Sales",
                    It.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 3),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                new Dictionary<Guid, ElectronicDocumentState>
                {
                    [nc003.Id] = ElectronicDocumentState.Rejected,
                    [nc004.Id] = ElectronicDocumentState.Authorized,
                }
            );

        var tenant = new Mock<ICurrentTenant>();
        tenant.SetupGet(t => t.TenantId).Returns(TenantId);

        var result = await new GetSalesReturnListHandler(
            returns.Object,
            invoices.Object,
            edocs.Object,
            tenant.Object
        ).Handle(new GetSalesReturnListQuery("0000004"), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Items
            .Select(i => (i.ReturnNumber, i.CreditNoteDocumentNumber, i.InvoiceNumber, i.CustomerName, i.CustomerTaxId, i.ElectronicStatus))
            .Should()
            .Equal(
                ("DEV-1cef7f35e2", "001-001-000000003", "001-001-000000011", "Cliente Once", "1710034065", "Rejected"),
                ("DEV-b57d9432b3", "001-001-000000004", "001-001-000000012", "Cliente Doce", "0912345678001", "Authorized"),
                ("DEV-draft", null, "001-001-000000012", "Cliente Doce", "0912345678001", "None")
            );
        invoices.Verify(
            r => r.GetReceivableSummariesByIdsAsync(It.IsAny<Guid>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
        edocs.Verify(
            r => r.GetCurrentStatesBySourcesAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()),
            Times.Once
        );
    }
}
