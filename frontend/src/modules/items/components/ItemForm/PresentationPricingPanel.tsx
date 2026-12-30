import { useEffect, useState } from "react";
import { useFormContext } from "react-hook-form";
import { Badge } from "../../../../components/PageShell";
import { ZHBtn, ZHField, ZHFormAlert, ZHGrid } from "../../../../components/zh/ZHForm";
import { ZHDataTable, type ZHDataTableColumn } from "../../../../components/zh/ZHDataTable";
import { ZHMoneyValue } from "../../../../components/zh/ZHMoneyValue";
import { ZhDecimalInput, ZhSelect } from "../../../../components/zh/inputs";
import { useUnsavedChangesGuard } from "../../../../hooks/useUnsavedChangesGuard";
import { formatApiRequestError } from "../../../lib/apiError";
import type { CreateItemFormValues } from "../../schemas/createItemSchema";
import {
  buildSimulation,
  usePresentationSimulation,
  withoutGeneralPrice,
  type PresentationOption,
  type PriceEntry,
  type PricingListOption,
} from "./presentationSimulation";
import { originLabel } from "./presentationPricingLabels";
import { PresentationSimulationPanel } from "./PresentationSimulationPanel";

export type PriceTarget = { presentationId: string; priceListId: string | null };

type Props = {
  t: (key: string, fallback?: string) => string;
  /** undefined = ítem en creación: los precios se aplican al borrador del formulario. */
  itemId?: string;
  presentations: PresentationOption[];
  /** Listas del ítem que el usuario puede ver. */
  lists: PricingListOption[];
  entries: PriceEntry[];
  disabled: boolean;
  /** Permisos de las operaciones sobre precios de listas; el general solo exige editar el ítem. */
  listPermissions: { create: boolean; update: boolean; remove: boolean };
  onSave: (target: PriceTarget, price: number, entry: PriceEntry | undefined) => Promise<void> | void;
  /** Desactiva (o quita del borrador) y reactiva. */
  onSetActive: (entry: PriceEntry, active: boolean) => Promise<void> | void;
  onEditingChange?: (editing: boolean) => void;
};

type Row = { key: string; list: PricingListOption | null; entry: PriceEntry | undefined };

const toNumber = (value: unknown): number | null =>
  value === "" || value == null || !Number.isFinite(Number(value)) ? null : Number(value);

