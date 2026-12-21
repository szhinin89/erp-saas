using ERP.Domain.Common;
using ERP.Domain.Exceptions;

namespace ERP.Domain.Modules.Sales.Entities;

/// <summary>
/// SALES-RETURN-CUSTOMER-ADVANCE-01 (B04) — anticipo del cliente que la factura aplica como parte
/// de su liquidación, independiente de sus formas de cobro. En borrador es solo una selección: no
/// reserva ni consume saldo. Al confirmar la factura se revalida bajo lock y se consume en el libro
/// del anticipo con una aplicación directa cuya identidad (<c>ClientRequestId</c>) es
/// <see cref="Id"/>; desde entonces queda congelada con la factura.
/// </summary>
public sealed class SalesInvoiceAdvanceApplication : IMustHaveTenant
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid CompanyId { get; private set; }
    public Guid InvoiceId { get; private set; }
    public Guid CustomerAdvanceId { get; private set; }
    public decimal Amount { get; private set; }

    /// <summary>Orden en que el usuario seleccionó los anticipos (presentación).</summary>
    public short SortOrder { get; private set; }

    private SalesInvoiceAdvanceApplication() { }

    public static SalesInvoiceAdvanceApplication Create(
        Guid invoiceId,
        Guid tenantId,
        Guid companyId,
        Guid customerAdvanceId,
        decimal amount,
        short sortOrder
    )
    {
        if (invoiceId == Guid.Empty)
            throw new ArgumentException("La factura es obligatoria.", nameof(invoiceId));
        if (tenantId == Guid.Empty || companyId == Guid.Empty)
            throw new ArgumentException("El tenant y la empresa son obligatorios.", nameof(companyId));
        if (customerAdvanceId == Guid.Empty)
            throw new ArgumentException("El anticipo es obligatorio.", nameof(customerAdvanceId));
        if (amount <= 0)
            throw new DomainRuleViolationException("El importe aplicado del anticipo debe ser mayor a cero.");
        if (!DecimalScale.Fits(amount, FiscalPrecision.TaxAmount))
            throw new DomainRuleViolationException(
                "El importe aplicado del anticipo excede la precisión monetaria permitida."
            );
        if (sortOrder < 1)
            throw new ArgumentException("El orden de la aplicación debe ser positivo.", nameof(sortOrder));

        return new SalesInvoiceAdvanceApplication
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            CompanyId = companyId,
            InvoiceId = invoiceId,
            CustomerAdvanceId = customerAdvanceId,
            Amount = amount,
            SortOrder = sortOrder,
        };
    }
}
