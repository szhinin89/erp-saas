namespace ERP.Domain.MasterData.Constants;

/// <summary>
/// Código canónico de la condición de pago "Contado" sembrada por <c>SalesBootstrapStep</c> para
/// toda empresa nueva (Tipo A, <c>IsSystemSeeded = true</c>) — SSOT del código, evita duplicar el
/// literal "CONTADO" en Application/Infrastructure. Único uso permitido fuera del seed:
/// resolución oficial de Contado para el snapshot de una venta directa saldada (saldo pendiente
/// exactamente cero, SALES-PAYMENT-CONDITION-01); también respalda crédito manual sin condición
/// concreta (SALES-SETTLEMENT-CREDIT-01). Nunca elegir el primer registro del catálogo (ADR-033).
/// </summary>
public static class PaymentTermCodes
{
    public const string Cash = "CONTADO";
}
