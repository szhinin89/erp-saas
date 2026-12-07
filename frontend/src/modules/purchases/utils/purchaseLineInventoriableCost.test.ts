import { describe, expect, it } from "vitest";
import { getPrecisionPolicy } from "../../../lib/config/precisionPolicy.config";
import type { PurchaseItemContextDto } from "../api/purchaseService";
import type { PurchaseLineFormValues } from "../schemas/purchaseInvoiceSchema";
import { buildMarginRiskWarning, buildPurchaseLinePresentation } from "./purchaseLinePresentation";
import { toPurchaseLinePreviewInput } from "./purchaseLinePreview";
import { withFakePreview } from "../test/fakePurchaseLinePreview";

// ADR-054 (OV-OBS-08) — el campo editable es el costo unitario de compra; el costo inventariable
// definitivo (con ICE/IRBPNR no recuperables) lo calcula el servidor y se muestra en la frase de registro,
// y es la base de la rentabilidad. El cliente no calcula impuestos ni costos.

const context: PurchaseItemContextDto = {
  itemId: "item-c",
  sku: "OV-C",
  shortName: "Bebida con ICE",
  description: "Bebida con ICE",
  baseUomCode: "UNIT",
  participatesInInventory: true,
  supplierCode: null,
  packagingLevels: [
    { id: "unit-1", name: "UNIDAD", baseQuantity: 1, uomCode: "UNIT", isBaseUnit: true, isPurchaseDefault: true },
  ],
  currentStock: "0",
  availableStock: "0",
  reservedStock: "0",
  averageCost: 0,
  lastPurchaseCost: 0,
  pvp: 2,
  previousPrice: 0,
  maxDiscountPercent: 0,
  purchaseVatCode: "4",
  vatPercent: 15,
  exciseTaxCode: "3054",
  icePercent: 10,
  hasVat: true,
  hasIce: true,
  costMargin: 0,
  costMarginPercent: 0,
} as PurchaseItemContextDto;

function iceLine(overrides: Partial<PurchaseLineFormValues> = {}): PurchaseLineFormValues {
  return {
    _key: 7,
    itemId: "item-c",
    description: "OV-C",
    quantity: 10,
    unitPrice: 1.5,
    vatCode: "4",
    iceCode: "3054",
    discountPct: 0,
    packagingLevelId: "unit-1",
    context,
    ...overrides,
  } as PurchaseLineFormValues;
}

describe("ADR-054 — costo de compra frente a costo inventariable", () => {
  it("el campo editable muestra el costo de compra y la frase de registro el costo inventariable", () => {
    const line = withFakePreview(iceLine(), { baseUnitCost: "1.5", inventoriableUnitCost: "1.65" });
    const vm = buildPurchaseLinePresentation(line, getPrecisionPolicy());

    expect(vm.inventory.baseUnitCostValue).toBe("1.5");
    expect(vm.inventory.inventoriableUnitCostValue).toBe("1.65");
    expect(vm.registration.sentence).toContain("1.65");
    expect(vm.registration.sentence).not.toContain("1.50 c/u");
  });

  it("la rentabilidad se calcula sobre el costo inventariable", () => {
    const line = withFakePreview(iceLine(), { baseUnitCost: "1.5", inventoriableUnitCost: "1.65" });
    const vm = buildPurchaseLinePresentation(line, getPrecisionPolicy());

    // (2 − 1.65) / 2 = 17.5 %; sobre el costo de compra sería 25 %.
    expect(vm.commercial.profitability.marginPctValue).toBeCloseTo(17.5, 6);
  });

  it("el aviso de margen usa el costo inventariable", () => {
    const line = withFakePreview(iceLine({ context: { ...context, pvp: 1.6 } }),
      { baseUnitCost: "1.5", inventoriableUnitCost: "1.65" });

    expect(buildMarginRiskWarning(line, getPrecisionPolicy())?.kind).toBe("negative");
  });

  it("envía al servidor el origen fiscal de la línea, nunca importes fiscales propios del XML", () => {
    expect(toPurchaseLinePreviewInput(iceLine())).toMatchObject({
      iceCode: "3054", purchaseReceptionLineId: null, allocatedIceAmount: null, allocatedIrbpnrAmount: null,
    });
    const xmlInput = toPurchaseLinePreviewInput(iceLine({
      purchaseReceptionLineId: "rl-1", xmlIceAmount: 1.23, xmlIrbpnrAmount: 0.48,
    }));
    // El servidor lee los importes declarados de la línea del XML de Recepción.
    expect(xmlInput).toMatchObject({ purchaseReceptionLineId: "rl-1", allocatedIceAmount: null });
    expect(xmlInput).not.toHaveProperty("xmlIceAmount");
  });

  it("en un desglose XML envía los importes asignados que guardará la línea", () => {
    const allocated = iceLine({
      purchaseReceptionLineId: "rl-1",
      xmlAllocation: {
        subtotal: 7.2, discount: 0.01,
        taxes: [
          { purchaseReceptionLineTaxId: "t-ice", taxableBase: 7.19, taxAmount: 0.62 },
          { purchaseReceptionLineTaxId: "t-irb", taxableBase: 12, taxAmount: 0.24 },
        ],
      },
      xmlSource: { taxes: [
        { purchaseReceptionLineTaxId: "t-ice", taxCode: "3" },
        { purchaseReceptionLineTaxId: "t-irb", taxCode: "5" },
      ] } as unknown as PurchaseLineFormValues["xmlSource"],
    });

    expect(toPurchaseLinePreviewInput(allocated)).toMatchObject({
      purchaseReceptionLineId: null, allocatedSubtotal: 7.2, allocatedIceAmount: 0.62, allocatedIrbpnrAmount: 0.24,
    });
  });
});
