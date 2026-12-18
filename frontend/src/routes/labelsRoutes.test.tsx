import { describe, expect, it } from "vitest";
import { PROTECTED_ROUTE_PATHS } from "./protectedRoutePaths";
import { isRouteAllowed } from "../components/RouteAccessGuard";
import type { MainMenuGroup } from "../components/useAppLayoutNavigation";

const menu = (to: string): MainMenuGroup[] => [{ id: "settings", label: "Configuración", isActive: false, items: [{ id: "labels", to, label: "Etiquetas" }] }];
describe("Labels protected navigation", () => {
  it("registers the routes in the protected shell", () => {
    expect(PROTECTED_ROUTE_PATHS).toContain("/settings/labels");
    expect(PROTECTED_ROUTE_PATHS).toContain("/labels/print");
  });
  it("requires the destination supplied by the official menu", () => {
    expect(isRouteAllowed("/settings/labels", menu("/settings/labels"))).toBe(true);
    expect(isRouteAllowed("/settings/labels", menu("/settings/company"))).toBe(false);
    expect(isRouteAllowed("/settings/labels", [])).toBe(false);
  });
  it("keeps operational printing independent from the administration entry", () => {
    expect(isRouteAllowed("/labels/print", menu("/labels/print"))).toBe(true);
    expect(isRouteAllowed("/labels/print", menu("/settings/labels"))).toBe(false);
    expect(isRouteAllowed("/settings/labels", menu("/labels/print"))).toBe(false);
  });
});
