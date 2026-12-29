import { useCallback, useEffect, useRef, useState } from "react";
import { useAuthStore } from "../../../store/authStore";
import {
  ReportPage,
  ReportKpiCard,
  ReportFiltersBar,
  ReportFilterField,
  ReportStatusBadge,
  type RptStatusTone,
} from "../../../components/ReportPageTemplate";
import { ZHDataTable, type ZHDataTableColumn } from "../../../components/zh/ZHDataTable";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { ZHNumberValue } from "../../../components/zh/ZHNumberValue";
import { ZHDataValue } from "../../../components/zh/ZHDataValue";
import { message } from "../../../lib/messages";
import { compareDecimal } from "../../../lib/sanitizers";
import { formatApiRequestError } from "../../lib/apiError";
import {
  stockLookupFacade,
  type StockReportRowDto,
  type StockReportStatus,
} from "../../inventory/facades/stockLookupFacade";
import {
  warehouseLookupFacade,
  type WarehouseDto,
} from "../../inventory/facades/warehouseLookupFacade";
import { ZHStockAvailability } from "../../inventory/facades/stockAvailabilityDisplayFacade";
import { ZhSelect, ZhTextInput } from "../../../components/zh/inputs";
import "./StockReportPage.css";

const STATUS_LABEL: Record<StockReportStatus, string> = {
  SinStock: "Sin stock",
  Bajo: "Bajo",
  Disponible: "Disponible",
};

const STATUS_TONE: Record<StockReportStatus, RptStatusTone> = {
  SinStock: "error",
  Bajo: "warning",
  Disponible: "success",
};

/** Disponible compacto: el estado físico tiene su propia columna, así que la insignia solo
 * distingue cero y negativo; la clasificación sigue siendo la de `ZHStockAvailability`. */
const AVAILABILITY_LABELS = { available: null, zero: "Sin disponibilidad", negative: "Negativa" };

type ReportFilters = { warehouseId: string; search: string };
const NO_FILTERS: ReportFilters = { warehouseId: "", search: "" };

/**
 * INVENTORY-AVAILABILITY-SSOT-06 — Existencias agrupa física, reserva y disponible en una sola
 * columna con divisiones internas alineadas a su cabecera (título neutro con separador inferior y
 * separadores verticales solo en los bordes exteriores del grupo): excepción a ZH-DS-TABLE-DENSITY-01 aprobada por el
 * propietario y acotada a este reporte (frontend.md, excepciones de ZH-DS-TABLE-DENSITY-01).
 */
function StockQuantitiesHeader() {
  return (
    <span className="rpt-stock-qty">
      <span className="rpt-stock-qty__title">Existencias</span>
      <span className="rpt-stock-qty__grid rpt-stock-qty__labels">
        <span>Física</span>
        <span>Reserva</span>
        <span>Disponible</span>
      </span>
    </span>
  );
}

function StockQuantitiesCell({ row }: Readonly<{ row: StockReportRowDto }>) {
  return (
    <span className="rpt-stock-qty__grid">
      <span data-stock-part="physical">
        <ZHNumberValue value={row.quantity} precision="baseQuantity" className="rpt-stock-qty__physical" />
      </span>
      <span data-stock-part="reserved">
        <ZHNumberValue
          value={row.reservedQuantity}
          precision="baseQuantity"
          className={
            compareDecimal(row.reservedQuantity, 0) > 0
              ? "rpt-stock-qty__reserved rpt-stock-qty__reserved--positive"
              : "rpt-stock-qty__reserved"
          }
        />
      </span>
      <span data-stock-part="available" className="rpt-stock-qty__available">
        <ZHStockAvailability
          participatesInInventory
          available={row.availableQuantity}
          labels={AVAILABILITY_LABELS}
          classNames={{ quantity: "rpt-stock-qty__available-value" }}
        />
      </span>
    </span>
  );
}

const STOCK_COLUMNS: ZHDataTableColumn<StockReportRowDto>[] = [
  {
    key: "product",
    header: "Producto / SKU",
    cellClassName: "rpt-stock-col-product",
    render: (row) => (
      <span className="rpt-stock-product">
        <ZHDataValue>{row.productName}</ZHDataValue>
        <ZHDataValue variant="muted">{row.sku}</ZHDataValue>
      </span>
    ),
  },
  { key: "warehouse", header: "Bodega", cellClassName: "rpt-stock-col-warehouse", render: (row) => row.warehouseName },
  {
    key: "stock",
    header: <StockQuantitiesHeader />,
    cellClassName: "rpt-stock-col-qty",
    render: (row) => <StockQuantitiesCell row={row} />,
  },
  {
    key: "avgCost",
    header: "Costo promedio",
    align: "right",
    cellClassName: "zh-table-cell--num rpt-stock-col-cost",
    render: (row) => <ZHNumberValue value={row.averageCost} precision="averageCost" />,
  },
  {
    key: "stockValue",
    header: "Valor inventario",
    align: "right",
    cellClassName: "zh-table-cell--num rpt-stock-col-value",
    render: (row) => <ZHNumberValue value={row.stockValue} precision="money" className="rpt-stock-value" />,
  },
  {
    key: "status",
    header: "Estado físico",
    cellClassName: "rpt-stock-col-status",
    render: (row) => <ReportStatusBadge label={STATUS_LABEL[row.status]} tone={STATUS_TONE[row.status]} />,
  },
];

