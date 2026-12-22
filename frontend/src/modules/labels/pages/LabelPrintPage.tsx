import { useEffect, useMemo, useState } from "react";
import axios from "axios";
import { FormProvider, useForm, useWatch } from "react-hook-form";
import { useLocation } from "react-router-dom";
import { zodResolver } from "@hookform/resolvers/zod";
import { ZHBtn, ZHField, ZHFormSection, ZHGrid } from "../../../components/zh/ZHForm";
import { ZhSelect, ZhTextInput } from "../../../components/zh/inputs";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { ZHDataValue } from "../../../components/zh/ZHDataValue";
import { ZHFieldHelp } from "../../../components/zh/help";
import { Badge, NoAccessPage } from "../../../components/PageShell";
import { HELP_KEYS } from "../../../help";
import { ErpPageTemplate } from "../../../templates/ErpPageTemplate";
import { usePermissionsUi } from "../../../access/usePermissionsUi";
import { useUnsavedChangesGuard } from "../../../hooks/useUnsavedChangesGuard";
import { useAuthStore } from "../../../store/authStore";
import { useI18n } from "../../../i18n/i18n";
import { priceListLookupFacade, type PriceListDto } from "../../pricing/facades/priceListLookupFacade";
import { collectPages, labelPrintingService, type LabelPrintContext, type LabelPrintDefault, type LabelPrintPaper, type LabelPrintRequest, type LabelPrintTemplate } from "../api/labelsService";
import { readLabelPrintSelection, type LabelPrintReference } from "../facades/labelPrintNavigationFacade";
import { useLabelPrint } from "../hooks/useLabelPrint";
import { labelPrintFormSchema, type LabelPrintFormValues } from "../schemas/labelSchemas";
import { LabelPrintSelection } from "../components/LabelPrintSelection";
import { LabelPrintDocument, LabelPrintReview } from "../components/LabelPrintResult";
import { countText } from "../labelCounts";
import "../../../styles/shared/items-catalog.css";
import "../labels.css";

type Catalogs = { templates: LabelPrintTemplate[]; papers: LabelPrintPaper[]; central: LabelPrintDefault | null; priceLists: PriceListDto[] };
/** Workspace origin: direct access (Central, empty) or a validated selection received from Items. */
type Origin = { context: LabelPrintContext; rows: Required<LabelPrintReference>[] };
const emptyForm: LabelPrintFormValues = { templateId: "", paperFormatId: "", profileName: "", dpi: "", priceListId: "", rows: [] };

/** Explicit components only; omitted ones are resolved by the server from the valid default of the context. */
function toRequest(v: LabelPrintFormValues, templates: LabelPrintTemplate[], context: LabelPrintContext): LabelPrintRequest {
  const template = templates.find(x => x.id === v.templateId);
  return {
    context,
    rows: v.rows.map(r => ({ selectionId: r.selectionId, itemId: r.itemId, variantId: r.variantId || null, packagingLevelId: r.packagingLevelId || null, copies: Number(r.copies) })),
    ...(template ? { templateId: template.id, templateVersionId: template.versionId } : {}),
    ...(v.paperFormatId ? { paperFormatId: v.paperFormatId } : {}),
    ...(v.profileName && v.dpi ? { profileName: v.profileName.trim(), dpi: Number(v.dpi) } : {}),
    ...(v.priceListId ? { priceListId: v.priceListId } : {}),
  };
}

function LabelPrintWorkspace({ origin, canItems, canPricing }: { origin: Origin; canItems: boolean; canPricing: boolean }) {
  const { t } = useI18n();
  const [catalogs, setCatalogs] = useState<Catalogs | null>(null);
  const [loadError, setLoadError] = useState(false);
  const [refresh, setRefresh] = useState(0);
  useEffect(() => {
    const abort = new AbortController();
    const central = labelPrintingService.contextDefault(origin.context, abort.signal).catch(e => {
      if (axios.isAxiosError(e) && e.response?.status === 404) return null;
      throw e;
    });
    const priceLists = canPricing ? priceListLookupFacade.list(true) : Promise.resolve([]);
    Promise.all([collectPages(labelPrintingService.templates, abort.signal), collectPages(labelPrintingService.papers, abort.signal), central, priceLists])
      .then(([templates, papers, value, lists]) => { if (!abort.signal.aborted) setCatalogs({ templates, papers, central: value, priceLists: lists }); })
      .catch(() => { if (!abort.signal.aborted) setLoadError(true); });
    return () => abort.abort();
  }, [canPricing, origin.context, refresh]);

  if (loadError) return <>
    <ZHPageNotice variant="error" message={t("labels.requestError")} />
    <ZHBtn type="button" onClick={() => { setLoadError(false); setCatalogs(null); setRefresh(v => v + 1); }}>{t("labels.reload")}</ZHBtn>
  </>;
  if (!catalogs) return <ZHPageNotice variant="info" message={t("labels.print.loading")} />;
  return <LabelPrintForm origin={origin} catalogs={catalogs} canItems={canItems} canPricing={canPricing} />;
}

