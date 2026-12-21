using ERP.Domain.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Purchases;
using ERP.Domain.Modules.Company.Enums;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.Events;
using ERP.Domain.Modules.Sales.Policies;
using ERP.Domain.Modules.Sales.ValueObjects;
using ERP.Domain.Modules.SriCatalogs.Constants;

namespace ERP.Domain.Modules.Sales.Entities;

public sealed class SalesInvoice : AuditableEntity, ITenantScopedEntity, ICompanyOperationalEntity
{
    public Guid CompanyId { get; private set; }

    /// <summary>
    /// Sucursal de origen de la operación (Branch Ownership) — asignada exclusivamente al crear
    /// el borrador desde <see cref="ICurrentBranch"/> del handler, nunca desde el cliente.
    /// Inmutable tras la creación: no existe setter público ni método ChangeBranch. Representa
    /// dónde ocurrió la operación históricamente, distinto del contexto de sesión activo del
    /// usuario (que puede cambiar después de creado el documento).
    /// </summary>
    public Guid BranchId { get; private set; }

    /// <summary>
    /// Caja operativa que originó la venta (ADR — Rediseño del módulo de Caja, Fase 4) —
    /// asignada exclusivamente al crear el borrador desde <c>ICurrentCashSession</c> del handler,
    /// nunca desde el cliente. Inmutable tras la creación: no existe setter público ni método
    /// ChangeCashSession. La autorización y el registro de movimientos de caja usan este valor
    /// directamente — ya no se busca la sesión abierta del usuario ad-hoc.
    /// </summary>
    public Guid CashSessionId { get; private set; }

    public const int InvoiceNumberMaxLen = 30;
    public const int DocTypeCodeMaxLen = 5;
    public const int NotesMaxLen = 500;
    public const int CurrencyCodeMaxLen = 3;
    public const int CancelReasonMaxLen = 500;
    public const int CustomerPreferredPriceListNameMaxLen = 150;

    // ── Documento ───────────────────────────────────────────────────
    // Default: SRI código "01" = Factura (fuente de verdad: tabla sri_doc_types)
    public string DocTypeCode { get; private set; } = SriDocumentTypeCodes.Invoice;
    public string InvoiceNumber { get; private set; } = null!;
    public DateOnly IssueDate { get; private set; }
    public Guid? EmissionPointId { get; private set; }
    public EmissionType EmissionType { get; private set; }

    // ── Método de pago SRI (fiscal — fuente de verdad: tabla sri_payment_methods) ──
    public string? SriPaymentMethodCode { get; private set; }

    /// <summary>
    /// SALES-RETURN-CUSTOMER-ADVANCE-01 (B04) — forma de pago SRI con que se declaró el importe
    /// cubierto con anticipos, congelada al confirmar desde la configuración de la empresa vigente en
    /// ese momento. Null sin anticipos aplicados (o en una factura física sin configuración).
    /// </summary>
    public string? AdvanceSriPaymentMethodCode { get; private set; }

    // ── Cliente (snapshot fiscal — SRI exige datos al momento de emisión) ──
    public Guid CustomerId { get; private set; }
    public CustomerSnapshot Customer { get; private set; } = null!;

    // ── SALES-PRICING-TRACEABILITY-SNAPSHOT-07B ─────────────────────
    /// <summary>
    /// Snapshot histórico de la lista de precios EXPLÍCITAMENTE asignada al cliente
    /// (<c>PriceListCustomer</c> activa y vigente) al momento de vender — resuelta vía
    /// <c>IPriceListSelectionResolver</c> (Pricing), nunca consultado directamente desde Sales.
    /// Representa SOLO la preferencia propia del cliente: si el cliente no tiene ninguna lista
    /// asignada, ambos campos quedan <c>null</c> — NUNCA se guarda aquí la lista default de la
    /// empresa como si fuera del cliente (eso es un fallback por línea, ver
    /// <see cref="SalesInvoiceDetail.SelectionSource"/>). Es informativo para la cabecera de la
    /// UI ("Lista preferente: X") — cada línea puede haber usado una lista distinta (o PVP) si el
    /// ítem no estaba asignado a esta. Solo se actualiza en Create/Update Draft; Authorize nunca
    /// lo toca (ver <see cref="SetPreferredPriceListSnapshot"/>, guardado por <c>EnsureDraft</c>).
    /// </summary>
    public Guid? CustomerPreferredPriceListId { get; private set; }

    /// <summary>Nombre visible de <see cref="CustomerPreferredPriceListId"/> — snapshot (sobrevive
    /// a que la lista cambie de nombre o se desactive después).</summary>
    public string? CustomerPreferredPriceListName { get; private set; }

