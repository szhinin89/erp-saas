using ERP.Domain.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Purchases;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.Events;

namespace ERP.Domain.Modules.Sales.Entities;

/// <summary>
/// Devolución de venta (P0-01) — agregado independiente de <see cref="SalesInvoice"/>, referenciada
/// solo por Id (mismo patrón que <see cref="SalesReceivable.InvoiceId"/>). Una factura autorizada
/// puede tener múltiples devoluciones parciales a lo largo del tiempo. El invariante de "no exceder
/// lo vendido" se valida en Application (requiere consulta cross-agregado), no aquí.
/// </summary>
public sealed class SalesReturn : AuditableEntity, ITenantScopedEntity, ICompanyOperationalEntity
{
    public const int ReturnNumberMaxLen = 30;
    public const int ReasonMaxLen = 500;

    public Guid CompanyId { get; private set; }
    public Guid SalesInvoiceId { get; private set; }
    public Guid CustomerId { get; private set; }
    public string ReturnNumber { get; private set; } = null!;
    public string Reason { get; private set; } = null!;

    /// <summary>
    /// Secuencial SRI ("04" Nota de Crédito, formato "EST-PTO-SECUENCIAL") congelado una única
    /// vez tras autorizar la devolución — mismo patrón exacto que
    /// <see cref="SalesInvoice.SetInvoiceNumber"/>: se captura una sola vez
    /// (<c>IDocumentSequenceRepository.CaptureNextAsync</c>) y nunca se vuelve a solicitar, para
    /// no reemitir secuenciales SRI en reintentos de emisión electrónica. Independiente del
    /// número de factura original — la Nota de Crédito es su propio documento fiscal.
    /// </summary>
    public string? CreditNoteDocumentNumber { get; private set; }

    public SalesReturnStatus Status { get; private set; } = SalesReturnStatus.Draft;

    // ── Totales snapshot (congelados al autorizar) ──────────────────────
    public decimal? AuthorizedSubtotal { get; private set; }
    public decimal? AuthorizedTotalVat { get; private set; }
    public decimal? AuthorizedTotalIce { get; private set; }
    public decimal? AuthorizedTotalDiscount { get; private set; }

    /// <summary>
    /// TAX-LINE-SSOT-ICE-IRBPNR-01 (ADR-032 §3.3, Subfase 5D-4) — suma de
    /// <c>SalesReturnDetail.IrbpnrAmount</c>. Deliberadamente NO se agrega a
    /// <see cref="SalesReturnAuthorizedEvent"/> en esta subfase (alimenta el traductor contable,
    /// Subfase 5E). <see cref="GrandTotal"/> YA incluye IRBPNR automáticamente desde 5D-3 (vía
    /// <c>SalesReturnDetail.TaxInclusiveTotal</c>) — este campo es solo la apertura informativa.
    /// </summary>
    public decimal? AuthorizedTotalIrbpnr { get; private set; }
    public decimal? AuthorizedGrandTotal { get; private set; }

    private readonly List<SalesReturnDetail> _lines = new();
    public IReadOnlyList<SalesReturnDetail> Lines => _lines.AsReadOnly();

    private readonly List<SalesReturnRefundAllocation> _refundAllocations = new();
    public IReadOnlyList<SalesReturnRefundAllocation> RefundAllocations =>
        _refundAllocations.AsReadOnly();

    // ── Calculated (NOT persisted) ──────────────────────────────────────
    // ADR-053 — las líneas devueltas persisten sus importes exactos; los totales monetarios son la
    // proyección declarada de esas líneas (FiscalDocument) y se congelan en Authorized* al autorizar.
    public decimal Subtotal => AuthorizedSubtotal ?? FiscalDocument().GrossAmount;
    public decimal TotalDiscount => AuthorizedTotalDiscount ?? FiscalDocument().TotalDiscount;

