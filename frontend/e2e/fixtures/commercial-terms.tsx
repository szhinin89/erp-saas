import "./preloadLocales";
import "../../src/index.css";
import { createRoot } from "react-dom/client";
import { MemoryRouter, useLocation } from "react-router-dom";
import { I18nProvider } from "../../src/i18n/i18n";
import { ZHAppTenantHeader } from "../../src/components/zh/ZHAppTenantHeader";
import { useAppLayoutNavigation } from "../../src/components/useAppLayoutNavigation";
import { useAuthStore } from "../../src/store/authStore";
import { useSessionStore } from "../../src/store/sessionStore";
import "../../src/components/AppLayout.css";
useAuthStore.setState({ user: { userId: "visual", tenantId: "fixture", companyId: "fixture", role: "User", fullName: "Operador" } as never, hasHydrated: true });
useSessionStore.setState({ tenant: { id: "fixture", displayName: "ZH TECH", logo: null, timezone: "America/Guayaquil" } });
function App() {
  const navigation = useAppLayoutNavigation();
  const location = useLocation();
  return <><ZHAppTenantHeader navigation={navigation} /><output data-testid="location">{location.pathname}</output></>;
}
createRoot(document.getElementById("root")!).render(<I18nProvider><MemoryRouter><App /></MemoryRouter></I18nProvider>);
