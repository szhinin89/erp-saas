import { useEffect, useState, type ReactNode } from "react";
import { useFormContext } from "react-hook-form";
import { ZHBtn, ZHFormAlert } from "../../../../components/zh/ZHForm";
import { ZHDataTable, type ZHDataTableColumn } from "../../../../components/zh/ZHDataTable";
import { ZHMoneyValue } from "../../../../components/zh/ZHMoneyValue";
import { ZHToggleTile } from "../../../../components/zh/ZHToggleTile";
import { ZhDecimalInput, ZhSelect } from "../../../../components/zh/inputs";
import { usePrecisionDecimals } from "../../../../hooks/usePrecisionPolicy";
import { useUnsavedChangesGuard } from "../../../../hooks/useUnsavedChangesGuard";
import { formatMoney } from "../../../../lib/sanitizers";
import { formatApiRequestError } from "../../../lib/apiError";
import type { CreateItemFormValues } from "../../schemas/createItemSchema";
import {
  buildSimulation,
  usePresentationSimulation,
  type PresentationOption,
  type PriceEntry,
  type PricingListOption,
} from "./presentationSimulation";
import { RetryAlert } from "./RetryAlert";

export type PriceTarget = { presentationId: string; priceListId: string | null };

type Props = {
  t: (key: string, fallback?: string) => string;
  /** undefined = ítem en creación: los precios se aplican al borrador del formulario. */
  itemId?: string;
  title: string;
  presentation: PresentationOption;
  /** Listas asignadas al ítem que el usuario puede ver. */
  lists: PricingListOption[];
  entries: PriceEntry[];
  /** Moneda de los precios sin lista. */
  currencyCode: string;
  disabled: boolean;
  /** Permisos de las operaciones sobre precios de listas; el general solo exige editar el ítem. */
  listPermissions: { create: boolean; update: boolean; remove: boolean };
  onSave: (target: PriceTarget, price: number, entry: PriceEntry | undefined) => Promise<void> | void;
  /** Vuelve al precio automático: desactiva el independiente (o lo quita del borrador). */
  onDeactivate: (entry: PriceEntry) => Promise<void> | void;
  onPendingChange: (pending: boolean) => void;
  /** Fila que recibe la modalidad y el precio general, y debajo rentabilidad y listas. */
  layout: (fields: { mode: ReactNode; price: ReactNode }, detail: ReactNode) => ReactNode;
};

type Mode = "auto" | "own";
type Row = { key: string; list: PricingListOption | null; entry: PriceEntry | undefined };
type Edit = { mode: Mode; value: string };

const GENERAL = "general";

const toNumber = (value: unknown): number | null =>
  value === "" || value == null || !Number.isFinite(Number(value)) ? null : Number(value);

