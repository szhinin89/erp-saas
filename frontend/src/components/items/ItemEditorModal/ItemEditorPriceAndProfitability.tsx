import { useFormContext } from "react-hook-form";
import { useI18n } from "../../../i18n/i18n";
import { ZHField, ZHFormAlert, ZHFormSection, ZHGrid } from "../../zh/ZHForm";
import { ZhCheckbox, ZhSelect, ZhTextInput } from "../../zh/inputs";
import { ZhDecimalInput } from "../../zh/inputs/ZhDecimalInput";
import type {
  SriSpecialTaxRateLookup,
  SriVatRateLookup,
} from "../../../modules/items/catalog/api/catalogService";
import { usePrecisionDecimals } from "../../../hooks/usePrecisionPolicy";
import { formatMoney, formatMoneyWithSymbol } from "../../../lib/sanitizers";
import { calcMarginAmount, calcMarginPercent } from "../../../lib/margin";
import { useSaleUnitPriceQuote } from "../../../modules/items/hooks/useSaleUnitPriceQuote";
import { SpecialTaxFields } from "../SpecialTaxFields";
import type { ItemEditorFormValues } from "./itemEditorSchema";
import type { CreateItemInitialData } from "./types";

/**
 * "Precio y Rentabilidad" — siempre al final, en ambos modos. Único bloque editable de precio/IVA,
 * con simulación de margen en tiempo real. Modular a propósito (props mínimas) para poder
 * reutilizarse el día que existan múltiples listas/mayorista/distribuidor sin reescribirlo. La
 * fórmula de margen es la misma que usa el resto del ERP — ver `lib/margin.ts`, nunca se
 * reimplementa acá. El IVA no altera el margen (el Pricing Engine nunca mezcla IVA con margen,
 * ver PriceListSimulationTable) — es un dato adicional de referencia, "Precio final" incluido.
 */
