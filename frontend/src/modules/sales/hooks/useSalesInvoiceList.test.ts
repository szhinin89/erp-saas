// @vitest-environment jsdom
import { act, cleanup, renderHook, waitFor } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { salesService, type SalesListResponse } from "../api/salesService";
import { salesListRow } from "../test/salesInvoiceListTestUtils";
import { useSalesInvoiceList } from "./useSalesInvoiceList";

const page = (ids: string[], total = ids.length, pageNumber = 1): SalesListResponse => ({
  items: ids.map((id) => salesListRow({ id, invoiceNumber: id })),
  total,
  page: pageNumber,
  pageSize: 25,
});

function deferred<T>() {
  let resolve!: (value: T) => void;
  let reject!: (reason: unknown) => void;
  const promise = new Promise<T>((res, rej) => { resolve = res; reject = rej; });
  return { promise, resolve, reject };
}

describe("useSalesInvoiceList (SALES-POS-WORKSPACE-01)", () => {
  let list: ReturnType<typeof vi.spyOn>;
  beforeEach(() => {
    list = vi.spyOn(salesService, "list").mockResolvedValue(page(["A"]));
  });
  afterEach(() => {
    cleanup();
    vi.restoreAllMocks();
  });

  it("consulta la primera página al montar con total, página y tamaño reales", async () => {
    list.mockResolvedValue(page(["A", "B"], 60));
    const { result } = renderHook(() => useSalesInvoiceList());

    expect(result.current.loading).toBe(true);
    await waitFor(() => expect(result.current.loading).toBe(false));
    expect(list).toHaveBeenCalledWith(undefined, undefined, 1, 25);
    expect(result.current.items.map((i) => i.id)).toEqual(["A", "B"]);
    expect(result.current.total).toBe(60);
    expect(result.current.error).toBeNull();
  });

  it("paginación real: cambiar de página consulta esa página con los filtros vigentes", async () => {
    const { result } = renderHook(() => useSalesInvoiceList());
    await waitFor(() => expect(result.current.loading).toBe(false));
    act(() => result.current.setStatus("Authorized"));
    await waitFor(() => expect(result.current.loading).toBe(false));

    act(() => result.current.setPage(3));
    await waitFor(() => expect(list).toHaveBeenLastCalledWith(undefined, "Authorized", 3, 25));
    expect(result.current.page).toBe(3);
  });

  it("cambiar búsqueda o estado reinicia la página a 1", async () => {
    const { result } = renderHook(() => useSalesInvoiceList());
    await waitFor(() => expect(result.current.loading).toBe(false));
    act(() => result.current.setPage(4));
    await waitFor(() => expect(list).toHaveBeenLastCalledWith(undefined, undefined, 4, 25));

    act(() => result.current.setSearch("cliente"));
    expect(result.current.page).toBe(1);
    await waitFor(() => expect(list).toHaveBeenLastCalledWith("cliente", undefined, 1, 25));

    act(() => result.current.setPage(2));
    act(() => result.current.setStatus("Draft"));
    expect(result.current.page).toBe(1);
    await waitFor(() => expect(list).toHaveBeenLastCalledWith("cliente", "Draft", 1, 25));
  });

  it("descarta respuestas obsoletas: solo se aplica la consulta más reciente", async () => {
    const first = deferred<SalesListResponse>();
    const second = deferred<SalesListResponse>();
    list.mockReturnValueOnce(first.promise).mockReturnValueOnce(second.promise);
    const { result } = renderHook(() => useSalesInvoiceList());

    act(() => result.current.setSearch("nuevo"));
    await act(async () => { second.resolve(page(["NUEVA"])); });
    await act(async () => { first.resolve(page(["ANTERIOR"])); });

    expect(result.current.items.map((i) => i.id)).toEqual(["NUEVA"]);
    expect(result.current.loading).toBe(false);
  });

  it("un error obsoleto no reemplaza resultados vigentes", async () => {
    const first = deferred<SalesListResponse>();
    list.mockReturnValueOnce(first.promise).mockResolvedValueOnce(page(["VIGENTE"]));
    const { result } = renderHook(() => useSalesInvoiceList());

    act(() => result.current.setSearch("x"));
    await waitFor(() => expect(result.current.items.map((i) => i.id)).toEqual(["VIGENTE"]));
    await act(async () => { first.reject(new Error("timeout")); });

    expect(result.current.error).toBeNull();
    expect(result.current.items.map((i) => i.id)).toEqual(["VIGENTE"]);
  });

  it("un fallo se informa como error y nunca como listado vacío; Actualizar vuelve a consultar", async () => {
    list.mockRejectedValueOnce(new Error("500"));
    const { result } = renderHook(() => useSalesInvoiceList());
    await waitFor(() => expect(result.current.error).not.toBeNull());
    expect(result.current.items).toEqual([]);
    expect(result.current.loading).toBe(false);

    list.mockResolvedValueOnce(page(["A"]));
    act(() => result.current.refresh());
    await waitFor(() => expect(result.current.items).toHaveLength(1));
    expect(result.current.error).toBeNull();
    expect(list).toHaveBeenCalledTimes(2);
  });

  it("al desmontar descarta la respuesta pendiente", async () => {
    const pending = deferred<SalesListResponse>();
    list.mockReturnValueOnce(pending.promise);
    const { result, unmount } = renderHook(() => useSalesInvoiceList());
    const before = result.current;
    unmount();
    await act(async () => { pending.resolve(page(["TARDE"])); });
    expect(result.current).toBe(before);
    expect(result.current.items).toEqual([]);
  });
});
