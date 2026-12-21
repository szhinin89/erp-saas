using System.Security.Cryptography;
using System.Text;
using ERP.Application.Common;
using ERP.Application.Common.Idempotency;
using ERP.Application.Modules.Finance.UseCases.CustomerAdvances;
using ERP.Domain.Common;
using ERP.Domain.Configuration.Constants;
using ERP.Domain.Configuration.Enums;
using ERP.Domain.Configuration.Interfaces;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Company.Enums;
using ERP.Domain.Modules.ElectronicDocuments.Interfaces;
using ERP.Domain.Modules.Finance.Entities;
using ERP.Domain.Modules.Finance.Enums;
using ERP.Domain.Modules.Finance.Interfaces;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Interfaces;
using ERP.Domain.Modules.SriCatalogs.Interfaces;

namespace ERP.Application.Modules.Sales.UseCases;

/// <summary>Anticipo del cliente que el borrador aplica a la factura, con su importe.</summary>
public sealed record SalesAdvanceApplicationInput(Guid CustomerAdvanceId, decimal Amount);

/// <summary>
/// SALES-RETURN-CUSTOMER-ADVANCE-01 (B04) — integración de Ventas con el único motor de anticipos
/// (<see cref="CustomerAdvance"/>): valida la selección de un borrador (sin reservar saldo), la
/// consume en la confirmación bajo los locks de la factura y los anticipos, resuelve la forma de
/// pago SRI que se congela en la factura y restituye la aplicación al anular. Invocado de forma
/// síncrona dentro de la transacción del handler que lo usa: nunca hace commit ni rollback.
/// Registrado en DI por convención (nombre terminado en "Handler" en un namespace "UseCases").
/// </summary>
public sealed class SalesInvoiceCustomerAdvanceHandler
{
    public const string MissingSriPaymentMethodMessage =
        "La factura electrónica aplica anticipos y la empresa no tiene una forma de pago SRI válida para la aplicación de anticipos. "
            + "Configúrela en Configuración → Empresa → Ventas antes de confirmar.";

    public const string ExceedsTotalMessage =
        "Los anticipos aplicados más los cobros superan el total de la factura. Ajuste los importes antes de confirmar.";

    private readonly ICustomerAdvanceRepository _advances;
    private readonly IOrgConfigResolver _settings;
    private readonly ISriCatalogLookupRepository _sriCatalog;
    private readonly CustomerAdvanceUsabilityPolicy _usability;
    private readonly CustomerAdvanceConsumptionGuard _consumption;

    public SalesInvoiceCustomerAdvanceHandler(
        ICustomerAdvanceRepository advances,
        IElectronicDocumentRepository electronicDocuments,
        ISalesReturnRepository salesReturns,
        IOrgConfigResolver settings,
        ISriCatalogLookupRepository sriCatalog
    )
    {
        _advances = advances;
        _settings = settings;
        _sriCatalog = sriCatalog;
        _usability = new(electronicDocuments);
        _consumption = new(_usability, salesReturns);
    }

