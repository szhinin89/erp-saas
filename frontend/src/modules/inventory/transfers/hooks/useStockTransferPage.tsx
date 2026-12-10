import { useUnsavedChangesGuard } from "../../../../hooks/useUnsavedChangesGuard";
import { useCallback, useEffect, useState } from "react";
import { warehouseService } from "../../warehouses/api/warehouseService";
import type { WarehouseDto } from "../../warehouses/api/warehouseService";
import { stockService } from "../../stock/api/stockService";
import { branchLookupFacade } from "../../../branches/facades/branchLookupFacade";
import type { BranchListItemDto } from "../../../branches/facades/branchLookupFacade";
import {
  stockTransferService,
  type StockTransferDto,
} from "../api/stockTransferService";
import type { StockItemProfile } from "../../components/StockItemPicker";
import { message } from "../../../../lib/messages";
import { readApiErrorMessage, formatApiRequestError } from "../../../lib/apiError";
import { useI18n } from "../../../../i18n/i18n";
import { compareDecimal, type DecimalText } from "../../../../lib/sanitizers";

/**
 * El backend valida stock insuficiente en el dominio (`CurrentStock.ApplyMovement`, compartido
 * por ajustes y transferencias) con un mensaje técnico en inglés ("Insufficient stock") — se
 * traduce aquí al texto claro que pide la pantalla, sin tocar ese dominio compartido (fuera de
 * alcance de esta tarea). Cualquier otro error del backend se muestra vía formatApiRequestError
 * (CRITICAL-CONFIRMATIONS-INVENTORY-ACCOUNTING-05).
 */
function friendlyConfirmError(
  err: unknown,
  t: (key: string, fallback?: string) => string,
): string {
  const raw = readApiErrorMessage(err) ?? "";
  if (raw.toLowerCase().includes("insufficient stock"))
    return t(
      "inventory.transfers.messages.insufficientStock",
      "No hay stock suficiente en la bodega origen.",
    );
  return formatApiRequestError(err, {
    generic: t(
      "inventory.transfers.messages.confirmError",
      "No se pudo confirmar la transferencia. Intente nuevamente.",
    ),
  });
}

export type TransferLine = {
  _key: number;
  productId: string;
  sku: string;
  name: string;
  quantity: number;
  /** Disponible en la bodega origen al momento de agregar la línea — null si no se pudo
   * consultar (no bloquea: el backend sigue siendo la autoridad real al confirmar). */
  availableAtSource: DecimalText | null;
};

/**
 * P1-INVENTORY-WAREHOUSE-TRANSFER-UI-01 — el backend (StockController) solo expone crear
 * (queda en "Draft") y confirmar ("Draft" → "Confirmed"); no hay listado/detalle/cancelación.
 * Este hook refleja exactamente ese contrato: no inventa un tercer estado ni una acción de
 * cancelar contra el servidor (StockTransfer.Cancel() existe en el dominio pero no está
 * expuesto por ningún endpoint) — "Cancelar/limpiar" es puramente un reset del formulario local.
 */
