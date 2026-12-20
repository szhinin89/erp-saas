// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, within } from "@testing-library/react";
import { useForm } from "react-hook-form";
import { I18nProvider } from "../../../i18n/i18n";
import { storageKey } from "../../../i18n/dictionaries";
import { defaultClosingCounts, USD_DENOMINATIONS, type CloseCashSessionFormValues } from "../schemas/cajaSchema";
import { CashSessionCloseModal } from "./CashSessionCloseModal";

function Harness({ countedTotal = 0, saving = false, onClose = vi.fn(), onSubmit = vi.fn() }) {
  const form = useForm<CloseCashSessionFormValues>({
    defaultValues: { closingCounts: defaultClosingCounts(), closeNotes: "" },
  });
  return (
    <I18nProvider>
      <CashSessionCloseModal branchName="Matriz" registerName="CAJA-01 — Principal"
        expected={100} countedTotal={countedTotal} counts={form.watch("closingCounts")}
        register={form.register} errors={form.formState.errors} saving={saving} saveError=""
        onClose={onClose} onSubmit={(event) => { event.preventDefault(); onSubmit(); }} />
    </I18nProvider>
  );
}

beforeEach(() => localStorage.removeItem(storageKey));
afterEach(cleanup);

describe("CashSessionCloseModal", () => {
  it("muestra el contexto y cada denominación original una sola vez, agrupada sin cambiar sus índices", () => {
    render(<Harness />);
    const dialog = screen.getByRole("dialog", { name: "Arqueo y cierre de caja" });
    expect(within(dialog).getByText("Matriz")).toBeTruthy();
    expect(within(dialog).getByText("CAJA-01 — Principal")).toBeTruthy();
    for (const [index, denomination] of USD_DENOMINATIONS.entries()) {
      const group = screen.getByRole("region", { name: denomination.value >= 1 ? "Billetes" : "Monedas" });
      const input = within(group).getByLabelText(`Cantidad · ${denomination.label}`);
      expect(input.getAttribute("name")).toBe(`closingCounts.${index}.quantity`);
    }
    expect(within(dialog).getAllByLabelText(/^Cantidad ·/)).toHaveLength(USD_DENOMINATIONS.length);
    expect(within(dialog).getByLabelText("Notas de cierre")).toBeTruthy();
    expect(dialog.querySelector(".zh-money-value--grand")).toBeTruthy();
  });

  it.each([[100, "balanced", "Cuadre"], [99.99, "shortage", "Faltante"], [100.01, "surplus", "Sobrante"]] as const)(
    "presenta %s con el estado semántico %s sin tolerancias",
    (countedTotal, state, label) => {
      const { container } = render(<Harness countedTotal={countedTotal} />);
      expect(container.querySelector(`.cj-closing-difference--${state}`)?.textContent).toContain(label);
    },
  );

  it("asocia Confirmar cierre al formulario y Cancelar solo invoca la salida del modal", () => {
    const onClose = vi.fn();
    const onSubmit = vi.fn();
    render(<Harness onClose={onClose} onSubmit={onSubmit} />);
    const confirm = screen.getByRole("button", { name: "Confirmar Cierre" }) as HTMLButtonElement;
    expect(confirm.closest(".zh-modal-footer")).toBeTruthy();
    expect(confirm.form).toBe(screen.getByLabelText("Notas de cierre").closest("form"));
    fireEvent.click(screen.getByRole("button", { name: "Cancelar" }));
    expect(onClose).toHaveBeenCalledOnce();
    expect(onSubmit).not.toHaveBeenCalled();
    fireEvent.click(confirm);
    expect(onSubmit).toHaveBeenCalledOnce();
  });

  it("deshabilita cantidades, notas y acciones mientras se confirma o guarda", () => {
    render(<Harness saving />);
    expect((screen.getByLabelText("Cantidad · $100") as HTMLInputElement).disabled).toBe(true);
    expect((screen.getByLabelText("Notas de cierre") as HTMLTextAreaElement).disabled).toBe(true);
    expect((screen.getByRole("button", { name: "Cancelar" }) as HTMLButtonElement).disabled).toBe(true);
    expect((screen.getByRole("button", { name: "Cerrando..." }) as HTMLButtonElement).disabled).toBe(true);
  });
});
