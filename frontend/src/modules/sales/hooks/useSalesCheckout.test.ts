// @vitest-environment jsdom
import { describe, it, expect, vi, afterEach } from "vitest";
import { act, cleanup, renderHook } from "@testing-library/react";
import type { EmitBlocker, SalesPageContext } from "./useSalesPage";
import {
  canOpenSalesCheckout,
  isCheckoutCorrectableBlocker,
  shouldTriggerF8Checkout,
  useSalesCheckout,
} from "./useSalesCheckout";

afterEach(cleanup);

const PAYMENT: EmitBlocker = { source: "payment", message: "Complete el cobro en Formas de Cobro." };
const CONFIG: EmitBlocker = { source: "config", message: "Revise la configuración de venta: Forma de pago SRI por defecto." };
const CUSTOMER: EmitBlocker = { source: "customer", message: "Seleccione un cliente para comenzar." };
const DOCUMENT: EmitBlocker = { source: "document", message: "Línea rechazada." };

const READY = { posActive: true, issuePhase: "idle" as const, checkoutOpen: false, canOpen: true };

describe("ZH-COLLECTION-01 C03 — clasificación de emitBlockers", () => {
  it("cobro y configuración dependiente del cobro se corrigen dentro del checkout", () => {
    expect(isCheckoutCorrectableBlocker(PAYMENT, false)).toBe(true);
    expect(isCheckoutCorrectableBlocker(CONFIG, false)).toBe(true);
  });

  it("configuración previa, guardado y datos de la factura bloquean la apertura", () => {
    expect(isCheckoutCorrectableBlocker(CONFIG, true)).toBe(false);
    expect(isCheckoutCorrectableBlocker(DOCUMENT, false)).toBe(false);
    expect(isCheckoutCorrectableBlocker(CUSTOMER, false)).toBe(false);
  });

  it("canOpenSalesCheckout exige formulario habilitado y solo bloqueantes corregibles", () => {
    const base = { fieldDisabled: false, configBlocksBeforeCollection: false };
    expect(canOpenSalesCheckout({ ...base, emitBlockers: [PAYMENT, CONFIG] })).toBe(true);
    expect(canOpenSalesCheckout({ ...base, emitBlockers: [PAYMENT, CUSTOMER] })).toBe(false);
    expect(canOpenSalesCheckout({ ...base, fieldDisabled: true, emitBlockers: [] })).toBe(false);
  });
});

describe("shouldTriggerF8Checkout", () => {
  it("con el foco en un control editable F8 no abre el cobro", () => {
    for (const tag of ["input", "textarea", "select"]) {
      expect(shouldTriggerF8Checkout({ key: "F8", target: document.createElement(tag) }, READY)).toBe(false);
    }
    const div = document.createElement("div");
    div.setAttribute("contenteditable", "true");
    expect(shouldTriggerF8Checkout({ key: "F8", target: div }, READY)).toBe(false);
  });

  it("fuera de un control editable respeta POS activo, fase, checkout abierto y bloqueantes previos", () => {
    const button = document.createElement("button");
    expect(shouldTriggerF8Checkout({ key: "F8", target: button }, READY)).toBe(true);
    expect(shouldTriggerF8Checkout({ key: "F8", target: null }, READY)).toBe(true);
    expect(shouldTriggerF8Checkout({ key: "F8", target: button }, { ...READY, posActive: false })).toBe(false);
    expect(shouldTriggerF8Checkout({ key: "F8", target: button }, { ...READY, issuePhase: "processing" })).toBe(false);
    expect(shouldTriggerF8Checkout({ key: "F8", target: button }, { ...READY, checkoutOpen: true })).toBe(false);
    expect(shouldTriggerF8Checkout({ key: "F8", target: button }, { ...READY, canOpen: false })).toBe(false);
    expect(shouldTriggerF8Checkout({ key: "Enter", target: button }, READY)).toBe(false);
  });
});

type FakeCtx = SalesPageContext & { confirmIssue: ReturnType<typeof vi.fn> };

function fakeCtx(overrides: Partial<Record<keyof SalesPageContext, unknown>> = {}): FakeCtx {
  return {
    isDraft: true,
    issuePhase: "idle",
    fieldDisabled: false,
    saving: false,
    canEmit: false,
    emitBlockers: [PAYMENT],
    configBlocksBeforeCollection: false,
    lineIssues: [],
    modalDetail: false,
    modalCredit: false,
    setModalDetail: vi.fn(),
    setModalCredit: vi.fn(),
    focusFirstInvalidLine: vi.fn(),
    confirmIssue: vi.fn(async () => {}),
    ...overrides,
  } as unknown as FakeCtx;
}

function setup(initial: FakeCtx, posActive = true) {
  return renderHook(({ ctx, active }) => useSalesCheckout(ctx, active), {
    initialProps: { ctx: initial, active: posActive },
  });
}

