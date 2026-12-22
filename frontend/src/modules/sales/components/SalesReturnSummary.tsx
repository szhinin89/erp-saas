import { Link } from "react-router-dom";
import { usePermissionsUi } from "../../../access/usePermissionsUi";
import { ZHCard } from "../../../components/zh/ZHCard";
import { ZHMoneyValue } from "../../../components/zh/ZHMoneyValue";
import { formatDecimalDisplay } from "../../../lib/sanitizers";
import { usePrecisionDecimals } from "../../../hooks/usePrecisionPolicy";
import { ZHDataTable, type ZHDataTableColumn } from "../../../components/zh/ZHDataTable";
import type { SalesReturnDto } from "../api/salesReturnService";
import {
  CUSTOMER_ADVANCE_DETAIL_ROUTE,
  CUSTOMER_ADVANCES_VIEW_PERMISSION,
} from "../hooks/useCustomerUsableAdvances";
import {
  REFUND_METHOD_LABELS,
  REFUND_SETTLEMENT_EFFECT_LABELS,
} from "../constants/salesReturnRefundMethods";

interface Props {
  salesReturn: SalesReturnDto;
}

/**
 * Muestra lo ya congelado/persistido de una devolución: líneas (una vez
 * autorizada), resumen de impuestos/total y la liquidación persistida (`refundAllocations`:
 * reducción de CxC y/o anticipo generado).
 * Nunca recalcula nada — todos los valores vienen tal cual del servidor.
 * ZH-DESIGN-SYSTEM-PRECISION-04E: cada valor declara su semántica (money/tax/quantity/
 * salesUnitPrice) y el Design System resuelve la escala — sin prop `decimals` ni lectura de policy.
 */
export function SalesReturnSummary({ salesReturn }: Readonly<Props>) {
  // Celda de texto (sin componente): semántica declarada, mismo resolver y motor.
  const quantityDecimals = usePrecisionDecimals("quantity");
  // B05 — «Ver anticipo» solo con el anticipo identificado por el servidor y `finance.view`.
  const { canShow } = usePermissionsUi();
  const canViewAdvance = canShow(CUSTOMER_ADVANCES_VIEW_PERMISSION);
  const lineColumns: ZHDataTableColumn<SalesReturnDto["lines"][number]>[] = [
    {
      key: "product",
      header: "Producto",
      render: (line) => (
        <>
          <div className="sr-lines-table__desc">{line.description}</div>
          {line.snapshotSku && <div className="sr-lines-table__sku zh-code-value">{line.snapshotSku}</div>}
        </>
      ),
    },
    { key: "quantity", header: "Cantidad", align: "right", cellClassName: "zh-table-cell--num", render: (line) => formatDecimalDisplay(line.quantity, quantityDecimals) },
    {
      key: "unitPrice",
      header: "P. unitario",
      align: "right",
      cellClassName: "zh-table-cell--num",
      render: (line) => <ZHMoneyValue value={line.unitPrice} precision="salesUnitPrice" currencySymbol="" />,
    },
    {
      key: "vat",
      header: "IVA",
      align: "right",
      cellClassName: "zh-table-cell--num",
      render: (line) => <ZHMoneyValue value={line.vatAmount} precision="tax" currencySymbol="" />,
    },
    {
      key: "ice",
      header: "ICE",
      align: "right",
      cellClassName: "zh-table-cell--num",
      render: (line) => <ZHMoneyValue value={line.iceAmount} precision="tax" currencySymbol="" />,
    },
    {
      key: "total",
      header: "Total línea",
      align: "right",
      cellClassName: "zh-table-cell--num",
      render: (line) => <ZHMoneyValue value={line.taxInclusiveTotal} precision="money" currencySymbol="" />,
    },
  ];

  const refundColumns: ZHDataTableColumn<SalesReturnDto["refundAllocations"][number]>[] = [
    {
      key: "method",
      header: "Forma de reembolso",
      render: (a) => REFUND_METHOD_LABELS[a.method],
    },
    {
      key: "effect",
      header: "Efecto",
      render: (a) =>
        a.customerAdvanceId && canViewAdvance ? (
          <div className="zh-stack">
            <span>{REFUND_SETTLEMENT_EFFECT_LABELS[a.method]}</span>
            <Link to={`${CUSTOMER_ADVANCE_DETAIL_ROUTE}/${a.customerAdvanceId}`}>Ver anticipo</Link>
          </div>
        ) : (
          REFUND_SETTLEMENT_EFFECT_LABELS[a.method]
        ),
    },
    {
      key: "amount",
      header: "Monto",
      align: "right",
      cellClassName: "zh-table-cell--num",
      render: (a) => <ZHMoneyValue value={a.amount} precision="money" currencySymbol="" />,
    },
  ];

  return (
    <>
      {salesReturn.status !== "Draft" && (
        <ZHCard title="Líneas devueltas">
          <ZHDataTable
            columns={lineColumns}
            rows={salesReturn.lines}
            rowKey={(line) => line.id}
            tableClassName="table--compact table--neutral sr-lines-table"
          />
        </ZHCard>
      )}

      <ZHCard title="Resumen de impuestos y total">
        <div className="zh-summary-grid">
          <div>
            <span className="zh-summary-grid__label">Subtotal</span>
            <span className="zh-summary-grid__value">
              <ZHMoneyValue
                value={salesReturn.subtotal}
                precision="money"
                currencySymbol=""
              />
            </span>
          </div>
          <div>
            <span className="zh-summary-grid__label">Descuento</span>
            <span className="zh-summary-grid__value">
              -
              <ZHMoneyValue
                value={salesReturn.totalDiscount}
                precision="money"
                currencySymbol=""
              />
            </span>
          </div>
          <div>
            <span className="zh-summary-grid__label">IVA</span>
            <span className="zh-summary-grid__value">
              <ZHMoneyValue
                value={salesReturn.totalVat}
                precision="tax"
                currencySymbol=""
              />
            </span>
          </div>
          <div>
            <span className="zh-summary-grid__label">ICE</span>
            <span className="zh-summary-grid__value">
              <ZHMoneyValue
                value={salesReturn.totalIce}
                precision="tax"
                currencySymbol=""
              />
            </span>
          </div>
          {salesReturn.totalIrbpnr > 0 && (
            <div>
              <span className="zh-summary-grid__label">IRBPNR</span>
              <span className="zh-summary-grid__value">
                <ZHMoneyValue
                  value={salesReturn.totalIrbpnr}
                  precision="tax"
                  currencySymbol=""
                />
              </span>
            </div>
          )}
          <div className="sr-totals-grid__grand">
            <span className="zh-summary-grid__label">Total a reembolsar</span>
            <span className="zh-summary-grid__value">
              <ZHMoneyValue
                value={salesReturn.grandTotal}
                precision="money"
                currencySymbol=""
              />
            </span>
          </div>
        </div>
      </ZHCard>

      {salesReturn.refundAllocations.length > 0 && (
        <ZHCard title="Liquidación de la devolución">
          <ZHDataTable
            columns={refundColumns}
            rows={salesReturn.refundAllocations}
            rowKey={(a) => a.id}
            tableClassName="table--compact table--neutral"
          />
        </ZHCard>
      )}
    </>
  );
}
