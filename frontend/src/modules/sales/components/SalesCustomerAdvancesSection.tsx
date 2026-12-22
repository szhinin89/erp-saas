import { Link } from "react-router-dom";
import { ZHBtn } from "../../../components/zh/ZHForm";
import { ZHMoneyValue } from "../../../components/zh/ZHMoneyValue";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { ZhDecimalInput } from "../../../components/zh/inputs";
import { formatDate } from "../../../lib/formatters/dateFormatters";
import { usePrecisionDecimals } from "../../../hooks/usePrecisionPolicy";
import { usePermissionsUi } from "../../../access/usePermissionsUi";
import type { SalesPageContext } from "../hooks/useSalesPage";
import {
  CUSTOMER_ADVANCE_DETAIL_ROUTE,
  CUSTOMER_ADVANCES_VIEW_PERMISSION,
} from "../hooks/useCustomerUsableAdvances";

function roundMoney(value: number, moneyDecimals: number): number {
  const factor = 10 ** moneyDecimals;
  return Math.round(value * factor) / factor;
}

/**
 * SALES-RETURN-CUSTOMER-ADVANCE-01 (B04) — anticipos del cliente en la liquidación de Ventas/POS.
 * Opcional y sin preselección: el cajero elige uno o varios anticipos y el importe de cada uno
 * (parcial o total). Los cobros cubren solo el restante; el estado del cobro sale de
 * `ctx.collection` (única fórmula). El servidor revalida saldo y elegibilidad al confirmar.
 * En lectura muestra los anticipos aplicados; el vínculo al detalle del anticipo solo con
 * `finance.view` (la API del detalle lo exige), el importe aplicado siempre.
 */
export function SalesCustomerAdvancesSection({ ctx }: { ctx: SalesPageContext }) {
  const moneyDecimals = usePrecisionDecimals("money");
  const { canShow } = usePermissionsUi();
  if (ctx.readOnly) {
    const canViewAdvance = canShow(CUSTOMER_ADVANCES_VIEW_PERMISSION);
    const applied = ctx.editing?.advanceApplications ?? [];
    if (applied.length === 0) return null;
    return (
      <div className="sales-advances" data-testid="sales-advances-applied">
        <div className="sales-advances__title">Anticipos aplicados</div>
        <ul className="sales-advances__list">
          {applied.map((a) => (
            <li key={a.id} className="sales-advances__row">
              {canViewAdvance ? (
                <Link to={`${CUSTOMER_ADVANCE_DETAIL_ROUTE}/${a.customerAdvanceId}`}>Ver anticipo</Link>
              ) : (
                <span>Anticipo</span>
              )}
              <ZHMoneyValue value={a.amount} precision="money" />
            </li>
          ))}
        </ul>
      </div>
    );
  }

  const customerId = ctx.formWatch.customerId?.trim();
  if (!customerId) return null;
  const { advances, loading, error, forbidden } = ctx.customerAdvances;
  const selected = ctx.advanceApplications ?? [];
  const amountOf = (id: string) => selected.find((a) => a.customerAdvanceId === id)?.amount ?? 0;
  // Selecciones cuyo anticipo ya no es utilizable (o no se pudo consultar): se muestran para
  // que el cajero pueda quitarlas; el backend rechazaría la confirmación.
  const orphanSelections = selected.filter(
    (s) => s.amount > 0 && !advances.some((a) => a.id === s.customerAdvanceId),
  );

  if (forbidden)
    return (
      <ZHPageNotice
        variant="neutral"
        message="Anticipos del cliente"
        detail="Su perfil no tiene permiso para consultar anticipos (finance.view)."
      />
    );
  if (!loading && !error && advances.length === 0 && orphanSelections.length === 0) return null;

  const total = ctx.summary.total ?? 0;
  // «Aplicar»: lo máximo posible de este anticipo — su saldo utilizable, sin superar lo que queda
  // del total después de los demás anticipos. Los cobros pasan a cubrir solo el restante.
  const applyAll = (id: string, usable: number) => {
    const othersApplied = roundMoney(
      selected.filter((s) => s.customerAdvanceId !== id).reduce((s, a) => s + a.amount, 0),
      moneyDecimals,
    );
    ctx.setAdvanceApplicationAmount(
      id,
      roundMoney(Math.max(Math.min(usable, total - othersApplied), 0), moneyDecimals),
    );
  };

  return (
    <div className="sales-advances" data-testid="sales-advances">
      <div className="sales-advances__title">Anticipos del cliente</div>
      {loading && <p className="zh-text-muted zh-text-xs">Consultando anticipos…</p>}
      {error && <ZHPageNotice variant="error" message="Anticipos del cliente" detail={error} />}
      <ul className="sales-advances__list">
        {advances.map((a) => {
          const applied = amountOf(a.id);
          const remaining = roundMoney(a.usableAmount - applied, moneyDecimals);
          return (
            <li key={a.id} className="sales-advances__row" data-advance-id={a.id}>
              <div className="sales-advances__info">
                <span>
                  {formatDate(a.advanceDate)}
                  {a.creditNoteDocumentNumber ? ` · NC ${a.creditNoteDocumentNumber}` : ""}
                </span>
                <span className="zh-text-muted zh-text-xs">
                  Utilizable <ZHMoneyValue value={a.usableAmount} precision="money" /> · Restante{" "}
                  <ZHMoneyValue value={remaining} precision="money" />
                </span>
              </div>
              <ZhDecimalInput
                key={`${a.id}-${applied}`}
                precision="money"
                positiveOnly
                placeholder="0.00"
                aria-label={`Importe aplicado del anticipo ${formatDate(a.advanceDate)}`}
                defaultValue={applied > 0 ? applied : undefined}
                disabled={ctx.fieldDisabled}
                onBlur={(e) =>
                  ctx.setAdvanceApplicationAmount(a.id, Number(e.target.value) || 0)
                }
              />
              <ZHBtn
                type="button"
                variant="ghost"
                size="sm"
                disabled={ctx.fieldDisabled}
                onClick={() => applyAll(a.id, a.usableAmount)}
              >
                Aplicar
              </ZHBtn>
            </li>
          );
        })}
        {orphanSelections.map((s) => (
          <li key={s.customerAdvanceId} className="sales-advances__row" data-advance-id={s.customerAdvanceId}>
            <div className="sales-advances__info">
              <span>Anticipo no disponible</span>
              <ZHMoneyValue value={s.amount} precision="money" />
            </div>
            <ZHBtn
              type="button"
              variant="ghost"
              size="sm"
              disabled={ctx.fieldDisabled}
              onClick={() => ctx.setAdvanceApplicationAmount(s.customerAdvanceId, 0)}
            >
              Quitar
            </ZHBtn>
          </li>
        ))}
      </ul>
      {ctx.collection.advanceApplied > 0 && (
        <p className="sales-advances__summary">
          Anticipos aplicados <ZHMoneyValue value={ctx.collection.advanceApplied} precision="money" />
          {" · "}Restante por cobrar{" "}
          <ZHMoneyValue value={Math.max(ctx.collection.paymentsTarget, 0)} precision="money" />
        </p>
      )}
      {ctx.advanceIssue && <ZHPageNotice variant="error" message={ctx.advanceIssue} />}
    </div>
  );
}
