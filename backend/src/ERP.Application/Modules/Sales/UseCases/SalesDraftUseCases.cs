using ERP.Application.Common;
using ERP.Application.Common.Interfaces;
using ERP.Application.Common.Services;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Companies.UseCases.PrecisionPolicy;
using ERP.Application.Modules.Pricing.DTOs;
using ERP.Application.Modules.Pricing.Services;
using ERP.Application.Modules.Sales.DTOs;
using ERP.Application.Modules.Sales.Services;
using ERP.Domain.Common;
using ERP.Domain.Configuration.Interfaces;
using ERP.Domain.MasterData.Interfaces;
using ERP.Domain.Modules.Company.Interfaces;
using ERP.Domain.Modules.Inventory.Interfaces;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Purchases;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.Interfaces;
using ERP.Domain.Modules.Sales.ValueObjects;
using ERP.Domain.Modules.SriCatalogs.Enums;
using FluentValidation;
using MediatR;

namespace ERP.Application.Modules.Sales.UseCases;

// ── Shared input ────────────────────────────────────────────────────────

public sealed record SalesLineInput(
    Guid? ItemId,
    string Description,
    decimal Quantity,
    decimal UnitPrice,
    string VatCode,
    string? Notes = null,
    decimal DiscountPct = 0,
    string? IceCode = null,
    Guid? WarehouseId = null,
    // SALES-PRESENTATIONS-02: null = venta en unidad base (comportamiento actual preservado,
    // factor 1). Informado = venta por presentación (ej. caja x12) — resuelto contra
    // Item.PackagingLevels por SalesLinePackagingResolver, nunca confiado tal cual del cliente.
    Guid? PackagingLevelId = null
);

// ── Commands & Queries ──────────────────────────────────────────────────

public sealed record SalesPaymentInput(
    Guid PaymentMethodId,
    decimal Amount,
    string? Reference = null,
    CardDetailInput? CardDetail = null,
    TransferDetailInput? TransferDetail = null,
    ChequeDetailInput? ChequeDetail = null,
    // POS-CASH-TENDERED-01: efectivo físico entregado por el cliente para este pago. Solo formas de
    // cobro con PaymentMethod.AffectsPhysicalCash; nunca cambia Amount (importe aplicado real).
    decimal? TenderedAmount = null
);

public sealed record CardDetailInput(
    string? CardBrand = null,
    string? CardLastFour = null,
    string? BankName = null,
    string? AuthorizationCode = null,
    string? LotNumber = null
);

/// <summary>
/// SALES-TRANSFER-BANK-ACCOUNT-01: <see cref="CompanyBankAccountId"/> reemplaza el texto libre
/// <c>BankName</c> como fuente de verdad — obligatorio para todo pago cuyo método sea
/// Transferencia (validado en <see cref="SalesPaymentHelper.BuildPaymentsAsync"/>, nunca confiado
/// tal cual del cliente).
/// </summary>
public sealed record TransferDetailInput(
    Guid? CompanyBankAccountId = null,
    string? ReceiptNumber = null,
    /// <summary>Fecha de negocio (ZH-TEMPORAL-CONTRACT-02J): API "YYYY-MM-DD" → DateOnly, sin parseo por cultura.</summary>
    DateOnly? TransferDate = null
);

public sealed record ChequeDetailInput(
    string? BankName = null,
    string? ChequeNumber = null,
    string? HolderName = null,
    /// <summary>Fecha de negocio (ZH-TEMPORAL-CONTRACT-02J): API "YYYY-MM-DD" → DateOnly, sin parseo por cultura.</summary>
    DateOnly? CashDate = null
);

/// <summary>
/// El cliente nunca envía EmissionPointId ni CashSessionId (ADR — Rediseño del módulo de Caja,
/// Fase 4): el servidor los resuelve exclusivamente desde <c>ICurrentCashSession</c>. Si el
/// usuario no tiene una caja abierta, la creación del borrador se rechaza.
/// </summary>
/// <summary>ADR-033, Fase 4 — una cuota del cronograma enviada explícitamente por el usuario.</summary>
public sealed record SalesScheduleInput(
    int InstallmentNumber,
    DateOnly DueDate,
    decimal Amount,
    string? Notes = null
);

public sealed record CreateSalesDraftCommand(
    Guid CustomerId,
    DateOnly IssueDate,
    List<SalesLineInput> Lines,
    DateOnly? DueDate = null,
    string? Notes = null,
    Guid? PaymentTermId = null,
    List<SalesPaymentInput>? Payments = null,
    string? DocTypeCode = null,
    string? SriPaymentMethodCode = null,
    List<SalesScheduleInput>? Schedule = null,
    // B04: anticipos del cliente aplicados a la factura (opcional; vacío o null = ninguno). En
    // borrador no reservan saldo: la confirmación los revalida y consume.
    List<SalesAdvanceApplicationInput>? AdvanceApplications = null
) : IRequest<Result<SalesInvoiceDto>>, IBranchScopedRequest
{
    /// <inheritdoc cref="CalculateSalesInvoiceQuery.FromSalesOrder"/>
    internal bool FromSalesOrder { get; set; }
}

public sealed record UpdateSalesDraftCommand(
    Guid Id,
    Guid CustomerId,
    DateOnly IssueDate,
    List<SalesLineInput> Lines,
    DateOnly? DueDate = null,
    string? Notes = null,
    Guid? PaymentTermId = null,
    List<SalesPaymentInput>? Payments = null,
    List<SalesScheduleInput>? Schedule = null,
    // B04: null = conserva la selección vigente (salvo cambio de cliente, que la descarta);
    // lista (incluso vacía) = reemplaza la selección.
    List<SalesAdvanceApplicationInput>? AdvanceApplications = null
) : IRequest<Result<SalesInvoiceDto>>, IBranchScopedRequest
{
    /// <inheritdoc cref="CalculateSalesInvoiceQuery.FromSalesOrder"/>
    internal bool FromSalesOrder { get; set; }
}

public sealed record GetSalesInvoiceByIdQuery(Guid Id)
    : IRequest<Result<SalesInvoiceDto>>,
        IBranchScopedRequest;

/// <summary>
/// Fase I-6B: branch-scoped por exigencia de contexto (defensa en profundidad vía
/// BranchScopeBehavior/IBranchAccessGuard) — SalesInvoice no tiene BranchId de cabecera, así
/// que esto no filtra resultados por sucursal, solo exige que el usuario opere con una
/// sucursal activa autorizada, igual que el resto de UseCases de Sales ya migrados.
/// </summary>
public sealed record GetSalesInvoiceListQuery(
    string? Search = null,
    string? Status = null,
    int PageNumber = 1,
    int PageSize = 25
) : IRequest<Result<SalesListResponse>>, IBranchScopedRequest;

public sealed record SalesListResponse(
    IReadOnlyList<SalesListDto> Items,
    int Total,
    int Page,
    int PageSize
);

// ── Validators ──────────────────────────────────────────────────────────

public sealed class CreateSalesDraftValidator : AbstractValidator<CreateSalesDraftCommand>
{
    /// <summary>
    /// CLEAN-01C: <c>DocTypeCode</c> se persiste en <c>SalesInvoice</c> sin FK (a diferencia de
    /// <c>DocumentSequence</c>, que sí referencia <c>SriDocType</c>) — sin esta regla, un cliente
    /// podía enviar cualquier string de hasta 5 caracteres y quedaba guardado sin validar contra el
    /// catálogo fiscal real. Mismo patrón <c>MustAsync</c> que
    /// <c>UpdateCustomerRoleConfigValidator</c> (CLASS-BP-CATALOGS-01).
    /// </summary>
    public CreateSalesDraftValidator(ISriDocTypeCatalogResolver docTypeCatalogResolver)
    {
        RuleFor(x => x.CustomerId).NotEmpty().WithMessage("El cliente es obligatorio.");
        RuleFor(x => x.IssueDate).NotEmpty();
        RuleFor(x => x.DocTypeCode)
            .MustAsync(
                (code, ct) => docTypeCatalogResolver.IsActiveElectronicDocTypeAsync(code!, ct)
            )
            .WithMessage("El tipo de comprobante no corresponde a un código SRI activo.")
            .When(x => !string.IsNullOrWhiteSpace(x.DocTypeCode));
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Debe incluir al menos una línea.");
        RuleForEach(x => x.Lines)
            .ChildRules(line =>
            {
                line.RuleFor(l => l.Description)
                    .NotEmpty()
                    .MaximumLength(SalesInvoiceDetail.DescriptionMaxLen);
                line.RuleFor(l => l.Quantity)
                    .GreaterThan(0)
                    .WithMessage("La cantidad debe ser mayor a cero.");
                line.RuleFor(l => l.UnitPrice)
                    .GreaterThanOrEqualTo(0)
                    .WithMessage("El precio no puede ser negativo.");
                line.RuleFor(l => l.VatCode)
                    .NotEmpty()
                    .WithMessage("El código IVA es obligatorio por línea.");
                line.RuleFor(l => l.DiscountPct).InclusiveBetween(0, 100);
            });
    }
}

public sealed class UpdateSalesDraftValidator : AbstractValidator<UpdateSalesDraftCommand>
{
    public UpdateSalesDraftValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.CustomerId).NotEmpty().WithMessage("El cliente es obligatorio.");
        RuleFor(x => x.IssueDate).NotEmpty();
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Debe incluir al menos una línea.");
        RuleForEach(x => x.Lines)
            .ChildRules(line =>
            {
                line.RuleFor(l => l.Description)
                    .NotEmpty()
                    .MaximumLength(SalesInvoiceDetail.DescriptionMaxLen);
                line.RuleFor(l => l.Quantity).GreaterThan(0);
                line.RuleFor(l => l.UnitPrice).GreaterThanOrEqualTo(0);
                line.RuleFor(l => l.VatCode)
                    .NotEmpty()
                    .WithMessage("El código IVA es obligatorio por línea.");
                line.RuleFor(l => l.DiscountPct).InclusiveBetween(0, 100);
            });
    }
}

// ── Handlers ────────────────────────────────────────────────────────────

