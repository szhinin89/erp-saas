import { describe, expect, it } from "vitest";
import { buildItemEditorSchema } from "../components/items/ItemEditorModal/itemEditorSchema";
import { createItemSchema, updateItemSchema } from "../modules/items/schemas/createItemSchema";
import { buildItemLineDescription } from "./itemLimits";

const schemas = {
  creación: createItemSchema,
  actualización: updateItemSchema,
  "creación rápida": buildItemEditorSchema("create"),
  "edición rápida": buildItemEditorSchema("update"),
};

describe("límite del nombre del ítem", () => {
  it.each(Object.entries(schemas))("%s admite hasta 300 y rechaza vacío y 301", (_, schema) => {
    const nameHasError = (length: number) => {
      const result = schema.safeParse({ shortName: "N".repeat(length) });
      return !result.success && result.error.issues.some((i) => i.path[0] === "shortName");
    };
    expect([50, 51, 300].map(nameHasError)).toEqual([false, false, false]);
    expect([0, 301].map(nameHasError)).toEqual([true, true]);
  });
});

describe("buildItemLineDescription", () => {
  it("conserva «SKU — nombre» mientras cabe y nunca trunca el nombre", () => {
    expect(buildItemLineDescription("SKU-1", "Cola")).toBe("SKU-1 — Cola");
    expect(buildItemLineDescription("SKU-1", "N".repeat(292))).toHaveLength(300);
    expect(buildItemLineDescription("SKU-1", "N".repeat(293))).toBe("N".repeat(293));
    expect(buildItemLineDescription("SKU-1", "N".repeat(300))).toBe("N".repeat(300));
  });
});