export function PresentationPricingPanel({
  t, itemId, presentations, lists, entries, disabled, listPermissions, onSave, onSetActive, onEditingChange,
}: Props) {
  const { watch } = useFormContext<CreateItemFormValues>();
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [editing, setEditing] = useState<{ priceListId: string | null; value: string; initial: string } | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const presentation = presentations.find((p) => p.id === selectedId) ?? presentations[0];
  // Quitar la presentación o la lista que se editaba cierra su editor.
  const editor =
    editing && !presentation.isBase && presentation.id === selectedId &&
    (editing.priceListId === null || lists.some((l) => l.id === editing.priceListId))
      ? editing
      : null;
  const isEditing = editor !== null;
  useUnsavedChangesGuard(isEditing && editor.value !== editor.initial);
  useEffect(() => onEditingChange?.(isEditing), [isEditing, onEditingChange]);

  const pendingPrice = editor ? toNumber(editor.value) : null;
  const call = buildSimulation({
    itemId,
    sale: {
      basePrice: toNumber(watch("baseSalePrice")),
      maxDiscountPercent: toNumber(watch("saleConfig.maxDiscountPercent")),
      vatCode: watch("taxConfig.saleVatCode") ?? "",
      iceCode: watch("taxConfig.exciseTaxCode")?.trim() || null,
      irbpnrCode: watch("taxConfig.irbpnrCode")?.trim() || null,
    },
    presentation,
    lists,
    entries,
    pending: editor && pendingPrice !== null ? { priceListId: editor.priceListId, price: pendingPrice } : null,
  });
  const simulation = usePresentationSimulation(call);
  const general = simulation.result?.find((r) => r.priceListId === null);
  // Con precio general en uso, el proporcional es otra consulta: nunca se calcula en el cliente.
  const usesGeneralPrice = general?.presentation.origin === "GeneralPresentationPrice";
  const proportionalCall = usePresentationSimulation(
    call && usesGeneralPrice ? withoutGeneralPrice(call) : null,
  );
  const proportional = usesGeneralPrice
    ? proportionalCall.result?.find((r) => r.priceListId === null)
    : general;

  const rows: Row[] = [null, ...lists].map((list) => ({
    key: list?.id ?? "general",
    list,
    entry: entries.find((e) => e.presentationId === presentation.id && e.priceListId === (list?.id ?? null)),
  }));

  const run = async (action: () => Promise<void> | void) => {
    setBusy(true);
    setError(null);
    try {
      await action();
      setEditing(null);
    } catch (err) {
      setError(
        formatApiRequestError(err, {
          generic: t("items.commercial.saveError", "No se pudo guardar el precio de la presentación."),
        }),
      );
    } finally {
      setBusy(false);
    }
  };

  const save = (row: Row) => {
    if (!editor || presentation.id === null) return;
    if (pendingPrice === null || pendingPrice < 0) {
      setError(t("items.commercial.priceRequired", "Ingrese un precio mayor o igual a cero."));
      return;
    }
    const target = { presentationId: presentation.id, priceListId: row.list?.id ?? null };
    void run(() => onSave(target, pendingPrice, row.entry));
  };

  const startEdit = (row: Row) => {
    const value = row.entry ? String(row.entry.price) : "";
    setSelectedId(presentation.id);
    setEditing({ priceListId: row.list?.id ?? null, value, initial: value });
    setError(null);
  };

  const stateBadge = ({ entry }: Row) => {
    if (presentation.isBase) return <Badge variant="gray" label={t("items.commercial.state.base", "Precio base")} />;
    if (!entry) return <Badge variant="gray" label={t("items.commercial.state.automatic", "Automático")} />;
    return entry.isActive
      ? <Badge variant="green" label={entry.price === 0
          ? t("items.commercial.state.zero", "Independiente: precio cero")
          : t("items.commercial.state.active", "Independiente")} />
      : <Badge variant="orange" label={t("items.commercial.state.inactive", "Desactivado")} />;
  };

  const resultCell = ({ list }: Row) => {
    if (list && !list.inForce) return t("items.commercial.notInForce", "Fuera de vigencia");
    if (simulation.status === "calculating") return t("items.commercial.calculating", "Calculando…");
    const row = simulation.result?.find((r) => r.priceListId === (list?.id ?? null));
    if (!row) return "—";
    return (
      <>
        <ZHMoneyValue value={row.presentation.normal.netPrice} precision="salesUnitPrice"
          currencySymbol={`${row.currencyCode} `} align="start" emphasis="strong" />
        <span className="zh-field-hint items-commercial__origin">{originLabel(t, row.presentation.origin)}</span>
      </>
    );
  };

  const can = (row: Row, action: keyof Props["listPermissions"]) => row.list === null || listPermissions[action];
  const actions = (row: Row) => {
    if (editor && editor.priceListId === (row.list?.id ?? null))
      return (
        <div className="items-row-actions">
          <ZHBtn type="button" variant="primary" size="sm" disabled={busy} onClick={() => save(row)}>
            {itemId ? t("common.save", "Guardar") : t("items.packaging.apply", "Aplicar")}
          </ZHBtn>
          <ZHBtn type="button" variant="ghost" size="sm" disabled={busy}
            onClick={() => { setEditing(null); setError(null); }}>
            {t("common.cancel", "Cancelar")}
          </ZHBtn>
        </div>
      );
    const blocked = disabled || busy || isEditing;
    const { entry } = row;
    return (
      <div className="items-row-actions">
        {can(row, entry ? "update" : "create") && (
          <ZHBtn type="button" variant="ghost" size="sm" disabled={blocked} onClick={() => startEdit(row)}>
            {entry ? t("common.edit", "Editar") : t("items.commercial.configure", "Configurar precio")}
          </ZHBtn>
        )}
        {entry && can(row, entry.isActive ? "remove" : "update") && (
          <ZHBtn type="button" variant="ghost" size="sm" disabled={blocked}
            onClick={() => void run(() => onSetActive(entry, !entry.isActive))}>
            {!entry.isActive ? t("items.commercial.enable", "Reactivar")
              : itemId ? t("common.deactivate", "Desactivar") : t("common.remove", "Quitar")}
          </ZHBtn>
        )}
      </div>
    );
  };

  const columns: ZHDataTableColumn<Row>[] = [
    { key: "list", header: t("items.commercial.col.list", "Lista"),
      render: (r) => r.list?.name ?? t("items.commercial.general", "Sin lista (precio general)") },
    { key: "state", header: t("items.commercial.col.state", "Estado"), render: stateBadge },
    ...(presentation.isBase ? [] : [{
      key: "price",
      header: t("items.commercial.col.price", "Precio independiente"),
      render: (r: Row) =>
        editor && editor.priceListId === (r.list?.id ?? null) ? (
          <>
          <ZhDecimalInput
            density="compact"
            precision="salesUnitPrice"
            positiveOnly
            autoFocus
            aria-label={`${t("items.commercial.col.price", "Precio independiente")}: ${r.list?.name ?? t("items.commercial.general", "Sin lista (precio general)")}`}
            value={editor.value}
            disabled={busy}
            onChange={(e) => setEditing({ ...editor, value: e.target.value })}
            onKeyDown={(e) => {
              if (e.key !== "Enter") return;
              e.preventDefault();
              save(r);
            }}
          />
          {r.entry && String(r.entry.price) !== editor.initial && (
            <span className="zh-field-hint zh-field-hint--warning items-commercial__origin">
              {t("items.commercial.savedValue", "Valor guardado ahora: {{price}}").replace("{{price}}", String(r.entry.price))}
            </span>
          )}
          </>
        ) : r.entry ? (
          <ZHMoneyValue value={r.entry.price} precision="salesUnitPrice" currencySymbol="" align="start" />
        ) : "—",
    }]),
    { key: "result", header: t("items.commercial.col.result", "Precio neto resultante"), render: resultCell },
    ...(presentation.isBase || disabled ? [] : [{
      key: "actions", header: t("common.actions", "Acciones"), align: "right" as const, render: actions,
    }]),
  ];

  return (
    <div className="items-commercial__block">
      <ZHGrid cols={2}>
        <ZHField label={t("items.commercial.presentation", "Presentación")}>
          <ZhSelect value={presentation.id ?? ""} disabled={isEditing || busy}
            onChange={(e) => { setSelectedId(e.target.value || null); setError(null); }}>
            {presentations.map((p) => (
              <option key={p.id ?? ""} value={p.id ?? ""}>{`${p.name} (×${p.factor})`}</option>
            ))}
          </ZhSelect>
        </ZHField>
        <div className="items-metric-card items-metric-card--small">
          <span className="items-metric-card__label">
            {t("items.commercial.proportional", "Precio proporcional al precio base")}
          </span>
          <strong className="items-metric-card__value">
            {proportional ? (
              <ZHMoneyValue value={proportional.presentation.normal.netPrice} precision="salesUnitPrice"
                currencySymbol={`${proportional.currencyCode} `} align="start" />
            ) : "—"}
          </strong>
        </div>
      </ZHGrid>
      <p className="zh-field-hint items-commercial__hint">
        {presentation.isBase
          ? t("items.commercial.baseHint", "La presentación base usa el precio del ítem y las reglas de sus listas; no admite un precio independiente.")
          : t("items.commercial.hint", "Precios netos de la presentación completa. Automático: sin precio independiente, se aplican las reglas de listas, el precio general o el proporcional. Cero es un precio válido.")}
      </p>
      {!call && (
        <ZHFormAlert type="attention"
          message={t("items.commercial.needsPrice", "Ingrese el precio de venta y el IVA de venta para consultar los precios resultantes.")} />
      )}
      {simulation.status === "error" && <ZHFormAlert type="error" message={simulation.error} />}
      {error && <ZHFormAlert type="error" message={error} />}
      <div className="items-commercial__table">
        <ZHDataTable columns={columns} rows={rows} rowKey={(r) => r.key} tableClassName="table--compact" />
      </div>
      <PresentationSimulationPanel t={t} call={call} rows={simulation.result} lists={lists} />
    </div>
  );
}
