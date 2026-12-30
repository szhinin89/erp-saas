import { useId, useState } from "react";
import { ZHBtn, ZHField, ZHFormAlert, ZHGrid } from "../../../../components/zh/ZHForm";
import { ZHDataTable, type ZHDataTableColumn } from "../../../../components/zh/ZHDataTable";
import { ZHMoneyValue } from "../../../../components/zh/ZHMoneyValue";
import { ZhDecimalInput, ZhSelect } from "../../../../components/zh/inputs";
import { usePrecisionDecimals } from "../../../../hooks/usePrecisionPolicy";
import type { PrecisionKind } from "../../../../lib/config/precisionPolicy.config";
import { formatMoney } from "../../../../lib/sanitizers";
import type {
  PresentationSaleSimulationDto,
  PresentationSimulationRowDto,
} from "../../../pricing/facades/presentationPricingFacade";
import { usePresentationSimulation, withDiscount, type buildSimulation, type PricingListOption } from "./presentationSimulation";
import { originLabel } from "./presentationPricingLabels";

type Props = {
  t: (key: string, fallback?: string) => string;
  call: ReturnType<typeof buildSimulation>;
  /** Simulación vigente sin descuento, compartida con la tabla de precios. */
  rows: PresentationSimulationRowDto[] | null;
  /** Listas del ítem; solo las vigentes son consultables, además del precio sin lista. */
  lists: PricingListOption[];
};

type Line = { key: string; label: string; kind: PrecisionKind; value: (s: PresentationSaleSimulationDto) => number | null };

const MARGIN_STATUS: Record<string, [key: string, fallback: string]> = {
  SALUDABLE: ["items.pricing.status.healthy", "Saludable"],
  BAJO: ["items.pricing.status.lowMargin", "Margen bajo"],
  NEGATIVO: ["items.pricing.status.loss", "Pérdida"],
  CERO: ["items.commercial.sim.noProfit", "Sin utilidad"],
  SIN_PRECIO: ["items.commercial.sim.noPrice", "Sin precio"],
};

/** Simulación consultiva y colapsable: compara la venta normal con un descuento temporal. Nada se guarda. */
export function PresentationSimulationPanel({ t, call, rows, lists }: Props) {
  const panelId = useId();
  const [open, setOpen] = useState(false);
  const [listId, setListId] = useState("");
  const [discount, setDiscount] = useState("");
  const percentageDecimals = usePrecisionDecimals("percentage");

  const discountValue = discount.trim() === "" ? null : Number(discount);
  const simulatesDiscount = open && discountValue !== null && Number.isFinite(discountValue);
  const discounted = usePresentationSimulation(
    call && simulatesDiscount ? withDiscount(call, discountValue) : null,
  );

  const options = lists.filter((l) => l.inForce);
  const selectedId = options.some((l) => l.id === listId) ? listId : "";
  const pick = (all: PresentationSimulationRowDto[] | null) =>
    all?.find((r) => (r.priceListId ?? "") === selectedId) ?? null;
  const normal = pick(rows);
  const withDiscountRow = pick(discounted.result);

  const lines: Line[] = [
    { key: "net", label: t("items.commercial.sim.net", "Precio neto"), kind: "salesUnitPrice", value: (s) => s.netPrice },
    { key: "vat", label: "IVA", kind: "money", value: (s) => s.vatAmount },
    { key: "ice", label: "ICE", kind: "money", value: (s) => s.iceAmount },
    { key: "irbpnr", label: "IRBPNR", kind: "money", value: (s) => s.irbpnrAmount },
    { key: "tax", label: t("items.commercial.sim.totalTax", "Total impuestos"), kind: "money", value: (s) => s.totalTax },
    { key: "total", label: t("items.commercial.sim.total", "Total"), kind: "money", value: (s) => s.total },
    { key: "cost", label: t("items.commercial.sim.cost", "Costo"), kind: "averageCost", value: (s) => s.cost },
    { key: "profit", label: t("items.commercial.sim.profit", "Utilidad"), kind: "money", value: (s) => s.marginAmount },
    { key: "margin", label: t("items.commercial.sim.margin", "Margen"), kind: "percentage", value: (s) => s.marginPercent },
  ];

  const cell = (line: Line, sale: PresentationSaleSimulationDto | null | undefined) => {
    const value = sale ? line.value(sale) : null;
    if (value === null) return "—";
    if (line.key === "margin") {
      const status = sale?.marginStatus ? MARGIN_STATUS[sale.marginStatus] : undefined;
      return `${formatMoney(value, percentageDecimals)}%${status ? ` · ${t(...status)}` : ""}`;
    }
    return <ZHMoneyValue value={value} precision={line.kind} currencySymbol="" emphasis={line.key === "total" ? "strong" : "default"} />;
  };

  const columns: ZHDataTableColumn<Line>[] = [
    { key: "concept", header: `${t("items.commercial.sim.concept", "Concepto")}${normal ? ` (${normal.currencyCode})` : ""}`, render: (l) => l.label },
    { key: "normal", header: t("items.commercial.sim.normal", "Sin descuento"), align: "right", render: (l) => cell(l, normal?.presentation.normal) },
    {
      key: "discounted",
      header: t("items.commercial.sim.discounted", "Con descuento"),
      align: "right",
      render: (l) =>
        discounted.status === "calculating"
          ? t("items.commercial.calculating", "Calculando…")
          : cell(l, withDiscountRow?.presentation.discounted),
    },
  ];

  return (
    <div className="items-commercial__block">
      <ZHBtn type="button" variant="secondary" size="sm" icon="calculate"
        expanded={open} aria-controls={panelId} onClick={() => setOpen((v) => !v)}>
        {t("items.commercial.sim.title", "Simular venta")}
      </ZHBtn>
      {open && (
        <div id={panelId} className="items-metric-group items-commercial__block">
          <p className="zh-field-hint">
            {t("items.commercial.sim.hint", "Consulta con los valores del formulario, guardados o no. No se guarda.")}
          </p>
          <ZHGrid cols={2}>
            <ZHField label={t("items.commercial.sim.list", "Lista a simular")}>
              <ZhSelect value={selectedId} onChange={(e) => setListId(e.target.value)}>
                <option value="">{t("items.commercial.general", "Sin lista (precio general)")}</option>
                {options.map((l) => <option key={l.id} value={l.id}>{l.name}</option>)}
              </ZhSelect>
            </ZHField>
            <ZHField label={t("items.commercial.sim.discount", "Descuento temporal (%)")}>
              <ZhDecimalInput
                precision="percentage"
                positiveOnly
                value={discount}
                onChange={(e) => setDiscount(e.target.value)}
                // Enter no debe enviar el formulario del ítem.
                onKeyDown={(e) => { if (e.key === "Enter") e.preventDefault(); }}
              />
            </ZHField>
          </ZHGrid>
          {discounted.status === "error" && <ZHFormAlert type="error" message={discounted.error} />}
          {normal && (
            <p className="zh-field-hint">
              {originLabel(t, normal.presentation.origin)}
              {normal.presentation.ruleDescription ? `: ${normal.presentation.ruleDescription}` : ""}
            </p>
          )}
          <ZHDataTable columns={columns} rows={lines} rowKey={(l) => l.key} tableClassName="table--compact" />
        </div>
      )}
    </div>
  );
}