    /// <summary>ADR-053 etapa 5 — total sin impuestos (Σ base declarada de las líneas devueltas).</summary>
    public decimal TotalWithoutTaxes => Subtotal - TotalDiscount;
    public decimal TotalIce => AuthorizedTotalIce ?? DeclaredTax(SriTaxCategoryCodes.Ice);
    public decimal TotalVat => AuthorizedTotalVat ?? DeclaredTax(SriTaxCategoryCodes.Vat);
    public decimal TotalIrbpnr => AuthorizedTotalIrbpnr ?? DeclaredTax(SriTaxCategoryCodes.Irbpnr);
    public decimal GrandTotal => AuthorizedGrandTotal ?? FiscalDocument().Total;

    /// <summary>
    /// ADR-053 — proyección declarada de la Nota de Crédito (<see cref="SriTaxCalculator.DeclareDocument"/>)
    /// desde los importes exactos persistidos de sus líneas. Numeración determinista (por Id), la misma
    /// al autorizar y al emitir.
    /// </summary>
    public FiscalDocumentResult FiscalDocument() =>
        SriTaxCalculator.DeclareDocument(
            OrderedLines().Select((line, index) => line.ExactFiscalLine(index + 1)).ToList()
        );

    /// <summary>Número de <paramref name="line"/> en <see cref="FiscalDocument"/>.</summary>
    public int FiscalLineNumber(SalesReturnDetail line)
    {
        var index = OrderedLines().FindIndex(l => ReferenceEquals(l, line));
        if (index < 0)
            throw new InvalidOperationException("Invariante violada: la línea no pertenece a la devolución.");
        return index + 1;
    }

    private List<SalesReturnDetail> OrderedLines() => _lines.OrderBy(l => l.Id).ToList();

    private decimal DeclaredTax(string taxCode) => DeclaredTax(FiscalDocument(), taxCode);

    private static decimal DeclaredTax(FiscalDocumentResult declared, string taxCode) =>
        declared.TaxGroups.Where(g => g.TaxCode == taxCode).Sum(g => g.Amount);

    private SalesReturn() { }

    // ── Factory ─────────────────────────────────────────────────────────
    public static SalesReturn CreateDraft(
        Guid tenantId,
        Guid companyId,
        Guid salesInvoiceId,
        Guid customerId,
        string returnNumber,
        string reason,
        Guid createdBy
    )
    {
        if (salesInvoiceId == Guid.Empty)
            throw new ArgumentException(
                "La factura origen es obligatoria.",
                nameof(salesInvoiceId)
            );
        if (customerId == Guid.Empty)
            throw new ArgumentException("El cliente es obligatorio.", nameof(customerId));
        if (string.IsNullOrWhiteSpace(returnNumber))
            throw new ArgumentException(
                "El número de devolución es obligatorio.",
                nameof(returnNumber)
            );
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException(
                "El motivo de la devolución es obligatorio.",
                nameof(reason)
            );

        var salesReturn = new SalesReturn
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            CompanyId = companyId,
            SalesInvoiceId = salesInvoiceId,
            CustomerId = customerId,
            ReturnNumber = returnNumber.Trim(),
            Reason = reason.Trim(),
            Status = SalesReturnStatus.Draft,
        };
        salesReturn.SetCreated(createdBy);

        salesReturn.RaiseDomainEvent(
            new SalesReturnDraftCreatedEvent(
                salesReturn.Id,
                salesInvoiceId,
                customerId,
                salesReturn.ReturnNumber,
                salesReturn.Reason,
                tenantId,
                companyId,
                createdBy
            )
        );

