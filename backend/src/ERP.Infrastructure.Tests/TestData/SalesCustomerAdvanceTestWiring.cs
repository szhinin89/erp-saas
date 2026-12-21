using ERP.Application.Modules.Sales.UseCases;
using ERP.Domain.Configuration.Interfaces;
using ERP.Domain.Modules.ElectronicDocuments.Interfaces;
using ERP.Domain.Modules.Finance.Interfaces;
using ERP.Domain.Modules.Sales.Interfaces;
using ERP.Domain.Modules.SriCatalogs.Interfaces;
using Moq;

namespace ERP.Infrastructure.Tests.TestData;

/// <summary>
/// SALES-RETURN-CUSTOMER-ADVANCE-01 (B04) — colaborador de anticipos de Ventas para pruebas de
/// integración cuyas facturas no aplican anticipos (nunca se consulta). Los flujos con anticipos
/// se prueban con el contenedor de DI real (ERP.API.Tests).
/// </summary>
public static class SalesCustomerAdvanceTestWiring
{
    public static SalesInvoiceCustomerAdvanceHandler NoAdvances() =>
        new(
            Mock.Of<ICustomerAdvanceRepository>(),
            Mock.Of<IElectronicDocumentRepository>(),
            Mock.Of<ISalesReturnRepository>(),
            Mock.Of<IOrgConfigResolver>(),
            Mock.Of<ISriCatalogLookupRepository>()
        );
}
