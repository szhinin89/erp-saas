import { useEffect, useRef, useState } from "react";
import { useFieldArray, useFormContext, useWatch } from "react-hook-form";
import { ZHField } from "../../../components/zh/ZHForm";
import { ZhNumberInput, ZhSelect } from "../../../components/zh/inputs";
import { ZHDataTable, type ZHDataTableColumn } from "../../../components/zh/ZHDataTable";
import { ZHIconButton } from "../../../components/zh/ZHIconButton";
import { ZHDataValue } from "../../../components/zh/ZHDataValue";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { useI18n } from "../../../i18n/i18n";
import { itemLookupFacade, type ItemDto } from "../../items/facades/itemLookupFacade";
import { ItemLookupPicker } from "../../items/facades/itemPickerFacade";
import { LABEL_PRINT_MAX_ROWS, type LabelPrintFormValues } from "../schemas/labelSchemas";

type Option = { id: string; name: string };
type ItemOptions = { label: string; variants: Option[]; levels: Option[] };

/** Rows of the request (Central or Items): product, optional variant/presentation (empty = server default) and integer copies. */
export function LabelPrintSelection({ busy, canSearch }: { busy: boolean; canSearch: boolean }) {
  const { t } = useI18n();
  const { control, register, getValues, formState: { errors } } = useFormContext<LabelPrintFormValues>();
  const { fields, append, remove } = useFieldArray({ control, name: "rows", keyName: "key" });
  const values = useWatch({ control, name: "rows" });
  const [options, setOptions] = useState<Record<string, ItemOptions>>({});
  const [loadError, setLoadError] = useState(false);
  const alive = useRef(true);
  useEffect(() => { alive.current = true; return () => { alive.current = false; }; }, []);
  const full = fields.length >= LABEL_PRINT_MAX_ROWS;

  const row = (item: { id: string; label: string }, variantId = "", packagingLevelId = "") =>
    ({ selectionId: crypto.randomUUID(), itemId: item.id, itemLabel: item.label, variantId, packagingLevelId, copies: "1" });
  // Names and presentations come from the official Items detail (never from navigation); the server still resolves and validates them.
  const loadOptions = (itemId: string) => itemLookupFacade.getById(itemId).then(detail => {
    if (!alive.current) return;
    setOptions(current => ({ ...current, [itemId]: {
      label: `${detail.sku} · ${detail.shortName}`,
      variants: detail.variants.filter(v => v.isActive).map(v => ({ id: v.id, name: [v.sku, v.name?.trim()].filter(Boolean).join(" · ") })),
      levels: detail.packagingLevels.filter(v => v.isActive).map(v => ({ id: v.id, name: `${v.name} (${v.uomAbbrev})` })),
    } }));
  }).catch(() => { if (alive.current) setLoadError(true); });
  // Preloaded rows (selection received from Items): one detail read per distinct product, a few at a time.
  useEffect(() => {
    if (!canSearch) return;
    const ids = [...new Set(getValues("rows").map(v => v.itemId))];
    void (async () => {
      for (let i = 0; i < ids.length && alive.current; i += 6) await Promise.all(ids.slice(i, i + 6).map(loadOptions));
    })();
    // eslint-disable-next-line react-hooks/exhaustive-deps -- initial rows only, read once on mount
  }, []);
  const select = (item: ItemDto) => {
    if (full) return;
    append(row({ id: item.id, label: `${item.sku} · ${item.shortName}` }));
    if (options[item.id]) return;
    setLoadError(false);
    void loadOptions(item.id);
  };
  /** One keyed list: an explicit reference stays selected while its options load (same key, updated in place). */
  const referenceOptions = (value: string | undefined, available: Option[] = []) =>
    (value && !available.some(o => o.id === value) ? [...available, { id: value, name: t("labels.print.loadingReference") }] : available)
      .map(o => <option key={o.id} value={o.id}>{o.name}</option>);
  // Multiple selection: one row per remaining active presentation of the same product and variant.
  const addPresentations = (index: number) => {
    const source = getValues(`rows.${index}`);
    const taken = new Set(getValues("rows").filter(v => v.itemId === source.itemId && v.variantId === source.variantId).map(v => v.packagingLevelId));
    const missing = (options[source.itemId]?.levels ?? []).filter(v => !taken.has(v.id));
    append(missing.slice(0, LABEL_PRINT_MAX_ROWS - getValues("rows").length)
      .map(v => row({ id: source.itemId, label: source.itemLabel }, source.variantId, v.id)));
  };

  return <>
    {!canSearch && <ZHPageNotice variant="warning" message={t("labels.print.itemsPermission")} />}
    {loadError && <ZHPageNotice variant="error" message={t("labels.print.itemError")} />}
    {canSearch && <ItemLookupPicker onSelect={select} disabled={busy || full} placeholder={t("labels.print.search")}
      emptyText={query => t("labels.print.noItems").replace("{query}", query)} />}
    {(errors.rows?.message || errors.rows?.root?.message) && <ZHPageNotice variant="error" message={errors.rows?.message ?? errors.rows?.root?.message ?? ""} />}
    <ZHDataTable rows={fields} rowKey={v => v.key} showRowNumber tableClassName="table--compact table--align-top lbl-selection-table" emptyMessage={t("labels.print.empty")} columns={([
      // Desktop columns adapt to labeled fields in narrow spaces without changing row identity.
      { key: "item", header: t("labels.print.item"), cellClassName: "lbl-product-cell", render: v => <ZHDataValue variant="strong">{v.itemLabel || options[v.itemId]?.label || t("labels.print.loadingItem")}</ZHDataValue> },
      { key: "variant", header: t("labels.print.variant"), render: v => {
        const i = fields.findIndex(f => f.key === v.key);
        // Pertinent only: a product without active variants (once loaded) and no explicit reference shows no selector.
        const variant = !(options[v.itemId] && !options[v.itemId].variants.length && !values[i]?.variantId);
        return <div className="lbl-summary">
          {variant && <ZhSelect aria-label={t("labels.print.variant")} {...register(`rows.${i}.variantId`)} disabled={busy}>
            <option value="">{t("labels.print.defaultVariant")}</option>
            {referenceOptions(values[i]?.variantId, options[v.itemId]?.variants)}
          </ZhSelect>}
        </div>;
      } },
      { key: "presentation", header: t("labels.print.presentation"), render: v => {
        const i = fields.findIndex(f => f.key === v.key);
        return <>
          <ZhSelect aria-label={t("labels.print.presentation")} {...register(`rows.${i}.packagingLevelId`)} disabled={busy}>
            <option value="">{t("labels.print.defaultPresentation")}</option>
            {referenceOptions(values[i]?.packagingLevelId, options[v.itemId]?.levels)}
          </ZhSelect>
        </>;
      } },
      { key: "copies", header: t("labels.print.copies"), render: v => {
        const i = fields.findIndex(f => f.key === v.key);
        return <div className="lbl-summary lbl-copies">
          <ZHField density="compact" error={errors.rows?.[i]?.copies?.message}>
            <ZhNumberInput aria-label={t("labels.print.copies")} positiveOnly inputMode="numeric" {...register(`rows.${i}.copies`)} disabled={busy} />
          </ZHField>
        </div>;
      } },
      { key: "actions", header: t("labels.actions"), render: v => {
        const i = fields.findIndex(f => f.key === v.key);
        return <div className="lbl-actions">
            <ZHIconButton icon="library_add" variant="ghost" title={t("labels.print.addPresentations")} disabled={busy || full || !options[v.itemId]?.levels.length} onClick={() => addPresentations(i)} />
            <ZHIconButton icon="delete" variant="danger" title={t("labels.print.removeRow")} disabled={busy} onClick={() => remove(i)} />
        </div>;
      } },
    ] satisfies ZHDataTableColumn<typeof fields[number]>[]).map(column => ({ ...column, render: (v: typeof fields[number]) => <><span className="lbl-mobile-column zh-text-muted zh-text-xs">{column.header}</span>{column.render(v)}</> }))} />
  </>;
}
