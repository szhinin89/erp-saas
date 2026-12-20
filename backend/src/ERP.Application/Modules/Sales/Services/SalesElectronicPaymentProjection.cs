using ERP.Application.Common;
using ERP.Application.Modules.ElectronicDocuments.DTOs;
using ERP.Domain.Common;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Policies;

namespace ERP.Application.Modules.Sales.Services;

/// <summary>Proyecta cobros y cuotas originales; nunca modifica el settlement ni la cartera.</summary>
internal static class SalesElectronicPaymentProjection
{
    public static Result<IReadOnlyList<ElectronicDocumentPayment>> Project(SalesInvoice invoice,
        IReadOnlyDictionary<Guid, PaymentMethod> methods, IReadOnlyDictionary<Guid, string> sriCodes)
    {
        var payments = invoice.Payments;
        var result = new List<ElectronicDocumentPayment>();
        if (payments.Sum(p => p.Amount) != invoice.GrandTotal)
            return Failure("Los importes de pago no coinciden exactamente con el total de la factura.");

        // COR-02: la mejora de plazos no agrega barreras a documentos autorizados. Sin una
        // asignación demostrable se conserva la salida base (código/importe por pago, sin plazo),
        // autorizada expresamente por el propietario; su limitación tributaria queda documentada.
        if (invoice.PaymentSchedules.Count == 0)
            return OriginalPayments(invoice, sriCodes);

        if (invoice.PaymentSchedules.Any(s => s.DueDate < invoice.IssueDate))
            return Failure("El cronograma contiene vencimientos anteriores a la fecha de emisión.");

        if (payments.Any(p => !methods.ContainsKey(p.PaymentMethodId)))
            return OriginalPayments(invoice, sriCodes);
        var credit = payments.Where(p => methods[p.PaymentMethodId].IsCreditAllowed).ToList();
        var immediate = payments.Where(p => !methods[p.PaymentMethodId].IsCreditAllowed).ToList();
        var settlement = SalesSettlementPolicy.Calculate(invoice.GrandTotal, immediate.Sum(p => p.Amount));
        var codes = credit.Select(p => sriCodes[p.Id]).Distinct(StringComparer.Ordinal).ToList();
        if (codes.Count != 1)
            return OriginalPayments(invoice, sriCodes);
        if (credit.Sum(p => p.Amount) != settlement.PendingBalance
            || invoice.PaymentSchedules.Sum(s => s.Amount) != settlement.PendingBalance
            || invoice.PaymentSchedules.Any(s => !DecimalScale.Fits(s.Amount, FiscalPrecision.TaxAmount))
            || invoice.PaymentSchedules.Select(s => s.InstallmentNumber).Distinct().Count() != invoice.PaymentSchedules.Count)
            return OriginalPayments(invoice, sriCodes);

        result.AddRange(immediate.Select(p => new ElectronicDocumentPayment(sriCodes[p.Id], p.Amount, null, null)));
        result.AddRange(invoice.PaymentSchedules.OrderBy(s => s.InstallmentNumber).Select(s =>
            new ElectronicDocumentPayment(codes[0], s.Amount, s.DueDate.DayNumber - invoice.IssueDate.DayNumber, "dias")));
        return Result<IReadOnlyList<ElectronicDocumentPayment>>.Success(result);
    }

    private static Result<IReadOnlyList<ElectronicDocumentPayment>> OriginalPayments(SalesInvoice invoice,
        IReadOnlyDictionary<Guid, string> sriCodes) =>
        Result<IReadOnlyList<ElectronicDocumentPayment>>.Success(invoice.Payments.Select(p =>
            new ElectronicDocumentPayment(sriCodes[p.Id], p.Amount, null, null)).ToList());

    private static Result<IReadOnlyList<ElectronicDocumentPayment>> Failure(string message) =>
        Result<IReadOnlyList<ElectronicDocumentPayment>>.ValidationFailure(message);
}
