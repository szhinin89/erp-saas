import { useEffect, useId, useRef, useState, type ReactNode } from "react";
import { useFormContext } from "react-hook-form";
import {
  ZHField,
  ZHFormAlert,
  ZHFormSection,
  ZHGrid,
} from "../../../../components/zh/ZHForm";
import { ZHToggleTile } from "../../../../components/zh/ZHToggleTile";
import { ZhDecimalInput } from "../../../../components/zh/inputs";
import { usePrecisionDecimals } from "../../../../hooks/usePrecisionPolicy";
import { formatMoney } from "../../../../lib/sanitizers";
import { useAsync } from "../../../../hooks/useAsync";
import { useSaleUnitPriceQuote } from "../../hooks/useSaleUnitPriceQuote";
import { priceListLookupFacade } from "../../../pricing/facades/priceListLookupFacade";
import { companyProfileLookupFacade } from "../../../configuracion/empresa/facades/companyProfileLookupFacade";
import { itemService, type SaleUnitPriceQuoteLine } from "../../api/itemService";
import type { CreateItemFormValues } from "../../schemas/createItemSchema";

type Props = {
  t: (key: string, fallback?: string) => string;
  disabled: boolean;
  itemId?: string;
  vatRateOptions: { code: string; name: string; percentage: number }[];
};

type PriceInputMode = "net" | "gross";

const PRICE_INPUT_MODES: {
  mode: PriceInputMode;
  labelKey: string;
  labelFb: string;
}[] = [
  { mode: "net", labelKey: "items.pricing.net", labelFb: "Sin IVA" },
  { mode: "gross", labelKey: "items.pricing.gross", labelFb: "Con IVA" },
];

function toNullableNumber(value: unknown): number | null {
  if (value === "" || value == null) return null;
  const numberValue = Number(value);
  return Number.isFinite(numberValue) ? numberValue : null;
}

// Vacío = sin valor (null), nunca 0. RHF también pasa aquí el null inicial y el de cada reset; y no
// admite combinarlo con `valueAsNumber`, que tiene prioridad y convierte el vacío en NaN.
const optionalNumber = (value: unknown) =>
  value === "" || value == null ? null : Number(value);

function roundTo(value: number, decimals: number) {
  const factor = 10 ** decimals;
  return Math.round(value * factor) / factor;
}

function formatInputValue(value: number | null, decimals: number) {
  if (value == null || !Number.isFinite(value)) return "";
  return String(roundTo(value, decimals));
}

function formatOptionalMoney(
  value: number | null,
  currencyCode: string,
  decimals: number,
) {
  return value == null
    ? "—"
    : `${currencyCode} ${formatMoney(value, decimals)}`;
}

function formatOptionalPercent(value: number | null, decimals: number) {
  return value == null ? "—" : `${formatMoney(value * 100, decimals)}%`;
}

function formatVatRate(
  rate: { name: string; percentage: number } | null,
  decimals: number,
) {
  if (!rate) return "—";
  return `${rate.name} (${formatMoney(rate.percentage, decimals)}%)`;
}

/**
 * ADR-053 — solicitud de cotización oficial de una unidad: el backend calcula precio sin impuestos,
 * impuestos y precio final con el motor fiscal de la factura. Ningún cálculo fiscal en el cliente.
 */
function toQuoteRequest(
  taxes: { vatCode: string | undefined; iceCode: string | null; irbpnrCode: string | null },
  inputPriceValue: number | null,
  inputPriceMode: PriceInputMode,
): SaleUnitPriceQuoteLine | null {
  const { vatCode, iceCode, irbpnrCode } = taxes;
  if (!vatCode || inputPriceValue == null) return null;
  if (inputPriceMode === "net")
    return inputPriceValue >= 0
      ? { vatCode, iceCode, irbpnrCode, unitPrice: inputPriceValue, targetTotal: null }
      : null;
  return inputPriceValue > 0
    ? { vatCode, iceCode, irbpnrCode, unitPrice: null, targetTotal: inputPriceValue }
    : null;
}

