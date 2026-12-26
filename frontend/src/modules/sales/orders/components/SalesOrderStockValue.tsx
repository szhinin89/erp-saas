import { ZHNumberValue } from "../../../../components/zh/ZHNumberValue";
import { useI18n } from "../../../../i18n/i18n";
import { ZHStockAvailability } from "../../../inventory/facades/stockAvailabilityDisplayFacade";
import type { SalesOrderStockState } from "../hooks/useSalesOrderStock";

/**
 * Texto de existencia de una línea; no se muestra para servicios ni ítems sin inventario.
 * INVENTORY-AVAILABILITY-SSOT-02 — la disponibilidad oficial se muestra en unidad base con
 * `ZHStockAvailability` (precisión `baseQuantity`); las presentaciones completas son el dato que ya
 * calculó el backend, nunca una conversión del frontend.
 */
export function SalesOrderStockValue({
  stock,
  presentationName,
  baseName,
}: {
  stock: SalesOrderStockState;
  presentationName: string;
  baseName: string;
}) {
  const { t } = useI18n();
  if (stock.status === "ready" && stock.line.status === "NotTracked") return null;
  const line = stock.status === "ready" && stock.line.status === "Available" ? stock.line : null;

  return (
    <span className="so-stock zh-text-muted" role="status">
      {t("sales.orders.stock.label")}:{" "}
      {stock.status === "loading" ? (
        t("sales.orders.stock.loading")
      ) : line ? (
        <>
          <ZHStockAvailability
            participatesInInventory
            available={line.baseQuantity}
            uomLabel={baseName}
            labels={{
              available: null,
              zero: t("sales.orders.stock.zero"),
              negative: t("sales.orders.stock.negative"),
            }}
          />
          {presentationName !== baseName && line.quantity != null ? (
            <span>
              {" · "}
              {t("sales.orders.stock.completePresentations")}:{" "}
              <ZHNumberValue precision="quantity" value={line.quantity} /> {presentationName}
            </span>
          ) : null}
        </>
      ) : (
        t("sales.orders.stock.unavailable")
      )}
    </span>
  );
}
