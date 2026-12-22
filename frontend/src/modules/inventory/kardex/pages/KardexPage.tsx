import { useEffect, useRef } from "react";
import { useSearchParams } from "react-router-dom";
import { usePermissionsUi } from "../../../../access/usePermissionsUi";
import {
  Badge,
  NoAccessPage,
  type BadgeVariant,
} from "../../../../components/PageShell";
import { ErpPageTemplate } from "../../../../templates/ErpPageTemplate";
import { useI18n } from "../../../../i18n/i18n";
import { ReportKpiCard } from "../../../../components/ReportPageTemplate";
import { ZHBtn, ZHField } from "../../../../components/zh/ZHForm";
import { ZHIconButton } from "../../../../components/zh/ZHIconButton";
import { ZHPickerResultItem } from "../../../../components/zh/ZHPickerResultItem";
import { ZHDataTable, type ZHDataTableColumn } from "../../../../components/zh/ZHDataTable";
import { formatDate } from "../../../../lib/formatters/dateFormatters";
import { absDecimal, compareDecimal, formatMoneyWithSymbol } from "../../../../lib/sanitizers";
import { usePrecisionDecimals, usePrecisionFormatter } from "../../../../hooks/usePrecisionPolicy";
import { ZHNumberValue } from "../../../../components/zh/ZHNumberValue";
import { useInventoryInvestigationPage } from "../hooks/useInventoryInvestigationPage";
import type { InitialDocument } from "../hooks/useInventoryInvestigationPage";
import type { StockMovementDto } from "../../stock/api/stockService";
import { KardexMovementDetailModal } from "../components/KardexMovementDetailModal";
import "../../../../styles/shared/items-catalog.css";
import "../../../../styles/shared/erp-form-core.css";
import "./KardexPage.css";
import { ZhDateInput, ZhSelect, ZhTextInput } from "../../../../components/zh/inputs";
import { HELP_KEYS } from "../../../../help";

const MOVEMENT_TYPE_LABELS: Record<string, string> = {
  PurchaseEntry: "Entrada por Compra",
  SaleExit: "Salida por Venta",
  PositiveAdjust: "Ajuste Positivo",
  NegativeAdjust: "Ajuste Negativo",
  TransferEntry: "Entrada por Transferencia",
  TransferExit: "Salida por Transferencia",
  PurchaseReturn: "Devolución a Proveedor",
  // PURCHASE-CANCEL-KARDEX-MOVEMENT-IDENTIFIER-01 — StockMovementType propio
  // (CancelPurchaseHandler), nunca PurchaseReturn: la reversa de stock de una factura de compra
  // anulada no es una devolución real a proveedor.
  PurchaseCancelled: "Anulación de Compra",
  SaleReturn: "Devolución de Cliente",
  SupplierCreditNote: "Nota de Crédito Proveedor",
  SupplierDebitNote: "Nota de Débito Proveedor",
  // IL-4B — saldo de apertura de la Carga Inicial (StockMovementType propio, fecha = corte).
  InitialBalance: "Saldo Inicial",
};

function movementBadgeVariant(typeName: string): BadgeVariant {
  if (
    typeName.includes("Entry") ||
    typeName === "PositiveAdjust" ||
    typeName === "InitialBalance" ||
    typeName === "SaleReturn"
  )
    return "success";
  if (
    typeName.includes("Exit") ||
    typeName === "NegativeAdjust" ||
    typeName === "PurchaseReturn" ||
    typeName === "PurchaseCancelled"
  )
    return "error";
  return "info";
}

