import { ZHCollectionMethods, ZHCollectionMethod } from "../../../components/zh/collection/ZHCollectionMethods";
import { ZHCollectionCashCapture } from "../../../components/zh/collection/ZHCollectionCashCapture";
import { ZHCollectionResult } from "../../../components/zh/collection/ZHCollectionResult";
import { PaymentConditionSection } from "./PaymentConditionSection";
import { useRef } from "react";
import { ZHIconButton } from "../../../components/zh/ZHIconButton";
import { ZHMoneyValue } from "../../../components/zh/ZHMoneyValue";
import { ZHFieldHelp } from "../../../components/zh/help";
import { HELP_KEYS } from "../../../help";
import { ZhDecimalInput } from "../../../components/zh/inputs";
import { formatDecimalDisplay, formatMoneyWithSymbol } from "../../../lib/sanitizers";
import { getPrecisionPolicy } from "../../../lib/config/precisionPolicy.config";
import { usePrecisionDecimals } from "../../../hooks/usePrecisionPolicy";
import type { SalesPageContext } from "../hooks/useSalesPage";
import {
  quickTenderAmounts,
  type SalesCollectionStatus,
} from "../utils/salesCollectionStatus";
import { remainingToCollect } from "./paymentRemaining";
import { SalesCustomerAdvancesSection } from "./SalesCustomerAdvancesSection";

export interface PaymentMethodsSectionProps {
  ctx: SalesPageContext;
  commercialLocked?: boolean;
  showCollectionTotal?: boolean;
  /** Enter en "Efectivo recibido": confirmación del checkout, que revalida `canEmit`. */
  onConfirmShortcut?: () => void;
}

/**
 * SALES-PAYMENT-METHOD-SRI-MAPPING-SSOT-01: resuelve el código SRI ("formaPago" del XML) que
 * corresponde a una forma de cobro concreta — SIEMPRE PaymentMethod.sriPaymentMethodCode primero
 * (mapeo configurado en Configuración → Métodos de Pago), y solo si esa forma de cobro no tiene
 * mapeo propio cae al default de empresa (ctx.formWatch.sriPaymentMethodCode, ya resuelto por el
 * backend/precargado en el header). Ningún código SRI se hardcodea aquí — ambos valores vienen de
 * catálogo/config real. Undefined = ni mapeo propio ni default de empresa configurados.
 */
function resolveSriPaymentMethodCode(
  ctx: SalesPageContext,
  paymentMethodId: string,
): string | undefined {
  const pm = ctx.paymentMethods.find((p) => p.id === paymentMethodId);
  return pm?.sriPaymentMethodCode || ctx.formWatch.sriPaymentMethodCode || undefined;
}

const STATE_ICON: Record<SalesCollectionStatus["tone"], string> = {
  success: "check_circle",
  neutral: "schedule",
  warning: "error",
  error: "error",
};

/** Cifra destacada de la tarjeta: Vuelto / Falta / Excede — solo cuando existe. */
function highlightOf(c: SalesCollectionStatus): { label: string; amount: number } | null {
  if (c.state === "change") return { label: "Vuelto", amount: c.cashChange };
  if (c.state === "cashShort" || c.state === "pending") return { label: "Falta", amount: c.amount ?? 0 };
  if (c.state === "exceeds") return { label: "Excede", amount: c.amount ?? 0 };
  return null;
}

/** Texto del estado único (pie de la tarjeta). Las cifras ya están en la tarjeta. */
const STATE_LABEL: Partial<Record<SalesCollectionStatus["state"], string>> = {
  change: "Cobro completo",
  complete: "Cobro completo",
  cashShort: "Falta por cobrar",
  pending: "Falta por cobrar",
};