    /// <summary>
    /// SALES-PRICING-TRACEABILITY-VERSION-07B1: distingue "sin lista/PVP real" de "trazabilidad
    /// de selección no capturada" (documentos anteriores a 07B). <c>null</c> = versión anterior,
    /// donde <see cref="CustomerPreferredPriceListId"/>/<see cref="SalesInvoiceDetail.SelectionSource"/>
    /// nulos NUNCA deben interpretarse como "sin lista"/"PVP" — simplemente no se capturaban.
    /// <c>1</c> = captura vigente (07B): esos mismos campos en <c>null</c> sí significan
    /// legítimamente "sin lista preferente"/"PVP". Se fija en Create/Update Draft, nunca en
    /// Authorize ni por backfill — un documento legado se queda en <c>null</c> para siempre.
    /// </summary>
    public int? PricingTraceabilityVersion { get; private set; }

    // ── Moneda ──────────────────────────────────────────────────────
    public string CurrencyCode { get; private set; } = "USD";
    public decimal ExchangeRate { get; private set; } = 1m;

    // ── Condición de pago (snapshot) ────────────────────────────────
    public PaymentTermSnapshot PaymentTerm { get; private set; } = null!;

    public DateOnly? DueDate { get; private set; }
    public string? Notes { get; private set; }

    /// <summary>
    /// ZH-PLATFORM-F5-B2 — correlación financiera de la integración que originó este borrador (null en toda venta
    /// ordinaria). Técnica e inmutable: se fija solo al crear el borrador dentro de una ejecución financiera validada y
    /// es única en la base de datos (una obligación nunca tiene dos borradores). Sin efecto fiscal ni contable.
    /// </summary>
    public Guid? FinancialCorrelationId { get; private set; }

    // ── Estado interno (ciclo de vida del documento) ────────────────
    public SalesInvoiceStatus Status { get; private set; } = SalesInvoiceStatus.Draft;

    // ── Totales snapshot (congelados al autorizar) ──────────────────
    public decimal? AuthorizedSubtotal { get; private set; }
    public decimal? AuthorizedTotalTax { get; private set; }
    public decimal? AuthorizedTotalDiscount { get; private set; }
    public decimal? AuthorizedGrandTotal { get; private set; }

    private readonly List<SalesInvoiceDetail> _lines = new();
    public IReadOnlyList<SalesInvoiceDetail> Lines => _lines.AsReadOnly();

    private readonly List<SalesInvoicePayment> _payments = new();
    public IReadOnlyList<SalesInvoicePayment> Payments => _payments.AsReadOnly();

    // ── Anticipos aplicados (B04) — componente de la liquidación independiente de los cobros ──
    private readonly List<SalesInvoiceAdvanceApplication> _advanceApplications = new();
    public IReadOnlyList<SalesInvoiceAdvanceApplication> AdvanceApplications =>
        _advanceApplications.AsReadOnly();

    /// <summary>Σ de anticipos aplicados: ni cobro real ni deuda comercial.</summary>
    public decimal AdvanceAppliedAmount => _advanceApplications.Sum(a => a.Amount);

    // ── Cronograma de cuotas (ADR-033, Fase 4) ──────────────────────
    private readonly List<SalesPaymentSchedule> _paymentSchedules = new();
    public IReadOnlyList<SalesPaymentSchedule> PaymentSchedules => _paymentSchedules.AsReadOnly();

    /// <summary>
    /// true cuando el cronograma fue personalizado explícitamente por el usuario
    /// (ReplacePaymentSchedule); false cuando fue generado automáticamente
    /// (GeneratePaymentSchedule). Se resetea a false al regenerar por cambio de condición de
    /// pago o de cliente (con default válido).
    /// </summary>
    public bool IsPaymentScheduleManual { get; private set; }

    // ── Calculated (NOT persisted) ──────────────────────────────────
    // ADR-053 — las líneas persisten sus importes exactos (única autoridad). Los totales monetarios
    // son la proyección declarada de esas líneas (FiscalDocument, SriTaxCalculator.DeclareDocument);
    // al autorizar se persisten en Authorized*. TotalTax = IVA + ICE; el IRBPNR se informa aparte
    // (TotalIrbpnr) y forma parte de GrandTotal — mismo significado que AuthorizedTotalTax persistido.
    public decimal Subtotal => AuthorizedSubtotal ?? FiscalDocument().GrossAmount;
    public decimal TotalDiscount => AuthorizedTotalDiscount ?? FiscalDocument().TotalDiscount;

    /// <summary>ADR-053 etapa 5 — total sin impuestos (Σ precio total sin impuestos declarado de las líneas).</summary>
    public decimal TotalWithoutTaxes => Subtotal - TotalDiscount;
    public decimal TotalIce => DeclaredTax(SriTaxCategoryCodes.Ice);
    public decimal TotalVat => DeclaredTax(SriTaxCategoryCodes.Vat);