export function KardexPage() {
  const { t } = useI18n();
  const { canShow } = usePermissionsUi();
  const canView = canShow("inventory.stock.view");
  const [searchParams, setSearchParams] = useSearchParams();
  const initialProductId = searchParams.get("productId") ?? undefined;
  const docId = searchParams.get("docId");
  const docTypeParam = searchParams.get("docType");
  const initialDocument: InitialDocument | undefined =
    docId &&
    (docTypeParam === "PurchaseInvoice" || docTypeParam === "SalesInvoice")
      ? { id: docId, docType: docTypeParam }
      : undefined;
  const initialFiltersRef = useRef({
    warehouseId: searchParams.get("warehouseId") ?? undefined,
    dateFrom: searchParams.get("dateFrom") ?? undefined,
    dateTo: searchParams.get("dateTo") ?? undefined,
    movementTypeFilter: searchParams.get("movementType") ?? undefined,
  });

  const ctx = useInventoryInvestigationPage(
    initialProductId,
    initialDocument,
    initialFiltersRef.current,
  );

  useEffect(() => {
    void ctx.loadWarehouses();
  }, []); // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => {
    if (initialProductId) void ctx.runSearch();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [initialProductId]);
  useEffect(() => {
    if (ctx.selectedDoc) void ctx.runSearch();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [ctx.selectedDoc?.id]);

  // Mantiene la URL sincronizada con los filtros activos para que "volver" desde el
  // documento origen (o el expediente) restaure exactamente el mismo reporte filtrado.
  useEffect(() => {
    if (ctx.searchMode !== "product" || !ctx.selectedProductId) return;
    const next = new URLSearchParams();
    next.set("productId", ctx.selectedProductId);
    if (ctx.selectedWarehouseId)
      next.set("warehouseId", ctx.selectedWarehouseId);
    if (ctx.dateFrom) next.set("dateFrom", ctx.dateFrom);
    if (ctx.dateTo) next.set("dateTo", ctx.dateTo);
    if (ctx.movementTypeFilter)
      next.set("movementType", ctx.movementTypeFilter);
    setSearchParams(next, { replace: true });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [
    ctx.searchMode,
    ctx.selectedProductId,
    ctx.selectedWarehouseId,
    ctx.dateFrom,
    ctx.dateTo,
    ctx.movementTypeFilter,
  ]);

  // 04E: presentación con semántica declarada (hooks antes de cualquier return temprano).
  const baseQuantity = usePrecisionFormatter("baseQuantity");
  const unitCost = usePrecisionDecimals("unitCost");
  const averageCost = usePrecisionDecimals("averageCost");
  const total = usePrecisionDecimals("money");
  if (!canView)
    return (
      <NoAccessPage
        title={t("kardex.title", "Kardex")}
      />
    );


  // ZH-LISTING-MAIN-ROW-NUMBER-FIX-07: showRowNumber activo — "Seq." (sequenceNumber) sigue
  // siendo la secuencia funcional del movimiento; "N°" es solo el índice visual de fila
  // (primera columna), ambos coexisten en el listado principal.
  const movementColumns: ZHDataTableColumn<StockMovementDto>[] = [
    { key: "seq", header: "Seq.", render: (m) => <span className="kdx-mono kdx-mono--strong">#{m.sequenceNumber}</span> },
    { key: "effectiveDate", header: "Fecha Efectiva", render: (m) => formatDate(m.effectiveDate) },
    {
      key: "type",
      header: "Tipo",
      render: (m) => (
        <Badge
          variant={movementBadgeVariant(m.movementTypeName)}
          label={MOVEMENT_TYPE_LABELS[m.movementTypeName] ?? m.movementTypeName}
        />
      ),
    },
    { key: "document", header: "Documento", render: (m) => <span className="kdx-secondary-text">{m.reference ?? "—"}</span> },
    {
      key: "entrada",
      header: "Entrada",
      align: "right",
      cellClassName: "zh-table-cell--num",
      render: (m) => (
        <span className="kdx-positive">
          {compareDecimal(m.quantity, 0) > 0 ? <ZHNumberValue precision="baseQuantity" value={m.quantity} /> : "—"}
        </span>
      ),
    },
    {
      key: "salida",
      header: "Salida",
      align: "right",
      cellClassName: "zh-table-cell--num",
      render: (m) => (
        <span className="kdx-negative">
          {compareDecimal(m.quantity, 0) < 0 ? (
            <ZHNumberValue precision="baseQuantity" value={absDecimal(m.quantity)} />
          ) : (
            "—"
          )}
        </span>
      ),
    },
    {
      key: "saldo",
      header: "Saldo",
      align: "right",
      cellClassName: "zh-table-cell--num",
      render: (m) => (
        <span className="kdx-value-strong">
          <ZHNumberValue precision="baseQuantity" value={m.resultQuantity} />
        </span>
      ),
    },
    {
      key: "unitCost",
      header: "Costo Unit.",
      align: "right",
      cellClassName: "zh-table-cell--num",
      render: (m) => (m.unitCost != null ? formatMoneyWithSymbol(m.unitCost, unitCost) : "—"),
    },
    {
      key: "avgCost",
      header: "Costo Promedio",
      align: "right",
      cellClassName: "zh-table-cell--num",
      render: (m) => formatMoneyWithSymbol(m.runningAverageCost, averageCost),
    },
    {
      key: "stockValue",
      header: "Valor Inventario",
      align: "right",
      cellClassName: "zh-table-cell--num",
      render: (m) => formatMoneyWithSymbol(m.runningStockValue, total),
    },
    { key: "user", header: "Usuario", render: (m) => <span className="kdx-small-text">{m.createdByName ?? "—"}</span> },
    {
      key: "actions",
      header: "Acciones",
      align: "center",
      render: (m) => (
        <ZHIconButton
          icon="folder_open"
          variant="ghost"
          title={`Ver expediente del movimiento #${m.sequenceNumber}`}
          ariaLabel={`Ver expediente del movimiento #${m.sequenceNumber}`}
          onClick={() => void ctx.openDetail(m.id)}
        />
      ),
    },
  ];

  return (
    <ErpPageTemplate helpKey={HELP_KEYS.INVENTORY_KARDEX_OVERVIEW}
      title={t("kardex.title", "Kardex")}
      subtitle={t(
        "kardex.subtitle",
        "Trazabilidad completa de movimientos de inventario — Compras, Ventas y ajustes en un solo lugar.",
      )}
    >
      <div className="prd-section">
        {/* ── Búsqueda rápida: modo explícito ─────────────────────────── */}
        <div className="pf-mini-card kdx-filter-card">
          <div className="kdx-tabs-actions">
            <button
              type="button"
              className={`prd-tab-btn ${ctx.searchMode === "product" ? "prd-tab-btn--active" : ""}`}
              onClick={() => ctx.setSearchMode("product")}
            >
              <span
                className="material-symbols-outlined zh-icon-md"
              >
                inventory_2
              </span>
              Buscar por Producto
            </button>
            <button
              type="button"
              className={`prd-tab-btn ${ctx.searchMode === "document" ? "prd-tab-btn--active" : ""}`}
              onClick={() => ctx.setSearchMode("document")}
            >
              <span
                className="material-symbols-outlined zh-icon-md"
              >
                description
              </span>
              Buscar por Documento
            </button>
          </div>

          {ctx.searchMode === "product" ? (
            <div
              className="kdx-filter-row"
            >
              <ZHField
                density="compact"
                label="Producto"
                className="kdx-field-product"
              >
                <ZhTextInput
                  type="text"
                  placeholder="Buscar por SKU o nombre..."
                  value={
                    ctx.selectedProduct
                      ? `${ctx.selectedProduct.sku} — ${ctx.selectedProduct.shortName}`
                      : ctx.productQuery
                  }
                  onChange={(e) => {
                    ctx.clearSelectedProduct();
                    void ctx.searchProducts(e.target.value);
                  }}
                />
                {ctx.productResults.length > 0 && (
                  <div className="zh-picker__dropdown">
                    {ctx.productResults.map((item) => (
                      <ZHPickerResultItem
                        key={item.id}
                        title={<span className="zh-picker__result-code">{item.sku}</span>}
                        subtitle={item.shortName}
                        onClick={() => ctx.selectProduct(item)}
                      />
                    ))}
                  </div>
                )}
              </ZHField>
              <ZHField
                density="compact"
                label="Bodega (opcional)"
                className="kdx-field-warehouse"
              >
                <ZhSelect
                  value={ctx.selectedWarehouseId}
                  onChange={(e) => ctx.setSelectedWarehouseId(e.target.value)}
                >
                  <option value="">— Todas las bodegas —</option>
                  {ctx.warehouses.map((w) => (
                    <option key={w.id} value={w.id}>
                      {w.code ? `${w.code} — ${w.name}` : w.name}
                    </option>
                  ))}
                </ZhSelect>
              </ZHField>
              <ZHField density="compact" label="Desde" className="kdx-field-date">
                <ZhDateInput
                  value={ctx.dateFrom}
                  onChange={(e) => ctx.setDateFrom(e.target.value)}
                />
              </ZHField>
              <ZHField density="compact" label="Hasta" className="kdx-field-date">
                <ZhDateInput
                  value={ctx.dateTo}
                  onChange={(e) => ctx.setDateTo(e.target.value)}
                />
              </ZHField>
              <ZHBtn
                type="button"
                variant="primary"
                onClick={() => void ctx.runSearch()}
                disabled={!ctx.selectedProductId}
              >
                <span className="material-symbols-outlined zh-icon-md">
                  search
                </span>
                Buscar
              </ZHBtn>
            </div>
          ) : (
            <div
              className="kdx-filter-row"
            >
              <ZHField
                density="compact"
                label="Tipo de documento"
                className="kdx-field-type"
              >
                <ZhSelect
                  value={ctx.docSubType}
                  onChange={(e) =>
                    ctx.setDocSubType(e.target.value as typeof ctx.docSubType)
                  }
                >
                  <option value="PurchaseInvoice">Factura de Compra</option>
                  <option value="SalesInvoice">Factura de Venta</option>
                </ZhSelect>
              </ZHField>
              <ZHField
                density="compact"
                label="Número de documento"
                className="kdx-field-document"
              >
                <ZhTextInput
                  type="text"
                  placeholder="Ej. 001-001-000000123"
                  value={
                    ctx.selectedDoc ? ctx.selectedDoc.label : ctx.docNumberQuery
                  }
                  onChange={(e) => {
                    ctx.clearSelectedDocument();
                    ctx.setDocNumberQuery(e.target.value);
                  }}
                  onKeyDown={(e) => {
                    if (e.key === "Enter") void ctx.searchDocuments();
                  }}
                />
                {ctx.docMatches.length > 0 && (
                  <div className="zh-picker__dropdown" role="group" aria-label="Documentos encontrados">
                    {ctx.docMatches.map((d) => (
                      <ZHPickerResultItem
                        key={d.id}
                        className="kdx-document-result"
                        title={<span className="kdx-document-result-heading">
                          <span className="zh-picker__result-code">{d.number}</span>
                          {d.status && <Badge variant="neutral" label={
                            ({ Confirmed: "Confirmada", Authorized: "Autorizada", Cancelled: "Anulada" } as Record<string, string>)[d.status] ?? d.status
                          } />}
                        </span>}
                        subtitle={<span>{d.partnerName ?? "—"} · {d.issueDate ? formatDate(d.issueDate) : "—"}</span>}
                        aria-label={d.label}
                        aria-selected={undefined}
                        onClick={() => ctx.selectDocument(d)}
                      />
                    ))}
                  </div>
                )}
              </ZHField>
              <ZHBtn
                type="button"
                variant="secondary"
                onClick={() => void ctx.searchDocuments()}
                disabled={ctx.docSearching || !ctx.docNumberQuery.trim()}
              >
                <span className="material-symbols-outlined zh-icon-md">
                  manage_search
                </span>
                {ctx.docSearching ? "Buscando..." : "Resolver documento"}
              </ZHBtn>
              <ZHBtn
                type="button"
                variant="primary"
                onClick={() => void ctx.runSearch()}
                disabled={!ctx.selectedDoc}
              >
                <span className="material-symbols-outlined zh-icon-md">
                  search
                </span>
                Ver movimientos
              </ZHBtn>
            </div>
          )}
        </div>

        {/* ── Resumen superior (solo modo Producto con resultados) ────── */}
        {ctx.searchMode === "product" && ctx.summary && (
          <div className="kdx-summary-row zh-text-align-right">
            <ReportKpiCard
              layout="horizontal"
              icon="inventory_2"
              label="Stock Actual"
              value={`${baseQuantity(ctx.summary.quantity)} und.`}
            />
            <ReportKpiCard
              layout="horizontal"
              icon="payments"
              label="Costo Promedio"
              value={formatMoneyWithSymbol(ctx.summary.averageCost, averageCost)}
            />
            <ReportKpiCard
              layout="horizontal"
              icon="account_balance_wallet"
              label="Valor de Inventario"
              value={formatMoneyWithSymbol(ctx.summary.totalStockValue, total)}
            />
            <ReportKpiCard
              layout="horizontal"
              icon="update"
              label="Último Movimiento"
              value={
                ctx.lastMovement
                  ? <span className="kdx-last-movement">{`${MOVEMENT_TYPE_LABELS[ctx.lastMovement.movementTypeName] ?? ctx.lastMovement.movementTypeName} — ${formatDate(ctx.lastMovement.effectiveDate)}`}</span>
                  : "—"
              }
            />
            <ReportKpiCard
              layout="horizontal"
              icon="format_list_numbered"
              label="Cantidad de Movimientos"
              value={`${ctx.movements.length}`}
            />
          </div>
        )}

        {/* ── Filtro de tipo de movimiento (client-side, sobre lo ya cargado) ── */}
        {ctx.movements.length > 0 && (
          <div className="kdx-toolbar">
            <ZhSelect
              value={ctx.movementTypeFilter}
              onChange={(e) => ctx.setMovementTypeFilter(e.target.value)}
            >
              <option value="">Todos los tipos de movimiento</option>
              {Object.entries(MOVEMENT_TYPE_LABELS).map(([key, label]) => (
                <option key={key} value={key}>
                  {label}
                </option>
              ))}
            </ZhSelect>
          </div>
        )}

        {/* ── Tabla principal ──────────────────────────────────────────── */}
        <ZHDataTable
          columns={movementColumns}
          rows={ctx.movements}
          rowKey={(m) => m.id}
          loading={ctx.movementsLoading}
          showRowNumber
          tableClassName="table--compact table--neutral"
          emptyMessage={
            ctx.searchMode === "product"
              ? "Busque un producto para ver su historial de Kardex."
              : "Resuelva un documento para ver los movimientos que generó."
          }
        />
      </div>

      <KardexMovementDetailModal
        open={ctx.detailOpen}
        loading={ctx.detailLoading}
        detail={ctx.detail}
        onClose={ctx.closeDetail}
        onNavigate={ctx.goToRelated}
        movementTypeLabels={MOVEMENT_TYPE_LABELS}
      />
    </ErpPageTemplate>
  );
}
