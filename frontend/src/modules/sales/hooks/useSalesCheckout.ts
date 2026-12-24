import { useCallback, useEffect, useState } from "react";
import { isEditableTarget } from "../../../lib/inputUtils";
import type { EmitBlocker, IssuePhase, SalesPageContext } from "./useSalesPage";

/** Vista activa del checkout: derivada de los estados de captura ya existentes del hook. */
export type SalesCheckoutView = "summary" | "detail" | "credit";

/**
 * ZH-COLLECTION-01 C03 — clasifica un bloqueante existente de `emitBlockers` (sin reglas nuevas):
 * el cobro y la configuración que solo depende de las formas de cobro elegidas se corrigen dentro
 * del checkout; cliente, productos, importes, documento, caja, Consumidor Final y la configuración
 * previa deben resolverse antes de abrirlo.
 */
export function isCheckoutCorrectableBlocker(
  blocker: EmitBlocker,
  configBlocksBeforeCollection: boolean,
): boolean {
  if (blocker.source === "payment") return true;
  return blocker.source === "config" && !configBlocksBeforeCollection;
}

export function canOpenSalesCheckout(
  ctx: Pick<SalesPageContext, "fieldDisabled" | "emitBlockers" | "configBlocksBeforeCollection">,
): boolean {
  return !ctx.fieldDisabled && ctx.emitBlockers.every((b) =>
    isCheckoutCorrectableBlocker(b, ctx.configBlocksBeforeCollection));
}

/**
 * Atajo F8 «Cobrar»: decisión pura. Nunca dispara con el foco en un control editable
 * (SALES-QUICK-CUSTOMER-MODAL-INPUT-FIX-07) ni con el checkout ya abierto: dentro del cobro la
 * confirmación es explícita (botón o Enter en los controles que lo declaran). `posActive` es falso
 * mientras otra vista cubre el POS (p. ej. la consulta rápida de facturas, SALES-POS-WORKSPACE-01).
 */
export function shouldTriggerF8Checkout(
  e: Pick<KeyboardEvent, "key" | "target">,
  ctx: { posActive: boolean; issuePhase: IssuePhase; checkoutOpen: boolean; canOpen: boolean },
): boolean {
  if (e.key !== "F8" || isEditableTarget(e.target)) return false;
  return ctx.posActive && ctx.issuePhase === "idle" && !ctx.checkoutOpen && ctx.canOpen;
}

/** Estado del checkout de Ventas; persistencia, autorización y emisión siguen en useSalesPage.
 * `posActive` falso suspende F8 y oculta el checkout sin perder lo capturado. */
export function useSalesCheckout(ctx: SalesPageContext, posActive = true) {
  const [open, setOpen] = useState(false);
  const [productFocusSignal, setProductFocusSignal] = useState(0);
  const canOpen = canOpenSalesCheckout(ctx);
  const hasLineIssues = ctx.lineIssues.length > 0;
  const view: SalesCheckoutView = ctx.modalDetail ? "detail" : ctx.modalCredit ? "credit" : "summary";
  // Oculto mientras se procesa o se muestra el resultado (un solo ZHModal a la vez); vuelve a
  // mostrarse con los datos conservados si la emisión regresa a 'idle' por un error corregible.
  const visible = open && posActive && ctx.isDraft && ctx.issuePhase === "idle" && !hasLineIssues;

  const openCheckout = useCallback(() => {
    if (hasLineIssues) { ctx.focusFirstInvalidLine(); return; }
    if (!canOpen || ctx.issuePhase !== "idle") return;
    setOpen(true);
  }, [hasLineIssues, canOpen, ctx]);

  const backToSummary = useCallback(() => {
    ctx.setModalDetail(false);
    ctx.setModalCredit(false);
  }, [ctx]);

  /** Regresa a productos conservando los cobros capturados. */
  const closeCheckout = useCallback(() => {
    backToSummary();
    setOpen(false);
    setProductFocusSignal((k) => k + 1);
  }, [backToSummary]);

  /** Escape / cerrar: desde una captura específica regresa al resumen; desde el resumen cierra. */
  const handleClose = useCallback(() => {
    if (view === "summary") closeCheckout();
    else backToSummary();
  }, [view, closeCheckout, backToSummary]);

  /** Única confirmación: revalida el estado vigente (`canEmit`) antes del flujo existente. */
  const confirm = useCallback(() => {
    if (!visible || view !== "summary" || !ctx.canEmit || ctx.saving) return;
    void ctx.confirmIssue();
  }, [visible, view, ctx]);

  /** Tras una emisión exitosa la nueva venta empieza sin checkout abierto. */
  const dismiss = useCallback(() => {
    backToSummary();
    setOpen(false);
  }, [backToSummary]);

  // Las líneas se corrigen en productos: el hook ya enfoca la primera línea observada.
  useEffect(() => {
    if (open && hasLineIssues) setOpen(false);
  }, [open, hasLineIssues]);

  useEffect(() => {
    function onKeyDown(e: KeyboardEvent) {
      if (!shouldTriggerF8Checkout(e, { posActive, issuePhase: ctx.issuePhase,
        checkoutOpen: open, canOpen: canOpen || hasLineIssues })) return;
      e.preventDefault();
      openCheckout();
    }
    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, [posActive, ctx.issuePhase, open, canOpen, hasLineIssues, openCheckout]);

  return { open, visible, view, canOpen, productFocusSignal, openCheckout, closeCheckout,
    backToSummary, handleClose, confirm, dismiss };
}

export type SalesCheckout = ReturnType<typeof useSalesCheckout>;