public sealed class CreateSalesDraftHandler
    : IRequestHandler<CreateSalesDraftCommand, Result<SalesInvoiceDto>>
{
    private readonly ISalesInvoiceRepository _repo;
    private readonly IBusinessPartnerRepository _bpRepo;
    private readonly IBusinessPartnerRoleRepository _roleRepo;
    private readonly IBusinessPartnerContactRepository _bpContactRepo;
    private readonly IBusinessPartnerLocationRepository _bpLocationRepo;
    private readonly ERP.Application.MasterData.Services.IPaymentTermDefaultResolver _ptResolver;
    private readonly IPaymentMethodRepository _pmRepo;
    private readonly IItemRepository _itemRepo;
    private readonly IEmissionPointRepository _epRepo;
    private readonly ISriTaxResolver _tax;
    private readonly IPricingResolver _pricing;
    private readonly IPriceListSelectionResolver _priceListSelection;
    private readonly ERP.Domain.Modules.Company.Interfaces.ICompanySpecialTaxResponsibilityRepository _companyTaxRepo;
    private readonly IWarehouseRepository _warehouseRepo;
    private readonly IAverageCostService _costService;
    private readonly ICurrentTenant _t;
    private readonly ICurrentCompany _c;
    private readonly ICurrentBranch _b;
    private readonly ICurrentUser _u;
    private readonly ICurrentCashSession _cashSession;
    private readonly IOperationalPreferencesResolver _preferences;
    private readonly ERP.Application.Modules.Sales.Services.ISalesCreditRequirementPolicy _creditPolicy;
    private readonly ERP.Domain.Modules.Finance.Interfaces.ICompanyBankAccountRepository _bankAccountRepo;
    private readonly ICompanyPrecisionPolicyProvider _precision;
    private readonly ERP.Application.Modules.Sales.Services.ISalesDraftIntegrationLink? _integrationLink;
    private readonly SalesInvoiceCustomerAdvanceHandler _advanceSettlement;

    public CreateSalesDraftHandler(
        ISalesInvoiceRepository repo,
        IBusinessPartnerRepository bpRepo,
        IBusinessPartnerRoleRepository roleRepo,
        IBusinessPartnerContactRepository bpContactRepo,
        IBusinessPartnerLocationRepository bpLocationRepo,
        ERP.Application.MasterData.Services.IPaymentTermDefaultResolver ptResolver,
        IPaymentMethodRepository pmRepo,
        IItemRepository itemRepo,
        IEmissionPointRepository epRepo,
        ISriTaxResolver tax,
        IPricingResolver pricing,
        IPriceListSelectionResolver priceListSelection,
        ERP.Domain.Modules.Company.Interfaces.ICompanySpecialTaxResponsibilityRepository companyTaxRepo,
        IWarehouseRepository warehouseRepo,
        IAverageCostService costService,
        ICurrentTenant t,
        ICurrentCompany c,
        ICurrentBranch b,
        ICurrentUser u,
        ICurrentCashSession cashSession,
        IOperationalPreferencesResolver preferences,
        ERP.Application.Modules.Sales.Services.ISalesCreditRequirementPolicy creditPolicy,
        ERP.Domain.Modules.Finance.Interfaces.ICompanyBankAccountRepository bankAccountRepo,
        ICompanyPrecisionPolicyProvider precision,
        SalesInvoiceCustomerAdvanceHandler advanceSettlement,
        ERP.Application.Modules.Sales.Services.ISalesDraftIntegrationLink? integrationLink = null
    )
    {
        _advanceSettlement = advanceSettlement;
        _precision = precision;
        _integrationLink = integrationLink;
        _repo = repo;
        _bpRepo = bpRepo;
        _roleRepo = roleRepo;
        _bpContactRepo = bpContactRepo;
        _bpLocationRepo = bpLocationRepo;
        _ptResolver = ptResolver;
        _pmRepo = pmRepo;
        _itemRepo = itemRepo;
        _epRepo = epRepo;
        _tax = tax;
        _pricing = pricing;
        _priceListSelection = priceListSelection;
        _companyTaxRepo = companyTaxRepo;
        _warehouseRepo = warehouseRepo;
        _costService = costService;
        _t = t;
        _c = c;
        _b = b;
        _u = u;
        _cashSession = cashSession;
        _preferences = preferences;
        _creditPolicy = creditPolicy;
        _bankAccountRepo = bankAccountRepo;
    }

    public async Task<Result<SalesInvoiceDto>> Handle(
        CreateSalesDraftCommand cmd,
        CancellationToken ct
    )
    {
        if (!_cashSession.HasOpenSession)
            return Result<SalesInvoiceDto>.ValidationFailure(
                "No existe una caja abierta para realizar ventas."
            );

        if (!await SalesWarehouseGuard.AreValidAsync(cmd.Lines.Select(l => l.WarehouseId),
                _t.TenantId, _c.CompanyId, _b.BranchId, _warehouseRepo, ct))
            return Result<SalesInvoiceDto>.ValidationFailure(SalesWarehouseGuard.Error);

        var bp = await _bpRepo.GetByIdAsync(cmd.CustomerId, ct);
        if (bp is null)
            return Result<SalesInvoiceDto>.NotFound("Cliente no encontrado.");
        if (!bp.IsActive)
            return Result<SalesInvoiceDto>.ValidationFailure("El cliente se encuentra inactivo.");

        var customerRole = await _roleRepo.GetByTypeAsync(
            cmd.CustomerId,
            Domain.MasterData.Enums.RoleType.Customer,
            ct
        );
        if (customerRole is null)
            return Result<SalesInvoiceDto>.ValidationFailure(
                "El socio de negocio no tiene rol de Cliente."
            );

        var tid = _t.TenantId;

        // ── PaymentTermId explícito (SALES-SETTLEMENT-CREDIT-01) ─────────
        // Validado SIEMPRE que venga informado, sin importar si queda saldo pendiente — una
        // condición de pago explícita inválida/inactiva nunca se acepta silenciosamente.
        Domain.MasterData.Entities.PaymentTerm? explicitPt = null;
        if (cmd.PaymentTermId.HasValue)
        {
            var explicitResult = await _ptResolver.ResolveForSaleAsync(
                cmd.CustomerId,
                cmd.PaymentTermId,
                ct
            );
            if (!explicitResult.IsSuccess)
                return Result<SalesInvoiceDto>.ValidationFailure(explicitResult.Error!);
            explicitPt = explicitResult.Value;
        }

        // Id pre-generado: SalesLineBuilder/SalesPaymentHelper necesitan el InvoiceId como FK
        // antes de que exista el agregado — el saldo pendiente (que decide el PaymentTermSnapshot
        // definitivo) solo se conoce después de resolver líneas y pagos.
        var invoiceId = Guid.NewGuid();

        // POS-DISCOUNT-RULES-01: preferencia resuelta UNA vez por request, no por línea.
        var preferences = await _preferences.ResolveAsync(ct);

        // TAX-LINE-SSOT-ICE-IRBPNR-01 (ADR-032 §3.4/§5.1) — resuelta UNA vez por request (misma
        // empresa para todas las líneas), nunca por línea.
        var companyResponsibleCodes = await _companyTaxRepo.GetResponsibleSriTaxCategoryCodesAsync(
            _c.CompanyId,
            tid,
            ct
        );

        var precision = await _precision.GetEffectiveAsync(ct);
        var linesResult = await SalesLineBuilder.BuildAsync(
            cmd.Lines,
            invoiceId,
            tid,
            cmd.CustomerId,
            _itemRepo,
            _tax,
            _pricing,
            _warehouseRepo,
            _costService,
            preferences.SalesPos,
            companyResponsibleCodes,
            precision,
            cmd.FromSalesOrder,
            ct
        );
        if (linesResult.Error is not null)
            return linesResult.Error;

        // SALES-PRICING-TRACEABILITY-SNAPSHOT-07B: lista EXPLÍCITA del cliente (PriceListCustomer
        // activa y vigente) para la cabecera — nunca la CompanyDefault. Mismo servicio de Pricing
        // que ya usa PricingResolver internamente (IPriceListSelectionResolver), Sales nunca
        // consulta PriceListCustomer directamente. Una sola llamada por request, no por línea.
        var preferredCandidates = await _priceListSelection.ResolveAsync(cmd.CustomerId, ct);
        var preferredCustomerList = preferredCandidates.FirstOrDefault(c =>
            c.Source == PriceListSelectionSource.Customer
        );

        // ADR-053: el total previo a crear la factura (decide condición de pago y saldo) es el del
        // documento completo calculado por el motor común, en el mismo orden de líneas con que
        // ReplaceLines lo recalcula después — mismo resultado, una sola fuente de cálculo.
        var provisionalGrandTotal = SalesInvoiceDetail
            .CalculateDocument(linesResult.Lines, SalesFiscalScale.From(precision))
            .Total;

        List<SalesInvoicePayment> paymentItems = new();
        var cashApplied = 0m;
        if (cmd.Payments is { Count: > 0 })
        {
            var paymentsResult = await SalesPaymentHelper.BuildPaymentsAsync(
                cmd.Payments,
                invoiceId,
                tid,
                _c.CompanyId,
                _pmRepo,
                _bankAccountRepo,
                ct
            );
            if (paymentsResult.Error is not null)
                return paymentsResult.Error;
            paymentItems = paymentsResult.Items!;
            cashApplied = paymentsResult.CashApplied;
        }

        // B04 — anticipos seleccionados (sin reservar saldo) como componente propio de la liquidación.
        IReadOnlyList<(Guid CustomerAdvanceId, decimal Amount)> advanceSelection = [];
        if (cmd.AdvanceApplications is { Count: > 0 })
        {
            var selection = await _advanceSettlement.BuildDraftSelectionAsync(
                tid,
                cmd.CustomerId,
                cmd.AdvanceApplications,
                ct
            );
            if (!selection.IsSuccess)
                return Result<SalesInvoiceDto>.Failure(selection.Error!, selection.Code);
            advanceSelection = selection.Value!;
        }
        var advanceApplied = advanceSelection.Sum(a => a.Amount);
        if (advanceApplied > 0m && cashApplied + advanceApplied > provisionalGrandTotal)
            return Result<SalesInvoiceDto>.ValidationFailure(
                SalesInvoiceCustomerAdvanceHandler.ExceedsTotalMessage
            );

        // SALES-SETTLEMENT-CREDIT-01 — saldo pendiente = total − pagos aplicados (excluye
        // método Crédito, que nunca cuenta como dinero recibido) − anticipos aplicados (B04).
        var settlement = Domain.Modules.Sales.Policies.SalesSettlementPolicy.Calculate(
            provisionalGrandTotal,
            cashApplied,
            advanceApplied
        );

        Domain.MasterData.Entities.PaymentTerm pt;
        if (settlement.IsFullyCovered)
        {
            var cashResult = await _creditPolicy.GetCashFallbackAsync(ct);
            if (!cashResult.IsSuccess)
                return Result<SalesInvoiceDto>.ValidationFailure(cashResult.Error!);
            pt = cashResult.Value!;
        }
        else if (explicitPt is not null)
        {
            pt = explicitPt;
        }
        else
        {
            // d) Default del cliente (CompanyBpSalesSettings) — mismo resolver que el explícito,
            // con explicitPaymentTermId=null.
            var customerDefaultResult = await _ptResolver.ResolveForSaleAsync(
                cmd.CustomerId,
                null,
                ct
            );
            if (customerDefaultResult.IsSuccess)
            {
                pt = customerDefaultResult.Value!;
            }
            else
            {
                // Queda saldo pendiente sin PaymentTermId explícito ni default de cliente: b)
                // dueDate manual, c) schedule manual, o e) default de empresa — si ninguno aplica,
                // 422 con el mensaje de negocio aprobado.
                var creditResult = await _creditPolicy.ResolveCompanyOrManualAsync(
                    cmd.DueDate,
                    cmd.Schedule is { Count: > 0 },
                    ct
                );
                if (!creditResult.IsSuccess)
                    return Result<SalesInvoiceDto>.ValidationFailure(creditResult.Error!);

                if (creditResult.Value is not null)
                {
                    pt = creditResult.Value;
                }
                else
                {
                    // Satisfecho por dueDate/schedule manual — el snapshot es descriptivo, no
                    // gobierna la generación del cronograma en este caso (eso lo decide dueDate/
                    // schedule más abajo). Cae al mismo Contado sembrado por el sistema.
                    var cashFallback = await _creditPolicy.GetCashFallbackAsync(ct);
                    if (!cashFallback.IsSuccess)
                        return Result<SalesInvoiceDto>.ValidationFailure(cashFallback.Error!);
                    pt = cashFallback.Value!;
                }
            }
        }

        var (customerEmail, customerAddress) =
            await ERP.Application.MasterData.Services.BusinessPartnerContactResolver.ResolveAsync(
                _bpContactRepo,
                _bpLocationRepo,
                cmd.CustomerId,
                ct
            );
        var customerSnapshot = CustomerSnapshot.Create(
            bp.Name.LegalName,
            bp.Identification.Number,
            bp.Identification.Type,
            customerEmail,
            customerAddress
        );

        var paymentTermSnapshot = PaymentTermSnapshot.Create(
            pt.Id,
            pt.Name,
            pt.Installments,
            pt.DaysBetweenInstallments
        );

        var docTypeCode = cmd.DocTypeCode?.Trim();
        if (string.IsNullOrEmpty(docTypeCode))
            docTypeCode = "01"; // Default: Factura (fuente de verdad: tabla sri_doc_types)

        // EmissionPointId nunca viene del cliente — proviene de la caja abierta del usuario
        // (ICurrentCashSession), garantizada no-nula por HasOpenSession (Fase 2: un CashRegister
        // no puede abrir sesión sin EmissionPointId asignado).
        //
        // POS-EMISSION-TYPE-SNAPSHOT-01 — fail-closed: EmissionPointId y EmissionType quedan como
        // snapshot inmutable de la factura (gobiernan su lifecycle completo: estrategia de emisión,
        // XML, RIDE, tirilla). Si el punto no se puede resolver no existe un tipo confiable — antes
        // se asumía Electronic en silencio, creando ventas con un tipo de emisión inventado.
        if (_cashSession.EmissionPointId is not { } emissionPointId)
            return Result<SalesInvoiceDto>.ValidationFailure(
                "La caja abierta no tiene un punto de emisión asignado. Configure el punto de emisión de la caja antes de vender."
            );
        var ep = await _epRepo.GetByIdForCompanyAsync(tid, _c.CompanyId, emissionPointId, ct);
        if (ep is null)
            return Result<SalesInvoiceDto>.ValidationFailure(
                "No se encontró el punto de emisión de la caja abierta. Revise la configuración de la caja antes de vender."
            );
        if (!ep.IsActive)
            return Result<SalesInvoiceDto>.ValidationFailure(
                "El punto de emisión de la caja abierta está desactivado. Revise la configuración de la caja antes de vender."
            );
        var emissionType = ep.EmissionType;

        var draftNumber = $"DRAFT-{Guid.NewGuid():N}"[..14];

        var inv = SalesInvoice.CreateDraft(
            tid,
            _c.CompanyId,
            _b.BranchId,
            cmd.CustomerId,
            customerSnapshot,
            draftNumber,
            cmd.IssueDate,
            _u.UserId,
            paymentTermSnapshot,
            cashSessionId: _cashSession.CashSessionId!.Value,
            docTypeCode: docTypeCode,
            emissionPointId: emissionPointId,
            emissionType: emissionType,
            dueDate: settlement.IsFullyCovered ? null : cmd.DueDate,
            notes: cmd.Notes,
            sriPaymentMethodCode: cmd.SriPaymentMethodCode,
            id: invoiceId
        );

        inv.ReplaceLines(linesResult.Lines, SalesFiscalScale.From(precision), _u.UserId);
        inv.SetPreferredPriceListSnapshot(
            preferredCustomerList?.PriceListId,
            preferredCustomerList?.PriceListName
        );

        // SALES-SETTLEMENT-CREDIT-01 — cronograma/CxC solo por el saldo pendiente, nunca por el
        // total, y solo cuando efectivamente queda algo por cobrar.
        try
        {
            if (!settlement.IsFullyCovered)
            {
                if (cmd.Schedule is { Count: > 0 })
                    inv.ReplacePaymentSchedule(
                        cmd.Schedule.Select(s =>
                                (s.InstallmentNumber, s.DueDate, s.Amount, s.Notes)
                            )
                            .ToList(),
                        settlement.PendingBalance
                    );
                else if (cmd.DueDate.HasValue)
                    inv.ReplacePaymentSchedule(
                        new List<(int, DateOnly, decimal, string?)>
                        {
                            (1, cmd.DueDate.Value, settlement.PendingBalance, null),
                        },
                        settlement.PendingBalance
                    );
                else
                    inv.GeneratePaymentSchedule(settlement.PendingBalance);
            }
        }
        catch (ArgumentException ex)
        {
            return Result<SalesInvoiceDto>.ValidationFailure(ex.Message);
        }

        if (paymentItems.Count > 0)
            inv.ReplacePayments(paymentItems, _u.UserId);
        if (advanceSelection.Count > 0)
            inv.ReplaceAdvanceApplications(advanceSelection, _u.UserId);

        // ZH-PLATFORM-F5-B2 — vínculo técnico con la correlación financiera, solo dentro de una ejecución
        // financiera validada (null en toda venta ordinaria). Se persiste en el mismo INSERT del borrador y es único
        // en la base de datos: un ejecutor rezagado nunca puede persistir un segundo borrador de la obligación.
        if (_integrationLink?.CurrentFinancialCorrelationId is { } financialCorrelationId)
            inv.LinkFinancialCorrelation(financialCorrelationId);

        await _repo.AddAsync(inv, ct);
        await _repo.SaveChangesAsync(ct);
        return Result<SalesInvoiceDto>.Success(SalesMapper.ToDto(inv));
    }
}

