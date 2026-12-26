import { useUnsavedChangesGuard } from "../../../../hooks/useUnsavedChangesGuard";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useNavigate, useParams } from "react-router-dom";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { useI18n } from "../../../../i18n/i18n";
import { usePermissionsUi } from "../../../../access/usePermissionsUi";
import { message } from "../../../../lib/messages";
import { readApiErrorMessage } from "../../../lib/apiError";
import { applyServerErrors } from "../../../lib/validationErrors";
import { warehouseService } from "../../warehouses/api/warehouseService";
import type { WarehouseDto } from "../../warehouses/api/warehouseService";
import { stockService } from "../../stock/api/stockService";
import { inventoryAdjustmentReasonsService } from "../../adjustmentReasons/api/inventoryAdjustmentReasonsService";
import type { InventoryAdjustmentReasonDto } from "../../adjustmentReasons/types";
import { itemLookupFacade } from "../../../items/facades/itemLookupFacade";
import type { ItemPackagingLevelDto } from "../../../../types/items";
import {
  defaultStockAdjustmentHeaderValues,
  stockAdjustmentHeaderSchema,
  type StockAdjustmentHeaderValues,
} from "../../../../schemas/inventory/stockAdjustmentSchema";
import { stockAdjustmentsService } from "../api/stockAdjustmentsService";
import type {
  AdjustmentMovementType,
  CreateStockAdjustmentLineInput,
  StockAdjustmentDto,
} from "../types";
import {
  exceedsKnownBalance,
  resolveConversionFactor,
  resolveLineUomCode,
} from "../utils/adjustmentLineMath";
import { useServerCalculation } from "../../../../hooks/useServerCalculation";
import type { DecimalText } from "../../../../lib/sanitizers";
import { useAdjustmentLifecycleActions } from "./useAdjustmentLifecycleActions";
import type { StockItemProfile } from "../../components/StockItemPicker";

/**
 * INVENTORY-AVAILABILITY-SSOT-04 — saldo actual de una línea, siempre asociado a la bodega
 * consultada. `unknown` = error de consulta o sin bodega: nunca equivale a 0. Las tres cantidades
 * son las que entrega el backend (`CurrentStockDto`); el cliente no recalcula la disponibilidad.
 */
export type AdjustmentStockBalance =
  | { status: "loading"; warehouseId: string }
  | {
      status: "known";
      warehouseId: string;
      quantity: DecimalText;
      reserved: DecimalText;
      available: DecimalText;
    }
  | { status: "unknown"; warehouseId: string | null };

export type AdjustmentEditorLine = {
  _key: number;
  itemId: string;
  sku: string;
  itemName: string;
  baseUomCode: string;
  packagingLevels: ItemPackagingLevelDto[];
  packagingLevelId: string | null;
  quantity: number;
  /** Solo se edita/envía en Ingreso — en Egreso lo deriva el backend del promedio móvil. */
  unitCostBase: number | null;
  lineNotes: string;
  /** Saldo actual en la bodega vigente (solo borradores). */
  stockBalance: AdjustmentStockBalance;
  /** Existencias registradas por el backend al ejecutar (solo ajustes ejecutados/anulados). */
  stockBefore: DecimalText | null;
  stockAfter: DecimalText | null;
  /** Ya resuelto por el backend (solo en ajustes ejecutados). */
  totalCost: number | null;
};

/** Saldo conocido de la línea solo si corresponde a la bodega vigente; si no, null. */
export function knownStockBalance(
  line: AdjustmentEditorLine,
  warehouseId: string,
): Extract<AdjustmentStockBalance, { status: "known" }> | null {
  const balance = line.stockBalance;
  return balance.status === "known" && balance.warehouseId === warehouseId ? balance : null;
}

type StockRead = { balance: AdjustmentStockBalance; averageCost: number | null };

/**
 * Una consulta por producto y bodega (`stockService.getStock`). Sin registro para un par válido se
 * conserva la semántica vigente: existencia cero conocida. Un error es desconocido, nunca cero.
 */
