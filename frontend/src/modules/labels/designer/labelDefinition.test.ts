import { describe, expect, it } from "vitest";
import { labelDefinitionSchema, newLabelElement, physicalInput } from "./labelDefinition";

const document = { schemaVersion: 1, widthMm: 100, heightMm: 100, elements: [] };
describe("Designer V1 schema", () => {
  it("rejects lexical excess scale before JavaScript can lose fractional digits", () => {
    expect(physicalInput.setValueAs("10.00000000000000001")).toBeNaN();
    expect(physicalInput.setValueAs("10.001")).toBeNaN();
    expect(physicalInput.setValueAs("10,25")).toBe(10.25);
  });
  it.each(["Text", "Barcode", "Logo", "Line", "Rectangle"] as const)("serializes %s with exactly the V1 properties and a stable UUID", type => {
    const element = newLabelElement(type, "Arial");
    const parsed = labelDefinitionSchema.parse({ ...document, elements: [element] });
    expect(JSON.parse(JSON.stringify(parsed)).elements[0]).toEqual(element);
    expect(parsed.elements[0].id).toBe(element.id);
    expect(labelDefinitionSchema.safeParse({ ...parsed, unknown: 1 }).success).toBe(false);
    expect(labelDefinitionSchema.safeParse({ ...parsed, elements: [{ ...element, zIndex: 1 }] }).success).toBe(false);
  });
  it("keeps array order and identities as the painting order", () => {
    const a = newLabelElement("Logo", ""); const b = newLabelElement("Line", "");
    expect(labelDefinitionSchema.parse({ ...document, elements: [b, a] }).elements.map(v => v.id)).toEqual([b.id, a.id]);
    expect(labelDefinitionSchema.safeParse({ ...document, elements: [a, a] }).success).toBe(false);
  });
  it.each([0, 9, 500.01, 10.001])("rejects invalid dimensions %s without rounding", widthMm => {
    expect(labelDefinitionSchema.safeParse({ ...document, widthMm }).success).toBe(false);
  });
  it.each([
    { label: 20.9, start: 10.1, size: 10.8, valid: true },
    { label: 16.33, start: 0.01, size: 16.32, valid: true },
    { label: 16.33, start: 0.01, size: 16.33, valid: false },
    { label: 20.9, start: 10.1, size: 10.81, valid: false },
    { label: 20.89, start: 10.1, size: 10.8, valid: false },
    { label: 20.9, start: 10.1, size: 10.799, valid: false },
    { label: 20.9, start: 10.101, size: 10.79, valid: false },
  ])("compares box limits exactly in hundredths of a millimetre: %j", ({ label, start, size, valid }) => {
    const logo = newLabelElement("Logo", "");
    expect(labelDefinitionSchema.safeParse({ ...document, widthMm: label, elements: [{ ...logo, xMm: start, widthMm: size }] }).success).toBe(valid);
    expect(labelDefinitionSchema.safeParse({ ...document, heightMm: label, elements: [{ ...logo, yMm: start, heightMm: size }] }).success).toBe(valid);
  });
  it("rejects clipped boxes, price wrapping and mixed text sources", () => {
    const text = newLabelElement("Text", "Arial");
    expect(labelDefinitionSchema.safeParse({ ...document, elements: [{ ...text, field: "price.final", overflow: "Wrap" }] }).success).toBe(false);
    expect(labelDefinitionSchema.safeParse({ ...document, elements: [{ ...text, field: "price.final", overflow: "Reject" }] }).success).toBe(true);
    expect(labelDefinitionSchema.safeParse({ ...document, elements: [{ ...text, text: "Literal" }] }).success).toBe(false);
    expect(labelDefinitionSchema.safeParse({ ...document, elements: [{ ...text, xMm: 99 }] }).success).toBe(false);
  });
});
