using ERP.Application.Modules.Company.PhysicalEmission;
using ERP.Application.Common;
using ERP.Application.Common.Services;
using ERP.Application.Modules.Sales.DTOs;
using ERP.Application.Modules.Sales.Services;
using ERP.Domain.Configuration.Interfaces;
using ERP.Domain.MasterData.Interfaces;
using ERP.Domain.Modules.Company.Enums;
using ERP.Domain.Modules.Company.Interfaces;
using ERP.Domain.Modules.Finance.Interfaces;
using ERP.Domain.Modules.Inventory.Enums;
using ERP.Domain.Modules.Inventory.Interfaces;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.Events;
using ERP.Domain.Modules.Sales.Interfaces;
using ERP.Domain.Modules.Sales.Policies;
using MediatR;
using Microsoft.Extensions.Logging;

namespace ERP.Application.Modules.Sales.UseCases;

/// <summary>
/// El cliente nunca envía EmissionPointId (ADR — Rediseño del módulo de Caja, Fase 4): la
/// autorización siempre usa el EmissionPointId ya fijado en la factura al crear el borrador
/// (resuelto entonces desde ICurrentCashSession) — nunca un override manual.
/// </summary>
public sealed record AuthorizeSalesInvoiceCommand(Guid InvoiceId)
    : IRequest<Result<SalesInvoiceDto>>,
        IBranchScopedRequest;