public sealed class UpdateSalesDraftHandler
    : IRequestHandler<UpdateSalesDraftCommand, Result<SalesInvoiceDto>>
{
    // A3 — tipos auxiliares del boundary transaccional (privados al handler).
    // Mismo patrón de "outcome capturado por variable + rechazo propagado como excepción" que ya
    // usa ResolvePurchaseReceptionLinesHandler con IUnitOfWork.ExecuteInTransactionAsync (cuyo
    // delegate solo retorna Task, sin canal de resultado).
    private sealed class UpdateSalesDraftOutcome
    {
        public Result<SalesInvoiceDto>? Success { get; set; }
    }

    /// <summary>
    /// Canal interno para rechazos de validación que ocurren DESPUÉS de una mutación dentro de la
    /// transacción: lanzarla fuerza el rollback completo de ExecuteInTransactionAsync y el handler
    /// la convierte de vuelta en el mismo Result que devolvía antes de A3. No es una regla de
    /// negocio nueva — preserva exactamente los mensajes y códigos de retorno vigentes.
    /// </summary>
    private sealed class TransactionalRejectionException(Result<SalesInvoiceDto> rejection) : Exception
    {
        public Result<SalesInvoiceDto> Rejection { get; } = rejection;
    }

    private readonly ISalesInvoiceRepository _repo;
    private readonly IBusinessPartnerRepository _bpRepo;
    private readonly IBusinessPartnerRoleRepository _roleRepo;
    private readonly IBusinessPartnerContactRepository _bpContactRepo;
    private readonly IBusinessPartnerLocationRepository _bpLocationRepo;
    private readonly ERP.Application.MasterData.Services.IPaymentTermDefaultResolver _ptResolver;
    private readonly IPaymentMethodRepository _pmRepo;
    private readonly IItemRepository _itemRepo;
    private readonly ISriTaxResolver _tax;
    private readonly IPricingResolver _pricing;
    private readonly IPriceListSelectionResolver _priceListSelection;
    private readonly ERP.Domain.Modules.Company.Interfaces.ICompanySpecialTaxResponsibilityRepository _companyTaxRepo;
    private readonly IWarehouseRepository _warehouseRepo;
    private readonly IAverageCostService _costService;
    private readonly ICurrentTenant _t;
    private readonly ICurrentCompany _c;
    private readonly ICurrentBranch _b;
    private readonly ICurrentUser _u;
    private readonly IOperationalPreferencesResolver _preferences;
    private readonly ERP.Application.Modules.Sales.Services.ISalesCreditRequirementPolicy _creditPolicy;
    private readonly ERP.Domain.Modules.Finance.Interfaces.ICompanyBankAccountRepository _bankAccountRepo;
    private readonly ICompanyPrecisionPolicyProvider _precision;
    private readonly IUnitOfWork _unitOfWork;
    private readonly SalesInvoiceCustomerAdvanceHandler _advanceSettlement;

    public UpdateSalesDraftHandler(
        IUnitOfWork unitOfWork,
        ISalesInvoiceRepository repo,
        IBusinessPartnerRepository bpRepo,
        IBusinessPartnerRoleRepository roleRepo,
        IBusinessPartnerContactRepository bpContactRepo,
        IBusinessPartnerLocationRepository bpLocationRepo,
        ERP.Application.MasterData.Services.IPaymentTermDefaultResolver ptResolver,
        IPaymentMethodRepository pmRepo,
        IItemRepository itemRepo,
        ISriTaxResolver tax,
        IPricingResolver pricing,
        IPriceListSelectionResolver priceListSelection,
        ERP.Domain.Modules.Company.Interfaces.ICompanySpecialTaxResponsibilityRepository companyTaxRepo,
        IWarehouseRepository warehouseRepo,
        IAverageCostService costService,
        ICurrentTenant t,
        ICurrentCompany c,
        ICurrentBranch b,
        ICurrentUser u,
        IOperationalPreferencesResolver preferences,
        ERP.Application.Modules.Sales.Services.ISalesCreditRequirementPolicy creditPolicy,
        ERP.Domain.Modules.Finance.Interfaces.ICompanyBankAccountRepository bankAccountRepo,
        ICompanyPrecisionPolicyProvider precision,
        SalesInvoiceCustomerAdvanceHandler advanceSettlement
    )
    {
        _unitOfWork = unitOfWork;
        _advanceSettlement = advanceSettlement;
        _precision = precision;
        _repo = repo;
        _bpRepo = bpRepo;
        _roleRepo = roleRepo;
        _bpContactRepo = bpContactRepo;
        _bpLocationRepo = bpLocationRepo;
        _ptResolver = ptResolver;
        _pmRepo = pmRepo;
        _itemRepo = itemRepo;
        _tax = tax;
        _pricing = pricing;
        _priceListSelection = priceListSelection;
        _companyTaxRepo = companyTaxRepo;
        _warehouseRepo = warehouseRepo;
        _costService = costService;
        _t = t;
        _c = c;
        _b = b;
        _u = u;
        _preferences = preferences;
        _creditPolicy = creditPolicy;
        _bankAccountRepo = bankAccountRepo;
    }

    public async Task<Result<SalesInvoiceDto>> Handle(
        UpdateSalesDraftCommand cmd,
        CancellationToken ct
    )
    {
        if (!await SalesWarehouseGuard.AreValidAsync(cmd.Lines.Select(l => l.WarehouseId),
                _t.TenantId, _c.CompanyId, _b.BranchId, _warehouseRepo, ct))
            return Result<SalesInvoiceDto>.ValidationFailure(SalesWarehouseGuard.Error);

        var bp = await _bpRepo.GetByIdAsync(cmd.CustomerId, ct);
        if (bp is null)
            return Result<SalesInvoiceDto>.NotFound("Cliente no encontrado.");
        if (!bp.IsActive)
            return Result<SalesInvoiceDto>.ValidationFailure("El cliente se encuentra inactivo.");

        var inv = await _repo.GetByIdAsync(_t.TenantId, cmd.Id, ct);
        if (inv is null || inv.BranchId != _b.BranchId)
            return Result<SalesInvoiceDto>.NotFound("Factura no encontrada.");

        // A3 — Atomic Sales Draft Update: toda mutación del agregado (UpdateDraft, Lines+Taxes,
        // Payments, PaymentSchedules y persistencia final) se ejecuta dentro de UNA única
        // transacción usando el mecanismo existente IUnitOfWork.ExecuteInTransactionAsync —
        // mismo patrón que ResolvePurchaseReceptionLinesHandler / CreateInitialAdminHandler.
        // Los DELETE directos (RemoveLinesByInvoiceAsync / RemovePaymentsByInvoiceAsync /
        // RemovePaymentSchedulesByInvoiceAsync) se escriben inmediatamente en BD; si cualquier
        // validación o persistencia posterior falla, ExecuteInTransactionAsync hace rollback
        // completo y el Draft queda exactamente igual que antes. El SaveChangesAsync final lo
        // ejecuta el propio UoW antes del Commit (único punto de persistencia del agregado).
        var outcome = new UpdateSalesDraftOutcome();
        try
        {
            await _unitOfWork.ExecuteInTransactionAsync(
                async token =>
                {
                    var rejection = await ApplyUpdateAsync(cmd, inv, bp, outcome, token);
                    if (rejection is not null)
                        throw new TransactionalRejectionException(rejection);
                },
                ct
            );
        }
        catch (TransactionalRejectionException ex)
        {
            // Rechazo de negocio posterior a una mutación: la transacción ya hizo rollback
            // completo — se propaga el mismo Result que el handler devolvía antes de A3.
            _unitOfWork.ClearChangeTracker();
            return ex.Rejection;
        }
        catch (ArgumentException ex)
        {
            // Reglas de dominio (p.ej. ReplacePaymentSchedule fuera de EnsureDraft): misma
            // traducción a ValidationFailure que antes, ahora con rollback garantizado.
            _unitOfWork.ClearChangeTracker();
            return Result<SalesInvoiceDto>.ValidationFailure(ex.Message);
        }

        return outcome.Success!;
    }

    /// <summary>
    /// Cuerpo original de UpdateSalesDraftHandler, sin cambios funcionales, ejecutado ahora
    /// DENTRO del boundary transaccional de ExecuteInTransactionAsync. Devuelve null cuando la
    /// operación tiene éxito (el UoW hará el único SaveChangesAsync + Commit); devuelve un
    /// Result de rechazo cuando alguna validación falla después de haber mutado el agregado —
    /// ese rechazo se propaga como excepción interna para forzar el rollback completo.
    /// </summary>
    private async Task<Result<SalesInvoiceDto>?> ApplyUpdateAsync(
        UpdateSalesDraftCommand cmd,
        SalesInvoice inv,
        ERP.Domain.MasterData.Entities.BusinessPartner bp,
        UpdateSalesDraftOutcome outcome,
        CancellationToken ct
    )
    {
        // ADR-033, Fase 4: si el PaymentTerm cambia (explícito o por default del nuevo cliente),
        // el cronograma se regenera automático y descarta cualquier personalización previa —
        // se decide más abajo, después de reconstruir líneas (GeneratePaymentSchedule necesita
        // el GrandTotal vigente).
        var paymentTermChanged = false;

        if (cmd.PaymentTermId.HasValue)
        {
            var ptResult = await _ptResolver.ResolveForSaleAsync(
                cmd.CustomerId,
                cmd.PaymentTermId,
                ct
            );
            if (!ptResult.IsSuccess)
                return Result<SalesInvoiceDto>.ValidationFailure(ptResult.Error!);
            var pt = ptResult.Value!;
            paymentTermChanged = pt.Id != inv.PaymentTerm.Id;
            if (paymentTermChanged)
            {
                inv.UpdatePaymentTerm(
                    PaymentTermSnapshot.Create(
                        pt.Id,
                        pt.Name,
                        pt.Installments,
                        pt.DaysBetweenInstallments
                    )
                );
            }
        }
        else if (cmd.CustomerId != inv.CustomerId)
        {
            // Cambio de cliente sin PaymentTermId explícito: intenta el default de la empresa
            // activa para el nuevo cliente (ADR-033, Fase 3c). Sin default válido, se mantiene
            // el PaymentTerm actual del borrador (mismo criterio ya vigente en Compras desde
            // Fase 3b) — el usuario deberá elegir uno explícito si lo necesita. Test explícito
            // (Fase 4) documenta que en ese caso NO se marca ningún default del nuevo cliente y
            // el cronograma manual existente, si lo hay, no se toca.
            var ptResult = await _ptResolver.ResolveForSaleAsync(cmd.CustomerId, null, ct);
            if (ptResult.IsSuccess)
            {
                var pt = ptResult.Value!;
                inv.UpdatePaymentTerm(
                    PaymentTermSnapshot.Create(
                        pt.Id,
                        pt.Name,
                        pt.Installments,
                        pt.DaysBetweenInstallments
                    )
                );
                paymentTermChanged = true;
            }
        }

        var (customerEmail, customerAddress) =
            await ERP.Application.MasterData.Services.BusinessPartnerContactResolver.ResolveAsync(
                _bpContactRepo,
                _bpLocationRepo,
                cmd.CustomerId,
                ct
            );
        var customerSnapshot = CustomerSnapshot.Create(
            bp.Name.LegalName,
            bp.Identification.Number,
            bp.Identification.Type,
            customerEmail,
            customerAddress
        );

        inv.UpdateDraft(
            cmd.CustomerId,
            customerSnapshot,
            cmd.IssueDate,
            _u.UserId,
            dueDate: cmd.DueDate,
            notes: cmd.Notes
        );

        // POS-DISCOUNT-RULES-01: preferencia resuelta UNA vez por request, no por línea.
        var preferences = await _preferences.ResolveAsync(ct);

        // TAX-LINE-SSOT-ICE-IRBPNR-01 (ADR-032 §3.4/§5.1)
        var companyResponsibleCodes =
            await _companyTaxRepo.GetResponsibleSriTaxCategoryCodesAsync(
                _c.CompanyId,
                _t.TenantId,
                ct
            );

        var precision = await _precision.GetEffectiveAsync(ct);
        var linesResult = await SalesLineBuilder.BuildAsync(
            cmd.Lines,
            inv.Id,
            _t.TenantId,
            cmd.CustomerId,
            _itemRepo,
            _tax,
            _pricing,
            _warehouseRepo,
            _costService,
            preferences.SalesPos,
            companyResponsibleCodes,
            precision,
            cmd.FromSalesOrder,
            ct
        );
        if (linesResult.Error is not null)
            return linesResult.Error;

        await _repo.RemoveLinesByInvoiceAsync(inv.Id, linesResult.Lines, ct);
        inv.ReplaceLines(linesResult.Lines, SalesFiscalScale.From(precision), _u.UserId);

        // SALES-PRICING-TRACEABILITY-SNAPSHOT-07B: se refresca en cada Update mientras la
        // factura sigue en Draft (cmd.CustomerId puede haber cambiado) — nunca se toca desde
        // Authorize (SetPreferredPriceListSnapshot exige EnsureDraft).
        var preferredCandidates = await _priceListSelection.ResolveAsync(cmd.CustomerId, ct);
        var preferredCustomerList = preferredCandidates.FirstOrDefault(c =>
            c.Source == PriceListSelectionSource.Customer
        );
        inv.SetPreferredPriceListSnapshot(
            preferredCustomerList?.PriceListId,
            preferredCustomerList?.PriceListName
        );

        // SALES-SETTLEMENT-CREDIT-01 — los pagos se resuelven ANTES que el cronograma: el
        // saldo pendiente (que decide si hace falta cronograma/CxC y de qué tamaño) depende de
        // ellos. Si el comando no trae un nuevo arreglo de Payments, los pagos existentes no
        // cambian, pero igual se recalcula cuánto de ellos es efectivo real (excluye Crédito).
        List<SalesInvoicePayment>? newPaymentItems = null;
        decimal cashApplied;
        if (cmd.Payments is { Count: > 0 })
        {
            var paymentsResult = await SalesPaymentHelper.BuildPaymentsAsync(
                cmd.Payments,
                inv.Id,
                _t.TenantId,
                _c.CompanyId,
                _pmRepo,
                _bankAccountRepo,
                ct
            );
            if (paymentsResult.Error is not null)
                return paymentsResult.Error;
            newPaymentItems = paymentsResult.Items!;
            cashApplied = paymentsResult.CashApplied;
        }
        else
        {
            cashApplied = await SalesPaymentHelper.CalculateCashAppliedAsync(
                inv.Payments,
                _t.TenantId,
                _pmRepo,
                ct
            );
        }

        // B04 — selección de anticipos: una lista (incluso vacía) la reemplaza; null conserva la
        // vigente (UpdateDraft ya la descartó si cambió el cliente). Sin reservar saldo.
        if (cmd.AdvanceApplications is not null)
        {
            IReadOnlyList<(Guid CustomerAdvanceId, decimal Amount)> advanceSelection = [];
            if (cmd.AdvanceApplications.Count > 0)
            {
                var selection = await _advanceSettlement.BuildDraftSelectionAsync(
                    _t.TenantId,
                    cmd.CustomerId,
                    cmd.AdvanceApplications,
                    ct
                );
                if (!selection.IsSuccess)
                    return Result<SalesInvoiceDto>.Failure(selection.Error!, selection.Code);
                advanceSelection = selection.Value!;
            }
            inv.ReplaceAdvanceApplications(advanceSelection, _u.UserId);
        }
        var advanceApplied = inv.AdvanceAppliedAmount;
        if (advanceApplied > 0m && cashApplied + advanceApplied > inv.GrandTotal)
            return Result<SalesInvoiceDto>.ValidationFailure(
                SalesInvoiceCustomerAdvanceHandler.ExceedsTotalMessage
            );

        var settlement = Domain.Modules.Sales.Policies.SalesSettlementPolicy.Calculate(
            inv.GrandTotal,
            cashApplied,
            advanceApplied
        );

        // SALES-PAYMENT-CONDITION-01: preserve the frozen commercial agreement from orders.
        var termLocked = await _creditPolicy.IsPaymentTermLockedAsync(inv.Id, ct);
        if (settlement.IsFullyCovered && !termLocked)
        {
            var cashResult = await _creditPolicy.GetCashFallbackAsync(ct);
            if (!cashResult.IsSuccess)
                return Result<SalesInvoiceDto>.ValidationFailure(cashResult.Error!);
            var cash = cashResult.Value!;
            inv.UpdatePaymentTerm(PaymentTermSnapshot.Create(
                cash.Id, cash.Name, cash.Installments, cash.DaysBetweenInstallments));
            inv.ClearPaymentDueDate();
        }
        else if (!termLocked && !settlement.IsFullyCovered
            && !cmd.PaymentTermId.HasValue && inv.CreditTermDays == 0
            && inv.PaymentTerm.Installments == 1 && inv.PaymentSchedules.Count == 0)
        {
            var customerTerm = await _ptResolver.ResolveForSaleAsync(cmd.CustomerId, null, ct);
            if (customerTerm.IsSuccess && (customerTerm.Value!.TotalDays > 0
                || customerTerm.Value.Installments > 1))
            {
                var term = customerTerm.Value!;
                inv.UpdatePaymentTerm(PaymentTermSnapshot.Create(
                    term.Id, term.Name, term.Installments, term.DaysBetweenInstallments));
                paymentTermChanged = true;
            }
        }

        // ADR-033 / SALES-SETTLEMENT-CREDIT-01 — reglas de regeneración/bloqueo del
        // cronograma, ahora dimensionado por el saldo pendiente, no por el total.
        //
        // SALES-SETTLEMENT-FLOW-ROBUST-01: paridad con CreateSalesDraftHandler — un cronograma
        // (c) o dueDate (b) manual enviado explícitamente en ESTE Update siempre prevalece
        // sobre la regeneración automática por cambio de PaymentTerm/cliente. Antes, la rama
        // `paymentTermChanged` se evaluaba primero y descartaba en silencio el cronograma/
        // dueDate manual que el propio comando traía — divergencia real frente a Create, donde
        // la resolución del PaymentTerm (metadata descriptiva) y la generación del cronograma
        // (cmd.Schedule > cmd.DueDate > auto) son independientes.
        if (settlement.IsFullyCovered)
        {
            // La venta quedó saldada por completo tras esta edición — no debe quedar un
            // cronograma/CxC huérfano por saldo que ya no existe.
            if (inv.PaymentSchedules.Count > 0)
            {
                await _repo.RemovePaymentSchedulesByInvoiceAsync(inv.Id, ct);
                inv.ClearPaymentSchedule();
            }
        }
        else if (cmd.Schedule is { Count: > 0 })
        {
            // El usuario envía un cronograma explícito en este Update — se acepta si es
            // válido (ReplacePaymentSchedule exige que la suma calce con el saldo pendiente
            // vigente, ya recalculado tras ReplaceLines/pagos). Prevalece incluso si además
            // cambió el PaymentTerm/cliente en el mismo comando.
            await _repo.RemovePaymentSchedulesByInvoiceAsync(inv.Id, ct);
            inv.ReplacePaymentSchedule(
                cmd.Schedule.Select(s => (s.InstallmentNumber, s.DueDate, s.Amount, s.Notes))
                    .ToList(),
                settlement.PendingBalance
            );
        }
        else if (cmd.DueDate.HasValue)
        {
            // Fecha de vencimiento manual — cuota única por el saldo pendiente (mismo criterio
            // que CreateSalesDraftHandler). Prevalece incluso si además cambió el PaymentTerm/
            // cliente en el mismo comando, igual que el cronograma explícito arriba.
            await _repo.RemovePaymentSchedulesByInvoiceAsync(inv.Id, ct);
            inv.ReplacePaymentSchedule(
                new List<(int, DateOnly, decimal, string?)>
                {
                    (1, cmd.DueDate.Value, settlement.PendingBalance, null),
                },
                settlement.PendingBalance
            );
        }
        else if (paymentTermChanged)
        {
            // Cambio de condición de pago o de cliente con default válido, sin cronograma/
            // dueDate manual en este comando: regenera automático, descarta cualquier
            // personalización previa.
            await _repo.RemovePaymentSchedulesByInvoiceAsync(inv.Id, ct);
            inv.GeneratePaymentSchedule(settlement.PendingBalance);
        }
        else
        {
            var currentScheduleSum = inv.PaymentSchedules.Sum(s => s.Amount);
            if (currentScheduleSum != settlement.PendingBalance)
            {
                if (inv.IsPaymentScheduleManual)
                    return Result<SalesInvoiceDto>.ValidationFailure(
                        $"El cronograma fue personalizado y el saldo pendiente del documento cambió "
                            + $"(nuevo saldo: {settlement.PendingBalance:F2}, cronograma actual: {currentScheduleSum:F2}). "
                            + "Debe revisar y ajustar el cronograma antes de continuar."
                    );

                if (inv.PaymentSchedules.Count == 0)
                {
                    // No había cronograma (venta antes saldada, ahora queda saldo pendiente):
                    // exige una regla de crédito válida — mismo orden que CreateSalesDraftHandler
                    // (aquí ya se descartaron dueDate/schedule manual arriba; solo queda el
                    // default de empresa, o el PaymentTerm ya vigente en el borrador si es
                    // utilizable).
                    var creditResult = await _creditPolicy.ResolveCompanyOrManualAsync(
                        null,
                        false,
                        ct
                    );
                    if (!creditResult.IsSuccess)
                        return Result<SalesInvoiceDto>.ValidationFailure(creditResult.Error!);

                    if (creditResult.Value is not null)
                        inv.UpdatePaymentTerm(
                            PaymentTermSnapshot.Create(
                                creditResult.Value.Id,
                                creditResult.Value.Name,
                                creditResult.Value.Installments,
                                creditResult.Value.DaysBetweenInstallments
                            )
                        );
                }

                // Cronograma automático: se regenera silenciosamente con el nuevo saldo.
                await _repo.RemovePaymentSchedulesByInvoiceAsync(inv.Id, ct);
                inv.GeneratePaymentSchedule(settlement.PendingBalance);
            }
        }

        if (newPaymentItems is not null)
        {
            await _repo.RemovePaymentsByInvoiceAsync(inv.Id, ct);
            inv.ReplacePayments(newPaymentItems, _u.UserId);
        }

        // Éxito: el SaveChangesAsync único + Commit los ejecuta ExecuteInTransactionAsync
        // después de retornar de esta operación (patrón outcome de ResolvePurchaseReceptionLinesHandler).
        outcome.Success = Result<SalesInvoiceDto>.Success(SalesMapper.ToDto(inv));
        return null;
    }
}

