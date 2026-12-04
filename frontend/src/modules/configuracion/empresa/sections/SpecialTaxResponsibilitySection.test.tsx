// @vitest-environment jsdom
import { afterEach, describe, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { I18nProvider } from "../../../../i18n/i18n";

const service = vi.hoisted(() => ({
  get: vi.fn(),
  update: vi.fn(),
  canEdit: true,
}));
vi.mock("../api/companyProfileService", () => ({
  companyProfileService: {
    getSpecialTaxResponsibilities: () => service.get(),
    updateSpecialTaxResponsibilities: (payload: unknown) => service.update(payload),
  },
}));
vi.mock("../../../../access/usePermissionsUi", () => ({
  usePermissionsUi: () => ({ canShow: (p: string) => p !== "erp.companies.update" || service.canEdit }),
}));

import { SpecialTaxResponsibilitySection } from "./SpecialTaxResponsibilitySection";

const rows = [
  { sriTaxCategoryCode: "3", name: "ICE", isResponsibleOnSales: false },
  { sriTaxCategoryCode: "5", name: "IRBPNR", isResponsibleOnSales: true },
];
const renderSection = () =>
  render(
    <I18nProvider>
      <SpecialTaxResponsibilitySection />
    </I18nProvider>,
  );
const checkbox = (tax: string) => screen.getByRole("checkbox", { name: new RegExp(`aplicar ${tax} en sus ventas`) }) as HTMLInputElement;

afterEach(() => {
  cleanup();
  service.get.mockReset();
  service.update.mockReset();
  service.canEdit = true;
});

describe("SpecialTaxResponsibilitySection (ADR-032)", () => {
  it("muestra la responsabilidad vigente de ICE e IRBPNR y guarda solo lo que el usuario decide", async () => {
    service.get.mockResolvedValue(rows);
    service.update.mockResolvedValue([{ ...rows[0], isResponsibleOnSales: true }, rows[1]]);
    renderSection();

    await waitFor(() => expect(checkbox("IRBPNR").checked).toBe(true));
    expect(checkbox("ICE").checked).toBe(false);
    const save = screen.getByRole("button", { name: /Guardar/ }) as HTMLButtonElement;
    expect(save.disabled).toBe(true);

    fireEvent.click(checkbox("ICE"));
    fireEvent.click(save);

    await waitFor(() =>
      expect(service.update).toHaveBeenCalledWith([
        { sriTaxCategoryCode: "3", isResponsibleOnSales: true },
        { sriTaxCategoryCode: "5", isResponsibleOnSales: true },
      ]),
    );
    expect(await screen.findByRole("status")).toBeTruthy();
  });

  it("desmarcar ambas responsabilidades guarda una empresa no responsable de ningún impuesto especial", async () => {
    service.get.mockResolvedValue(rows.map((r) => ({ ...r, isResponsibleOnSales: true })));
    service.update.mockResolvedValue(rows.map((r) => ({ ...r, isResponsibleOnSales: false })));
    renderSection();

    await waitFor(() => expect(checkbox("ICE").checked).toBe(true));
    fireEvent.click(checkbox("ICE"));
    fireEvent.click(checkbox("IRBPNR"));
    fireEvent.click(screen.getByRole("button", { name: /Guardar/ }));

    await waitFor(() =>
      expect(service.update).toHaveBeenCalledWith([
        { sriTaxCategoryCode: "3", isResponsibleOnSales: false },
        { sriTaxCategoryCode: "5", isResponsibleOnSales: false },
      ]),
    );
    await waitFor(() => expect(checkbox("IRBPNR").checked).toBe(false));
    expect(checkbox("ICE").checked).toBe(false);
  });

  it("sin permiso de actualizar la empresa, se consulta pero no se puede modificar", async () => {
    service.canEdit = false;
    service.get.mockResolvedValue(rows);
    renderSection();

    await waitFor(() => expect(checkbox("IRBPNR").checked).toBe(true));
    expect(checkbox("ICE").disabled).toBe(true);
    expect((screen.getByRole("button", { name: /Guardar/ }) as HTMLButtonElement).disabled).toBe(true);
  });
});