        return salesReturn;
    }

    // ── Lines ───────────────────────────────────────────────────────────
    public void AddLine(SalesReturnDetail line, Guid updatedBy)
    {
        EnsureDraft();
        ArgumentNullException.ThrowIfNull(line);

        _lines.Add(line);
        SetUpdated(updatedBy);
    }

    public void RemoveLine(Guid lineId, Guid updatedBy)
    {
        EnsureDraft();
        var line = _lines.FirstOrDefault(l => l.Id == lineId);
        if (line is null)
            throw new DomainRuleViolationException(
                "La línea indicada no pertenece a esta devolución."
            );

        _lines.Remove(line);
        SetUpdated(updatedBy);
    }

    // ── Refund allocations (asignación explícita del operador — sin prorrateo automático) ──
    public void AddRefundAllocation(SalesReturnRefundAllocation allocation, Guid updatedBy)
    {
        EnsureDraft();
        ArgumentNullException.ThrowIfNull(allocation);

        _refundAllocations.Add(allocation);
        SetUpdated(updatedBy);
    }

    /// <summary>
    /// SALES-RETURN-CUSTOMER-ADVANCE-01 — liquidación automática del total declarado, con el saldo
    /// pendiente vigente de la CxC de la factura leído bajo su lock (<c>null</c> sin CxC):
    /// crédito CxC = mín(total, saldo) y anticipo = total − crédito. Solo persiste los destinos
    /// positivos; su suma es exactamente el total (lo revalida <see cref="Authorize"/>). Ninguna
    /// asignación externa interviene: el borrador no debe tener asignaciones previas.
    /// </summary>
    public void SettleRefund(decimal? receivableBalanceDue, Guid updatedBy)
    {
        EnsureDraft();
        if (_refundAllocations.Count > 0)
            throw new InvalidOperationException(
                "Invariante violada: la devolución ya tiene destinos de reembolso asignados."
            );
        var balance = receivableBalanceDue ?? 0m;
        if (balance < 0m)
            throw new InvalidOperationException(
                "Invariante violada: el saldo pendiente de la cuenta por cobrar es negativo."
            );

        var total = FiscalDocument().Total;
        if (total <= 0m)
            throw new DomainRuleViolationException(
                "No puedes autorizar esta devolución porque su total es $0 o negativo. Revisa las cantidades de las líneas antes de autorizar."
            );

        var receivableCredit = Math.Min(total, balance);
        var customerAdvance = total - receivableCredit;
        if (receivableCredit > 0m)
            _refundAllocations.Add(
                SalesReturnRefundAllocation.Create(
                    Id,
                    TenantId,
                    SalesReturnRefundMethod.ReceivableCredit,
                    receivableCredit
                )
            );
        if (customerAdvance > 0m)
            _refundAllocations.Add(
                SalesReturnRefundAllocation.Create(
                    Id,
                    TenantId,
                    SalesReturnRefundMethod.CustomerAdvance,
                    customerAdvance
                )
            );
        SetUpdated(updatedBy);
    }

    /// <summary>Σ de los destinos de reembolso con el método indicado.</summary>
    public decimal RefundedTo(SalesReturnRefundMethod method) =>
        _refundAllocations.Where(a => a.Method == method).Sum(a => a.Amount);

    public void RemoveRefundAllocation(Guid allocationId, Guid updatedBy)
    {
        EnsureDraft();
        var allocation = _refundAllocations.FirstOrDefault(a => a.Id == allocationId);
        if (allocation is null)
            throw new DomainRuleViolationException(
                "La asignación de reembolso indicada no pertenece a esta devolución."
            );

        _refundAllocations.Remove(allocation);
        SetUpdated(updatedBy);
    }

    // ── Authorize (final — immutable after this) ─────────────────────────
    /// <param name="updatedBy"></param>
    /// <param name="refundCashRegisterId">
    /// ACCOUNTING-10: caja de la sesión que ejecuta el reembolso en efectivo (resuelta por
    /// Application, la misma donde se registra el <c>SaleRefund</c>); viaja en el evento para que
    /// Accounting acredite la cuenta de esa caja.
    /// </param>
    public void Authorize(Guid updatedBy, Guid? refundCashRegisterId = null)
    {
        EnsureDraft();
        if (_lines.Count == 0)
            throw new DomainRuleViolationException(
                "No puedes autorizar esta devolución porque no tiene líneas agregadas. Agrega al menos una línea antes de autorizar."
            );
        if (_refundAllocations.Count == 0)
            throw new DomainRuleViolationException(
                "No puedes autorizar esta devolución porque no has indicado cómo se reembolsará. Agrega al menos una asignación de reembolso (efectivo o crédito) antes de autorizar."
            );

        // Validar la igualdad monetaria antes de congelar o modificar la autorización.
        var declared = FiscalDocument();
        if (declared.Total <= 0)
            throw new DomainRuleViolationException(
                "No puedes autorizar esta devolución porque su total es $0 o negativo. Revisa las cantidades de las líneas antes de autorizar."
            );
        var allocationSum = _refundAllocations.Sum(a => a.Amount);
        if (allocationSum != declared.Total)
            throw new DomainRuleViolationException(
                $"El total de las asignaciones de reembolso (${allocationSum:F2}) no coincide con el total devuelto (${declared.Total:F2}). "
                    + "Ajusta las asignaciones de reembolso hasta que sumen exactamente el total."
            );

        Freeze();
        AuthorizedSubtotal = declared.GrossAmount;
        AuthorizedTotalDiscount = declared.TotalDiscount;
        AuthorizedTotalVat = DeclaredTax(declared, SriTaxCategoryCodes.Vat);
        AuthorizedTotalIce = DeclaredTax(declared, SriTaxCategoryCodes.Ice);
        AuthorizedTotalIrbpnr = DeclaredTax(declared, SriTaxCategoryCodes.Irbpnr);
        AuthorizedGrandTotal = declared.Total;

        Status = SalesReturnStatus.Authorized;
        SetUpdated(updatedBy);

        // ACCOUNTING-10 — RefundAllocations es la SSOT del destino del reembolso; cada destino viaja
        // por separado (el anticipo nunca se expresa como efectivo).
        var cashRefunded = RefundedTo(SalesReturnRefundMethod.Cash);
        var receivableCredited = RefundedTo(SalesReturnRefundMethod.ReceivableCredit);
        var customerAdvanceCredited = RefundedTo(SalesReturnRefundMethod.CustomerAdvance);

        RaiseDomainEvent(
            new SalesReturnAuthorizedEvent(
                Id,
                SalesInvoiceId,
                ReturnNumber,
                AuthorizedGrandTotal!.Value,
                updatedBy,
                TenantId,
                CompanyId,
                AuthorizedSubtotal!.Value,
                AuthorizedTotalVat!.Value,
                AuthorizedTotalIce!.Value,
                AuthorizedTotalDiscount!.Value,
                Reason,
                AuthorizedTotalIrbpnr!.Value,
                cashRefunded,
                receivableCredited,
                cashRefunded > 0m ? refundCashRegisterId : null,
                customerAdvanceCredited
            )
        );
    }

    // ── Nota de Crédito (secuencial SRI, asignación única — irreversible) ────────
    public void SetCreditNoteDocumentNumber(string documentNumber)
    {
        if (!string.IsNullOrWhiteSpace(CreditNoteDocumentNumber))
            throw new DomainRuleViolationException(
                "El número de Nota de Crédito ya fue asignado y no puede modificarse."
            );
        if (string.IsNullOrWhiteSpace(documentNumber))
            throw new ArgumentException(
                "El número de Nota de Crédito es obligatorio.",
                nameof(documentNumber)
            );
        CreditNoteDocumentNumber = documentNumber.Trim();
    }

    // ── Cancel ─────────────────────────────────────────────────────────
    public void Cancel(Guid cancelledBy)
    {
        EnsureDraft();

        Status = SalesReturnStatus.Cancelled;
        SetUpdated(cancelledBy);

        RaiseDomainEvent(
            new SalesReturnCancelledEvent(
                Id,
                SalesInvoiceId,
                CustomerId,
                ReturnNumber,
                Reason,
                TenantId,
                CompanyId,
                cancelledBy
            )
        );
    }

    // ── Freeze (called once on Authorize — irreversible) ─────────────────
    private void Freeze()
    {
        foreach (var line in _lines)
            line.Freeze();
    }

    // ── Guards ─────────────────────────────────────────────────────────
    private void EnsureDraft()
    {
        if (Status != SalesReturnStatus.Draft)
            throw new DomainRuleViolationException(
                "Esta devolución ya no está en borrador (fue autorizada o cancelada), por lo que no se puede modificar."
            );
    }
}
