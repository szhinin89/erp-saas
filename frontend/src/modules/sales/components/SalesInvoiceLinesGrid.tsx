import { collectSalesLineIssues, type SalesLineIssue } from "../utils/salesLineIssues";
import { accumulatedStockShortages, type SalesStockShortage } from "../utils/salesCalc";
import type { SalesOrderCalculatedLineDto } from "../orders/api/salesOrderService";
import type { SalesInvoiceDetailDto } from "../api/salesService";
import type { SalesLineFormValues } from "../schemas/salesInvoiceSchema";
import type { WarehouseDto } from "../../inventory/facades/warehouseLookupFacade";
import type { ItemWarehouseAvailabilityDto } from "../../inventory/facades/stockLookupFacade";
import { SalesInvoiceLineGridRow } from "./SalesInvoiceLineGridRow";

interface SalesInvoiceLinesGridProps {
  lines: SalesLineFormValues[];
  lineIssues?: SalesLineIssue[];
  backendLines?: SalesInvoiceDetailDto[];
  disabled: boolean;
  readOnly: boolean;
  /** Filas sin edición comercial, conservando los avisos de validación del borrador. */
  commercialLocked?: boolean;
  vatLabel: (code: string) => string;
  /** ADR-053 — importes oficiales por línea calculados por el servidor, en el orden de `lines`. */
  calculatedLines?: (SalesOrderCalculatedLineDto | null)[];
  /** SALES-STOCK-ACCUMULATED-PRECHECK-01: faltantes por grupo (producto, bodega) ya calculados por
   * useSalesPage — el mismo resultado de `lineIssues`; sin él se calcula una vez aquí. */
  stockShortages?: ReadonlyMap<number, SalesStockShortage>;
  warehouses: WarehouseDto[];
  selectedWarehouseId: string;
  onUpdate: (key: number, field: string, value: unknown) => void;
  onUpdateWarehouse: (
    key: number,
    warehouseId: string,
    option?: ItemWarehouseAvailabilityDto,
  ) => void;
  onUpdatePresentation?: (key: number, packagingLevelId: string) => void;
  onRemove: (key: number) => void;
}

/**
 * SALES-INVOICE-LINES-GRID-UX-01B / COMPACT-DENSITY-01C: grilla horizontal de líneas ya
 * agregadas a la factura, con cabecera de columnas visible — mismo patrón visual Y densidad que
 * el buscador de productos (SalesItemSearchResultsGrid): un único contenedor de tabla
 * (`.sfl-table`) con la cabecera pegada arriba y las filas una debajo de otra, separadas solo
 * por un borde inferior sutil, sin gap ni sombra ni apariencia de tarjetas sueltas.
 * Responsabilidad de este componente: renderizar la cabecera, mapear cada línea a
 * `SalesInvoiceLineGridRow` (que es solo la fila) y mostrar el estado vacío — nada de cálculo ni
 * de estado propio. Local al módulo Sales, no Design System global, por la misma razón que el
 * buscador: depende de datos/reglas propias de Ventas.
 *
 * La cabecera (`.sfl-header`) y cada fila (`.sf-product`, dentro de SalesInvoiceLineGridRow)
 * comparten el mismo `grid-template-columns` a través de la variable CSS `--sfl-cols` (definida
 * una sola vez en `.sf-products`, sales-product-card.css) — así quedan alineadas por
 * construcción, nunca por coincidencia de valores repetidos en dos lugares.
 */
export function SalesInvoiceLinesGrid({
  lines,
  lineIssues,
  backendLines,
  disabled,
  readOnly,
  commercialLocked = false,
  vatLabel,
  calculatedLines,
  stockShortages: providedShortages,
  warehouses,
  selectedWarehouseId,
  onUpdate,
  onUpdateWarehouse,
  onUpdatePresentation,
  onRemove,
}: SalesInvoiceLinesGridProps) {
  const stockShortages = providedShortages ?? accumulatedStockShortages(lines, calculatedLines ?? []);
  const issues = readOnly ? [] : (lineIssues ?? collectSalesLineIssues(lines, [], calculatedLines ?? [], stockShortages));
  if (lines.length === 0) {
    return (
      // POS-VIEWPORT-LAYOUT-01: empty state compacto y accionable (no una gran zona vacía).
      <div className="sf-products-empty">
        <span className="material-symbols-outlined sf-products-empty__icon">
          add_shopping_cart
        </span>
        <div className="sf-products-empty__text">
          <p className="sf-products-empty__title">Agrega un producto para comenzar</p>
          <p className="sf-products-empty__hint">
            Busca por nombre, SKU o escanea el código de barras ·{" "}
            <kbd className="sf-products-empty__kbd zh-code-value">F2</kbd> enfoca el buscador
          </p>
        </div>
      </div>
    );
  }

  return (
    // SALES-INVOICE-LINES-GRID-COMPACT-DENSITY-01C: cabecera + filas comparten un único
    // contenedor de tabla (.sfl-table, sales-product-card.css) — sin gap entre ellas, para que
    // se vean como una grilla continua (mismo criterio que .sf-search-dropdown en el buscador),
    // no como tarjetas sueltas espaciadas.
    <div className="sfl-table">
      <div className="sfl-header" role="row">
        <span className="sfl-header__cell">Línea</span>
        <span className="sfl-header__cell">Producto</span>
        <span className="sfl-header__cell">Precio lista</span>
        <span className="sfl-header__cell">Descuento</span>
        <span className="sfl-header__cell">Precio facturado</span>
        <span className="sfl-header__cell">Stock / Ubicación</span>
        <span className="sfl-header__cell">Cantidad</span>
        <span className="sfl-header__cell">Total</span>
      </div>

      {lines.map((l, idx) => (
        <SalesInvoiceLineGridRow
          key={l._key}
          index={idx}
          line={l}
          issues={issues.filter(issue => issue.key === l._key)}
          backendLine={backendLines?.[idx]}
          disabled={disabled || commercialLocked}
          readOnly={readOnly}
          vatLabel={vatLabel(l.vatCode)}
          calculatedLine={calculatedLines?.[idx] ?? null}
          stockShortage={readOnly ? undefined : stockShortages.get(l._key)}
          warehouses={warehouses}
          selectedWarehouseId={selectedWarehouseId}
          onUpdate={onUpdate}
          onUpdateWarehouse={onUpdateWarehouse}
          onUpdatePresentation={onUpdatePresentation}
          onRemove={onRemove}
        />
      ))}
    </div>
  );
}
