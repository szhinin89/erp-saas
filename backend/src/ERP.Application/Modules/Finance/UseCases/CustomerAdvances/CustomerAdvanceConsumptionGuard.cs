using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Finance.Entities;
using ERP.Domain.Modules.Finance.Enums;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.Interfaces;

namespace ERP.Application.Modules.Finance.UseCases.CustomerAdvances;

/// <summary>
/// ADR-052 §18 — exige saldo utilizable a toda operación que consume un anticipo (aplicación y
/// devolución de dinero), dentro de su transacción, con el anticipo ya bloqueado y después del
/// replay. Las reversas restituyen saldo y no pasan por aquí.
/// </summary>
/// <remarks>
/// Para el origen por devolución toma primero el lock de la fila de la devolución
/// (<see cref="ISalesReturnRepository.GetCurrentStatusAsync"/> con <c>FOR UPDATE</c>): es el mismo
/// lock de origen que el guard de Ventas toma en toda transición del comprobante que puede sacar
/// la nota de crédito de <c>Authorized</c> o descartarla (reclamo de envío y de retransmisión,
/// cancelación del origen y anulación SRI). El estado se lee después, así que hasta el commit del
/// consumo ninguna de esas transiciones puede invalidarlo; la que llega antes se ve. Orden de locks:
/// anticipo → devolución de origen → CxC (aplicación) o destino y turno (devolución de dinero); las
/// transiciones del comprobante no toman anticipos ni CxC, por lo que no hay ciclo.
/// </remarks>
internal sealed class CustomerAdvanceConsumptionGuard(
    CustomerAdvanceUsabilityPolicy usability,
    ISalesReturnRepository salesReturns
)
{
    public const string BlockedMessage =
        "El monto solicitado excede el saldo utilizable del anticipo: el saldo originado por una devolución solo se usa con su nota de crédito autorizada.";

    public async Task EnsureUsableAsync(CustomerAdvance advance, decimal amount, CancellationToken ct)
    {
        if (advance.Origin == CustomerAdvanceOrigin.Direct)
            return;

        var returnStatus = advance.SalesReturnId is { } returnId
            ? await salesReturns.GetCurrentStatusAsync(
                advance.TenantId,
                advance.CompanyId,
                returnId,
                forUpdate: true,
                ct
            )
            : null;
        var usable =
            returnStatus == SalesReturnStatus.Authorized
                ? await usability.GetUsableAmountAsync(advance, ct)
                : 0m;
        // Lo que excede el saldo financiero lo rechaza el agregado con su propio mensaje.
        if (amount > usable && usable < advance.AvailableAmount)
            throw new DomainRuleViolationException(BlockedMessage);
    }
}
