import type { ProductProfile } from "../components/ProductPicker";
import type { usePurchasesPage } from "../hooks/usePurchasesPage";
import type { PurchaseLineFormValues } from "../schemas/purchaseInvoiceSchema";
import { resolvePurchaseItemSelection } from "./purchaseItemProfile";

/**
 * Acciones de una línea de compra sobre el formulario (presentación, reinicio al origen del
 * proveedor, selección y desvinculación de producto). Lógica movida sin cambios desde
 * PurchaseLineCard; solo escribe vía `ctx.updateLine` y los handlers del hook de la página.
 */
export function buildPurchaseLineHandlers({ line: l, ctx }: {
  line: PurchaseLineFormValues;
  ctx: ReturnType<typeof usePurchasesPage>;
}) {
  // FASE 5 PURCHASE-UX — Cantidad/Costo a registrar (unidad base) son autoritativos. Línea XML sin
  // editar: la presentación expresa la cantidad ORIGINAL del proveedor (2 cajas x12 → 24). Línea
  // manual o XML ya editada: se conserva exactamente lo a registrar, la presentación solo se deriva.
  // ADR-053 §21: la acción la calcula el servidor (POST /purchases/lines/preview).
  const handlePackagingChange = (packagingLevelId: string) =>
    void ctx.applyLineOperation(l._key, {
      kind: "ChangePackaging",
      packagingLevelId: packagingLevelId || null,
    });
  // FASE 5 PURCHASE-UX — acción EXPLÍCITA (única) para volver a la cantidad/costo del proveedor,
  // en la presentación de origen.
  const handleResetToSupplierOrigin = () =>
    void ctx.applyLineOperation(l._key, { kind: "ResetToSupplierOrigin" });
  const handleProductSelect = (p: ProductProfile) => {
    const patch = resolvePurchaseItemSelection(p, {
      existingLine: l,
    });
    ctx.updateLine(l._key, "_readinessIssue", undefined);
    if (patch.vatCode !== undefined)
      ctx.updateLine(l._key, "vatCode", patch.vatCode);
    if (patch.iceCode !== undefined)
      ctx.updateLine(l._key, "iceCode", patch.iceCode);
    if (l.purchaseReceptionLineId) {
      void ctx.handleMatchItem(
        l._key,
        p.id,
        patch.description ?? p.label,
      );
      return;
    }
    ctx.updateLine(l._key, "itemId", patch.itemId ?? p.id);
    ctx.updateLine(
      l._key,
      "description",
      patch.description ?? p.label,
    );
    const wh = l.warehouseId || ctx.formWatch.globalWarehouseId;
    void ctx.fetchItemContext(l._key, p.id, wh);
  };
  const handleUnlinkProduct = () => {
    if (l.purchaseReceptionLineId) {
      void ctx.handleUnmatchItem(l._key);
      return;
    }
    ctx.updateLine(l._key, "itemId", undefined);
    ctx.updateLine(l._key, "description", "");
    ctx.updateLine(l._key, "context", undefined);
    ctx.updateLine(l._key, "_readinessIssue", undefined);
  };
  return { handlePackagingChange, handleResetToSupplierOrigin, handleProductSelect, handleUnlinkProduct };
}