/// <summary>
/// A3 — Canal interno para devolver un <see cref="Result{T}"/> de validación desde dentro de
/// <see cref="IUnitOfWork.ExecuteInTransactionAsync"/> (cuyo delegate solo puede retornar Task):
/// lanzarlo provoca el rollback completo de la transacción y el handler lo traduce de vuelta al
/// Result original. Uso exclusivo de UpdateSalesDraftHandler.
/// </summary>
file sealed class TransactionalRejectionException : Exception
{
    public Result<SalesInvoiceDto> Rejection { get; }

    public TransactionalRejectionException(Result<SalesInvoiceDto> rejection)
        : base(rejection.Error) =>
        Rejection = rejection;
}

public sealed class GetSalesInvoiceByIdHandler
    : IRequestHandler<GetSalesInvoiceByIdQuery, Result<SalesInvoiceDto>>
{
    private readonly ISalesInvoiceRepository _repo;
    private readonly ERP.Domain.Modules.ElectronicDocuments.Interfaces.IElectronicDocumentRepository _edocRepo;
    private readonly ICurrentTenant _t;
    private readonly ICurrentBranch _b;

    public GetSalesInvoiceByIdHandler(
        ISalesInvoiceRepository repo,
        ERP.Domain.Modules.ElectronicDocuments.Interfaces.IElectronicDocumentRepository edocRepo,
        ICurrentTenant t,
        ICurrentBranch b
    )
    {
        _repo = repo;
        _edocRepo = edocRepo;
        _t = t;
        _b = b;
    }

    public async Task<Result<SalesInvoiceDto>> Handle(
        GetSalesInvoiceByIdQuery q,
        CancellationToken ct
    )
    {
        var inv = await _repo.GetByIdAsync(_t.TenantId, q.Id, ct);
        if (inv is null || inv.BranchId != _b.BranchId)
            return Result<SalesInvoiceDto>.NotFound("Factura no encontrada.");

        // Fase 10: ElectronicDocument es la única fuente de verdad del estado electrónico.
        var edoc = await _edocRepo.GetBySourceAsync(_t.TenantId, "Sales", inv.Id, ct);
        return Result<SalesInvoiceDto>.Success(SalesMapper.ToDto(inv, edoc));
    }
}

