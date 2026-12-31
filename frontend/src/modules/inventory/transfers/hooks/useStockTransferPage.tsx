import { useUnsavedChangesGuard } from "../../../../hooks/useUnsavedChangesGuard";
import { useCallback, useEffect, useRef, useState } from "react";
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
import { buildItemLineDescription } from "../../../../lib/itemLimits";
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

/**
 * INVENTORY-AVAILABILITY-SSOT-03 — saldo de una línea en la bodega origen, siempre asociado a la
 * bodega consultada. `unknown` = ausencia en la respuesta, error o sin origen: nunca equivale a 0.
 * Informativo: el backend sigue siendo la autoridad real al confirmar.
 */
export type SourceAvailability =
  | { status: "loading"; warehouseId: string }
  | { status: "known"; warehouseId: string; available: DecimalText }
  | { status: "unknown"; warehouseId: string | null };

export type TransferLine = {
  _key: number;
  productId: string;
  sku: string;
  name: string;
  /** Unidad base del ítem, tal como la entregó el buscador de stock. */
  baseUomCode: string;
  quantity: number;
  sourceAvailability: SourceAvailability;
};

/** Saldo conocido de la línea solo si corresponde a la bodega origen vigente; si no, null. */
export function knownSourceAvailable(line: TransferLine, sourceWarehouseId: string): DecimalText | null {
  const availability = line.sourceAvailability;
  return availability.status === "known" && availability.warehouseId === sourceWarehouseId
    ? availability.available
    : null;
}

