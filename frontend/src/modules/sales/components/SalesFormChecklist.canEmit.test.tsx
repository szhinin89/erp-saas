// @vitest-environment jsdom
import { describe, it, expect, afterEach, vi } from "vitest";
import { render, screen, cleanup } from "@testing-library/react";
import type { SalesPageContext, EmitBlocker } from "../hooks/useSalesPage";
import { canOpenSalesCheckout, type SalesCheckout } from "../hooks/useSalesCheckout";
import { SalesFormChecklist } from "./SalesFormChecklist";
import { EmitButton } from "./EmitButton";

// POS-CANEMIT-SSOT-01 — checklist y botón principal leen la MISMA fuente (ctx.canEmit /
// ctx.emitBlockers). ZH-COLLECTION-01 C03: «Cobrar (F8)» solo se bloquea por bloqueantes previos.

afterEach(() => cleanup());

function ctx(canEmit: boolean, emitBlockers: EmitBlocker[] = []): SalesPageContext {
  return {
    canEmit,
    emitBlockers,
    configBlocksBeforeCollection: false,
    lineIssues: [],
    isElectronic: false,
    fieldDisabled: false,
  } as unknown as SalesPageContext;
}

function checkoutFor(c: SalesPageContext): SalesCheckout {
  return { canOpen: canOpenSalesCheckout(c), openCheckout: vi.fn() } as unknown as SalesCheckout;
}

function renderButton(c: SalesPageContext) {
  return render(<EmitButton ctx={c} checkout={checkoutFor(c)} />);
}

const CONSUMER_FINAL: EmitBlocker = {
  source: "consumerFinal",
  message:
    "El total supera el monto permitido para Consumidor Final — seleccione un cliente identificado.",
};
const PAYMENT: EmitBlocker = { source: "payment", message: "Complete el cobro en Formas de Cobro." };

describe("SalesFormChecklist = canEmit", () => {
  it("canEmit=true → 'Listo para emitir' y Cobrar está habilitado", () => {
    render(<SalesFormChecklist ctx={ctx(true)} />);
    renderButton(ctx(true));
    expect(screen.getByText("Listo para emitir")).toBeTruthy();
    expect((screen.getByRole("button", { name: /Cobrar \(F8\)/ }) as HTMLButtonElement).disabled).toBe(false);
  });

  it("Consumidor Final excedido: NUNCA 'Listo para emitir' y Cobrar queda bloqueado", () => {
    render(<SalesFormChecklist ctx={ctx(false, [CONSUMER_FINAL])} />);
    renderButton(ctx(false, [CONSUMER_FINAL]));
    expect(screen.queryByText("Listo para emitir")).toBeNull();
    expect(screen.getByText(CONSUMER_FINAL.message)).toBeTruthy();
    expect((screen.getByRole("button", { name: /Cobrar \(F8\)/ }) as HTMLButtonElement).disabled).toBe(true);
  });

  it("muestra SOLO el primer bloqueante (orden del hook), no la lista completa", () => {
    render(<SalesFormChecklist ctx={ctx(false, [CONSUMER_FINAL, PAYMENT])} />);
    expect(screen.getByText(CONSUMER_FINAL.message)).toBeTruthy();
    expect(screen.queryByText(PAYMENT.message)).toBeNull();
  });
});

describe("Cobrar (F8) — bloqueantes previos vs. corregibles en el cobro", () => {
  it("cobro pendiente: Cobrar habilitado (se corrige dentro del checkout)", () => {
    renderButton(ctx(false, [PAYMENT]));
    const button = screen.getByRole("button", { name: /Cobrar \(F8\)/ }) as HTMLButtonElement;
    expect(button.disabled).toBe(false);
    expect(button.getAttribute("title")).toBeNull();
  });

  it("bloqueante previo: el motivo queda solo como title accesible, sin texto visible extra", () => {
    const { container } = renderButton(ctx(false, [CONSUMER_FINAL, PAYMENT]));
    const button = screen.getByRole("button", { name: /Cobrar \(F8\)/ });
    expect(button.getAttribute("title")).toBe(`No se puede cobrar: ${CONSUMER_FINAL.message}`);
    expect(container.querySelector(".sf-save-tooltip")).toBeNull();
    expect(screen.queryByText(CONSUMER_FINAL.message)).toBeNull();
  });
});
