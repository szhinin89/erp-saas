using ERP.Domain.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Finance.Enums;
using ERP.Domain.Modules.Finance.Events;

namespace ERP.Domain.Modules.Finance.Entities;

/// <summary>
/// Liquidación de AR/AP (Fase 5.5.5.2) — agregado raíz independiente de <c>SalesReceivable</c> y
/// <c>PurchasePayable</c> (decisión de la auditoría Fase 5.5.5.1): un mismo cobro/pago puede
/// aplicarse contra varios documentos (facturas/cuotas) de forma parcial, lo cual no tiene lugar
/// natural dentro de la propia CxC/CxP sin convertirlas en aggregate roots sobrecargados. Mismo
/// patrón de ciclo de vida que <c>JournalEntry</c> (ADR-026 Fase 5.2/5.4): Draft mientras se
/// agregan líneas vía <see cref="AddApplicationLine"/>, <see cref="Apply"/> valida el invariante
/// de balance y publica el hecho de negocio, <see cref="Reverse"/> es la única vía para invalidar
/// un pago ya aplicado.
/// </summary>
/// <remarks>
/// Este aggregate NUNCA referencia instancias de <c>SalesReceivable</c>/<c>PurchasePayable</c> —
/// solo sus Id, vía <see cref="PaymentApplicationLine"/>. Incrementar/decrementar
/// <c>PaidAmount</c> en esos aggregates (<c>RegisterCollection</c>/<c>RegisterPayment</c>/
/// <c>ReverseCollection</c>/<c>ReversePayment</c>) es responsabilidad del caso de uso de
/// Application que coordina ambos aggregates reaccionando a los eventos de este — Application no
/// existe todavía en esta fase (Domain-only, Fase 5.5.5.2).
/// </remarks>
public sealed class Payment : AuditableEntity, ITenantScopedEntity, ICompanyOperationalEntity
{
    public Guid CompanyId { get; private set; }
    public PaymentDirection Direction { get; private set; }

    /// <summary>BusinessPartner aplicable: cliente si <see cref="Direction"/> es Collection, proveedor si es Payment.</summary>
    public Guid PartnerId { get; private set; }

    public decimal Amount { get; private set; }
    public DateOnly PaymentDate { get; private set; }

    /// <summary>Catálogo <c>PaymentMethod</c> (Sales) — referencia por Id, sin navegación de dominio (mismo criterio que AccountingPeriodId en JournalEntry).</summary>
    public Guid? PaymentMethodId { get; private set; }

    /// <summary>
    /// FINANCIAL-DESTINATION-TO-BANK-ACCOUNT-MIGRATION-01 — cuenta bancaria real que recibió/
    /// originó el efectivo de este cobro/pago, referencia por Id sin navegación de dominio (mismo
    /// criterio que <see cref="PaymentMethodId"/>). Mutuamente excluyente con
    /// <see cref="CashRegisterId"/> — nunca ambos a la vez. Opcional: un pago sin destino
    /// específico sigue contabilizando con la cuenta fija de la <c>PostingRule</c> (comportamiento
    /// previo, sin cambios) — ver <see cref="Events.CollectionAppliedEvent"/>/
    /// <see cref="Events.SupplierPaymentAppliedEvent"/> para cómo Accounting lo consume.
    /// </summary>
    public Guid? CompanyBankAccountId { get; private set; }

    /// <summary>Caja real que recibió/originó el efectivo — mutuamente excluyente con <see cref="CompanyBankAccountId"/>.</summary>
    public Guid? CashRegisterId { get; private set; }

    public string? Reference { get; private set; }
    public PaymentStatus Status { get; private set; }
    public DateTime? AppliedAtUtc { get; private set; }
    public DateTime? ReversedAtUtc { get; private set; }
    public string? ReverseReason { get; private set; }

    /// <summary>
    /// ZH-FINANCIAL-COMMAND-IDEMPOTENCY-01 — intención del cliente que originó el cobro (único por
    /// Tenant + ClientRequestId). Null en registros históricos.
    /// </summary>
    public Guid? ClientRequestId { get; private set; }

