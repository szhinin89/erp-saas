using ERP.Domain.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Sales.Enums;
using static ERP.Domain.Common.FiscalPrecision;

namespace ERP.Domain.Modules.Sales.Entities;

public sealed class SalesReceivable
    : AuditableEntity,
        ITenantScopedEntity,
        ICompanyOperationalEntity
{
    public const int StatusMaxLen = 20;
    public const int DocumentNumberMaxLen = 50;

    public Guid CompanyId { get; private set; }
    public SalesReceivableOrigin Origin { get; private set; } = SalesReceivableOrigin.Invoice;

    /// <summary>Solo <see cref="SalesReceivableOrigin.Invoice"/>; null para un saldo inicial.</summary>
    public Guid? InvoiceId { get; private set; }
    public Guid CustomerId { get; private set; }

    // IL-5A — datos propios de un saldo inicial (Origin = InitialBalance); null para Invoice, cuyo
    // número/fecha/sucursal viven en la factura.
    public string? DocumentNumber { get; private set; }

    /// <summary>
    /// Clave de unicidad de <see cref="DocumentNumber"/> (<see cref="NormalizeDocumentNumber"/>),
    /// calculada por la fábrica y protegida por índice único parcial en BD.
    /// </summary>
    public string? DocumentNumberNormalized { get; private set; }
    public DateOnly? IssueDate { get; private set; }
    public Guid? BranchId { get; private set; }
    public Guid? ImportBatchId { get; private set; }
    public decimal OriginalAmount { get; private set; }
    public decimal PaidAmount { get; private set; }
    public string Status { get; private set; } = "pending";

    public decimal BalanceDue =>
        Status == "cancelled" ? 0m : OriginalAmount - PaidAmount;

    private readonly List<SalesReceivableInstallment> _installments = new();
    public IReadOnlyList<SalesReceivableInstallment> Installments => _installments.AsReadOnly();

    private SalesReceivable() { }

    public static SalesReceivable Create(
        Guid tenantId,
        Guid companyId,
        Guid invoiceId,
        Guid customerId,
        decimal originalAmount,
        Guid createdBy
    )
    {
        if (invoiceId == Guid.Empty)
            throw new ArgumentException("La factura es obligatoria.", nameof(invoiceId));
        if (customerId == Guid.Empty)
            throw new ArgumentException("El cliente es obligatorio.", nameof(customerId));
        if (originalAmount <= 0)
            throw new ArgumentException(
                "El monto original debe ser mayor a cero.",
                nameof(originalAmount)
            );

        var r = new SalesReceivable
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            CompanyId = companyId,
            InvoiceId = invoiceId,
            CustomerId = customerId,
            OriginalAmount = originalAmount,
            PaidAmount = 0,
            Status = "pending",
        };
        r.SetCreated(createdBy);
        return r;
    }

    /// <summary>
    /// IL-5A — saldo pendiente de un documento de un cliente al corte (Carga Inicial de CxC). Nunca
    /// reconstruye la venta ni los cobros históricos: el monto original ES el saldo pendiente y se
    /// genera una única cuota por ese saldo con su vencimiento.
    /// </summary>
    public static SalesReceivable CreateInitialBalance(
        Guid tenantId,
        Guid companyId,
        Guid branchId,
        Guid customerId,
        string documentNumber,
        DateOnly issueDate,
        DateOnly dueDate,
        decimal balance,
        Guid importBatchId,
        Guid createdBy
    )
    {
        if (branchId == Guid.Empty)
            throw new ArgumentException("La sucursal es obligatoria.", nameof(branchId));
        if (customerId == Guid.Empty)
            throw new ArgumentException("El cliente es obligatorio.", nameof(customerId));
        if (importBatchId == Guid.Empty)
            throw new ArgumentException("El lote de importación es obligatorio.", nameof(importBatchId));
        var number = documentNumber?.Trim() ?? string.Empty;
        if (number.Length == 0)
            throw new ArgumentException("El número de documento es obligatorio.", nameof(documentNumber));
        if (number.Length > DocumentNumberMaxLen)
            throw new ArgumentException(
                $"El número de documento no puede superar {DocumentNumberMaxLen} caracteres.",
                nameof(documentNumber)
            );
        var normalized = NormalizeDocumentNumber(number);
        if (normalized.Length == 0)
            throw new ArgumentException(
                "El número de documento debe contener letras o dígitos.",
                nameof(documentNumber)
            );
        if (dueDate < issueDate)
            throw new ArgumentException(
                "La fecha de vencimiento no puede ser anterior a la fecha de emisión.",
                nameof(dueDate)
            );
        if (balance <= 0)
            throw new ArgumentException("El saldo pendiente debe ser mayor a cero.", nameof(balance));
        if (!DecimalScale.Fits(balance, TaxAmount))
            throw new ArgumentException(
                $"El saldo pendiente admite como máximo {TaxAmount} decimales.",
                nameof(balance)
            );

        var r = new SalesReceivable
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            CompanyId = companyId,
            Origin = SalesReceivableOrigin.InitialBalance,
            InvoiceId = null,
            CustomerId = customerId,
            DocumentNumber = number,
            DocumentNumberNormalized = normalized,
            IssueDate = issueDate,
            BranchId = branchId,
            ImportBatchId = importBatchId,
            OriginalAmount = balance,
            PaidAmount = 0,
            Status = "pending",
        };
        r._installments.Add(SalesReceivableInstallment.Create(r.Id, tenantId, 1, dueDate, balance));
        r.SetCreated(createdBy);
        return r;
    }

    /// <summary>
    /// IL-5A — clave de comparación de números de documento para detectar duplicados
    /// (<see cref="DocumentNumberKey"/>, compartida con la CxP inicial).
    /// </summary>
    public static string NormalizeDocumentNumber(string? documentNumber) =>
        DocumentNumberKey.Normalize(documentNumber);

    public void GenerateInstallments(DateOnly baseDate, int creditTermDays, int installmentCount)
    {
        _installments.Clear();

        if (installmentCount <= 0)
            installmentCount = 1;
        var intervalDays =
            installmentCount > 1 ? creditTermDays / installmentCount : creditTermDays;

        var baseAmount = Math.Round(
            OriginalAmount / installmentCount,
            TaxAmount,
            MidpointRounding.AwayFromZero
        );
        var accumulated = 0m;

        for (var i = 1; i <= installmentCount; i++)
        {
            var isLast = i == installmentCount;
            var amount = isLast ? OriginalAmount - accumulated : baseAmount;
            var dueDate = baseDate.AddDays(intervalDays * i);

            _installments.Add(SalesReceivableInstallment.Create(Id, TenantId, i, dueDate, amount));

            accumulated += amount;
        }
    }

    /// <summary>
    /// ADR-033, Fase 4 — crea las cuotas de la CxC copiando exactamente número, fecha y monto del
    /// cronograma ya congelado del documento de origen (SalesInvoice.PaymentSchedules). A
    /// diferencia de <see cref="GenerateInstallments"/> (que recalcula desde PaymentTerm/
    /// CreditTermDays), este método NO recalcula nada — es la fuente preferida cuando el
    /// documento ya tiene cronograma persistido. GenerateInstallments queda como fallback
    /// defensivo únicamente para documentos legacy sin cronograma.
    /// </summary>
    public void CreateInstallmentsFromSchedule(IReadOnlyList<SalesPaymentSchedule> schedule)
    {
        _installments.Clear();
        foreach (var s in schedule.OrderBy(s => s.InstallmentNumber))
        {
            _installments.Add(
                SalesReceivableInstallment.Create(
                    Id,
                    TenantId,
                    s.InstallmentNumber,
                    s.DueDate,
                    s.Amount
                )
            );
        }
    }

    public void Cancel(Guid updatedBy)
    {
        // IL-5 decisión 10: la cancelación genérica acompaña a la anulación de una factura; un saldo
        // inicial no tiene factura y su corrección/reverso será un flujo específico.
        if (Origin == SalesReceivableOrigin.InitialBalance)
            throw new DomainRuleViolationException(
                "Un saldo inicial de cuentas por cobrar no se cancela con la anulación de facturas."
            );
        if (PaidAmount > 0)
            throw new DomainRuleViolationException(
                "No se puede cancelar una cuenta por cobrar con pagos registrados."
            );

        Status = "cancelled";
        _installments.Clear();
        SetUpdated(updatedBy);
    }

    /// <summary>
    /// Registra un cobro aplicado contra esta CxC (Fase 5.5.5.2) — invocado por el caso de uso de
    /// Application (fase futura) que coordina un <c>Payment</c> (dirección Collection) ya
    /// <c>Applied</c> contra una o más <c>SalesReceivable</c>. No levanta ningún evento propio:
    /// el hecho de negocio "cobro aplicado" ya lo publica <c>Payment.Apply()</c> — este método
    /// solo mantiene el saldo de la CxC consistente con lo que ese pago registró.
    /// </summary>
    /// <remarks>
    /// CXC-E2E-01 — el cobro también se acumula en las cuotas (mismo criterio que
    /// <c>AccountsPayable.RegisterPayment</c>/<c>RegisterPaymentToInstallment</c>): en la cuota
    /// elegida si se indica <paramref name="installmentId"/>, si no por FIFO de vencimiento.
    /// </remarks>
    public void RegisterCollection(decimal amount, Guid updatedBy, Guid? installmentId = null)
    {
        if (amount <= 0)
            throw new ArgumentException(
                "El monto del cobro debe ser mayor a cero.",
                nameof(amount)
            );
        if (Status == "cancelled")
            throw new DomainRuleViolationException(
                "No se puede registrar un cobro sobre una cuenta por cobrar cancelada."
            );
        if (amount > BalanceDue)
            throw new DomainRuleViolationException(
                "El monto del cobro excede el saldo pendiente de la cuenta por cobrar."
            );

        if (installmentId is { } id)
        {
            var installment =
                _installments.FirstOrDefault(i => i.Id == id)
                ?? throw new DomainRuleViolationException(
                    "La cuota indicada no pertenece a esta cuenta por cobrar."
                );
            if (amount > installment.OutstandingAmount)
                throw new DomainRuleViolationException(
                    "El monto del cobro excede el saldo pendiente de la cuota."
                );
            installment.RegisterCollection(amount);
        }
        else
        {
            var remaining = amount;
            foreach (var installment in _installments.OrderBy(i => i.InstallmentNumber))
            {
                if (remaining <= 0)
                    break;
                var applied = Math.Min(remaining, installment.OutstandingAmount);
                if (applied <= 0)
                    continue;
                installment.RegisterCollection(applied);
                remaining -= applied;
            }
        }

        PaidAmount += amount;
        SetUpdated(updatedBy);
    }

    /// <summary>
    /// Reversa un cobro previamente registrado (Fase 5.5.5.2) — invocado cuando el caso de uso de
    /// Application procesa un <c>Payment.Reverse()</c> ya ejecutado. Sin evento propio, mismo
    /// criterio que <see cref="RegisterCollection"/>.
    /// </summary>
    public void ReverseCollection(decimal amount, Guid updatedBy, Guid? installmentId = null)
    {
        if (amount <= 0)
            throw new ArgumentException(
                "El monto a reversar debe ser mayor a cero.",
                nameof(amount)
            );
        if (amount > PaidAmount)
            throw new DomainRuleViolationException(
                "El monto a reversar excede el monto cobrado registrado en la cuenta por cobrar."
            );

        // CXC-E2E-01 — libera primero la cuota del cobro y el resto desde la última cuota cobrada.
        var remaining = amount;
        if (installmentId is { } id && _installments.FirstOrDefault(i => i.Id == id) is { } chosen)
            remaining -= chosen.ReverseCollection(remaining);
        foreach (var installment in _installments.OrderByDescending(i => i.InstallmentNumber))
        {
            if (remaining <= 0)
                break;
            remaining -= installment.ReverseCollection(remaining);
        }

        PaidAmount -= amount;
        SetUpdated(updatedBy);
    }

    /// <summary>
    /// Aplica el crédito de una devolución de venta autorizada reduciendo el monto original de la
    /// CxC — nunca lo cobrado (<see cref="PaidAmount"/>) — y, sin recrear cuotas, el importe de las
    /// cuotas con saldo pendiente. Invocado por <c>SalesReturnRefundHandler</c> dentro de la
    /// transacción de la autorización y con la CxC bloqueada. Sin evento propio: el hecho de
    /// negocio lo publica <c>SalesReturn.Authorize()</c>.
    /// </summary>
    /// <remarks>
    /// El crédito se reparte proporcionalmente al saldo pendiente de cada cuota, en centavos
    /// (<see cref="FiscalPrecision.TaxAmount"/>): cada cuota recibe la parte truncada y los centavos
    /// restantes van, de uno en uno, a las cuotas con mayor fracción descartada (empate: menor
    /// número de cuota). Se conservan identificador, número, vencimiento y cobrado de cada cuota;
    /// una cuota que queda saldada se conserva aunque su importe llegue a cero. Si las cuotas no
    /// cuadran con la CxC (<see cref="EnsureInstallmentIntegrity"/>) se rechaza sin mutar nada.
    /// </remarks>
    public void ApplyReturnCredit(decimal amount, Guid updatedBy)
    {
        if (!DecimalScale.Fits(amount, TaxAmount))
            throw new ArgumentException(
                $"El monto del crédito admite como máximo {TaxAmount} decimales.",
                nameof(amount)
            );
        if (amount <= 0)
            throw new ArgumentException(
                "El monto del crédito debe ser mayor a cero.",
                nameof(amount)
            );
        if (Status == "cancelled")
            throw new DomainRuleViolationException(
                "No se puede aplicar un crédito de devolución sobre una cuenta por cobrar cancelada."
            );
        if (amount > BalanceDue)
            throw new DomainRuleViolationException(
                "El monto del crédito excede el saldo pendiente de la cuenta por cobrar."
            );
        EnsureInstallmentIntegrity();

        var reductions = DistributeReturnCredit(amount);
        foreach (var (installment, reduction) in reductions)
            installment.ReduceAmount(reduction);

        OriginalAmount -= amount;
        SetUpdated(updatedBy);
    }

    /// <summary>
    /// Invariantes de cuotas exigidas antes de ajustar la CxC: Σ importe = <see cref="OriginalAmount"/>,
    /// Σ cobrado = <see cref="PaidAmount"/>, Σ saldo = <see cref="BalanceDue"/> y ninguna cuota con
    /// importe o cobrado negativo ni cobrado superior a su importe. No repara datos inconsistentes.
    /// </summary>
    private void EnsureInstallmentIntegrity()
    {
        var consistent =
            _installments.Count > 0
            && _installments.All(i => i.PaidAmount >= 0 && i.Amount >= i.PaidAmount)
            && _installments.Sum(i => i.Amount) == OriginalAmount
            && _installments.Sum(i => i.PaidAmount) == PaidAmount
            && _installments.Sum(i => i.OutstandingAmount) == BalanceDue;
        if (!consistent)
            throw new DomainRuleViolationException(
                "Las cuotas de la cuenta por cobrar no cuadran con su monto original, cobrado o saldo: no admite aplicar el crédito de la devolución."
            );
    }

    private List<(SalesReceivableInstallment Installment, decimal Reduction)> DistributeReturnCredit(
        decimal amount
    )
    {
        var open = _installments
            .Where(i => i.OutstandingAmount > 0)
            .OrderBy(i => i.InstallmentNumber)
            .ToList();
        var totalOutstanding = open.Sum(i => i.OutstandingAmount);
        var unit = new decimal(1, 0, 0, false, (byte)TaxAmount); // un centavo a la escala oficial

        var shares = open.Select(i =>
            {
                var exact = amount * i.OutstandingAmount / totalOutstanding;
                var truncated = Math.Round(exact, TaxAmount, MidpointRounding.ToZero);
                return (Installment: i, Share: truncated, Remainder: exact - truncated);
            })
            .ToList();

        var pendingCents = (int)((amount - shares.Sum(s => s.Share)) / unit);
        var receivers = shares
            .Select((s, index) => (s.Remainder, s.Installment.InstallmentNumber, index))
            .OrderByDescending(x => x.Remainder)
            .ThenBy(x => x.InstallmentNumber)
            .Take(pendingCents)
            .Select(x => x.index)
            .ToHashSet();

        var result = shares
            .Select((s, index) =>
                (s.Installment, Reduction: receivers.Contains(index) ? s.Share + unit : s.Share)
            )
            .Where(x => x.Reduction > 0)
            .ToList();

        if (
            result.Sum(x => x.Reduction) != amount
            || result.Any(x => x.Reduction > x.Installment.OutstandingAmount)
        )
            throw new InvalidOperationException(
                "Invariante violada: el reparto del crédito de devolución no cuadra con las cuotas."
            );
        return result;
    }
}