export function PriceAndProfitability({
  purchaseContext,
  salePrice,
  updatePrice,
  saleVatCode,
  vatRateOptions,
  iceRateOptions,
  irbpnrRateOptions,
  savedSpecialTaxes,
  xmlVatPercent,
  register,
  salePriceFieldError,
  saleVatCodeFieldError,
  purchaseVatCodeFieldError,
  isUpdate,
}: {
  purchaseContext?: CreateItemInitialData["purchaseContext"];
  salePrice: number | null;
  updatePrice: boolean;
  saleVatCode: string;
  vatRateOptions: SriVatRateLookup[];
  iceRateOptions: SriSpecialTaxRateLookup[];
  irbpnrRateOptions: SriSpecialTaxRateLookup[];
  /** Configuración especial ya guardada del ítem (modo actualizar): se conserva aunque sea histórica. */
  savedSpecialTaxes?: { iceCode: string | null; irbpnrCode: string | null };
  xmlVatPercent: number | undefined;
  register: ReturnType<typeof useFormContext<ItemEditorFormValues>>["register"];
  salePriceFieldError?: string;
  saleVatCodeFieldError?: string;
  purchaseVatCodeFieldError?: string;
  isUpdate: boolean;
}) {
  const { t } = useI18n();
  // Presentación semántica (06): IVA es porcentaje FISCAL; margen/descuento, porcentaje operativo.
  const pp = {
    purchaseUnitPriceDecimals: usePrecisionDecimals("purchaseUnitPrice"),
    salesUnitPriceDecimals: usePrecisionDecimals("salesUnitPrice"),
    percentageDecimals: usePrecisionDecimals("percentage"),
    fiscalPercentageDecimals: usePrecisionDecimals("fiscalPercentage"),
    moneyDecimals: usePrecisionDecimals("money"), // total fiscal (ADR-053, cotizado por el servidor)
  };
  const costFinal = purchaseContext
    ? purchaseContext.unitCost * (1 - (purchaseContext.discountPct ?? 0) / 100)
    : null;
  const hasCost = costFinal != null;
  const hasPrice = salePrice != null && salePrice > 0;
  const salePriceValue = salePrice ?? 0;
  const itemVatPercent = vatRateOptions.find((v) => v.code === saleVatCode)?.percentage;
  const hasItemVat = itemVatPercent != null;
  // ADR-053 §18 — precio final con la configuración tributaria en edición (IVA, ICE e IRBPNR).
  const { watch } = useFormContext<ItemEditorFormValues>();
  const iceCode = watch("exciseTaxCode")?.trim() || null;
  const irbpnrCode = watch("irbpnrCode")?.trim() || null;
  const finalQuote = useSaleUnitPriceQuote(hasPrice && hasItemVat
    ? { vatCode: saleVatCode, iceCode, irbpnrCode, unitPrice: salePriceValue, targetTotal: null } : null);
  const priceFinal = finalQuote.status === "ready" ? finalQuote.result.total : null;
  const marginAmount =
    hasCost && hasPrice ? calcMarginAmount(costFinal, salePriceValue) : 0;
  const marginPct =
    hasCost && hasPrice ? calcMarginPercent(costFinal, salePriceValue) : 0;

  return (
    <ZHFormSection
      title="Precio y Rentabilidad"
      description={
        isUpdate
          ? "El precio y el IVA son editables — la simulación es solo una ayuda visual, no requiere guardarse."
          : "El precio, el IVA de venta y el IVA de compra son obligatorios: el Item debe quedar listo para comprar y vender sin volver a configurarlo en el módulo de Items."
      }
    >
      <ZHGrid cols={3}>
        <ZHField label="IVA XML" readOnly density="compact">
          <ZhTextInput
            value={
              xmlVatPercent != null
                ? `${formatMoney(xmlVatPercent, pp.fiscalPercentageDecimals)}%`
                : "—"
            }
            disabled
          />
        </ZHField>
        <ZHField
          label={t("items.tax.saleVatCode")}
          required
          fieldError={saleVatCodeFieldError}
        >
          <ZhSelect {...register("saleVatCode")}>
            <option value="" disabled>Seleccione IVA</option>
            {vatRateOptions.map((v) => (
              <option key={v.code} value={v.code}>
                {v.name} ({formatMoney(v.percentage, pp.fiscalPercentageDecimals)}%)
              </option>
            ))}
          </ZhSelect>
        </ZHField>
        <ZHField
          label={t("items.tax.purchaseVatCode")}
          required
          fieldError={purchaseVatCodeFieldError}
        >
          <ZhSelect {...register("purchaseVatCode")}>
            <option value="" disabled>Seleccione IVA</option>
            {vatRateOptions.map((v) => (
              <option key={v.code} value={v.code}>
                {v.name} ({formatMoney(v.percentage, pp.fiscalPercentageDecimals)}%)
              </option>
            ))}
          </ZhSelect>
        </ZHField>
      </ZHGrid>
      <SpecialTaxFields
        iceField="exciseTaxCode"
        irbpnrField="irbpnrCode"
        iceOptions={iceRateOptions}
        irbpnrOptions={irbpnrRateOptions}
        currentIce={savedSpecialTaxes?.iceCode}
        currentIrbpnr={savedSpecialTaxes?.irbpnrCode}
      />

      <ZHGrid cols={2}>
        <ZHField
          label="Precio sugerido"
          required={!isUpdate}
          fieldError={salePriceFieldError}
        >
          <ZhDecimalInput
            precision="salesUnitPrice"
            positiveOnly
            placeholder="0.00"
            {...register("salePrice", {
              valueAsNumber: true,
              setValueAs: (v) => (v === "" ? null : Number(v)),
            })}
          />
        </ZHField>
        {isUpdate && (
          <ZHField label="Actualizar precio del Item">
            <ZhCheckbox {...register("updatePrice")} label="Usar este precio como nuevo precio del Item" />
          </ZHField>
        )}
      </ZHGrid>

      <div className="citm-margin-sim">
        <ZHGrid cols={3}>
          <div className="citm-margin-sim__item">
            <span className="citm-margin-sim__label">Costo</span>
            <span className="citm-margin-sim__value">
              {hasCost
                ? formatMoneyWithSymbol(costFinal, pp.purchaseUnitPriceDecimals)
                : "—"}
            </span>
          </div>
          <div className="citm-margin-sim__item">
            <span className="citm-margin-sim__label">Precio</span>
            <span className="citm-margin-sim__value">
              {hasPrice
                ? formatMoneyWithSymbol(salePriceValue, pp.salesUnitPriceDecimals)
                : "—"}
            </span>
          </div>
          <div className="citm-margin-sim__item">
            <span className="citm-margin-sim__label">IVA</span>
            <span className="citm-margin-sim__value">
              {hasItemVat
                ? `${formatMoney(itemVatPercent, pp.fiscalPercentageDecimals)}%`
                : "—"}
            </span>
          </div>
          <div className="citm-margin-sim__item">
            <span className="citm-margin-sim__label">Precio final</span>
            <span className="citm-margin-sim__value">
              {priceFinal != null
                ? formatMoneyWithSymbol(priceFinal, pp.moneyDecimals)
                : "—"}
            </span>
            {finalQuote.status === "error" && <ZHFormAlert type="error" message={finalQuote.error} />}
          </div>
          <div className="citm-margin-sim__item">
            <span className="citm-margin-sim__label">Ganancia</span>
            <span
              className={`citm-margin-sim__value ${hasCost && hasPrice && marginAmount < 0 ? "citm-margin-sim__value--neg" : ""}`}
            >
              {hasCost && hasPrice
                ? formatMoneyWithSymbol(marginAmount, pp.salesUnitPriceDecimals)
                : "—"}
            </span>
          </div>
          <div className="citm-margin-sim__item">
            <span className="citm-margin-sim__label">Margen</span>
            <span
              className={`citm-margin-sim__value citm-margin-sim__value--pct ${hasCost && hasPrice && marginPct < 0 ? "citm-margin-sim__value--neg" : ""}`}
            >
              {hasCost && hasPrice
                ? `${formatMoney(marginPct, pp.percentageDecimals)}%`
                : "—"}
            </span>
          </div>
        </ZHGrid>
      </div>
      {isUpdate && !updatePrice && hasPrice && (
        <ZHFormAlert
          type="info"
          message='El precio no se guardará: active "Actualizar precio del Item" para usarlo como nuevo precio.'
        />
      )}
    </ZHFormSection>
  );
}