/** Detalle comercial de una presentación: precio general, rentabilidad y precios en las listas del ítem. */
export function PresentationPricingPanel({
  t, itemId, title, presentation, lists, entries, currencyCode, disabled, listPermissions,
  onSave, onDeactivate, onPendingChange, layout,
}: Props) {
  const { watch } = useFormContext<CreateItemFormValues>();
  const percentageDecimals = usePrecisionDecimals("percentage");
  const [edits, setEdits] = useState<Record<string, Edit>>({});
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [busy, setBusy] = useState(false);

  const rows: Row[] = [null, ...lists].map((list) => ({
    key: list?.id ?? GENERAL,
    list,
    entry: entries.find((e) => e.presentationId === presentation.id && e.priceListId === (list?.id ?? null)),
  }));
  const savedMode = ({ entry }: Row): Mode => (entry?.isActive ? "own" : "auto");
  const editOf = (row: Row): Edit =>
    edits[row.key] ?? { mode: savedMode(row), value: row.entry?.isActive ? String(row.entry.price) : "" };
  /** Solo un precio guardado (o en el borrador) de una presentación distinta de la base se puede configurar. */
  const configurable = !presentation.isBase && presentation.id !== null;
  const isChanged = (row: Row) => {
    const { mode, value } = editOf(row);
    return configurable &&
      (mode !== savedMode(row) || (mode === "own" && toNumber(value) !== row.entry?.price));
  };
  const changed = rows.filter(isChanged);
  const isEditing = changed.length > 0;
  useUnsavedChangesGuard(isEditing);
  useEffect(() => {
    onPendingChange(isEditing);
    return () => onPendingChange(false);
  }, [isEditing, onPendingChange]);

  const basePrice = toNumber(watch("baseSalePrice"));
  const vatCode = watch("taxConfig.saleVatCode") ?? "";
  const pending = changed.map((row) => {
    const { mode, value } = editOf(row);
    return { priceListId: row.list?.id ?? null, mode, price: mode === "own" ? toNumber(value) : null };
  });
  // Un precio a medio escribir no tiene rentabilidad que consultar.
  const incomplete = !(presentation.factor > 0) || pending.some((p) => p.mode === "own" && p.price === null);
  const simulation = usePresentationSimulation(
    incomplete
      ? null
      : buildSimulation({
          itemId,
          sale: {
            basePrice,
            maxDiscountPercent: toNumber(watch("saleConfig.maxDiscountPercent")),
            vatCode,
            iceCode: watch("taxConfig.exciseTaxCode")?.trim() || null,
            irbpnrCode: watch("taxConfig.irbpnrCode")?.trim() || null,
          },
          presentation,
          lists,
          entries,
          pending: pending.map(({ priceListId, price }) => ({ priceListId, price })),
        }),
  );
  const resultOf = (row: Row) =>
    simulation.result?.find((r) => r.priceListId === (row.list?.id ?? null))?.presentation;

  const without = <T,>(all: Record<string, T>, key: string) =>
    Object.fromEntries(Object.entries(all).filter(([k]) => k !== key)) as Record<string, T>;
  const discard = (key: string) => {
    setEdits((all) => without(all, key));
    setErrors((all) => without(all, key));
  };
  const setMode = (row: Row, mode: Mode) => {
    if (mode === editOf(row).mode) return;
    if (mode === savedMode(row)) return discard(row.key);
    const current = resultOf(row)?.normal.netPrice;
    setEdits((all) => ({
      ...all,
      [row.key]: { mode, value: mode === "own" && current !== undefined ? String(current) : "" },
    }));
  };

  const save = async (row: Row) => {
    if (busy || presentation.id === null || !isChanged(row)) return;
    const { mode, value } = editOf(row);
    const price = toNumber(value);
    if (mode === "own" && (price === null || price < 0)) {
      setErrors((all) => ({
        ...all, [row.key]: t("items.commercial.priceRequired", "Ingrese un precio mayor o igual a cero."),
      }));
      return;
    }
    setBusy(true);
    setErrors((all) => without(all, row.key));
    try {
      if (mode === "own")
        await onSave({ presentationId: presentation.id, priceListId: row.list?.id ?? null }, price!, row.entry);
      else if (row.entry) await onDeactivate(row.entry);
      discard(row.key);
    } catch (err) {
      const text = formatApiRequestError(err, {
        generic: t("items.commercial.saveError", "No se pudo guardar el precio de la presentación."),
      });
      setErrors((all) => ({ ...all, [row.key]: text }));
    } finally {
      setBusy(false);
    }
  };

  const allows = ({ list, entry }: Row, mode: Mode) =>
    list === null || (mode === "own"
      ? (entry ? listPermissions.update : listPermissions.create)
      : !entry?.isActive || listPermissions.remove);
  const canChangeMode = (row: Row) =>
    configurable && !disabled && allows(row, editOf(row).mode === "own" ? "auto" : "own");

  const automaticLabel = t("items.commercial.state.automatic", "Automático");
  const ownLabel = t("items.commercial.state.own", "Precio propio");
  const salePriceLabel = t("items.commercial.salePrice", "Precio de venta sin IVA");

  const priceControl = (row: Row) => {
    const { mode, value } = editOf(row);
    const currency = `${row.list?.currencyCode ?? currencyCode} `;
    if (mode === "own" && configurable && !disabled && allows(row, "own"))
      return (
        <ZhDecimalInput
          density="compact"
          precision="salesUnitPrice"
          positiveOnly
          aria-label={row.list ? `${salePriceLabel}: ${row.list.name}` : salePriceLabel}
          value={value}
          disabled={busy}
          onChange={(e) => {
            const next = e.target.value;
            setEdits((all) => ({ ...all, [row.key]: { mode: "own", value: next } }));
          }}
          onKeyDown={(e) => {
            // Enter guarda este precio; no debe enviar el formulario del ítem.
            if (e.key !== "Enter") return;
            e.preventDefault();
            void save(row);
          }}
        />
      );
    if (mode === "own")
      return <ZHMoneyValue value={toNumber(value)} precision="salesUnitPrice" currencySymbol={currency} align="start" emphasis="strong" />;
    if (row.list && !row.list.inForce) return t("items.commercial.notInForce", "Fuera de vigencia");
    if (simulation.status === "calculating") return t("items.commercial.calculating", "Calculando…");
    return (
      <ZHMoneyValue value={resultOf(row)?.normal.netPrice} precision="salesUnitPrice" currencySymbol={currency} align="start" emphasis="strong" />
    );
  };

  const feedback = (row: Row) => {
    const saved = row.entry?.isActive ? row.entry.price : null;
    return (
      <>
        {errors[row.key] && <p className="zh-field-hint zh-field-hint--error" role="alert">{errors[row.key]}</p>}
        {errors[row.key] && saved !== null && editOf(row).mode === "own" && (
          <p className="zh-field-hint zh-field-hint--warning">
            {t("items.commercial.savedValue", "Valor guardado ahora: {{price}}").replace("{{price}}", String(saved))}
          </p>
        )}
      </>
    );
  };

  const actions = (row: Row) =>
    isChanged(row) && (
      <div className="items-row-actions">
        <ZHBtn type="button" variant="primary" size="sm" disabled={busy} onClick={() => void save(row)}>
          {itemId ? t("items.commercial.savePrice", "Guardar precio") : t("items.commercial.applyPrice", "Aplicar precio")}
        </ZHBtn>
        <ZHBtn type="button" variant="ghost" size="sm" disabled={busy} onClick={() => discard(row.key)}>
          {t("items.commercial.discardPrice", "Descartar")}
        </ZHBtn>
      </div>
    );

  const columns: ZHDataTableColumn<Row>[] = [
    { key: "list", header: t("items.commercial.col.list", "Lista"), render: (r) => r.list?.name },
    { key: "mode", header: t("items.commercial.col.mode", "Modalidad"),
      render: (r) => canChangeMode(r) ? (
        <ZhSelect value={editOf(r).mode} disabled={busy}
          aria-label={`${t("items.commercial.col.mode", "Modalidad")}: ${r.list?.name}`}
          onChange={(e) => setMode(r, e.target.value as Mode)}>
          <option value="auto">{automaticLabel}</option>
          <option value="own">{ownLabel}</option>
        </ZhSelect>
      ) : editOf(r).mode === "own" ? ownLabel : automaticLabel },
    { key: "price", header: t("items.commercial.col.effective", "Precio efectivo"),
      render: (r) => <>{priceControl(r)}{feedback(r)}</> },
    ...(changed.some((r) => r.list) ? [{
      key: "actions", header: t("common.actions", "Acciones"), align: "right" as const, render: actions,
    }] : []),
  ];

  const generalRow = rows[0];
  const sale = resultOf(generalRow)?.normal;
  const indicators = [
    { key: "cost", label: t("items.commercial.sim.cost", "Costo de presentación"),
      value: sale && sale.cost === null ? t("items.pricing.status.noCost", "Sin costo disponible")
        : <ZHMoneyValue value={sale?.cost} precision="averageCost" currencySymbol={`${currencyCode} `} align="start" /> },
    { key: "profit", label: t("items.commercial.sim.profit", "Utilidad"),
      value: <ZHMoneyValue value={sale?.marginAmount} precision="money" currencySymbol={`${currencyCode} `} align="start" /> },
    { key: "margin", label: t("items.commercial.sim.margin", "Margen"),
      value: sale && sale.marginPercent !== null ? `${formatMoney(sale.marginPercent, percentageDecimals)}%` : "—" },
  ];

  const fields = {
    mode: canChangeMode(generalRow) ? (
      <div className="items-price-mode">
        {(["auto", "own"] as const).map((mode) => (
          <ZHToggleTile key={mode} title={mode === "own" ? ownLabel : automaticLabel}
            active={editOf(generalRow).mode === mode} disabled={busy} onClick={() => setMode(generalRow, mode)} />
        ))}
      </div>
    ) : presentation.isBase ? t("items.commercial.origin.base", "Base")
      : editOf(generalRow).mode === "own" ? ownLabel : automaticLabel,
    price: priceControl(generalRow),
  };

  return layout(fields, (
    <div className="items-commercial" role="group" aria-label={title}>
      <div className="items-commercial__summary">
        {indicators.map((i) => (
          <div key={i.key} className="items-commercial__indicator">
            <span className="zh-field-label">{i.label}</span>
            <span className={`zh-summary-grid__value${(i.key === "profit" || (i.key === "margin" && sale?.marginPercent !== null)) && sale?.marginStatus === "NEGATIVO" ? " items-metric-card__value--error" : ""}`}>
              {i.value}
            </span>
          </div>
        ))}
        <div className="items-commercial__general-actions">
          {feedback(generalRow)}
          {actions(generalRow)}
        </div>
      </div>
      {(basePrice === null || !vatCode) && (
        <ZHFormAlert type="attention"
          message={t("items.commercial.needsPrice", "Ingrese el precio de venta y el IVA de venta para consultar los precios resultantes.")} />
      )}
      {!presentation.isBase && presentation.id === null && (
        <p className="zh-field-hint">
          {t("items.commercial.saveFirst", "Guarde la presentación para asignarle un precio propio.")}
        </p>
      )}
      {simulation.status === "error" && <RetryAlert t={t} message={simulation.error} onRetry={simulation.retry} />}
      {lists.length > 0 && (
        <div className="items-commercial__lists">
          <h5 className="items-metric-group__title">{t("items.commercial.listPrices", "Precios por lista")}</h5>
          <ZHDataTable columns={columns} rows={rows.slice(1)} rowKey={(r) => r.key} tableClassName="table--compact" />
        </div>
      )}
    </div>
  ));
}
