using ERP.Application.Common;
using ERP.Application.Modules.Accounting.Continuity;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Payables.UseCases;
using ERP.Application.Modules.Pricing.Services;
using ERP.Application.Modules.Purchases.DTOs;
using ERP.Application.Modules.Purchases.Services;
using ERP.Application.Modules.Retentions.Services;
using ERP.Application.Modules.Retentions.UseCases;
using ERP.Domain.Configuration.Interfaces;
using ERP.Domain.MasterData.Interfaces;
using ERP.Domain.Modules.Inventory.Enums;
using ERP.Domain.Modules.Inventory.Interfaces;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Payables.Enums;
using ERP.Domain.Modules.Purchases.Entities;
using ERP.Domain.Modules.Purchases.Events;
using ERP.Domain.Modules.Purchases.Interfaces;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;

namespace ERP.Application.Modules.Purchases.UseCases;

public sealed record ConfirmScheduleInput(
    int InstallmentNumber,
    DateOnly DueDate,
    decimal Amount,
    string? Notes = null
);

/// <summary>
/// ZH-PURCHASE-RETENTION-CONFIRM-01 — <see cref="Retention"/> es la intención OPCIONAL de emitir la
/// retención dentro de esta misma confirmación (<c>RETENTIONS-MODULE-DESIGN-01</c> decisión 15, mismo
/// contrato que Gastos). <c>null</c> o <c>AppliesRetention == false</c> confirma exactamente igual que
/// antes, sin retención.
/// </summary>
public sealed record ConfirmPurchaseCommand(
    Guid InvoiceId,
    List<ConfirmScheduleInput>? Schedule = null,
    RetentionIntent? Retention = null
) : IRequest<Result<PurchaseInvoiceDto>>, IBranchScopedRequest;

public sealed class ConfirmPurchaseValidator : AbstractValidator<ConfirmPurchaseCommand>
{
    public ConfirmPurchaseValidator()
    {
        RuleFor(x => x.Retention!)
            .SetValidator(new RetentionIntentValidator())
            .When(x => x.Retention is not null);
    }
}

