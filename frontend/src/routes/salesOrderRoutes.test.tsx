// @vitest-environment jsdom
/**
 * PEDIDOS-VENTA-V1 F1 (AT-NAV-01, AT-FUT-01) — rutas de Gestión de Ventas bajo AppLayout y
 * visibilidad decidida por el menú del servidor, sin conceder ni heredar Facturación.
 */
import { describe, expect, it } from "vitest";
import { isValidElement } from "react";
import { isRouteAllowed } from "../components/RouteAccessGuard";
import type { MainMenuGroup } from "../components/useAppLayoutNavigation";
import es from "../i18n/locales/es.json";
import en from "../i18n/locales/en.json";
import { PROTECTED_ROUTE_PATHS } from "./protectedRoutePaths";
import { salesOrderRoutes } from "./salesOrderRoutes";

const PATHS = [
  "/sales/orders",
  "/sales/orders/new",
  "/sales/orders/:id",
  "/sales/orders/:id/edit",
];
const URLS = [
  "/sales/orders",
  "/sales/orders/new",
  "/sales/orders/ord-1",
  "/sales/orders/ord-1/edit",
];

const menu = (...routes: string[]): MainMenuGroup[] => [
  {
    id: "sales",
    label: "Ventas",
    isActive: false,
    items: routes.map((to) => ({ id: to, to, label: to })),
  },
];

describe("rutas de Gestión de Ventas", () => {
  it("registra solo las pantallas del pedido en borrador y quedan protegidas", () => {
    expect(
      salesOrderRoutes.map((r) => (isValidElement<{ path: string }>(r) ? r.props.path : null)),
    ).toEqual(PATHS);
    expect(PROTECTED_ROUTE_PATHS).toEqual(expect.arrayContaining(PATHS));
  });

  it("no registra rutas de fases o documentos futuros", () => {
    const future = /\/sales\/(quotes|quotations)|\/sales\/orders\/.*(confirm|reserv|prepar|deliver|invoice)/;
    expect(PROTECTED_ROUTE_PATHS.filter((p) => future.test(p))).toEqual([]);
  });

  it("con el ítem de menú se abren lista, alta, detalle y edición", () => {
    for (const url of URLS) expect(isRouteAllowed(url, menu("/sales/orders"))).toBe(true);
  });

  it("tener Facturación no abre ninguna pantalla de pedidos", () => {
    const billing = menu("/sales", "/sales/returns");
    for (const url of URLS) expect(isRouteAllowed(url, billing)).toBe(false);
  });

  it("tener pedidos no abre Facturación ni Devoluciones", () => {
    const orders = menu("/sales/orders");
    expect(isRouteAllowed("/sales", orders)).toBe(false);
    expect(isRouteAllowed("/sales/returns", orders)).toBe(false);
  });

  it("el menú se llama Gestión de Ventas en ambos idiomas y Facturación no se renombra", () => {
    expect(es["app.nav.item.sales.orders"]).toBe("Gestión de Ventas");
    expect(en["app.nav.item.sales.orders"]).toBe("Sales Management");
    expect(es["app.nav.item.sales.invoices"]).toBe("Facturas y punto de venta");
  });
});