// ── Payment Methods Section ─────────────────────────────────────────────
// POS-COLLECTION-INLINE-B-01 — flujo B inline: Forma de cobro → (Efectivo) Efectivo recibido
// (campo ancho + montos rápidos) → UNA tarjeta de resultado (Total / Recibido / Vuelto·Falta +
// estado único) → Emitir.
// - Efectivo como ÚNICO cobro: el cajero edita solo "Efectivo recibido"; lo aplicado a la factura
//   es derivado (sigue al total, ver useSalesPage POS-CASH-ONLY-FOLLOWS-TOTAL-01) y no se muestra
//   como un segundo campo de dinero idéntico.
// - Multipago: cada forma de cobro conserva su monto "Aplicado" explícito; Efectivo además pide
//   "Efectivo recibido" para el vuelto.
export function PaymentMethodsSection({ ctx, commercialLocked = false, showCollectionTotal = true, onConfirmShortcut }: PaymentMethodsSectionProps) {
  // Presentación de textos compuestos: semántica declarada (04E). Los `factor` de redondeo siguen
  // leyendo la escala de money de la policy (cálculo).
  const moneyDecimals = usePrecisionDecimals("money");
  const cashInputRef = useRef<HTMLInputElement>(null);
  const c = ctx.collection;
  const isMultiPayment = ctx.payments.filter((p) => p.amount > 0).length > 1;

  const focusCashReceived = () => {
    // El bloque de efectivo se monta en el render siguiente al primer cobro en efectivo.
    setTimeout(() => cashInputRef.current?.focus({ preventScroll: true }), 0);
  };

  return (
    <div className="sf-sidebar__section">
      <div className="sf-sidebar__header zh-section-title">
        <span className="material-symbols-outlined sf-sidebar__header-icon">
          payments
        </span>
        Formas de Cobro
        <ZHFieldHelp helpKey={HELP_KEYS.SALES_PAYMENTS_SECTION} />
        {!ctx.readOnly && ctx.payments.length > 0 && (
          <span
            className="material-symbols-outlined sf-sidebar__header-right zh-icon-md"
            title="Limpiar cobros"
            onClick={() => {
              ctx.setInvoicePayments([]);
              ctx.setCashReceivedInput("");
            }}
          >
            delete_sweep
          </span>
        )}
      </div>
      {ctx.readOnly ? (
        <div className="sales-payment-readonly-list">
          {(ctx.editing?.payments ?? [])
            .filter((p) => p.amount > 0)
            .map((p) => (
              <div key={p.id} className="sales-payment-chip">
                {p.paymentMethodName}{" "}
                <span className="sales-payment-chip__amount">
                  <ZHMoneyValue
                    value={p.amount}
                    precision="money"
                  />
                </span>
              </div>
            ))}
          {(() => {
            // SALES-PAYMENT-TOLERANCE-NOTE-01: el monto mostrado arriba es SIEMPRE el cobro real
            // (nunca se falsea mostrando el total como si se hubiera cobrado exacto). ADR-053 §20:
            // desde el cuadre exacto ninguna factura nueva difiere; una factura anterior que se
            // autorizó con diferencia la muestra tal cual, sin presentarla como saldada.
            const policy = getPrecisionPolicy();
            const factor = 10 ** policy.moneyDecimals;
            const total = ctx.grandTotal ?? 0; // sin total vigente no hay diferencia que aclarar
            const paid = (ctx.editing?.payments ?? []).reduce(
              (s, p) => s + (p.amount || 0),
              0,
            ) + (ctx.editing?.advanceAppliedAmount ?? 0);
            const diff = Math.round((total - paid) * factor) / factor;
            const absDiff = Math.abs(diff);
            if (total <= 0 || absDiff === 0) {
              return null;
            }
            return (
              <div className="sales-payment-tolerance-note">
                Diferencia de {formatMoneyWithSymbol(absDiff, moneyDecimals)} entre los cobros y el
                total de la factura
              </div>
            );
          })()}
          <SalesCustomerAdvancesSection ctx={ctx} />
        </div>
      ) : (
        <>
          <PaymentConditionSection ctx={ctx} commercialLocked={commercialLocked} />
          <SalesCustomerAdvancesSection ctx={ctx} />
          <ZHCollectionMethods>
            {ctx.paymentMethods.map((pm) => {
              const entries = ctx.payments.filter(
                (ip) => ip.paymentMethodId === pm.id,
              );
              const entry = entries[0];
              const totalForMethod = entries.reduce(
                (s, e) => s + (e.amount || 0),
                0,
              );
              const hasValue = totalForMethod > 0;
              const isCredit = pm.isCreditAllowed;
              const isCash = ctx.isCashMethodId(pm.id);
              // BUGFIX-SALES-CREDIT-PAYMENT-CONSISTENCY-01: el backend bloquea Contado + método
              // Crédito (AuthorizeSalesInvoiceHandler) — se deshabilita aquí para prevenir el
              // intento, nunca reemplaza esa validación.
              const creditTileDisabled =
                ctx.fieldDisabled || (isCredit && !ctx.isCreditTerm);
              const calcRemaining = () =>
                Math.max(0, remainingToCollect(ctx, pm.id));
              // Monto aplicado editable solo en multipago: con Efectivo único lo aplicado es
              // derivado del total y el cajero solo escribe "Efectivo recibido".
              const showAppliedInput =
                hasValue && !isCredit && !pm.requiresReference && !(isCash && c.isCashOnly);

              return (
                  <ZHCollectionMethod
                    key={pm.id}
                    icon={isCash ? "payments" : isCredit ? "schedule" : pm.detailType === "Card"
                      ? "credit_card" : pm.detailType === "Transfer" ? "account_balance"
                        : pm.detailType === "Check" ? "receipt_long" : "wallet"}
                    active={hasValue}
                    disabled={creditTileDisabled}
                    title={pm.name}
                    subtitle={
                      isCredit && !ctx.isCreditTerm
                        ? "Requiere condición de pago a crédito"
                        : undefined
                    }
                    onClick={() => {
                      if (creditTileDisabled) return;
                      if (isCredit) {
                        const rem = calcRemaining();
                        ctx.setCreditAmount(rem);
                        ctx.setCreditRows(ctx.simulateCreditInstallments(rem));
                        ctx.setModalCredit(true);
                      } else if (pm.requiresReference) {
                        ctx.setDetailMethodId(pm.id);
                        ctx.setDetailMethodType(pm.detailType);
                        ctx.setDetailMethodName(pm.name);
                        const existing = ctx.payments.filter(
                          (p) => p.paymentMethodId === pm.id,
                        );
                        if (existing.length > 0) {
                          ctx.setDetailRows(
                            existing.map((e, i) => ({
                              _k: i + 1,
                              amount: e.amount,
                              card:
                                pm.detailType === "Card"
                                  ? (e.cardDetail ?? {})
                                  : undefined,
                              transfer:
                                pm.detailType === "Transfer"
                                  ? (e.transferDetail ?? {})
                                  : undefined,
                              cheque:
                                pm.detailType === "Check"
                                  ? (e.chequeDetail ?? {})
                                  : undefined,
                            })),
                          );
                          ctx.setDetailKey(existing.length + 1);
                        } else {
                          ctx.setDetailRows([]);
                          ctx.setDetailKey(1);
                        }
                        ctx.setModalDetail(true);
                      } else if (!hasValue) {
                        const rem = calcRemaining();
                        if (rem > 0) {
                          const base = ctx.paymentsForAdditionalMethod(pm.id);
                          ctx.setInvoicePayments([
                            ...base,
                            {
                              _key: ctx.payKey,
                              paymentMethodId: pm.id,
                              amount: rem,
                              reference: null,
                            },
                          ]);
                          ctx.setPayKey((k) => k + 1);
                        }
                        if (isCash) focusCashReceived();
                      } else if (isCash) {
                        focusCashReceived();
                      }
                    }}
                  >
                  {showAppliedInput && (
                    <div className="sales-payment-amount-row">
                      <span className="sales-payment-applied-label">Aplicado $</span>
                      <ZhDecimalInput
                        precision="money"
                        positiveOnly
                        aria-label={`Monto aplicado ${pm.name}`}
                        // Valor canónico: el input (precision="money") decide la escala (04G).
                        defaultValue={entry!.amount}
                        disabled={ctx.fieldDisabled}
                        onBlur={(e) => {
                          const val = Number(e.target.value) || 0;
                          if (val > 0) {
                            ctx.setInvoicePayments((prev) =>
                              prev.map((p) =>
                                p._key === entry!._key
                                  ? { ...p, amount: val }
                                  : p,
                              ),
                            );
                          } else {
                            ctx.setInvoicePayments((prev) =>
                              prev.filter((p) => p._key !== entry!._key),
                            );
                          }
                        }}
                        className="sales-payment-input"
                      />
                      <ZHIconButton
                        icon="close"
                        title="Eliminar pago"
                        variant="danger"
                        onClick={() =>
                          ctx.setInvoicePayments((prev) =>
                            prev.filter((p) => p._key !== entry!._key),
                          )
                        }
                      />
                    </div>
                  )}
                  {/* Efectivo único: sin controles extra bajo la forma de cobro — el recorrido sigue
                      directo a "Efectivo recibido". Se quita con "Limpiar cobros" del encabezado, o
                      eligiendo otra forma de cobro (paymentsForAdditionalMethod). */}
                  {hasValue && pm.requiresReference && !isCredit && (
                    <span className="sales-payment-ref-amount">
                      <ZHMoneyValue
                        value={totalForMethod}
                        precision="money"
                      />{" "}
                      <span className="sales-payment-ref-count">
                        ({entries.length})
                      </span>
                    </span>
                  )}
                  {hasValue && isCredit && (
                    <span
                      className="sales-payment-credit-amount"
                      onClick={() => {
                        ctx.setCreditAmount(entry!.amount);
                        ctx.setCreditRows(
                          ctx.simulateCreditInstallments(entry!.amount),
                        );
                        ctx.setModalCredit(true);
                      }}
                    >
                      <ZHMoneyValue
                        value={entry!.amount}
                        precision="money"
                      />
                    </span>
                  )}
                  {/* POS-EMISSION-VISIBILITY-01: el código SRI (formaPago) solo existe en el XML
                      electrónico — una factura física nunca se vuelve electrónica (snapshot
                      inmutable), así que en física no se muestra. */}
                  {ctx.isElectronic &&
                    hasValue &&
                    !isCredit &&
                    (() => {
                      const sriCode = resolveSriPaymentMethodCode(ctx, pm.id);
                      const sriName = ctx.sriPaymentMethods.find(
                        (s) => s.code === sriCode,
                      )?.name;
                      return sriCode ? (
                        <span
                          className="sales-payment-sri-hint"
                          title={`Forma de pago SRI ${sriCode}${sriName ? ` — ${sriName}` : ""}, derivada automáticamente de "${pm.name}" (SALES-PAYMENT-METHOD-SRI-MAPPING-SSOT-01)`}
                        >
                          {/* POS-OPERATIONAL-HEADER-01: solo el código (la descripción va en el
                              tooltip) — el panel de cobro no crece por un texto de 3 líneas. */}
                          SRI {sriCode}
                        </span>
                      ) : (
                        <span
                          className="sales-payment-sri-hint sales-payment-sri-hint--warning"
                          title="Configure el mapeo SRI de esta forma de cobro en Configuración → Métodos de Pago, o un default de empresa en Configuración → Ventas."
                        >
                          ⚠ Sin forma de pago SRI
                        </span>
                      );
                    })()}
                  </ZHCollectionMethod>
              );
            })}
          </ZHCollectionMethods>

          {c.cashApplied > 0 && (
            <ZHCollectionCashCapture
              inputRef={cashInputRef}
              help={<ZHFieldHelp helpKey={HELP_KEYS.SALES_PAYMENTS_CASH_RECEIVED} />}
              exactAmount={c.cashApplied}
              quickAmounts={quickTenderAmounts(c.cashApplied)}
              onQuickAmount={(amount) => {
                ctx.setCashReceivedInput(formatDecimalDisplay(amount, moneyDecimals));
                cashInputRef.current?.focus({ preventScroll: true });
              }}
              onClear={() => {
                ctx.setCashReceivedInput("");
                cashInputRef.current?.focus({ preventScroll: true });
              }}
              inputProps={{
                id: "sales-cash-received",
                placeholder: "0.00",
                value: ctx.cashReceivedInput,
                onChange: (e) => ctx.setCashReceivedInput(e.target.value),
                disabled: ctx.fieldDisabled,
                "data-collection-autofocus": "true",
                onKeyDown: (e) => {
                  if (e.key === "Enter" && onConfirmShortcut) {
                    e.preventDefault();
                    onConfirmShortcut();
                  }
                },
              }}
            />
          )}

          {c.state !== "noTotal" && (
            <ZHCollectionResult tone={c.tone} state={c.state} total={c.total} showTotal={showCollectionTotal}
              received={c.cashReceived} applied={c.appliedTotal}
              showReceived={c.cashApplied > 0 && !isMultiPayment}
              showCashReceived={isMultiPayment && c.cashApplied > 0}
              highlight={highlightOf(c)} icon={STATE_ICON[c.tone]}
              label={STATE_LABEL[c.state] ?? c.label}
              highlightHelp={c.state === "change" ? <ZHFieldHelp helpKey={HELP_KEYS.SALES_PAYMENTS_CHANGE} /> : undefined}
            />
          )}
        </>
      )}
    </div>
  );
}
