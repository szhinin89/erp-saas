import "./preloadLocales";
import { useEffect } from "react";
import { createRoot, type Root } from "react-dom/client";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { I18nProvider } from "../../src/i18n/i18n";
import { setPrecisionPolicyForTests } from "../../src/lib/config/precisionPolicy.config";
import { TEST_PRECISION_POLICY } from "../../src/test/precisionPolicyFixture";
import { useSessionStore } from "../../src/store/sessionStore";
import { useAuthStore } from "../../src/store/authStore";
import "../../src/index.css";
import "../../src/components/AppLayout.css";
import { ZHToast } from "../../src/components/zh/ZHToast";
import { ZHGlobalDialogs } from "../../src/components/zh/ZHGlobalDialogs";
import { LayoutFrame } from "../../src/components/layout/LayoutFrame";
import { LabelsSettingsPage } from "../../src/modules/labels/pages/LabelsSettingsPage";
import { LabelPrintPage } from "../../src/modules/labels/pages/LabelPrintPage";
import { useOpenLabelPrint } from "../../src/modules/labels/facades/labelPrintNavigationFacade";

/**
 * Fixture visual de Etiquetas (LABELS-UX-01): monta las páginas REALES (administración y generación
 * operativa) con el CSS real dentro del `LayoutFrame` real. La API se simula con `page.route` desde el
 * spec; aquí solo se siembran sesión, permisos y precisión. `?screen=print` abre la generación desde
 * Ítems con la fachada oficial de navegación.
 */
setPrecisionPolicyForTests(TEST_PRECISION_POLICY);
useSessionStore.setState({ isLoaded: true, authorization: { roles: [], permissions: ["labels.manage", "labels.generate", "items.view", "pricing.view"] } as never });
useAuthStore.setState({ isAuthenticated: true, companySessionVersion: 1, user: { userId: "u1", tenantId: "t1", companyId: "c1" } as never });

const frame = (content: React.ReactNode) => <LayoutFrame topUtilities={<div className="app-tenantHeaderWrap"><div className="fx-header" /></div>}>{content}</LayoutFrame>;
function OpenFromItems() {
  const open = useOpenLabelPrint();
  useEffect(() => {
    open([{ itemId: "00000000-0000-4000-8000-000000000001" }, { itemId: "00000000-0000-4000-8000-000000000002", packagingLevelId: "00000000-0000-4000-8000-000000000040" }]);
  }, [open]);
  return null;
}
const print = new URLSearchParams(location.search).get("screen") === "print";
function Fixture() {
  return <I18nProvider>
    <MemoryRouter initialEntries={[print ? "/products/items" : "/settings/labels"]}>
      <Routes>
        <Route path="/settings/labels" element={frame(<LabelsSettingsPage />)} />
        <Route path="/products/items" element={<OpenFromItems />} />
        <Route path="/labels/print" element={frame(<LabelPrintPage />)} />
      </Routes>
    </MemoryRouter>
    <ZHGlobalDialogs />
    <ZHToast />
  </I18nProvider>;
}

const mount = document.getElementById("root")! as HTMLElement & { lblRoot?: Root };
mount.lblRoot ??= createRoot(mount);
mount.lblRoot.render(<Fixture />);
