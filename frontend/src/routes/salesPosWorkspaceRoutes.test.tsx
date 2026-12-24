// @vitest-environment jsdom
/**
 * SALES-POS-WORKSPACE-01 — Punto de venta (/sales) y Facturas de venta (/sales/invoices) son
 * pantallas de menú distintas: cada una exige su propio ítem (mismo permiso y entitlement en el
 * servidor); la entrada /sales?invoiceId= sigue perteneciendo al Punto de venta.
 */
import { describe, expect, it } from "vitest";
import { isValidElement } from "react";
import { isRouteAllowed } from "../components/RouteAccessGuard";
import type { MainMenuGroup } from "../components/useAppLayoutNavigation";
import { es, en } from "../test/localeDictionaries";
import { catalogRoutes } from "./catalogRoutes";
import { PROTECTED_ROUTE_PATHS } from "./protectedRoutePaths";

const menu = (...routes: string[]): MainMenuGroup[] => [
  { id: "sales", label: "Ventas", isActive: false, items: routes.map((to) => ({ id: to, to, label: to })) },
];

describe("rutas del espacio de trabajo de Ventas", () => {
  it("registra /sales y /sales/invoices bajo las rutas protegidas", () => {
    const paths = catalogRoutes.map((r) => (isValidElement<{ path: string }>(r) ? r.props.path : null));
    expect(paths).toEqual(expect.arrayContaining(["/sales", "/sales/invoices"]));
    expect(PROTECTED_ROUTE_PATHS).toEqual(expect.arrayContaining(["/sales", "/sales/invoices"]));
  });

  it("cada pantalla exige su propio ítem de menú; ninguna concede la otra", () => {
    expect(isRouteAllowed("/sales/invoices", menu("/sales/invoices"))).toBe(true);
    expect(isRouteAllowed("/sales/invoices", menu("/sales"))).toBe(false);
    expect(isRouteAllowed("/sales", menu("/sales/invoices"))).toBe(false);
    expect(isRouteAllowed("/sales/invoices", menu("/sales/orders"))).toBe(false);
  });

  it("la reapertura /sales?invoiceId= sigue perteneciendo al Punto de venta", () => {
    expect(isRouteAllowed("/sales?invoiceId=inv-1", menu("/sales"))).toBe(true);
    expect(isRouteAllowed("/sales?invoiceId=inv-1", menu("/sales/invoices"))).toBe(false);
  });

  it("etiquetas del menú en ambos idiomas", () => {
    expect(es["app.nav.item.sales.pos"]).toBe("Punto de venta");
    expect(es["app.nav.item.sales.invoices"]).toBe("Facturas de venta");
    expect(en["app.nav.item.sales.pos"]).toBe("Point of Sale");
    expect(en["app.nav.item.sales.invoices"]).toBe("Sales Invoices");
  });
});