    /// <summary>TAX-LINE-SSOT-ICE-IRBPNR-01 Fase 5E — IRBPNR declarado del documento (proyección de sus líneas exactas). Mismo criterio que <see cref="TotalIce"/>/<see cref="TotalVat"/>: siempre calculado en vivo, sin snapshot propio.</summary>
    public decimal TotalIrbpnr => DeclaredTax(SriTaxCategoryCodes.Irbpnr);
    public decimal TotalTax => AuthorizedTotalTax ?? (TotalIce + TotalVat);
    public decimal GrandTotal => AuthorizedGrandTotal ?? FiscalDocument().Total;

    /// <summary>
    /// ADR-053 — proyección declarada del documento (<see cref="SriTaxCalculator.DeclareDocument"/>)
    /// desde los importes exactos persistidos de sus líneas, numeradas por <c>SortOrder</c> (el mismo
    /// orden con que se calculan). Determinista: reproduce los importes autorizados.
    /// </summary>
    public FiscalDocumentResult FiscalDocument() =>
        SriTaxCalculator.DeclareDocument(
            OrderedLines().Select((line, index) => line.ExactFiscalLine(index + 1)).ToList()
        );

    /// <summary>Número de <paramref name="line"/> en <see cref="FiscalDocument"/>.</summary>
    public int FiscalLineNumber(SalesInvoiceDetail line)
    {
        var index = OrderedLines().FindIndex(l => ReferenceEquals(l, line));
        if (index < 0)
            throw new InvalidOperationException("Invariante violada: la línea no pertenece a la factura.");
        return index + 1;
    }

