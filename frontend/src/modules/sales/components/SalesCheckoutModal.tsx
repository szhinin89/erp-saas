import { ZHCollectionModal } from "../../../components/zh/collection/ZHCollectionModal";
import { ZHBtn } from "../../../components/zh/ZHForm";
import { ZHMoneyValue } from "../../../components/zh/ZHMoneyValue";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import type { SalesPageContext } from "../hooks/useSalesPage";
import { isCheckoutCorrectableBlocker, type SalesCheckout } from "../hooks/useSalesCheckout";
import { deriveDetailReference } from "../utils/paymentDetailReference";
import { CreditSimulatorCapture } from "./CreditSimulatorCapture";
import { PaymentDetailCapture } from "./PaymentDetailCapture";
import { PaymentMethodsSection } from "./PaymentMethodsSection";
import { remainingToCollect } from "./paymentRemaining";

export interface SalesCheckoutModalProps {
  ctx: SalesPageContext;
  checkout: SalesCheckout;
  commercialLocked?: boolean;
}

/** Resumen del documento (antes en el confirmador de emisión) e importes del cobro ya calculados. */
function CheckoutSummary({ ctx }: { ctx: SalesPageContext }) {
  const c = ctx.collection;
  const s = ctx.summary;
  const creditPm = ctx.paymentMethods.find((pm) => pm.isCreditAllowed);
  const credit = creditPm ? (ctx.payments.find((p) => p.paymentMethodId === creditPm.id)?.amount ?? 0) : 0;
  return (
    <>
      <div className="sales-checkout-total">
        <span className="zh-section-title">Total a cobrar</span>
        <ZHMoneyValue value={c.total} precision="money" emphasis="grand" />
      </div>
      <details className="sales-checkout-fiscal">
        <summary>Detalle fiscal y cliente</summary>
        <dl className="zh-description-grid sales-checkout-summary" aria-label="Resumen de la factura">
          <dt>Cliente</dt>
          <dd>{ctx.customerProfile?.name || "—"}</dd>
          <dt>Nro. de productos</dt>
          <dd>{ctx.lines.length}</dd>
          <dt>Subtotal</dt>
          <dd><ZHMoneyValue value={s.subtotal} precision="money" /></dd>
          <dt>Descuento</dt>
          <dd><ZHMoneyValue value={s.discount} precision="money" /></dd>
          <dt>IVA</dt>
          <dd><ZHMoneyValue value={s.vat} precision="tax" /></dd>
          {(s.ice ?? 0) > 0 && (<><dt>ICE</dt><dd><ZHMoneyValue value={s.ice} precision="tax" /></dd></>)}
          {(s.irbpnr ?? 0) > 0 && (<><dt>IRBPNR</dt><dd><ZHMoneyValue value={s.irbpnr} precision="tax" /></dd></>)}
        </dl>
      </details>
      {/* Crédito y anticipos cubren el total sin ser dinero recibido: se rotulan aparte. */}
      <dl className="zh-description-grid sales-checkout-summary" aria-label="Resumen del cobro">
        {c.advanceApplied > 0 && (<><dt>Anticipos aplicados (no es dinero recibido)</dt>
          <dd><ZHMoneyValue value={c.advanceApplied} precision="money" /></dd></>)}
        {credit > 0 && (<><dt>A crédito (cuenta por cobrar)</dt>
          <dd><ZHMoneyValue value={credit} precision="money" /></dd></>)}
        {c.cashApplied > 0 && (<><dt>Importe asignado a efectivo</dt>
          <dd><ZHMoneyValue value={c.cashApplied} precision="money" /></dd></>)}
      </dl>
    </>
  );
}

