import { useState } from "react";
import { NoAccessPage } from "../../../components/PageShell";
import { ZHTabBar } from "../../../components/zh/ZHTabBar";
import { ErpPageTemplate } from "../../../templates/ErpPageTemplate";
import { usePermissionsUi } from "../../../access/usePermissionsUi";
import { useAuthStore } from "../../../store/authStore";
import { useI18n } from "../../../i18n/i18n";
import { useLabelsTransition } from "../hooks/useLabelsTransition";
import { LabelTemplatesSection } from "../components/LabelTemplatesSection";
import { LabelPapersSection } from "../components/LabelPapersSection";
import { LabelDefaultsSection } from "../components/LabelDefaultsSection";
import "../../../styles/shared/items-catalog.css";
import "../labels.css";

function LabelsAdministration() {
  const { t } = useI18n();
  const [tab, setTab] = useState("templates");
  const [busy, setBusy] = useState(false);
  const transition = useLabelsTransition(busy);
  return <ErpPageTemplate title={t("labels.title")} subtitle={t("labels.subtitle")}>
    <ZHTabBar tabs={["templates", "papers", "defaults"].map(id => ({ id, label: t(`labels.${id}`), disabled: busy }))} activeTab={tab} onChange={id => {
      if (id === tab) return;
      transition(() => setTab(id));
    }} />
    {tab === "templates" && <LabelTemplatesSection onBusyChange={setBusy} openSection={setTab} />}
    {tab === "papers" && <LabelPapersSection onBusyChange={setBusy} openSection={setTab} />}
    {tab === "defaults" && <LabelDefaultsSection onBusyChange={setBusy} openSection={setTab} />}
  </ErpPageTemplate>;
}
export function LabelsSettingsPage() {
  const { t } = useI18n();
  const { canShow } = usePermissionsUi();
  const epoch = useAuthStore(s => s.companySessionVersion);
  const userId = useAuthStore(s => s.user?.userId);
  const authenticated = useAuthStore(s => s.isAuthenticated);
  if (!canShow("labels.manage")) return <NoAccessPage title={t("labels.title")} />;
  return <LabelsAdministration key={`${epoch}-${userId}-${authenticated}`} />;
}
