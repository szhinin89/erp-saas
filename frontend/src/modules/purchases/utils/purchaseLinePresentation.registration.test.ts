import { describe, expect, it } from "vitest";
import { getPrecisionPolicy } from "../../../lib/config/precisionPolicy.config";
import type { PurchaseItemContextDto, PurchaseLinePreviewDto } from "../api/purchaseService";
import type { PurchaseLineFormValues } from "../schemas/purchaseInvoiceSchema";
import { buildPurchaseDraftPayload } from "./purchaseDraftPayload";
import { applyResolvedReceptionLines } from "./pendingProductsResolution";
import {
  buildPurchaseLinePresentation,
  headerInputKey,
  isUnchangedAtPrecision,
  resolveXmlOriginPresentation,
} from "./purchaseLinePresentation";
import { applyPurchaseLinePreview, currentLinePreview, toPurchaseLinePreviewInput } from "./purchaseLinePreview";
import { fakePurchaseLinePreview, withFakePreview } from "../test/fakePurchaseLinePreview";

// FASE 5 PURCHASE-UX / ADR-053 §21 — «Cantidad a registrar» y «Costo unitario a registrar» (unidad base)
// son autoritativos y los calcula el servidor (POST /purchases/lines/preview): conversión exacta, acciones
// de presentación/origen y forma de guardado (PurchaseLinePackagingCalculatorTests). El cliente solo
// presenta el resultado vigente y lo envía al guardar.