public sealed class ConfirmPurchaseHandler
    : IRequestHandler<ConfirmPurchaseCommand, Result<PurchaseInvoiceDto>>
{
    // PURCHASE-P2-P3-CLEANUP-CLOSE-01 — mismo criterio semántico que el guard equivalente en
    // frontend (purchaseLinePresentation.ts: SUSPICIOUS_PURCHASE_MARGIN_THRESHOLD_PCT), sin
    // compartir archivo físico entre capas — solo el nombre y el valor deben mantenerse alineados.
    private const decimal SuspiciousPurchaseMarginThresholdPct = -50m;

    private readonly IPurchaseInvoiceRepository _repo;
    private readonly IStockRepository _stockRepo;
    private readonly IItemRepository _itemRepo;
    private readonly IWarehouseRepository _whRepo;
    private readonly IPaymentTermRepository _ptRepo;
    private readonly ISriTaxResolver _tax;
    private readonly IAccountingPostingDispatcher _accountingPostings;
    private readonly IPricingResolver _pricingResolver;
    private readonly IAccountsPayableService _payables;
    private readonly ILogger<ConfirmPurchaseHandler> _logger;
    private readonly ICurrentTenant _t;
    private readonly ICurrentCompany _c;
    private readonly ICurrentBranch _b;
    private readonly ICurrentUser _u;
    private readonly IOperationalPreferencesResolver _preferences;
    private readonly ICompanyPrecisionPolicyProvider _precision;
    private readonly IPurchaseXmlConfirmationGuard _xmlGuard;
    private readonly IRetentionIssuer _retentionIssuer;
    private readonly IRetentionElectronicTransmission _retentionTransmission;
    private readonly IUnitOfWork _unitOfWork;

    public ConfirmPurchaseHandler(
        IPurchaseInvoiceRepository repo,
        IStockRepository stockRepo,
        IItemRepository itemRepo,
        IWarehouseRepository whRepo,
        IPaymentTermRepository ptRepo,
        ISriTaxResolver tax,
        IAccountingPostingDispatcher accountingPostings,
        IPricingResolver pricingResolver,
        IAccountsPayableService payables,
        ILogger<ConfirmPurchaseHandler> logger,
        ICurrentTenant t,
        ICurrentCompany c,
        ICurrentBranch b,
        ICurrentUser u,
        IOperationalPreferencesResolver preferences,
        ICompanyPrecisionPolicyProvider precision,
        IPurchaseXmlConfirmationGuard xmlGuard,
        IRetentionIssuer retentionIssuer,
        IRetentionElectronicTransmission retentionTransmission,
        IUnitOfWork unitOfWork
    )
    {
        _retentionTransmission = retentionTransmission;
        _unitOfWork = unitOfWork;
        _precision = precision;
        _xmlGuard = xmlGuard;
        _retentionIssuer = retentionIssuer;
        _repo = repo;
        _stockRepo = stockRepo;
        _itemRepo = itemRepo;
        _whRepo = whRepo;
        _ptRepo = ptRepo;
        _tax = tax;
        _accountingPostings = accountingPostings;
        _pricingResolver = pricingResolver;
        _payables = payables;
        _logger = logger;
        _t = t;
        _c = c;
        _b = b;
        _u = u;
        _preferences = preferences;
    }

    public async Task<Result<PurchaseInvoiceDto>> Handle(
        ConfirmPurchaseCommand cmd,
        CancellationToken ct
    )
    {
        // Include the immediate schedule DELETE, before inventory acquires its resource locks.
        await _unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var result = await ConfirmAsync(cmd, ct);
            if (!result.IsSuccess)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                _unitOfWork.ClearChangeTracker();
            }
            return result;
        }
        catch
        {
            await _unitOfWork.RollbackAsync(CancellationToken.None);
            _unitOfWork.ClearChangeTracker();
            throw;
        }
    }

    private async Task<Result<PurchaseInvoiceDto>> ConfirmAsync(
        ConfirmPurchaseCommand cmd,
        CancellationToken ct
    )
    {
        var tid = _t.TenantId;
        var cid = _c.CompanyId;
        var uid = _u.UserId;

        var inv = await _repo.GetByIdAsync(tid, cmd.InvoiceId, ct);
        if (inv is null || inv.BranchId != _b.BranchId)
            return Result<PurchaseInvoiceDto>.NotFound("Compra no encontrada.");
        // ERP-PRECISION-OPERATIONAL-05B: LandedUnitCost se recalcula con unitCostDecimals de la política.
        var precision = await _precision.GetEffectiveAsync(ct);
        inv.ApplyUnitCostPrecision(precision.UnitCostDecimals);

        if (inv.Status != ERP.Domain.Modules.Purchases.Enums.PurchaseStatus.Draft)
            return Result<PurchaseInvoiceDto>.ValidationFailure("Esta compra ya fue confirmada.");

        // ── Validar que la condición de pago del borrador siga activa (ADR-033, Fase 2 P1) ──
        // El snapshot congelado en el borrador (inv.PaymentTermId) no refleja cambios posteriores
        // en el catálogo — si la condición fue desactivada después de crear el borrador, no debe
        // confirmarse silenciosamente. El usuario debe editar el borrador con una condición activa.
        var pt = await _ptRepo.GetByIdAsync(tid, inv.PaymentTermId, ct);
        if (pt is null || !pt.IsActive)
            return Result<PurchaseInvoiceDto>.ValidationFailure(
                "La condición de pago de esta compra fue desactivada. Edite el borrador y "
                    + "seleccione una condición de pago activa antes de confirmar."
            );

        // CONFIG-DYNAMIC-OPERATIONS-02 (purchases.allow_confirm_without_reception_xml): si está
        // desactivada, exige que al menos una línea provenga de Recepción Electrónica
        // (PurchaseReceptionLineId) antes de poder confirmar — no reemplaza ni afloja el guard de
        // presentación de STEP 0a (ese sigue aplicando por línea, aquí solo se exige que exista
        // al menos un vínculo con recepción).
        var preferences = await _preferences.ResolveAsync(ct);
        if (
            !preferences.Purchases.AllowConfirmWithoutReceptionXml
            && !inv.Lines.Any(l => l.PurchaseReceptionLineId.HasValue)
        )
            return Result<PurchaseInvoiceDto>.ValidationFailure(
                "Esta empresa requiere un documento de recepción XML/TXT vinculado para confirmar la compra."
            );

        // ── STEP 0: Guard bodega↔sucursal (PURCHASE-WAREHOUSE-BRANCH-GUARD-01) ──
        // Defensa en profundidad: aunque Create/UpdatePurchaseDraft ya validan esto al guardar,
        // un borrador persistido antes de este guard (o alterado fuera del flujo normal) no debe
        // poder confirmarse con una bodega de otra sucursal.
        foreach (var line in inv.Lines)
        {
            var warehouseId = line.WarehouseId ?? inv.GlobalWarehouseId;
            if (warehouseId is null)
                continue;

            var whCheck = await WarehouseBranchGuard.ValidateAsync(
                _whRepo,
                tid,
                warehouseId.Value,
                inv.BranchId,
                ct
            );
            if (whCheck.Error is not null)
                return whCheck.Error;
        }

        // ── STEP 0a: Guard de presentación en compras XML ───────────────
        // Las líneas provenientes de Recepción Electrónica impactan inventario y auditoría fiscal.
        // Para ítems físicos inventariables, el factor debe venir de una presentación explícita
        // (incluida la unidad base x1); nunca se acepta factor 1 implícito por falta de configuración.
        foreach (var line in inv.Lines.Where(l => l.PurchaseReceptionLineId.HasValue))
        {
            if (line.ItemId is not { } itemId)
                return Result<PurchaseInvoiceDto>.ValidationFailure(
                    $"La línea XML '{line.Description}' no tiene ítem vinculado."
                );

            var item = await _itemRepo.GetByIdAsync(itemId, tid, ct);
            if (item is null)
                return Result<PurchaseInvoiceDto>.ValidationFailure(
                    $"La línea XML '{line.Description}' referencia un ítem inexistente."
                );

            if (item.ParticipatesInInventory && line.PackagingLevelId is null)
                return Result<PurchaseInvoiceDto>.ValidationFailure(
                    $"La línea XML '{line.Description}' corresponde a un ítem inventariable sin presentación vinculada. "
                        + "Asocie el código de proveedor a la presentación correcta antes de confirmar."
                );
        }

        var operationalItems = new Dictionary<Guid, ERP.Domain.Modules.Items.Entities.Item>();
        foreach (var line in inv.Lines.Where(l => l.ItemId.HasValue))
        {
            var item = await _itemRepo.GetByIdLightAsync(line.ItemId!.Value, tid, ct);
            if (item is null || item.CompanyId != cid)
                return Result<PurchaseInvoiceDto>.ValidationFailure("El ítem no pertenece a esta empresa.");
            operationalItems[item.Id] = item;
            if (item.ParticipatesInInventory && (line.WarehouseId ?? inv.GlobalWarehouseId) is null)
                return Result<PurchaseInvoiceDto>.ValidationFailure($"El producto '{line.Description}' requiere bodega.");
            if (!item.ParticipatesInInventory && line.WarehouseId.HasValue)
                return Result<PurchaseInvoiceDto>.ValidationFailure($"El servicio '{line.Description}' no admite bodega.");
        }

        // ── STEP 1: Recalcular impuestos con nombres ────────────────────
        foreach (var line in inv.Lines)
        {
            var taxError = await PurchaseTaxHelper.ResolveTaxesAsync(line, _tax, ct);
            if (taxError is not null)
                return taxError;
        }
        var xmlError = await _xmlGuard.ValidateAsync(inv, ct);
        if (xmlError is not null)
            return Result<PurchaseInvoiceDto>.ValidationFailure(
                xmlError,
                "PURCHASE_XML_RECONCILIATION_REQUIRED"
            );

        // Preserve the reviewed allocations, including lines deliberately excluded from freight.

        // ── STEP 1b: Guard de presentación/costo sospechoso (PURCHASE-BACKEND-SUSPICIOUS-PACKAGING-COST-GUARD-01) ──
        // Defensa en profundidad del guard equivalente en frontend
        // (PURCHASE-LINE-PACKAGING-SUSPICIOUS-COST-GUARD-01): una presentación de proveedor mal
        // configurada (ej. factor de conversión incorrecto) puede dejar LandedUnitCost muy por
        // encima del precio de venta vigente. Confirmar así arrastra ese costo erróneo a
        // StockMovement/Kardex/costo promedio de forma irreversible, así que se bloquea aquí,
        // antes de STEP 2 (Confirm/FreezeCosts) y de STEP 3 (movimientos de inventario).
        // ADR-054 — el margen se evalúa sobre el costo inventariable definitivo (incluye ICE/IRBPNR
        // no recuperables de la línea), el mismo que congelará STEP 2 para un ítem inventariable.
        foreach (var line in inv.Lines)
        {
            if (line.ItemId is not { } marginItemId)
                continue;

            var marginItem = await _itemRepo.GetByIdLightAsync(marginItemId, tid, ct);
            if (marginItem is null || !marginItem.ParticipatesInInventory)
                continue;
            var inventoriableUnitCost = line.InventoriableCostsOf(true).LandedUnitCost;
            if (inventoriableUnitCost <= 0)
                continue;

            var pricingResult = await _pricingResolver.ResolveAsync(marginItemId, ct: ct);
            if (!pricingResult.IsSuccess || pricingResult.Value is null)
                continue;

            var salePrice = pricingResult.Value.UnitPrice;
            if (salePrice <= 0)
                continue;

            var marginPct = (salePrice - inventoriableUnitCost) / salePrice * 100m;
            if (marginPct < SuspiciousPurchaseMarginThresholdPct)
                return Result<PurchaseInvoiceDto>.ValidationFailure(
                    $"No se puede confirmar la compra. La línea '{line.Description}' tiene una "
                        + $"presentación/costo sospechoso: costo unitario {inventoriableUnitCost:0.####}, "
                        + $"precio de venta {salePrice:0.####}, margen {marginPct:0.##}%. "
                        + "Revise la presentación del proveedor antes de confirmar."
                );
        }

        // ── STEP 2: Confirmar (cambia estado, valida invariantes, congela costos) ─
        inv.Confirm(
            uid,
            // ADR-054 — mismo criterio que la entrada de inventario de STEP 3.
            operationalItems.Where(p => p.Value.ParticipatesInInventory).Select(p => p.Key).ToHashSet(),
            operationalItems.ToDictionary(p => p.Key, p => p.Value.Nature)
        );

        // PURCHASES-INVENTORY-POSTING-GUARD-01: preparar los mismos tramos que se enviarán al
        // Kardex, antes de borrar cuotas o registrar cualquier efecto económico.
        var entryAmounts = new Dictionary<Guid, decimal>();
        var inventoriedCost = 0m;
        var inventoriedAmount = 0m;
        foreach (var line in inv.Lines.OrderBy(l => l.SortOrder))
        {
            if (line.ItemId is not { } itemId || !operationalItems[itemId].ParticipatesInInventory)
                continue;
            inventoriedCost += line.TotalLineCost;
            var entryAmount = Math.Round(inventoriedCost, precision.AccountingDecimals,
                MidpointRounding.AwayFromZero) - inventoriedAmount;
            inventoriedAmount += entryAmount;
            entryAmounts.Add(line.Id, entryAmount);
        }
        var confirmed = inv.DomainEvents.OfType<PurchaseInvoiceConfirmedEvent>().Single();
        // Componentes del evento que la regla vigente InvoiceReceived carga a Inventario.
        var inventoryPostingAmount = Math.Round(confirmed.CostSubtotal, precision.AccountingDecimals,
            MidpointRounding.AwayFromZero) + confirmed.TotalIce + confirmed.TotalIrbpnr;
        if (inventoryPostingAmount != inventoriedAmount)
        {
            var responsibleLines = inv.Lines.Where(l => !entryAmounts.ContainsKey(l.Id))
                .Where(l => l.TotalLineCost != 0m || l.NonRecoverableTaxAmount != 0m)
                .Select(l => $"Línea {l.SortOrder} '{l.Description}' ({l.Id}): costo {l.TotalLineCost}, "
                    + $"ICE {l.IceAmount:F2}, IRBPNR {l.IrbpnrAmount:F2}");
            return Result<PurchaseInvoiceDto>.ValidationFailure(
                $"No se puede confirmar: Inventario contable {inventoryPostingAmount:F2} y entradas de Kardex "
                + $"{inventoriedAmount:F2} difieren en {inventoryPostingAmount - inventoriedAmount:F2}. "
                + string.Join("; ", responsibleLines)
                + ". Revise las distribuciones de costos. La compra no admite importes sin entrada de inventario; "
                + "el registro de una factura mixta con gasto del período no está soportado.");
        }

        // ── STEP 2b: Generar calendario de pagos ────────────────────────
        // PURCHASE-DRAFT-RECOVERY F2 — prioridad: cronograma enviado > cronograma manual guardado
        // en el borrador (solo si sigue cuadrando con el total; nunca se ajusta en silencio) >
        // generado desde la condición de pago. Se resuelve en memoria ANTES de borrar con SQL las
        // cuotas persistidas: un rechazo no debe destruir el cronograma guardado del borrador.
        try
        {
            if (cmd.Schedule is { Count: > 0 })
            {
                inv.ReplacePaymentSchedule(
                    cmd.Schedule.Select(s => (s.InstallmentNumber, s.DueDate, s.Amount, s.Notes))
                        .ToList()
                );
            }
            else if (inv.PaymentSchedules.Count > 0)
            {
                if (!inv.PaymentScheduleMatchesTotal())
                    return Result<PurchaseInvoiceDto>.ValidationFailure(
                        $"Las cuotas guardadas en el borrador ({inv.PaymentSchedules.Sum(s => s.Amount):F2}) "
                            + $"no coinciden con el total de la compra ({inv.GrandTotal:F2}) o vencen antes de la emisión. "
                            + "Regenere o corrija las cuotas, guarde el borrador y vuelva a confirmar."
                    );
            }
            else
            {
                inv.GeneratePaymentSchedule();
            }
            inv.ValidatePaymentScheduleCondition();
        }
        catch (ArgumentException ex)
        {
            _logger.LogWarning(
                "Payment schedule rejected for invoice {InvoiceId}: {Reason}",
                cmd.InvoiceId,
                ex.Message
            );
            return Result<PurchaseInvoiceDto>.ValidationFailure(ex.Message);
        }
        await _repo.ClearScheduleTrackingAsync(inv.Id, ct);
        _repo.ReattachSchedulesAsAdded(inv);

        // ── STEP 3: Movimientos de inventario ───────────────────────────
        // INVENTORY-V1-B4: el importe de cada entrada es el tramo monetario (AccountingDecimals) del
        // acumulado de TotalLineCost en el orden persistido de las líneas: la suma de las entradas es
        // exactamente el costo inventariable contabilizado y el residuo de las asignaciones a 6
        // decimales queda en la línea donde el acumulado cruza el centavo.
        foreach (var line in inv.Lines.OrderBy(l => l.SortOrder))
        {
            if (line.ItemId is null)
                continue;
            if (!operationalItems[line.ItemId.Value].ParticipatesInInventory)
                continue;
            var warehouseId = line.WarehouseId ?? inv.GlobalWarehouseId;
            if (warehouseId is null)
                continue;

            if (!line.IsFrozen)
            {
                _logger.LogError(
                    "Attempted stock posting with unfrozen line {LineId} on invoice {InvoiceId}",
                    line.Id,
                    inv.Id
                );
                return Result<PurchaseInvoiceDto>.ValidationFailure(
                    "Error interno: no se puede registrar inventario con costos no congelados."
                );
            }

            await _stockRepo.AppendMovementAsync(
                tid,
                cid,
                line.ItemId.Value,
                warehouseId.Value,
                StockMovementType.PurchaseEntry,
                line.QuantityInBaseUom,
                line.BaseUomCode,
                inv.IssueDate,
                inv.InvoiceNumber,
                inv.Id,
                "PurchaseInvoice",
                uid,
                line.LandedUnitCost,
                cancellationToken: ct,
                sourceDocLineId: line.Id,
                // Nunca cantidad × LandedUnitCost: LandedUnitCost es solo el costo unitario.
                totalCost: entryAmounts[line.Id]
            );
        }

        // ── STEP 4: Cuenta por pagar (PAYABLES-PURCHASE-MIGRATION-10) ────
        // AccountsPayable reemplaza a PurchasePayable — única fuente de saldo/CxP, ver
        // AccountsPayable.cs. StageFromOriginAsync solo deja la CxP en staging (nunca comitea por
        // su cuenta): se persiste atómicamente junto con el resto de la confirmación en el
        // SaveChangesWithSequenceRetryAsync de STEP 7 (mismo criterio transaccional que el
        // PurchasePayable original, que tampoco comiteaba por separado — _repo.TrackPayable solo
        // agregaba al ChangeTracker). Un fallo aquí (p. ej. cronograma inválido) aborta la
        // confirmación completa — "hardening": nunca un warning silencioso para CxP obligatoria.
        ERP.Domain.Modules.Payables.Entities.AccountsPayable? payable = null;
        if (inv.GrandTotal > 0)
        {
            try
            {
                payable = await _payables.StageFromOriginAsync(
                    new CreateAccountsPayableFromOriginRequest(
                        tid,
                        cid,
                        inv.BranchId,
                        inv.SupplierId,
                        AccountsPayableOriginType.PurchaseInvoice,
                        inv.Id,
                        inv.DocTypeCode,
                        inv.InvoiceNumber,
                        inv.IssueDate,
                        inv.IssueDate,
                        inv.PaymentSchedules.Select(s => new AccountsPayableInstallmentInput(
                                s.InstallmentNumber,
                                s.DueDate,
                                s.Amount
                            ))
                            .ToList()
                    ),
                    uid,
                    ct
                );
            }
            catch (ArgumentException ex)
            {
                _logger.LogWarning(
                    ex,
                    "No se pudo generar la cuenta por pagar para la compra {InvoiceId}: {Reason}",
                    inv.Id,
                    ex.Message
                );
                return Result<PurchaseInvoiceDto>.ValidationFailure(ex.Message);
            }
        }

        // ── STEP 4b: Retención (ZH-PURCHASE-RETENTION-CONFIRM-01) ───────
        // RETENTIONS-MODULE-DESIGN-01 decisión 15: si el usuario la pidió, la retención se emite
        // AQUÍ, dentro de la misma unidad de trabajo que la compra, el inventario y la CxP — mismo
        // núcleo que Gastos (IRetentionIssuer: unicidad por origen, revalidación de elegibilidad con
        // IRetentionEligibilityService, secuencia "07" vía CaptureNextAsync, Issue; solo staging) y
        // ApplyRetention sobre la CxP recién creada, antes del SaveChanges único de STEP 7. El
        // asiento Retentions/DocumentIssued se dispara en ese mismo SaveChanges (traductor estricto).
        // Cualquier fallo retorna sin persistir: la compra sigue en Draft, sin CxP ni retención.
        Guid? issuedRetentionId = null;
        if (cmd.Retention is { AppliesRetention: true } retention)
        {
            var (retentionError, retentionId) = await IssueRetentionAsync(
                inv,
                payable,
                retention,
                uid,
                ct
            );
            if (retentionError is not null)
                return retentionError;
            issuedRetentionId = retentionId;
        }

        // ── STEP 5: Actualizar precio base del ítem (SSOT, Motor de Pricing) ──
        // Item.BaseSalePrice es la única fuente de verdad del precio — el PVP confirmado
        // en la compra se escribe ahí directamente, nunca como override de PriceList/PricingRule.
        foreach (var line in inv.Lines)
        {
            if (line.ItemId is null || line.SnapshotItemPvp <= 0)
                continue;

            var item = await _itemRepo.GetByIdLightAsync(line.ItemId.Value, tid, ct);
            if (item is null || item.BaseSalePrice == line.SnapshotItemPvp)
                continue;

            var oldPvp = item.BaseSalePrice ?? 0m;
            inv.RecordConfirmedItemPvpUpdate(item.Id, oldPvp, line.SnapshotItemPvp);
            item.UpdateBaseSalePrice(line.SnapshotItemPvp, uid);
        }

        // ── STEP 6: Comunicación futura ─────────────────────────────────
        var comm = PurchaseCommunication.Create(
            tid,
            cid,
            inv.Id,
            $"Seguimiento compra {inv.InvoiceNumber}",
            uid,
            $"Compra confirmada el {DateTime.UtcNow:yyyy-MM-dd}. Verificar recepción de mercadería."
        );
        _repo.TrackCommunication(comm);

        // ── STEP 7: Persistir (transacción atómica vía EF SaveChanges) ──
        // La auditoría de "purchase.confirmed" y "pvp.confirmed.update" se registra
        // automáticamente vía PurchaseInvoiceAuditHandler/PurchaseLinePvpAuditHandler,
        // disparados por los domain events levantados en inv.Confirm() e
        // inv.RecordConfirmedItemPvpUpdate() dentro de este mismo SaveChangesAsync.
        _logger.LogInformation(
            "Confirming purchase {InvoiceNumber} ({InvoiceId}) for tenant {TenantId}. Lines: {LineCount}, Total: {GrandTotal}",
            inv.InvoiceNumber,
            inv.Id,
            tid,
            inv.Lines.Count,
            inv.GrandTotal
        );

        // ACCOUNTING-CONTINUITY-01: compra, Kardex, CxP y retención se comitean junto con sus
        // obligaciones contables durables (Pending). Un error contable ya no revierte la compra:
        // el intento inicial ocurre después del commit y queda Posted o Failed.
        await _stockRepo.SaveChangesWithSequenceRetryAsync(ct);
        await _unitOfWork.CommitAsync(ct);
        await _accountingPostings.DispatchPendingAsync(ct);

        _logger.LogInformation(
            "Purchase {InvoiceNumber} ({InvoiceId}) confirmed successfully",
            inv.InvoiceNumber,
            inv.Id
        );

        // ── STEP 8: Transmisión electrónica de la retención (ZH-RETENTION-ELECTRONIC-LIFECYCLE-01A) ──
        // DESPUÉS del commit de STEP 7 — nunca dentro de la transacción de compra/inventario/CxP/
        // contabilidad (SOAP no sostiene locks). Mismo patrón que Ventas (AuthorizeSalesHandler).
        // Un fallo aquí no afecta la compra ya confirmada: el job de recuperación lo retoma.
        if (issuedRetentionId is Guid startRetentionId)
            await _retentionTransmission.StartAsync(tid, cid, startRetentionId, uid, ct);

        return Result<PurchaseInvoiceDto>.Success(PurchaseMapper.ToDto(inv));
    }

    /// <summary>
    /// STEP 4b — emite la retención (staging) y la aplica a la CxP en staging. Devuelve el error a
    /// propagar, o <c>null</c> si quedó lista para persistirse junto con la confirmación.
    /// </summary>
    private async Task<(Result<PurchaseInvoiceDto>? Error, Guid RetentionId)> IssueRetentionAsync(
        PurchaseInvoice inv,
        ERP.Domain.Modules.Payables.Entities.AccountsPayable? payable,
        RetentionIntent retention,
        Guid uid,
        CancellationToken ct
    )
    {
        var issued = await _retentionIssuer.IssueAsync(
            PurchaseRetentionSource.From(inv),
            new RetentionIssueRequest(
                _t.TenantId,
                _c.CompanyId,
                inv.BranchId,
                uid,
                retention.EmissionPointId!.Value,
                retention.IssueDate!.Value,
                retention.Lines!
            ),
            ct
        );
        if (!issued.IsSuccess)
            return (Result<PurchaseInvoiceDto>.Failure(issued.Error!, issued.Code), Guid.Empty);

        var retentionId = issued.Value!.Id;
        var retained = issued.Value.TotalRetained;
        if (retained <= 0)
            return (null, retentionId);

        // Sin CxP (compra de total cero) no hay saldo que netear: una retención emitida sin efecto
        // financiero real se rechaza en vez de persistirse.
        if (payable is null)
            return (
                Result<PurchaseInvoiceDto>.ValidationFailure(
                    "La compra no genera cuenta por pagar. No se puede aplicar la retención financieramente."
                ),
                Guid.Empty
            );

        try
        {
            payable.ApplyRetention(retained, uid);
        }
        catch (ArgumentException ex)
        {
            return (Result<PurchaseInvoiceDto>.ValidationFailure(ex.Message), Guid.Empty);
        }
        catch (ERP.Domain.Exceptions.DomainRuleViolationException ex)
        {
            return (Result<PurchaseInvoiceDto>.FromDomainRule(ex), Guid.Empty);
        }

        return (null, retentionId);
    }
}