export function StockReportPage() {
  const companySessionVersion = useAuthStore((s) => s.companySessionVersion);
  const [sessionVersion, setSessionVersion] = useState(companySessionVersion);
  const [warehouses, setWarehouses] = useState<WarehouseDto[]>([]);
  const [warehouseId, setWarehouseId] = useState("");
  const [search, setSearch] = useState("");
  const [rows, setRows] = useState<StockReportRowDto[]>([]);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  // Vigencia: solo la última solicitud emitida puede escribir datos, error y loading.
  const reportRequest = useRef(0);
  const warehouseRequest = useRef(0);

  // Cambio de empresa: nada de la empresa anterior (datos, KPI, error, filtros) sobrevive.
  if (sessionVersion !== companySessionVersion) {
    setSessionVersion(companySessionVersion);
    setWarehouses([]);
    setWarehouseId("");
    setSearch("");
    setRows([]);
    setError(null);
  }

  const fetchReport = useCallback(async (filters: ReportFilters) => {
    const token = ++reportRequest.current;
    setLoading(true);
    setError(null);
    try {
      const r = await stockLookupFacade.getReport(
        filters.warehouseId || undefined,
        filters.search || undefined,
      );
      if (token !== reportRequest.current) return;
      setRows(r);
    } catch (err: unknown) {
      if (token !== reportRequest.current) return;
      const msg = formatApiRequestError(err, {
        generic: "No se pudo cargar el reporte de stock.",
      });
      setRows([]);
      setError(msg);
      message.error(msg);
    } finally {
      if (token === reportRequest.current) setLoading(false);
    }
  }, []);

  useEffect(() => {
    const token = ++warehouseRequest.current;
    warehouseLookupFacade
      .list("active")
      .then((list) => {
        if (token === warehouseRequest.current) setWarehouses(list);
      })
      .catch(() => {
        // El selector de bodega degrada a "Todas" si el catálogo no carga; no bloquea el reporte.
      });
    const requests = warehouseRequest;
    return () => {
      requests.current += 1;
    };
  }, [companySessionVersion]);

  useEffect(() => {
    void fetchReport(NO_FILTERS);
    const requests = reportRequest;
    return () => {
      requests.current += 1;
    };
  }, [companySessionVersion, fetchReport]);

  // Valor de inventario: un único cálculo para el KPI y el total inferior. Las cantidades no se
  // suman: las unidades de medida de los productos son heterogéneas.
  const totalValue = rows.reduce((sum, r) => sum + r.stockValue, 0);
  const productCount = new Set(rows.map((r) => r.productId)).size;

  return (
    <div className="rpt-stock-page">
    <ReportPage
      key={`stock-report-${companySessionVersion}`}
      breadcrumb={["ERP", "REPORTES"]}
      title="Reporte de Stock"
      subtitle="Stock actual por bodega."
    >
      <div className="pg-kpis">
        <ReportKpiCard
          icon="inventory_2"
          tone="primary"
          label="Productos"
          value={String(productCount)}
        />
        <ReportKpiCard
          icon="warehouse"
          tone="secondary"
          label="Registros de stock"
          value={String(rows.length)}
        />
        <ReportKpiCard
          icon="payments"
          tone="tertiary"
          label="Valor de Inventario"
          value={<ZHNumberValue value={totalValue} precision="money" />}
        />
      </div>

      <ReportFiltersBar
        onClear={() => {
          setWarehouseId("");
          setSearch("");
          void fetchReport(NO_FILTERS);
        }}
        onApply={() => void fetchReport({ warehouseId, search })}
        clearLabel="Limpiar"
        applyLabel="Buscar"
      >
        <ReportFilterField label="Bodega" icon="warehouse">
          <ZhSelect
            className="zh-input"
            value={warehouseId}
            onChange={(e) => setWarehouseId(e.target.value)}
          >
            <option value="">Todas las bodegas</option>
            {warehouses.map((w) => (
              <option key={w.id} value={w.id}>
                {w.name}
              </option>
            ))}
          </ZhSelect>
        </ReportFilterField>
        <ReportFilterField label="Producto / SKU" icon="search">
          <ZhTextInput
            className="zh-input"
            placeholder="Buscar por producto o SKU…"
            value={search}
            onChange={(e) => setSearch(e.target.value)}
          />
        </ReportFilterField>
      </ReportFiltersBar>

      {error && <ZHPageNotice variant="error" message="Error" detail={error} />}

      <div className={`pg-section rpt-stock-results${!loading && rows.length === 0 ? " rpt-stock-results--empty" : ""}`}>
        <ZHDataTable
          columns={STOCK_COLUMNS}
          rows={rows}
          rowKey={(row) => `${row.productId}-${row.warehouseId}`}
          loading={loading}
          showRowNumber
          tableClassName="table--compact"
          emptyMessage="No hay stock registrado para los filtros seleccionados."
        />
        {!loading && rows.length > 0 && (
          <div className="pg-table-footer rpt-stock-footer">
            <span className="zh-datatable-total" data-testid="stock-report-count">
              {rows.length} {rows.length === 1 ? "registro" : "registros"}
            </span>
            <span className="rpt-stock-total" data-testid="stock-report-total">
              <span className="zh-datatable-total">Valor de inventario total</span>
              <ZHNumberValue value={totalValue} precision="money" emphasis="total" className="rpt-stock-total__value" />
            </span>
          </div>
        )}
      </div>
    </ReportPage>
    </div>
  );
}
