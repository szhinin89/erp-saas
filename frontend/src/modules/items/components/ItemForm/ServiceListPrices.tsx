import { ZHDataTable, type ZHDataTableColumn } from "../../../../components/zh/ZHDataTable";
import { ZHMoneyValue } from "../../../../components/zh/ZHMoneyValue";
import { formatApiRequestError } from "../../../lib/apiError";
import { presentationPricingFacade } from "../../../pricing/facades/presentationPricingFacade";
import { useRetryableCalculation } from "../../hooks/useRetryableCalculation";
import type { ItemPriceList } from "../../hooks/useItemPricingSetup";
import { RetryAlert } from "./RetryAlert";

type Props = {
  t: (key: string, fallback?: string) => string;
  /** undefined = servicio en creación. */
  itemId?: string;
  /** Listas asignadas. */
  lists: ItemPriceList[];
  basePrice: number | null;
};

/** Precio efectivo de un servicio en cada una de sus listas, con la regla que lo determina. */
export function ServiceListPrices({ t, itemId, lists, basePrice }: Props) {
  const prices = useRetryableCalculation(
    basePrice === null || lists.length === 0
      ? null
      : { itemId: itemId ?? null, baseSalePrice: basePrice, listIds: lists.map((l) => l.id) },
    ({ itemId: id, baseSalePrice }) => presentationPricingFacade.simulateLists(id, baseSalePrice),
    (err) => formatApiRequestError(err, {
      generic: t("items.commercial.lists.pricesError", "No se pudieron consultar los precios por lista."),
    }),
  );
  if (lists.length === 0) return null;
  const resultOf = (list: ItemPriceList) => prices.result?.find((r) => r.priceListId === list.id);
  const columns: ZHDataTableColumn<ItemPriceList>[] = [
    { key: "list", header: t("items.commercial.col.list", "Lista"), render: (l) => l.name },
    { key: "price", header: t("items.commercial.col.effective", "Precio efectivo"),
      render: (l) => {
        if (!l.inForce) return t("items.commercial.notInForce", "Fuera de vigencia");
        if (prices.status === "calculating") return t("items.commercial.calculating", "Calculando…");
        return <ZHMoneyValue value={resultOf(l)?.netPrice} precision="salesUnitPrice" currencySymbol={`${l.currencyCode} `} align="start" emphasis="strong" />;
      } },
    { key: "rule", header: t("items.commercial.col.rule", "Regla aplicada"),
      render: (l) => resultOf(l)?.ruleSummary.description ?? "—" },
  ];
  return (
    <div className="items-commercial__lists">
      {prices.status === "error" && <RetryAlert t={t} message={prices.error} onRetry={prices.retry} />}
      <ZHDataTable columns={columns} rows={lists} rowKey={(l) => l.id} tableClassName="table--compact" />
    </div>
  );
}
