// @vitest-environment jsdom
import { afterEach, describe, expect, it, vi } from "vitest";
import { act, renderHook, waitFor } from "@testing-library/react";
import { useServerCalculation } from "./useServerCalculation";

afterEach(() => vi.useRealTimers());

function deferred<T>() {
  let resolve!: (value: T) => void;
  const promise = new Promise<T>((done) => {
    resolve = done;
  });
  return { promise, resolve };
}

describe("useServerCalculation (ADR-053)", () => {
  it("sin solicitud no llama al servidor", () => {
    const fetcher = vi.fn();
    const { result } = renderHook(() => useServerCalculation(null, fetcher, String, 0));
    expect(result.current.status).toBe("idle");
    expect(fetcher).not.toHaveBeenCalled();
  });

  it("agrupa la edición rápida en una sola solicitud y no repite la misma solicitud", async () => {
    vi.useFakeTimers();
    const fetcher = vi.fn(async (q: { price: number }) => q.price * 2);
    const { result, rerender } = renderHook(
      ({ price }) => useServerCalculation({ price }, fetcher, String, 300),
      { initialProps: { price: 1 } },
    );
    rerender({ price: 2 });
    rerender({ price: 3 });
    expect(result.current.status).toBe("calculating");
    await act(async () => {
      await vi.advanceTimersByTimeAsync(300);
    });
    expect(fetcher).toHaveBeenCalledTimes(1);
    expect(fetcher).toHaveBeenCalledWith({ price: 3 });
    expect(result.current).toMatchObject({ status: "ready", result: 6 });

    rerender({ price: 3 });
    await act(async () => {
      await vi.advanceTimersByTimeAsync(300);
    });
    expect(fetcher).toHaveBeenCalledTimes(1);
  });

  it("descarta una respuesta que llega tarde para una solicitud anterior", async () => {
    const first = deferred<string>();
    const second = deferred<string>();
    const fetcher = vi
      .fn<(q: { n: number }) => Promise<string>>()
      .mockReturnValueOnce(first.promise)
      .mockReturnValueOnce(second.promise);
    const { result, rerender } = renderHook(
      ({ n }) => useServerCalculation({ n }, fetcher, String, 0),
      { initialProps: { n: 1 } },
    );
    await waitFor(() => expect(fetcher).toHaveBeenCalledTimes(1));
    rerender({ n: 2 });
    await waitFor(() => expect(fetcher).toHaveBeenCalledTimes(2));

    await act(async () => {
      second.resolve("vigente");
    });
    await act(async () => {
      first.resolve("obsoleta");
    });

    expect(result.current).toMatchObject({ status: "ready", result: "vigente" });
  });

  it("al cambiar la solicitud nunca ofrece el resultado anterior como vigente", async () => {
    const fetcher = vi.fn(async (q: { n: number }) => q.n);
    const { result, rerender } = renderHook(
      ({ n }) => useServerCalculation({ n }, fetcher, String, 0),
      { initialProps: { n: 1 } },
    );
    await waitFor(() => expect(result.current.status).toBe("ready"));
    rerender({ n: 2 });
    expect(result.current.status).toBe("calculating");
    expect(result.current.result).toBeNull();
    await waitFor(() => expect(result.current).toMatchObject({ status: "ready", result: 2 }));
  });

  it("informa el error del servidor sin inventar un resultado", async () => {
    const fetcher = vi.fn(async () => {
      throw new Error("rechazado");
    });
    const { result } = renderHook(() =>
      useServerCalculation({ n: 1 }, fetcher, (e) => (e as Error).message, 0),
    );
    await waitFor(() => expect(result.current).toMatchObject({ status: "error", error: "rechazado" }));
    expect(result.current.result).toBeNull();
  });
});