function LabelPrintForm({ origin, catalogs, canItems, canPricing }: { origin: Origin; catalogs: Catalogs; canItems: boolean; canPricing: boolean }) {
  const { t } = useI18n();
  const { templates, papers, central, priceLists } = catalogs;
  const defaultValid = central?.isValid === true;
  const schema = useMemo(() => labelPrintFormSchema(defaultValid), [defaultValid]);
  // Preloaded references keep their explicit variant/presentation; every row starts with one copy.
  const [initial] = useState<LabelPrintFormValues>(() => ({ ...emptyForm, rows: origin.rows.map(r => ({
    selectionId: crypto.randomUUID(), itemId: r.itemId, itemLabel: "", variantId: r.variantId ?? "", packagingLevelId: r.packagingLevelId ?? "", copies: "1",
  })) }));
  const form = useForm<LabelPrintFormValues>({ resolver: zodResolver(schema), defaultValues: initial, mode: "onChange" });
  const { register, handleSubmit, control, formState: { errors, isDirty } } = form;
  useUnsavedChangesGuard(isDirty);
  const values = useWatch({ control }) as LabelPrintFormValues;
  const valuesKey = JSON.stringify(values);
  // Only a complete, valid selection becomes a request; any change produces a new one and invalidates the preparation.
  const request = useMemo(() => {
    const parsed = schema.safeParse(JSON.parse(valuesKey));
    return parsed.success ? toRequest(parsed.data, templates, origin.context) : null;
  }, [schema, valuesKey, templates, origin.context]);
  const print = useLabelPrint(request);
  const busy = print.busy !== null;
  const templateName = (id: string) => templates.find(v => v.id === id)?.name ?? t("labels.unavailable");
  const paperName = (id: string) => papers.find(v => v.id === id)?.name ?? t("labels.unavailable");
  const contextName = t(`labels.context.${origin.context}`);
  const defaultOption = (name: string) => defaultValid ? t("labels.print.useDefault").replace("{context}", contextName).replace("{name}", name) : t("labels.select");

  // Only pertinent controls: with a valid default the explicit configuration stays folded (still registered).
  const [customize, setCustomize] = useState(!defaultValid);
  // A configuration error is never hidden: the panel opens to show it next to its field.
  const open = customize || Boolean(errors.templateId || errors.paperFormatId || errors.profileName || errors.dpi);
  const custom = Boolean(values.templateId || values.paperFormatId || values.profileName || values.dpi);
  const copies = (values.rows ?? []).reduce((total, r) => total + (Number(r.copies) || 0), 0);
  const step = (n: number, key: string) => `${n}. ${t(key)}`;

  return <FormProvider {...form}><div className="lbl-print-workspace">
    {origin.context === "Items" && <ZHPageNotice variant="info" message={t("labels.print.fromItems")} />}
    <form id="label-print-form" className="lbl-steps lbl-print-layout" noValidate onSubmit={handleSubmit(() => print.prepare())}>
      <ZHFormSection title={step(1, "labels.print.selection")} description={t("labels.print.selectionHint")}>
        <LabelPrintSelection busy={busy} canSearch={canItems} />
        {values.rows?.length > 0 && <p className="zh-text-muted">{t("labels.print.selectionTotals").replace("{rows}", countText(t, "row", values.rows.length)).replace("{labels}", countText(t, "label", copies))}</p>}
      </ZHFormSection>
      <ZHFormSection title={step(2, "labels.print.configuration")}>
        {/* The default is an optional preference: its absence only asks for a manual selection. */}
        {!central && <ZHPageNotice variant="info" message={t("labels.print.defaultMissing").replace("{context}", contextName)} />}
        {central && !central.isValid && <ZHPageNotice variant="warning" message={t("labels.print.defaultInvalid").replace("{context}", contextName)} />}
        {defaultValid && central && <div className="lbl-toolbar">
          <div className="lbl-summary">
            <ZHDataValue variant="muted">{t("labels.print.defaultOf").replace("{context}", contextName)}</ZHDataValue>
            <ZHDataValue>{`${templateName(central.templateId)} · ${paperName(central.paperFormatId)} · ${central.profileName} (${central.dpi} DPI)`}</ZHDataValue>
            {custom && <Badge variant="blue" label={t("labels.print.customized")} />}
          </div>
          <div className="lbl-actions">
            <ZHFieldHelp helpKey={HELP_KEYS.LABELS_PRINT_CONFIGURATION} />
            <ZHBtn type="button" size="sm" expanded={open} aria-controls="label-print-configuration" disabled={busy} onClick={() => setCustomize(v => !v)}>{t("labels.print.customize")}</ZHBtn>
          </div>
        </div>}
        <div id="label-print-configuration" hidden={!open}>
          <ZHGrid cols={1}>
            <ZHField label={t("labels.template")} error={errors.templateId?.message}><ZhSelect {...register("templateId")} disabled={busy}>
              <option value="">{defaultOption(central ? templateName(central.templateId) : "")}</option>
              {templates.map(v => <option key={v.id} value={v.id}>{`${v.name} v${v.versionNumber}`}</option>)}
            </ZhSelect></ZHField>
            <ZHField label={t("labels.paper")} error={errors.paperFormatId?.message}><ZhSelect {...register("paperFormatId")} disabled={busy}>
              <option value="">{defaultOption(central ? paperName(central.paperFormatId) : "")}</option>
              {papers.map(v => <option key={v.id} value={v.id}>{v.name}</option>)}
            </ZhSelect></ZHField>
          </ZHGrid><ZHGrid cols={2}>
            <ZHField label={t("labels.profile")} error={errors.profileName?.message} hint={defaultValid && central ? t("labels.print.defaultProfile").replace("{name}", central.profileName).replace("{dpi}", String(central.dpi)) : null}>
              <ZhTextInput {...register("profileName")} maxLength={100} disabled={busy} />
            </ZHField>
            <ZHField label={t("labels.dpi")} error={errors.dpi?.message}><ZhSelect {...register("dpi")} disabled={busy}>
              <option value="">{defaultValid ? t("labels.print.serverDefault") : t("labels.select")}</option>
              <option value="203">203</option><option value="300">300</option>
            </ZhSelect></ZHField>
          </ZHGrid>
        </div>
        {canPricing && <ZHGrid cols={1}><ZHField label={t("labels.print.priceList")}><ZhSelect {...register("priceListId")} disabled={busy}>
          <option value="">{t("labels.print.noPriceList")}</option>
          {priceLists.map(v => <option key={v.id} value={v.id}>{`${v.code} · ${v.name}`}</option>)}
        </ZhSelect></ZHField></ZHGrid>}
      </ZHFormSection>
      <div className="lbl-print-review"><ZHFormSection title={step(3, "labels.print.prepareStep")} description={t("labels.print.prepareHint")}>
        {print.busy === "prepare" && <p className="zh-text-muted" role="status">{t("labels.print.preparing")}</p>}
        {print.stale && <ZHPageNotice variant="warning" message={t("labels.print.stale")} />}
        {print.error && <ZHPageNotice variant="error" message={print.error} />}
        {print.prepared && <LabelPrintReview prepared={print.prepared} />}
      </ZHFormSection></div>
    </form>
    <LabelPrintDocument title={step(4, "labels.print.documentStep")} description={t(print.prepared ? "labels.print.documentHint" : "labels.print.documentPending")}
      canGenerate={Boolean(print.prepared)} document={print.document} busy={busy} generating={print.busy === "generate"} onGenerate={() => void print.generate()}
      prepareAction={<ZHBtn type="submit" form="label-print-form" variant={print.prepared ? "secondary" : "primary"} icon="fact_check" disabled={busy}>{t("labels.print.prepare")}</ZHBtn>} />
  </div></FormProvider>;
}

