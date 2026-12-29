import { describe, expect, it } from "vitest";
import type { PurchaseLineFormValues } from "../schemas/purchaseInvoiceSchema";
import { TEST_PRECISION_POLICY } from "../../../test/precisionPolicyFixture";
import { lineCardContext, xmlIceEditedLine } from "../pages/purchaseLineCard.fixture";
import { buildPurchaseLinePresentation } from "./purchaseLinePresentation";
import {
  effectiveLineWarehouse,
  invalidateLineContext,
  settleLineContextRequest,
  startLineContextRequest,
} from "./purchaseLineContext";
import { buildPurchaseDraftPayload } from "./purchaseDraftPayload";

// INVENTORY-AVAILABILITY-SSOT-05 — reglas puras de vigencia del contexto de la línea de compra y su
// representación de disponibilidad (unidad base, clasificación de ZHStockAvailability).

const line = (over: Partial<PurchaseLineFormValues> = {}): PurchaseLineFormValues => ({ ...xmlIceEditedLine, ...over });
const stock = (l: PurchaseLineFormValues) => buildPurchaseLinePresentation(l, TEST_PRECISION_POLICY).commercial;

describe("purchaseLineContext — vigencia", () => {
  it("bodega efectiva: la de la línea o la general del documento", () => {
    expect(effectiveLineWarehouse({ warehouseId: "wh-2" }, "wh-1")).toBe("wh-2");
    expect(effectiveLineWarehouse({ warehouseId: null }, "wh-1")).toBe("wh-1");
    expect(effectiveLineWarehouse({ warehouseId: undefined }, "")).toBeNull();
  });

  it("al iniciar: mismo producto conserva datos del ítem con lecturas ocultas; otro producto los descarta", () => {
    const same = startLineContextRequest(line(), "item-1");
    expect(same).toMatchObject({ _contextLoading: true, _contextStale: true, context: lineCardContext });
    const other = startLineContextRequest(line(), "item-2");
    expect(other.context).toBeUndefined();
    expect(other._contextStale).toBeUndefined();
  });

  it("al terminar: aplica la respuesta vigente; error o inventariable sin bodega nunca conservan lecturas", () => {
    const fresh = { ...lineCardContext, currentStock: "5" };
    expect(settleLineContextRequest(line({ _contextStale: true }), fresh, true)).toMatchObject({
      context: fresh, _contextLoading: false, _contextStale: undefined,
    });
    expect(settleLineContextRequest(line(), null, true)).toMatchObject({ _contextLoading: false, _contextStale: true });
    // B8: inventariable sin bodega → no se guarda el contexto nuevo.
    expect(settleLineContextRequest(line({ context: undefined }), fresh, false).context).toBeUndefined();
    // B8: servicio sin bodega → sí se guarda.
    const service = { ...lineCardContext, participatesInInventory: false };
    expect(settleLineContextRequest(line({ context: undefined }), service, false).context).toBe(service);
  });

  it("conserva cantidades, presentación, costos editados y datos XML; el metadato no viaja en el payload", () => {
    const edited = line({ quantity: 7, unitPrice: 4.25, packagingLevelId: "box-12", xmlQuantity: 2, xmlUnitPrice: 6 });
    const settled = invalidateLineContext(edited);
    expect(settled).toMatchObject({ quantity: 7, unitPrice: 4.25, packagingLevelId: "box-12", xmlQuantity: 2, xmlUnitPrice: 6 });
    const payload = buildPurchaseDraftPayload({ lines: [settled] } as never);
    expect(JSON.stringify(payload)).not.toMatch(/_contextStale|_contextLoading|currentStock/);
  });
});

describe("purchaseLinePresentation — disponibilidad (INVENTORY-AVAILABILITY-SSOT-05)", () => {
  it("existencia física positiva con disponible cero: lecturas exactas del backend", () => {
    const c = stock(line({ context: { ...lineCardContext, currentStock: "8", reservedStock: "8", availableStock: "0" } }));
    expect(c.stock).toMatchObject({ reading: "ready", current: "8", reserved: "8", available: "0", isCurrentBalance: false });
  });

  it.each([["-3"], ["0"]])("disponible %s se entrega sin reinterpretar", (available) => {
    const c = stock(line({ context: { ...lineCardContext, availableStock: available } }));
    expect(c.stock.available).toBe(available);
  });

  it("consultando, servicio y desconocido se distinguen", () => {
    expect(stock(line({ _contextLoading: true })).stock.reading).toBe("loading");
    expect(stock(line({ context: { ...lineCardContext, participatesInInventory: false } })).stock.reading).toBe("notApplicable");
    expect(stock(line({ context: undefined })).stock.reading).toBe("unknown");
  });

  it("lecturas obsoletas (otra bodega o error): ni existencias ni costos de referencia", () => {
    const c = stock(line({ _contextStale: true }));
    expect(c.stock).toMatchObject({ reading: "unknown", current: null, available: null, reserved: null });
    expect(c.costs.average).toBe("—");
    expect(c.costs.last).toBe("—");
    expect(c.costs.showDeviationAlert).toBe(false);
    // Datos del ítem (no dependen de la bodega) siguen visibles.
    expect(c.profitability.pvp).not.toBe("—");
  });

  it("documento histórico: las existencias se rotulan como saldo actual y el snapshot se conserva", () => {
    const historical = line({
      _historical: { quantityInBaseUom: "36", landedUnitCost: 0.55, purchaseUnitCost: 0.5, totalLineCost: 19.8 },
    });
    const vm = buildPurchaseLinePresentation(historical, TEST_PRECISION_POLICY);
    expect(vm.commercial.stock.isCurrentBalance).toBe(true);
    expect(vm.inventory.inventoriableUnitCostValue).toBe("0.55");
    expect(vm.registration.sentence).toContain("Registro original");
  });
});
