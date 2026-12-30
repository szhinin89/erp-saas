import { useCallback, useEffect, useRef, useState } from "react";
import { useFieldArray, useFormContext, useWatch } from "react-hook-form";
import { ZHBtn, ZHField } from "../../../../components/zh/ZHForm";
import { ZHLineCard } from "../../../../components/zh/ZHLineCard";
import { ZHMoneyValue } from "../../../../components/zh/ZHMoneyValue";
import { ZHRowDeleteAction } from "../../../../components/zh/ZHRowDeleteAction";
import {
  ZhDecimalInput,
  ZhSelect,
  ZhTextInput,
  ZhWarehouseSelector,
} from "../../../../components/zh/inputs";
import { useI18n } from "../../../../i18n/i18n";
import type { WarehouseDto } from "../../../inventory/facades/warehouseLookupFacade";
import type { InvoiceItemSearchResultDto } from "../../api/invoiceItemSearchService";
import { SalesItemSearchResultsGrid } from "../../components/SalesItemSearchResultsGrid";
import {
  salesOrderService,
  type SalesOrderCalculatedLineDto,
} from "../api/salesOrderService";
import {
  salesOrderPresentationName,
  salesOrderTaxLabel,
  type SalesOrderFormValues,
  type SalesOrderLineValues,
} from "../schemas/salesOrderSchema";
import { useSalesOrderStock, type SalesOrderStockState } from "../hooks/useSalesOrderStock";
import { SalesOrderStockValue } from "./SalesOrderStockValue";

interface Props {
  warehouses: WarehouseDto[];
  searchWarehouseId: string;
  onSearchWarehouseChange: (id: string) => void;
  onAddItem: (item: InvoiceItemSearchResultDto) => Promise<void>;
  /** Solo quien puede crear o editar pedidos busca ítems. */
  canSearch: boolean;
  onChangePresentation: (index: number, packagingLevelId: string) => Promise<void>;
  disabled: boolean;
  /** Cálculo vigente del servidor, en el orden de las líneas; sin él no se muestran importes. */
  calculated: SalesOrderCalculatedLineDto[] | null;
}

/** Líneas del pedido: buscador de ítems de Ventas y edición comercial de cada línea. */
export function SalesOrderLinesEditor(props: Props) {
  const { t } = useI18n();
  const {
    control,
    formState: { errors },
  } = useFormContext<SalesOrderFormValues>();
  const { fields, remove } = useFieldArray({ control, name: "lines", keyName: "fieldKey" });
  const lines = useWatch({ control, name: "lines" }) ?? [];
  const stock = useSalesOrderStock(lines);

  return (
    <div className="zh-stack">
      {props.canSearch ? <ItemSearch {...props} /> : null}
      {typeof errors.lines?.message === "string" ? (
        <p className="zh-field-hint zh-field-hint--error" role="alert">
          {errors.lines.message}
        </p>
      ) : null}
      {fields.length === 0 ? (
        <p className="zh-inline-empty">{t("sales.orders.lines.empty")}</p>
      ) : (
        <div className="so-lines">
          <div className="so-lines__header zh-summary-grid__label" aria-hidden="true">
            <span>{t("sales.orders.lines.number")}</span>
            <span>{t("sales.orders.lines.item")}</span>
            <span>{t("sales.orders.lines.presentation")}</span>
            <span className="so-lines__num">{t("sales.orders.lines.quantity")}</span>
            <span className="so-lines__num">{t("sales.orders.lines.unitPrice")}</span>
            <span className="so-lines__num">{t("sales.orders.lines.discount")}</span>
            <span className="so-lines__num">{t("sales.orders.lines.total")}</span>
            <span />
          </div>
          {fields.map((field, index) => (
            <LineRow
              key={field.fieldKey}
              index={index}
              line={lines[index] ?? field}
              calculated={props.calculated?.[index] ?? null}
              stock={stock(index)}
              warehouses={props.warehouses}
              disabled={props.disabled}
              onChangePresentation={props.onChangePresentation}
              onRemove={() => remove(index)}
            />
          ))}
        </div>
      )}
    </div>
  );
}