    /// <summary>
    /// Valida la selección de un borrador: importes positivos con la precisión monetaria, sin
    /// anticipos repetidos, de la empresa, del cliente de la factura, vigentes y dentro de su saldo
    /// utilizable en este momento. No bloquea ni reserva saldo: la confirmación revalida todo.
    /// </summary>
    public async Task<Result<IReadOnlyList<(Guid CustomerAdvanceId, decimal Amount)>>> BuildDraftSelectionAsync(
        Guid tenantId,
        Guid customerId,
        IReadOnlyList<SalesAdvanceApplicationInput> inputs,
        CancellationToken ct
    )
    {
        if (inputs.Any(i => i.Amount <= 0m))
            return Rejected("El importe aplicado de cada anticipo debe ser mayor a cero.");
        if (inputs.Any(i => !DecimalScale.Fits(i.Amount, FiscalPrecision.TaxAmount)))
            return Rejected("El importe aplicado de un anticipo excede la precisión monetaria permitida.");
        if (inputs.Select(i => i.CustomerAdvanceId).Distinct().Count() != inputs.Count)
            return Rejected("Un anticipo no puede seleccionarse más de una vez en la misma factura.");

        var advances = new List<CustomerAdvance>(inputs.Count);
        foreach (var input in inputs)
        {
            var advance = await _advances.GetByIdAsync(tenantId, input.CustomerAdvanceId, ct);
            if (advance is null)
                return Result<IReadOnlyList<(Guid, decimal)>>.NotFound(
                    "El anticipo seleccionado no existe."
                );
            if (advance.CustomerId != customerId)
                return Rejected("El anticipo seleccionado no pertenece al cliente de la factura.");
            advances.Add(advance);
        }

        var usable = await _usability.GetUsableAmountsAsync(tenantId, advances, ct);
        foreach (var input in inputs)
            if (input.Amount > usable[input.CustomerAdvanceId])
                return Rejected(
                    "El importe aplicado excede el saldo utilizable del anticipo seleccionado."
                );

        return Result<IReadOnlyList<(Guid, decimal)>>.Success(
            inputs.Select(i => (i.CustomerAdvanceId, i.Amount)).ToList()
        );
    }

    /// <summary>
    /// Consume los anticipos seleccionados durante la confirmación, con la factura ya bloqueada:
    /// bloquea todos los anticipos en Id ascendente, después la devolución de origen de cada uno
    /// (<see cref="CustomerAdvanceConsumptionGuard"/>, en el mismo orden) y registra una aplicación
    /// directa por anticipo con la fecha de emisión de la factura. Cualquier rechazo lanza
    /// <see cref="DomainRuleViolationException"/>: el handler revierte la transacción completa.
    /// </summary>
    public async Task ApplyOnConfirmationAsync(
        SalesInvoice invoice,
        DateOnly today,
        Guid branchId,
        Guid userId,
        CancellationToken ct
    )
    {
        if (invoice.AdvanceApplications.Count == 0)
            return;

        var locked = await _advances.GetByIdsForUpdateAsync(
            invoice.TenantId,
            invoice.AdvanceApplications.Select(a => a.CustomerAdvanceId).ToList(),
            ct
        );
        var applications = invoice.AdvanceApplications.OrderBy(a => a.CustomerAdvanceId).ToList();
        foreach (var application in applications)
        {
            if (!locked.TryGetValue(application.CustomerAdvanceId, out var advance))
                throw new DomainRuleViolationException("El anticipo seleccionado ya no existe.");
            if (advance.CustomerId != invoice.CustomerId)
                throw new DomainRuleViolationException(
                    "El anticipo seleccionado no pertenece al cliente de la factura."
                );
            if (advance.Status != CustomerAdvanceStatus.Confirmed)
                throw new DomainRuleViolationException(
                    "El anticipo seleccionado está cancelado y no admite más operaciones."
                );
        }

        // Devoluciones de origen en el mismo orden determinista (anticipo ascendente): lock y
        // saldo utilizable vigente bajo el lock del anticipo.
        foreach (var application in applications)
            await _consumption.EnsureUsableAsync(
                locked[application.CustomerAdvanceId],
                application.Amount,
                ct
            );

        foreach (var application in applications)
        {
            var advance = locked[application.CustomerAdvanceId];
            CustomerAdvanceApplicationChronology.EnsureInvoiceApplication(
                advance,
                invoice.IssueDate,
                today
            );
            advance.ApplyToInvoice(
                invoice,
                application.Amount,
                branchId,
                userId,
                new ClientRequestKey(
                    application.Id,
                    SalesInvoiceAdvanceApplicationIntentV1.ComputeHash(invoice.Id, application)
                )
            );
        }
    }

