import { ZHMoneyValue } from "../../../../components/zh/ZHMoneyValue";
import { useI18n } from "../../../../i18n/i18n";
import type { SalesOrderTotalsDto } from "../api/salesOrderService";
import { salesOrderTaxLabel } from "../schemas/salesOrderSchema";

/**
 * Desglose de un pedido tal como lo entrega el servidor: subtotal, descuento, base por tarifa de
 * IVA, cada impuesto y total con impuestos. Solo presenta.
 */
export function SalesOrderTotals({ totals }: { totals: SalesOrderTotalsDto }) {
  const { t } = useI18n();
  const vat = totals.taxes.filter((tax) => tax.taxCode === "2");
  const rows: [string, string, number][] = [
    ["subtotal", t("sales.orders.totals.subtotal"), totals.subtotal],
    ["discount", t("sales.orders.totals.discount"), totals.totalDiscount],
    ...vat.map((tax): [string, string, number] => [
      `base-${tax.taxRateCode}`,
      `${t("sales.orders.totals.base")} ${salesOrderTaxLabel(tax, t)}`,
      tax.taxableBase,
    ]),
    // ICE antes que IVA: forma parte de su base.
    ...[...totals.taxes]
      .sort((a, b) => Number(b.taxCode === "3") - Number(a.taxCode === "3"))
      .map((tax): [string, string, number] => [
        `tax-${tax.taxCode}-${tax.taxRateCode}`,
        salesOrderTaxLabel(tax, t),
        tax.taxAmount,
      ]),
  ];

  return (
    <dl className="so-totals" aria-label={t("sales.orders.totals.title")}>
      {rows.map(([key, label, value]) => (
        <div className="so-totals__row" key={key}>
          <dt>{label}</dt>
          <dd>
            <ZHMoneyValue precision="money" value={value} />
          </dd>
        </div>
      ))}
      <div className="so-totals__row so-totals__row--grand">
        <dt>{t("sales.orders.form.referenceTotal")}</dt>
        <dd>
          <ZHMoneyValue precision="money" value={totals.totalAmount} emphasis="grand" />
        </dd>
      </div>
    </dl>
  );
}
