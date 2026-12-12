import { Outlet, useNavigate } from "react-router-dom";
import { ZHAppTenantHeader } from "./zh/ZHAppTenantHeader";
import { ZHToast } from "./zh/ZHToast";
import { ZHGlobalDialogs } from "./zh/ZHGlobalDialogs";
import { SessionLockOverlay } from "./zh/SessionLockOverlay";
import { ZHPageNotice } from "./zh/ZHPageNotice";
import { ZHBtn } from "./zh/ZHForm";
import { CompanySwitcher } from "./CompanySwitcher";
import { LanguageSwitcher } from "./LanguageSwitcher";
import { logoutSession } from "../lib/session/logoutSession";
import { useIdleTimeout } from "../lib/session/useIdleTimeout";
import { LayoutFrame } from "./layout/LayoutFrame";
import { useAppLayoutNavigation } from "./useAppLayoutNavigation";
import { RouteAccessGuard } from "./RouteAccessGuard";
import { useBranchGate } from "./useBranchGate";
import { BranchSelectorModal } from "./BranchSelectorModal";
import { authService } from "../modules/auth/api/authService";
import { useAuthStore } from "../store/authStore";
import {
  releaseDiscardApproval,
  useDiscardConfirmation,
  useUnsavedChangesNavigationGuard,
} from "../hooks/useUnsavedChangesGuard";
import { useSessionStore } from "../store/sessionStore";
import { useI18n } from "../i18n/i18n";
import type { CommercialState } from "../types/session";
import "./AppLayout.css";

/** ZH-PLATFORM-F3 — estados comerciales que limitan las operaciones nuevas (aviso global). */
const COMMERCIAL_NOTICE_STATES: ReadonlySet<CommercialState> = new Set([
  "restricted",
  "suspended",
  "expired",
  "missing",
]);

export function AppLayout() {
  useUnsavedChangesNavigationGuard();
  const navigate = useNavigate();
  const confirmDiscard = useDiscardConfirmation();

  const {
    user,
    sessionMenuResolved,
    mainMenuGroups,
    isFavorite,
    toggleFavorite,
  } = useAppLayoutNavigation();

  const branchGate = useBranchGate();
  const { t } = useI18n();
  const commercialState = useSessionStore((s) => s.commercial?.state);
  const commercialNotice =
    commercialState && COMMERCIAL_NOTICE_STATES.has(commercialState) ? (
      <ZHPageNotice
        variant="warning"
        message={t(`app.commercial.notice.${commercialState}`)}
      />
    ) : null;
  const login = useAuthStore((s) => s.login);

  // Fase 3: barrera de inactividad — un único temporizador para todas las rutas
  // protegidas (AppLayout se monta una sola vez, no por pantalla).
  useIdleTimeout();

  // Acciones voluntarias que alteran la sesión: con cambios sin guardar se confirma ANTES de ejecutarlas
  // (cancelar conserva sesión y formulario). Los cierres automáticos de sesión nunca pasan por aquí.
  const handleLogout = () => {
    void (async () => {
      if (!(await confirmDiscard())) return;
      void logoutSession().finally(() => {
        navigate("/login");
        releaseDiscardApproval();
      });
    })();
  };

  const handleReturnToGlobal = async () => {
    if (!(await confirmDiscard())) return;
    try {
      const payload = await authService.returnToGlobal();
      login(payload);
      navigate("/admin-core/dashboard", { replace: true });
    } catch {
      // Fallback documentado (Fase E): si /return falla, cerrar sesión y volver al login global.
      void logoutSession().finally(() => navigate("/admin-core/login"));
    } finally {
      releaseDiscardApproval();
    }
  };

  return (
    <LayoutFrame
      variant="tenant"
      banner={
        user?.operatorMode ? (
          <div className="app-operatorBanner">
            <ZHPageNotice
              variant="attention"
              message="AdminGlobalCore operando empresa"
              icon="admin_panel_settings"
            />
            <ZHBtn
              variant="ghost"
              size="sm"
              type="button"
              onClick={() => void handleReturnToGlobal()}
            >
              Volver al Admin Core
            </ZHBtn>
          </div>
        ) : (
          (commercialNotice ?? undefined)
        )
      }
      topUtilities={
        <div className="app-tenantHeaderWrap">
          <ZHAppTenantHeader
            onLogout={handleLogout}
            rightExtra={
              <>
                <LanguageSwitcher />
                {user ? <CompanySwitcher /> : null}
              </>
            }
            navigation={
              user
                ? {
                    mainMenuGroups,
                    sessionMenuResolved,
                    isFavorite,
                    toggleFavorite,
                  }
                : undefined
            }
          />
        </div>
      }
    >
      {branchGate.contextLoading ? null : branchGate.gateOpen ? (
        <BranchSelectorModal
          open
          loading={branchGate.loading}
          contextLoading={branchGate.contextLoading}
          options={branchGate.options}
          error={branchGate.error}
          switching={branchGate.switching}
          onSelect={(branchId) => {
            void branchGate.selectBranch(branchId);
          }}
          onRetry={() => {
            void branchGate.retry();
          }}
        />
      ) : (
        <RouteAccessGuard
          mainMenuGroups={mainMenuGroups}
          sessionMenuResolved={sessionMenuResolved}
        >
          <Outlet />
        </RouteAccessGuard>
      )}
      <ZHToast />
      <ZHGlobalDialogs />
      <SessionLockOverlay />
    </LayoutFrame>
  );
}
