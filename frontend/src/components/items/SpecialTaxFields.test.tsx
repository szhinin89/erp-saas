// @vitest-environment jsdom
import { afterEach, describe, expect, it } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";
import { FormProvider, useForm } from "react-hook-form";
import { I18nProvider } from "../../i18n/i18n";
import { SpecialTaxFields } from "./SpecialTaxFields";
import type { SriSpecialTaxRateLookup } from "../../modules/items/catalog/api/catalogService";

// Indicador del backend (regla oficial); el componente no decide la operabilidad.
const ICE: SriSpecialTaxRateLookup[] = [
  { code: "3023", name: "ICE Tabaco", percentage: 150, unitValue: null, calculationType: "Percentage", saleOperationalError: null },
  { code: "3011", name: "ICE Cigarrillos", percentage: null, unitValue: null, calculationType: "Specific",
    saleOperationalError: "El ICE '3011' no tiene valor unitario en el catálogo SRI." },
];
const IRBPNR: SriSpecialTaxRateLookup[] = [
  { code: "5001", name: "IRBPNR", percentage: null, unitValue: 0.02, calculationType: "Specific", saleOperationalError: null },
];

function Harness({ ice, currentIce }: { ice: string; currentIce?: string | null }) {
  const form = useForm({ defaultValues: { ice, irbpnr: "" } });
  return (
    <I18nProvider>
      <FormProvider {...form}>
        <SpecialTaxFields iceField="ice" irbpnrField="irbpnr" iceOptions={ICE} irbpnrOptions={IRBPNR} currentIce={currentIce} />
      </FormProvider>
    </I18nProvider>
  );
}
const option = (text: RegExp) => screen.getByRole("option", { name: text }) as HTMLOptionElement;
afterEach(cleanup);

describe("SpecialTaxFields (ADR-053 §18)", () => {
  it("identifica y no permite elegir una tarifa no operable en una configuración nueva", () => {
    render(<Harness ice="" />);
    expect(option(/3011 — ICE Cigarrillos .*no aplicable en ventas/).disabled).toBe(true);
    expect(option(/3023 — ICE Tabaco \(150%\)$/).disabled).toBe(false);
    expect(option(/5001 — IRBPNR \(\$0.02 por unidad\)$/).disabled).toBe(false);
  });

  it("conserva la configuración ya guardada aunque no sea operable o no esté en el catálogo activo", () => {
    render(<Harness ice="3011" currentIce="3011" />);
    expect(option(/3011 — ICE Cigarrillos/).disabled).toBe(false);
    expect((screen.getAllByRole("combobox")[0] as HTMLSelectElement).value).toBe("3011");
    cleanup();

    render(<Harness ice="3072" currentIce="3072" />);
    expect(option(/3072 — configuración histórica/)).toBeTruthy();
    expect((screen.getAllByRole("combobox")[0] as HTMLSelectElement).value).toBe("3072");
  });
});
