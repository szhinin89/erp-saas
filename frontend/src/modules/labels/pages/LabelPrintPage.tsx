import { useEffect, useMemo, useState } from "react";
import axios from "axios";
import { FormProvider, useForm, useWatch } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { NoAccessPage } from "../../../components/PageShell";
import { ZHBtn, ZHField, ZHFormSection, ZHGrid } from "../../../components/zh/ZHForm";
import { ZhSelect, ZhTextInput } from "../../../components/zh/inputs";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { ErpPageTemplate } from "../../../templates/ErpPageTemplate";
import { usePermissionsUi } from "../../../access/usePermissionsUi";
import { useUnsavedChangesGuard } from "../../../hooks/useUnsavedChangesGuard";
import { useAuthStore } from "../../../store/authStore";
import { useI18n } from "../../../i18n/i18n";
import { priceListLookupFacade, type PriceListDto } from "../../pricing/facades/priceListLookupFacade";
import { collectPages, labelPrintingService, type LabelPrintDefault, type LabelPrintPaper, type LabelPrintRequest, type LabelPrintTemplate } from "../api/labelsService";
import { useLabelPrint } from "../hooks/useLabelPrint";
import { labelPrintFormSchema, type LabelPrintFormValues } from "../schemas/labelSchemas";
import { LabelPrintSelection } from "../components/LabelPrintSelection";
import { LabelPrintResult } from "../components/LabelPrintResult";
import "../../../styles/shared/items-catalog.css";

type Catalogs = { templates: LabelPrintTemplate[]; papers: LabelPrintPaper[]; central: LabelPrintDefault | null; priceLists: PriceListDto[] };
const emptyForm: LabelPrintFormValues = { templateId: "", paperFormatId: "", profileName: "", dpi: "", priceListId: "", rows: [] };

/** Explicit components only; omitted ones are resolved by the server from the valid Central default. */
function toRequest(v: LabelPrintFormValues, templates: LabelPrintTemplate[]): LabelPrintRequest {
  const template = templates.find(x => x.id === v.templateId);
  return {
    context: "Central",
    rows: v.rows.map(r => ({ selectionId: r.selectionId, itemId: r.itemId, variantId: r.variantId || null, packagingLevelId: r.packagingLevelId || null, copies: Number(r.copies) })),
    ...(template ? { templateId: template.id, templateVersionId: template.versionId } : {}),
    ...(v.paperFormatId ? { paperFormatId: v.paperFormatId } : {}),
    ...(v.profileName && v.dpi ? { profileName: v.profileName.trim(), dpi: Number(v.dpi) } : {}),
    ...(v.priceListId ? { priceListId: v.priceListId } : {}),
  };
}

function LabelPrintWorkspace({ canItems, canPricing }: { canItems: boolean; canPricing: boolean }) {
  const { t } = useI18n();
  const [catalogs, setCatalogs] = useState<Catalogs | null>(null);
  const [loadError, setLoadError] = useState(false);
  const [refresh, setRefresh] = useState(0);
  useEffect(() => {
    const abort = new AbortController();
    const central = labelPrintingService.centralDefault(abort.signal).catch(e => {
      if (axios.isAxiosError(e) && e.response?.status === 404) return null;
      throw e;
    });
    const priceLists = canPricing ? priceListLookupFacade.list(true) : Promise.resolve([]);
    Promise.all([collectPages(labelPrintingService.templates, abort.signal), collectPages(labelPrintingService.papers, abort.signal), central, priceLists])
      .then(([templates, papers, value, lists]) => { if (!abort.signal.aborted) setCatalogs({ templates, papers, central: value, priceLists: lists }); })
      .catch(() => { if (!abort.signal.aborted) setLoadError(true); });
    return () => abort.abort();
  }, [canPricing, refresh]);

  if (loadError) return <>
    <ZHPageNotice variant="error" message={t("labels.requestError")} />
    <ZHBtn type="button" onClick={() => { setLoadError(false); setCatalogs(null); setRefresh(v => v + 1); }}>{t("labels.reload")}</ZHBtn>
  </>;
  if (!catalogs) return <ZHPageNotice variant="info" message={t("labels.print.loading")} />;
  return <LabelPrintForm catalogs={catalogs} canItems={canItems} canPricing={canPricing} />;
}

