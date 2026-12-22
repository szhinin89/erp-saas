import { ErpPageTemplate } from "../../../templates/ErpPageTemplate";
import { EmissionPointsManagementSection } from "../components/EmissionPointsManagementSection";
import { HELP_KEYS } from "../../../help";

export function EmissionPointsPage() {
  return (
    <ErpPageTemplate helpKey={HELP_KEYS.SETTINGS_EMISSION_POINTS_OVERVIEW} kicker="Configuración" title="Puntos de emisión">
      <EmissionPointsManagementSection />
    </ErpPageTemplate>
  );
}