function Metric({
  label,
  value,
  tone = "neutral",
  variant,
}: {
  label: string;
  value: string;
  tone?: "success" | "warning" | "error" | "neutral";
  /** `text`: descripción a lo ancho del grupo; `highlight`: resultado principal junto a los campos. */
  variant?: "text" | "highlight";
}) {
  return (
    <div
      className={`items-metric-card items-metric-card--small${variant ? ` items-metric-card--${variant}` : ""}`}
    >
      <span className="items-metric-card__label">{label}</span>
      <strong
        className={`items-metric-card__value items-metric-card__value--${tone}`}
      >
        {" "}
        {value}
      </strong>
    </div>
  );
}

function MetricGroup({ title, children }: { title: string; children: ReactNode }) {
  const titleId = useId();
  return (
    <div className="items-metric-group" role="group" aria-labelledby={titleId}>
      <h4 id={titleId} className="items-metric-group__title">
        {title}
      </h4>
      <div className="items-metric-grid">{children}</div>
    </div>
  );
}

export function PricingTab({ t, disabled, itemId, vatRateOptions }: Props) {
  const modeLabelId = useId();
  const {
    register,
    watch,
    setValue,
    formState: { errors },
  } = useFormContext<CreateItemFormValues>();
  const fe = (msg?: string) => (msg ? t(msg, msg) : null);
  // Escalas semánticas (06): IVA es porcentaje FISCAL; margen/markup, porcentaje operativo.
  const pp = {
    salesUnitPriceDecimals: usePrecisionDecimals("salesUnitPrice"),
    moneyDecimals: usePrecisionDecimals("money"),
    unitCostDecimals: usePrecisionDecimals("unitCost"),
    averageCostDecimals: usePrecisionDecimals("averageCost"),
    percentageDecimals: usePrecisionDecimals("percentage"),
    fiscalPercentageDecimals: usePrecisionDecimals("fiscalPercentage"),
  };
  const [inputPriceMode, setInputPriceMode] =
    useState<PriceInputMode>("net");
  const [inputPriceValue, setInputPriceValue] = useState("");
  const syncedBasePrice = useRef<number | null>(null);
  const skipNextDerivedPersist = useRef(true);

  // Moneda real de la lista de precios predeterminada; si aún no existe una lista
  // (ítem nuevo), se usa la moneda configurada en el perfil de la empresa
  // (Company.CurrencyCode) — nunca un código fijo en el código del formulario.
  const priceListsState = useAsync(() =>
    priceListLookupFacade.list(true).catch(() => []),
  );
  const defaultList = (priceListsState.data ?? []).find((pl) => pl.isDefault);

  const companyProfileState = useAsync(() =>
    companyProfileLookupFacade.getProfile().catch(() => null),
  );
  const currencyCode =
    defaultList?.currencyCode ?? companyProfileState.data?.currencyCode ?? "";

  const basePrice = toNullableNumber(watch("baseSalePrice"));
  const saleVatCode = watch("taxConfig.saleVatCode");
  const selectedVatRate =
    vatRateOptions.find((rate) => rate.code === saleVatCode) ?? null;

  const profitabilityState = useAsync(
    () =>
      itemId
        ? itemService.getProfitability(itemId).catch(() => null)
        : Promise.resolve(null),
    !!itemId,
    [itemId],
  );
  const averageCost = profitabilityState.data?.averageCost ?? null;
  const hasCost = averageCost != null && averageCost > 0;
  const lastCost: number | null = null;

  const parsedInputPriceValue = toNullableNumber(inputPriceValue);
  // ADR-053 §18 — la cotización usa la configuración tributaria que se está editando (IVA, ICE e
  // IRBPNR del formulario), la misma que se guardará y aplicará la factura.
  const iceCode = watch("taxConfig.exciseTaxCode")?.trim() || null;
  const irbpnrCode = watch("taxConfig.irbpnrCode")?.trim() || null;
  const quote = useSaleUnitPriceQuote(
    toQuoteRequest({ vatCode: saleVatCode, iceCode, irbpnrCode }, parsedInputPriceValue, inputPriceMode),
  );
  const quoted = quote.status === "ready" ? quote.result : null;
  // Sin IVA: el precio ingresado es el que se guarda. Con IVA: el precio sin impuestos lo deriva
  // el servidor desde el precio final; mientras no hay respuesta vigente no hay precio que guardar.
  const computedNetPrice =
    inputPriceMode === "net" ? parsedInputPriceValue : (quoted?.unitPrice ?? null);
  const computedGrossPrice = quoted?.total ?? null;
  const computedTaxAmount = quoted?.totalTax ?? null;
  // ADR-032: un impuesto especial configurado se aplica en ventas solo si la empresa es responsable
  // de él; el precio final oficial lo refleja y aquí se explica por qué no lo incluye.
  const notResponsible = quoted == null ? [] : [
    ...(iceCode && !quoted.appliedIceCode ? ["ICE"] : []),
    ...(irbpnrCode && !quoted.appliedIrbpnrCode ? ["IRBPNR"] : []),
  ];
  const unreachableTarget =
    inputPriceMode === "gross" && quoted != null && !quoted.representable ? quoted : null;
  const utilidad =
    hasCost && computedNetPrice != null ? computedNetPrice - averageCost : null;
  const margen =
    utilidad != null && computedNetPrice != null && computedNetPrice > 0
      ? utilidad / computedNetPrice
      : null;
  const markup =
    utilidad != null && averageCost != null && averageCost > 0
      ? utilidad / averageCost
      : null;
  const isLoss = utilidad != null && utilidad < 0;
  const lowMargin = margen != null && margen >= 0 && margen < 0.1;
  const status = !hasCost
    ? {
        label: t("items.pricing.status.noCost", "Sin costo disponible"),
        tone: "neutral" as const,
      }
    : isLoss
      ? {
          label: t("items.pricing.status.loss", "Pérdida"),
          tone: "error" as const,
        }
      : lowMargin
        ? {
            label: t("items.pricing.status.lowMargin", "Margen bajo"),
            tone: "warning" as const,
          }
        : {
            label: t("items.pricing.status.healthy", "Saludable"),
            tone: "success" as const,
          };

  const valueFromBasePrice = (persistedBasePrice: number | null) => {
    if (persistedBasePrice == null) return "";
    return formatInputValue(persistedBasePrice, pp.salesUnitPriceDecimals);
  };

  useEffect(() => {
    if (syncedBasePrice.current === basePrice) return;
    syncedBasePrice.current = basePrice;
    // El precio persistido llega (reset al reabrir) junto con su tarifa IVA: en este mismo
    // commit el efecto derivado vería el input aún vacío y borraría el precio cargado.
    skipNextDerivedPersist.current = true;
    setInputPriceMode("net");
    setInputPriceValue(valueFromBasePrice(basePrice));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [basePrice]);

  const persistNetPrice = (netPrice: number | null) => {
    const next = netPrice == null ? null : roundTo(netPrice, pp.salesUnitPriceDecimals);
    if (next === syncedBasePrice.current) return;
    syncedBasePrice.current = next;
    setValue("baseSalePrice", next, {
      shouldDirty: true,
      shouldValidate: true,
    });
  };

  useEffect(() => {
    if (skipNextDerivedPersist.current) {
      skipNextDerivedPersist.current = false;
      return;
    }
    persistNetPrice(computedNetPrice);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [inputPriceMode, saleVatCode, computedNetPrice]);

  // El salto solo aplica al commit en que se sincronizó el precio persistido.
  useEffect(() => {
    skipNextDerivedPersist.current = false;
  });

  const handlePriceChange = (nextValue: string) => {
    setInputPriceValue(nextValue);
    // Sin IVA se guarda tal cual; con IVA, el precio sin impuestos llega del servidor (efecto arriba).
    persistNetPrice(inputPriceMode === "net" ? toNullableNumber(nextValue) : null);
  };

  const handleModeChange = (nextMode: PriceInputMode) => {
    setInputPriceMode(nextMode);
  };

  return (
    <ZHFormSection
      title={t("items.pricing.title", "Precio de venta, costo y rentabilidad")}
      description={t(
        "items.pricing.sectionDesc",
        "El sistema guarda siempre el precio sin IVA. Si ingresa un precio con IVA, se calculará automáticamente el precio sin IVA.",
      )}
    >
      <ZHGrid cols={4}>
        <ZHField
          label={t("items.pricing.enteredPrice", "Precio ingresado")}
          fieldError={fe(errors.baseSalePrice?.message)}
        >
          <div className="items-currency-input">
            <span className="items-currency-input__prefix">{currencyCode}</span>
            <ZhDecimalInput
              precision="salesUnitPrice"
              positiveOnly
              placeholder={t("items.pricing.pvpPlaceholder", "0.00")}
              value={inputPriceValue}
              onChange={(event) => handlePriceChange(event.target.value)}
              disabled={disabled}
              className="items-currency-input__field"
            />
          </div>
        </ZHField>

        {/* Grupo de botones: no usa ZHField porque su <label> activaría la primera opción. */}
        <div className="zh-field" role="group" aria-labelledby={modeLabelId}>
          <span id={modeLabelId} className="zh-field-label">
            {t("items.pricing.enteredPriceIs", "El precio ingresado es")}
          </span>
          <div className="items-price-mode">
            {PRICE_INPUT_MODES.map(({ mode, labelKey, labelFb }) => (
              <ZHToggleTile
                key={mode}
                title={t(labelKey, labelFb)}
                active={inputPriceMode === mode}
                onClick={() => handleModeChange(mode)}
                disabled={disabled}
              />
            ))}
          </div>
        </div>

        <ZHField
          label={t(
            "items.pricing.maxDiscount",
            "Descuento máximo permitido (%)",
          )}
          fieldError={fe(errors.saleConfig?.maxDiscountPercent?.message)}
        >
          <ZhDecimalInput
            precision="percentage"
            positiveOnly
            placeholder={t("items.pricing.maxDiscountPlaceholder", "0")}
            {...register("saleConfig.maxDiscountPercent", {
              setValueAs: optionalNumber,
            })}
            disabled={disabled}
          />
        </ZHField>

        <Metric
          label={t("items.pricing.grossFinal", "Precio final con IVA")}
          value={formatOptionalMoney(
            computedGrossPrice,
            currencyCode,
            pp.moneyDecimals,
          )}
          variant="highlight"
        />
      </ZHGrid>

      {!selectedVatRate && (
        <ZHFormAlert
          type="attention"
          message={t(
            "items.pricing.needsVat",
            "Seleccione el IVA de venta para calcular el precio final con IVA.",
          )}
        />
      )}
      {notResponsible.length > 0 && (
        <ZHFormAlert
          type="info"
          message={t(
            "items.pricing.notResponsible",
            "La empresa no está registrada como responsable de {{taxes}} en ventas: la factura no lo aplica y el precio final no lo incluye.",
          ).replace("{{taxes}}", notResponsible.join(" / "))}
        />
      )}
      {quote.status === "error" && (
        <ZHFormAlert type="error" message={quote.error} />
      )}
      {unreachableTarget && (
        <ZHFormAlert
          type="warning"
          message={t(
            "items.pricing.unreachableTarget",
            "El precio final ingresado no se puede obtener exactamente con la precisión de precios configurada. Con el precio sin IVA más cercano, el precio final oficial es {{total}}.",
          ).replace(
            "{{total}}",
            formatOptionalMoney(unreachableTarget.total, currencyCode, pp.moneyDecimals),
          )}
        />
      )}
      {!hasCost && (
        <ZHFormAlert
          type="neutral"
          message={t(
            "items.pricing.noCost",
            "No hay costo disponible. El margen se calculará cuando exista una compra confirmada.",
          )}
        />
      )}
      {isLoss && (
        <ZHFormAlert
          type="error"
          message={t(
            "items.pricing.loss",
            "El precio está por debajo del costo. Esta venta generaría pérdida.",
          )}
        />
      )}
      {!isLoss && lowMargin && (
        <ZHFormAlert
          type="warning"
          message={t(
            "items.pricing.lowMargin",
            "Margen bajo. Revise si el precio es correcto.",
          )}
        />
      )}

      <div className="items-metric-groups">
        <MetricGroup title={t("items.pricing.group.price", "Precio e IVA")}>
          <Metric
            label={t("items.pricing.saleVatRate", "Tarifa IVA venta")}
            value={formatVatRate(selectedVatRate, pp.fiscalPercentageDecimals)}
            variant="text"
          />
          <Metric
            label={t("items.pricing.netToSave", "Precio sin IVA que se guardará")}
            value={formatOptionalMoney(
              computedNetPrice,
              currencyCode,
              pp.salesUnitPriceDecimals,
            )}
          />
          <Metric
            label={t("items.pricing.vatCalculated", "IVA calculado")}
            value={formatOptionalMoney(
              computedTaxAmount,
              currencyCode,
              pp.moneyDecimals,
            )}
          />
        </MetricGroup>
        <MetricGroup title={t("items.pricing.group.cost", "Costos")}>
          <Metric
            label={t("items.pricing.currentBaseCost", "Costo base actual")}
            value={formatOptionalMoney(
              hasCost ? averageCost : null,
              currencyCode,
              // ERP-PRECISION-FRONTEND-06B: la fuente sigue siendo averageCost (sin cambio de
              // datos) → averageCostDecimals.
              pp.averageCostDecimals,
            )}
          />
          <Metric
            label={t("items.pricing.lastCost", "Último costo")}
            value={formatOptionalMoney(
              lastCost,
              currencyCode,
              // ERP-PRECISION-FRONTEND-06B: último costo → unitCostDecimals.
              pp.unitCostDecimals,
            )}
          />
          <Metric
            label={t("items.pricing.averageCost", "Costo promedio")}
            value={formatOptionalMoney(
              hasCost ? averageCost : null,
              currencyCode,
              // ERP-PRECISION-FRONTEND-06B: costo promedio → averageCostDecimals.
              pp.averageCostDecimals,
            )}
          />
        </MetricGroup>
        <MetricGroup title={t("items.pricing.group.profitability", "Rentabilidad")}>
          <Metric
            label={t(
              "items.pricing.estimatedProfit",
              "Utilidad estimada por unidad",
            )}
            value={formatOptionalMoney(utilidad, currencyCode, pp.salesUnitPriceDecimals)}
            tone={isLoss ? "error" : lowMargin ? "warning" : "neutral"}
          />
          <Metric
            label={t("items.pricing.salesMargin", "Margen sobre venta")}
            value={formatOptionalPercent(margen, pp.percentageDecimals)}
            tone={isLoss ? "error" : lowMargin ? "warning" : "neutral"}
          />
          <Metric
            label={t("items.pricing.costMarkup", "Markup sobre costo")}
            value={formatOptionalPercent(markup, pp.percentageDecimals)}
            tone={isLoss ? "error" : lowMargin ? "warning" : "neutral"}
          />
          <Metric
            label={t("items.pricing.status", "Estado")}
            value={status.label}
            tone={status.tone}
          />
        </MetricGroup>
      </div>
    </ZHFormSection>
  );
}
