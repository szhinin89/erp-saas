namespace ERP.Domain.Modules.Sales.Policies;

/// <summary>
/// SALES-SETTLEMENT-CREDIT-01 — separa "cuánto dinero real entró" de "cuánto queda pendiente por
/// cobrar" en una venta. El método de pago "Crédito" (<c>PaymentMethod.IsCreditAllowed</c>) nunca
/// cuenta como dinero recibido: es un marcador de que ese monto queda pendiente, no un cobro real
/// (ver <see cref="SalesPaymentModality"/> para la señal equivalente a nivel de forma de pago).
/// SALES-RETURN-CUSTOMER-ADVANCE-01 (B04): los anticipos aplicados cubren parte del total sin ser
/// dinero real ni deuda: Total = cobros reales + anticipos aplicados + deuda comercial.
/// Único punto de este cálculo — nunca repetido ad-hoc en un handler.
/// </summary>
public readonly record struct SalesSettlementResult(
    decimal Total,
    decimal CashApplied,
    decimal PendingBalance,
    decimal AdvanceApplied = 0m
)
{
    /// <summary>
    /// true cuando no queda saldo pendiente: los cobros y anticipos aplicados cubren exactamente el
    /// total (ADR-053 §20, sin tolerancia financiera) — no exige condición de pago, fecha de
    /// vencimiento ni cronograma; no genera CxC.
    /// </summary>
    public bool IsFullyCovered => PendingBalance == 0m;
}

public static class SalesSettlementPolicy
{
    /// <summary>
    /// <paramref name="total"/>: GrandTotal de la venta. <paramref name="cashApplied"/>: suma de
    /// pagos aplicados EXCLUYENDO cualquier pago registrado con un método de pago
    /// <c>IsCreditAllowed = true</c> — ese monto nunca es dinero recibido para este cálculo.
    /// <paramref name="advanceApplied"/>: Σ anticipos del cliente aplicados a la factura.
    /// </summary>
    public static SalesSettlementResult Calculate(
        decimal total,
        decimal cashApplied,
        decimal advanceApplied = 0m
    )
    {
        var pending = total - cashApplied - advanceApplied;
        if (pending < 0)
            pending = 0;
        return new SalesSettlementResult(total, cashApplied, pending, advanceApplied);
    }
}
