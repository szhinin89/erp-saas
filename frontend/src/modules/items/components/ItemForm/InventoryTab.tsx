import { Controller, useFormContext } from "react-hook-form";
import { useNavigate } from "react-router-dom";
import {
  ZHBtn,
  ZHField,
  ZHFormSection,
  ZHGrid,
  ZHToggle,
} from "../../../../components/zh/ZHForm";
import { ZhDecimalInput } from "../../../../components/zh/inputs/ZhDecimalInput";
import { UnitConversionsSection } from "../../detail/components/CollectionSection";
import type { CreateItemFormValues } from "../../schemas/createItemSchema";
import type { ItemUnitConversionDto } from "../../../../types/items";

type Props = {
  t: (key: string, fallback?: string) => string;
  disabled: boolean;
  isEditMode: boolean;
  itemId?: string;
  unitConversions?: ItemUnitConversionDto[];
};

// Vacío = sin valor (null), nunca 0. RHF también pasa aquí el null inicial y el de cada reset; y no
// admite combinarlo con `valueAsNumber`, que tiene prioridad y convierte el vacío en NaN.
const optionalNumber = (value: unknown) =>
  value === "" || value == null ? null : Number(value);

export function InventoryTab({
  t,
  disabled,
  isEditMode,
  itemId,
  unitConversions,
}: Props) {
  const {
    register,
    watch,
    control,
    formState: { errors },
  } = useFormContext<CreateItemFormValues>();
  const navigate = useNavigate();
  const fe = (msg?: string) => (msg ? t(msg, msg) : null);

  if (watch("nature") === "Service")
    return (
      <p className="zh-text-muted">
        {t(
          "items.nature.serviceInventory",
          "Los servicios no participan en inventario.",
        )}
      </p>
    );

  return (
    <>
      <ZHFormSection
        title={t("items.stock.title", "Configuración de inventario")}
        description={t(
          "items.stock.sectionDesc",
          "Cómo se controla el stock de este ítem: si se rastrea cantidad, por lote/serie, y en qué unidades.",
        )}
      >
        <div className="items-option-grid">
          <Controller
            name="stockConfig.stockControlEnabled"
            control={control}
            render={({ field }) => (
              <ZHToggle
                label={t(
                  "items.stock.stockControlEnabled",
                  "Controlar disponibilidad",
                )}
                description={t(
                  "items.stock.stockControlEnabledDesc",
                  "Valida existencias cuando el control de la empresa está activo. El producto siempre registra inventario.",
                )}
                value={!!field.value}
                onChange={field.onChange}
                disabled={disabled}
              />
            )}
          />
          <Controller
            name="stockConfig.tracksLot"
            control={control}
            render={({ field }) => (
              <ZHToggle
                label={t("items.stock.tracksLot", "Rastreo por lote")}
                description={t(
                  "items.stock.tracksLotDesc",
                  "Cada movimiento de este ítem exige indicar el lote de origen.",
                )}
                value={!!field.value}
                onChange={field.onChange}
                disabled={disabled}
              />
            )}
          />
          <Controller
            name="stockConfig.tracksSeries"
            control={control}
            render={({ field }) => (
              <ZHToggle
                label={t("items.stock.tracksSeries", "Rastreo por serie")}
                description={t(
                  "items.stock.tracksSeriesDesc",
                  "Cada unidad de este ítem se identifica con un número de serie individual.",
                )}
                value={!!field.value}
                onChange={field.onChange}
                disabled={disabled}
              />
            )}
          />
          <Controller
            name="stockConfig.allowDecimalQty"
            control={control}
            render={({ field }) => (
              <ZHToggle
                label={t("items.stock.allowDecimalQty", "Cantidades decimales")}
                description={t(
                  "items.stock.allowDecimalQtyDesc",
                  "Permite manejar existencias con decimales (p. ej. 1.5 kg).",
                )}
                value={!!field.value}
                onChange={field.onChange}
                disabled={disabled}
              />
            )}
          />
          <Controller
            name="stockConfig.allowDecimalSale"
            control={control}
            render={({ field }) => (
              <ZHToggle
                label={t("items.stock.allowDecimalSale", "Venta en decimales")}
                description={t(
                  "items.stock.allowDecimalSaleDesc",
                  "Permite vender cantidades con decimales de este ítem.",
                )}
                value={!!field.value}
                onChange={field.onChange}
                disabled={disabled}
              />
            )}
          />
        </div>
      </ZHFormSection>

      <div className="items-form-columns">
        <ZHFormSection
          title={t("items.stock.limitsTitle", "Límites de stock")}
          description={t(
            "items.stock.limitsDesc",
            "Cantidades mínima y máxima de referencia, en la unidad base del ítem.",
          )}
        >
          <ZHGrid cols={2}>
            <ZHField
              label={t("items.stock.minStockQty", "Stock mínimo")}
              fieldError={fe(errors.stockConfig?.minStockQty?.message)}
            >
              <ZhDecimalInput
                precision="quantity"
                positiveOnly
                {...register("stockConfig.minStockQty", {
                  setValueAs: optionalNumber,
                })}
                disabled={disabled}
              />
            </ZHField>
            <ZHField
              label={t("items.stock.maxStockQty", "Stock máximo")}
              fieldError={fe(errors.stockConfig?.maxStockQty?.message)}
            >
              <ZhDecimalInput
                precision="quantity"
                positiveOnly
                {...register("stockConfig.maxStockQty", {
                  setValueAs: optionalNumber,
                })}
                disabled={disabled}
              />
            </ZHField>
          </ZHGrid>
        </ZHFormSection>

        {isEditMode && itemId && (
          <ZHFormSection
            title={t("items.traceability.title", "Trazabilidad")}
            description={t(
              "items.traceability.desc",
              "Historial completo de movimientos de inventario de este producto.",
            )}
          >
            <ZHBtn
              type="button"
              variant="primary"
              onClick={() => navigate(`/inventory/kardex?productId=${itemId}`)}
            >
              <span className="material-symbols-outlined zh-icon-md">
                history
              </span>
              {t("items.traceability.viewKardex", "Ver Kardex de este producto")}
            </ZHBtn>
          </ZHFormSection>
        )}
      </div>

      <ZHFormSection
        title={t("items.conversions.title", "Conversiones de unidad")}
        description={t(
          "items.conversions.sectionDesc",
          "Equivalencias entre la unidad base y otras unidades de manejo (p. ej. caja = 12 unidades).",
        )}
      >
        {isEditMode ? (
          <UnitConversionsSection t={t} conversions={unitConversions ?? []} />
        ) : (
          <p className="zh-inline-empty">
            {t(
              "items.conversions.availableAfterCreate",
              "Guarda el ítem primero para agregar conversiones de unidad.",
            )}
          </p>
        )}
      </ZHFormSection>
    </>
  );
}