/** Disponibilidad del producto en la bodega indicada (endpoint vigente, lector único en backend). */
async function readSourceAvailability(
  productId: string,
  warehouseId: string,
): Promise<SourceAvailability> {
  try {
    const options = await stockService.getWarehouseAvailability(productId);
    const found = options.find((o) => o.warehouseId === warehouseId);
    return found
      ? { status: "known", warehouseId, available: found.available }
      : { status: "unknown", warehouseId };
  } catch {
    return { status: "unknown", warehouseId };
  }
}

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
  const [sourceWarehouseId, setSourceWarehouseIdState] = useState("");
  const [targetWarehouseId, setTargetWarehouseIdState] = useState("");
  const [reason, setReasonState] = useState("");
  const [notes, setNotesState] = useState("");
  const [lines, setLines] = useState<TransferLine[]>([]);
  // Incorporaciones en curso (reactivo, para deshabilitar Crear) y bloqueo síncrono de edición
  // desde que empieza la creación: lo enviado es exactamente lo que queda en pantalla.
  const [pendingAdds, setPendingAdds] = useState(0);
  const editLockRef = useRef(false);
  // Copias síncronas para decidir entre llamadas concurrentes (antes de que React re-renderice).
  const linesRef = useRef<TransferLine[]>([]);
  const sourceRef = useRef("");
  const nextKeyRef = useRef(1);
  const pendingProductsRef = useRef(new Set<string>());
  // Una respuesta solo se aplica si su época sigue vigente: el formulario (reset/cierre) y el origen.
  const formEpochRef = useRef(0);
  const sourceEpochRef = useRef(0);

  const commitLines = useCallback((update: (prev: TransferLine[]) => TransferLine[]) => {
    linesRef.current = update(linesRef.current);
    setLines(linesRef.current);
  }, []);

  const syncPendingAdds = useCallback(() => setPendingAdds(pendingProductsRef.current.size), []);

  const setTargetWarehouseId = useCallback((id: string) => {
    if (!editLockRef.current) setTargetWarehouseIdState(id);
  }, []);
  const setReason = useCallback((value: string) => {
    if (!editLockRef.current) setReasonState(value);
  }, []);
  const setNotes = useCallback((value: string) => {
    if (!editLockRef.current) setNotesState(value);
  }, []);

  useEffect(() => {
    const epochs = formEpochRef;
    return () => {
      epochs.current += 1;
    };
  }, []);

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
  /** Edición bloqueada: transferencia creada o creación en curso. */
  const editingLocked = formLocked || creating;
  const addingLines = pendingAdds > 0;

  const addLine = useCallback(
    async (product: StockItemProfile) => {
      if (editLockRef.current) return;
      const pending = pendingProductsRef.current;
      if (linesRef.current.some((l) => l.productId === product.id) || pending.has(product.id)) {
        message.warning(
          t(
            "inventory.transfers.messages.duplicateProduct",
            "Este producto ya fue agregado. Edite la cantidad en la línea existente.",
          ),
        );
        return;
      }

      const formEpoch = formEpochRef.current;
      pending.add(product.id);
      syncPendingAdds();
      try {
        // Si el origen cambia durante la consulta, se vuelve a leer para el origen vigente.
        let availability: SourceAvailability = { status: "unknown", warehouseId: null };
        for (;;) {
          const source = sourceRef.current;
          const sourceEpoch = sourceEpochRef.current;
          availability = source
            ? await readSourceAvailability(product.id, source)
            : { status: "unknown", warehouseId: null };
          // Reset, cierre o formulario ya enviado: se descarta.
          if (formEpoch !== formEpochRef.current || editLockRef.current) return;
          if (sourceEpoch === sourceEpochRef.current) break;
        }

        const available = availability.status === "known" ? availability.available : null;
        const key = nextKeyRef.current;
        nextKeyRef.current += 1;
        commitLines((prev) => [
          ...prev,
          {
            _key: key,
            productId: product.id,
            sku: product.sku,
            name: product.name,
            baseUomCode: product.baseUomCode,
            // Una unidad, o lo disponible si es menos de una (nunca cero ni negativo).
            quantity:
              available !== null && compareDecimal(available, 0) > 0 && compareDecimal(available, 1) < 0
                ? Number(available)
                : 1,
            sourceAvailability: availability,
          },
        ]);
      } finally {
        pending.delete(product.id);
        syncPendingAdds();
      }
    },
    [commitLines, syncPendingAdds, t],
  );

  /** Cambiar el origen invalida al instante los saldos previos y relee una vez por producto. */
  const setSourceWarehouseId = useCallback(
    (id: string) => {
      if (editLockRef.current || id === sourceRef.current) return;
      sourceRef.current = id;
      sourceEpochRef.current += 1;
      const sourceEpoch = sourceEpochRef.current;
      const formEpoch = formEpochRef.current;
      setSourceWarehouseIdState(id);
      commitLines((prev) =>
        prev.map((l) => ({
          ...l,
          sourceAvailability: id
            ? { status: "loading", warehouseId: id }
            : { status: "unknown", warehouseId: null },
        })),
      );
      if (!id) return;
      for (const productId of new Set(linesRef.current.map((l) => l.productId))) {
        void readSourceAvailability(productId, id).then((availability) => {
          if (sourceEpoch !== sourceEpochRef.current || formEpoch !== formEpochRef.current) return;
          // Solo cambia el saldo; la cantidad del usuario se conserva. Una línea quitada ya no está.
          commitLines((prev) =>
            prev.map((l) =>
              l.productId === productId &&
              l.sourceAvailability.status === "loading" &&
              l.sourceAvailability.warehouseId === id
                ? { ...l, sourceAvailability: availability }
                : l,
            ),
          );
        });
      }
    },
    [commitLines],
  );

  const updateLineQuantity = useCallback(
    (key: number, quantity: number) => {
      if (editLockRef.current) return;
      commitLines((prev) => prev.map((l) => (l._key === key ? { ...l, quantity } : l)));
    },
    [commitLines],
  );

  const removeLine = useCallback(
    (key: number) => {
      if (editLockRef.current) return;
      commitLines((prev) => prev.filter((l) => l._key !== key));
    },
    [commitLines],
  );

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
      // Solo saldos conocidos del origen vigente; un saldo desconocido o en consulta no bloquea.
      const available = knownSourceAvailable(line, sourceWarehouseId);
      if (available !== null && compareDecimal(line.quantity, available) > 0)
        return t(
          "inventory.transfers.messages.insufficientStock",
          "No hay stock suficiente en la bodega origen.",
        );
    }
    return null;
  }, [sourceWarehouseId, targetWarehouseId, lines, t]);

  const createTransfer = useCallback(async () => {
    if (editLockRef.current) return; // creación en curso o transferencia ya creada
    setError(null);
    setSuccessMessage(null);
    // Una incorporación pendiente dejaría el payload incompleto: se espera a que termine.
    if (pendingProductsRef.current.size > 0) {
      setError(
        t(
          "inventory.transfers.messages.addingPending",
          "Espere a que terminen de agregarse los productos.",
        ),
      );
      return;
    }
    const validationError = validate();
    if (validationError) {
      setError(validationError);
      return;
    }
    editLockRef.current = true;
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
          description: buildItemLineDescription(l.sku, l.name),
        })),
      });
      // Formulario persistido: ninguna respuesta pendiente vuelve a tocar sus líneas; un saldo que
      // seguía en consulta queda como no determinado.
      formEpochRef.current += 1;
      sourceEpochRef.current += 1;
      commitLines((prev) =>
        prev.map((l) =>
          l.sourceAvailability.status === "loading"
            ? { ...l, sourceAvailability: { status: "unknown", warehouseId: l.sourceAvailability.warehouseId } }
            : l,
        ),
      );
      setTransfer(created);
    } catch (err) {
      editLockRef.current = false; // la creación falló: se recupera la edición normal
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
  }, [validate, sourceWarehouseId, targetWarehouseId, reason, notes, lines, commitLines, t]);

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
    // Invalida toda consulta pendiente (incorporaciones y saldos) del formulario anterior.
    formEpochRef.current += 1;
    sourceEpochRef.current += 1;
    sourceRef.current = "";
    pendingProductsRef.current = new Set<string>();
    setPendingAdds(0);
    editLockRef.current = false;
    nextKeyRef.current = 1;
    setSourceWarehouseIdState("");
    setTargetWarehouseIdState("");
    setReasonState("");
    setNotesState("");
    commitLines(() => []);
    setTransfer(null);
    setError(null);
    setSuccessMessage(null);
  }, [commitLines]);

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
    editingLocked,
    addingLines,
    creating,
    confirming,
    error,
    successMessage,
    createTransfer,
    confirmTransfer,
    resetForm,
  };
}
