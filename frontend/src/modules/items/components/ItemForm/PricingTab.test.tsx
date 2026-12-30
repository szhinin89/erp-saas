// @vitest-environment jsdom
import { afterEach, describe, expect, it, vi } from "vitest";
import {
  cleanup,
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from "@testing-library/react";
import { FormProvider, useForm } from "react-hook-form";
import { PricingTab } from "./PricingTab";
import type { CreateItemFormValues } from "../../schemas/createItemSchema";
import { setPrecisionPolicyForTests } from "../../../../lib/config/precisionPolicy.config";
import { TEST_PRECISION_POLICY } from "../../../../test/precisionPolicyFixture";

vi.mock("../../../pricing/facades/priceListLookupFacade", () => ({
  priceListLookupFacade: {
    list: vi.fn().mockResolvedValue([
      {
        id: "default",
        name: "Default",
        isDefault: true,
        currencyCode: "USD",
      },
    ]),
  },
}));

vi.mock(
  "../../../configuracion/empresa/facades/companyProfileLookupFacade",
  () => ({
    companyProfileLookupFacade: {
      getProfile: vi.fn().mockResolvedValue({ currencyCode: "USD" }),
    },
  }),
);

vi.mock("../../api/itemService", () => ({
  itemService: {
    getProfitability: vi.fn().mockResolvedValue({
      averageCost: 80,
      currencyCode: "USD",
    }),
    setPriceLists: vi.fn().mockResolvedValue([]),
    // ADR-053: transporte simulado de la cotización oficial del servidor (IVA, precio a 2 decimales).
    // ICE/IRBPNR: la empresa simulada es responsable solo del ICE 3031 y del IRBPNR 5001.
    quoteSalePrices: vi.fn(async (lines: { vatCode: string; iceCode: string | null; irbpnrCode: string | null;
      unitPrice: number | null; targetTotal: number | null }[]) =>
      lines.map((q) => {
        const rate = q.vatCode === "IVA15" ? 0.15 : 0;
        const cents = (v: number) => Math.round(v * 100) / 100;
        const unitPrice = q.unitPrice ?? cents(q.targetTotal! / (1 + rate));
        const vatAmount = cents(unitPrice * rate);
        const total = cents(cents(unitPrice) + vatAmount);
        return { unitPrice, taxableBase: cents(unitPrice), vatAmount, iceAmount: 0, irbpnrAmount: 0, totalTax: vatAmount, total,
          representable: q.targetTotal == null || total === q.targetTotal,
          appliedIceCode: q.iceCode === "3031" ? "3031" : null, appliedIrbpnrCode: q.irbpnrCode === "5001" ? "5001" : null };
      })),
  },
}));

afterEach(() => cleanup());

const t = (_key: string, fallback?: string) => fallback ?? _key;
const vatRateOptions = [
  { code: "IVA15", name: "IVA 15%", percentage: 15 },
  { code: "IVA0", name: "IVA 0%", percentage: 0 },
  { code: "EXENTO", name: "Exento de IVA", percentage: 0 },
];
const oldPvpLabel = ["Nuevo", "PVP"].join(" ");
const oldSimulateLabel = ["Sim", "ular"].join("");

function PricingHarness({
  baseSalePrice = 100,
  saleVatCode = "IVA15",
  itemId,
  rates = vatRateOptions,
}: {
  baseSalePrice?: number | null;
  saleVatCode?: string;
  itemId?: string;
  rates?: typeof vatRateOptions;
}) {
  const methods = useForm<CreateItemFormValues>({
    defaultValues: {
      baseSalePrice,
      taxConfig: {
        saleVatCode,
        purchaseVatCode: "",
        exciseTaxCode: "",
      },
      saleConfig: {
        isForSale: true,
        maxDiscountPercent: null,
        isAvailableOnWeb: false,
        isAvailableOnPOS: false,
        isAvailableOnMobile: false,
        isEcommerceActive: false,
      },
    } as CreateItemFormValues,
  });
  const watchedBasePrice = methods.watch("baseSalePrice");

  return (
    <FormProvider {...methods}>
      <select aria-label="External ICE" {...methods.register("taxConfig.exciseTaxCode")}>
        {["", "3031", "3999"].map((code) => <option key={code} value={code}>{code || "—"}</option>)}
      </select>
      <select aria-label="External IRBPNR" {...methods.register("taxConfig.irbpnrCode")}>
        {["", "5001", "5999"].map((code) => <option key={code} value={code}>{code || "—"}</option>)}
      </select>
      <select
        aria-label="External sale VAT"
        {...methods.register("taxConfig.saleVatCode")}
      >
        {rates.map((rate) => (
          <option key={rate.code} value={rate.code}>
            {rate.name}
          </option>
        ))}
      </select>
      <PricingTab
        t={t}
        disabled={false}
        itemId={itemId}
        vatRateOptions={rates}
      />
      <output data-testid="base-sale-price">{watchedBasePrice ?? ""}</output>
    </FormProvider>
  );
}

function getPricingSection() {
  return screen
    .getByText("Precio de venta, costo y rentabilidad")
    .closest(".zh-form-section") as HTMLElement;
}

function getPriceInput() {
  return screen.getByLabelText("Precio ingresado") as HTMLInputElement;
}

function getPriceModeButton(name: "Sin IVA" | "Con IVA") {
  const group = screen.getByRole("group", { name: "El precio ingresado es" });
  return within(group).getByRole("button", { name });
}

function getMetric(label: string) {
  return screen.getByText(label).closest(".items-metric-card") as HTMLElement;
}

function getMetricValue(label: string) {
  return getMetric(label).querySelector(".items-metric-card__value")
    ?.textContent;
}

function EditHydrationHarness() {
  const methods = useForm<CreateItemFormValues>({
    defaultValues: {
      baseSalePrice: null,
      taxConfig: { saleVatCode: "", purchaseVatCode: "", exciseTaxCode: "" },
      saleConfig: {
        isForSale: true,
        maxDiscountPercent: null,
        isAvailableOnWeb: false,
        isAvailableOnPOS: false,
        isAvailableOnMobile: false,
        isEcommerceActive: false,
      },
    } as unknown as CreateItemFormValues,
  });
  const watchedBasePrice = methods.watch("baseSalePrice");

  return (
    <FormProvider {...methods}>
      <button
        type="button"
        onClick={() =>
          methods.reset({
            baseSalePrice: 12.5,
            taxConfig: { saleVatCode: "IVA15", purchaseVatCode: "", exciseTaxCode: "" },
            saleConfig: {
              isForSale: true,
              maxDiscountPercent: null,
              isAvailableOnWeb: false,
              isAvailableOnPOS: false,
              isAvailableOnMobile: false,
              isEcommerceActive: false,
            },
          } as unknown as CreateItemFormValues)
        }
      >
        Cargar detalle
      </button>
      <PricingTab t={t} disabled={false} itemId="item-1" vatRateOptions={vatRateOptions} />
      <output data-testid="base-sale-price">{watchedBasePrice ?? ""}</output>
    </FormProvider>
  );
}

describe("PricingTab", () => {
  it("al reabrir un ítem (reset con precio e IVA) conserva el precio persistido", async () => {
    render(<EditHydrationHarness />);

    fireEvent.click(screen.getByRole("button", { name: "Cargar detalle" }));

    await waitFor(() => {
      const priceInput = screen.getByPlaceholderText("0.00") as HTMLInputElement;
      expect(Number(priceInput.value)).toBe(12.5);
      expect(screen.getByTestId("base-sale-price").textContent).toBe("12.5");
    });
  });

  it("cotiza con el ICE y el IRBPNR que se están editando, antes de guardar (ADR-053 §18)", async () => {
    const { itemService } = await import("../../api/itemService");
    const quote = vi.mocked(itemService.quoteSalePrices);
    render(<PricingHarness baseSalePrice={10} />);
    fireEvent.change(screen.getByLabelText("External ICE"), { target: { value: "3031" } });
    fireEvent.change(screen.getByLabelText("External IRBPNR"), { target: { value: "5001" } });

    await waitFor(() =>
      expect(quote).toHaveBeenLastCalledWith([
        { vatCode: "IVA15", iceCode: "3031", irbpnrCode: "5001", unitPrice: 10, targetTotal: null },
      ]),
    );
    expect(screen.queryByText(/no está registrada como responsable/)).toBeNull();
  });

  it("explica cuando un impuesto especial configurado no se aplica porque la empresa no es responsable", async () => {
    render(<PricingHarness baseSalePrice={10} />);
    fireEvent.change(screen.getByLabelText("External ICE"), { target: { value: "3999" } });
    fireEvent.change(screen.getByLabelText("External IRBPNR"), { target: { value: "5999" } });

    expect(await screen.findByText(/no está registrada como responsable de ICE \/ IRBPNR en ventas/)).toBeTruthy();
  });

  it("calcula IVA desde precio sin IVA sin persistir campos derivados", async () => {
    render(<PricingHarness baseSalePrice={100} />);

    await waitFor(() => {
      expect(getMetricValue("Tarifa IVA venta")).toContain("IVA 15%");
      expect(getMetricValue("Precio sin IVA que se guardará")).toContain(
        "100.00",
      );
      expect(getMetricValue("IVA calculado")).toContain("15.00");
      expect(getMetricValue("Precio final con IVA")).toContain("115.00");
    });
    expect(screen.getByTestId("base-sale-price").textContent).toBe("100");
  });

  it("mantiene 2.99 visible y calcula BaseSalePrice sin IVA con tarifa dinámica 15%", async () => {
    render(<PricingHarness baseSalePrice={null} />);

    const priceInput = getPriceInput();

    fireEvent.change(priceInput, { target: { value: "2.99" } });
    fireEvent.click(getPriceModeButton("Con IVA"));

    await waitFor(() => {
      expect(priceInput.value).toBe("2.99");
      expect(getMetricValue("Precio sin IVA que se guardará")).toContain(
        "2.60",
      );
      expect(getMetricValue("IVA calculado")).toContain("0.39");
      expect(screen.getByTestId("base-sale-price").textContent).toBe("2.6");
    });
  });

  it("precio final 2.80 no representable con precio a 2 decimales: lo informa y guarda el precio derivado", async () => {
    render(<PricingHarness baseSalePrice={null} />);

    fireEvent.click(getPriceModeButton("Con IVA"));
    fireEvent.change(getPriceInput(), { target: { value: "2.80" } });

    // Servidor (ADR-053): 2.80 / 1.15 → 2.43; IVA r2(0.3645) = 0.36; precio final oficial 2.79.
    await waitFor(() => {
      expect(getMetricValue("Precio sin IVA que se guardará")).toContain("2.43");
      expect(getMetricValue("Precio final con IVA")).toContain("2.79");
      expect(screen.getByText(/no se puede obtener exactamente/)).toBeTruthy();
      expect(screen.getByTestId("base-sale-price").textContent).toBe("2.43");
    });
  });

  it("mantiene 2.60 visible y calcula precio final con IVA con tarifa dinámica 15%", async () => {
    render(<PricingHarness baseSalePrice={null} />);

    const priceInput = getPriceInput();
    fireEvent.change(priceInput, { target: { value: "2.60" } });

    await waitFor(() => {
      expect(priceInput.value).toBe("2.60");
      expect(getMetricValue("Precio sin IVA que se guardará")).toContain(
        "2.60",
      );
      expect(getMetricValue("Precio final con IVA")).toContain("2.99");
      expect(screen.getByTestId("base-sale-price").textContent).toBe("2.6");
    });
  });

  it("cambiar entre Con IVA y Sin IVA no modifica el valor digitado", async () => {
    render(<PricingHarness baseSalePrice={null} />);

    const priceInput = getPriceInput();

    fireEvent.change(priceInput, { target: { value: "2.99" } });
    fireEvent.click(getPriceModeButton("Con IVA"));
    fireEvent.click(getPriceModeButton("Sin IVA"));

    await waitFor(() => {
      expect(priceInput.value).toBe("2.99");
    });
  });

  it("cambiar la tarifa IVA venta no modifica el valor digitado", async () => {
    render(<PricingHarness baseSalePrice={null} />);

    const priceInput = getPriceInput();
    fireEvent.change(priceInput, { target: { value: "2.99" } });
    fireEvent.click(getPriceModeButton("Con IVA"));
    fireEvent.change(screen.getByLabelText("External sale VAT"), {
      target: { value: "IVA0" },
    });

    await waitFor(() => {
      expect(priceInput.value).toBe("2.99");
      expect(getMetricValue("IVA calculado")).toContain("0.00");
      expect(screen.getByTestId("base-sale-price").textContent).toBe("2.99");
    });
  });

  it("con tarifa 0%, IVA calculado es 0 y precio sin IVA es el ingresado", async () => {
    render(<PricingHarness baseSalePrice={null} saleVatCode="IVA0" />);

    const priceInput = getPriceInput();
    fireEvent.change(priceInput, { target: { value: "2.99" } });
    fireEvent.click(getPriceModeButton("Con IVA"));

    await waitFor(() => {
      expect(priceInput.value).toBe("2.99");
      expect(getMetricValue("Precio sin IVA que se guardará")).toContain(
        "2.99",
      );
      expect(getMetricValue("IVA calculado")).toContain("0.00");
      expect(getMetricValue("Precio final con IVA")).toContain("2.99");
    });
  });

  it("con tarifa exenta rate 0, IVA calculado es 0 y precio final es el ingresado", async () => {
    render(<PricingHarness baseSalePrice={null} saleVatCode="EXENTO" />);

    const priceInput = getPriceInput();
    fireEvent.change(priceInput, { target: { value: "2.99" } });
    fireEvent.click(getPriceModeButton("Con IVA"));

    await waitFor(() => {
      expect(getMetricValue("Tarifa IVA venta")).toContain("Exento de IVA");
      expect(getMetricValue("IVA calculado")).toContain("0.00");
      expect(getMetricValue("Precio final con IVA")).toContain("2.99");
      expect(screen.getByTestId("base-sale-price").textContent).toBe("2.99");
    });
  });

  it("muestra alerta cuando el precio queda por debajo del costo", async () => {
    render(<PricingHarness baseSalePrice={50} itemId="item-1" />);

    await waitFor(() => {
      expect(
        screen.getByText(
          "El precio está por debajo del costo. Esta venta generaría pérdida.",
        ),
      ).toBeTruthy();
      expect(screen.getByText("Pérdida")).toBeTruthy();
    });
  });

  it("calcula utilidad, margen, markup y estado cuando hay costo", async () => {
    render(<PricingHarness baseSalePrice={100} itemId="item-1" />);

    await waitFor(() => {
      const profitMetric = screen
        .getByText("Utilidad estimada por unidad")
        .closest(".items-metric-card");
      const marginMetric = screen
        .getByText("Margen sobre venta")
        .closest(".items-metric-card");
      const markupMetric = screen
        .getByText("Markup sobre costo")
        .closest(".items-metric-card");
      const statusMetric = screen
        .getByText("Estado")
        .closest(".items-metric-card");

      expect(profitMetric?.textContent).toContain("20.00");
      expect(marginMetric?.textContent).toContain("20.00%");
      expect(markupMetric?.textContent).toContain("25.00%");
      expect(statusMetric?.textContent).toContain("Saludable");
    });
  });

  it("costo base actual y costo promedio usan averageCostDecimals (ERP-PRECISION-FRONTEND-06B)", async () => {
    setPrecisionPolicyForTests({
      ...TEST_PRECISION_POLICY,
      averageCostDecimals: 8,
      unitCostDecimals: 3,
      purchaseUnitPriceDecimals: 5,
    });
    render(<PricingHarness baseSalePrice={100} itemId="item-1" />);

    await waitFor(() => {
      expect(getMetricValue("Costo base actual")?.trim()).toBe("USD 80.00000000");
      expect(getMetricValue("Costo promedio")?.trim()).toBe("USD 80.00000000");
    });
  });

  it("muestra estado sin costo para ítems nuevos", () => {
    render(<PricingHarness baseSalePrice={100} />);

    expect(
      screen.getByText(
        "No hay costo disponible. El margen se calculará cuando exista una compra confirmada.",
      ),
    ).toBeTruthy();
    expect(screen.getByText("Sin costo disponible")).toBeTruthy();
  });

  it("mantiene una sola sección principal y un solo input editable de precio", () => {
    render(<PricingHarness baseSalePrice={100} />);

    expect(
      screen.getAllByText("Precio de venta, costo y rentabilidad"),
    ).toHaveLength(1);

    const pricingSection = getPricingSection();
    expect(pricingSection).toBeTruthy();

    const priceInputs = within(pricingSection as HTMLElement).getAllByLabelText(
      "Precio ingresado",
    );
    expect(priceInputs).toHaveLength(1);
    expect(
      (pricingSection as HTMLElement).querySelector(".items-metric-grid"),
    ).toBeTruthy();
  });

  it("destaca el precio final junto a los campos y muestra la tarifa como texto normal", () => {
    render(<PricingHarness baseSalePrice={100} />);
    expect(screen.getAllByText("Precio final con IVA")).toHaveLength(1);
    expect(getMetric("Precio final con IVA").classList.contains("items-metric-card--highlight")).toBe(true);
    expect(getMetric("Precio final con IVA").closest(".zh-grid")).toBe(getPriceInput().closest(".zh-grid"));
    expect(getMetric("Tarifa IVA venta").classList.contains("items-metric-card--text")).toBe(true);
  });

  it("no renderiza selector de IVA duplicado dentro del bloque de precio", () => {
    render(<PricingHarness baseSalePrice={100} />);

    const pricingSection = getPricingSection();

    expect(within(pricingSection).queryByLabelText("Tarifa IVA venta")).toBe(
      null,
    );
    expect(pricingSection.querySelectorAll("select")).toHaveLength(0);
  });

  it("renderiza métricas con label y value separados y sin texto montado", () => {
    render(<PricingHarness baseSalePrice={100} />);

    const vatMetric = getMetric("IVA calculado");
    const label = vatMetric.querySelector(".items-metric-card__label");
    const value = vatMetric.querySelector(".items-metric-card__value");

    expect(label).toBeTruthy();
    expect(value).toBeTruthy();
    expect(label).not.toBe(value);
    expect(vatMetric.textContent).not.toContain("IVA calculadoUSD");
  });

  it("no usa estilos inline en el bloque de precio", () => {
    render(<PricingHarness baseSalePrice={100} />);

    expect(getPricingSection().querySelectorAll("[style]")).toHaveLength(0);
  });

  it("no muestra el simulador viejo ni su botón de ejecución", () => {
    render(<PricingHarness baseSalePrice={100} itemId="item-1" />);

    expect(screen.queryByText(oldPvpLabel)).toBeNull();
    expect(screen.queryByRole("button", { name: oldSimulateLabel })).toBeNull();
    expect(screen.queryByText("Simulador de Precio")).toBeNull();
  });
});
