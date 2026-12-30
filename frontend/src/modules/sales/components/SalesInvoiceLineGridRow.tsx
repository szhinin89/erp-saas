import type { SalesLineIssue, SalesLineIssueColumn } from "../utils/salesLineIssues";
import type { SalesOrderCalculatedLineDto } from "../orders/api/salesOrderService";
import { lineDisplayAmounts } from "../hooks/useSalesInvoiceCalculation";
import { Link } from "react-router-dom";
import type { SalesInvoiceDetailDto } from "../api/salesService";
import type { SalesLineFormValues } from "../schemas/salesInvoiceSchema";
import type { WarehouseDto } from "../../inventory/facades/warehouseLookupFacade";
import type { ItemWarehouseAvailabilityDto } from "../../inventory/facades/stockLookupFacade";
import { ZHStockAvailability } from "../../inventory/facades/stockAvailabilityDisplayFacade";
import { ZhDecimalInput } from "../../../components/zh/inputs/ZhDecimalInput";
import { ZhSelect } from "../../../components/zh/inputs/ZhSelect";
import { ZhWarehouseSelector } from "../../../components/zh/inputs/ZhWarehouseSelector";
import { ZHRowDeleteAction } from "../../../components/zh/ZHRowDeleteAction";
import { ZHLineCard } from "../../../components/zh/ZHLineCard";
import { ZHFieldLabel } from "../../../components/zh/ZHFieldLabel";
import { ZHMoneyValue } from "../../../components/zh/ZHMoneyValue";
import { ZHInputGroup } from "../../../components/zh/ZHInputGroup";
import { getPrecisionPolicy } from "../../../lib/config/precisionPolicy.config";
import { useOptionalI18n } from "../../../i18n/i18n";
import { formatDecimalDisplay } from "../../../lib/sanitizers";
import { ZHNumberValue } from "../../../components/zh/ZHNumberValue";
import { usePrecisionDecimals } from "../../../hooks/usePrecisionPolicy";
import { PRICING_SOURCES_WITHOUT_RULE, resolveLinePriceListLabel } from "../utils/pricingTraceability";
import {
  calcInvoicedUnitPrice,
  type SalesStockShortage,
  parenthesizeRateLabel,
  presentationEquivalence,
  lineBaseQuantity,
  discountBadgeText,
} from "../utils/salesCalc";

/** Clases de layout del POS aplicadas a ZHStockAvailability (el componente no trae CSS propio). */
const STOCK_CLASSES = {
  quantity: "sf-product__stock-qty",
  empty: "sf-product__stock-qty--empty",
  uom: "sf-product__stock-uom",
};

interface SalesInvoiceLineGridRowProps {
  line: SalesLineFormValues;
  issues?: SalesLineIssue[];
  backendLine?: SalesInvoiceDetailDto;
  disabled: boolean;
  readOnly: boolean;
  vatLabel: string;
  /** ADR-053 — importes oficiales de esta línea calculados por el servidor sobre el documento
   * completo (edición). null mientras no hay un cálculo vigente. */
  calculatedLine?: SalesOrderCalculatedLineDto | null;
  /** Faltante acumulado del grupo (producto, bodega), ya calculado: la fila no recalcula stock. */
  stockShortage?: SalesStockShortage;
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
  /** Posición de la línea en la factura (0-based) — solo para el número visible "N." junto al
   * botón eliminar; no participa en ningún cálculo. */
  index: number;
}

