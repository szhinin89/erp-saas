import type { ReactNode } from "react";
import { ZHMoneyValue } from "../ZHMoneyValue";
import "./collection.css";
export interface ZHCollectionResultProps {
  tone: "success" | "neutral" | "warning" | "error";
  state: string;
  total: number;
  received: number | null;
  applied: number;
  showReceived: boolean;
  showCashReceived: boolean;
  highlight: { label: string; amount: number } | null;
  highlightHelp?: ReactNode;
  icon: string;
  label: string;
}
export function ZHCollectionResult({ tone, state, total, received, applied,
  showReceived, showCashReceived, highlight, highlightHelp, icon, label,
}: ZHCollectionResultProps) {
  return (
    <div
      className={`zh-collection-result zh-collection-result--${tone}`}
      data-collection-state={state}
    >
      <dl className="zh-collection-result__rows">
        {/* En pantallas bajas se omite (CSS): el mismo total está a la vista justo arriba. */}
        <dt className="zh-collection-result__total">Total a cobrar</dt>
        <dd className="zh-collection-result__total">
          <ZHMoneyValue value={total} precision="money" />
        </dd>
        {showReceived ? (
          <>
            <dt>Recibido</dt>
            <dd>
              {received !== null ? (
                <ZHMoneyValue value={received} precision="money" />
              ) : (
                <span className="zh-collection-result__empty">—</span>
              )}
            </dd>
          </>
        ) : (
          <>
            <dt>Aplicado</dt>
            <dd>
              <ZHMoneyValue value={applied} precision="money" />
            </dd>
          </>
        )}
        {showCashReceived && received !== null && (
          <>
            {/* Visible en pantallas altas; en el panel del POS se omite (CSS) porque el mismo
                valor está en el campo "Efectivo recibido" justo arriba. */}
            <dt className="zh-collection-result__received-dup">Efectivo recibido</dt>
            <dd className="zh-collection-result__received-dup">
              <ZHMoneyValue value={received} precision="money" />
            </dd>
          </>
        )}
      </dl>
      {highlight && (
        <div className="zh-collection-result__highlight" data-highlight={highlight.label}>
          <span className="zh-collection-result__highlight-label">
            {highlight.label}
            {highlightHelp}
          </span>
          <span className="zh-collection-result__highlight-amount">
            <ZHMoneyValue value={highlight.amount} precision="money" />
          </span>
        </div>
      )}
      <div className="zh-collection-result__state" role="status">
        <span className="material-symbols-outlined zh-collection-result__state-icon">
          {icon}
        </span>
        <span>{label}</span>
      </div>
    </div>
  );
}
