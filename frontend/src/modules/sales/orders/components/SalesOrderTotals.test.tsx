// @vitest-environment jsdom
import { afterEach, describe, expect, it } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";
import { I18nProvider } from "../../../../i18n/i18n";
import { SalesOrderTotals } from "./SalesOrderTotals";

const tax = (taxCode: string, taxRateCode: string, rate: number, base: number, amount: number) => ({
  taxCode,
  taxRateCode,
  taxName: "catálogo",
  rate,
  taxableBase: base,
  taxAmount: amount,
});

const row = (label: string) => screen.getByText(label).closest("div")!.textContent;

describe("SalesOrderTotals", () => {
  afterEach(cleanup);

  it("presenta subtotal, descuento, base por tarifa, cada impuesto y el total recibido", () => {
    render(
      <I18nProvider>
        <SalesOrderTotals
          totals={{
            subtotal: 75,
            totalDiscount: 6,
            taxableBase: 69,
            totalTax: 19.99,
            totalAmount: 123.45,
            taxes: [
              tax("2", "0", 0, 5, 0),
              tax("2", "4", 15, 64, 10.8),
              tax("3", "3023", 150, 54, 8),
              tax("3", "3011", 0, 9, 1.18),
              tax("5", "5001", 0.02, 54, 0.01),
            ],
          }}
        />
      </I18nProvider>,
    );

    expect(row("Subtotal")).toContain("75.00");
    expect(row("Descuento")).toContain("6.00");
    expect(row("Base IVA 0%")).toContain("5.00");
    expect(row("Base IVA 15%")).toContain("64.00");
    expect(row("IVA 15%")).toContain("10.80");
    expect(row("ICE 150%")).toContain("8.00");
    expect(row("ICE (3011)")).toContain("1.18");
    expect(row("IRBPNR")).toContain("0.01");
    // El total es el del servidor: la pantalla no lo vuelve a sumar.
    expect(row("Total con impuestos (referencial)")).toContain("123.45");
    const labels = screen.getAllByRole("term").map((e) => e.textContent);
    expect(labels.indexOf("ICE 150%")).toBeLessThan(labels.indexOf("IVA 15%"));
  });
});