    /// <summary>
    /// ADR-053 §15 — saldo declarado de <paramref name="line"/> (cantidad e importes tal como se
    /// emitieron en la proyección del documento): punto de partida de sus devoluciones.
    /// </summary>
    public FiscalLineBalance DeclaredBalance(SalesInvoiceDetail line)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (line.RequiresCalculation)
            throw new InvalidOperationException(
                $"Invariante violada: la línea '{line.Description}' tiene importes sin calcular."
            );
        var number = FiscalLineNumber(line);
        return SriTaxCalculator.DeclaredBalance(
            FiscalDocument().Lines.Single(l => l.LineNumber == number),
            line.Quantity
        );
    }

    private List<SalesInvoiceDetail> OrderedLines() => _lines.OrderBy(l => l.SortOrder).ToList();

    private decimal DeclaredTax(string taxCode) =>
        FiscalDocument().TaxGroups.Where(g => g.TaxCode == taxCode).Sum(g => g.Amount);
    public int CreditTermDays => PaymentTerm.CreditTermDays;

    // ── Anulación ───────────────────────────────────────────────────
    public string? CancelReason { get; private set; }
    public DateTime? CancelledAt { get; private set; }
    public Guid? CancelledBy { get; private set; }

    private SalesInvoice() { }

    // ── Factory ─────────────────────────────────────────────────────
    public static SalesInvoice CreateDraft(
        Guid tenantId,
        Guid companyId,
        Guid branchId,
        Guid customerId,
        CustomerSnapshot customer,
        string invoiceNumber,
        DateOnly issueDate,
        Guid createdBy,
        PaymentTermSnapshot paymentTerm,
        Guid cashSessionId,
        // POS-EMISSION-TYPE-SNAPSHOT-01: obligatorio y explícito — snapshot inmutable del tipo del
        // EmissionPoint resuelto al crear la venta. Nunca se infiere Electronic por omisión.
        EmissionType emissionType,
        string docTypeCode = "01",
        Guid? emissionPointId = null,
        DateOnly? dueDate = null,
        string? notes = null,
        string currencyCode = "USD",
        decimal exchangeRate = 1m,
        string? sriPaymentMethodCode = null,
        // SALES-SETTLEMENT-CREDIT-01: permite a Application pre-generar el Id ANTES de construir
        // el agregado — necesario para resolver líneas/pagos (que requieren el InvoiceId como FK)
        // antes de conocer el saldo pendiente y, por lo tanto, el PaymentTermSnapshot definitivo.
        // Nulo (default) preserva el comportamiento previo: Id autogenerado internamente.
        Guid? id = null
    )
    {
        if (branchId == Guid.Empty)
            throw new ArgumentException("La sucursal es obligatoria.", nameof(branchId));
        if (customerId == Guid.Empty)
            throw new ArgumentException("El cliente es obligatorio.", nameof(customerId));
        if (string.IsNullOrWhiteSpace(invoiceNumber))
            throw new ArgumentException(
                "El número de factura es obligatorio.",
                nameof(invoiceNumber)
            );
        if (string.IsNullOrWhiteSpace(docTypeCode))
            throw new ArgumentException(
                "El tipo de comprobante es obligatorio.",
                nameof(docTypeCode)
            );
        if (exchangeRate <= 0)
            throw new ArgumentException(
                "El tipo de cambio debe ser mayor a cero.",
                nameof(exchangeRate)
            );
        if (cashSessionId == Guid.Empty)
            throw new ArgumentException("La caja abierta es obligatoria.", nameof(cashSessionId));
        if (!Enum.IsDefined(emissionType))
            throw new ArgumentException(
                "El tipo de emisión es obligatorio (Electrónica o Física).",
                nameof(emissionType)
            );

        var inv = new SalesInvoice
        {
            Id = id ?? Guid.NewGuid(),
            TenantId = tenantId,
            CompanyId = companyId,
            BranchId = branchId,
            CashSessionId = cashSessionId,
            DocTypeCode = docTypeCode.Trim(),
            InvoiceNumber = invoiceNumber.Trim(),
            IssueDate = issueDate,
            EmissionPointId = emissionPointId,
            EmissionType = emissionType,
            CustomerId = customerId,
            Customer = customer,
            CurrencyCode = currencyCode.Trim().ToUpperInvariant(),
            ExchangeRate = exchangeRate,
            PaymentTerm = paymentTerm,
            SriPaymentMethodCode = OptionalCode.Normalize(sriPaymentMethodCode),
            DueDate = dueDate,
            Notes = notes?.Trim(),
            Status = SalesInvoiceStatus.Draft,
        };
        inv.SetCreated(createdBy);
        return inv;
    }

    // ── Update Draft ────────────────────────────────────────────────
    public void UpdateDraft(
        Guid customerId,
        CustomerSnapshot customer,
        DateOnly issueDate,
        Guid updatedBy,
        DateOnly? dueDate = null,
        string? notes = null,
        string currencyCode = "USD",
        decimal exchangeRate = 1m
    )
    {
        EnsureDraft();
        if (customerId == Guid.Empty)
            throw new ArgumentException("El cliente es obligatorio.", nameof(customerId));
        if (exchangeRate <= 0)
            throw new ArgumentException(
                "El tipo de cambio debe ser mayor a cero.",
                nameof(exchangeRate)
            );

        // B04 — los anticipos seleccionados son del cliente anterior: un cambio de cliente los
        // descarta (el comando puede volver a seleccionar los del nuevo cliente).
        if (customerId != CustomerId)
            _advanceApplications.Clear();
        CustomerId = customerId;
        Customer = customer;
        IssueDate = issueDate;
        CurrencyCode = currencyCode.Trim().ToUpperInvariant();
        ExchangeRate = exchangeRate;
        DueDate = dueDate;
        Notes = notes?.Trim();
        SetUpdated(updatedBy);
    }

    // ── Lines ───────────────────────────────────────────────────────
    /// <summary>
    /// Reemplaza las líneas del borrador (con su configuración tributaria ya aplicada) y recalcula
    /// el documento completo (ADR-053).
    /// </summary>
    public void ReplaceLines(
        IEnumerable<SalesInvoiceDetail> lines,
        FiscalOperationalScale scale,
        Guid updatedBy
    )
    {
        EnsureDraft();
        _lines.Clear();
        short order = 1;
        foreach (var line in lines)
        {
            line.SetSortOrder(order++);
            _lines.Add(line);
        }
        CalculateFiscalAmounts(scale);
        SetUpdated(updatedBy);
    }

    /// <summary>
    /// ADR-053 — recalcula los importes del borrador después de actualizar la configuración
    /// tributaria de sus líneas (p. ej. tarifas del catálogo vigentes al emitir).
    /// </summary>
    public void RecalculateFiscalAmounts(FiscalOperationalScale scale)
    {
        EnsureDraft();
        CalculateFiscalAmounts(scale);
    }

    /// <summary>Único cálculo del documento: líneas en su orden (SortOrder) con el motor fiscal común.</summary>
    private void CalculateFiscalAmounts(FiscalOperationalScale scale) =>
        SalesInvoiceDetail.CalculateDocument(OrderedLines(), scale);

    /// <summary>
    /// SALES-PRICING-TRACEABILITY-VERSION-07B1: versión de captura vigente — ver
    /// <see cref="PricingTraceabilityVersion"/>. Único valor válido hoy; documentos creados antes
    /// de 07B se quedan en <c>null</c> para siempre (sin backfill).
    /// </summary>
    public const int CurrentPricingTraceabilityVersion = 1;

    // ── SALES-PRICING-TRACEABILITY-SNAPSHOT-07B ─────────────────────
    /// <summary>
    /// Congela la lista de precios explícita del cliente resuelta al momento de Create/Update
    /// Draft (ver <see cref="CustomerPreferredPriceListId"/>), junto con
    /// <see cref="PricingTraceabilityVersion"/>. Solo Draft — nunca se llama desde Authorize, así
    /// que ambos quedan fijos desde el momento en que se emite la factura.
    /// </summary>
    public void SetPreferredPriceListSnapshot(Guid? priceListId, string? priceListName)
    {
        EnsureDraft();
        CustomerPreferredPriceListId = priceListId;
        CustomerPreferredPriceListName = string.IsNullOrWhiteSpace(priceListName)
            ? null
            : priceListName.Trim();
        PricingTraceabilityVersion = CurrentPricingTraceabilityVersion;
    }

    public void ApplyGlobalDiscount(decimal pct, FiscalOperationalScale scale, Guid updatedBy)
    {
        EnsureDraft();
        if (pct is < 0 or > 100)
            throw new ArgumentException("El descuento debe estar entre 0 y 100.", nameof(pct));
        foreach (var line in _lines)
            line.SetDiscountPct(pct);
        CalculateFiscalAmounts(scale);
        SetUpdated(updatedBy);
    }

    // ── Payment Term Update ─────────────────────────────────────────
    public void UpdatePaymentTerm(PaymentTermSnapshot paymentTerm)
    {
        EnsureDraft();
        PaymentTerm = paymentTerm ?? throw new ArgumentNullException(nameof(paymentTerm));
    }

    /// <summary>A fully settled draft has no outstanding debt due date.</summary>
    public void ClearPaymentDueDate()
    {
        EnsureDraft();
        DueDate = null;
    }

    // ── SRI Payment Method sync (SALES-INVOICE-FINAL-SEMANTIC-INTEGRITY-01, Fase 6C) ─
    /// <summary>
    /// Sincroniza <see cref="SriPaymentMethodCode"/> de cabecera con el código real del único
    /// método de pago no-crédito usado en la venta — decidido en Application
    /// (<c>AuthorizeSalesInvoiceHandler</c>), que es quien conoce <c>PaymentMethod.SriPaymentMethodCode</c>
    /// (fuera del alcance del dominio de Sales). Solo permitido en Draft, para que quede congelado
    /// junto con el resto del snapshot de autorización en el mismo <c>Authorize()</c>. No-op si
    /// <paramref name="code"/> es null/blank — nunca borra un valor previo por ausencia de mapping.
    /// </summary>
    /// <summary>
    /// ZH-PLATFORM-F5-B2 — vincula el borrador recién creado con su correlación financiera. Solo una vez y solo en
    /// borrador; nunca se cambia ni se desvincula.
    /// </summary>
    public void LinkFinancialCorrelation(Guid correlationId)
    {
        if (correlationId == Guid.Empty || Status != SalesInvoiceStatus.Draft || FinancialCorrelationId is not null)
            throw new InvalidOperationException(
                "Invariante violada: la correlación financiera se fija una sola vez al crear el borrador."
            );
        FinancialCorrelationId = correlationId;
    }

    public void SyncSriPaymentMethodCode(string? code)
    {
        EnsureDraft();
        if (!string.IsNullOrWhiteSpace(code))
            SriPaymentMethodCode = OptionalCode.Normalize(code);
    }

    // ── Formas de cobro (N pagos por factura) ─────────────────────────
    public void ReplacePayments(IEnumerable<SalesInvoicePayment> payments, Guid updatedBy)
    {
        EnsureDraft();
        _payments.Clear();
        foreach (var p in payments)
            _payments.Add(p);
        SetUpdated(updatedBy);
    }

    // ── Anticipos aplicados (B04) ─────────────────────────────────────
    /// <summary>
    /// Reemplaza la selección de anticipos del borrador (vacía = sin anticipos). Solo estructura:
    /// importes positivos con la precisión monetaria y sin anticipos repetidos. Saldo, cliente,
    /// alcance y elegibilidad los decide Application; la confirmación los revalida bajo lock.
    /// </summary>
    public void ReplaceAdvanceApplications(
        IReadOnlyList<(Guid CustomerAdvanceId, decimal Amount)> applications,
        Guid updatedBy
    )
    {
        EnsureDraft();
        ArgumentNullException.ThrowIfNull(applications);
        if (applications.Select(a => a.CustomerAdvanceId).Distinct().Count() != applications.Count)
            throw new DomainRuleViolationException(
                "Un anticipo no puede seleccionarse más de una vez en la misma factura."
            );
        if (applications.Count > short.MaxValue)
            throw new DomainRuleViolationException("La factura admite como máximo 32767 anticipos.");

        var items = applications
            .Select(
                (a, index) =>
                    SalesInvoiceAdvanceApplication.Create(
                        Id,
                        TenantId,
                        CompanyId,
                        a.CustomerAdvanceId,
                        a.Amount,
                        (short)(index + 1)
                    )
            )
            .ToList();
        _advanceApplications.Clear();
        _advanceApplications.AddRange(items);
        SetUpdated(updatedBy);
    }

    // ── Cronograma de cuotas (ADR-033, Fase 4) ──────────────────────

    /// <summary>
    /// Genera automáticamente el cronograma desde PaymentTerm + GrandTotal + IssueDate vigentes.
    /// A diferencia de PurchaseInvoice.GeneratePaymentSchedule (single-shot, lanza si ya existe),
    /// esta SÍ permite regenerar: Ventas necesita recalcular el cronograma automático cada vez
    /// que cambian las líneas/total, el PaymentTerm o el cliente — mientras el cronograma no haya
    /// sido personalizado por el usuario (ver reglas en Application). Reemplaza cualquier
    /// cronograma previo y marca IsPaymentScheduleManual = false.
    /// </summary>
    /// <summary>
    /// <paramref name="amountOverride"/> (SALES-SETTLEMENT-CREDIT-01): monto a prorratear en
    /// cuotas — por defecto <see cref="GrandTotal"/> (comportamiento previo), pero Application
    /// pasa el saldo pendiente (GrandTotal menos pagos aplicados que no son método Crédito) cuando
    /// la venta tuvo un abono parcial: la CxC/cronograma se genera solo por lo que falta cobrar,
    /// nunca por el total del documento.
    /// </summary>
    public void GeneratePaymentSchedule(decimal? amountOverride = null)
    {
        EnsureDraft();

        var total = amountOverride ?? GrandTotal;

        if (total <= 0)
            throw new DomainRuleViolationException(
                "No se puede generar cronograma para una venta con total cero o negativo."
            );
        if (PaymentTerm.Installments < 1)
            throw new DomainRuleViolationException(
                "La condición de pago debe tener al menos 1 cuota."
            );

        var installmentAmount = Math.Round(
            total / PaymentTerm.Installments,
            FiscalPrecision.TaxAmount,
            MidpointRounding.AwayFromZero
        );
        decimal accumulated = 0;

        _paymentSchedules.Clear();
        for (var i = 1; i <= PaymentTerm.Installments; i++)
        {
            var dueDate = IssueDate.AddDays(PaymentTerm.DaysBetween * i);
            var amount = i == PaymentTerm.Installments ? total - accumulated : installmentAmount;

            _paymentSchedules.Add(SalesPaymentSchedule.Create(Id, TenantId, i, dueDate, amount));
            accumulated += amount;
        }

        IsPaymentScheduleManual = false;
    }

    /// <summary>
    /// SALES-SETTLEMENT-CREDIT-01 — vacía el cronograma (sin generar ninguno nuevo) cuando la
    /// venta queda saldada por completo (saldo pendiente ≤ tolerancia) tras una edición del
    /// borrador que antes tenía cuotas pendientes — no hay nada que cobrar después, así que no
    /// debe quedar un cronograma/CxC huérfano. Idempotente si ya estaba vacío.
    /// </summary>
    public void ClearPaymentSchedule()
    {
        EnsureDraft();
        _paymentSchedules.Clear();
        IsPaymentScheduleManual = false;
    }

    /// <summary>
    /// Reemplaza el cronograma con cuotas explícitas provistas por el usuario. Valida suma exacta
    /// contra GrandTotal, fechas >= IssueDate, números >= 1 y sin duplicados — mismas invariantes
    /// que PurchaseInvoice.ReplacePaymentSchedule. A diferencia de esa, ESTA SÍ llama EnsureDraft()
    /// (no se copia el hueco de Compras: Ventas nunca permite tocar el cronograma fuera de Draft).
    /// Marca IsPaymentScheduleManual = true.
    /// </summary>
    /// <summary>
    /// <paramref name="amountOverride"/> (SALES-SETTLEMENT-CREDIT-01): monto contra el que se
    /// valida la suma de cuotas — por defecto <see cref="GrandTotal"/> (comportamiento previo),
    /// pero Application pasa el saldo pendiente cuando el cronograma manual cubre solo el abono
    /// pendiente de una venta con pago parcial.
    /// </summary>
    public void ReplacePaymentSchedule(
        IReadOnlyList<(int Number, DateOnly DueDate, decimal Amount, string? Notes)> installments,
        decimal? amountOverride = null
    )
    {
        EnsureDraft();

        if (installments.Count == 0)
            throw new ArgumentException("Debe incluir al menos una cuota.", nameof(installments));

        var total = amountOverride ?? GrandTotal;
        if (total <= 0)
            throw new DomainRuleViolationException(
                "No se puede generar cronograma para una venta con total cero o negativo."
            );

        var numbers = new HashSet<int>();
        foreach (var inst in installments)
        {
            if (inst.Number < 1)
                throw new ArgumentException(
                    $"El número de cuota debe ser >= 1 (recibido: {inst.Number})."
                );
            if (inst.Amount <= 0)
                throw new ArgumentException(
                    $"Cuota #{inst.Number}: el monto debe ser mayor a cero."
                );
            if (inst.DueDate < IssueDate)
                throw new ArgumentException(
                    $"Cuota #{inst.Number}: la fecha de vencimiento no puede ser anterior a la fecha de emisión."
                );
            if (!numbers.Add(inst.Number))
                throw new ArgumentException($"Cuota #{inst.Number}: número de cuota duplicado.");
        }

        var sum = installments.Sum(i => i.Amount);
        if (sum != total)
            throw new DomainRuleViolationException(
                $"La suma de las cuotas ({sum:F2}) no coincide con el total de la venta ({total:F2})."
            );

        _paymentSchedules.Clear();
        foreach (var inst in installments.OrderBy(i => i.Number))
        {
            _paymentSchedules.Add(
                SalesPaymentSchedule.Create(
                    Id,
                    TenantId,
                    inst.Number,
                    inst.DueDate,
                    inst.Amount,
                    inst.Notes
                )
            );
        }

        IsPaymentScheduleManual = true;
    }

    // ── Authorize (final — immutable after this) ────────────────────
    /// <summary>
    /// SALES-CASH-REAL-MONEY-01 — <paramref name="cashApplied"/> es el dinero real cobrado (suma de
    /// pagos con método NO marcado <c>IsCreditAllowed</c>), ya calculado por
    /// <c>AuthorizeSalesInvoiceHandler</c> (mismo monto que alimenta <c>SalesSettlementPolicy</c>
    /// para la CxC) — se propaga tal cual al evento de dominio para que Caja registre el movimiento
    /// real, nunca <see cref="AuthorizedGrandTotal"/>. Null solo por compatibilidad de tests/otros
    /// callers que no lo necesiten; el handler de producción siempre lo pasa.
    /// </summary>
    /// <param name="updatedBy"></param>
    /// <param name="cashApplied"></param>
    /// <param name="collectionDestinations"></param>
    /// <param name="physicalCashApplied"></param>
    public void Authorize(
        Guid updatedBy,
        decimal? cashApplied = null,
        IReadOnlyList<SalesInvoiceCollectionDestination>? collectionDestinations = null,
        // CASH-SESSION-PHYSICAL-CASH-SSOT-01: subconjunto de cashApplied cobrado con un método
        // PaymentMethod.AffectsPhysicalCash = true — ver SalesInvoiceAuthorizedEvent.PhysicalCashApplied.
        decimal? physicalCashApplied = null,
        // B04: forma de pago SRI del importe cubierto con anticipos (configuración de la empresa
        // vigente al confirmar). Solo con anticipos aplicados; se congela en la factura.
        string? advanceSriPaymentMethodCode = null
    )
    {
        EnsureDraft();
        if (_lines.Count == 0)
            throw new DomainRuleViolationException(
                "No puedes emitir esta factura porque no tiene productos ni servicios agregados. Agrega al menos una línea antes de emitir."
            );
        if (_payments.Count == 0 && _advanceApplications.Count == 0)
            throw new DomainRuleViolationException(
                "No puedes emitir esta factura porque todavía no has registrado una forma de pago. Ve a la sección 'Formas de pago' y agrega al menos un método (efectivo, tarjeta, transferencia o crédito) antes de emitir."
            );

        foreach (var line in _lines)
        {
            if (line.Quantity <= 0)
                throw new DomainRuleViolationException(
                    $"Línea '{line.Description}': cantidad debe ser mayor a cero."
                );
            if (string.IsNullOrWhiteSpace(line.VatCode))
                throw new DomainRuleViolationException(
                    $"El producto '{line.Description}' no tiene un código de IVA configurado. Ve al maestro de productos y asigna una tarifa de IVA antes de venderlo."
                );
        }

        // ADR-053: los importes emitidos son exactamente los del último cálculo del documento.
        if (_lines.Any(l => l.RequiresCalculation))
            throw new InvalidOperationException(
                "Invariante violada: la factura tiene líneas con configuración tributaria o descuento sin recalcular."
            );

        // ADR-053 — totales autorizados = proyección declarada de las líneas exactas: Subtotal bruto,
        // Subtotal − Descuento = Σ bases declaradas, TotalTax = IVA + ICE y GrandTotal = base +
        // impuestos declarados (IRBPNR incluido). Se valida todo ANTES de congelar o fijar nada: una
        // autorización rechazada no deja la factura parcialmente modificada.
        var declared = FiscalDocument();
        if (declared.Total <= 0)
            throw new DomainRuleViolationException(
                "No puedes emitir esta factura porque su total es $0 o negativo. Revisa las cantidades, precios y descuentos de las líneas antes de emitir."
            );

        // ADR-053 §20 — cuadre exacto: cobros aplicados + crédito = total declarado. Una diferencia
        // admitida dejaba CxC contable sin cuenta por cobrar (pago menor) o un asiento descuadrado
        // (pago mayor); por eso no existe tolerancia financiera. El vuelto del efectivo recibido
        // (TenderedAmount/ChangeAmount) no forma parte de lo aplicado.
        // B04: total = cobros (reales y crédito) + anticipos aplicados.
        var paymentSum = _payments.Sum(p => p.Amount);
        var advanceApplied = AdvanceAppliedAmount;
        if (paymentSum + advanceApplied != declared.Total)
            throw new DomainRuleViolationException(
                advanceApplied > 0m
                    ? $"El total de los pagos ingresados (${paymentSum:F2}) más los anticipos aplicados (${advanceApplied:F2}) no coincide con el total de la factura (${declared.Total:F2}). "
                        + "Ajusta los montos en 'Formas de pago' o los anticipos aplicados hasta que coincidan con el total."
                    : $"El total de los pagos ingresados (${paymentSum:F2}) no coincide con el total de la factura (${declared.Total:F2}). "
                        + "Ajusta los montos en 'Formas de pago' hasta que coincidan con el total, o agrega el valor faltante."
            );
        var advanceCode = OptionalCode.Normalize(advanceSriPaymentMethodCode);
        if (advanceApplied == 0m && advanceCode is not null)
            throw new InvalidOperationException(
                "Invariante violada: una factura sin anticipos no declara forma de pago SRI de anticipos."
            );

        foreach (var line in _lines)
            line.Freeze();

        AuthorizedSubtotal = declared.GrossAmount;
        AuthorizedTotalDiscount = declared.TotalDiscount;
        AuthorizedTotalTax = declared
            .TaxGroups.Where(g => g.TaxCode is SriTaxCategoryCodes.Vat or SriTaxCategoryCodes.Ice)
            .Sum(g => g.Amount);
        AuthorizedGrandTotal = declared.Total;
        AdvanceSriPaymentMethodCode = advanceCode;

        Status = SalesInvoiceStatus.Authorized;
        SetUpdated(updatedBy);

        RaiseDomainEvent(
            new SalesInvoiceAuthorizedEvent(
                Id,
                InvoiceNumber,
                AuthorizedGrandTotal!.Value,
                updatedBy,
                CashSessionId,
                TenantId,
                CompanyId,
                IssueDate,
                Subtotal,
                TotalVat,
                TotalIce,
                TotalDiscount,
                TotalIrbpnr,
                cashApplied,
                collectionDestinations,
                physicalCashApplied,
                advanceApplied
            )
        );
    }

    public const string PendingNumberPlaceholder = "PENDING";
    private const string DraftNumberPrefix = "DRAFT-";

    // ── Set InvoiceNumber (one-time assignment — irreversible) ──────
    public void SetInvoiceNumber(string invoiceNumber)
    {
        if (
            !string.IsNullOrWhiteSpace(InvoiceNumber)
            && InvoiceNumber != PendingNumberPlaceholder
            && !InvoiceNumber.StartsWith(DraftNumberPrefix, StringComparison.Ordinal)
        )
            throw new DomainRuleViolationException(
                "El número de factura ya fue asignado y no puede modificarse."
            );
        if (string.IsNullOrWhiteSpace(invoiceNumber))
            throw new ArgumentException(
                "El número de factura es obligatorio.",
                nameof(invoiceNumber)
            );
        InvoiceNumber = invoiceNumber.Trim();
    }

    // ── Cancel ──────────────────────────────────────────────────────
    public void Cancel(string reason, Guid cancelledBy)
    {
        if (Status != SalesInvoiceStatus.Authorized)
            throw new DomainRuleViolationException("Solo se pueden anular facturas autorizadas.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("El motivo de anulación es obligatorio.", nameof(reason));

        Status = SalesInvoiceStatus.Cancelled;
        CancelReason = reason.Trim();
        CancelledAt = DateTime.UtcNow;
        CancelledBy = cancelledBy;
        SetUpdated(cancelledBy);

        // SALES-CASH-VS-RECEIVABLE-POSTING-SPLIT-AND-CANCEL-REVERSAL-01 Lote 3 — antes, Cancel()
        // no levantaba ningún domain event: la anulación de una venta nunca reversaba los asientos
        // contables ya generados (Sales/InvoiceIssued/Sales/CostOfGoodsSold). Mismo criterio que
        // PurchaseInvoiceCancelledEvent (Compras).
        RaiseDomainEvent(
            new SalesInvoiceCancelledEvent(
                TenantId,
                Id,
                CustomerId,
                InvoiceNumber,
                GrandTotal,
                CancelReason,
                CompanyId
            )
        );
    }

    // ── Guards ──────────────────────────────────────────────────────
    private void EnsureDraft()
    {
        if (Status != SalesInvoiceStatus.Draft)
            throw new DomainRuleViolationException(
                "Esta factura ya no está en borrador (fue autorizada o anulada), por lo que no se puede modificar. "
                    + "Si necesitas corregir algo, contacta a administración o registra una factura nueva."
            );
    }
}
