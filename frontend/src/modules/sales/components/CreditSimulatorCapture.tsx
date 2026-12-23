import type { CreditRow } from "../hooks/useSalesPage";
import { ZhDecimalInput } from "../../../components/zh/inputs/ZhDecimalInput";
import { ZhDateInput } from "../../../components/zh/inputs/ZhDateInput";
import { ZHCollectionView } from "../../../components/zh/collection/ZHCollectionModal";
import { ZHBtn } from "../../../components/zh/ZHForm";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { ZHMoneyValue } from "../../../components/zh/ZHMoneyValue";
import { formatMoney } from "../../../lib/sanitizers";
import { getPrecisionPolicy } from "../../../lib/config/precisionPolicy.config";
import { usePrecisionDecimals } from "../../../hooks/usePrecisionPolicy";
import { INSTALLMENT_ROUNDING_TOLERANCE } from "../constants/tolerances";

/** Vista interna del cobro (ZH-COLLECTION-01 C03): cronograma de cuotas del monto a crédito. */
interface Props {
  amount: number;
  rows: CreditRow[];
  paymentTermName?: string;
  installments?: number;
  daysBetween?: number;
  /** Fecha de emisión del borrador — ninguna cuota puede vencer antes de esta fecha. */
  issueDate?: string;
  /** ADR-033, Fase 4: true si el cronograma ya persistido en el borrador fue personalizado
   * (ReplacePaymentSchedule) — false si es el automático generado desde la condición de pago. */
  isManual?: boolean;
  onRowsChange: (rows: CreditRow[]) => void;
  onRecalculate: () => void;
  onConfirm: (rows: CreditRow[], totalAmount: number) => void;
  onCancel: () => void;
}

export function CreditSimulatorCapture({
  amount,
  rows,
  paymentTermName,
  installments,
  daysBetween,
  issueDate = "",
  isManual = false,
  onRowsChange,
  onRecalculate,
  onConfirm,
  onCancel,
}: Props) {
  // Cálculo (factor de redondeo): escala de money de la policy.
  const totalAmountDecimals = getPrecisionPolicy().moneyDecimals;
  const factor = 10 ** totalAmountDecimals;
  // Presentación de textos compuestos (subtítulo/mensaje): semántica declarada (04E).
  const moneyDecimals = usePrecisionDecimals("money");
  const totalCuotas = rows.reduce((s, r) => s + r.amount, 0);
  const diff = Math.round((amount - totalCuotas) * factor) / factor;
  const hasInvalidRow = rows.some(
    (r) => r.amount <= 0 || (issueDate && r.dueDate < issueDate),
  );

  return (
    <ZHCollectionView
      title="Simulación de Cuotas"
      subtitle={`${isManual ? "Personalizado" : "Automático"} — Monto a crédito: $${formatMoney(amount, moneyDecimals)}${paymentTermName && installments && daysBetween ? ` — ${paymentTermName} (${installments} cuota${installments > 1 ? "s" : ""} × ${daysBetween} días)` : ""}`}
      actions={
        <>
          <ZHBtn variant="ghost" size="md" onClick={onCancel}>
            Cancelar
          </ZHBtn>
          <ZHBtn variant="secondary" size="md" onClick={onRecalculate}>
            Recalcular
          </ZHBtn>
          <ZHBtn
            variant="primary"
            size="md"
            disabled={
              Math.abs(diff) > INSTALLMENT_ROUNDING_TOLERANCE || hasInvalidRow
            }
            onClick={() => onConfirm(rows, totalCuotas)}
          >
            Confirmar cuotas
          </ZHBtn>
        </>
      }
    >
      {diff !== 0 && (
        <ZHPageNotice
          variant="warning"
          message={`Diferencia: $${formatMoney(Math.abs(diff), moneyDecimals)} — las cuotas deben sumar $${formatMoney(amount, moneyDecimals)}`}
        />
      )}
      {diff === 0 && hasInvalidRow && (
        <ZHPageNotice
          variant="warning"
          message="Cada cuota debe tener un monto mayor a cero y una fecha de vencimiento igual o posterior a la fecha de emisión."
        />
      )}

      <div className="table-scroll">
      <table className="table table--compact table--neutral">
        <thead>
          <tr>
            <th>#</th>
            <th>Vencimiento</th>
            <th className="zh-text-align-right">Monto</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((row, idx) => (
            <tr key={row.number}>
              <td>{row.number}</td>
              <td>
                <ZhDateInput
                  value={row.dueDate}
                  onChange={(e) =>
                    onRowsChange(
                      rows.map((r, i) =>
                        i === idx ? { ...r, dueDate: e.target.value } : r,
                      ),
                    )
                  }
                />
              </td>
              <td className="zh-table-cell--num">
                <ZhDecimalInput
                  precision="money"
                  positiveOnly
                  // Valor canónico: el input (precision="money") decide la escala (04G).
                  defaultValue={row.amount}
                  onBlur={(e) =>
                    onRowsChange(
                      rows.map((r, i) =>
                        i === idx
                          ? { ...r, amount: Number(e.target.value) || 0 }
                          : r,
                      ),
                    )
                  }
                />
              </td>
            </tr>
          ))}
        </tbody>
        <tfoot>
          <tr>
            <td colSpan={2} className="zh-text-align-right">
              <strong>Total cuotas</strong>
            </td>
            <td className="zh-table-cell--num">
              <ZHMoneyValue
                value={totalCuotas}
                precision="money"
                emphasis="strong"
              />
            </td>
          </tr>
        </tfoot>
      </table>
      </div>
    </ZHCollectionView>
  );
}