public sealed class AuthorizeSalesInvoiceHandler
    : IRequestHandler<AuthorizeSalesInvoiceCommand, Result<SalesInvoiceDto>>
{
    // SRI reporta la tolerancia como "129600 minutos" en el mensaje de rechazo [65]
    // FECHA EMISIÓN EXTEMPORANEA (129600 / 60 / 24 = 90 días). Validado con evidencia real
    // (rechazos capturados en electronic_document_sri_message) antes de esta corrección.
    private const int SriIssueDateToleranceDays = 90;

    private readonly ISalesInvoiceRepository _repo;
    private readonly ISalesReceivableRepository _rxRepo;
    private readonly IStockRepository _stockRepo;
    private readonly IWarehouseRepository _warehouseRepo;
    private readonly ISalesAuthorizationRetryReader? _retryReader;
    private readonly IUnitOfWork _uow;
    private readonly SalesInvoiceCustomerAdvanceHandler _advanceSettlement;
    private readonly IPaymentTermRepository _ptRepo;
    private readonly ISriTaxResolver _tax;
    private readonly IDocumentSequenceRepository _seqRepo;
    private readonly IEmissionPointRepository _epRepo;
    private readonly IEstablishmentRepository _estRepo;
    private readonly ERP.Domain.Modules.ElectronicDocuments.Interfaces.IElectronicDocumentRepository _edocRepo;
    private readonly ISalesInvoiceEmissionStrategyResolver _emissionStrategyResolver;
    private readonly ERP.Application.Common.Services.ICompanyClock _companyClock;
    private readonly IBusinessPartnerRepository _bpRepo;
    private readonly ISalesFiscalPolicyResolver _fiscalPolicyResolver;
    private readonly IPaymentMethodRepository _paymentMethodRepo;
    private readonly ICompanyBankAccountRepository _bankAccountRepo;
    private readonly ERP.Domain.Modules.Caja.Interfaces.ICashSessionRepository _cashSessionRepo;
    private readonly ERP.Domain.Modules.Caja.Interfaces.ICashRegisterRepository _cashRegisterRepo;
    private readonly ILogger<AuthorizeSalesInvoiceHandler> _logger;
    private readonly ICurrentTenant _t;
    private readonly ICurrentCompany _c;
    private readonly ICurrentBranch _b;
    private readonly ICurrentUser _u;
    private readonly IOperationalPreferencesResolver _preferences;
    private readonly ERP.Domain.Modules.Items.Interfaces.IItemRepository _itemRepo;
    private readonly ERP.Application.Modules.Companies.ICompanyPrecisionPolicyProvider _precisionPolicyProvider;

    public AuthorizeSalesInvoiceHandler(
        ISalesInvoiceRepository repo,
        ISalesReceivableRepository rxRepo,
        IStockRepository stockRepo,
        IPaymentTermRepository ptRepo,
        ISriTaxResolver tax,
        IDocumentSequenceRepository seqRepo,
        IEmissionPointRepository epRepo,
        IEstablishmentRepository estRepo,
        ERP.Domain.Modules.ElectronicDocuments.Interfaces.IElectronicDocumentRepository edocRepo,
        ISalesInvoiceEmissionStrategyResolver emissionStrategyResolver,
        ERP.Application.Common.Services.ICompanyClock companyClock,
        IBusinessPartnerRepository bpRepo,
        ISalesFiscalPolicyResolver fiscalPolicyResolver,
        IPaymentMethodRepository paymentMethodRepo,
        ICompanyBankAccountRepository bankAccountRepo,
        ERP.Domain.Modules.Caja.Interfaces.ICashSessionRepository cashSessionRepo,
        ERP.Domain.Modules.Caja.Interfaces.ICashRegisterRepository cashRegisterRepo,
        ILogger<AuthorizeSalesInvoiceHandler> logger,
        ICurrentTenant t,
        ICurrentCompany c,
        ICurrentBranch b,
        ICurrentUser u,
        IOperationalPreferencesResolver preferences,
        ERP.Application.Modules.Companies.ICompanyPrecisionPolicyProvider precisionPolicyProvider,
        ERP.Domain.Modules.Items.Interfaces.IItemRepository itemRepo,
        IWarehouseRepository warehouseRepo,
        IUnitOfWork uow,
        SalesInvoiceCustomerAdvanceHandler advanceSettlement,
        ISalesAuthorizationRetryReader? retryReader = null
    )
    {
        _repo = repo;
        _rxRepo = rxRepo;
        _stockRepo = stockRepo;
        _ptRepo = ptRepo;
        _tax = tax;
        _seqRepo = seqRepo;
        _epRepo = epRepo;
        _estRepo = estRepo;
        _edocRepo = edocRepo;
        _emissionStrategyResolver = emissionStrategyResolver;
        _companyClock = companyClock;
        _bpRepo = bpRepo;
        _fiscalPolicyResolver = fiscalPolicyResolver;
        _paymentMethodRepo = paymentMethodRepo;
        _bankAccountRepo = bankAccountRepo;
        _cashSessionRepo = cashSessionRepo;
        _cashRegisterRepo = cashRegisterRepo;
        _logger = logger;
        _t = t;
        _c = c;
        _b = b;
        _u = u;
        _preferences = preferences;
        _itemRepo = itemRepo;
        _warehouseRepo = warehouseRepo;
        _retryReader = retryReader;
        _uow = uow;
        _advanceSettlement = advanceSettlement;
        _precisionPolicyProvider = precisionPolicyProvider;
    }

    public async Task<Result<SalesInvoiceDto>> Handle(
        AuthorizeSalesInvoiceCommand cmd,
        CancellationToken ct
    )
    {
        try
        {
            var result = await AuthorizeAsync(cmd, ct);
            // A concurrent winner can commit between reading Draft and a precheck (e.g.
            // availability). A rejected attempt is successful only if this same invoice committed.
            return !result.IsSuccess
                ? await ReadCommittedAuthorizationAsync(cmd, ct) ?? result
                : result;
        }
        catch (Exception ex) when (_retryReader is not null
            && (_retryReader.IsConflict(ex) || ex is ERP.Domain.Exceptions.DomainRuleViolationException))
        {
            // The failed unit of work may still contain an Authorized aggregate and staged
            // effects. Only committed state read through a fresh context can prove success.
            var committed = await ReadCommittedAuthorizationAsync(cmd, ct);
            if (committed is not null)
                return committed;
            throw;
        }
    }

    private async Task<Result<SalesInvoiceDto>?> ReadCommittedAuthorizationAsync(
        AuthorizeSalesInvoiceCommand cmd, CancellationToken ct)
    {
        if (_retryReader is null)
            return null;
        var committed = await _retryReader.ReadAuthorizedAsync(
            _t.TenantId, _c.CompanyId, _b.BranchId, cmd.InvoiceId, ct);
        return committed is null ? null : Result<SalesInvoiceDto>.Success(
            SalesMapper.ToDto(committed.Invoice, committed.ElectronicDocument));
    }

    private async Task<Result<SalesInvoiceDto>> AuthorizeAsync(
        AuthorizeSalesInvoiceCommand cmd,
        CancellationToken ct
    )
    {
        var tid = _t.TenantId;
        var cid = _c.CompanyId;
        var uid = _u.UserId;

        var inv = await _repo.GetByIdAsync(tid, cmd.InvoiceId, ct);
        if (inv is null || inv.TenantId != tid || inv.CompanyId != cid || cid == Guid.Empty
            || inv.BranchId != _b.BranchId || _b.BranchId == Guid.Empty)
            return Result<SalesInvoiceDto>.NotFound("Factura no encontrada.");

        if (inv.Status == SalesInvoiceStatus.Authorized)
        {
            var existingDocument = await _edocRepo.GetBySourceAsync(tid, "Sales", inv.Id, ct);
            return Result<SalesInvoiceDto>.Success(SalesMapper.ToDto(inv, existingDocument));
        }

        // Authorized ya retornó arriba (idempotente); el único otro estado no-Draft es Cancelled.
        // API-DOC-F-18: el mensaje debe describir el estado real, no «ya fue autorizada».
        if (inv.Status != Domain.Modules.Sales.Enums.SalesInvoiceStatus.Draft)
            return NotDraft(inv);

        // SALES-RETURN-CUSTOMER-ADVANCE-01 (B04) — una única transacción explícita para toda la
        // confirmación: factura, consumo de anticipos, cobros, CxC, Kardex, secuencial, auditoría y
        // obligaciones contables. StockRepository y la captura del secuencial participan de esta
        // transacción ambiente (no abren ni confirman la suya). Orden de locks: factura → anticipos
        // (Id ascendente) → devoluciones de origen → secuencial → inventario → contabilidad. Se
        // confirma ANTES de cualquier comunicación externa con el SRI; un fallo operativo revierte
        // todos los efectos (Handle conserva la lectura del estado confirmado en contexto aparte).
        // La lectura previa (sin lock) no se reutiliza: la factura y sus colecciones se cargan de nuevo
        // bajo el lock, sin restos rastreados de un estado que otra confirmación pudo cambiar.
        _uow.ClearChangeTracker();
        await _uow.BeginTransactionAsync(ct);
        Confirmation confirmation;
        try
        {
            confirmation = await ConfirmAsync(cmd, ct);
            if (confirmation.Rejection is not null)
            {
                await _uow.RollbackAsync(ct);
                return confirmation.Rejection;
            }
            await _uow.CommitAsync(ct);
        }
        catch
        {
            await _uow.RollbackAsync(ct);
            throw;
        }

        var authorizedInvoice = confirmation.Invoice!;
        _logger.LogInformation(
            "Sales invoice {InvoiceNumber} ({InvoiceId}) authorized successfully",
            authorizedInvoice.InvoiceNumber,
            authorizedInvoice.Id
        );

        // Fase 10 (integración final): dispara el flujo posterior a la autorización SOLO después
        // de que la transacción de Ventas ya fue confirmada (commit explícito arriba). Deliberadamente
        // NO se dispara desde SalesInvoiceAuthorizedEvent (domain event, ver ErpDbContext.SaveChangesAsync):
        // ese evento se despacha de forma síncrona ANTES del commit de la transacción de Ventas, y la
        // estrategia electrónica hace E/S externa real (SOAP al SRI, con hasta ~30s de espera en
        // la consulta de autorización) — ejecutarlo ahí mantendría abierta la transacción/los
        // locks de la factura durante toda esa espera, acoplando la autorización comercial a la
        // disponibilidad del SRI. Disparar aquí, después del commit, evita ese riesgo sin
        // necesidad de Hangfire/BackgroundService/Task.Run.
        //
        // Único punto de disparo del flujo posterior a la autorización para Ventas — condiciones
        // exigidas: factura autorizada internamente y con secuencial definitivo (la estrategia solo
        // tiene valor cuando hubo EmissionPointId y se capturó secuencial SRI). Este handler
        // únicamente delega en la estrategia ya resuelta desde el snapshot inv.EmissionType — nunca
        // vuelve a decidir aquí si algo es electrónico o físico. electronicIssueError viaja
        // únicamente en la respuesta de ESTA request — informativo para el usuario que autorizó,
        // nunca reinterpretado como fallo del comando (la autorización comercial ya está
        // confirmada e irreversible en este punto). Un reintento electrónico nunca vuelve a
        // consumir anticipos: el consumo ocurrió y se confirmó una sola vez, aquí arriba.
        string? electronicIssueError = null;
        if (confirmation.EmissionStrategy is { } emissionStrategy)
        {
            electronicIssueError = await emissionStrategy.ExecuteAsync(
                new SalesInvoiceEmissionContext(tid, cid, uid, authorizedInvoice),
                ct
            );
        }

        var edoc = await _edocRepo.GetBySourceAsync(tid, "Sales", authorizedInvoice.Id, ct);
        return Result<SalesInvoiceDto>.Success(
            SalesMapper.ToDto(authorizedInvoice, edoc, electronicIssueError)
        );
    }

    private static Result<SalesInvoiceDto> NotDraft(Domain.Modules.Sales.Entities.SalesInvoice inv) =>
        Result<SalesInvoiceDto>.ValidationFailure(
            inv.Status == SalesInvoiceStatus.Cancelled
                ? "Esta factura está anulada y no puede autorizarse."
                : "Solo se pueden autorizar facturas en borrador."
        );

    /// <summary>Resultado de la parte transaccional: rechazo (sin efectos) o factura confirmada.</summary>
    private sealed record Confirmation(
        Result<SalesInvoiceDto>? Rejection,
        Domain.Modules.Sales.Entities.SalesInvoice? Invoice = null,
        ISalesInvoiceEmissionStrategy? EmissionStrategy = null
    )
    {
        public static Confirmation Reject(Result<SalesInvoiceDto> rejection) => new(rejection);

        // Las validaciones previas a cualquier efecto devuelven su Result tal cual: se traducen a
        // un rechazo que el llamador revierte sin efectos.
        public static implicit operator Confirmation(Result<SalesInvoiceDto> rejection) =>
            new(rejection);
    }

    private async Task<Confirmation> ConfirmAsync(
        AuthorizeSalesInvoiceCommand cmd,
        CancellationToken ct
    )
    {
        var tid = _t.TenantId;
        var cid = _c.CompanyId;
        var uid = _u.UserId;

        // 1. Factura destino bloqueada (FOR UPDATE, el mismo lock que toman la anulación y las
        // devoluciones) y revalidada bajo el lock: una confirmación concurrente espera y ve el
        // estado ya confirmado.
        var inv = await _repo.GetByIdForUpdateAsync(tid, cmd.InvoiceId, ct);
        if (inv is null || inv.TenantId != tid || inv.CompanyId != cid
            || inv.BranchId != _b.BranchId)
            return Confirmation.Reject(Result<SalesInvoiceDto>.NotFound("Factura no encontrada."));
        if (inv.Status == SalesInvoiceStatus.Authorized)
        {
            var existingDocument = await _edocRepo.GetBySourceAsync(tid, "Sales", inv.Id, ct);
            return Confirmation.Reject(
                Result<SalesInvoiceDto>.Success(SalesMapper.ToDto(inv, existingDocument))
            );
        }
        if (inv.Status != SalesInvoiceStatus.Draft)
            return Confirmation.Reject(NotDraft(inv));

        if (!await SalesWarehouseGuard.AreValidAsync(inv.Lines.Select(l => l.WarehouseId),
                tid, cid, inv.BranchId, _warehouseRepo, ct))
            return Result<SalesInvoiceDto>.ValidationFailure(SalesWarehouseGuard.Error);

        // ── Validar que la condición de pago del borrador siga activa (ADR-033, Fase 2 P1) ──
        // El snapshot congelado en el borrador (inv.PaymentTerm) no refleja cambios posteriores
        // en el catálogo — si la condición fue desactivada después de crear el borrador, no debe
        // confirmarse silenciosamente. El usuario debe editar el borrador con una condición activa.
        var pt = await _ptRepo.GetByIdAsync(tid, inv.PaymentTerm.Id, ct);
        if (pt is null || !pt.IsActive)
            return Result<SalesInvoiceDto>.ValidationFailure(
                "La condición de pago de este documento fue desactivada. Edite el borrador y "
                    + "seleccione una condición de pago activa antes de confirmar."
            );

        // ── Validar fecha de emisión contra la fecha empresarial (Ecuador) ──
        // Corrige SRI [65] FECHA EMISIÓN EXTEMPORÁNEA: debe ejecutarse ANTES de capturar
        // secuencial y generar el XML — evita consumir un número de factura y enviar al SRI
        // un comprobante que será rechazado. Usa ICompanyClock (zona horaria de la empresa),
        // nunca DateTime.UtcNow.Date, para no repetir el desfase que causó el bug original.
        var companyToday = await _companyClock.TodayAsync(cid, tid, ct);
        if (inv.IssueDate > companyToday)
            return Result<SalesInvoiceDto>.ValidationFailure(
                $"La fecha de emisión ({inv.IssueDate:dd/MM/yyyy}) no puede ser posterior a la fecha actual ({companyToday:dd/MM/yyyy})."
            );
        if (inv.IssueDate < companyToday.AddDays(-SriIssueDateToleranceDays))
            return Result<SalesInvoiceDto>.ValidationFailure(
                $"No puedes emitir esta factura porque la fecha de emisión ({inv.IssueDate:dd/MM/yyyy}) es demasiado antigua "
                    + $"(supera el máximo de {SriIssueDateToleranceDays} días permitido). Corrige la fecha de emisión o contacta a "
                    + "soporte si necesitas registrar una venta retroactiva."
            );

        // ── Configuración tributaria vigente y cálculo del documento (ADR-053) ───────────
        // Las tarifas y nombres se resuelven del catálogo oficial con el resolutor único (el mismo
        // del borrador) y el documento completo se recalcula con el motor fiscal común: los importes
        // autorizados son exactamente los que produce SriTaxCalculator.CalculateDocument.
        var precision = await _precisionPolicyProvider.GetEffectiveAsync(ct);
        foreach (var line in inv.Lines)
        {
            var taxError = await SalesLineTaxResolver.ResolveTaxesAsync(
                line,
                _tax,
                line.IrbpnrCode,
                ct
            );
            if (taxError is not null)
                return Result<SalesInvoiceDto>.ValidationFailure(taxError);
        }
        inv.RecalculateFiscalAmounts(SalesFiscalScale.From(precision));

        // ── Modalidad de pago real (BUGFIX-SALES-CREDIT-PAYMENT-CONSISTENCY-01) ─────
        // Único punto de estas dos señales — nunca recalculadas por separado en otra validación.
        // isCredit (alias de IsCreditByTerm) se conserva con este nombre porque el bloque de
        // generación de CxC más abajo lo reutiliza — esa condición de negocio (cuándo se genera
        // CxC) no cambia con este fix.
        var isCredit = inv.CreditTermDays > 0 || inv.PaymentTerm.Installments > 1;

        // SALES-SETTLEMENT-CREDIT-01: además de la señal booleana "hay algún pago con método
        // Crédito" (isCreditByPaymentMethod, ya existente), se necesita el MONTO real cubierto en
        // efectivo — Authorize() exige que la suma de pagos calce exactamente con el total
        // (invariante FROZEN sin tocar), así que "lo que no es efectivo" es, por construcción,
        // exactamente el monto que quedó pendiente de cobrar (p. ej. abono parcial en efectivo +
        // el resto registrado con método Crédito como marcador de saldo pendiente). La CxC se
        // genera por ese saldo, nunca por el total del documento.
        var isCreditByPaymentMethod = false;
        var cashApplied = 0m;
        // CASH-SESSION-PHYSICAL-CASH-SSOT-01 — subconjunto de cashApplied que además mueve efectivo
        // físico de caja (PaymentMethod.AffectsPhysicalCash = true, hoy solo Efectivo). Distinto de
        // cashApplied: Transferencia/Tarjeta/Cheque son dinero real (suman a cashApplied) pero
        // nunca entran/salen del cajón físico (no deben sumar aquí). Único punto de este cálculo —
        // Caja (SalesInvoiceAuthorizedHandler) lo consume tal cual, nunca vuelve a filtrar por
        // método de pago.
        var physicalCashApplied = 0m;
        // SALES-INVOICE-FINAL-SEMANTIC-INTEGRITY-01 (Fase 6C) — cachea los PaymentMethod ya
        // resueltos en este mismo recorrido (antes solo se usaban para cashApplied/isCredit) para
        // reutilizarlos más abajo al sincronizar SriPaymentMethodCode de cabecera, sin repetir la
        // consulta.
        var resolvedPaymentMethods =
            new Dictionary<Guid, Domain.Modules.Sales.Entities.PaymentMethod>();
        foreach (var payment in inv.Payments)
        {
            var method = await _paymentMethodRepo.GetByIdAsync(tid, payment.PaymentMethodId, ct);
            if (method is not null)
                resolvedPaymentMethods[payment.PaymentMethodId] = method;
            if (method?.IsCreditAllowed == true)
                isCreditByPaymentMethod = true;
            else
                cashApplied += payment.Amount;
            if (method?.AffectsPhysicalCash == true)
                physicalCashApplied += payment.Amount;
        }

        // ── Destinos de cobro (ACCOUNTING-CONTINUITY-04) ─────────────────────
        // Cada método de pago NO-Crédito tiene exactamente UN destino financiero real:
        //   - Transferencia (DetailType.Transfer)    -> CompanyBankAccount seleccionada
        //   - Efectivo      (DetailType.None)         -> CashRegister de la sesión de esta venta
        //   - Tarjeta/Cheque (DetailType.Card/Check)  -> el propio medio de pago
        //   - Crédito (IsCreditAllowed)               -> ya excluido arriba (CxC)
        // Aquí solo se valida el destino comercial (existencia, Company, estado). Su cuenta
        // contable la resuelve Accounting en cada intento con la configuración vigente: una cuenta
        // faltante o inválida deja la obligación Failed, nunca bloquea la venta (accounting.md §10).
        var collectionDestinations = new List<SalesInvoiceCollectionDestination>();
        Guid? cashRegisterId = null;
        foreach (var payment in inv.Payments)
        {
            if (
                !resolvedPaymentMethods.TryGetValue(payment.PaymentMethodId, out var method)
                || method.IsCreditAllowed
            )
                continue;

            // ── Transferencia — cuenta bancaria destino activa de esta empresa ───────
            // No confía en el CompanyBankAccountId persistido en el borrador — lo revalida aquí
            // por si la cuenta fue desactivada después de crear el borrador (mismo criterio que
            // el re-chequeo de PaymentTerm).
            if (method.DetailType == PaymentMethodDetailType.Transfer)
            {
                if (payment.TransferDetail?.CompanyBankAccountId is not { } bankAccountId)
                    return Result<SalesInvoiceDto>.ValidationFailure(
                        $"El pago con método '{method.Name}' no tiene una cuenta bancaria de destino seleccionada. "
                            + "Edite el borrador y seleccione una cuenta bancaria activa."
                    );

                var bankAccount = await _bankAccountRepo.GetByIdAsync(tid, bankAccountId, ct);
                if (bankAccount is null || bankAccount.CompanyId != cid)
                    return Result<SalesInvoiceDto>.ValidationFailure(
                        $"La cuenta bancaria seleccionada para '{method.Name}' no existe o no pertenece a esta empresa."
                    );
                if (!bankAccount.IsActive)
                    return Result<SalesInvoiceDto>.ValidationFailure(
                        $"La cuenta bancaria seleccionada para '{method.Name}' está inactiva. "
                            + "Edite el borrador y seleccione otra cuenta bancaria."
                    );

                collectionDestinations.Add(
                    new(SalesCollectionDestinationKind.BankAccount, bankAccount.Id, payment.Amount)
                );
                continue;
            }

            // ── Tarjeta/Cheque — el medio de pago es el destino ────
            if (
                method.DetailType == PaymentMethodDetailType.Card
                || method.DetailType == PaymentMethodDetailType.Check
            )
            {
                collectionDestinations.Add(
                    new(SalesCollectionDestinationKind.PaymentMethod, payment.PaymentMethodId, payment.Amount)
                );
                continue;
            }

            // ── Efectivo — la caja de la sesión de esta venta ──
            if (cashRegisterId is null)
            {
                var session = await _cashSessionRepo.GetByIdAsync(tid, inv.CashSessionId, ct);
                if (session is null)
                    return Result<SalesInvoiceDto>.ValidationFailure(
                        "La sesión de caja de esta venta ya no existe."
                    );

                var cashRegister = await _cashRegisterRepo.GetByIdAsync(
                    tid,
                    session.CashRegisterId,
                    ct
                );
                if (cashRegister is null || cashRegister.CompanyId != cid)
                    return Result<SalesInvoiceDto>.ValidationFailure(
                        "La caja de esta venta no existe o no pertenece a esta empresa."
                    );
                if (!cashRegister.IsActive)
                    return Result<SalesInvoiceDto>.ValidationFailure(
                        "La caja de esta venta está inactiva."
                    );

                cashRegisterId = cashRegister.Id;
            }

            collectionDestinations.Add(
                new(SalesCollectionDestinationKind.CashRegister, cashRegisterId.Value, payment.Amount)
            );
        }

        var settlement = ERP.Domain.Modules.Sales.Policies.SalesSettlementPolicy.Calculate(
            inv.GrandTotal,
            cashApplied,
            // B04: los anticipos seleccionados cubren parte del total; la CxC es solo la deuda real.
            inv.AdvanceAppliedAmount
        );

        var paymentModality = new SalesPaymentModality(isCredit, isCreditByPaymentMethod);

        // ── Validar política fiscal de Consumidor Final (autoridad backend) ─
        // Único punto de esta regla — nunca duplicada en otro handler ni confiada al frontend.
        // Se evalúa ANTES que la consistencia general: el mensaje fiscal de Consumidor Final
        // tiene prioridad sobre el mensaje genérico de consistencia (regla fiscal más fuerte).
        var customer = await _bpRepo.GetByIdAsync(inv.CustomerId, ct);
        if (customer is not null && customer.Identification.IsConsumidorFinal())
        {
            var policy = await _fiscalPolicyResolver.GetEffectivePolicyAsync(ct);

            if (paymentModality.IsCreditSale && policy.BlockConsumerFinalCredit)
                return Result<SalesInvoiceDto>.ValidationFailure(
                    SalesFiscalPolicyMessages.CreditBlockedMessage
                );

            if (inv.GrandTotal > policy.ConsumerFinalMaxAmount)
                return Result<SalesInvoiceDto>.ValidationFailure(
                    SalesFiscalPolicyMessages.AmountExceededMessage(policy.ConsumerFinalMaxAmount)
                );
        }

        // ── Validar consistencia condición de pago ↔ método de pago (cualquier cliente) ─
        // Caso real que motivó esta regla: factura 001-001-000000016, PaymentTerm Contado pagada
        // con método Crédito — quedó autorizada sin generar CxC. Venta mixta (parte contado +
        // parte crédito) queda fuera de alcance de esta fase.
        if (!paymentModality.IsConsistent)
        {
            var message = paymentModality.IsCreditByTerm
                ? SalesPaymentConsistencyMessages.TermCreditMethodCashOnlyMessage
                : SalesPaymentConsistencyMessages.TermCashMethodCreditMessage;
            return Result<SalesInvoiceDto>.ValidationFailure(message);
        }

        // ── B04: forma de pago SRI de los anticipos aplicados ─────────────────────────
        // Configuración vigente de la empresa (Configuración → Empresa → Ventas), exigida solo a la
        // factura electrónica con anticipos y antes de consumir el secuencial; se congela en la factura
        // y los cambios posteriores de configuración solo afectan a futuras confirmaciones.
        var (advanceSriPaymentMethodCode, advanceCodeError) =
            await _advanceSettlement.ResolveSriPaymentMethodCodeAsync(inv, ct);
        if (advanceCodeError is not null)
            return Result<SalesInvoiceDto>.ValidationFailure(advanceCodeError);

        // A1: nature decides inventory participation; company/item flags decide availability enforcement.
        var operationalItems = new Dictionary<Guid, ERP.Domain.Modules.Items.Entities.Item>();
        foreach (var line in inv.Lines.Where(l => l.ItemId.HasValue))
        {
            var item = await _itemRepo.GetByIdLightAsync(line.ItemId!.Value, tid, ct);
            if (item is null || item.CompanyId != cid)
                return Result<SalesInvoiceDto>.ValidationFailure("El ítem no pertenece a esta empresa.");
            operationalItems[item.Id] = item;
            if (item.ParticipatesInInventory && line.WarehouseId is null)
                return Result<SalesInvoiceDto>.ValidationFailure($"El producto '{line.Description}' requiere bodega.");
            if (!item.ParticipatesInInventory && line.WarehouseId.HasValue)
                return Result<SalesInvoiceDto>.ValidationFailure($"El servicio '{line.Description}' no admite bodega.");
        }
        var preferences = await _preferences.ResolveAsync(ct);
        // SALES-STOCK-ACCUMULATED-PRECHECK-01: la disponibilidad es del producto en la bodega, no de
        // cada línea — varias líneas del mismo ítem y bodega (otro precio, descuento, presentación o
        // «Nueva línea») se validan por su demanda acumulada, con una sola lectura de stock por grupo.
        // SALES-PRESENTATIONS-02: siempre en unidad base (QuantityInBaseUom, nunca Quantity cruda).
        // Precheck preventivo: antes de anticipos, secuencial, Kardex y demás efectos; el Kardex sigue
        // registrando un movimiento por línea y revalida sobre el saldo real.
        var stockGroups = inv.Lines
            .Where(l => l.ItemId.HasValue && l.WarehouseId.HasValue)
            .GroupBy(l => (ItemId: l.ItemId!.Value, WarehouseId: l.WarehouseId!.Value));
        foreach (var group in stockGroups)
        {
            var item = operationalItems[group.Key.ItemId];
            if (!ERP.Domain.Modules.Inventory.Policies.SaleStockPolicy.RequiresAvailableStock(
                item.ParticipatesInInventory, preferences.Inventory.StockControlEnabled,
                item.StockConfig.StockControlEnabled, preferences.SalesPos.AllowSellWithoutStock))
                continue;

            var stock = await _stockRepo.GetStockAsync(tid, group.Key.WarehouseId, group.Key.ItemId, ct);
            var available = stock?.AvailableQuantity ?? 0m;
            var lines = group.ToList();
            var demand = lines.Sum(l => l.QuantityInBaseUom);
            if (available >= demand)
                continue;

            var first = lines[0];
            var warehouse = await _warehouseRepo.GetByIdForCompanyAsync(tid, cid, group.Key.WarehouseId, ct);
            var warehouseLabel = warehouse is null ? "la bodega seleccionada" : $"la bodega '{warehouse.Name}'";
            // Cantidades en texto decimal canónico (ExactDecimal: punto decimal, sin ceros de escala).
            var requested = lines.Count == 1
                ? $"solicitado: {new ExactDecimal(first.Quantity)} {first.UomCode} = {new ExactDecimal(demand)} {first.BaseUomCode}"
                : $"solicitado en {lines.Count} líneas: {new ExactDecimal(demand)} {first.BaseUomCode}";
            return Result<SalesInvoiceDto>.ValidationFailure(
                $"Línea '{first.Description}': stock insuficiente en {warehouseLabel} "
                    + $"(disponible: {new ExactDecimal(available)} {first.BaseUomCode}, {requested}). "
                    + "Reduce la cantidad, elige otra bodega, o realiza un ingreso de inventario antes de emitir."
            );
        }

        // ── B04: consumo de los anticipos seleccionados (locks 2 y 3) ─────────────────
        // Bajo el lock de la factura: todos los anticipos en Id ascendente, después la devolución de
        // origen de cada uno; disponibilidad, elegibilidad fiscal, cliente, alcance y cronología se
        // revalidan aquí. Un rechazo lanza y revierte toda la confirmación.
        await _advanceSettlement.ApplyOnConfirmationAsync(inv, companyToday, _b.BranchId, uid, ct);

        // ── Generar número secuencial SRI ───────────────────────────
        // EmissionPointId nunca se sobreescribe aquí: ya quedó fijado al crear el borrador
        // (resuelto entonces desde ICurrentCashSession) — la autorización solo lo consume.
        //
        // POS-EMISSION-TYPE-SNAPSHOT-01 — fuente de verdad del tipo de emisión: el snapshot
        // inv.EmissionType, fijado junto con EmissionPointId al crear el borrador e inmutable
        // durante todo el lifecycle. Un cambio posterior de EmissionPoint.EmissionType solo afecta
        // ventas NUEVAS: antes se leía aquí el EP vivo, mientras el provider electrónico, el DTO,
        // el RIDE y la tirilla leían el snapshot — un borrador creado Electronic y autorizado tras
        // cambiar el punto a Physical (o viceversa) quedaba con estrategia y snapshot divergentes.
        // La estrategia se resuelve una sola vez y queda hoisted: el gate preventivo (antes del
        // secuencial) y el bloque de emisión (después del commit) usan la misma, sin volver a
        // decidir nada por su cuenta.
        var epId = inv.EmissionPointId;
        ISalesInvoiceEmissionStrategy? emissionStrategy = null;
        if (epId.HasValue)
        {
            var ep = await _epRepo.GetByIdForCompanyAsync(tid, cid, epId.Value, ct);
            if (ep is null)
                return Result<SalesInvoiceDto>.ValidationFailure("Punto de emisión no encontrado.");

            var est = await _estRepo.GetByIdForCompanyAsync(tid, cid, ep.EstablishmentId, ct);
            if (est is null)
                return Result<SalesInvoiceDto>.ValidationFailure("Establecimiento no encontrado.");

            // READINESS-PREVENTIVE-1B — gate fiscal preventivo: la estrategia del snapshot
            // (inv.EmissionType) decide qué requisitos aplican (la física, su política fiscal). Antes del
            // secuencial, Kardex, Caja, CxC y asientos: un fallo deja la factura en Draft sin efectos.
            var strategy = _emissionStrategyResolver.Resolve(inv.EmissionType);
            var requirements = await strategy.CheckRequirementsAsync(
                new(tid, cid, ep.Id, inv.DocTypeCode),
                ct
            );
            if (requirements.ToFailure<SalesInvoiceDto>() is { } requirementsFailure)
                return requirementsFailure;

            // CaptureNextAsync: atómico (advisory lock) dentro de la transacción ambiente de Handle
            // (ADR-060): un fallo antes del commit revierte la captura; tras el commit el número
            // queda consumido y una anulación posterior no lo libera.
            // Usa inv.DocTypeCode para soportar facturas, NC, ND, etc. sin hardcode.
            // Común a Electronic y Physical — ambos consumen secuencial SRI por igual.
            // PHYSICAL-FISCAL-F1 — si la modalidad tiene rango autorizado, el repositorio lo
            // comprueba bajo el mismo lock que la reserva (capturas concurrentes incluidas).
            var preflight = new SalesInvoiceEmissionPreflight(tid, cid, ep.Id, inv.DocTypeCode);
            var authorizedRanges = await strategy.ResolveAuthorizedSequentialRangesAsync(
                preflight,
                ct
            );
            var sequential = authorizedRanges is null
                ? await _seqRepo.CaptureNextAsync(tid, cid, epId.Value, inv.DocTypeCode, ct)
                : await _seqRepo.CaptureNextAsync(
                    tid,
                    cid,
                    epId.Value,
                    inv.DocTypeCode,
                    authorizedRanges,
                    ct
                );
            if (sequential is null)
                return PhysicalEmissionRequirementCodes.SequentialOutOfRangeResult.ToFailure<SalesInvoiceDto>()!;
            inv.SetInvoiceNumber($"{est.Code}-{ep.Code}-{sequential}");

            if (ep.EmissionType != inv.EmissionType)
                _logger.LogWarning(
                    "Sales invoice {InvoiceId}: emission point {EmissionPointId} is now {LiveType} but the draft was created as {SnapshotType} — the snapshot governs (POS-EMISSION-TYPE-SNAPSHOT-01).",
                    inv.Id,
                    ep.Id,
                    ep.EmissionType,
                    inv.EmissionType
                );
            emissionStrategy = strategy;
        }

        // ── Sincronizar código de pago SRI de cabecera (SALES-INVOICE-FINAL-SEMANTIC-INTEGRITY-01,
        // Fase 6C) ───────────────────────────────────────────────────
        // Causa raíz: sales_invoices.sri_payment_method_code se fijaba una sola vez al crear el
        // borrador (SalesInvoice.CreateDraft) y nunca se revalidaba contra los pagos reales
        // registrados en 'Formas de pago' — podía quedar "20" en cabecera aunque el único pago
        // real fuera EFECTIVO ("01"). Regla: si TODA la venta se pagó con un único método de pago
        // real (no-Crédito), la cabecera debe coincidir exactamente con el código SRI real de ese
        // método. Pagos mixtos (2+ métodos distintos, cualquier combinación, incluida Crédito) o
        // crédito puro NO se tocan — el XML ya resuelve el código por pago individual
        // (SalesInvoiceElectronicDocumentDataProvider, sin cambios) y la cabecera queda solo como
        // fallback/default, nunca "falseando" qué se cobró.
        var distinctPaymentMethodIds = inv
            .Payments.Select(p => p.PaymentMethodId)
            .Distinct()
            .ToList();
        if (
            distinctPaymentMethodIds.Count == 1
            && resolvedPaymentMethods.TryGetValue(distinctPaymentMethodIds[0], out var onlyMethod)
            && !onlyMethod.IsCreditAllowed
        )
        {
            if (!string.IsNullOrWhiteSpace(onlyMethod.SriPaymentMethodCode))
            {
                inv.SyncSriPaymentMethodCode(onlyMethod.SriPaymentMethodCode);
            }
            else
            {
                // Trazabilidad explícita (regla 3 del ticket): sin mapping SRI, se conserva el
                // fallback existente en vez de sincronizar silenciosamente un valor incorrecto.
                _logger.LogWarning(
                    "Factura {InvoiceId} (tenant {TenantId}): el único método de pago real usado "
                        + "({PaymentMethodId}) no tiene SriPaymentMethodCode mapeado — la cabecera "
                        + "conserva su valor previo ({FallbackCode}) como fallback.",
                    cmd.InvoiceId,
                    tid,
                    onlyMethod.Id,
                    inv.SriPaymentMethodCode
                );
            }
        }
        else if (inv.Payments.Count == 0 && advanceSriPaymentMethodCode is not null)
        {
            // B04: factura cubierta solo con anticipos — la cabecera declara su forma de pago real.
            inv.SyncSriPaymentMethodCode(advanceSriPaymentMethodCode);
        }

        // ── Autorizar (congela líneas + snapshot totales) ───────────
        // SALES-CASH-REAL-MONEY-01 — propaga el mismo cashApplied ya calculado arriba (línea
        // ~214-222, base de SalesSettlementPolicy) al evento de dominio, para que Caja registre
        // el dinero real cobrado y nunca AuthorizedGrandTotal/GrandTotal.
        // ADR-053 §20: Authorize exige el cuadre exacto cobros + crédito = total declarado.
        // SALES-PAYMENT-CONDITION-01: a settled draft cannot freeze outstanding installments.
        // Clear tracked children here; the existing authorization save persists this atomically.
        if (settlement.IsFullyCovered)
        {
            inv.ClearPaymentSchedule();
            inv.ClearPaymentDueDate();
        }
        inv.Authorize(
            uid,
            cashApplied,
            collectionDestinations,
            physicalCashApplied,
            advanceSriPaymentMethodCode
        );

        // ── Egreso de inventario (Kardex) — solo consume lo ya confirmado en el
        // documento; precio/descuento/IVA siguen siendo propiedad exclusiva de Ventas ──
        // Orden único de locks entre ventas; OrderBy no modifica las líneas ni su SortOrder.
        foreach (var line in inv.Lines.OrderBy(l => l.ItemId).ThenBy(l => l.WarehouseId))
        {
            if (line.ItemId is null || line.WarehouseId is null)
                continue;

            // SALES-PRESENTATIONS-02: el kardex siempre se mueve en unidad base — QuantityInBaseUom
            // y BaseUomCode, nunca Quantity/UomCode (que reflejan la presentación vendida).
            await _stockRepo.AppendMovementAsync(
                tid,
                cid,
                line.ItemId.Value,
                line.WarehouseId.Value,
                StockMovementType.SaleExit,
                -line.QuantityInBaseUom,
                line.BaseUomCode,
                inv.IssueDate,
                inv.InvoiceNumber,
                inv.Id,
                "SalesInvoice",
                uid,
                cancellationToken: ct,
                sourceDocLineId: line.Id
            );
        }

        // ── Generar cuenta por cobrar (solo saldo pendiente — contado/pago completo no genera
        // CxC) ────────────────────────────────────────────────────────────────
        // SALES-SETTLEMENT-CREDIT-01: la CxC nace del saldo pendiente (settlement.PendingBalance),
        // NUNCA del total del documento — un abono parcial genera CxC solo por lo que falta cobrar.
        // ADR-033, Fase 4: las cuotas nacen del cronograma ya congelado del documento
        // (inv.PaymentSchedules), dimensionado por saldo pendiente desde la creación/edición del
        // borrador (CreateSalesDraftHandler/UpdateSalesDraftHandler) — nunca recalculado desde
        // PaymentTerm/CreditTermDays en este momento. GenerateInstallments queda solo como
        // fallback defensivo para documentos legacy sin cronograma persistido.
        if (isCredit && settlement.PendingBalance > 0)
        {
            var receivable = Domain.Modules.Sales.Entities.SalesReceivable.Create(
                tid,
                cid,
                inv.Id,
                inv.CustomerId,
                settlement.PendingBalance,
                uid
            );
            if (inv.PaymentSchedules.Count > 0)
            {
                receivable.CreateInstallmentsFromSchedule(inv.PaymentSchedules);
            }
            else
            {
                receivable.GenerateInstallments(
                    inv.IssueDate,
                    inv.CreditTermDays,
                    inv.PaymentTerm.Installments
                );
            }
            await _rxRepo.AddAsync(receivable, ct);
        }

        _logger.LogInformation(
            "Authorizing sales invoice {InvoiceNumber} ({InvoiceId}) for tenant {TenantId}. Lines: {LineCount}, Total: {GrandTotal}",
            inv.InvoiceNumber,
            inv.Id,
            tid,
            inv.Lines.Count,
            inv.GrandTotal
        );

        // ACCOUNTING-CONTINUITY-04: SalesInvoiceAuthorizedEvent registra la obligación contable
        // durable en esta misma transacción; el intento ocurre después del commit y un fallo
        // contable queda Failed sin revertir la venta (accounting.md §4). La persistencia participa
        // de la transacción explícita del handler: el commit lo hace Handle, no este guardado.
        await _stockRepo.SaveChangesWithSequenceRetryAsync(ct);

        return new Confirmation(null, inv, emissionStrategy);
    }
}
