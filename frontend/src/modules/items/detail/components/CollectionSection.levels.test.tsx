// @vitest-environment jsdom
import { afterEach, describe, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { PackagingLevelsSection } from "./CollectionSection";
import type { PackagingLevelInput } from "./packagingLevelDraft";
import { setPrecisionPolicyForTests } from "../../../../lib/config/precisionPolicy.config";
import { TEST_PRECISION_POLICY } from "../../../../test/precisionPolicyFixture";
import type { ItemPackagingLevelDto } from "../../../../types/items";

vi.mock("../../../../components/items/ItemCodeConflicts", () => ({ ItemCodeConflicts: () => null }));

afterEach(() => cleanup());

const t = (_key: string, fallback?: string) => fallback ?? _key;

const uomOptions = [
  { code: "UNIDAD", name: "Unidad", abbrev: "UND" },
  { code: "PACA", name: "Paca", abbrev: "PACA" },
];

const baseUnitLevel: ItemPackagingLevelDto = {
  id: "unidad-1",
  name: "UNIDAD x1",
  level: 1,
  baseQuantity: 1,
  uomCode: "UNIDAD",
  uomAbbrev: "UND",
  barcode: null,
  weight: null,
  isBaseUnit: true,
  isPurchaseDefault: false,
  isSaleDefault: true,
  isActive: true,
};

describe("OV-OBS-03 — niveles persistidos", () => {
  // Orden inverso al nivel, como lo cargaba el backend sin orden explícito.
  const caja: ItemPackagingLevelDto = {
    ...baseUnitLevel,
    id: "caja-12",
    name: "CAJA x12",
    level: 2,
    baseQuantity: 12,
    uomCode: "PACA",
    uomAbbrev: "PACA",
    isBaseUnit: false,
    isSaleDefault: false,
  };
  const inactiva: ItemPackagingLevelDto = { ...caja, id: "old-5", name: "VIEJA", level: 5, baseQuantity: 6, isActive: false };
  const renderSection = (
      levels: ItemPackagingLevelDto[],
      onSave: (levels: PackagingLevelInput[]) => Promise<void>,
    ) =>
    render(
      <PackagingLevelsSection
        t={t}
        levels={levels}
        uomOptions={uomOptions}
        baseUomCode="UNIDAD"
        participatesInInventory
        usedPackagingLevelIds={new Set()}
        onSave={onSave}
      />,
    );
  const levelsOf = (payload: { id: string | null; level: number }[]) =>
    payload.map((p) => [p.id, p.level]);

  it("agregar conserva id y nivel de las existentes y asigna el siguiente nivel libre (incluidas inactivas)", async () => {
    setPrecisionPolicyForTests({ ...TEST_PRECISION_POLICY, conversionFactorDecimals: 8 });
    const onSave = vi.fn().mockResolvedValue(undefined);
    renderSection([caja, baseUnitLevel, inactiva], onSave);

    fireEvent.click(screen.getByRole("button", { name: "Agregar presentación" }));
    fireEvent.change(screen.getByPlaceholderText("PACA x12"), { target: { value: "FRACCION 1/3" } });
    const selects = screen.getAllByRole("combobox");
    fireEvent.change(selects[selects.length - 1], { target: { value: "UNIDAD" } });
    const inputs = document.querySelectorAll(".zh-numeric-input") as NodeListOf<HTMLInputElement>;
    fireEvent.change(inputs[inputs.length - 2], { target: { value: "0.333333" } });
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(onSave).toHaveBeenCalledTimes(1));

    const payload = onSave.mock.calls[0][0];
    expect(levelsOf(payload)).toEqual([["caja-12", 2], ["unidad-1", 1], [null, 6]]);
    expect(payload[1]).toMatchObject({ isBaseUnit: true, isSaleDefault: true, isPurchaseDefault: false });
    expect(payload[0]).toMatchObject({ isBaseUnit: false, isPurchaseDefault: false, isSaleDefault: false });
    expect(payload[2]).toMatchObject({ baseQuantity: 0.333333, isBaseUnit: false });
  });

  it("editar y quitar conservan el nivel persistido de las demás", async () => {
    const onSave = vi.fn().mockResolvedValue(undefined);
    const extra: ItemPackagingLevelDto = { ...caja, id: "bulto-3", name: "BULTO x48", level: 3, baseQuantity: 48 };
    renderSection([caja, baseUnitLevel, extra], onSave);

    const cajaRow = screen.getByText("CAJA x12").closest("tr")!;
    fireEvent.click(within(cajaRow).getByRole("button", { name: "Editar" }));
    const inputs = document.querySelectorAll(".zh-numeric-input") as NodeListOf<HTMLInputElement>;
    fireEvent.change(inputs[0], { target: { value: "24" } });
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(onSave).toHaveBeenCalledTimes(1));
    expect(levelsOf(onSave.mock.calls[0][0])).toEqual([["caja-12", 2], ["unidad-1", 1], ["bulto-3", 3]]);

    const bultoRow = screen.getByText("BULTO x48").closest("tr")!;
    fireEvent.click(within(bultoRow).getByRole("button", { name: "Quitar" }));
    await waitFor(() => expect(onSave).toHaveBeenCalledTimes(2));
    expect(levelsOf(onSave.mock.calls[1][0])).toEqual([["caja-12", 2], ["unidad-1", 1]]);
  });
});
