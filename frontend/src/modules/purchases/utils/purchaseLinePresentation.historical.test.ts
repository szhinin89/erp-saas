import { describe, expect, it } from "vitest";
import type { PurchaseItemContextDto } from "../api/purchaseService";
import type { PurchaseLineFormValues } from "../schemas/purchaseInvoiceSchema";
import { TEST_PRECISION_POLICY } from "../../../test/precisionPolicyFixture";
import { buildPurchaseLinePresentation, buildMarginRiskWarning, buildSuspiciousPackagingCostWarning } from "./purchaseLinePresentation";
import { currentLinePreview, isPurchaseLinePreviewable } from "./purchaseLinePreview";
import { withFakePreview } from "../test/fakePurchaseLinePreview";

const context: PurchaseItemContextDto = {
  itemId: "item-1",
  sku: "FANTA",
  shortName: "Fanta",
  description: "Fanta naranja",
  baseUomCode: "UNIT",
  participatesInInventory: true,
  supplierCode: "3172",
  packagingLevels: [
    {
      id: "paca-12",
      name: "PACA",
      baseQuantity: 12,
      uomCode: "PACA",
      isBaseUnit: false,
      isPurchaseDefault: true,
    },
  ],
  currentStock: "0",
  availableStock: "0",
  reservedStock: "0",
  averageCost: 0,
  lastPurchaseCost: 0,
  pvp: 0,
  previousPrice: 0,
  maxDiscountPercent: 0,
  purchaseVatCode: "2",
  vatPercent: 15,
  exciseTaxCode: null,
  icePercent: 0,
  hasVat: true,
  hasIce: false,
  costMargin: 0,
  costMarginPercent: 0,
};


const policy = TEST_PRECISION_POLICY;
function historical(cost: number, total = cost * 10): PurchaseLineFormValues {
  return withFakePreview({
    _key: 1, itemId: "item-1", description: "OV-C", quantity: 10, unitPrice: 1.5,
    discountPct: 0, vatCode: "4", conversionFactor: 1,
    context: { ...context, pvp: 2 },
    _historical: { quantityInBaseUom: "10", purchaseUnitCost: cost === 0 ? 0 : 1.5, landedUnitCost: cost, totalLineCost: total },
  }, { inventoriableUnitCost: "1.65" });
}

describe("OV-OBS-10 frozen purchase costs", () => {
  it.each([[1.5, 25, "15.00"], [1.65, 17.5, "16.50"], [0, 100, "0.00"]] as const)("uses frozen cost %s, ignoring even a current preview", (cost, margin, totalText) => {
    const line = historical(cost);
    const vm = buildPurchaseLinePresentation(line, policy);
    expect(isPurchaseLinePreviewable(line)).toBe(false);
    expect(currentLinePreview(line)).toBeNull();
    expect(vm.inventory.inventoriableUnitCostValue).toBe(String(cost));
    expect(vm.inventory.baseUnitCostValue).toBe(cost === 0 ? "0" : "1.5");
    expect(vm.commercial.profitability.marginPctValue).toBeCloseTo(margin);
    expect(vm.registration.sentence).toContain("Registro original");
    expect(vm.registration.sentence).not.toContain("Se registrarán");
    expect(vm.registration.sentence).toContain(totalText);
    expect(buildMarginRiskWarning(line, policy)).toBeNull();
    expect(buildSuspiciousPackagingCostWarning(line, policy)).toBeNull();
  });
  it("keeps current PVP without changing frozen costs", () => {
    const line = historical(1.5);
    line.context = { ...line.context!, pvp: 3 };
    const vm = buildPurchaseLinePresentation(line, policy);
    expect(vm.commercial.profitability.marginPctValue).toBe(50);
    expect(vm.inventory.inventoriableUnitCostValue).toBe("1.5");
  });
  it("never substitutes inventoriable cost for a missing server purchase cost", () => {
    const line = historical(1.65);
    line._historical!.purchaseUnitCost = null;
    const vm = buildPurchaseLinePresentation(line, policy);
    expect(vm.inventory.baseUnitCostValue).toBeNull();
    expect(vm.inventory.baseUnitCost).toBe("—");
    expect(vm.inventory.inventoriableUnitCostValue).toBe("1.65");
    expect(vm.commercial.profitability.marginPctValue).toBeCloseTo(17.5);
  });
  it("uses persisted packaging factor and total for historical equivalence", () => {
    const line = historical(1.5, 15.01);
    line.quantity = 2;
    line.packagingLevelId = "paca-12";
    line.conversionFactor = 5;
    const vm = buildPurchaseLinePresentation(line, policy);
    expect(vm.inventory.conversionFactorValue).toBe(5);
    expect(vm.registration.presentationDetail).toContain("7.505");
    expect(vm.registration.savedInBaseUnitNote).toBe("");
  });
  it("draft keeps official capitalized preview and pending preview state", () => {
    const line = historical(1.5);
    delete line._historical;
    const draft = withFakePreview(line, { inventoriableUnitCost: "1.65" });
    expect(isPurchaseLinePreviewable(draft)).toBe(true);
    expect(buildPurchaseLinePresentation(draft, policy).commercial.profitability.marginPctValue).toBeCloseTo(17.5);
    delete draft._preview;
    expect(buildPurchaseLinePresentation(draft, policy).inventory.inventoriableUnitCostValue).toBeNull();
  });
});
