// @vitest-environment jsdom
import { afterEach, describe, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { ZHCollectionCashCapture } from "./ZHCollectionCashCapture";
import { ZHCollectionMethod, ZHCollectionMethods } from "./ZHCollectionMethods";
import { ZHCollectionResult } from "./ZHCollectionResult";
import { ZHCollectionModal, ZHCollectionView } from "./ZHCollectionModal";

afterEach(cleanup);

describe("ZH Collection presentation contract", () => {
  it("renders consumer methods and composes a method-specific capture", () => {
    const select = vi.fn();
    render(<ZHCollectionMethods><ZHCollectionMethod title="Transfer" active={false}
      onClick={select}><input aria-label="Consumer reference" /></ZHCollectionMethod></ZHCollectionMethods>);
    fireEvent.click(screen.getByRole("button", { name: "Transfer" }));
    expect(select).toHaveBeenCalledOnce();
    expect(screen.getByLabelText("Consumer reference")).toBeTruthy();
  });

  it("delegates cash changes, quick amounts and clear without owning a balance", () => {
    const change = vi.fn();
    const quick = vi.fn();
    const clear = vi.fn();
    const view = render(<ZHCollectionCashCapture inputProps={{ id: "cash", value: "7", onChange: change }}
      exactAmount={7} quickAmounts={[13]} onQuickAmount={quick} onClear={clear} />);
    const input = screen.getByLabelText("Efectivo recibido", { selector: "input" });
    fireEvent.change(input, { target: { value: "8" } });
    expect(change).toHaveBeenCalledOnce();
    expect(quick).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole("button", { name: "Exacto" }));
    expect(quick).toHaveBeenCalledWith(7);
    fireEvent.click(screen.getByRole("button", { name: "$13" }));
    expect(quick).toHaveBeenCalledWith(13);
    fireEvent.click(screen.getByRole("button", { name: "Limpiar" }));
    expect(clear).toHaveBeenCalledOnce();
    view.rerender(<ZHCollectionCashCapture inputProps={{ id: "cash", value: "9", disabled: true }}
      exactAmount={9} quickAmounts={[13]} onQuickAmount={quick} onClear={clear} />);
    expect((input as HTMLInputElement).disabled).toBe(true);
    expect(screen.queryByRole("button")).toBeNull();
  });

  it("renders supplied result values and status without deriving financial rules", () => {
    const { container } = render(<ZHCollectionResult tone="warning" state="consumer-state"
      total={30} received={12} applied={8} showReceived={false} showCashReceived={false}
      highlight={{ label: "Consumer highlight", amount: 3 }} icon="schedule" label="Consumer status" />);
    expect(screen.getByRole("status").textContent).toContain("Consumer status");
    expect(container.querySelector("[data-collection-state=consumer-state]")).toBeTruthy();
    expect(container.querySelector(".zh-collection-result__highlight-amount")?.textContent).toBe("$3.00");
    expect(container.querySelectorAll(".zh-collection-result__rows dd")[1].textContent).toBe("$8.00");
  });

  it("omits only the duplicated total when the consumer supplies it elsewhere", () => {
    render(<ZHCollectionResult tone="warning" state="pending" total={30} showTotal={false}
      received={12} applied={18} showReceived={false} showCashReceived
      highlight={{ label: "Falta", amount: 12 }} icon="error" label="Falta por cobrar" />);
    expect(screen.queryByText("Total a cobrar")).toBeNull();
    expect(screen.getByText("Aplicado")).toBeTruthy();
    expect(screen.getByText("Efectivo recibido")).toBeTruthy();
    expect(screen.getByRole("status").textContent).toContain("Falta por cobrar");
  });
});

describe("ZHCollectionModal — composición controlada por el consumidor", () => {
  it("compone captura, resumen y acciones; Escape delega en el consumidor y el fondo no cierra", () => {
    const close = vi.fn();
    const { container } = render(
      <ZHCollectionModal open view="summary" title="Cobro" onClose={close}
        summary={<p>Consumer summary</p>} actions={<button type="button">Consumer action</button>}>
        <input aria-label="Consumer capture" />
      </ZHCollectionModal>,
    );
    expect(screen.getByText("Consumer summary")).toBeTruthy();
    expect(screen.getByRole("button", { name: "Consumer action" })).toBeTruthy();
    fireEvent.click(container.querySelector(".zh-modal-overlay")!);
    expect(close).not.toHaveBeenCalled();
    fireEvent.keyDown(window, { key: "Escape" });
    expect(close).toHaveBeenCalledOnce();
  });

  it("enfoca el control declarado y, al cambiar de vista, el primer control de la nueva vista", () => {
    const view = render(
      <ZHCollectionModal open view="summary" title="Cobro" onClose={vi.fn()}>
        <input aria-label="First" />
        <input aria-label="Preferred" data-collection-autofocus="true" />
      </ZHCollectionModal>,
    );
    expect(document.activeElement).toBe(screen.getByLabelText("Preferred"));
    view.rerender(
      <ZHCollectionModal open view="detail" title="Cobro" onClose={vi.fn()}>
        <ZHCollectionView title="Detail" actions={<button type="button">Back</button>}>
          <input aria-label="Detail field" />
        </ZHCollectionView>
      </ZHCollectionModal>,
    );
    expect(document.activeElement).toBe(screen.getByLabelText("Detail field"));
    expect(screen.getByRole("region", { name: "Detail" })).toBeTruthy();
    expect(screen.getAllByRole("dialog")).toHaveLength(1);
  });
});