const context: PurchaseItemContextDto = {
  itemId: "item-1",
  sku: "FANTA",
  shortName: "Fanta",
  description: "Fanta naranja",
  baseUomCode: "UNIT",
  participatesInInventory: true,
  supplierCode: "3172",
  packagingLevels: [
    { id: "unit-1", name: "UNIDAD", baseQuantity: 1, uomCode: "UNIT", isBaseUnit: true, isPurchaseDefault: false },
    { id: "paca-12", name: "PACA", baseQuantity: 12, uomCode: "PACA", isBaseUnit: false, isPurchaseDefault: true },
    { id: "six-6", name: "SIXPACK", baseQuantity: 6, uomCode: "SIX", isBaseUnit: false, isPurchaseDefault: false },
  ],
  currentStock: "0",
  availableStock: "0",
  reservedStock: "0",
  averageCost: 0,
  lastPurchaseCost: 0,
  pvp: 1.5,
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

function manualLine(overrides: Partial<PurchaseLineFormValues> = {}): PurchaseLineFormValues {
  return {
    _key: 1,
    itemId: "item-1",
    description: "FANTA",
    quantity: 25,
    unitPrice: 2.1235,
    vatCode: "2",
    discountPct: 0,
    context,
    ...overrides,
  } as PurchaseLineFormValues;
}

/** XML 2 × $24 interpretada como PACA x12. */
function xmlLine(overrides: Partial<PurchaseLineFormValues> = {}): PurchaseLineFormValues {
  return manualLine({
    quantity: 2,
    unitPrice: 24,
    purchaseReceptionLineId: "rl-1",
    xmlSupplierCode: "3172",
    xmlQuantity: 2,
    xmlUnitPrice: 24,
    xmlTaxableBase: 48,
    packagingLevelId: "paca-12",
    conversionFactor: 12,
    xmlOriginPackagingLevelId: "paca-12",
    xmlOriginFactor: 12,
    ...overrides,
  });
}

const vmOf = (line: PurchaseLineFormValues) => buildPurchaseLinePresentation(line, getPrecisionPolicy());

function payloadLine(line: PurchaseLineFormValues, withPersistence = true) {
  const preview = currentLinePreview(line);
  return buildPurchaseDraftPayload(
    {
      supplierId: "s-1",
      docTypeCode: "01",
      invoiceNumber: "001-001-000000001",
      issueDate: "2026-10-12",
      lines: [line],
    } as unknown as Parameters<typeof buildPurchaseDraftPayload>[0],
    undefined,
    withPersistence && preview ? new Map([[line._key, preview.persistence]]) : undefined,
  ).lines[0];
}

describe("Presentación de lo que se registrará (resultado del servidor)", () => {
  it("frase, costo y documento del proveedor salen de la vista previa vigente", () => {
    const vm = vmOf(withFakePreview(xmlLine()));

    expect(vm.registration.baseQuantityValue).toBe("24");
    expect(vm.registration.sentence).toBe("Se registrarán 24.0000 unidades a $2.000000 c/u");
    expect(vm.registration.originDiffers).toBe(false);
    expect(vm.registration.originDetail).toBe(
      "Documento del proveedor: 2.0000 PACA × $24.0000 (base imp. $48.00) = 24.0000 unidades.",
    );
  });

  it("la cantidad base exacta del servidor se presenta sin redondear a los decimales de cantidad", () => {
    const vm = vmOf(withFakePreview(manualLine(), { quantityInBaseUom: "0.4999995" }));
    expect(vm.registration.sentence).toMatch(/^Se registrarán 0\.4999995 unidades/);
  });

  it("sin vista previa vigente no se muestra ni se evalúa nada derivado de la conversión", () => {
    const vm = vmOf(manualLine({ packagingLevelId: "paca-12" }));

    expect(vm.registration.baseQuantityValue).toBeNull();
    expect(vm.inventory.baseUnitCostValue).toBeNull();
    expect(vm.registration.presentationDetail).toBe("");
    expect(vm.commercial.profitability.marginState).toBe("unavailable");
  });

  it("una vista previa de otro estado de la línea es obsoleta y se ignora", () => {
    const previewed = withFakePreview(manualLine());
    const changed = { ...previewed, quantity: 30 };

    expect(currentLinePreview(previewed)).not.toBeNull();
    expect(currentLinePreview(changed)).toBeNull();
    expect(vmOf(changed).registration.baseQuantityValue).toBeNull();
  });

  it("presentación exacta (=) o aproximada (≈) y aviso de guardado en unidad base según el servidor", () => {
    const paca = manualLine({ packagingLevelId: "paca-12", conversionFactor: 12 });
    const exact = vmOf(withFakePreview(paca, { presentationQuantity: "2", presentationQuantityIsExact: true }));
    expect(exact.registration.presentationDetail).toContain("= 2.0000 PACA");
    expect(exact.registration.savedInBaseUnitNote).toBe("");

    const approx = vmOf(
      withFakePreview(paca, {
        presentationQuantity: "2.0833333333333333333333333333",
        presentationQuantityIsExact: false,
        persistence: { mode: "base", quantity: "25", unitPrice: "2.1235", packagingLevelId: null },
      }),
    );
    expect(approx.registration.presentationDetail).toContain("≈ 2.0833 PACA");
    expect(approx.registration.savedInBaseUnitNote).toContain("se guardará en unidad base");
  });

  it("la diferencia con el documento del proveedor la decide el servidor", () => {
    expect(vmOf(withFakePreview(xmlLine(), { editedFromOrigin: true })).registration.originDiffers).toBe(true);
  });

  it("un descuento sobre la línea XML sigue avisando (la base operativa difiere del documento)", () => {
    expect(vmOf(withFakePreview(xmlLine({ discountPct: 5 }))).registration.originDiffers).toBe(true);
  });
});

describe("Guardado en la forma que calculó el servidor", () => {
  it("cantidad, precio y presentación del guardado son los del servidor", () => {
    const line = withFakePreview(manualLine({ packagingLevelId: "paca-12" }), {
      persistence: { mode: "base", quantity: "25", unitPrice: "2.1235", packagingLevelId: null },
    });
    expect(payloadLine(line)).toMatchObject({ quantity: 25, unitPrice: 2.1235, packagingLevelId: undefined });
  });

  it("sin forma de guardado (huella de cambios) la línea viaja tal cual", () => {
    expect(payloadLine(manualLine(), false)).toMatchObject({ quantity: 25, unitPrice: 2.1235 });
  });

  it("la presentación de origen XML se persiste; una línea manual nunca la envía", () => {
    expect(payloadLine(withFakePreview(xmlLine())).xmlOriginPackagingLevelId).toBe("paca-12");
    expect(payloadLine(manualLine({ xmlOriginPackagingLevelId: "six-6" })).xmlOriginPackagingLevelId).toBeUndefined();
  });
});

describe("Acciones calculadas por el servidor", () => {
  it("la entrada de la vista previa lleva la acción y el estado autoritativo de la línea", () => {
    const input = toPurchaseLinePreviewInput(
      manualLine({ quantityInBaseUom: "23", baseUnitPrice: "24", baseUnitPriceDivisor: "12" }),
      { kind: "RegisteredQuantity", value: 23 },
    );
    expect(input).toMatchObject({
      key: "1",
      quantityInBaseUom: "23",
      baseUnitPrice: "24",
      baseUnitPriceDivisor: "12",
      operation: { kind: "RegisteredQuantity", value: 23 },
    });
  });

  it("aplicar el resultado deja la línea en el estado del servidor con su vista previa vigente", () => {
    const line = xmlLine();
    const result: PurchaseLinePreviewDto = fakePurchaseLinePreview(line, {
      packagingLevelId: "unit-1",
      conversionFactor: 1,
      quantity: "23",
      unitPrice: "2",
      quantityInBaseUom: "23",
      baseUnitPrice: "24",
      baseUnitPriceDivisor: "12",
    });
    const applied = applyPurchaseLinePreview(line, result);

    expect(applied).toMatchObject({
      packagingLevelId: "unit-1",
      uomCode: "UNIT",
      conversionFactor: 1,
      quantity: 23,
      unitPrice: 2,
      quantityInBaseUom: "23",
      baseUnitPrice: "24",
      baseUnitPriceDivisor: "12",
    });
    expect(currentLinePreview(applied)).toBe(result);
  });

  it("blur sin edición real (valor visible redondeado) no se aplica — comparación exacta", () => {
    expect(isUnchangedAtPrecision(2.1235, "2.12349999", 4)).toBe(true);
    expect(isUnchangedAtPrecision(2.1236, "2.1235", 4)).toBe(false);
    expect(isUnchangedAtPrecision(1, null, 4)).toBe(false);
  });

  it("headerInputKey remonta cantidad y costo cuando el servidor cambia lo que se registrará", () => {
    const before = vmOf(withFakePreview(xmlLine(), { quantityInBaseUom: "3", baseUnitCost: "16" }));
    const after = vmOf(withFakePreview(xmlLine(), { quantityInBaseUom: "4", baseUnitCost: "12" }));
    expect(headerInputKey("qty", before, "paca-12")).not.toBe(headerInputKey("qty", after, "paca-12"));
    expect(headerInputKey("cost", before, "paca-12")).not.toBe(headerInputKey("cost", after, "paca-12"));
  });
});

describe("FASE 5 — presentación de origen XML", () => {
  it("borrador anterior sin origen persistido: la presentación de la recepción; sin datos, la de la línea", () => {
    expect(
      resolveXmlOriginPresentation(
        { packagingLevelId: "unit-1", conversionFactor: 1 },
        { packagingLevelId: "paca-12", conversionFactor: 12 },
      ),
    ).toEqual({ xmlOriginPackagingLevelId: "paca-12", xmlOriginFactor: 12 });
    expect(resolveXmlOriginPresentation({ packagingLevelId: null, conversionFactor: 1 }, null)).toEqual({
      xmlOriginPackagingLevelId: undefined,
      xmlOriginFactor: 1,
    });
  });

  it("resolver productos pendientes fija el origen y deja la cantidad base al servidor", () => {
    const [line] = applyResolvedReceptionLines(
      [
        manualLine({
          itemId: undefined,
          quantity: 50,
          unitPrice: 6,
          purchaseReceptionLineId: "rl-1",
          xmlSupplierCode: "8433",
          quantityInBaseUom: "50",
        }),
      ],
      [
        {
          purchaseReceptionLineId: "rl-1",
          itemId: "item-1",
          itemSku: "8433",
          itemName: "Fanta",
          matchStatus: "MANUALLY_MATCHED",
          packagingLevelId: "six-6",
          uomCode: "SIX",
          baseUomCode: "UNIT",
          conversionFactor: 6,
          equivalenceLearned: true,
        },
      ],
    );

    expect(line).toMatchObject({ xmlOriginPackagingLevelId: "six-6", xmlOriginFactor: 6, quantity: 50 });
    expect(line.quantityInBaseUom).toBeUndefined();
  });
});
