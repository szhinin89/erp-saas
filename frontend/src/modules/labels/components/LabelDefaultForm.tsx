import { useForm, useWatch } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { ZHBtn, ZHField, ZHGrid } from "../../../components/zh/ZHForm";
import { ZhSelect, ZhTextInput } from "../../../components/zh/inputs";
import { ZHModal } from "../../../components/zh/ZHModal";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { HELP_KEYS } from "../../../help";
import { useUnsavedChangesGuard } from "../../../hooks/useUnsavedChangesGuard";
import { useI18n } from "../../../i18n/i18n";
import { applyServerErrors } from "../../lib/validationErrors";
import { operationalLabelContexts, type DefaultAssignment, type LabelContext, type LabelDefault, type LabelPaper, type LabelTemplate } from "../api/labelsService";
import { formatLabelSize } from "../designer/labelDefinition";
import { excessText } from "../labelFitText";
import { defaultFormSchema, labelFit, paperLabelSpace, type LabelSpace } from "../schemas/labelSchemas";
import { LabelFieldGroup } from "./LabelFieldGroup";
import { LabelRequestNotice, type LabelRequestState } from "./LabelNotices";

const FORM_ID = "label-default-form";
export type LabelSection = "templates" | "papers";
type Props = { context: LabelContext; current: LabelDefault | null; templates: LabelTemplate[]; papers: LabelPaper[]; busy: boolean;
  save: (assignment: DefaultAssignment, failure: (e: unknown) => boolean) => Promise<void>; cancel: () => void; openSection?: (section: LabelSection) => void; request: LabelRequestState };

const capitalized = (text: string) => text.charAt(0).toUpperCase() + text.slice(1);
const spaceText = (t: (key: string) => string, space: LabelSpace) => space.widthMm !== null && space.heightMm !== null
  ? formatLabelSize({ widthMm: space.widthMm, heightMm: space.heightMm }) : t("labels.paperSpace.none");

/** Dimensional verdict of the selected template and format, with the concrete ways to correct an incompatibility. */
function Compatibility({ template, paper, busy, choosePaper, openSection }: { template?: LabelTemplate; paper?: LabelPaper; busy: boolean; choosePaper: () => void; openSection?: (section: LabelSection) => void }) {
  const { t } = useI18n();
  if (!template?.publishedSize || !paper) return <p className="zh-text-muted">{t("labels.fit.selectBoth")}</p>;
  const space = paperLabelSpace(paper.definition);
  const fit = labelFit(template.publishedSize, space);
  const values = (key: string) => t(key).replace("{template}", formatLabelSize(template.publishedSize!)).replace("{space}", spaceText(t, space));
  if (fit.compatible) return <ZHPageNotice variant="success" message={values("labels.fit.defaultCompatible")} detail={t("labels.fit.scope")} />;
  return <div className="lbl-notice">
    <ZHPageNotice variant="error" message={values("labels.fit.defaultIncompatible")} detail={`${capitalized(excessText(t, fit))}. ${t("labels.fit.blocked")}`} />
    <div className="lbl-actions">
      <ZHBtn type="button" size="sm" icon="swap_horiz" disabled={busy} onClick={choosePaper}>{t("labels.fit.choosePaper")}</ZHBtn>
      {openSection && <ZHBtn type="button" size="sm" icon="straighten" disabled={busy} onClick={() => openSection("papers")}>{t("labels.fit.reviewMargins")}</ZHBtn>}
      {openSection && <ZHBtn type="button" size="sm" icon="design_services" disabled={busy} onClick={() => openSection("templates")}>{t("labels.fit.reviewDesign")}</ZHBtn>}
    </div>
  </div>;
}