function ItemSearch({
  warehouses,
  searchWarehouseId,
  onSearchWarehouseChange,
  onAddItem,
  disabled,
}: Props) {
  const { t } = useI18n();
  const customerId = useWatch<SalesOrderFormValues, "customerId">({ name: "customerId" });
  const [query, setQuery] = useState("");
  const [results, setResults] = useState<InvoiceItemSearchResultDto[]>([]);
  const [focusIdx, setFocusIdx] = useState(-1);
  const [loading, setLoading] = useState(false);
  const [failed, setFailed] = useState(false);
  const [added, setAdded] = useState(0);
  const inputRef = useRef<HTMLInputElement>(null);
  const timer = useRef<ReturnType<typeof setTimeout>>(undefined);
  const version = useRef(0);
  const invalidate = useCallback(() => ++version.current, []);

  /** Solo la última solicitud vigente aplica y devuelve su resultado. */
  const search = useCallback(
    async (term: string): Promise<InvoiceItemSearchResultDto[]> => {
      const request = invalidate();
      setLoading(true);
      try {
        const found = await salesOrderService.searchItems({
          q: term,
          warehouseId: searchWarehouseId || undefined,
          pageSize: 10,
          customerId: customerId || undefined,
        });
        if (request !== version.current) return [];
        setResults(found);
        return found;
      } catch {
        if (request === version.current) {
          setResults([]);
          setFailed(true);
        }
        return [];
      } finally {
        if (request === version.current) setLoading(false);
      }
    },
    [customerId, invalidate, searchWarehouseId],
  );

  useEffect(() => {
    const term = query.trim();
    invalidate();
    setFocusIdx(-1);
    setFailed(false);
    if (term.length < 2) {
      setResults([]);
      setLoading(false);
      return;
    }
    setLoading(true);
    timer.current = setTimeout(() => void search(term), 300);
    return () => {
      clearTimeout(timer.current);
      invalidate();
    };
  }, [query, search, invalidate]);

  // Mientras se resuelve el precio el buscador está deshabilitado y pierde el foco: se devuelve al
  // terminar para poder leer el siguiente código.
  useEffect(() => {
    if (added > 0) inputRef.current?.focus();
  }, [added]);

  const select = (item: InvoiceItemSearchResultDto) => {
    setQuery("");
    setResults([]);
    void onAddItem(item).finally(() => setAdded((n) => n + 1));
  };

  const onKeyDown = (event: React.KeyboardEvent) => {
    if (event.key === "Escape") setQuery("");
    if (event.key === "ArrowDown" || event.key === "ArrowUp") {
      event.preventDefault();
      const step = event.key === "ArrowDown" ? 1 : -1;
      setFocusIdx((i) => Math.max(0, Math.min(i + step, results.length - 1)));
    }
    if (event.key === "Enter") {
      event.preventDefault();
      if (loading) {
        // Un lector envía Enter antes de que termine la espera: se busca de inmediato ese código.
        clearTimeout(timer.current);
        void search(query.trim()).then(([first]) => first && select(first));
        return;
      }
      const chosen = results[focusIdx] ?? results[0];
      if (chosen) select(chosen);
    }
  };

  const open = query.trim().length >= 2;
  return (
    <div className="sf-searchbar so-searchbar">
      <div className="sf-searchbar__input-wrap">
        <span className="material-symbols-outlined sf-searchbar__icon" aria-hidden="true">
          barcode_scanner
        </span>
        <ZhTextInput
          ref={inputRef}
          className="sf-searchbar__input"
          aria-label={t("sales.orders.lines.search")}
          placeholder={t("sales.orders.lines.searchPlaceholder")}
          value={query}
          disabled={disabled}
          onChange={(event) => setQuery(event.target.value)}
          onKeyDown={onKeyDown}
        />
        {open ? (
          <div className="sf-search-dropdown">
            {loading ? (
              <div className="sf-search-loading" role="status">
                <span className="sf-search-spinner" />
                <span>{t("common.loading")}</span>
              </div>
            ) : results.length === 0 ? (
              <div className="zh-inline-empty" role="status">
                {t(failed ? "sales.orders.lines.searchError" : "sales.orders.lines.noResults")}
              </div>
            ) : (
              <SalesItemSearchResultsGrid
                results={results}
                searchTerm={query}
                focusIndex={focusIdx}
                onAdd={select}
                onHoverIndex={setFocusIdx}
                registerResultRef={() => undefined}
              />
            )}
          </div>
        ) : null}
      </div>
      <ZhWarehouseSelector
        value={searchWarehouseId || null}
        onChange={onSearchWarehouseChange}
        fallbackWarehouses={warehouses}
        disabled={disabled}
        placeholder={t("sales.orders.lines.warehousePlaceholder")}
      />
    </div>
  );
}