public sealed class GetSalesInvoiceListHandler
    : IRequestHandler<GetSalesInvoiceListQuery, Result<SalesListResponse>>
{
    private readonly ISalesInvoiceRepository _repo;
    private readonly ERP.Domain.Modules.ElectronicDocuments.Interfaces.IElectronicDocumentRepository _edocRepo;
    private readonly ICurrentTenant _t;

    public GetSalesInvoiceListHandler(
        ISalesInvoiceRepository repo,
        ERP.Domain.Modules.ElectronicDocuments.Interfaces.IElectronicDocumentRepository edocRepo,
        ICurrentTenant t
    )
    {
        _repo = repo;
        _edocRepo = edocRepo;
        _t = t;
    }

    public async Task<Result<SalesListResponse>> Handle(
        GetSalesInvoiceListQuery q,
        CancellationToken ct
    )
    {
        var (items, total) = await _repo.GetPagedAsync(
            _t.TenantId,
            q.Search,
            q.Status,
            q.PageNumber,
            q.PageSize,
            ct
        );
        // SALES-ELECTRONIC-STATUS-CLARITY-01: una sola consulta por página (nunca N+1).
        var electronicStates = await _edocRepo.GetCurrentStatesBySourcesAsync(
            _t.TenantId,
            "Sales",
            items.Select(i => i.Id).ToList(),
            ct
        );
        var dtos = items
            .Select(i => new SalesListDto(
                i.Id,
                i.InvoiceNumber,
                i.IssueDate,
                i.CustomerId,
                i.Customer.Name,
                i.Status.ToString(),
                i.Lines.Count,
                i.GrandTotal,
                i.CreatedAt,
                i.EmissionType.ToString(),
                electronicStates.TryGetValue(i.Id, out var state) ? state.ToString() : "None"
            ))
            .ToList();
        return Result<SalesListResponse>.Success(
            new SalesListResponse(dtos, total, q.PageNumber, q.PageSize)
        );
    }
}

