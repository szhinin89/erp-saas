import "./preloadLocales";
import { createRoot } from "react-dom/client";
import { useState } from "react";
import { createMemoryRouter, Outlet, RouterProvider } from "react-router-dom";
import { I18nProvider } from "../../src/i18n/i18n";
import { LayoutFrame } from "../../src/components/layout/LayoutFrame";
import { ZHAppTenantHeader } from "../../src/components/zh/ZHAppTenantHeader";
import { ZHGlobalDialogs } from "../../src/components/zh/ZHGlobalDialogs";
import { ZHField } from "../../src/components/zh/ZHForm";
import { ZhTextInput } from "../../src/components/zh/inputs";
import { useUnsavedChangesGuard, useUnsavedChangesNavigationGuard } from "../../src/hooks/useUnsavedChangesGuard";
import { useSessionStore } from "../../src/store/sessionStore";
import { useAuthStore } from "../../src/store/authStore";
import { setPrecisionPolicyForTests } from "../../src/lib/config/precisionPolicy.config";
import { TEST_PRECISION_POLICY } from "../../src/test/precisionPolicyFixture";
import { ItemsPage } from "../../src/modules/items/pages/ItemsPage";
import { PurchasesPage } from "../../src/modules/purchases/pages/PurchasesPage";
import { SalesPage } from "../../src/modules/sales/pages/SalesPage";
import { MasterDataBusinessPartnerDetailPage } from "../../src/modules/masterData/pages/MasterDataBusinessPartnerDetailPage";
import "../../src/index.css";
import "../../src/components/AppLayout.css";

// Solo fixture local: páginas y shell reales, API interceptada por Playwright, sin escrituras.
setPrecisionPolicyForTests(TEST_PRECISION_POLICY);
useSessionStore.setState({ isLoaded: true, authorization: { permissions: ["*"] } as never });
useAuthStore.setState({ isAuthenticated: true, hasHydrated: true, user: {
  userId: "fixture", tenantId: "fixture", companyId: "fixture", role: "Admin", fullName: "Prueba visual", username: "fixture",
} as never });

const groups = [{ id: "inventory", label: "Inventario", icon: "inventory", isActive: true, items: [
  { id: "items", label: "Productos", to: "/items" },
  { id: "purchases", label: "Compras", to: "/purchases" },
  { id: "sales", label: "Ventas", to: "/sales" },
] }];

function Shell() {
  useUnsavedChangesNavigationGuard();
  return <LayoutFrame topUtilities={<div className="app-tenantHeaderWrap"><ZHAppTenantHeader navigation={{ mainMenuGroups: groups, sessionMenuResolved: true, isFavorite: () => true, toggleFavorite: () => {} }} /></div>}><Outlet /><ZHGlobalDialogs /></LayoutFrame>;
}

function GuardedForm() {
  const [value, setValue] = useState("");
  useUnsavedChangesGuard(Boolean(value));
  return <div className="shell-sticky-context pf-purchase-form"><h1>Formulario de prueba del guard oficial</h1>
    {Array.from({ length: 35 }, (_, i) => <ZHField key={i} label={`Campo ${i}`}><ZhTextInput aria-label={`Campo ${i}`} value={i === 0 ? value : undefined} onChange={i === 0 ? (e) => setValue(e.target.value) : undefined} /></ZHField>)}
    <div className="pf-footer">Fin del formulario</div>
  </div>;
}

const scenario = new URLSearchParams(location.search).get("scenario") ?? "guard";
const entry = scenario === "customer" ? "/customers/bp-1?tab=general" : scenario === "supplier" ? "/suppliers/bp-1?tab=general" : scenario === "items" ? "/items" : scenario === "purchases" ? "/purchases" : scenario === "sales" ? "/sales" : "/customers/fixture";
const router = createMemoryRouter([{ element: <Shell />, children: [
  { path: "/customers/fixture", element: <GuardedForm /> },
  { path: "/customers/:id", element: <MasterDataBusinessPartnerDetailPage context="customer" /> },
  { path: "/suppliers/:id", element: <MasterDataBusinessPartnerDetailPage context="supplier" /> },
  { path: "/items", element: <ItemsPage /> },
  { path: "/purchases", element: <PurchasesPage /> },
  { path: "/sales", element: <SalesPage /> },
  { path: "/dashboard", element: <h1>Inicio</h1> },
] }], { initialEntries: [entry] });
createRoot(document.getElementById("root")!).render(<I18nProvider><RouterProvider router={router} /></I18nProvider>);