    /// <summary>Huella SHA-256 del request canónico asociado a <see cref="ClientRequestId"/>.</summary>
    public string? RequestPayloadHash { get; private set; }

    private readonly List<PaymentApplicationLine> _lines = new();
    public IReadOnlyCollection<PaymentApplicationLine> Lines => _lines.AsReadOnly();

    private Payment() { }

    public static Payment Create(
        Guid tenantId,
        Guid companyId,
        PaymentDirection direction,
        Guid partnerId,
        decimal amount,
        DateOnly paymentDate,
        Guid? paymentMethodId,
        string? reference,
        Guid createdBy,
        Guid? companyBankAccountId = null,
        Guid? cashRegisterId = null
    )
    {
        if (partnerId == Guid.Empty)
            throw new ArgumentException(
                "El cliente o proveedor es obligatorio.",
                nameof(partnerId)
            );
        if (!DecimalScale.Fits(amount, FiscalPrecision.TaxAmount))
            throw new DomainRuleViolationException("El importe debe ser representable en la precisión monetaria.");
        if (amount <= 0)
            throw new ArgumentException("El monto del pago debe ser mayor a cero.", nameof(amount));
        if (companyBankAccountId is not null && cashRegisterId is not null)
            throw new ArgumentException(
                "Un pago no puede tener cuenta bancaria y caja destino a la vez.",
                nameof(cashRegisterId)
            );

        var payment = new Payment
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            CompanyId = companyId,
            Direction = direction,
            PartnerId = partnerId,
            Amount = amount,
            PaymentDate = paymentDate,
            PaymentMethodId = paymentMethodId,
            CompanyBankAccountId = companyBankAccountId,
            CashRegisterId = cashRegisterId,
            Reference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim(),
            Status = PaymentStatus.Draft,
        };
        payment.SetCreated(createdBy);
        return payment;
    }

    /// <summary>
    /// Agrega una línea de aplicación contra un documento de AR/AP. El documento referenciado
    /// (<paramref name="documentId"/>) debe corresponder a <c>SalesReceivable.Id</c> si
    /// <see cref="Direction"/> es Collection, o a <c>PurchasePayable.Id</c> si es Payment — este
    /// método decide cuál de los dos IDs de <see cref="PaymentApplicationLine"/> asignar según la
    /// dirección propia, para que no exista forma de mezclar ambos tipos de documento bajo un
    /// mismo pago. Solo permitido mientras el pago está en <see cref="PaymentStatus.Draft"/> — no
    /// valida balance en cada llamada (ver <see cref="Apply"/> para el invariante de agregado).
    /// </summary>
    public void AddApplicationLine(Guid documentId, Guid? installmentId, decimal appliedAmount)
    {
        if (Status != PaymentStatus.Draft)
            throw new DomainRuleViolationException(
                $"Solo se pueden agregar líneas de aplicación mientras el pago está en Draft (estado actual: {Status})."
            );

        var line =
            Direction == PaymentDirection.Collection
                ? PaymentApplicationLine.CreateForReceivable(
                    Id,
                    TenantId,
                    documentId,
                    installmentId,
                    appliedAmount,
                    (short)_lines.Count
                )
                : PaymentApplicationLine.CreateForPayable(
                    Id,
                    TenantId,
                    documentId,
                    installmentId,
                    appliedAmount,
                    (short)_lines.Count
                );

        _lines.Add(line);
    }

    /// <summary>
    /// ZH-FINANCIAL-COMMAND-IDEMPOTENCY-01 — vincula el cobro a la intención del cliente que lo
    /// origina. Set-once: se fija al crearlo y nunca cambia.
    /// </summary>
    public void BindClientRequest(ClientRequestKey key)
    {
        if (ClientRequestId is not null)
            throw new DomainRuleViolationException("La intención del cliente ya fue asignada.");
        ClientRequestId = key.Id;
        RequestPayloadHash = key.PayloadHash;
    }

    /// <summary>
    /// Invariante de balance del agregado: Σ AppliedAmount de las líneas == <see cref="Amount"/>.
    /// Mismo criterio que <c>JournalEntry.EnsureBalanced()</c> — un pago sin líneas cumple
    /// trivialmente solo si <see cref="Amount"/> también es 0, lo cual <c>Create()</c> ya impide
    /// (<c>amount &gt; 0</c> obligatorio), por lo que un pago Draft sin líneas nunca pasa este
    /// chequeo — <see cref="Apply"/> exige además al menos una línea.
    /// </summary>
    public void EnsureBalanced()
    {
        var totalApplied = _lines.Sum(l => l.AppliedAmount);
        if (totalApplied != Amount)
            throw new DomainRuleViolationException(
                $"El pago no está balanceado: aplicado ({totalApplied:F2}) distinto del monto del pago ({Amount:F2})."
            );
    }

    /// <summary>
    /// Aplicación definitiva del pago (Draft -&gt; Applied): exige al menos una línea, valida el
    /// balance y publica <see cref="CollectionAppliedEvent"/>/<see cref="SupplierPaymentAppliedEvent"/>
    /// según <see cref="Direction"/>. Un pago desbalanceado o sin líneas nunca llega a Applied.
    /// </summary>
    public void Apply(Guid appliedBy)
    {
        if (Status != PaymentStatus.Draft)
            throw new DomainRuleViolationException(
                $"Solo un pago en estado Draft puede aplicarse (estado actual: {Status})."
            );
        if (_lines.Count == 0)
            throw new DomainRuleViolationException(
                "El pago debe tener al menos una línea de aplicación."
            );

        EnsureBalanced();

        Status = PaymentStatus.Applied;
        AppliedAtUtc = DateTime.UtcNow;
        SetUpdated(appliedBy);

        RaiseDomainEvent(
            Direction == PaymentDirection.Collection
                ? new CollectionAppliedEvent(
                    TenantId,
                    Id,
                    CompanyId,
                    PartnerId,
                    Amount,
                    PaymentDate,
                    CompanyBankAccountId,
                    CashRegisterId
                )
                : new SupplierPaymentAppliedEvent(
                    TenantId,
                    Id,
                    CompanyId,
                    PartnerId,
                    Amount,
                    PaymentDate,
                    CompanyBankAccountId,
                    CashRegisterId
                )
        );
    }

    /// <summary>
    /// Reverso del pago (Fase 5.5.5.2): solo un pago <see cref="PaymentStatus.Applied"/> puede
    /// reversarse — impide tanto reversar un Draft (nunca tuvo efecto real) como reversar dos
    /// veces (el mismo chequeo de estado lo bloquea, sin bandera adicional). A diferencia de
    /// <c>JournalEntry.Reverse()</c>, no crea un segundo <c>Payment</c> "espejo": el reverso de
    /// una liquidación no requiere partida doble, solo invalidar el efecto y notificarlo — el
    /// caso de uso de Application (fase futura) es quien decrementa <c>PaidAmount</c> en cada
    /// documento afectado vía <c>ReverseCollection</c>/<c>ReversePayment</c>.
    /// </summary>
    public void Reverse(Guid reversedBy, string reason)
    {
        if (Status != PaymentStatus.Applied)
            throw new DomainRuleViolationException(
                $"Solo un pago Applied puede reversarse (estado actual: {Status})."
            );
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("El motivo del reverso es obligatorio.", nameof(reason));

        var trimmedReason = reason.Trim();

        Status = PaymentStatus.Reversed;
        ReversedAtUtc = DateTime.UtcNow;
        ReverseReason = trimmedReason;
        SetUpdated(reversedBy);

        RaiseDomainEvent(
            Direction == PaymentDirection.Collection
                ? new CollectionReversedEvent(
                    TenantId,
                    Id,
                    CompanyId,
                    PartnerId,
                    Amount,
                    trimmedReason
                )
                : new SupplierPaymentReversedEvent(
                    TenantId,
                    Id,
                    CompanyId,
                    PartnerId,
                    Amount,
                    trimmedReason
                )
        );
    }
}
