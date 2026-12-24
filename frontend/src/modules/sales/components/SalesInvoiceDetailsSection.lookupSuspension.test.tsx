// @vitest-environment jsdom
import { describe, it, expect, vi, afterEach } from "vitest";
import { render, screen, cleanup, fireEvent } from "@testing-library/react";
import { SalesInvoiceDetailsSection } from "./SalesInvoiceDetailsSection";
import type { SalesLineAddMode } from "../utils/salesCalc";

// SALES-POS-WORKSPACE-01: con la consulta rápida de facturas abierta (`shortcutsSuspended`), F2, F4
// y Escape no actúan sobre la venta activa; al cerrarla recuperan su comportamiento original.

vi.mock("../api/invoiceItemSearchService", () => ({
  invoiceItemSearchService: { search: vi.fn().mockResolvedValue([]) },
}));

afterEach(() => cleanup());

function section(props: { suspended: boolean; mode: SalesLineAddMode; onMode: (m: SalesLineAddMode) => void }) {
  return (
    <SalesInvoiceDetailsSection
      lines={[]} readOnly={false} disabled={false}
      onRemoveLine={vi.fn()} onUpdateLine={vi.fn()} onUpdateLineWarehouse={vi.fn()}
      onAddItemLine={vi.fn().mockResolvedValue(undefined)}
      warehouses={[]} selectedWarehouseId="" onWarehouseChange={vi.fn()} vatRates={{ "10": 15 }}
      lineAddMode={props.mode} onLineAddModeChange={props.onMode}
      shortcutsSuspended={props.suspended}
    />
  );
}

/** Control no editable fuera del formulario (p. ej. un botón del modal de consulta). */
function outsideButton() {
  const button = document.createElement("button");
  document.body.appendChild(button);
  button.focus();
  return button;
}

const searchInput = () => screen.getByRole("textbox") as HTMLInputElement;

describe("SalesInvoiceDetailsSection — atajos suspendidos durante la consulta de facturas", () => {
  it("F2 y F4 no actúan mientras la consulta está abierta y vuelven a funcionar al cerrarla", () => {
    const onMode = vi.fn();
    const { rerender } = render(section({ suspended: true, mode: "normal", onMode }));
    const button = outsideButton();

    fireEvent.keyDown(button, { key: "F2" });
    fireEvent.keyDown(button, { key: "F4" });
    expect(document.activeElement).toBe(button);
    expect(onMode).not.toHaveBeenCalled();

    rerender(section({ suspended: false, mode: "normal", onMode }));
    fireEvent.keyDown(button, { key: "F4" });
    expect(onMode).toHaveBeenCalledWith("newLine");
    button.focus();
    fireEvent.keyDown(button, { key: "F2" });
    expect(document.activeElement).toBe(searchInput());

    document.body.removeChild(button);
  });

  it("Escape no cancela «Nueva línea» durante la consulta; cerrada, conserva su efecto original", () => {
    const onMode = vi.fn();
    const { rerender } = render(section({ suspended: true, mode: "newLine", onMode }));

    fireEvent.keyDown(searchInput(), { key: "Escape" });
    expect(onMode).not.toHaveBeenCalled();

    rerender(section({ suspended: false, mode: "newLine", onMode }));
    fireEvent.keyDown(searchInput(), { key: "Escape" });
    expect(onMode).toHaveBeenCalledWith("normal");
  });
});
