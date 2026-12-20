import { useFormContext } from "react-hook-form";
import {
  ZHField,
  ZHFormSection,
  ZHGrid,
} from "../../../../components/zh/ZHForm";
import { ZhSelect } from "../../../../components/zh/inputs";
import { SpecialTaxFields } from "../../../../components/items/SpecialTaxFields";
import type { SriSpecialTaxRateLookup } from "../../catalog/api/catalogService";
import type { CreateItemFormValues } from "../../schemas/createItemSchema";

type Props = {
  t: (key: string, fallback?: string) => string;
  disabled: boolean;
  vatRateOptions: { code: string; name: string; percentage: number }[];
  iceRateOptions: SriSpecialTaxRateLookup[];
  irbpnrRateOptions: SriSpecialTaxRateLookup[];
  /** Configuración especial ya guardada del producto (se conserva aunque sea histórica). */
  saved?: { iceCode: string | null; irbpnrCode: string | null };
};

export function TaxConfigTab({
  t,
  disabled,
  vatRateOptions,
  iceRateOptions,
  irbpnrRateOptions,
  saved,
}: Props) {
  const {
    register,
    formState: { errors },
  } = useFormContext<CreateItemFormValues>();
  const fe = (msg?: string) => (msg ? t(msg, msg) : null);

  return (
    <>
      <ZHFormSection
        title={t("items.tax.saleVat", "IVA en Venta")}
        description={t(
          "items.tax.saleVatDesc",
          'Seleccione explícitamente el IVA de venta vigente del catálogo SRI. Para tratamientos sin impuesto use 0%, no objeto o exento según corresponda.',
        )}
      >
        <ZHGrid cols={2}>
          <ZHField
            label={t("items.tax.saleVatCode", "Tarifa IVA venta")}
            required
            fieldError={fe(errors.taxConfig?.saleVatCode?.message)}
          >
            <ZhSelect {...register("taxConfig.saleVatCode")} disabled={disabled}>
              <option value="" disabled>
                {t("items.tax.selectVat", "— Seleccione IVA —")}
              </option>
              {vatRateOptions.map((v) => (
                <option key={v.code} value={v.code}>
                  {v.code} — {v.name} ({v.percentage}%)
                </option>
              ))}
            </ZhSelect>
          </ZHField>
        </ZHGrid>
      </ZHFormSection>

      <ZHFormSection
        title={t("items.tax.purchaseVat", "IVA en Compra")}
        description={t(
          "items.tax.purchaseVatDesc",
          "Tarifa que se aplica cuando este ítem se compra a un proveedor. Independiente de la tarifa de venta.",
        )}
      >
        <ZHGrid cols={2}>
          <ZHField
            label={t("items.tax.purchaseVatCode", "Tarifa IVA compra")}
            required
            fieldError={fe(errors.taxConfig?.purchaseVatCode?.message)}
          >
            <ZhSelect
              {...register("taxConfig.purchaseVatCode")}
              disabled={disabled}
            >
              <option value="" disabled>
                {t("items.tax.selectVat", "— Seleccione IVA —")}
              </option>
              {vatRateOptions.map((v) => (
                <option key={v.code} value={v.code}>
                  {v.code} — {v.name} ({v.percentage}%)
                </option>
              ))}
            </ZhSelect>
          </ZHField>
        </ZHGrid>
      </ZHFormSection>

      <ZHFormSection
        title={t("items.tax.special", "Impuestos especiales (ICE e IRBPNR)")}
        description={t(
          "items.tax.specialDesc",
          "Solo para bienes gravados por el SRI. Se aplican en las ventas cuando la empresa es responsable de ese impuesto.",
        )}
      >
        <SpecialTaxFields
          iceField="taxConfig.exciseTaxCode"
          irbpnrField="taxConfig.irbpnrCode"
          iceOptions={iceRateOptions}
          irbpnrOptions={irbpnrRateOptions}
          disabled={disabled}
          iceError={fe(errors.taxConfig?.exciseTaxCode?.message)}
          irbpnrError={fe(errors.taxConfig?.irbpnrCode?.message)}
          currentIce={saved?.iceCode}
          currentIrbpnr={saved?.irbpnrCode}
        />
      </ZHFormSection>
    </>
  );
}