/// <summary>
/// ADR-053 etapa 7 — importes e impuestos de las líneas de una factura en edición, calculados con
/// las mismas reglas que el guardado del borrador (<c>SalesLineBuilder</c> + motor del documento),
/// sin guardar nada ni consumir numeración. Es la única fuente de la previsualización de
/// Facturación; el frontend no calcula importes fiscales.
/// </summary>
/// <param name="CustomerId">Cliente para resolver su lista de precios; opcional mientras se edita.</param>
/// <param name="Lines">Líneas a calcular, en el orden del documento.</param>
/// <param name="InvoiceId">Borrador en edición; solo identifica si proviene de un pedido de venta.</param>
public sealed record CalculateSalesInvoiceQuery(
    Guid? CustomerId,
    List<SalesLineInput> Lines,
    Guid? InvoiceId = null
) : IRequest<Result<SalesOrderCalculationDto>>, IBranchScopedRequest
{
    /// <summary>
    /// PRICING-PRESENTATIONS-01 F4-A — la factura nace de un pedido, cuyos precios se acordaron con la
    /// referencia proporcional: sus líneas conservan esa referencia. Lo decide el servidor (interno: no forma
    /// parte del contrato HTTP), nunca el cliente.
    /// </summary>
    internal bool FromSalesOrder { get; set; }
}

public sealed class CalculateSalesInvoiceValidator : AbstractValidator<CalculateSalesInvoiceQuery>
{
    public CalculateSalesInvoiceValidator()
    {
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Debe incluir al menos una línea.");
        RuleForEach(x => x.Lines)
            .ChildRules(line =>
            {
                line.RuleFor(l => l.Description)
                    .NotEmpty()
                    .MaximumLength(SalesInvoiceDetail.DescriptionMaxLen);
                line.RuleFor(l => l.Quantity).GreaterThan(0);
                line.RuleFor(l => l.UnitPrice).GreaterThanOrEqualTo(0);
                line.RuleFor(l => l.VatCode)
                    .NotEmpty()
                    .WithMessage("El código IVA es obligatorio por línea.");
                line.RuleFor(l => l.DiscountPct).InclusiveBetween(0, 100);
            });
    }
}

public sealed class CalculateSalesInvoiceHandler(
    IItemRepository itemRepo,
    ISriTaxResolver tax,
    IPricingResolver pricing,
    IWarehouseRepository warehouseRepo,
    IAverageCostService costService,
    IOperationalPreferencesResolver preferences,
    ERP.Domain.Modules.Company.Interfaces.ICompanySpecialTaxResponsibilityRepository companyTaxRepo,
    ICompanyPrecisionPolicyProvider precision,
    ICurrentTenant t,
    ICurrentCompany c
) : IRequestHandler<CalculateSalesInvoiceQuery, Result<SalesOrderCalculationDto>>
{
    public async Task<Result<SalesOrderCalculationDto>> Handle(
        CalculateSalesInvoiceQuery q,
        CancellationToken ct
    )
    {
        var salesPos = (await preferences.ResolveAsync(ct)).SalesPos;
        var responsibleCodes = await companyTaxRepo.GetResponsibleSriTaxCategoryCodesAsync(
            c.CompanyId,
            t.TenantId,
            ct
        );
        var policy = await precision.GetEffectiveAsync(ct);
        var built = await SalesLineBuilder.BuildAsync(
            q.Lines,
            Guid.NewGuid(),
            t.TenantId,
            q.CustomerId,
            itemRepo,
            tax,
            pricing,
            warehouseRepo,
            costService,
            salesPos,
            responsibleCodes,
            policy,
            q.FromSalesOrder,
            ct
        );
        if (built.Error is not null)
            return Result<SalesOrderCalculationDto>.ValidationFailure(built.Error.Error!);

        SalesInvoiceDetail.CalculateDocument(built.Lines, SalesFiscalScale.From(policy));
        var amounts = built.Lines.Select(SalesOrderTaxCalculator.AmountsOf).ToList();
        return Result<SalesOrderCalculationDto>.Success(
            new SalesOrderCalculationDto(
                amounts
                    .Select(SalesOrderCalculatedLineDto.From)
                    .ToList(),
                SalesOrderTotals.From(amounts)
            )
        );
    }
}