/** ZH-COLLECTION-01 C03 — checkout de la factura: captura existente, resumen y una sola confirmación. */
export function SalesCheckoutModal({ ctx, checkout, commercialLocked = false }: SalesCheckoutModalProps) {
  const prior = ctx.emitBlockers.filter((b) => !isCheckoutCorrectableBlocker(b, ctx.configBlocksBeforeCollection));
  const firstBlocker = ctx.emitBlockers[0]?.message;
  const detailPm = ctx.paymentMethods.find((pm) => pm.id === ctx.detailMethodId);

  const capture = checkout.view === "detail" ? (
    <PaymentDetailCapture
      methodName={ctx.detailMethodName}
      detailType={ctx.detailMethodType}
      requiresReference={detailPm?.requiresReference ?? false}
      bankAccountOptions={ctx.bankAccountOptions}
      initialRows={ctx.detailRows}
      initialKey={ctx.detailKey}
      available={remainingToCollect(ctx, ctx.detailMethodId)}
      onConfirm={(rows) => {
        // POS-CASH-ONLY-FOLLOWS-TOTAL-01: misma base con la que se calculó `available`.
        const base = ctx.paymentsForAdditionalMethod(ctx.detailMethodId);
        ctx.setInvoicePayments(() => [
          ...base.filter((p) => p.paymentMethodId !== ctx.detailMethodId),
          ...rows.map((r) => ({
            _key: ctx.payKey + r._k,
            paymentMethodId: ctx.detailMethodId,
            amount: r.amount,
            // SALES-TRANSFER-PAYMENT-REFERENCE-PAYLOAD-01: la referencia capturada viaja a payments[].reference.
            reference: deriveDetailReference(ctx.detailMethodType, r),
            cardDetail: r.card ?? null,
            transferDetail: r.transfer ?? null,
            chequeDetail: r.cheque ?? null,
          })),
        ]);
        ctx.setPayKey((k) => k + rows.length + 1);
        ctx.setModalDetail(false);
      }}
      onCancel={checkout.backToSummary}
    />
  ) : checkout.view === "credit" ? (
    <CreditSimulatorCapture
      amount={ctx.creditAmount}
      rows={ctx.creditRows}
      paymentTermName={ctx.selectedPt?.name}
      installments={ctx.selectedPt?.installments}
      daysBetween={ctx.selectedPt?.daysBetweenInstallments}
      issueDate={ctx.formWatch.issueDate || ""}
      isManual={ctx.scheduleIsManual}
      onRowsChange={ctx.setCreditRows}
      onRecalculate={() => ctx.setCreditRows(ctx.simulateCreditInstallments(ctx.creditAmount))}
      onConfirm={(rows, totalAmount) => {
        // ADR-033, Fase 4: el cronograma confirmado se envía al guardar el borrador (persistDraft).
        ctx.setConfirmedScheduleRows(rows);
        ctx.setScheduleIsManual(true);
        const creditPm = ctx.paymentMethods.find((p) => p.isCreditAllowed);
        if (creditPm) {
          const base = ctx.paymentsForAdditionalMethod(creditPm.id);
          const exists = base.some((p) => p.paymentMethodId === creditPm.id);
          ctx.setInvoicePayments(() => exists
            ? base.map((p) => (p.paymentMethodId === creditPm.id ? { ...p, amount: totalAmount } : p))
            : [...base, { _key: ctx.payKey, paymentMethodId: creditPm.id, amount: totalAmount, reference: null }]);
          if (!ctx.payments.some((p) => p.paymentMethodId === creditPm.id)) ctx.setPayKey((k) => k + 1);
        }
        ctx.setModalCredit(false);
      }}
      onCancel={checkout.backToSummary}
    />
  ) : (
    <PaymentMethodsSection ctx={ctx} showCollectionTotal={false} commercialLocked={commercialLocked} onConfirmShortcut={checkout.confirm} />
  );

  return (
    <ZHCollectionModal
      open={checkout.visible}
      view={checkout.view}
      title={ctx.isElectronic ? "Cobrar y emitir factura electrónica" : "Cobrar y emitir factura"}
      closeLabel={checkout.view === "summary" ? "Volver a productos" : "Volver al cobro"}
      onClose={checkout.handleClose}
      summary={
        <>
          <CheckoutSummary ctx={ctx} />
          {ctx.isElectronic && ctx.isConsumerFinalCustomer && (
            <ZHPageNotice variant="warning"
              message="Desde el 01/01/2026, una vez transmitida al SRI, esta factura no admite notas de crédito. Verifique el receptor antes de emitir; si necesita identificar al cliente, cámbielo ahora." />
          )}
          {ctx.saveError && (
            <div className="sales-checkout-save-error">
              <ZHPageNotice variant="error" message={ctx.saveError.title} detail={ctx.saveError.detail} />
              <ZHBtn variant="secondary" size="sm" onClick={() => ctx.setSaveError(null)}>Revisar y reintentar</ZHBtn>
            </div>
          )}
          {prior.filter((b) => b.source !== "document").map((b) => (
            <ZHPageNotice key={`${b.source}-${b.message}`} variant="warning" message={b.message} />
          ))}
          <p className="zh-confirm-message">
            {ctx.isElectronic
              ? "Esta acción emitirá la factura electrónica y no podrá editarse posteriormente."
              : "Esta acción emitirá la factura y no podrá editarse posteriormente."}
          </p>
        </>
      }
      actions={checkout.view === "summary" ? (
        <>
          <ZHBtn type="button" variant="ghost" size="md" onClick={checkout.closeCheckout}>
            Volver a productos
          </ZHBtn>
          <ZHBtn type="button" variant="primary" size="md" onClick={checkout.confirm}
            disabled={!ctx.canEmit || ctx.saving}
            title={!ctx.canEmit && firstBlocker ? `No se puede emitir: ${firstBlocker}` : undefined}>
            Confirmar cobro y emitir
          </ZHBtn>
        </>
      ) : undefined}
    >
      <div className="sales-checkout-capture">{capture}</div>
    </ZHCollectionModal>
  );
}
