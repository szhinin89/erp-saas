using ERP.Application.Modules.Sales.UseCases;
using ERP.Domain.Configuration.Interfaces;
using ERP.Domain.Modules.ElectronicDocuments.Interfaces;
using ERP.Domain.Modules.Finance.Interfaces;
using ERP.Domain.Modules.Sales.Interfaces;
using ERP.Domain.Modules.SriCatalogs.Interfaces;
using Moq;

namespace ERP.Application.Tests.TestSupport;

/// <summary>
/// SALES-RETURN-CUSTOMER-ADVANCE-01 (B04) — colaborador de anticipos para pruebas de Ventas cuyas
/// facturas no aplican anticipos: nunca se consulta. Las pruebas de anticipos lo construyen con
/// sus propios dobles (<see cref="With"/>).
/// </summary>
public static class SalesCustomerAdvanceTestDoubles
{
    public static SalesInvoiceCustomerAdvanceHandler NoAdvances() =>
        With(Mock.Of<ICustomerAdvanceRepository>());

    public static SalesInvoiceCustomerAdvanceHandler With(
        ICustomerAdvanceRepository advances,
        IOrgConfigResolver? settings = null,
        ISriCatalogLookupRepository? sriCatalog = null,
        IElectronicDocumentRepository? electronicDocuments = null,
        ISalesReturnRepository? salesReturns = null
    ) =>
        new(
            advances,
            electronicDocuments ?? Mock.Of<IElectronicDocumentRepository>(),
            salesReturns ?? Mock.Of<ISalesReturnRepository>(),
            settings ?? Mock.Of<IOrgConfigResolver>(),
            sriCatalog ?? Mock.Of<ISriCatalogLookupRepository>()
        );
}