file static class SalesLineBuilder
{
    public static async Task<LinesBuildResult> BuildAsync(
        List<SalesLineInput> inputs,
        Guid invoiceId,
        Guid tid,
        Guid? customerId,
        IItemRepository itemRepo,
        ISriTaxResolver tax,
        IPricingResolver pricingResolver,
        IWarehouseRepository warehouseRepo,
        IAverageCostService costService,
        SalesPosPreferences salesPosPreferences,
        IReadOnlyCollection<string> companyResponsibleCodes,
        EffectivePrecisionPolicyDto precision,
        bool fromSalesOrder,
        CancellationToken ct
    )
    {
        // SALES-HISTORICAL-PRICING-SNAPSHOT-01: nombre de bodega resuelto UNA vez por bodega
        // distinta usada en el Draft (evita relecturas repetidas cuando varias líneas despachan
        // de la misma bodega) — solo LEE el catálogo, nunca lo modifica.
        var warehouseNameCache = new Dictionary<Guid, string?>();
        var lines = new List<SalesInvoiceDetail>();

        // SALES-CONTEXTUAL-PRICING-DRAFT-06B: una sola llamada batch al Pricing Engine para
        // TODOS los ítems del documento (nunca una por línea — evita N+1 cuando el Draft tiene
        // muchas líneas, incluso repitiendo el mismo ítem con distinta presentación/bodega).
        // Mismo contexto comercial (CustomerId → Customer/CompanyDefault/PVP) que ya usa la
        // lectura de Sales (GetSalesItemPricingQuery/SearchItemsForInvoiceQuery) — Sales sigue
        // sin consultar PriceListCustomer/PriceListItem/PricingRule ni PricingCalculation
        // directamente, todo eso vive en IPricingResolver.
        // PRICING-PRESENTATIONS-01 F4-A: por (ítem, presentación); la unidad base de cada ítem se incluye
        // porque es la referencia proporcional cuando la presentación no tiene precio propio.
        var pricingKeys = inputs
            .Where(l => l.ItemId.HasValue)
            .SelectMany(l => new PresentationPriceKey[]
            {
                new(l.ItemId!.Value),
                new(l.ItemId.Value, fromSalesOrder ? null : l.PackagingLevelId),
            })
            .Distinct()
            .ToList();
        IReadOnlyDictionary<PresentationPriceKey, Result<PresentationPricingResult>> pricingByKey =
            pricingKeys.Count > 0
                ? await pricingResolver.ResolveManyPresentationsAsync(
                    new PresentationPricingBatchContext(pricingKeys, customerId),
                    ct
                )
                : new Dictionary<PresentationPriceKey, Result<PresentationPricingResult>>();

        foreach (var l in inputs)
        {
            // ERP-PRECISION-OPERATIONAL-05B1: único punto donde el precio unitario (automático del
            // Pricing Engine o manual, en Create y Update de borrador y tras un repricing) se
            // normaliza a salesUnitPriceDecimals antes de persistirse en SalesInvoiceDetail.UnitPrice.
            var unitPrice = Math.Round(
                l.UnitPrice,
                precision.SalesUnitPriceDecimals,
                MidpointRounding.AwayFromZero
            );

            // SALES-OPERATIONAL-PRECISION-01: misma regla de escala que la Orden de Venta
            // (SalesLineCommercialRules), con la política de la empresa — se rechaza, no se redondea.
            var scaleError =
                SalesLineCommercialRules.QuantityScaleError(
                    l.Description,
                    l.Quantity,
                    precision.QuantityDecimals
                )
                ?? SalesLineCommercialRules.PercentageScaleError(
                    l.Description,
                    l.DiscountPct,
                    precision.PercentageDecimals
                );
            if (scaleError is not null)
                return new(null!, Result<SalesInvoiceDto>.ValidationFailure(scaleError));

            var discountError = SalesLineCommercialRules.ManualDiscountError(
                l.Description,
                l.DiscountPct,
                salesPosPreferences
            );
            if (discountError is not null)
                return new(null!, Result<SalesInvoiceDto>.ValidationFailure(discountError));

            var vatCode = l.VatCode;
            var iceCode = l.IceCode;
            string? irbpnrCode = null;
            string? snapshotSku = null;
            string? snapshotItemName = null;
            string uomCode = "UNIT";
            string? baseUomCode = null;
            decimal conversionFactor = 1m;
            Guid? packagingLevelId = null;
            Guid? warehouseId = null;
            // SALES-HISTORICAL-PRICING-SNAPSHOT-01: resultado del Pricing Engine para la presentación de esta
            // línea (si el ítem lo resolvió con éxito) — usado más abajo, tras crear la línea, para
            // congelar ListPriceAtSale/PriceListId/PriceListName/PricingSource. Independiente del
            // resultado de la validación de piso de descuento (que solo consume resolvedPrice).
            PresentationPricingResult? pricingResultValue = null;
            bool participatesInInventoryForCost = false;

            if (l.ItemId.HasValue)
            {
                // GetByIdAsync (no GetByIdLightAsync): necesitamos item.PackagingLevels cargado
                // para resolver la presentación — mismo criterio que Purchases (PurchaseLineBuilder).
                var item = await itemRepo.GetByIdAsync(l.ItemId.Value, tid, ct);
                if (item is null)
                    return new(
                        null!,
                        Result<SalesInvoiceDto>.ValidationFailure(
                            $"Línea '{l.Description}': el producto seleccionado ya no existe."
                        )
                    );

                if (!item.IsActive || !item.SaleConfig.IsForSale)
                    return new(
                        null!,
                        Result<SalesInvoiceDto>.ValidationFailure(
                            $"Línea '{l.Description}': el producto '{item.Code.Description}' está inactivo o no está habilitado para venta."
                        )
                    );

                snapshotSku = item.Code.SKU;
                snapshotItemName = item.Code.Description;

                var (packagingSnapshot, packagingError) = SalesLinePackagingResolver.Resolve(
                    item,
                    l.PackagingLevelId,
                    l.Description
                );
                if (packagingError is not null)
                    return new(null!, Result<SalesInvoiceDto>.ValidationFailure(packagingError));

                uomCode = packagingSnapshot!.UomCode;
                baseUomCode = packagingSnapshot.BaseUomCode;
                conversionFactor = packagingSnapshot.ConversionFactor;
                packagingLevelId = packagingSnapshot.PackagingLevelId;

                // Kardex: la bodega de despacho es obligatoria por línea cuando el ítem
                // controla inventario — una misma factura puede despachar de bodegas distintas.
                if (item.ParticipatesInInventory)
                {
                    if (l.WarehouseId is null || l.WarehouseId == Guid.Empty)
                        return new(
                            null!,
                            Result<SalesInvoiceDto>.ValidationFailure(
                                $"Línea '{l.Description}': debe seleccionar la bodega de despacho para este producto."
                            )
                        );
                    warehouseId = l.WarehouseId;
                    participatesInInventoryForCost = true;
                }

                // Configuración Tributaria CLOSED: el Item es la única fuente de verdad —
                // el VatCode/IceCode enviado por el cliente nunca prevalece sobre el ítem.
                vatCode = item.TaxConfig.SaleVatCode ?? vatCode;

                // TAX-LINE-SSOT-ICE-IRBPNR-01 (ADR-032 §3.4/§5.1) — ICE/IRBPNR se calculan SOLO si
                // se cumplen ambas condiciones: (a) el ítem tiene ItemSpecialTaxConfiguration activa
                // para ese impuesto, (b) la empresa está marcada responsable de aplicarlo en ventas.
                // La compra nunca se consulta aquí — Ventas jamás copia impuestos desde Compras.
                (iceCode, irbpnrCode) = SalesItemSpecialTaxCodes.Resolve(
                    item,
                    companyResponsibleCodes
                );

                // Pricing Engine v2 (SSOT del precio de venta) — ya resuelto en batch arriba
                // (una sola llamada para todo el Draft, con el mismo cliente y presentación
                // que usa la lectura de Sales) — aquí solo se consume el resultado
                // para validar el piso de descuento configurado en el maestro del ítem.
                if (
                    pricingByKey.TryGetValue(new(item.Id), out var unitPricing)
                    && unitPricing.IsSuccess
                    && pricingByKey.TryGetValue(
                        new(item.Id, fromSalesOrder ? null : l.PackagingLevelId),
                        out var linePricing
                    )
                    && linePricing.IsSuccess
                )
                {
                    pricingResultValue = linePricing.Value!;
                    // Precio propio de la presentación: es la referencia, sin factor. Si no interviene, se
                    // conserva la proporcional (precio por unidad base redondeado × factor, sin redondear).
                    var independent = pricingResultValue.HasIndependentPrice;
                    var floorError = SalesLineCommercialRules.PriceFloorError(
                        l.Description,
                        unitPrice,
                        independent
                            ? pricingResultValue.NetPresentationPrice
                            : unitPricing.Value!.NetPresentationPrice,
                        independent ? 1m : conversionFactor,
                        item.SaleConfig.MaxDiscountPercent
                    );
                    if (floorError is not null)
                        return new(
                            null!,
                            Result<SalesInvoiceDto>.ValidationFailure(floorError)
                        );
                }
            }

            if (string.IsNullOrWhiteSpace(vatCode))
                return new(
                    null!,
                    Result<SalesInvoiceDto>.ValidationFailure(
                        $"Línea '{l.Description}': código IVA obligatorio. Seleccione un producto con tarifa IVA o indique el código manualmente."
                    )
                );

            var line = SalesInvoiceDetail.Create(
                invoiceId,
                tid,
                l.Description,
                l.Quantity,
                unitPrice,
                vatCode,
                uomCode,
                l.ItemId,
                l.Notes,
                l.DiscountPct,
                iceCode,
                snapshotSku,
                snapshotItemName,
                conversionFactor: conversionFactor,
                warehouseId: warehouseId,
                baseUomCode: baseUomCode,
                packagingLevelId: packagingLevelId
            );

            var taxError = await SalesLineTaxResolver.ResolveTaxesAsync(line, tax, irbpnrCode, ct);
            if (taxError is not null)
                return new(null!, Result<SalesInvoiceDto>.ValidationFailure(taxError));

            // SALES-HISTORICAL-PRICING-SNAPSHOT-01 — snapshot comercial histórico, resuelto con
            // los mismos datos reales ya usados arriba (pricing/costing/bodega vigentes en este
            // instante del Draft) — nunca inventado, nunca recalculado en Authorize (ver
            // AuthorizeSalesInvoiceHandler, que jamás llama SetHistoricalSnapshot).
            string? warehouseName = null;
            if (warehouseId.HasValue)
            {
                if (!warehouseNameCache.TryGetValue(warehouseId.Value, out warehouseName))
                {
                    var warehouse = await warehouseRepo.GetByIdAsync(tid, warehouseId.Value, ct);
                    warehouseName = warehouse?.Name;
                    warehouseNameCache[warehouseId.Value] = warehouseName;
                }
            }

            // Referencia comercial capturada en Draft, no costo operativo definitivo de la venta.
            // Costo: solo lectura de IAverageCostService (Kardex) — 0 significa "sin stock
            // registrado" (ver contrato de ObtenerCostoPromedioAsync), tratado igual que "sin
            // dato" para no persistir un costo cero engañoso.
            decimal? unitCostAtSale = null;
            decimal? totalCostAtSale = null;
            if (participatesInInventoryForCost && l.ItemId.HasValue && warehouseId.HasValue)
            {
                var averageCost = await costService.ObtenerCostoPromedioAsync(
                    tid,
                    l.ItemId.Value,
                    warehouseId.Value,
                    ct
                );
                if (averageCost > 0m)
                {
                    // ERP-PRECISION-OPERATIONAL-05B: costo unitario del snapshot → unitCostDecimals.
                    // totalCostAtSale es derivado y conserva su escala fija (FiscalPrecision.UnitCost).
                    unitCostAtSale = Math.Round(
                        averageCost,
                        precision.UnitCostDecimals,
                        MidpointRounding.AwayFromZero
                    );
                    totalCostAtSale = Math.Round(
                        unitCostAtSale.Value * line.QuantityInBaseUom,
                        FiscalPrecision.UnitCost,
                        MidpointRounding.AwayFromZero
                    );
                }
            }

            // ListPriceAtSale = precio base/lista (BasePrice) resuelto por el Pricing Engine v2 (ya
            // escalado a la unidad vendida) ANTES de cualquier descuento — automático (regla del
            // Pricing Engine) o manual — así como antes de cualquier edición manual del precio
            // facturado. UnitPrice (pricingResultValue) es el precio YA con el descuento de regla
            // aplicado, por lo que NO sirve como ancla de "precio lista" (bug corregido: antes se
            // tomaba UnitPrice, dejando ListPriceAtSale == UnitPrice incluso cuando sí hubo
            // descuento de regla). Con precio propio de la presentación, el ancla es ese precio (el general
            // antes de la regla, o el de la lista, que es final), sin factor.
            decimal? listPriceAtSale = pricingResultValue switch
            {
                null => null,
                { HasIndependentPrice: true } => SalesLineCommercialRules.PresentationUnitPrice(
                    pricingResultValue.GeneralPresentationPrice
                        ?? pricingResultValue.NetPresentationPrice,
                    1m,
                    precision.SalesUnitPriceDecimals
                ),
                _ => SalesLineCommercialRules.PresentationUnitPrice(
                    pricingResultValue.BaseUnitPrice,
                    conversionFactor,
                    precision.SalesUnitPriceDecimals
                ),
            };
            var pricingSource = pricingResultValue switch
            {
                null => null,
                { RuleApplied: { } rule } => rule,
                { HasIndependentPrice: true } => pricingResultValue.Origin.ToString(),
                _ => "BaseSalePrice",
            };

            // DiscountSource/DiscountDescription: el único mecanismo de descuento de línea hoy es
            // manual (l.DiscountPct — ver comentario más arriba, "SalesLineBuilder"); cuando no hay
            // descuento manual pero el precio sí quedó ajustado por una regla del Pricing Engine,
            // se documenta esa regla como el origen (RuleDescription, mismo texto humano que ya
            // usa el buscador de ítems).
            //
            // SALES-INVOICE-FINAL-SEMANTIC-INTEGRITY-01 (Fase 6D) — causa raíz corregida: antes se
            // poblaba DiscountSource=PricingRule solo con pricingResultValue.RuleApplied != null,
            // sin verificar si el precio final REALMENTE bajó frente a ListPriceAtSale. Una regla
            // puede existir en el catálogo (RuleApplied != null) sin producir ninguna rebaja
            // económica real (ej. regla que resuelve al mismo precio de lista) — en ese caso
            // decir "Descuento X% (regla)" es una mentira comercial (bug confirmado con evidencia
            // real de BD: discount_description no vacío con list_price_at_sale == unit_price).
            // effectivePricingDiscount usa la misma precisión de precio unitario (salesUnitPriceDecimals
            // de la política de la empresa, ERP-PRECISION-OPERATIONAL-05B) que ListPriceAtSale/UnitPrice ya usan en este mismo método.
            var effectivePricingDiscount = listPriceAtSale.HasValue
                ? Math.Round(
                    listPriceAtSale.Value - unitPrice,
                    precision.SalesUnitPriceDecimals,
                    MidpointRounding.AwayFromZero
                )
                : 0m;

            string? discountSource = null;
            string? discountDescription = null;
            if (l.DiscountPct > 0)
            {
                discountSource = "Manual";
                discountDescription =
                    $"Descuento manual de {l.DiscountPct:0.##}% aplicado en la línea.";
            }
            else if (pricingResultValue?.RuleApplied is not null && effectivePricingDiscount > 0)
            {
                discountSource = "PricingRule";
                discountDescription = pricingResultValue.RuleDescription;
            }

            line.SetHistoricalSnapshot(
                warehouseName,
                unitCostAtSale,
                totalCostAtSale,
                listPriceAtSale,
                pricingResultValue?.PriceListId,
                pricingResultValue?.PriceListName,
                pricingSource,
                discountSource,
                discountDescription,
                // SALES-PRICING-TRACEABILITY-SNAPSHOT-07B: mapeo a string plano — SalesLineBuilder
                // (capa Application) es el único lugar que puede ver tanto el enum de Pricing
                // (PriceListSelectionSource) como el snapshot de Sales (string?); el dominio de
                // Sales nunca referencia el tipo de Pricing.
                pricingResultValue?.SelectionSource?.ToString()
            );

            lines.Add(line);
        }
        return new(lines, null);
    }

    public sealed record LinesBuildResult(
        List<SalesInvoiceDetail> Lines,
        Result<SalesInvoiceDto>? Error
    );
}

