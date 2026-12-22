// @vitest-environment jsdom
import { afterEach, describe, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { ZHCollectionCashCapture } from "./ZHCollectionCashCapture";
import { ZHCollectionMethod, ZHCollectionMethods } from "./ZHCollectionMethods";
import { ZHCollectionResult } from "./ZHCollectionResult";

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
      quickAmounts={[13]} onQuickAmount={quick} onClear={clear} />);
    const input = screen.getByLabelText("Efectivo recibido", { selector: "input" });
    fireEvent.change(input, { target: { value: "8" } });
    expect(change).toHaveBeenCalledOnce();
    fireEvent.click(screen.getByRole("button", { name: "$13" }));
    expect(quick).toHaveBeenCalledWith(13);
    fireEvent.click(screen.getByRole("button", { name: "Limpiar" }));
    expect(clear).toHaveBeenCalledOnce();
    view.rerender(<ZHCollectionCashCapture inputProps={{ id: "cash", value: "9", disabled: true }}
      quickAmounts={[13]} onQuickAmount={quick} onClear={clear} />);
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
});
