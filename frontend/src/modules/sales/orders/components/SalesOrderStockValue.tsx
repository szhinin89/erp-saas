import { ZHNumberValue } from "../../../../components/zh/ZHNumberValue";
import { useI18n } from "../../../../i18n/i18n";
import type { SalesOrderStockState } from "../hooks/useSalesOrderStock";

/** Texto de existencia de una línea; no se muestra para servicios ni ítems sin inventario. */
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
          <ZHNumberValue precision="quantity" value={line.quantity} /> {presentationName}
          {line.quantity !== line.baseQuantity ? (
            <>
              {" ("}
              <ZHNumberValue precision="quantity" value={line.baseQuantity} /> {baseName}
              {")"}
            </>
          ) : null}
        </>
      ) : (
        t("sales.orders.stock.unavailable")
      )}
    </span>
  );
}