/** Default of one context: published template, active format and PDF profile, all required (incomplete configurations are never sent). */
export function LabelDefaultForm({ context, current, templates, papers, busy, save, cancel, openSection, request }: Props) {
  const { t } = useI18n();
  const { register, handleSubmit, setError, setFocus, control, formState: { errors, isDirty } } = useForm({ resolver: zodResolver(defaultFormSchema), defaultValues: {
    templateId: current?.templateId ?? "", paperFormatId: current?.paperFormatId ?? "", profileName: current?.profileName ?? "", dpi: current?.dpi ?? 203,
  } });
  useUnsavedChangesGuard(isDirty);
  const [templateId, paperFormatId] = useWatch({ control, name: ["templateId", "paperFormatId"] });
  const template = templates.find(v => v.id === templateId);
  const paper = papers.find(v => v.id === paperFormatId);
  const incompatible = Boolean(template?.publishedSize && paper && !labelFit(template.publishedSize, paperLabelSpace(paper.definition)).compatible);
  const missing = !templates.length || !papers.length;
  const reserved = !operationalLabelContexts.includes(context);
  return <ZHModal open size="md" title={t("labels.defaultEditor").replace("{context}", t(`labels.context.${context}`))} subtitle={t(`labels.contextHint.${context}`)}
    closeLabel={t("labels.cancel")} onClose={() => { if (!busy) cancel(); }}
    footer={<>
      <ZHBtn type="button" disabled={busy} onClick={cancel}>{t("labels.cancel")}</ZHBtn>
      <ZHBtn type="submit" form={FORM_ID} variant="primary" disabled={busy || missing || incompatible} title={incompatible ? t("labels.fit.blocked") : undefined}>{t("labels.save")}</ZHBtn>
    </>}>
    <LabelRequestNotice {...request} busy={busy} />
    <p className="zh-text-muted">{t("labels.defaultPurpose").replace("{context}", t(`labels.context.${context}`))}</p>
    {reserved && <ZHPageNotice variant="info" message={t("labels.reservedContext")} />}
    {current && !current.isValid && <ZHPageNotice variant="warning" message={t("labels.invalidDefault")} />}
    {!templates.length && <ZHPageNotice variant="warning" message={t("labels.noPublishedTemplates")} />}
    {!papers.length && <ZHPageNotice variant="warning" message={t("labels.noActivePapers")} />}
    {missing && openSection && <div className="lbl-actions">
      {!templates.length && <ZHBtn type="button" size="sm" icon="arrow_forward" disabled={busy} onClick={() => openSection("templates")}>{t("labels.goTemplates")}</ZHBtn>}
      {!papers.length && <ZHBtn type="button" size="sm" icon="arrow_forward" disabled={busy} onClick={() => openSection("papers")}>{t("labels.goPapers")}</ZHBtn>}
    </div>}
    <form id={FORM_ID} className="lbl-steps" noValidate onSubmit={handleSubmit(async v => {
      // Known incompatible combinations are never sent; the server keeps the definitive validation.
      if (incompatible) { setError("paperFormatId", { type: "fit", message: t("labels.fit.blocked") }); return; }
      await save({ ...v, rowVersion: current?.rowVersion ?? null }, e => applyServerErrors(e, setError));
    })}>
      <LabelFieldGroup title={t("labels.defaultGroup.design")}>
        <ZHGrid cols={2}>
          <ZHField label={t("labels.template")} required error={errors.templateId?.message}><ZhSelect {...register("templateId")} disabled={busy || !templates.length}>
            <option value="">{t("labels.select")}</option>
            {current && !templates.some(v => v.id === current.templateId) && <option value={current.templateId} disabled>{t("labels.unavailable")}</option>}
            {templates.map(v => <option key={v.id} value={v.id}>{v.publishedSize ? `${v.name} · ${formatLabelSize(v.publishedSize)}` : v.name}</option>)}
          </ZhSelect></ZHField>
          <ZHField label={t("labels.paper")} required error={errors.paperFormatId?.message}><ZhSelect {...register("paperFormatId")} disabled={busy || !papers.length}>
            <option value="">{t("labels.select")}</option>
            {current && !papers.some(v => v.id === current.paperFormatId) && <option value={current.paperFormatId} disabled>{t("labels.unavailable")}</option>}
            {papers.map(v => <option key={v.id} value={v.id}>{`${v.name} · ${t("labels.paperSpace.option").replace("{size}", spaceText(t, paperLabelSpace(v.definition)))}`}</option>)}
          </ZhSelect></ZHField>
        </ZHGrid>
        <Compatibility template={template} paper={paper} busy={busy} choosePaper={() => setFocus("paperFormatId")} openSection={openSection} />
      </LabelFieldGroup>
      <LabelFieldGroup title={t("labels.defaultGroup.profile")} help={HELP_KEYS.LABELS_PRINT_PROFILE}>
        <p className="zh-text-muted">{t("labels.profileHint")}</p>
        <ZHGrid cols={2}>
          <ZHField label={t("labels.profile")} required error={errors.profileName?.message}><ZhTextInput {...register("profileName")} maxLength={100} placeholder={t("labels.profilePlaceholder")} disabled={busy} /></ZHField>
          <ZHField label={t("labels.dpi")} required error={errors.dpi?.message}><ZhSelect {...register("dpi")} disabled={busy}><option value={203}>203</option><option value={300}>300</option></ZhSelect></ZHField>
        </ZHGrid>
      </LabelFieldGroup>
    </form>
  </ZHModal>;
}