export function useStockTransferPage() {
  const { t } = useI18n();
  const [warehouses, setWarehouses] = useState<WarehouseDto[]>([]);
  const [branches, setBranches] = useState<BranchListItemDto[]>([]);
  const [sourceWarehouseId, setSourceWarehouseId] = useState("");
  const [targetWarehouseId, setTargetWarehouseId] = useState("");
  const [reason, setReason] = useState("");
  const [notes, setNotes] = useState("");
  const [lines, setLines] = useState<TransferLine[]>([]);
  const [lineKey, setLineKey] = useState(1);

  const [transfer, setTransfer] = useState<StockTransferDto | null>(null);
  const [creating, setCreating] = useState(false);
  const [confirming, setConfirming] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [successMessage, setSuccessMessage] = useState<string | null>(null);

  useEffect(() => {
    warehouseService
      .list("active")
      .then(setWarehouses)
      .catch(() => setWarehouses([]));
    branchLookupFacade
      .list("active")
      .then(setBranches)
      .catch(() => setBranches([]));
  }, []);

  const branchNameForWarehouse = useCallback(
    (warehouseId: string | undefined): string | null => {
      const wh = warehouses.find((w) => w.id === warehouseId);
      if (!wh) return null;
      return branches.find((b) => b.id === wh.branchId)?.name ?? null;
    },
    [warehouses, branches],
  );

  const sourceWarehouse = warehouses.find((w) => w.id === sourceWarehouseId);
  const targetWarehouse = warehouses.find((w) => w.id === targetWarehouseId);
  const sameWarehouse =
    !!sourceWarehouseId &&
    !!targetWarehouseId &&
    sourceWarehouseId === targetWarehouseId;

  const totalUnits = lines.reduce((sum, l) => sum + (l.quantity || 0), 0);
  useUnsavedChangesGuard(transfer === null && Boolean(sourceWarehouseId || targetWarehouseId || reason || notes || lines.length));
  const isDraft = transfer !== null && transfer.status === "Draft";
  const isConfirmed = transfer !== null && transfer.status === "Confirmed";
  const formLocked = transfer !== null; // ya se creó — backend no soporta editar un Draft

  const addLine = useCallback(
    async (product: StockItemProfile) => {
      if (lines.some((l) => l.productId === product.id)) {
        message.warning(
          t(
            "inventory.transfers.messages.duplicateProduct",
            "Este producto ya fue agregado. Edite la cantidad en la línea existente.",
          ),
        );
        return;
      }

      let availableAtSource: DecimalText | null = null;
      if (sourceWarehouseId) {
        try {
          const options = await stockService.getWarehouseAvailability(product.id);
          availableAtSource =
            options.find((o) => o.warehouseId === sourceWarehouseId)?.available ?? "0";
        } catch {
          availableAtSource = null;
        }
      }

      setLines((prev) => [
        ...prev,
        {
          _key: lineKey,
          productId: product.id,
          sku: product.sku,
          name: product.name,
          // Una unidad, o lo disponible si es menos de una (nunca cero ni negativo).
          quantity:
            availableAtSource !== null &&
            compareDecimal(availableAtSource, 0) > 0 &&
            compareDecimal(availableAtSource, 1) < 0
              ? Number(availableAtSource)
              : 1,
          availableAtSource,
        },
      ]);
      setLineKey((k) => k + 1);
    },
    [lines, lineKey, sourceWarehouseId, t],
  );

  const updateLineQuantity = useCallback((key: number, quantity: number) => {
    setLines((prev) => prev.map((l) => (l._key === key ? { ...l, quantity } : l)));
  }, []);

  const removeLine = useCallback((key: number) => {
    setLines((prev) => prev.filter((l) => l._key !== key));
  }, []);

  const validate = useCallback((): string | null => {
    if (!sourceWarehouseId)
      return t("inventory.transfers.messages.selectSourceWarehouse", "Seleccione una bodega origen.");
    if (!targetWarehouseId)
      return t("inventory.transfers.messages.selectTargetWarehouse", "Seleccione una bodega destino.");
    if (sourceWarehouseId === targetWarehouseId)
      return t(
        "inventory.transfers.messages.sameWarehouse",
        "La bodega origen y destino no pueden ser la misma.",
      );
    if (lines.length === 0)
      return t("inventory.transfers.messages.addProduct", "Agregue al menos un producto.");
    for (const line of lines) {
      if (line.quantity <= 0)
        return t(
          "inventory.transfers.messages.quantityGreaterThanZero",
          "La cantidad debe ser mayor a cero.",
        );
      if (line.availableAtSource !== null && compareDecimal(line.quantity, line.availableAtSource) > 0)
        return t(
          "inventory.transfers.messages.insufficientStock",
          "No hay stock suficiente en la bodega origen.",
        );
    }
    return null;
  }, [sourceWarehouseId, targetWarehouseId, lines, t]);

  const createTransfer = useCallback(async () => {
    setError(null);
    setSuccessMessage(null);
    const validationError = validate();
    if (validationError) {
      setError(validationError);
      return;
    }
    setCreating(true);
    try {
      const created = await stockTransferService.create({
        sourceWarehouseId,
        targetWarehouseId,
        reason: reason.trim() || null,
        notes: notes.trim() || null,
        lines: lines.map((l) => ({
          productId: l.productId,
          quantity: l.quantity,
          description: `${l.sku} — ${l.name}`,
        })),
      });
      setTransfer(created);
    } catch (err) {
      setError(
        readApiErrorMessage(err) ??
          t(
            "inventory.transfers.messages.createError",
            "No se pudo crear la transferencia. Intente nuevamente.",
          ),
      );
    } finally {
      setCreating(false);
    }
  }, [validate, sourceWarehouseId, targetWarehouseId, reason, notes, lines, t]);

  // CRITICAL-CONFIRMATIONS-INVENTORY-ACCOUNTING-05: mueve stock real entre bodegas y registra
  // movimiento en Kardex — se confirma antes de ejecutar, con resumen de lo que se va a mover.
  // No cambia el payload ni el endpoint existente (stockTransferService.confirm).
  const confirmTransfer = useCallback(async () => {
    if (!transfer || confirming) return;

    const confirmed = await message.confirm({
      title: t("inventory.transfers.confirmModal.title", "Confirmar transferencia"),
      message: (
        <>
          <p className="zh-confirm-message">
            Se moverá stock real entre bodegas y se registrará el movimiento en el Kardex de
            origen y destino — la disponibilidad de cada bodega se actualiza de inmediato. No
            confirmes si los datos no son correctos: esta acción no se puede deshacer.
          </p>
          <p className="zh-confirm-message">
            N.º transferencia: <strong>{transfer.transferNumber}</strong>
            <br />
            Origen: <strong>{sourceWarehouse?.name ?? "—"}</strong>
            <br />
            Destino: <strong>{targetWarehouse?.name ?? "—"}</strong>
            <br />
            Líneas: <strong>{lines.length}</strong>
            <br />
            Total unidades: <strong>{totalUnits}</strong>
            <br />
            Estado actual: <strong>{transfer.status}</strong>
          </p>
        </>
      ),
      variant: "warning",
      confirmLabel: t("inventory.transfers.actions.confirm", "Confirmar transferencia"),
      cancelLabel: t("common.cancel", "Cancelar"),
    });
    if (!confirmed) return;

    setError(null);
    setConfirming(true);
    try {
      const confirmedTransfer = await stockTransferService.confirm(transfer.id);
      setTransfer(confirmedTransfer);
      const successText = t(
        "inventory.transfers.messages.confirmed",
        "Transferencia confirmada correctamente.",
      );
      setSuccessMessage(successText);
      message.success(successText);
    } catch (err) {
      const errorText = friendlyConfirmError(err, t);
      setError(errorText);
      message.error(errorText);
    } finally {
      setConfirming(false);
    }
  }, [transfer, confirming, sourceWarehouse, targetWarehouse, lines.length, totalUnits, t]);

  const resetForm = useCallback(() => {
    setSourceWarehouseId("");
    setTargetWarehouseId("");
    setReason("");
    setNotes("");
    setLines([]);
    setLineKey(1);
    setTransfer(null);
    setError(null);
    setSuccessMessage(null);
  }, []);

  return {
    warehouses,
    sourceWarehouseId,
    setSourceWarehouseId,
    targetWarehouseId,
    setTargetWarehouseId,
    sourceWarehouse,
    targetWarehouse,
    branchNameForWarehouse,
    sameWarehouse,
    reason,
    setReason,
    notes,
    setNotes,
    lines,
    addLine,
    updateLineQuantity,
    removeLine,
    totalUnits,
    transfer,
    isDraft,
    isConfirmed,
    formLocked,
    creating,
    confirming,
    error,
    successMessage,
    createTransfer,
    confirmTransfer,
    resetForm,
  };
}
