import { useI18n } from "../i18n/i18n";

/** Estado de carga del DS. Módulo propio para que el entry (main.tsx) no arrastre PageShell. */
export function LoadingState() {
  const { t } = useI18n();
  return <div className="loading-state">{t("common.loading")}</div>;
}