/**
 * SALES-INVOICE-LINES-GRID-UX-01 / 01B: fila de línea de factura ya agregada, extraída de
 * SalesInvoiceDetailsSection (antes `SalesProductCard`) — mismo criterio de grilla horizontal
 * compacta CON cabecera de columnas que `SalesItemSearchResultsGrid` (buscador), pero adaptada al
 * dominio de una línea ya confirmada: aquí los datos no son "propuestas a elegir" sino valores
 * editables (cantidad, precio facturado, % descuento manual) más el detalle de la regla de
 * precios que ya se aplicó al agregar el ítem. Debe renderizarse siempre dentro de
 * `SalesInvoiceLinesGrid` (dueña de la cabecera) — es SOLO la fila, alineada a esa cabecera por
 * compartir el mismo `--sfl-cols` (ver sales-product-card.css). Componente local del módulo
 * Sales — no sube a Design System global por la misma razón que el buscador: depende de reglas y
 * datos propios de Ventas (stock, pricing, presentaciones), no de un patrón genérico reutilizable
 * todavía.
 *
 * Solo presentación: no recalcula precio/descuento/IVA/stock — todos los valores mostrados ya
 * vienen resueltos (línea del formulario + snapshot de pricing capturado al agregar el ítem, o
 * backendLine cuando la factura ya fue guardada). Los inputs editables (cantidad, descuento %,
 * precio facturado) siguen delegando el cambio real a `onUpdate`, igual que antes de esta
 * extracción — ningún cálculo se movió al frontend.
 */