async function readStockBalance(itemId: string, warehouseId: string): Promise<StockRead> {
  try {
    const rows = await stockService.getStock(itemId, warehouseId);
    const row = rows?.find((r) => r.warehouseId === warehouseId);
    if (!row)
      return {
        balance: { status: "known", warehouseId, quantity: "0", reserved: "0", available: "0" },
        averageCost: 0,
      };
    return {
      balance: {
        status: "known",
        warehouseId,
        quantity: row.quantity,
        reserved: row.reservedQuantity,
        available: row.availableQuantity,
      },
      averageCost: row.averageCost,
    };
  } catch {
    // Best-effort: el saldo es una ayuda visual, no un requisito para operar.
    return { balance: { status: "unknown", warehouseId }, averageCost: null };
  }
}

const lineSnapshotOf = (lines: AdjustmentEditorLine[]) =>
  JSON.stringify(lines.map((l) => [l.itemId, l.packagingLevelId, l.quantity, l.unitCostBase, l.lineNotes]));

/**
 * INVENTORY-ADJUSTMENTS-03 — Pantalla 2 (crear / editar borrador / ver). Un solo hook y una sola
 * ruta con el modo derivado de la ruta + el estado del documento, igual que hace Compras: sin `id`
 * es creación; con `id` en Draft es edición; con `id` en Executed/Cancelled es solo lectura
 * (`formLocked`), mismo criterio que `StockTransferPage`.
 *
 * El backend es la autoridad de todas las reglas (motivo activo y compatible, notas obligatorias,
 * stock suficiente). Aquí se replican solo como ayuda visual previa; en particular, los avisos de
 * stock insuficiente y de cantidad superior a la disponibilidad en Egreso NO bloquean el guardado
 * del borrador — guardar un borrador no toca stock, y el gate real ocurre al Ejecutar, en el servidor.
 *
 * INVENTORY-AVAILABILITY-SSOT-04 — mismos principios de concurrencia que Transferencias (SSOT-03):
 * saldos asociados a la bodega consultada, épocas para descartar respuestas obsoletas (bodega,
 * documento, cierre), incorporaciones con protección síncrona y bloqueo de edición durante el guardado.
 */