file static class SalesPaymentHelper
{
    public static async Task<PaymentsBuildResult> BuildPaymentsAsync(
        List<SalesPaymentInput> inputs,
        Guid invoiceId,
        Guid tenantId,
        Guid companyId,
        IPaymentMethodRepository pmRepo,
        ERP.Domain.Modules.Finance.Interfaces.ICompanyBankAccountRepository bankAccountRepo,
        CancellationToken ct
    )
    {
        var items = new List<SalesInvoicePayment>();
        var cache = new Dictionary<Guid, PaymentMethod>();

        foreach (var input in inputs)
        {
            if (!cache.TryGetValue(input.PaymentMethodId, out var pm))
            {
                pm = await pmRepo.GetByIdAsync(tenantId, input.PaymentMethodId, ct);
                if (pm is null)
                    return PaymentsBuildResult.Fail(
                        $"Método de pago no encontrado (ID: {input.PaymentMethodId})."
                    );
                if (!pm.IsActive)
                    return PaymentsBuildResult.Fail(
                        $"El método de pago '{pm.Name}' está inactivo."
                    );
                if (pm.RequiresReference && string.IsNullOrWhiteSpace(input.Reference))
                    return PaymentsBuildResult.Fail(
                        $"El método '{pm.Name}' requiere una referencia."
                    );
                cache[pm.Id] = pm;
            }

            // SALES-TRANSFER-BANK-ACCOUNT-01: solo Transferencia acepta/exige TransferDetail con
            // CompanyBankAccountId — un TransferDetail adjunto a cualquier otro método (payload
            // manipulado) se rechaza aquí, nunca se persiste silenciosamente.
            if (
                input.TransferDetail is not null
                && pm.DetailType != PaymentMethodDetailType.Transfer
            )
                return PaymentsBuildResult.Fail(
                    $"El método '{pm.Name}' no admite datos de transferencia bancaria."
                );
            if (pm.DetailType == PaymentMethodDetailType.Transfer)
            {
                if (input.TransferDetail?.CompanyBankAccountId is not { } bankAccountId)
                    return PaymentsBuildResult.Fail(
                        $"El método '{pm.Name}' requiere seleccionar una cuenta bancaria destino."
                    );

                var bankAccount = await bankAccountRepo.GetByIdAsync(tenantId, bankAccountId, ct);
                if (bankAccount is null || bankAccount.CompanyId != companyId)
                    return PaymentsBuildResult.Fail(
                        "La cuenta bancaria seleccionada no existe o no pertenece a esta empresa."
                    );
                if (!bankAccount.IsActive)
                    return PaymentsBuildResult.Fail(
                        "La cuenta bancaria seleccionada está inactiva."
                    );
                if (string.IsNullOrWhiteSpace(input.TransferDetail!.ReceiptNumber))
                    return PaymentsBuildResult.Fail(
                        "El comprobante/referencia de la transferencia es obligatorio."
                    );
                if (input.TransferDetail.TransferDate is null)
                    return PaymentsBuildResult.Fail(
                        "La fecha de operación de la transferencia es obligatoria."
                    );
            }

            var payment = SalesInvoicePayment.Create(
                invoiceId,
                tenantId,
                pm.Id,
                pm.Code,
                pm.Name,
                input.Amount,
                input.Reference
            );

            if (input.CardDetail is not null)
                payment.SetCardDetail(
                    PaymentCardDetail.Create(
                        payment.Id,
                        input.CardDetail.CardBrand,
                        input.CardDetail.CardLastFour,
                        input.CardDetail.BankName,
                        input.CardDetail.AuthorizationCode,
                        input.CardDetail.LotNumber
                    )
                );

            if (input.TransferDetail is not null)
                payment.SetTransferDetail(
                    PaymentTransferDetail.Create(
                        payment.Id,
                        input.TransferDetail.CompanyBankAccountId!.Value,
                        input.TransferDetail.ReceiptNumber ?? string.Empty,
                        input.TransferDetail.TransferDate ?? default
                    )
                );

            if (input.ChequeDetail is not null)
                payment.SetChequeDetail(
                    PaymentChequeDetail.Create(
                        payment.Id,
                        input.ChequeDetail.BankName,
                        input.ChequeDetail.ChequeNumber,
                        input.ChequeDetail.HolderName,
                        input.ChequeDetail.CashDate
                    )
                );

            // POS-CASH-TENDERED-01 — el efectivo entregado es dato operacional del settlement: solo
            // aplica a formas de cobro que mueven el cajón físico, debe cubrir el importe aplicado y
            // jamás modifica Amount (lo aplicado sigue siendo el único importe financiero).
            if (input.TenderedAmount is { } tendered)
            {
                if (!pm.AffectsPhysicalCash)
                    return PaymentsBuildResult.Fail(
                        $"El método '{pm.Name}' no admite efectivo recibido: solo aplica a cobros en efectivo."
                    );
                if (tendered <= 0)
                    return PaymentsBuildResult.Fail("El efectivo recibido debe ser mayor a cero.");
                if (!DecimalScale.Fits(tendered, FiscalPrecision.TaxAmount))
                    return PaymentsBuildResult.Fail(
                        "El efectivo recibido admite como máximo 2 decimales."
                    );
                if (tendered < input.Amount)
                    return PaymentsBuildResult.Fail(
                        $"El efectivo recibido ({tendered:0.00}) no puede ser menor al monto aplicado en '{pm.Name}' ({input.Amount:0.00})."
                    );
                payment.SetTenderedAmount(tendered);
            }

            items.Add(payment);
        }

        var paymentSum = items.Sum(p => p.Amount);
        if (paymentSum < 0)
            return PaymentsBuildResult.Fail("La suma de cobros no puede ser negativa.");

        // SALES-SETTLEMENT-CREDIT-01: el método de pago "Crédito" (IsCreditAllowed) nunca cuenta
        // como dinero recibido — cache[] ya tiene el PaymentMethod resuelto de cada item.
        var cashApplied = items
            .Where(p => !cache[p.PaymentMethodId].IsCreditAllowed)
            .Sum(p => p.Amount);

        return PaymentsBuildResult.Ok(items, cashApplied);
    }

    /// <summary>
    /// SALES-SETTLEMENT-CREDIT-01 — recalcula el efectivo aplicado (excluye método Crédito) a
    /// partir de pagos YA persistidos en el agregado (UpdateSalesDraftHandler cuando el comando no
    /// trae un nuevo arreglo de Payments, es decir, los pagos existentes no cambian pero igual se
    /// necesita el saldo pendiente vigente).
    /// </summary>
    public static async Task<decimal> CalculateCashAppliedAsync(
        IEnumerable<SalesInvoicePayment> payments,
        Guid tenantId,
        IPaymentMethodRepository pmRepo,
        CancellationToken ct
    )
    {
        var cache = new Dictionary<Guid, bool>();
        decimal cashApplied = 0m;
        foreach (var p in payments)
        {
            if (!cache.TryGetValue(p.PaymentMethodId, out var isCreditAllowed))
            {
                var pm = await pmRepo.GetByIdAsync(tenantId, p.PaymentMethodId, ct);
                isCreditAllowed = pm?.IsCreditAllowed == true;
                cache[p.PaymentMethodId] = isCreditAllowed;
            }
            if (!isCreditAllowed)
                cashApplied += p.Amount;
        }
        return cashApplied;
    }

    public sealed record PaymentsBuildResult(
        List<SalesInvoicePayment>? Items,
        decimal CashApplied,
        Result<SalesInvoiceDto>? Error
    )
    {
        public static PaymentsBuildResult Ok(
            List<SalesInvoicePayment> items,
            decimal cashApplied
        ) => new(items, cashApplied, null);

        public static PaymentsBuildResult Fail(string msg) =>
            new(null, 0m, Result<SalesInvoiceDto>.ValidationFailure(msg));
    }
}
