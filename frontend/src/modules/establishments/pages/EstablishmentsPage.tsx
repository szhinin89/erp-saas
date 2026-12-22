import { NoAccessPage } from "../../../components/PageShell";
import { ErpPageTemplate } from "../../../templates/ErpPageTemplate";
import { usePermissionsUi } from "../../../access/usePermissionsUi";
import { EstablishmentsManagementSection } from "../components/EstablishmentsManagementSection";
import { HELP_KEYS } from "../../../help";

export function EstablishmentsPage() {
  const { canShow } = usePermissionsUi();

  if (!canShow("settings.establishments.view")) {
    return <NoAccessPage title="Establecimientos" />;
  }

  return (
    <ErpPageTemplate
      helpKey={HELP_KEYS.SETTINGS_ESTABLISHMENTS_OVERVIEW}
      kicker="Configuración"
      title="Establecimientos"
      subtitle="Códigos fiscales registrados ante el SRI — únicos por empresa."
    >
      <EstablishmentsManagementSection />
    </ErpPageTemplate>
  );
}
