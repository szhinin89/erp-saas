import { ErpPageTemplate } from "../../../templates/ErpPageTemplate";
import { DocumentSequencesManagementSection } from "../components/DocumentSequencesManagementSection";
import { PhysicalDocumentAuthorizationsSection } from "../components/PhysicalDocumentAuthorizationsSection";
import { HELP_KEYS } from "../../../help";

export function DocumentSequencesPage() {
  return (
    <ErpPageTemplate helpKey={HELP_KEYS.SETTINGS_DOCUMENT_SEQUENCES_OVERVIEW} kicker="Configuración" title="Numeración de documentos">
      <DocumentSequencesManagementSection />
      <PhysicalDocumentAuthorizationsSection />
    </ErpPageTemplate>
  );
}