export function useStockAdjustmentFormPage() {
  const { t } = useI18n();
  const { canShow } = usePermissionsUi();
  const { id } = useParams<{ id: string }>();
  const navigate = useNavigate();

  const canView = canShow("inventory.adjustments.view");
  const canCreate = canShow("inventory.adjustments.create");
  const canUpdate = canShow("inventory.adjustments.update");
  const canExecute = canShow("inventory.adjustments.confirm");
  const canCancel = canShow("inventory.adjustments.cancel");

  const [adjustment, setAdjustment] = useState<StockAdjustmentDto | null>(null);
  const [lines, setLines] = useState<AdjustmentEditorLine[]>([]);
  const [savedLineSnapshot, setSavedLineSnapshot] = useState("[]");
  const [warehouses, setWarehouses] = useState<WarehouseDto[]>([]);
  const [reasons, setReasons] = useState<InventoryAdjustmentReasonDto[]>([]);
  const [loading, setLoading] = useState(!!id);
  const [saving, setSaving] = useState(false);
  const [saveError, setSaveError] = useState<string | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [pendingAdds, setPendingAdds] = useState(0);

  // Copias síncronas para decidir entre llamadas concurrentes (antes de que React re-renderice).
  const linesRef = useRef<AdjustmentEditorLine[]>([]);
  const warehouseRef = useRef(defaultStockAdjustmentHeaderValues.warehouseId);
  const movementTypeRef = useRef<AdjustmentMovementType>(
    defaultStockAdjustmentHeaderValues.movementType,
  );
  const nextKeyRef = useRef(1);
  const pendingProductsRef = useRef(new Set<string>());
  /** Documento vigente no editable (ejecutado/anulado). Solo lo fijan la carga y el ciclo de vida. */
  const nonEditableRef = useRef(false);
  /** Operación de documento en curso: guardar y ejecutar/anular son mutuamente excluyentes. */
  const operationRef = useRef<null | "save" | "lifecycle">(null);
  /** Documento vigente: la respuesta de una operación sobre otro documento no se aplica. */
  const documentIdRef = useRef<string | null>(null);
  // Una respuesta solo se aplica si su época sigue vigente: documento (carga/cierre) y bodega.
  const formEpochRef = useRef(0);
  const warehouseEpochRef = useRef(0);

  const commitLines = useCallback(
    (update: (prev: AdjustmentEditorLine[]) => AdjustmentEditorLine[]) => {
      linesRef.current = update(linesRef.current);
      setLines(linesRef.current);
    },
    [],
  );
  const syncPendingAdds = useCallback(
    () => setPendingAdds(pendingProductsRef.current.size),
    [],
  );
  /** Ninguna edición ni incorporación se aplica con el documento no editable o una operación en curso. */
  const isEditLocked = useCallback(
    () => nonEditableRef.current || operationRef.current !== null,
    [],
  );

  useEffect(() => {
    const epochs = formEpochRef;
    return () => {
      epochs.current += 1;
    };
  }, []);

  const form = useForm<StockAdjustmentHeaderValues>({
    resolver: zodResolver(stockAdjustmentHeaderSchema),
    defaultValues: defaultStockAdjustmentHeaderValues,
  });
  const { watch, setValue, reset } = form;

  const movementType = watch("movementType") as AdjustmentMovementType;
  const warehouseId = watch("warehouseId");
  const reasonId = watch("reasonId");

  const status = adjustment?.status ?? "Draft";
  const formLocked = adjustment !== null && adjustment.status !== "Draft";
  const addingLines = pendingAdds > 0;
  const lineSnapshot = lineSnapshotOf(lines);
  const markNavigationSaved = useUnsavedChangesGuard(!loading && !formLocked &&
    (form.formState.isDirty || lineSnapshot !== savedLineSnapshot));
  const isDraft = adjustment === null || adjustment.status === "Draft";

  // ── Catálogos ──────────────────────────────────────────────────────────────
  useEffect(() => {
    warehouseService
      .list("active")
      .then((list) => setWarehouses(list ?? []))
      .catch(() => setWarehouses([]));
    // includeInactive=true: un ajuste ya guardado puede apuntar a un motivo desactivado después;
    // se necesita el registro para poder mostrar su nombre en modo lectura.
    inventoryAdjustmentReasonsService
      .list(true)
      .then((list) => setReasons(list ?? []))
      .catch(() => setReasons([]));
  }, []);

  /** Solo motivos activos y compatibles con el tipo de movimiento ("Ambos" sirve para los dos). */
  const selectableReasons = useMemo(
    () =>
      reasons
        .filter(
          (r) =>
            r.isActive &&
            (r.allowedMovementType === movementType ||
              r.allowedMovementType === "Ambos"),
        )
        .sort((a, b) => a.sortOrder - b.sortOrder),
    [reasons, movementType],
  );

  const selectedReason = useMemo(
    () => reasons.find((r) => r.id === reasonId) ?? null,
    [reasons, reasonId],
  );

  const notesRequired = selectedReason?.requiresNotes === true;

  // Cambiar el tipo de movimiento invalida un motivo que ya no aplica — se limpia en vez de
  // enviar al backend una combinación que sabemos que rechazará.
  useEffect(() => {
    if (formLocked || !reasonId) return;
    const stillValid = selectableReasons.some((r) => r.id === reasonId);
    if (!stillValid) setValue("reasonId", "");
  }, [selectableReasons, reasonId, setValue, formLocked]);

  // ── Saldos por línea ──────────────────────────────────────────────────────
  /**
   * Fija la bodega vigente: invalida al instante los saldos previos y relee una vez por producto.
   * Solo cambia el saldo; cantidades, presentaciones, costos y observaciones se conservan.
   */
  const applyWarehouse = useCallback(
    (nextWarehouseId: string) => {
      warehouseRef.current = nextWarehouseId;
      warehouseEpochRef.current += 1;
      const warehouseEpoch = warehouseEpochRef.current;
      const formEpoch = formEpochRef.current;
      commitLines((prev) =>
        prev.map((l) => ({
          ...l,
          stockBalance: nextWarehouseId
            ? { status: "loading", warehouseId: nextWarehouseId }
            : { status: "unknown", warehouseId: null },
        })),
      );
      if (!nextWarehouseId) return;
      for (const itemId of new Set(linesRef.current.map((l) => l.itemId))) {
        void readStockBalance(itemId, nextWarehouseId).then(({ balance }) => {
          if (
            warehouseEpoch !== warehouseEpochRef.current ||
            formEpoch !== formEpochRef.current
          )
            return;
          // Una línea quitada ya no está; solo se completa la que sigue esperando este saldo.
          commitLines((prev) =>
            prev.map((l) =>
              l.itemId === itemId &&
              l.stockBalance.status === "loading" &&
              l.stockBalance.warehouseId === nextWarehouseId
                ? { ...l, stockBalance: balance }
                : l,
            ),
          );
        });
      }
    },
    [commitLines],
  );

  /** Bodega y tipo de movimiento se registran con `onChange` para actualizar las copias síncronas. */
  const warehouseField = form.register("warehouseId", {
    onChange: (e: { target: { value: string } }) => {
      if (e.target.value !== warehouseRef.current) applyWarehouse(e.target.value);
    },
  });
  const movementTypeField = form.register("movementType", {
    onChange: (e: { target: { value: string } }) => {
      movementTypeRef.current = e.target.value as AdjustmentMovementType;
    },
  });

  // ── Carga de un ajuste existente ───────────────────────────────────────────
  const loadAdjustment = useCallback(
    async (adjustmentId: string) => {
      // Documento nuevo: toda respuesta pendiente del anterior se descarta.
      formEpochRef.current += 1;
      warehouseEpochRef.current += 1;
      const formEpoch = formEpochRef.current;
      pendingProductsRef.current = new Set<string>();
      setPendingAdds(0);
      setLoadError(null);
      setLoading(true);
      try {
        const dto = await stockAdjustmentsService.getById(adjustmentId);
        const locked = dto.status !== "Draft";
        const editorLines = await Promise.all(
          dto.lines.map(async (l, index) => {
            let packagingLevels: ItemPackagingLevelDto[] = [];
            let sku = "";
            try {
              const detail = await itemLookupFacade.getById(l.itemId);
              packagingLevels = detail.packagingLevels.filter((p) => p.isActive);
              sku = detail.sku;
            } catch {
              // Best-effort: sin el detalle del ítem la línea se sigue mostrando con los datos
              // que ya trae el DTO (uom, factor, cantidades) — nunca se inventan presentaciones.
            }
            const line: AdjustmentEditorLine = {
              _key: index + 1,
              itemId: l.itemId,
              sku,
              itemName: l.itemName,
              baseUomCode: l.baseUomCode,
              packagingLevels,
              packagingLevelId: l.packagingLevelId,
              quantity: l.quantity,
              unitCostBase: l.unitCostBase,
              lineNotes: l.lineNotes ?? "",
              stockBalance: { status: "unknown", warehouseId: null },
              // Históricos solo en documentos no editables: nunca se presentan saldos actuales.
              stockBefore: locked ? l.currentStockBefore : null,
              stockAfter: locked ? l.currentStockAfter : null,
              totalCost: l.totalCost,
            };
            return line;
          }),
        );
        if (formEpoch !== formEpochRef.current) return;
        setAdjustment(dto);
        reset({
          movementType: dto.movementType,
          warehouseId: dto.warehouseId,
          reasonId: dto.reasonId,
          notes: dto.notes ?? "",
        });
        movementTypeRef.current = dto.movementType;
        nonEditableRef.current = locked;
        documentIdRef.current = dto.id;
        nextKeyRef.current = editorLines.length + 1;
        commitLines(() => editorLines);
        setSavedLineSnapshot(lineSnapshotOf(editorLines));
        if (locked) warehouseRef.current = dto.warehouseId;
        else applyWarehouse(dto.warehouseId);
      } catch (err) {
        if (formEpoch !== formEpochRef.current) return;
        setLoadError(
          readApiErrorMessage(err) ??
            t(
              "inventory.adjustments.messages.loadError",
              "No se pudo cargar el ajuste.",
            ),
        );
      } finally {
        if (formEpoch === formEpochRef.current) setLoading(false);
      }
    },
    [reset, t, commitLines, applyWarehouse],
  );

  useEffect(() => {
    if (id) void loadAdjustment(id);
  }, [id, loadAdjustment]);

  // ── Líneas ────────────────────────────────────────────────────────────────
  const addLine = useCallback(
    async (product: StockItemProfile) => {
      if (isEditLocked()) return;
      const pending = pendingProductsRef.current;
      if (linesRef.current.some((l) => l.itemId === product.id) || pending.has(product.id)) {
        message.warning(
          t(
            "inventory.adjustments.messages.duplicateProduct",
            "Este producto ya está en el ajuste. Edite la cantidad en la línea existente.",
          ),
        );
        return;
      }

      const formEpoch = formEpochRef.current;
      pending.add(product.id);
      syncPendingAdds();
      try {
        let packagingLevels: ItemPackagingLevelDto[] = [];
        try {
          const detail = await itemLookupFacade.getById(product.id);
          packagingLevels = detail.packagingLevels.filter((p) => p.isActive);
        } catch {
          packagingLevels = [];
        }
        // Si la bodega cambia durante la consulta, se vuelve a leer para la bodega vigente.
        let read: StockRead = { balance: { status: "unknown", warehouseId: null }, averageCost: null };
        for (;;) {
          if (formEpoch !== formEpochRef.current || isEditLocked()) return;
          const target = warehouseRef.current;
          const warehouseEpoch = warehouseEpochRef.current;
          read = target
            ? await readStockBalance(product.id, target)
            : { balance: { status: "unknown", warehouseId: null }, averageCost: null };
          // Documento cambiado, cierre u operación en curso: se descarta.
          if (formEpoch !== formEpochRef.current || isEditLocked()) return;
          if (warehouseEpoch === warehouseEpochRef.current) break;
        }

        const key = nextKeyRef.current;
        nextKeyRef.current += 1;
        // Prellenado solo en Ingreso (tipo vigente al incorporar) y solo si el stock expone un costo
        // promedio real (> 0); nunca se inventa un costo ni se prellena en Egreso, donde manda el backend.
        const averageCost = read.averageCost ?? 0;
        commitLines((prev) => [
          ...prev,
          {
            _key: key,
            itemId: product.id,
            sku: product.sku,
            itemName: product.name,
            baseUomCode: product.baseUomCode,
            packagingLevels,
            packagingLevelId: null,
            quantity: 1,
            unitCostBase:
              movementTypeRef.current === "Ingreso" && averageCost > 0 ? averageCost : null,
            lineNotes: "",
            stockBalance: read.balance,
            stockBefore: null,
            stockAfter: null,
            totalCost: null,
          },
        ]);
      } finally {
        pending.delete(product.id);
        syncPendingAdds();
      }
    },
    [commitLines, syncPendingAdds, isEditLocked, t],
  );

  const updateLine = useCallback(
    (key: number, patch: Partial<AdjustmentEditorLine>) => {
      if (isEditLocked()) return;
      commitLines((prev) =>
        prev.map((l) => (l._key === key ? { ...l, ...patch } : l)),
      );
    },
    [commitLines, isEditLocked],
  );

  const removeLine = useCallback(
    (key: number) => {
      if (isEditLocked()) return;
      commitLines((prev) => prev.filter((l) => l._key !== key));
    },
    [commitLines, isEditLocked],
  );

  // ── Vista previa del servidor (ADR-053 §21) ───────────────────────────────
  // La cantidad base y el costo total de cada línea los calcula el servidor con la misma
  // resolución que el guardado; el cliente no convierte. Solo se envían las líneas completas.
  const previewLines = useMemo(
    () => lines.filter((l) => !!l.itemId && !!l.itemName && l.quantity > 0),
    [lines],
  );
  const preview = useServerCalculation(
    previewLines.length > 0
      ? previewLines.map((l) => toAdjustmentLineInput(l, movementType))
      : null,
    stockAdjustmentsService.previewLines,
    (err) =>
      readApiErrorMessage(err) ??
      t("inventory.adjustments.messages.previewError", "No se pudo calcular la línea."),
  );
  const previewByKey = useMemo(() => {
    const byKey = new Map<number, { quantityInBaseUom: DecimalText; totalCost: number | null }>();
    if (preview.status === "ready")
      previewLines.forEach((l, i) => {
        const calculated = preview.result[i];
        if (calculated)
          byKey.set(l._key, {
            quantityInBaseUom: calculated.quantityInBaseUom,
            totalCost: calculated.totalCost,
          });
      });
    return byKey;
  }, [preview, previewLines]);

  // ── Derivados de presentación ─────────────────────────────────────────────
  const lineViews = useMemo(
    () =>
      lines.map((line) => {
        const conversionFactor = resolveConversionFactor(
          line.packagingLevels,
          line.packagingLevelId,
        );
        const quantityInBaseUom = previewByKey.get(line._key)?.quantityInBaseUom ?? null;
        // Solo el saldo de la bodega vigente; uno de otra bodega se muestra como en consulta.
        const balance = knownStockBalance(line, warehouseId);
        const stockBalance: AdjustmentStockBalance =
          formLocked || balance || line.stockBalance.warehouseId === warehouseId
            ? line.stockBalance
            : warehouseId
              ? { status: "loading", warehouseId }
              : { status: "unknown", warehouseId: null };
        const isEgreso = !formLocked && movementType === "Egreso";
        const insufficientStock =
          isEgreso && exceedsKnownBalance(quantityInBaseUom, balance?.quantity ?? null);
        return {
          line,
          conversionFactor,
          quantityInBaseUom,
          stockBalance,
          uomCode: resolveLineUomCode(
            line.packagingLevels,
            line.packagingLevelId,
            line.baseUomCode,
          ),
          hasPresentation: conversionFactor > 1,
          insufficientStock,
          // Informativo: supera lo disponible (física − reservado del backend) sin superar la física.
          exceedsAvailable:
            isEgreso &&
            !insufficientStock &&
            exceedsKnownBalance(quantityInBaseUom, balance?.available ?? null),
        };
      }),
    [lines, movementType, previewByKey, warehouseId, formLocked],
  );

  const insufficientStockLines = useMemo(
    () => lineViews.filter((v) => v.insufficientStock),
    [lineViews],
  );
  const exceedsAvailableLines = useMemo(
    () => lineViews.filter((v) => v.exceedsAvailable),
    [lineViews],
  );

  /**
   * Costo estimado de un Ingreso: suma de los costos de línea que calcula el servidor (cantidad base
   * exacta × costo unitario base); null mientras alguna línea no tenga cálculo vigente. El costo
   * real lo fija el backend al Ejecutar.
   */
  const estimatedTotalCost = useMemo(() => {
    if (movementType !== "Ingreso") return 0;
    const totals = lines.map((l) => previewByKey.get(l._key)?.totalCost ?? null);
    return totals.some((total) => total === null)
      ? null
      : totals.reduce<number>((sum, total) => sum + (total ?? 0), 0);
  }, [lines, movementType, previewByKey]);

  const executedTotalCost = useMemo(
    () => (adjustment?.lines ?? []).reduce((s, l) => s + (l.totalCost ?? 0), 0),
    [adjustment],
  );

  // ── Guardar ───────────────────────────────────────────────────────────────
  const submit = form.handleSubmit(async (values) => {
    // Bloqueado desde el clic: lo enviado es exactamente lo que queda en pantalla.
    const currentLines = linesRef.current;
    // Si entretanto se carga otro documento o se cierra la pantalla, la respuesta no se aplica.
    const formEpoch = formEpochRef.current;

    if (currentLines.length === 0) {
      setSaveError(
        t(
          "inventory.adjustments.messages.addLine",
          "Agregue al menos una línea al ajuste.",
        ),
      );
      return;
    }
    if (currentLines.some((l) => !(l.quantity > 0))) {
      setSaveError(
        t(
          "inventory.adjustments.messages.quantityGreaterThanZero",
          "La cantidad de cada línea debe ser mayor a cero.",
        ),
      );
      return;
    }
    if (notesRequired && !(values.notes ?? "").trim()) {
      form.setError("notes", {
        type: "manual",
        message: t(
          "inventory.adjustments.messages.notesRequired",
          "El motivo seleccionado exige registrar una observación.",
        ),
      });
      return;
    }
    if (
      values.movementType === "Ingreso" &&
      currentLines.some((l) => l.unitCostBase === null || !(l.unitCostBase > 0))
    ) {
      setSaveError(
        t(
          "inventory.adjustments.messages.unitCostRequired",
          "En un Ingreso, cada línea requiere un costo unitario base mayor a cero.",
        ),
      );
      return;
    }

    const warehouseName =
      warehouses.find((w) => w.id === values.warehouseId)?.name ??
      adjustment?.warehouseName ??
      "";

    const payload = {
      warehouseId: values.warehouseId,
      warehouseName,
      movementType: values.movementType,
      reasonId: values.reasonId,
      notes: (values.notes ?? "").trim() || null,
      lines: currentLines.map((l) => toAdjustmentLineInput(l, values.movementType)),
    };
    const sentSnapshot = lineSnapshotOf(currentLines);

    try {
      if (adjustment) {
        const updated = await stockAdjustmentsService.update(adjustment.id, {
          id: adjustment.id,
          ...payload,
        });
        if (formEpoch !== formEpochRef.current) return;
        setAdjustment(updated);
        reset(values);
        setSavedLineSnapshot(sentSnapshot);
        markNavigationSaved();
        message.success(
          t(
            "inventory.adjustments.messages.updated",
            "Borrador actualizado correctamente.",
          ),
        );
      } else {
        const created = await stockAdjustmentsService.create(payload);
        if (formEpoch !== formEpochRef.current) return;
        documentIdRef.current = created.id;
        setAdjustment(created);
        reset(values);
        setSavedLineSnapshot(sentSnapshot);
        markNavigationSaved();
        message.success(
          t(
            "inventory.adjustments.messages.created",
            "Borrador de ajuste creado correctamente.",
          ),
        );
        navigate(`/inventory/adjustments/${created.id}`, { replace: true });
      }
    } catch (err) {
      if (formEpoch !== formEpochRef.current) return;
      const applied = applyServerErrors(err, form.setError, (msg) =>
        setSaveError(msg),
      );
      if (!applied) {
        setSaveError(
          readApiErrorMessage(err) ??
            t(
              "inventory.adjustments.messages.saveError",
              "No se pudo guardar el ajuste. Intente nuevamente.",
            ),
        );
      }
    }
  });

  const save = useCallback(async () => {
    if (isEditLocked()) return; // operación en curso o documento no editable
    setSaveError(null);
    // Una incorporación pendiente dejaría el payload incompleto: se espera a que termine.
    if (pendingProductsRef.current.size > 0) {
      setSaveError(
        t(
          "inventory.adjustments.messages.addingPending",
          "Espere a que terminen de agregarse los productos.",
        ),
      );
      return;
    }
    operationRef.current = "save";
    setSaving(true);
    try {
      await submit();
    } finally {
      // Solo libera su propia operación: la edición se recupera únicamente si el documento vigente
      // sigue siendo editable (`nonEditableRef` no lo toca el guardado).
      if (operationRef.current === "save") operationRef.current = null;
      setSaving(false);
    }
  }, [submit, isEditLocked, t]);

  const rawLifecycle = useAdjustmentLifecycleActions(
    useCallback((updated: StockAdjustmentDto) => {
      // Una transición de otro documento (pantalla ya cambiada) no sobrescribe el vigente.
      if (updated.id !== documentIdRef.current) return;
      setAdjustment(updated);
      if (updated.status === "Draft") return;
      // Ejecutado/anulado: deja de ser editable, se descartan los saldos pendientes y se muestran
      // las existencias que registró el backend (nunca el saldo actual como histórico).
      nonEditableRef.current = true;
      formEpochRef.current += 1;
      warehouseEpochRef.current += 1;
      pendingProductsRef.current = new Set<string>();
      setPendingAdds(0);
      const byItem = new Map(updated.lines.map((l) => [l.itemId, l]));
      commitLines((prev) =>
        prev.map((l) => {
          const persisted = byItem.get(l.itemId);
          return {
            ...l,
            stockBalance: { status: "unknown", warehouseId: null },
            stockBefore: persisted?.currentStockBefore ?? null,
            stockAfter: persisted?.currentStockAfter ?? null,
            totalCost: persisted?.totalCost ?? l.totalCost,
          };
        }),
      );
    }, [commitLines]),
  );

  // Ejecutar/Anular: exclusión mutua con el guardado y sin incorporaciones pendientes, al abrir la
  // confirmación y de nuevo al confirmar (las confirmaciones y permisos no cambian).
  const {
    setExecuteTarget: openExecute,
    setCancelTarget: openCancel,
    confirmExecute: runExecute,
    confirmCancel: runCancel,
    closeExecute,
    closeCancel,
    setActionError,
  } = rawLifecycle;
  const lifecycleBlocked = useCallback(
    () => operationRef.current !== null || pendingProductsRef.current.size > 0,
    [],
  );
  const runLifecycle = useCallback(
    async (run: () => Promise<void>, close: () => void) => {
      if (operationRef.current !== null) return;
      if (pendingProductsRef.current.size > 0) {
        close();
        setActionError(
          t(
            "inventory.adjustments.messages.addingPending",
            "Espere a que terminen de agregarse los productos.",
          ),
        );
        return;
      }
      operationRef.current = "lifecycle";
      try {
        await run();
      } finally {
        // Éxito: `nonEditableRef` ya quedó fijado por onDone y el documento sigue bloqueado.
        // Error: el borrador vigente recupera la edición.
        if (operationRef.current === "lifecycle") operationRef.current = null;
      }
    },
    [setActionError, t],
  );
  const lifecycle = {
    ...rawLifecycle,
    setExecuteTarget: useCallback(
      (target: Parameters<typeof openExecute>[0]) => {
        if (target !== null && lifecycleBlocked()) return;
        openExecute(target);
      },
      [openExecute, lifecycleBlocked],
    ),
    setCancelTarget: useCallback(
      (target: Parameters<typeof openCancel>[0]) => {
        if (target !== null && lifecycleBlocked()) return;
        openCancel(target);
      },
      [openCancel, lifecycleBlocked],
    ),
    confirmExecute: useCallback(
      () => runLifecycle(runExecute, closeExecute),
      [runLifecycle, runExecute, closeExecute],
    ),
    confirmCancel: useCallback(
      () => runLifecycle(runCancel, closeCancel),
      [runLifecycle, runCancel, closeCancel],
    ),
  };

  /** Edición bloqueada: documento no editable, guardado o ejecución/anulación en curso. */
  const editingLocked = formLocked || saving || rawLifecycle.busy;

  return {
    t,
    id,
    navigate,
    canView,
    canCreate,
    canUpdate,
    canExecute,
    canCancel,
    form,
    warehouseField,
    movementTypeField,
    errors: form.formState.errors,
    adjustment,
    status,
    isDraft,
    formLocked,
    editingLocked,
    addingLines,
    loading,
    loadError,
    saving,
    saveError,
    warehouses,
    warehouseId,
    movementType,
    selectableReasons,
    selectedReason,
    notesRequired,
    lines,
    lineViews,
    addLine,
    updateLine,
    removeLine,
    insufficientStockLines,
    exceedsAvailableLines,
    estimatedTotalCost,
    executedTotalCost,
    save,
    lifecycle,
  };
}

/**
 * Línea de entrada del ajuste: única proyección para el guardado y para la vista previa del servidor.
 * Egreso: el backend deriva el costo de RunningAverageCost y no acepta uno manual.
 */
function toAdjustmentLineInput(
  l: AdjustmentEditorLine,
  movementType: AdjustmentMovementType,
): CreateStockAdjustmentLineInput {
  return {
    itemId: l.itemId,
    itemName: l.itemName,
    packagingLevelId: l.packagingLevelId,
    quantity: l.quantity,
    unitCostBase: movementType === "Ingreso" ? (l.unitCostBase ?? null) : null,
    lineNotes: l.lineNotes.trim() || null,
  };
}