function LineRow({
  index,
  line,
  calculated,
  stock,
  warehouses,
  disabled,
  onRemove,
  onChangePresentation,
}: {
  index: number;
  line: SalesOrderLineValues;
  calculated: SalesOrderCalculatedLineDto | null;
  stock: SalesOrderStockState;
  warehouses: WarehouseDto[];
  disabled: boolean;
  onRemove: () => void;
  onChangePresentation: Props["onChangePresentation"];
}) {
  const { t } = useI18n();
  const {
    register,
    formState: { errors },
  } = useFormContext<SalesOrderFormValues>();
  const lineErrors = errors.lines?.[index];
  // Observación bajo demanda; un texto existente queda siempre a la vista.
  const [notesRequested, setNotesRequested] = useState(false);
  const showNotes = notesRequested || !!line.notes || !!lineErrors?.notes;
  const lineName = `${t("sales.orders.lines.line")} ${index + 1}`;
  const controlName = (key: string) => `${t(key)}, ${lineName.toLowerCase()}`;
  const alternatives = line.packagingLevels.filter(
    (p) => p.baseQuantity !== 1 || p.id === line.packagingLevelId,
  );
  const baseName = salesOrderPresentationName(
    { packagingLevelId: null, uomCode: line.baseUomCode },
    line.packagingLevels,
    line.baseUomLabel ?? line.baseUomCode,
  );


  return (
    <ZHLineCard className="so-line">
      <div className="so-line__grid" role="group" aria-label={`${lineName}: ${line.description}`}>
        <span className="so-line__index zh-text-muted">{index + 1}</span>
        <div className="so-line__product">
          <strong className="so-line__title">{line.description}</strong>
          <div className="so-line__meta">
            {line.participatesInInventory ? (
              <ZHField
                className="so-line__warehouse"
                density="compact"
                fieldError={lineErrors?.warehouseId?.message}
              >
                <ZhSelect
                  aria-label={controlName("sales.orders.lines.warehouse")}
                  aria-required="true"
                  disabled={disabled}
                  {...register(`lines.${index}.warehouseId`)}
                >
                  <option value="">{t("sales.orders.lines.warehousePlaceholder")}</option>
                  {warehouses.map((w) => (
                    <option key={w.id} value={w.id}>
                      {w.name}
                    </option>
                  ))}
                </ZhSelect>
              </ZHField>
            ) : (
              <span className="zh-text-muted">{t("sales.orders.lines.service")}</span>
            )}
            <SalesOrderStockValue
              stock={stock}
              presentationName={
                line.packagingLevels.find((p) => p.id === line.packagingLevelId)?.name ?? baseName
              }
              baseName={baseName}
            />
            {showNotes ? null : (
              <ZHBtn
                type="button"
                variant="ghost"
                size="xs"
                icon="add"
                aria-label={controlName("sales.orders.lines.addNotes")}
                disabled={disabled}
                onClick={() => setNotesRequested(true)}
              >
                {t("sales.orders.lines.addNotes")}
              </ZHBtn>
            )}
          </div>
        </div>
        <ZHField
          className="so-line__presentation"
          density="compact"
          label={t("sales.orders.lines.presentation")}
        >
          {alternatives.length > 0 ? (
            <ZhSelect
              aria-label={controlName("sales.orders.lines.presentation")}
              value={line.packagingLevelId ?? ""}
              disabled={disabled}
              onChange={(event) => void onChangePresentation(index, event.target.value)}
            >
              <option value="">{baseName}</option>
              {alternatives.map((p) => (
                <option key={p.id} value={p.id}>
                  {p.name}
                </option>
              ))}
            </ZhSelect>
          ) : (
            <span className="zh-readonly-text">{baseName}</span>
          )}
        </ZHField>
        <ZHField
          className="so-line__quantity"
          density="compact"
          label={t("sales.orders.lines.quantity")}
          fieldError={lineErrors?.quantity?.message}
        >
          <ZhDecimalInput
            aria-label={controlName("sales.orders.lines.quantity")}
            precision="quantity"
            positiveOnly
            disabled={disabled}
            {...register(`lines.${index}.quantity`)}
          />
        </ZHField>
        <ZHField
          className="so-line__price"
          density="compact"
          label={t("sales.orders.lines.unitPrice")}
          fieldError={lineErrors?.unitPrice?.message}
        >
          <ZhDecimalInput
            aria-label={controlName("sales.orders.lines.unitPrice")}
            precision="salesUnitPrice"
            positiveOnly
            disabled={disabled}
            {...register(`lines.${index}.unitPrice`)}
          />
        </ZHField>
        <ZHField
          className="so-line__discount"
          density="compact"
          label={t("sales.orders.lines.discount")}
          fieldError={lineErrors?.discountPct?.message}
        >
          <ZhDecimalInput
            aria-label={controlName("sales.orders.lines.discount")}
            precision="percentage"
            positiveOnly
            disabled={disabled}
            {...register(`lines.${index}.discountPct`)}
          />
        </ZHField>
        <span className="so-line__total">
          <span className="so-line__total-label zh-text-muted">
            {t("sales.orders.lines.total")}
          </span>
          {calculated ? (
            <>
              <ZHMoneyValue
                precision="exactAmount"
                value={calculated.taxInclusiveTotal}
                emphasis="strong"
              />
              {calculated.taxes.map((tax) => (
                <span className="so-line__tax zh-text-muted" key={tax.taxCode}>
                  {salesOrderTaxLabel(tax, t)}{" "}
                  <ZHMoneyValue precision="exactAmount" value={tax.taxAmount} emphasis="muted" />
                </span>
              ))}
            </>
          ) : (
            <span className="zh-text-muted">—</span>
          )}
        </span>
        <ZHRowDeleteAction
          className="so-line__delete"
          compact
          showText={false}
          title={t("sales.orders.lines.remove")}
          ariaLabel={`${t("sales.orders.lines.remove")} ${index + 1}`}
          disabled={disabled}
          onClick={onRemove}
        />
        {showNotes ? (
          <ZHField
            className="so-line__notes"
            density="compact"
            fieldError={lineErrors?.notes?.message}
          >
            <ZhTextInput
              className="zh-input"
              aria-label={controlName("sales.orders.lines.notes")}
              placeholder={t("sales.orders.lines.notes")}
              maxLength={500}
              autoFocus={notesRequested}
              disabled={disabled}
              {...register(`lines.${index}.notes`)}
            />
          </ZHField>
        ) : null}
      </div>
    </ZHLineCard>
  );
}
