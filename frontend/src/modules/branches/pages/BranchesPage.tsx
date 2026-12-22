import { ErpPageTemplate } from "../../../templates/ErpPageTemplate";
import { useI18n } from "../../../i18n/i18n";
import { BranchesManagementSection } from "../components/BranchesManagementSection";
import { HELP_KEYS } from "../../../help";

export function BranchesPage() {
  const { t } = useI18n();

  return (
    <ErpPageTemplate
      helpKey={HELP_KEYS.BRANCHES_OVERVIEW}
      kicker={t("app.nav.group.configuracion")}
      title={t("branches.title")}
    >
      <BranchesManagementSection />
    </ErpPageTemplate>
  );
}
