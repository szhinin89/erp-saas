import { useMemo } from "react";
import { useWatch, type Control } from "react-hook-form";
import { useI18n } from "../../../../i18n/i18n";
import { useServerCalculation } from "../../../../hooks/useServerCalculation";
import { formatApiRequestError, readApiErrorMessage } from "../../../lib/apiError";
import {
  salesOrderService,
  type SalesOrderCalculationDto,
  type SalesOrderCalculationRequest,
} from "../api/salesOrderService";
import type { SalesOrderFormValues } from "../schemas/salesOrderSchema";

export type SalesOrderCalculationState =
  | { status: "empty" | "incomplete" | "calculating"; result: null; error: null }
  | { status: "ready"; result: SalesOrderCalculationDto; error: null }
  | { status: "error"; result: null; error: string };

/** Solicitud de cálculo, o null si alguna línea aún no puede calcularse. */
function toRequest(
  customerId: string,
  lines: SalesOrderFormValues["lines"],
): SalesOrderCalculationRequest | null {
  const complete = lines.every((line) => {
    const quantity = Number(line.quantity);
    const price = String(line.unitPrice ?? "") === "" ? NaN : Number(line.unitPrice);
    const discount = Number(line.discountPct || 0);
    return quantity > 0 && price >= 0 && discount >= 0 && discount <= 100;
  });
  if (!complete) return null;
  return {
    customerId: customerId || null,
    lines: lines.map((line) => ({
      itemId: line.itemId,
      quantity: Number(line.quantity),
      unitPrice: Number(line.unitPrice),
      discountPct: Number(line.discountPct || 0),
      packagingLevelId: line.packagingLevelId,
      description: line.description,
    })),
  };
}

/**
 * Importes e impuestos de las líneas en edición, calculados por el servidor. Un resultado solo se
 * ofrece mientras corresponde exactamente a los datos actuales: al cambiar algo, o si la respuesta
 * llega tarde, no se muestra como vigente.
 */
export function useSalesOrderTotals(
  control: Control<SalesOrderFormValues>,
): SalesOrderCalculationState {
  const { t } = useI18n();
  const customerId = useWatch({ control, name: "customerId" });
  const lines = useWatch({ control, name: "lines" });
  const built = toRequest(customerId, lines ?? []);
  const request = built && built.lines.length > 0 ? built : null;
  const calculation = useServerCalculation(
    request,
    salesOrderService.calculate,
    (err) =>
      readApiErrorMessage(err) ??
      formatApiRequestError(err, { generic: t("sales.orders.totals.error") }),
  );

  const hasLines = (lines?.length ?? 0) > 0;
  return useMemo<SalesOrderCalculationState>(() => {
    switch (calculation.status) {
      case "idle":
        return { status: hasLines ? "incomplete" : "empty", result: null, error: null };
      case "calculating":
        return { status: "calculating", result: null, error: null };
      default:
        return calculation;
    }
  }, [calculation, hasLines]);
}