    /// <summary>
    /// Forma de pago SRI del importe cubierto con anticipos, leída de la configuración vigente de la
    /// empresa. Sin anticipos: null. Factura electrónica: exige un código activo del catálogo (si no,
    /// devuelve el rechazo). Factura física: el código si es válido; su ausencia no bloquea.
    /// </summary>
    public async Task<(string? Code, string? Error)> ResolveSriPaymentMethodCodeAsync(
        SalesInvoice invoice,
        CancellationToken ct
    )
    {
        if (invoice.AdvanceAppliedAmount == 0m)
            return (null, null);

        // Resolver tipado de configuración (contexto de tenant y empresa de la confirmación).
        var raw = await _settings.GetValueAsync(
            OrgScope.Company,
            invoice.CompanyId,
            OrgSettingKeys.Sales.CustomerAdvanceSriPaymentMethodCode,
            ct
        );
        var code = string.IsNullOrWhiteSpace(raw) ? null : raw.Trim();
        var valid = code is not null && await _sriCatalog.PaymentMethodCodeExistsActiveAsync(code, ct);
        if (valid)
            return (code, null);
        return invoice.EmissionType == EmissionType.Electronic
            ? (null, MissingSriPaymentMethodMessage)
            : (null, null);
    }

    /// <summary>
    /// Restituye exactamente cada aplicación directa de la factura que se anula: bloquea sus
    /// anticipos en Id ascendente (antes de la CxC) y registra un reverso por aplicación ligado a la
    /// original. No exige elegibilidad fiscal: restituir no consume saldo.
    /// </summary>
    public async Task ReverseOnCancellationAsync(
        SalesInvoice invoice,
        string reason,
        DateOnly effectiveDate,
        Guid branchId,
        Guid userId,
        CancellationToken ct
    )
    {
        if (invoice.AdvanceApplications.Count == 0)
            return;

        var locked = await _advances.GetByIdsForUpdateAsync(
            invoice.TenantId,
            invoice.AdvanceApplications.Select(a => a.CustomerAdvanceId).ToList(),
            ct
        );
        foreach (var application in invoice.AdvanceApplications.OrderBy(a => a.CustomerAdvanceId))
        {
            if (!locked.TryGetValue(application.CustomerAdvanceId, out var advance))
                throw new InvalidOperationException(
                    "Invariante violada: el anticipo aplicado a la factura no está disponible para restituirlo."
                );
            advance.ReverseInvoiceApplication(
                invoice.Id,
                new CustomerAdvanceCompensation(
                    reason,
                    invoice.InvoiceNumber,
                    effectiveDate
                ),
                branchId,
                userId,
                SalesInvoiceAdvanceApplicationIntentV1.ReversalKey(invoice.Id, application)
            );
        }
    }

    private static Result<IReadOnlyList<(Guid CustomerAdvanceId, decimal Amount)>> Rejected(
        string message
    ) => Result<IReadOnlyList<(Guid, decimal)>>.ValidationFailure(message);
}

/// <summary>
/// Representación canónica V1 de la aplicación directa de un anticipo a una factura (y de su
/// reverso): operación, factura, anticipo e importe. La identidad de la aplicación es la fila de la
/// factura (<see cref="SalesInvoiceAdvanceApplication.Id"/>); la del reverso se deriva de ella de
/// forma determinista. Cambiar su forma = V2.
/// </summary>
internal sealed record SalesInvoiceAdvanceApplicationIntentV1(
    string Operation,
    Guid SalesInvoiceId,
    Guid CustomerAdvanceId,
    decimal Amount
)
{
    public static string ComputeHash(Guid invoiceId, SalesInvoiceAdvanceApplication application) =>
        CanonicalRequestFingerprint.Compute(
            new SalesInvoiceAdvanceApplicationIntentV1(
                "CustomerAdvance.InvoiceApplication",
                invoiceId,
                application.CustomerAdvanceId,
                application.Amount
            )
        );

    public static ClientRequestKey ReversalKey(
        Guid invoiceId,
        SalesInvoiceAdvanceApplication application
    )
    {
        var hash = CanonicalRequestFingerprint.Compute(
            new SalesInvoiceAdvanceApplicationIntentV1(
                "CustomerAdvance.InvoiceApplicationReversal",
                invoiceId,
                application.CustomerAdvanceId,
                application.Amount
            )
        );
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"invoice-application-reversal:{application.Id:N}"));
        return new ClientRequestKey(new Guid(bytes.AsSpan(0, 16)), hash);
    }
}
