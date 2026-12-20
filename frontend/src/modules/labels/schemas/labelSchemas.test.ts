import { describe, expect, it } from "vitest";
import { paperFormSchema } from "./labelSchemas";

const paper = { name: "Papel", isRoll: false, widthMm: "210", heightMm: "297", leftMm: "0", topMm: "0", rightMm: "0", bottomMm: "0", columns: 1, rows: 1, gapXMm: "0", gapYMm: "0" };
describe("Physical paper input", () => {
  it("preserves physical decimals independently of company commercial precision", () => {
    expect(paperFormSchema.parse({ ...paper, leftMm: "1,25" }).leftMm).toBe("1,25");
  });
  it.each(["1.001", "-1", "501", "1e2", "NaN", ""])("rejects %s without rounding", value => {
    expect(paperFormSchema.safeParse({ ...paper, widthMm: value }).success).toBe(false);
  });
});
