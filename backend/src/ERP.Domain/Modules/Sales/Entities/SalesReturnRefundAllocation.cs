using ERP.Domain.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Sales.Enums;

namespace ERP.Domain.Modules.Sales.Entities;

/// <summary>
/// Destino de una parte del total de una <see cref="SalesReturn"/> autorizada: crédito CxC o anticipo
/// del cliente según la liquidación del backend (<see cref="SalesReturn.SettleRefund"/>); efectivo
/// solo en devoluciones históricas. No ejecuta efectos financieros: los ejecuta Application en la
/// transacción de la autorización.
/// </summary>
public sealed class SalesReturnRefundAllocation : IMustHaveTenant
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ReturnId { get; private set; }
    public SalesReturnRefundMethod Method { get; private set; }
    public decimal Amount { get; private set; }

    private SalesReturnRefundAllocation() { }

    public static SalesReturnRefundAllocation Create(
        Guid returnId,
        Guid tenantId,
        SalesReturnRefundMethod method,
        decimal amount
    )
    {
        if (returnId == Guid.Empty)
            throw new ArgumentException("La devolución es obligatoria.", nameof(returnId));
        if (!Enum.IsDefined(method))
            throw new ArgumentException("La forma de reembolso es obligatoria.", nameof(method));
        if (!DecimalScale.Fits(amount, FiscalPrecision.TaxAmount))
            throw new DomainRuleViolationException("El importe debe ser representable en la precisión monetaria.");
        if (amount <= 0)
            throw new ArgumentException(
                "El monto de la asignación de reembolso debe ser mayor a cero.",
                nameof(amount)
            );

        return new SalesReturnRefundAllocation
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ReturnId = returnId,
            Method = method,
            Amount = amount,
        };
    }
}
