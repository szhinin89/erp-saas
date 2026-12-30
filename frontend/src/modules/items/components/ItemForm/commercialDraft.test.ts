import { describe, expect, it } from "vitest";
import type { PackagingLevelInput } from "../../detail/components/packagingLevelDraft";
import { emptyCommercialDraft } from "../../schemas/createItemSchema";
import {
  applyDraftLevels,
  setDraftPrice,
  setDraftPriceLists,
  toCommercialConfiguration,
  toDraftLevels,
} from "./commercialDraft";

const input = (id: string | null, name: string, qty: number, extra: Partial<PackagingLevelInput> = {}): PackagingLevelInput =>
  ({ id, name, level: 1, baseQuantity: qty, uomCode: "PAC", ...extra });
/** Reenvía lo que muestra el editor (como hace al guardar) más los cambios indicados. */
const shown = (draft = emptyCommercialDraft): PackagingLevelInput[] => toDraftLevels(draft, "UNI").map((l) => ({ ...l }));
const withBox = () =>
  applyDraftLevels(emptyCommercialDraft, [...shown(), input(null, "Caja x12", 12, { isPurchaseDefault: true })], "UNI");

describe("commercialDraft", () => {
  it("sin configuración no envía nada y muestra la base automática", () => {
    expect(toCommercialConfiguration(emptyCommercialDraft, "Product", "UNI")).toBeUndefined();
    expect(shown()).toMatchObject([{ id: "base", name: "Unidad", level: 1, uomCode: "UNI", isBaseUnit: true, isSaleDefault: true }]);
  });

  it("la base sin modificar no se envía y cede los predeterminados de otra presentación", () => {
    const draft = withBox();
    expect(draft.presentations).toMatchObject([{ name: "Caja x12", level: 2 }]);
    expect(shown(draft)[0]).toMatchObject({ id: "base", isPurchaseDefault: false, isSaleDefault: true });
  });

  it("modificar la base la configura en nivel 1, sin duplicarla, y sigue la unidad base del ítem", () => {
    const draft = applyDraftLevels(withBox(), shown(withBox()).map((l) => (l.isBaseUnit ? { ...l, name: "Botella" } : l)), "UNI");
    expect(draft.presentations.map((p) => [p.name, p.level, p.isBaseUnit])).toEqual([["Botella", 1, true], ["Caja x12", 2, false]]);
    expect(toCommercialConfiguration(draft, "Product", "LTR")?.presentations?.[0].uomCode).toBe("LTR");
  });

  it("convertir otra presentación en base la lleva al nivel 1 y descarta sus precios", () => {
    let draft = withBox();
    const box = draft.presentations[0].key;
    draft = setDraftPrice(draft, box, null, 5);
    draft = applyDraftLevels(
      draft,
      shown(draft).map((l) => ({ ...l, isBaseUnit: l.id === box, baseQuantity: l.id === box ? 1 : l.baseQuantity })),
      "UNI",
    );
    expect(draft.presentations.map((p) => [p.key === box, p.level, p.isBaseUnit])).toEqual([[true, 1, true], [false, 2, false]]);
    expect(draft.presentationPrices).toEqual([]);
  });

  it("los precios siguen a su presentación aunque cambie, y se quitan con ella o con su lista", () => {
    let draft = withBox();
    const box = draft.presentations[0].key;
    draft = setDraftPriceLists(draft, ["l1", "l2"]);
    draft = setDraftPrice(setDraftPrice(setDraftPrice(draft, box, null, 0), box, "l1", 9), box, "l2", 8);
    draft = setDraftPrice(draft, box, "l1", 10);
    draft = applyDraftLevels(draft, [...shown(draft).map((l) => (l.id === box ? { ...l, name: "Caja grande", baseQuantity: 24 } : l)),
      input(null, "Pack x6", 6)], "UNI");

    const sent = toCommercialConfiguration(draft, "Product", "UNI")!;
    expect(sent.presentations?.map((p) => [p.key === box, p.name, p.baseQuantity])).toEqual([[true, "Caja grande", 24], [false, "Pack x6", 6]]);
    expect(sent.presentationPrices).toEqual([
      { presentationKey: box, priceListId: null, price: 0 },
      { presentationKey: box, priceListId: "l2", price: 8 },
      { presentationKey: box, priceListId: "l1", price: 10 },
    ]);
    expect(setDraftPriceLists(draft, ["l1"]).presentationPrices.map((p) => p.priceListId)).toEqual([null, "l1"]);
    expect(applyDraftLevels(draft, shown(draft).filter((l) => l.id !== box), "UNI").presentationPrices).toEqual([]);
  });

  it("un servicio no envía presentaciones ni precios, pero sí sus listas", () => {
    const draft = setDraftPriceLists(setDraftPrice(withBox(), withBox().presentations[0].key, null, 5), ["l1"]);
    expect(toCommercialConfiguration(draft, "Service", "UNI")).toEqual({ priceListIds: ["l1"] });
  });
});
