import { vi } from "vitest";
import type { SalesListItemDto } from "../api/salesService";
import type { SalesInvoiceListState } from "../hooks/useSalesInvoiceList";

/** Fila del listado de facturas con valores neutros; cada prueba fija solo lo que verifica. */
export function salesListRow(overrides: Partial<SalesListItemDto> = {}): SalesListItemDto {
  return {
    id: "inv-1",
    invoiceNumber: "001-001-000000001",
    issueDate: "2026-07-01",
    customerId: "c1",
    customerName: "A",
    status: "Authorized",
    lineCount: 1,
    grandTotal: 10,
    createdAt: "",
    emissionType: "Electronic",
    electronicStatus: "None",
    ...overrides,
  };
}

/** Estado de `useSalesInvoiceList` ya resuelto (sin red) para pruebas de presentación. */
export function salesInvoiceListState(
  overrides: Partial<SalesInvoiceListState> = {},
): SalesInvoiceListState {
  return {
    items: [],
    total: overrides.items?.length ?? 0,
    page: 1,
    pageSize: 25,
    search: "",
    status: "",
    loading: false,
    error: null,
    setSearch: vi.fn(),
    setStatus: vi.fn(),
    setPage: vi.fn(),
    refresh: vi.fn(),
    ...overrides,
  };
}
