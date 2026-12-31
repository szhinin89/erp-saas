// @vitest-environment jsdom
import { act, cleanup, renderHook, waitFor } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { AuthResponse } from "../../../types/auth";
import { useAuthStore } from "../../../store/authStore";
import type { ItemTypeDto } from "../api/itemTypeService";
import { useItemUiStore } from "../store/itemUiStore";

const list = vi.hoisted(() => vi.fn());
vi.mock("../api/itemTypeService", () => ({ itemTypeService: { list } }));

import { invalidateItemTypeOptionsCache, useItemTypeOptions } from "./useItemTypeOptions";

const type = (id: string, sortOrder = 0): ItemTypeDto => ({ id, code: id, name: id, isActive: true, sortOrder });
const ids = (data: ItemTypeDto[] | null) => data?.map((t) => t.id) ?? null;

function deferred() {
  let resolve!: (v: ItemTypeDto[]) => void;
  let reject!: (e: Error) => void;
  const promise = new Promise<ItemTypeDto[]>((res, rej) => { resolve = res; reject = rej; });
  return { promise, resolve, reject };
}

function enterCompany(companyId: string) {
  useAuthStore.getState().login({ token: "t", companyId } as AuthResponse);
}

/** ITEM-CATALOG-COMPANY-SCOPE-01 — la caché de tipos pertenece a la sesión empresarial. */
describe("useItemTypeOptions", () => {
  beforeEach(() => {
    list.mockReset();
    invalidateItemTypeOptionsCache();
    useAuthStore.getState().logout();
    enterCompany("a");
  });
  afterEach(cleanup);

  it("deduplica las peticiones de la misma sesión y ordena por sortOrder", async () => {
    list.mockResolvedValue([type("a2", 2), type("a1", 1)]);
    const first = renderHook(() => useItemTypeOptions());
    const second = renderHook(() => useItemTypeOptions());
    await waitFor(() => expect(ids(first.result.current.data)).toEqual(["a1", "a2"]));
    await waitFor(() => expect(ids(second.result.current.data)).toEqual(["a1", "a2"]));
    expect(list).toHaveBeenCalledTimes(1);
  });

  it("al cambiar de empresa con caché cargada oculta los tipos anteriores y pide los nuevos", async () => {
    const b = deferred();
    list.mockResolvedValueOnce([type("a1")]).mockReturnValueOnce(b.promise);
    const { result } = renderHook(() => useItemTypeOptions());
    await waitFor(() => expect(ids(result.current.data)).toEqual(["a1"]));

    act(() => enterCompany("b"));
    expect(result.current.data).toBeNull();
    expect(result.current.loading).toBe(true);
    await act(async () => b.resolve([type("b1")]));
    await waitFor(() => expect(ids(result.current.data)).toEqual(["b1"]));
    expect(list).toHaveBeenCalledTimes(2);
  });

  it.each(["respuesta", "fallo"])("%s tardío de la empresa anterior no contamina la caché nueva", async (kind) => {
    const a = deferred();
    const b = deferred();
    list.mockReturnValueOnce(a.promise).mockReturnValueOnce(b.promise);
    const { result } = renderHook(() => useItemTypeOptions());
    await waitFor(() => expect(list).toHaveBeenCalledTimes(1));
    act(() => enterCompany("b"));
    await waitFor(() => expect(list).toHaveBeenCalledTimes(2));

    await act(async () => b.resolve([type("b1")]));
    await act(async () => (kind === "fallo" ? a.reject(new Error("tarde")) : a.resolve([type("a1")])));
    expect(ids(result.current.data)).toEqual(["b1"]);

    const late = renderHook(() => useItemTypeOptions());
    await waitFor(() => expect(ids(late.result.current.data)).toEqual(["b1"]));
    expect(list).toHaveBeenCalledTimes(2);
  });

  it("cerrar sesión y entrar en otra empresa con la misma versión no reutiliza la caché", async () => {
    list.mockResolvedValueOnce([type("a1")]).mockResolvedValueOnce([type("b1")]);
    const before = renderHook(() => useItemTypeOptions());
    await waitFor(() => expect(ids(before.result.current.data)).toEqual(["a1"]));
    before.unmount();
    const version = useAuthStore.getState().companySessionVersion;
    useAuthStore.getState().logout();
    enterCompany("b");
    expect(useAuthStore.getState().companySessionVersion).toBe(version);

    const after = renderHook(() => useItemTypeOptions());
    await waitFor(() => expect(ids(after.result.current.data)).toEqual(["b1"]));
  });

  it("invalidar tras modificar un tipo obliga a pedir de nuevo en la misma sesión", async () => {
    list.mockResolvedValueOnce([type("a1")]).mockResolvedValueOnce([type("a1"), type("a2", 1)]);
    const first = renderHook(() => useItemTypeOptions());
    await waitFor(() => expect(ids(first.result.current.data)).toEqual(["a1"]));
    invalidateItemTypeOptionsCache();
    act(() => first.result.current.refetch());
    await waitFor(() => expect(ids(first.result.current.data)).toEqual(["a1", "a2"]));
  });

  it("el filtro por tipo del listado no sobrevive al cambio de empresa", () => {
    useItemUiStore.getState().setFilterItemTypeId("a1");
    useAuthStore.getState().incrementCompanySession();
    expect(useItemUiStore.getState().filterItemTypeId).toBe("a1");
    enterCompany("b");
    expect(useItemUiStore.getState().filterItemTypeId).toBeUndefined();
  });
});
