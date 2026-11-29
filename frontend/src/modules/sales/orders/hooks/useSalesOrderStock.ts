import { useCallback, useEffect, useState } from "react";
import {
  salesOrderService,
  type SalesOrderStockLineDto,
  type SalesOrderStockRequestLine,
} from "../api/salesOrderService";

const DELAY_MS = 300;

export type SalesOrderStockState =
  | { status: "loading" }
  | { status: "error" }
  | { status: "ready"; line: SalesOrderStockLineDto };

interface StockSource {
  itemId: string;
  warehouseId?: string | null;
  packagingLevelId?: string | null;
}

/**
 * Existencia informativa de cada línea en su bodega y presentación. Se consulta de nuevo al cambiar
 * cualquiera de ellas; una respuesta anterior nunca se muestra como vigente y un fallo se informa
 * como tal, no como cero.
 */
export function useSalesOrderStock(lines: StockSource[]) {
  const request: SalesOrderStockRequestLine[] = lines.map((line) => ({
    itemId: line.itemId,
    warehouseId: line.warehouseId || null,
    packagingLevelId: line.packagingLevelId || null,
  }));
  const key = request.length > 0 ? JSON.stringify(request) : "";
  const [answer, setAnswer] = useState<{ key: string; lines: SalesOrderStockLineDto[] | null }>();

  useEffect(() => {
    if (!key) return;
    let current = true;
    const timer = setTimeout(() => {
      salesOrderService
        .stock(JSON.parse(key) as SalesOrderStockRequestLine[])
        .then((found) => {
          if (current) setAnswer({ key, lines: found });
        })
        .catch(() => {
          if (current) setAnswer({ key, lines: null });
        });
    }, DELAY_MS);
    return () => {
      current = false;
      clearTimeout(timer);
    };
  }, [key]);

  return useCallback(
    (index: number): SalesOrderStockState => {
      if (!answer || answer.key !== key) return { status: "loading" };
      const line = answer.lines?.[index];
      return line ? { status: "ready", line } : { status: "error" };
    },
    [answer, key],
  );
}