function LabelPrintForm({ catalogs, canItems, canPricing }: { catalogs: Catalogs; canItems: boolean; canPricing: boolean }) {
  const { t } = useI18n();
  const { templates, papers, central, priceLists } = catalogs;
  const defaultValid = central?.isValid === true;
  const schema = useMemo(() => labelPrintFormSchema(defaultValid), [defaultValid]);
  const form = useForm<LabelPrintFormValues>({ resolver: zodResolver(schema), defaultValues: emptyForm, mode: "onChange" });
  const { register, handleSubmit, control, formState: { errors, isDirty } } = form;
  useUnsavedChangesGuard(isDirty);
  const values = useWatch({ control }) as LabelPrintFormValues;
  const valuesKey = JSON.stringify(values);
  // Only a complete, valid selection becomes a request; any change produces a new one and invalidates the preparation.
  const request = useMemo(() => {
    const parsed = schema.safeParse(JSON.parse(valuesKey));
    return parsed.success ? toRequest(parsed.data, templates) : null;
  }, [schema, valuesKey, templates]);
  const print = useLabelPrint(request);
  const busy = print.busy !== null;
  const templateName = (id: string) => templates.find(v => v.id === id)?.name ?? t("labels.unavailable");
  const paperName = (id: string) => papers.find(v => v.id === id)?.name ?? t("labels.unavailable");
  const defaultOption = (name: string) => defaultValid ? t("labels.print.useDefault").replace("{name}", name) : t("labels.select");

  return <FormProvider {...form}>
    {!central && <ZHPageNotice variant="warning" message={t("labels.print.defaultMissing")} />}
    {central && !central.isValid && <ZHPageNotice variant="warning" message={t("labels.print.defaultInvalid")} />}
    <form onSubmit={handleSubmit(() => print.prepare())}>
      <ZHFormSection title={t("labels.print.configuration")}>
        <ZHGrid cols={2}>
          <ZHField label={t("labels.template")} error={errors.templateId?.message}><ZhSelect {...register("templateId")} disabled={busy}>
            <option value="">{defaultOption(central ? templateName(central.templateId) : "")}</option>
            {templates.map(v => <option key={v.id} value={v.id}>{`${v.name} v${v.versionNumber}`}</option>)}
          </ZhSelect></ZHField>
          <ZHField label={t("labels.paper")} error={errors.paperFormatId?.message}><ZhSelect {...register("paperFormatId")} disabled={busy}>
            <option value="">{defaultOption(central ? paperName(central.paperFormatId) : "")}</option>
            {papers.map(v => <option key={v.id} value={v.id}>{v.name}</option>)}
          </ZhSelect></ZHField>
          <ZHField label={t("labels.profile")} error={errors.profileName?.message} hint={defaultValid && central ? t("labels.print.defaultProfile").replace("{name}", central.profileName).replace("{dpi}", String(central.dpi)) : null}>
            <ZhTextInput {...register("profileName")} disabled={busy} />
          </ZHField>
          <ZHField label="DPI" error={errors.dpi?.message}><ZhSelect {...register("dpi")} disabled={busy}>
            <option value="">{defaultValid ? t("labels.print.serverDefault") : t("labels.select")}</option>
            <option value="203">203</option><option value="300">300</option>
          </ZhSelect></ZHField>
          {canPricing && <ZHField label={t("labels.print.priceList")}><ZhSelect {...register("priceListId")} disabled={busy}>
            <option value="">{t("labels.print.noPriceList")}</option>
            {priceLists.map(v => <option key={v.id} value={v.id}>{`${v.code} · ${v.name}`}</option>)}
          </ZhSelect></ZHField>}
        </ZHGrid>
      </ZHFormSection>
      <ZHFormSection title={t("labels.print.selection")}>
        <LabelPrintSelection busy={busy} canSearch={canItems} />
      </ZHFormSection>
      <div className="zh-form-actions"><ZHBtn type="submit" disabled={busy}>{t("labels.print.prepare")}</ZHBtn></div>
    </form>
    {print.stale && <ZHPageNotice variant="warning" message={t("labels.print.stale")} />}
    {print.error && <ZHPageNotice variant="error" message={print.error} />}
    {print.prepared && <ZHFormSection title={t("labels.print.review")}>
      <LabelPrintResult prepared={print.prepared} document={print.document} busy={busy} onGenerate={() => void print.generate()} />
    </ZHFormSection>}
  </FormProvider>;
}

export function LabelPrintPage() {
  const { t } = useI18n();
  const { canShow } = usePermissionsUi();
  const epoch = useAuthStore(s => s.companySessionVersion);
  const userId = useAuthStore(s => s.user?.userId);
  const authenticated = useAuthStore(s => s.isAuthenticated);
  if (!canShow("labels.generate")) return <NoAccessPage title={t("labels.print.title")} />;
  const canItems = canShow("items.view");
  const canPricing = canShow("pricing.view");
  // Company, session or known permission changes remount: preparation, PDF and pending calls are discarded.
  return <ErpPageTemplate title={t("labels.print.title")} subtitle={t("labels.print.subtitle")}>
    <LabelPrintWorkspace key={`${epoch}-${userId}-${authenticated}-${canItems}-${canPricing}`} canItems={canItems} canPricing={canPricing} />
  </ErpPageTemplate>;
}