describe("useSalesCheckout", () => {
  it("abre antes de completar el cobro (botón y F8) sin persistir ni autorizar", () => {
    const ctx = fakeCtx();
    const { result } = setup(ctx);
    act(() => result.current.openCheckout());
    expect(result.current.visible).toBe(true);
    act(() => result.current.closeCheckout());
    expect(result.current.open).toBe(false);
    act(() => { window.dispatchEvent(new KeyboardEvent("keydown", { key: "F8" })); });
    expect(result.current.visible).toBe(true);
    act(() => result.current.handleClose());
    expect(result.current.open).toBe(false);
    expect(ctx.confirmIssue).not.toHaveBeenCalled();
  });

  it("bloqueantes previos impiden abrir; líneas observadas llevan a la primera", () => {
    const blocked = fakeCtx({ emitBlockers: [CUSTOMER, PAYMENT] });
    const { result } = setup(blocked);
    act(() => result.current.openCheckout());
    expect(result.current.open).toBe(false);
    const withLines = fakeCtx({ lineIssues: [{ key: "1" }] as unknown as SalesPageContext["lineIssues"] });
    const second = setup(withLines);
    act(() => second.result.current.openCheckout());
    expect(second.result.current.open).toBe(false);
    expect(withLines.focusFirstInvalidLine).toHaveBeenCalledOnce();
  });

  it("Escape regresa de la captura específica sin cerrar; desde el resumen cierra y reenfoca productos", () => {
    const ctx = fakeCtx({ modalDetail: true });
    const { result, rerender } = setup(ctx);
    act(() => result.current.openCheckout());
    expect(result.current.view).toBe("detail");
    act(() => result.current.handleClose());
    expect(ctx.setModalDetail).toHaveBeenCalledWith(false);
    expect(result.current.open).toBe(true);
    rerender({ ctx: { ...ctx, modalDetail: false } as FakeCtx, active: true });
    const signal = result.current.productFocusSignal;
    act(() => result.current.handleClose());
    expect(result.current.open).toBe(false);
    expect(result.current.productFocusSignal).toBe(signal + 1);
  });

  it("confirma solo con canEmit vigente y una sola vez por intento", () => {
    const pending = fakeCtx();
    const { result, rerender } = setup(pending);
    act(() => result.current.openCheckout());
    act(() => result.current.confirm());
    expect(pending.confirmIssue).not.toHaveBeenCalled();
    const ready = fakeCtx({ canEmit: true, emitBlockers: [] });
    rerender({ ctx: ready, active: true });
    act(() => result.current.confirm());
    expect(ready.confirmIssue).toHaveBeenCalledOnce();
    rerender({ ctx: { ...ready, saving: true } as FakeCtx, active: true });
    act(() => result.current.confirm());
    rerender({ ctx: { ...ready, issuePhase: "processing" } as FakeCtx, active: true });
    act(() => result.current.confirm());
    expect(ready.confirmIssue).toHaveBeenCalledOnce();
  });

  it("se oculta durante el procesamiento y reaparece con los datos si la emisión vuelve a idle", () => {
    const ctx = fakeCtx({ canEmit: true, emitBlockers: [] });
    const { result, rerender } = setup(ctx);
    act(() => result.current.openCheckout());
    rerender({ ctx: { ...ctx, issuePhase: "processing" } as FakeCtx, active: true });
    expect(result.current.visible).toBe(false);
    rerender({ ctx: { ...ctx, issuePhase: "error" } as FakeCtx, active: true });
    expect(result.current.visible).toBe(false);
    rerender({ ctx, active: true });
    expect(result.current.visible).toBe(true);
  });

  it("con el POS cubierto (consulta de facturas) F8 no abre y el checkout abierto se oculta sin perderse", () => {
    const ctx = fakeCtx();
    const covered = setup(ctx, false);
    act(() => { window.dispatchEvent(new KeyboardEvent("keydown", { key: "F8" })); });
    expect(covered.result.current.open).toBe(false);

    const { result, rerender } = setup(ctx);
    act(() => result.current.openCheckout());
    rerender({ ctx, active: false });
    expect(result.current.visible).toBe(false);
    expect(result.current.open).toBe(true);
    rerender({ ctx, active: true });
    expect(result.current.visible).toBe(true);
  });

  it("líneas observadas por el servidor cierran el checkout; la nueva venta lo descarta", () => {
    const ctx = fakeCtx();
    const { result, rerender } = setup(ctx);
    act(() => result.current.openCheckout());
    rerender({ ctx: { ...ctx, lineIssues: [{ key: "1" }] } as unknown as FakeCtx, active: true });
    expect(result.current.open).toBe(false);
    rerender({ ctx, active: true });
    act(() => result.current.openCheckout());
    act(() => result.current.dismiss());
    expect(result.current.open).toBe(false);
  });
});