export function SalesInvoiceLineGridRow({
  line,
  issues = [],
  backendLine,
  disabled,
  readOnly,
  vatLabel,
  calculatedLine,
  stockShortage,
  warehouses,
  selectedWarehouseId,
  onUpdate,
  onUpdateWarehouse,
  onUpdatePresentation,
  onRemove,
  index,
}: SalesInvoiceLineGridRowProps) {
  const { t } = useOptionalI18n();
  const dc = getPrecisionPolicy();
  // Solo presentación del "Manual X%" (texto compuesto): semántica declarada, mismo resolver/motor.
  const percentageDecimals = usePrecisionDecimals("percentage");
  // The DTO has no net unit-price snapshot. Hydration preserves these two
  // commercial inputs; never derive the unit price from the cent-rounded base.
  const invoicedUnitPrice = calcInvoicedUnitPrice(
    line.unitPrice,
    line.discountPct ?? 0,
    dc.salesUnitPriceDecimals,
  );
  // ADR-053 — importes oficiales, nunca provisionales (ver lineDisplayAmounts).
  const { total, baseAmount, vatAmount } = lineDisplayAmounts(readOnly, backendLine, calculatedLine);
  const ivaTotalsLabel = parenthesizeRateLabel(vatLabel);

  const sku = line._sku ?? backendLine?.snapshotSku ?? "";
  const name = line._name ?? backendLine?.snapshotItemName ?? line.description;
  // line._cost ya no se muestra en el modo de venta POS por defecto (FIX06) — el dato sigue
  // existiendo en el modelo, solo se dejó de renderizar en esta tarjeta.
  const pvp = line._pvp;
  // SALES-HISTORICAL-PRICING-SNAPSHOT-01: en readOnly (factura ya guardada) los valores "en vivo"
  // de captura (_basePrice/_priceListName/_discountDescription/_stockWarehouse) nunca están
  // poblados — loadForEdit los deja vacíos a propósito (ver useSalesPage.ts) para no mezclar
  // precio/stock en vivo con el snapshot histórico persistido. En readOnly se usan exclusivamente
  // los campos *AtSale; en captura (nueva venta) se sigue igual que antes.
  // SALES-PRICE-LIST-DISCOUNT-VISIBILITY-01: "Precio lista" es el precio base del ítem
  // (_basePrice, antes de que la lista de precios default aplique cualquier regla) — nunca el
  // ya-descontado `pvp`, que es el que efectivamente terminó en `unitPrice`. Fallback a `pvp`
  // solo para líneas recargadas de un borrador viejo sin el snapshot nuevo.
  const listPrice = readOnly ? line._listPriceAtSale : (line._basePrice ?? pvp ?? line._listPriceAtSale);
  const priceListName = readOnly
    ? line._priceListNameAtSale
    : line._priceListName;
  // SALES-PRICING-UX-TRACEABILITY-07C: texto secundario de lista efectiva o "PVP" — decidido solo
  // con metadata/snapshots ya existentes (nunca recalcula ni infiere en documentos legacy).
  const priceListLabel = resolveLinePriceListLabel(line, readOnly);
  const discountDescription = readOnly
    ? (line._discountDescriptionAtSale ?? null)
    : line._isManualPrice
      ? null
      : (line._discountDescription ?? null);
  const isManualPrice = !readOnly && line._isManualPrice === true;
  // SALES-DISCOUNT-SOURCE-DISTINCTION-01: en readOnly, DiscountPct (col. Descuento) es
  // EXCLUSIVAMENTE descuento manual de línea (confirmado en backend, SalesDraftUseCases.cs —
  // nunca se mezcla con el descuento de una PricingRule). discountDescriptionAtSale/
  // discountSourceAtSale documentan el descuento de regla cuando aplica. Ambos NO deben mostrarse
  // como si fueran el mismo concepto (p. ej. "Dto.% 0.00" junto a "-5%" de regla).
  const discountSourceAtSale = readOnly
    ? (line._discountSourceAtSale ?? null)
    : null;
  const manualDiscountPct = readOnly ? (line.discountPct ?? 0) : 0;
  const hasManualDiscount = readOnly && manualDiscountPct > 0;
  const hasRuleDiscount =
    readOnly && discountSourceAtSale === "PricingRule" && !!discountDescription;
  // Caso "ambos": hubo descuento manual de línea Y el precio base/lista salió de una regla del
  // Pricing Engine v2 (pricingSourceAtSale != "BaseSalePrice"). El backend hoy solo documenta el
  // texto humano de la regla (discountDescription) cuando NO hay descuento manual (discountSource
  // prioriza "Manual" — ver comentario en SalesDraftUseCases.cs), así que aquí solo se referencia
  // la lista de precios (dato real ya disponible), sin fabricar un porcentaje que el backend no
  // entregó.
  const hasRuleOnListPrice =
    readOnly &&
    !hasRuleDiscount &&
    line._pricingSourceAtSale != null &&
    !PRICING_SOURCES_WITHOUT_RULE.has(line._pricingSourceAtSale);
  const stockQty = readOnly ? undefined : line._stockQty;
  const stockWarehouse = readOnly
    ? (line._warehouseNameAtSale ?? undefined)
    : line._stockWarehouse;
  const unitCostAtSale = readOnly ? line._unitCostAtSale : undefined;
  // ADR-053 §21 — cantidad base de la línea: la calculada por el servidor (o la persistida).
  const quantityInBaseUom = lineBaseQuantity(
    line,
    calculatedLine?.quantityInBaseUom ?? (readOnly ? backendLine?.quantityInBaseUom : null),
  );
  // Aviso preventivo (UX): faltante acumulado ya calculado; el backend bloquea la emisión.
  const exceedsStock = !!stockShortage;
  const stockShortageLabel =
    (stockShortage?.lineCount ?? 0) > 1 ? "Acumulado excede stock" : "Cantidad excede stock";
  // SALES-PRESENTATIONS-03: selector solo visible cuando el ítem tiene más de una presentación
  // (unidad base + al menos una caja/pack) — con una sola (o ninguna) presentación, no se
  // muestra selector: el producto se vende en unidad base sin ruido visual, igual que hoy.
  const packagingOptions = line._packagingLevels ?? [];
  const hasPresentations =
    packagingOptions.length > 1 && !!onUpdatePresentation;
  const selectedPresentation = packagingOptions.find(
    (p) => p.id === line.packagingLevelId,
  );
  const presentationTag = selectedPresentation
    ? `${selectedPresentation.name} x ${selectedPresentation.baseQuantity} ${line.baseUomCode ?? ""}`.trim()
    : null;
  const equivalence = presentationEquivalence(line, quantityInBaseUom);

  // SALES-ITEM-SEARCH-RESULT-PRICE-HIERARCHY-01 / SALES-INVOICE-LINES-GRID-UX-01: mismo criterio
  // que el buscador — el texto completo de la regla ("Descuento 5% (regla general)") solo va en
  // el title de la columna Descuento; en pantalla se ve la insignia corta (discountBadgeText).
  const discountTitle = discountDescription
    ? priceListName
      ? `${discountDescription} — Lista: ${priceListName}`
      : discountDescription
    : undefined;

  const errorId = (column: SalesLineIssueColumn) => issues.some(issue => issue.column === column) ? `sales-line-${line._key}-${column}-error` : undefined;
  const renderIssues = (column: SalesLineIssueColumn) => {
    const messages = issues.filter(issue => issue.column === column);
    return messages.length > 0 ? <div className="sf-product__errors" id={errorId(column)}>
      {messages.map((issue, index) => <div key={`${issue.field}-${index}`}>
        <span className="sf-product__error-message"> {"\u26a0"} {issue.message}</span>
        {issue.detail && <span className="sf-product__error-detail">{issue.detail}</span>}
      </div>)}
    </div> : null;
  };

  return (
    // DS-LINE-CARD-UNIFY-01 / SALES-INVOICE-LINES-GRID-UX-01B: ZHLineCard ya no recibe `rail` —
    // el número de línea y el botón eliminar pasan a ser la primera columna real del grid interno
    // (.sf-product__line-cell), para que la fila comparta el mismo grid-template-columns que la
    // cabecera (.sfl-header, ver SalesInvoiceLinesGrid) columna por columna, incluida esa. Sigue
    // usando ZHLineCard solo por el marco visual externo (borde/sombra/radio ya definidos en
    // .sf-product-card.zh-line-card) — sin rail, ZHLineCard renderiza un único hijo (el body) que
    // ocupa todo el ancho, así que no cambia nada de ese marco.
    <ZHLineCard className={`sf-product-card${issues.length ? " sf-product-card--invalid" : ""}`}>
      <div className="sf-product" data-sales-line-key={line._key} tabIndex={-1} aria-invalid={issues.length > 0}>
        {/* Col 1: Línea — número + eliminar, compacto. Sin label: la cabecera ya dice "Línea". */}
        <div className="sf-product__line-cell">
          <span className="sf-product__rail-index">
            {String(index + 1).padStart(2, "0")}
          </span>
          {!readOnly && (
            // Basurero = eliminar el producto de la factura; una X se reserva para
            // cerrar/cancelar modales o paneles, nunca para esta acción destructiva.
            <ZHRowDeleteAction
              compact
              showText={false}
              title="Eliminar producto de la factura"
              label="Eliminar producto de la factura"
              onClick={() => onRemove(line._key)}
              disabled={disabled}
              className="sf-product__delete-btn"
            />
          )}
        </div>

        {/* Col 2: Producto — SKU como chip monoespaciado (mismo criterio visual que el buscador,
            .sf-result__sku) + nombre destacado; sin badge de IVA junto al nombre (pedido
            explícito del usuario, FIX06H): la tasa ya se ve en la columna de totales
            ("IVA (15%)"). */}
        <div className="sf-product__info">
          <div className="sf-product__title-row">
            {sku && (
              <span className="sf-product__code zh-code-value">{sku}</span>
            )}
          </div>
          <div className="sf-product__name zh-row-title" title={name} tabIndex={-1} aria-describedby={errorId("product")}>
            {name}
          </div>
          {presentationTag && (
            // Presentación vendida, junto al nombre — nunca reemplaza el nombre del producto
            // (regla 10: "nombre producto amplio", la presentación es secundaria).
            <div className="sf-product__presentation-tag">
              {presentationTag}
            </div>
          )}
          {renderIssues("product")}
        </div>

        {/* Col 3: Precio lista — solo el precio base y, si existe, el nombre de la lista debajo
            (secundario). Sin label propio (SALES-INVOICE-LINES-GRID-UX-01B: la cabecera "Precio
            lista" ya lo dice — repetirlo en cada fila era exactamente el label duplicado que
            pidió quitar). El detalle del descuento/regla ya no vive acá: es la columna Descuento
            la que lo muestra — costo nunca se muestra en el modo de venta POS. */}
        <div className="sf-product__pricelist">
          {listPrice != null ? (
            <div className="sf-product__pricelist-row">
              <ZHMoneyValue
                value={listPrice}
                precision="salesUnitPrice"
                emphasis="strong"
                className="sf-product__pricelist-value sf-product__pricelist-value--bold"
              />
              {priceListLabel.kind === "list" && (
                <span className="sf-product__pricelist-name">
                  {priceListLabel.name}
                </span>
              )}
              {priceListLabel.kind === "pvp" && (
                <span className="sf-product__pricelist-name">
                  {t("sales.pricing.pvp")}
                </span>
              )}
            </div>
          ) : readOnly ? (
            // SALES-HISTORICAL-PRICING-SNAPSHOT-01: factura guardada sin snapshot de precio de
            // lista (anterior a esta fase, o línea sin ítem) — "No disponible" es explícito,
            // nunca el "—" ambiguo que sugería un dato omitido por error.
            <span className="sales-invoice-details-empty-value">
              No disponible
            </span>
          ) : (
            <span className="sales-invoice-details-empty-value">—</span>
          )}
        </div>

        {/* Manual discount input; pricing-rule context remains in the tooltip. */}
        <div className="sf-product__discount" title={discountTitle}>
          {readOnly ? (
            // SALES-DISCOUNT-SOURCE-DISTINCTION-01: "Manual" (DiscountPct) y "Regla" (Pricing
            // Engine v2) son conceptos distintos — nunca se combinan en un solo número. Cuando no
            // hay descuento manual, el "0.00%" no se muestra como dato principal (se oculta).
            <div className="sf-product__discount-readonly">
              {hasManualDiscount && (
                <span className="sf-product__discount-manual">
                  Manual{" "}
                  {formatDecimalDisplay(manualDiscountPct, percentageDecimals)}%
                </span>
              )}
              {hasRuleDiscount && (
                <span className="sf-product__discount-tag">
                  Regla {discountBadgeText(discountDescription!)}
                </span>
              )}
              {hasManualDiscount && hasRuleOnListPrice && (
                <span className="sf-product__discount-tag sf-product__discount-tag--muted">
                  + regla en precio lista
                  {priceListName ? ` (${priceListName})` : ""}
                </span>
              )}
              {!hasManualDiscount && !hasRuleDiscount && (
                <span className="sales-invoice-details-empty-value">
                  Sin descuento
                </span>
              )}
            </div>
          ) : (
            <>
              <ZhDecimalInput
                // Input no controlado (defaultValue) por diseño — se remonta cuando
                // line.discountPct cambia por una vía distinta a este mismo input (p. ej. al
                // recargar una línea), para que el DOM nunca quede desincronizado del valor real.
                // Sin key, React reutiliza el nodo y el usuario seguiría viendo el valor viejo
                // (mismo bug que quantity, ver abajo).
                key={line.discountPct ?? 0}
                className="sf-product__disc-input"
              aria-invalid={!!errorId("discount")}
              aria-describedby={errorId("discount")}
                aria-label="Descuento porcentual"
                density="compact"
                precision="percentage"
                positiveOnly
                defaultValue={line.discountPct ?? 0}
                // 04A1: commit de negocio solo tras edición real (no por foco/blur ni por escala oculta).
                onValueCommit={(value) =>
                  onUpdate(
                    line._key,
                    "discountPct",
                    Math.min(100, Math.max(0, Number(value) || 0)),
                  )
                }
                disabled={disabled}
              />
            </>
          )}
          {renderIssues("discount")}
        </div>

        {/* Net editing is converted to the persisted price/discount pair by updateLine. */}
        <div
          className="sf-product__price-block"
          title={isManualPrice ? "Precio manual" : undefined}
        >
          <ZHInputGroup className="sf-product__price-wrap" prefix="$">
            <ZhDecimalInput
              key={`${line.unitPrice}:${line.discountPct ?? 0}:${dc.salesUnitPriceDecimals}`}
              className="sf-product__price-input"
              aria-invalid={!!errorId("price")}
              aria-describedby={errorId("price")}
              aria-label="Precio facturado sin IVA"
              density="compact"
              precision="salesUnitPrice"
              positiveOnly
              defaultValue={invoicedUnitPrice}
              onBlur={(e) => {
                // 07C3: solo cuenta como edición si el valor tecleado difiere del que se MUESTRA
                // (redondeado a los decimales configurados). Un simple foco/blur no debe volver
                // "manual" ni redondear silenciosamente un precio resuelto por Pricing.
                const typed = Number(e.target.value) || 0;
                // Reset visual al neto mostrado — mismo motor único del DS (sin toFixed binario);
                // la escala es la de calcInvoicedUnitPrice (cálculo), no una lectura de display.
                e.currentTarget.value = formatDecimalDisplay(
                  invoicedUnitPrice,
                  dc.salesUnitPriceDecimals,
                );
                if (readOnly || disabled) return;
                if (typed === invoicedUnitPrice) return;
                onUpdate(line._key, "invoicedUnitPrice", typed);
              }}
              disabled={disabled}
            />
          </ZHInputGroup>
          {renderIssues("price")}
        </div>

        {/* Stock summary and warehouse stay on two lines in the normal POS row. */}
        <div className="sf-product__stock-box" role="group" aria-describedby={errorId("stock")}>
          <div className="sf-product__stock-data">
            <div className="sf-product__stock-summary">
              {readOnly ? (
                // SALES-HISTORICAL-PRICING-SNAPSHOT-01: una factura guardada nunca vuelve a
                // consultar stock en vivo — "Stock —" (dato ambiguo, parecía un valor omitido por
                // error) se reemplaza por un texto explícito de que esto es una consulta bajo
                // demanda (link "Ver stock global" más abajo), no un dato ya cargado en pantalla.
                <span className="sf-product__stock-qty sf-product__stock-qty--empty">
                  Stock actual no consultado
                </span>
              ) : (
                // INVENTORY-AVAILABILITY-SSOT-01: representación única de Inventario; el faltante
                // acumulado (ya calculado por el grupo producto/bodega) solo se pasa como aviso.
                <ZHStockAvailability
                  participatesInInventory={!!line._participatesInInventory}
                  available={stockQty}
                  uomLabel={line._baseUomAbbrev ?? line.baseUomCode}
                  lowStockThreshold={5}
                  alert={exceedsStock ? { label: stockShortageLabel, variant: "red" } : undefined}
                  classNames={STOCK_CLASSES}
                />
              )}
              {line._participatesInInventory && line.itemId && (
                // Reutiliza el Kardex ya existente (mismo destino que "Ver Movimiento de
                // Inventario" en el listado de facturas) — sin endpoint ni componente nuevo.
                // Nueva pestaña: no debe abandonar la venta en curso.
                <Link
                  to={`/inventory/kardex?productId=${line.itemId}`}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="zh-inline-action sf-product__stock-global-link"
                  title="Ver stock global"
                  aria-label="Ver stock global"
                >
                  <span className="material-symbols-outlined zh-icon-sm">
                    open_in_new
                  </span>
                </Link>
              )}
            </div>
            {renderIssues("stock")}
            {readOnly && unitCostAtSale != null && (
              // Referencia comercial capturada en Draft; no es el costo operativo definitivo.
              // Conserva el snapshot histórico y su ubicación (SALES-HISTORICAL-PRICING-SNAPSHOT-01).
              <div className="sf-product__stock-location">
                <ZHFieldLabel size="sm" className="sf-product__stock-label">
                  {t("sales.cost.referenceUnitCost")}
                </ZHFieldLabel>
                <ZHMoneyValue
                  value={unitCostAtSale}
                  precision="unitCost"
                  className="sf-product__stock-wh"
                />
              </div>
            )}
            {line._participatesInInventory && (
              <>
                <div className="sf-product__stock-location">
                  {readOnly ? (
                    <div className="sf-product__stock-wh">
                      {stockWarehouse ??
                        warehouses.find((w) => w.id === line.warehouseId)
                          ?.name ??
                        "No disponible"}
                    </div>
                  ) : (
                    <ZhWarehouseSelector
                      value={line.warehouseId ?? null}
                      onChange={(id, option) =>
                        onUpdateWarehouse(line._key, id, option)
                      }
                      itemId={line.itemId}
                      fallbackWarehouses={warehouses}
                      defaultWarehouseId={selectedWarehouseId}
                      disabled={disabled}
                      placeholder="Seleccione bodega"
                    />
                  )}
                </div>
              </>
            )}
          </div>
        </div>

        {/* Quantity keeps its existing commit and keyboard behavior. */}
        <div className="sf-product__qty">
          {hasPresentations && (
            // SALES-PRESENTATIONS-03: selector de presentación (unidad/caja/pack) — mismo patrón
            // inline con ZhSelect que Compras (PurchasesPage.tsx PurchaseLineCard), sin componente
            // nuevo. Solo visible cuando el ítem tiene más de una presentación configurada.
            <>
              <ZHFieldLabel size="sm" className="sf-product__qty-label">
                Presentación
              </ZHFieldLabel>
              <ZhSelect
                density="compact"
                className="sf-product__presentation-select"
                value={line.packagingLevelId ?? ""}
                onChange={(e) =>
                  onUpdatePresentation?.(line._key, e.target.value)
                }
                disabled={disabled}
              >
                {packagingOptions
                  .filter((p) => p.isBaseUnit)
                  .map((p) => (
                    <option key={p.id} value="">
                      {p.name}
                    </option>
                  ))}
                {packagingOptions
                  .filter((p) => !p.isBaseUnit)
                  .map((p) => (
                    <option key={p.id} value={p.id}>
                      {p.name} x {p.baseQuantity} {line.baseUomCode}
                    </option>
                  ))}
              </ZhSelect>
            </>
          )}

          <ZhDecimalInput
            // key={line.quantity}: fuerza el remontaje del input cuando la cantidad cambia desde
            // afuera de este blur (reescaneo del mismo producto en useSalesPage.addLineWithItem,
            // que incrementa line.quantity directamente). Sin esto, el input no controlado
            // (defaultValue) conserva el valor mostrado en el primer render — el subtotal (que sí
            // lee line.quantity en vivo) queda desincronizado de la cantidad visible.
            key={line.quantity}
            className="sf-product__qty-input"
              aria-invalid={!!errorId("quantity")}
              aria-describedby={errorId("quantity")}
            aria-label="Cantidad"
            precision="quantity"
            positiveOnly
            defaultValue={line.quantity}
            // 04A1: commit de negocio solo tras edición real (no por foco/blur ni por escala oculta).
            onValueCommit={(value) =>
              onUpdate(line._key, "quantity", Number(value) || 1)
            }
            disabled={disabled}
          />
          {equivalence && (
            <div className="sf-product__presentation-equivalence">
              Equivale a{" "}
              <ZHNumberValue precision="baseQuantity" value={equivalence.quantityInBaseUom} align="start" />{" "}
              {equivalence.baseUomCode}
            </div>
          )}
          {renderIssues("quantity")}
        </div>

        {/* Col 8: Total línea — el dato más fuerte del bloque es el Total línea */}
        <div className="sf-product__subtotal">
          <details className="sf-product__tax-details">
            <summary aria-label="Total con impuestos; ver base tributaria" title="Ver base sin IVA">
              <ZHMoneyValue
                precision="exactAmount"
                value={total}
                emphasis="total"
                className="sf-product__total-amount"
              />
            </summary>
            <div className="sf-product__tax-base">
              Base sin IVA{" "}
              <ZHMoneyValue
                precision="exactAmount"
                value={baseAmount}
                className="sf-product__subtotal-value"
              />
            </div>
          </details>
          <div className="sf-product__subtotal-row">
            <span className="sf-product__vat-label">{ivaTotalsLabel}</span>
            <ZHMoneyValue
              precision="exactAmount"
              value={vatAmount}
              className="sf-product__subtotal-value"
            />
          </div>
          {renderIssues("total")}
        </div>
      </div>
    </ZHLineCard>
  );
}
