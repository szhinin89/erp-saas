import { useFormContext } from "react-hook-form";
import { ZHField, ZHGrid } from "../zh/ZHForm";
import { ZhSelect } from "../zh/inputs";
import { useI18n } from "../../i18n/i18n";
import type { SriSpecialTaxRateLookup } from "../../modules/items/catalog/api/catalogService";

/** Tarifa oficial tal como la publica el catálogo SRI: porcentaje o valor por unidad. */
function specialTaxRateLabel(rate: SriSpecialTaxRateLookup, perUnit: string): string {
  const value =
    rate.calculationType === "Specific" && rate.unitValue != null
      ? `$${rate.unitValue} ${perUnit}`
      : rate.percentage != null
        ? `${rate.percentage}%`
        : rate.calculationType;
  return `${rate.code} — ${rate.name} (${value})`;
}

type Props = {
  /** Rutas de los campos del formulario que los contiene (cada formulario tiene su forma). */
  iceField: string;
  irbpnrField: string;
  iceOptions: SriSpecialTaxRateLookup[];
  irbpnrOptions: SriSpecialTaxRateLookup[];
  disabled?: boolean;
  iceError?: string | null;
  irbpnrError?: string | null;
  /**
   * Configuración ya guardada del producto: se muestra y conserva aunque hoy no sea operable o no esté
   * en el catálogo activo (histórica). Nunca se modifica automáticamente.
   */
  currentIce?: string | null;
  currentIrbpnr?: string | null;
};

/**
 * ADR-032 / ADR-053 §18 — selección de los impuestos especiales del ítem (ICE e IRBPNR) desde los
 * catálogos SRI oficiales. Componente único para el formulario de Ítems y el editor rápido; lo que
 * se elige se guarda en la configuración tributaria oficial del ítem y es lo que la factura aplica.
 */
export function SpecialTaxFields({
  iceField,
  irbpnrField,
  iceOptions,
  irbpnrOptions,
  disabled = false,
  iceError,
  irbpnrError,
  currentIce,
  currentIrbpnr,
}: Props) {
  const { t } = useI18n();
  const { register } = useFormContext();
  const perUnit = t("items.tax.perUnit", "por unidad");
  const none = t("items.tax.notApplicable", "— No aplica —");
  const notOperable = t("items.tax.notOperable", "no aplicable en ventas");
  // La operabilidad la decide el backend (`saleOperationalError`); aquí solo se muestra y se respeta.
  const options = (rates: SriSpecialTaxRateLookup[], current: string | null | undefined) => (
    <>
      <option value="">{none}</option>
      {current && !rates.some((r) => r.code === current) && (
        <option value={current}>{`${current} — ${t("items.tax.historical", "configuración histórica")}`}</option>
      )}
      {rates.map((rate) => (
        <option
          key={rate.code}
          value={rate.code}
          disabled={!!rate.saleOperationalError && rate.code !== current}
          title={rate.saleOperationalError ?? undefined}
        >
          {specialTaxRateLabel(rate, perUnit)}
          {rate.saleOperationalError ? ` — ${notOperable}` : ""}
        </option>
      ))}
    </>
  );
  return (
    <ZHGrid cols={2}>
      <ZHField label={t("items.tax.exciseTaxCode", "Código ICE")} fieldError={iceError}>
        <ZhSelect {...register(iceField)} disabled={disabled}>
          {options(iceOptions, currentIce)}
        </ZhSelect>
      </ZHField>
      <ZHField label={t("items.tax.irbpnrCode", "IRBPNR")} fieldError={irbpnrError}>
        <ZhSelect {...register(irbpnrField)} disabled={disabled}>
          {options(irbpnrOptions, currentIrbpnr)}
        </ZhSelect>
      </ZHField>
    </ZHGrid>
  );
}