export function LabelPrintPage() {
  const { t } = useI18n();
  const { canShow } = usePermissionsUi();
  const epoch = useAuthStore(s => s.companySessionVersion);
  const userId = useAuthStore(s => s.user?.userId);
  const authenticated = useAuthStore(s => s.isAuthenticated);
  const location = useLocation();
  // Each navigation is read against the current tenant, company, user and session: a selection
  // from another company or session is discarded and the screen opens as direct Central access.
  const received = useMemo(() => readLabelPrintSelection(location.state),
    // eslint-disable-next-line react-hooks/exhaustive-deps -- re-read on every navigation and session change
    [location.key, location.state, epoch, userId, authenticated]);
  if (!canShow("labels.generate")) return <NoAccessPage title={t("labels.print.title")} />;
  const canItems = canShow("items.view");
  const canPricing = canShow("pricing.view");
  const origin: Origin = received.status === "accepted" ? { context: received.context, rows: received.rows } : { context: "Central", rows: [] };
  // Company, session, navigation or known permission changes remount: preparation, PDF and pending calls are discarded.
  return <ErpPageTemplate title={t("labels.print.title")} subtitle={t("labels.print.subtitle")} helpKey={HELP_KEYS.LABELS_PRINT_OVERVIEW}>
    {received.status === "discarded" && <ZHPageNotice variant="warning" message={t("labels.print.selectionDiscarded")} />}
    <LabelPrintWorkspace key={`${epoch}-${userId}-${authenticated}-${canItems}-${canPricing}-${location.key}`} origin={origin} canItems={canItems} canPricing={canPricing} />
  </ErpPageTemplate>;
}
