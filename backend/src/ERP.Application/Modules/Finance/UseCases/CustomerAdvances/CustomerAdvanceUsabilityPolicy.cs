using ERP.Domain.Modules.ElectronicDocuments.Enums;
using ERP.Domain.Modules.ElectronicDocuments.Interfaces;
using ERP.Domain.Modules.Finance.Entities;
using ERP.Domain.Modules.Finance.Enums;

namespace ERP.Application.Modules.Finance.UseCases.CustomerAdvances;

/// <summary>
/// ADR-052 — única regla de saldo <b>utilizable</b> de un anticipo de cliente, distinto del saldo
/// financiero (<see cref="CustomerAdvance.AvailableAmount"/>, que no cambia):
/// <list type="bullet">
/// <item>Anulado: 0.</item>
/// <item>Origen directo: todo el saldo financiero.</item>
/// <item>Origen por devolución: todo el saldo financiero solo si la nota de crédito electrónica de
/// la devolución está <see cref="ElectronicDocumentState.Authorized"/>, cualquiera sea la emisión
/// de la factura; en cualquier otro caso (pendiente, rechazada, inexistente, en anulación, anulada
/// o referencias incompletas), 0. El ERP no tiene un contrato que acredite la validez de una nota
/// de crédito física, así que ese respaldo no habilita saldo: el número de NC por sí solo no basta.</item>
/// </list>
/// El estado tributario se lee siempre del comprobante vigente (<see cref="IElectronicDocumentRepository"/>,
/// lectura agrupada por origen); nunca se copia ni se persiste en el anticipo. Los consumos la evalúan
/// con <see cref="CustomerAdvanceConsumptionGuard"/>, bajo el lock del origen.
/// </summary>
internal sealed class CustomerAdvanceUsabilityPolicy(IElectronicDocumentRepository electronicDocuments)
{
    /// <summary>Origen con que Ventas registra la nota de crédito de una devolución (fuente: la devolución).</summary>
    private const string CreditNoteSourceModule = "Sales";

    public static decimal UsableAmount(CustomerAdvance advance, ElectronicDocumentState? creditNoteState)
    {
        if (advance.Status != CustomerAdvanceStatus.Confirmed)
            return 0m;
        return advance.Origin switch
        {
            CustomerAdvanceOrigin.Direct => advance.AvailableAmount,
            CustomerAdvanceOrigin.SalesReturn
                when advance.SalesReturnId is not null
                    && creditNoteState == ElectronicDocumentState.Authorized =>
                advance.AvailableAmount,
            _ => 0m,
        };
    }

    /// <summary>
    /// Saldo utilizable por anticipo con una sola lectura de estados para todos los de origen por
    /// devolución; los directos no consultan comprobantes.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, decimal>> GetUsableAmountsAsync(
        Guid tenantId,
        IReadOnlyCollection<CustomerAdvance> advances,
        CancellationToken ct
    )
    {
        var returnIds = advances
            .Where(a => a.Origin == CustomerAdvanceOrigin.SalesReturn && a.SalesReturnId is not null)
            .Select(a => a.SalesReturnId!.Value)
            .Distinct()
            .ToList();
        var states =
            returnIds.Count == 0
                ? new Dictionary<Guid, ElectronicDocumentState>()
                : await electronicDocuments.GetCurrentStatesBySourcesAsync(
                    tenantId,
                    CreditNoteSourceModule,
                    returnIds,
                    ct
                );

        return advances
            .DistinctBy(a => a.Id)
            .ToDictionary(
                a => a.Id,
                a =>
                    UsableAmount(
                        a,
                        a.SalesReturnId is { } returnId && states.TryGetValue(returnId, out var s)
                            ? s
                            : null
                    )
            );
    }

    public async Task<decimal> GetUsableAmountAsync(CustomerAdvance advance, CancellationToken ct) =>
        (await GetUsableAmountsAsync(advance.TenantId, [advance], ct))[advance.Id];
}
