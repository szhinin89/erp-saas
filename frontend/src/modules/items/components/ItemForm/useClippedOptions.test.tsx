// @vitest-environment jsdom
import { afterEach, describe, expect, it, vi } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";
import { useClippedOptions } from "./useClippedOptions";

const LONG = "Una categoría con un nombre extenso";

function Harness({ value }: { value: string }) {
  const { ref, clipped } = useClippedOptions();
  return (
    <div ref={ref}>
      <select name="category" value={value} disabled onChange={() => undefined}>
        <option value="">— Seleccione una opción extensa —</option>
        <option value="long">{LONG}</option>
        <option value="short">Corta</option>
      </select>
      <output>{clipped.category ?? "visible"}</output>
    </div>
  );
}

function setWidth(width: number) {
  vi.spyOn(HTMLElement.prototype, "clientWidth", "get").mockReturnValue(width);
  // 10 px por carácter.
  vi.spyOn(HTMLCanvasElement.prototype, "getContext").mockReturnValue({
    measureText: (text: string) => ({ width: text.length * 10 }),
  } as never);
}
afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
});

describe("useClippedOptions", () => {
  it("expone el texto completo solo si no cabe en el espacio disponible", () => {
    setWidth(200);
    const { rerender } = render(<Harness value="long" />);
    expect(screen.getByRole("status").textContent).toBe(LONG);
    rerender(<Harness value="short" />);
    expect(screen.getByRole("status").textContent).toBe("visible");
    rerender(<Harness value="" />);
    expect(screen.getByRole("status").textContent).toBe("visible");
  });

  it("no repite el mismo texto cuando el control es suficientemente ancho", () => {
    setWidth(600);
    render(<Harness value="long" />);
    expect(screen.getByRole("status").textContent).toBe("visible");
  });
});
