// @vitest-environment jsdom
import { describe, it, expect, vi, beforeEach } from "vitest";
import { renderHook, waitFor } from "@testing-library/react";

// SALES-RETURN-CUSTOMER-ADVANCE-01 (B04) — anticipos utilizables del cliente en Ventas.

const canShow = vi.fn((_: string) => true);
vi.mock("../../../access/usePermissionsUi", () => ({ usePermissionsUi: () => ({ canShow }) }));
const listUsable = vi.fn();
vi.mock("../../finance/facades/customerAdvanceLookupFacade", () => ({
  customerAdvanceLookupFacade: { listUsable: (id: string) => listUsable(id) },
}));

import { useCustomerUsableAdvances } from "./useCustomerUsableAdvances";

const advance = (id: string, customerId: string, usableAmount: number) => ({
  id,
  customerId,
  usableAmount,
});

beforeEach(() => {
  canShow.mockReset();
  canShow.mockReturnValue(true);
  listUsable.mockReset();
});

describe("useCustomerUsableAdvances", () => {
  it("consulta los anticipos del cliente y vuelve a consultar al cambiar de cliente", async () => {
    listUsable.mockImplementation(async (id: string) =>
      id === "c-1" ? [advance("a", "c-1", 50)] : [advance("b", "c-2", 20)],
    );
    const { result, rerender } = renderHook(({ customerId }) => useCustomerUsableAdvances(customerId, true), {
      initialProps: { customerId: "c-1" as string | null },
    });
    await waitFor(() => expect(result.current.usableById).toEqual({ a: 50 }));

    rerender({ customerId: "c-2" });
    await waitFor(() => expect(result.current.usableById).toEqual({ b: 20 }));
    expect(listUsable).toHaveBeenCalledWith("c-2");
  });

  it("sin cliente o en lectura no consulta", () => {
    renderHook(() => useCustomerUsableAdvances(null, true));
    renderHook(() => useCustomerUsableAdvances("c-1", false));
    expect(listUsable).not.toHaveBeenCalled();
  });

  it("sin finance.view no consulta e informa la causa", () => {
    canShow.mockReturnValue(false);
    const { result } = renderHook(() => useCustomerUsableAdvances("c-1", true));
    expect(result.current.forbidden).toBe(true);
    expect(result.current.usableById).toBeNull();
    expect(listUsable).not.toHaveBeenCalled();
  });

  it("un error de consulta deja los saldos sin validar y expone el mensaje", async () => {
    listUsable.mockRejectedValue(new Error("boom"));
    const { result } = renderHook(() => useCustomerUsableAdvances("c-1", true));
    await waitFor(() => expect(result.current.error).not.toBeNull());
    expect(result.current.usableById).toBeNull();
  });
});
