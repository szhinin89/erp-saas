import { useUnsavedChangesGuard } from "../../../../hooks/useUnsavedChangesGuard";
import { ItemCodeConflicts } from "../../../../components/items/ItemCodeConflicts";
import { Fragment, useEffect, useRef, useState } from "react";
import { EmptyState } from "../../../../components/PageShell";
import { ZHBtn } from "../../../../components/zh/ZHForm";
import { ZHDataTable, type ZHDataTableColumn } from "../../../../components/zh/ZHDataTable";
import type {
  ItemUnitConversionDto,
  ItemSubstituteDto,
  ItemPackagingLevelDto,
} from "../../../../types/items";
import {
  PackagingLevelEditRow,
  PackagingLevelsHead,
  PackagingLevelViewRow,
  type PackagingCommercialLayout,
  type PackagingPriceFields,
} from "./PackagingLevelRow";
import {
  buildPackagingPayload,
  emptyPackagingDraft,
  getErrorMessage,
  packagingNameSuggestsMultiplier,
  toPackagingDraft,
  withBaseUnitExclusivity,
  type PackagingLevelDraft,
  type PackagingLevelInput,
  type PackagingLevelRow,
} from "./packagingLevelDraft";

type T = (key: string, fallback?: string) => string;

export type { PackagingLevelInput } from "./packagingLevelDraft";

type PackagingUomOption = { code: string; name: string; abbrev: string | null };

interface BaseSectionProps {
  title: string;
  icon: string;
  emptyMessage: string;
  children: React.ReactNode;
  count: number;
}

function SectionWrapper({
  title,
  icon,
  emptyMessage,
  children,
  count,
}: BaseSectionProps) {
  return (
    <div className="pg-section">
      <div className="pg-section-header">
        <div className="pg-section-header-left">
          <span className="material-symbols-outlined pg-section-icon">
            {icon}
          </span>
          <span className="pg-section-label">
            {title} ({count})
          </span>
        </div>
      </div>
      {count === 0 ? (
        <div className="pg-pad-40">
          <EmptyState message={emptyMessage} />
        </div>
      ) : (
        children
      )}
    </div>
  );
}

export { ImagesSection } from "./ImagesSection";

export function UnitConversionsSection({
  t,
  conversions,
}: {
  t: T;
  conversions: ItemUnitConversionDto[];
}) {
  const active = conversions.filter((c) => c.isActive);
  const columns: ZHDataTableColumn<ItemUnitConversionDto>[] = [
    { key: "from", header: t("items.conversions.col.from", "Desde"), render: (c) => <code title={c.fromUomCode}>{c.fromUomAbbrev}</code> },
    { key: "to", header: t("items.conversions.col.to", "Hacia"), render: (c) => <code title={c.toUomCode}>{c.toUomAbbrev}</code> },
    { key: "factor", header: t("items.conversions.col.factor", "Factor"), render: (c) => c.factor },
  ];
  return (
    <SectionWrapper
      title={t("items.conversions.sectionTitle", "Conversiones de Unidad")}
      icon="swap_horiz"
      emptyMessage={t(
        "items.conversions.empty",
        "No hay conversiones configuradas.",
      )}
      count={active.length}
    >
      <ZHDataTable columns={columns} rows={active} rowKey={(c) => c.id} />
    </SectionWrapper>
  );
}

export function SubstitutesSection({
  t,
  substitutes,
}: {
  t: T;
  substitutes: ItemSubstituteDto[];
}) {
  const active = substitutes.filter((s) => s.isActive);
  const columns: ZHDataTableColumn<ItemSubstituteDto>[] = [
    { key: "itemId", header: t("items.substitutes.col.itemId", "Item Sustituto ID"), render: (s) => <code>{s.substituteItemId.slice(0, 12)}…</code> },
    { key: "priority", header: t("items.substitutes.col.priority", "Prioridad"), render: (s) => s.priority },
    { key: "note", header: t("items.substitutes.col.note", "Nota"), render: (s) => s.note || "—" },
  ];
  return (
    <SectionWrapper
      title={t("items.substitutes.sectionTitle", "Sustitutos")}
      icon="swap_calls"
      emptyMessage={t(
        "items.substitutes.empty",
        "No hay sustitutos configurados.",
      )}
      count={active.length}
    >
      <ZHDataTable columns={columns} rows={active} rowKey={(s) => s.id} />
    </SectionWrapper>
  );
}

export function PackagingLevelsSection({
  t,
  levels,
  uomOptions,
  baseUomCode,
  usedPackagingLevelIds,
  participatesInInventory,
  disabled = false,
  draft = false,
  readOnly = false,
  detailPending = false,
  renderPrice,
  renderCommercial,
  onSave,
  onEditingChange,
}: {
  t: T;
  levels: ItemPackagingLevelDto[];
  uomOptions: PackagingUomOption[];
  baseUomCode: string;
  usedPackagingLevelIds: Set<string>;
  participatesInInventory: boolean;
  disabled?: boolean;
  /** Presentaciones de un ítem en creación: `onSave` las aplica al borrador y sus ids son temporales. */
  draft?: boolean;
  /** Consulta: solo se puede abrir el detalle de una presentación. */
  readOnly?: boolean;
  /** El detalle abierto tiene cambios propios sin guardar. */
  detailPending?: boolean;
  renderPrice?: (level: ItemPackagingLevelDto) => PackagingPriceFields;
  /** Editor comercial de la fila abierta; `level` null = presentación en alta, aún sin guardar. */
  renderCommercial?: (
    level: ItemPackagingLevelDto | null, values: PackagingLevelDraft, layout: PackagingCommercialLayout,
  ) => React.ReactNode;
  onSave: (levels: PackagingLevelInput[]) => Promise<void>;
  /** Informa si hay una presentación en alta o con cambios sin guardar. */
  onEditingChange?: (editing: boolean) => void;
}) {
  const active = levels.filter((l) => l.isActive);
  const persistedLevels = levels.map((l) => l.level);
  const [adding, setAdding] = useState(false);
  const [addDraft, setAddDraft] = useState<PackagingLevelDraft>(
    emptyPackagingDraft,
  );
  const [addError, setAddError] = useState<string | null>(null);
  const [editingId, setEditingId] = useState<string | null>(null);
  const [editDraft, setEditDraft] = useState<PackagingLevelDraft>(
    emptyPackagingDraft,
  );
  const [editError, setEditError] = useState<string | null>(null);
  const [saveError, setSaveError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const editedLevel = active.find((l) => l.id === editingId);
  const editChanged = !readOnly && !!editedLevel && JSON.stringify(editDraft) !== JSON.stringify(toPackagingDraft(editedLevel));
  useUnsavedChangesGuard(!disabled && ((adding && JSON.stringify(addDraft) !== JSON.stringify(emptyPackagingDraft)) || editChanged));
  const isEditing = adding || editChanged;
  useEffect(() => onEditingChange?.(isEditing), [isEditing, onEditingChange]);
  const onlyBaseUnitId =
    active.filter((level) => level.isBaseUnit).length === 1
      ? active.find((level) => level.isBaseUnit)?.id
      : null;

  // Una presentación recién agregada queda abierta para configurar su precio, que exige que ya exista.
  const idsBeforeAdding = useRef<Set<string> | null>(null);
  useEffect(() => {
    const known = idsBeforeAdding.current;
    const added = known && levels.find((l) => l.isActive && !l.isBaseUnit && !known.has(l.id));
    if (!added) return;
    idsBeforeAdding.current = null;
    setEditingId(added.id);
    setEditDraft(toPackagingDraft(added));
    setEditError(null);
  }, [levels]);

  const buildBaseUnitDraft = (): PackagingLevelDraft => {
    const baseUom = uomOptions.find((u) => u.code === baseUomCode);
    return {
      ...emptyPackagingDraft,
      name: `${(baseUom?.name ?? baseUom?.abbrev ?? "UNIDAD").toUpperCase()} X1`,
      baseQuantity: "1",
      uomCode: baseUomCode,
      isBaseUnit: true,
    };
  };

  const validate = (
    draft: PackagingLevelDraft,
    excludeId: string | null,
  ): string | null => {
    if (!draft.name.trim())
      return t("items.packaging.errors.nameRequired", "El nombre es obligatorio.");
    if (!draft.uomCode)
      return t(
        "items.packaging.errors.uomRequired",
        "Selecciona una unidad de empaque.",
      );
    const qty = Number(draft.baseQuantity);
    if (!draft.baseQuantity.trim() || Number.isNaN(qty) || qty <= 0)
      return t(
        "items.packaging.errors.baseQuantityPositive",
        "La cantidad base debe ser mayor a 0.",
      );
    if (draft.isBaseUnit && qty !== 1)
      return t(
        "items.packaging.errors.baseUnitMustBeOne",
        "La unidad base debe tener cantidad 1.",
      );
    const duplicate = active
      .filter((l) => l.id !== excludeId)
      .some((l) => l.uomCode === draft.uomCode && l.baseQuantity === qty);
    if (duplicate)
      return t(
        "items.packaging.errors.duplicateUomQuantity",
        "Ya existe una presentación con esa unidad y cantidad.",
      );
    return null;
  };

  const validateRows = (rows: PackagingLevelRow[]): string | null => {
    const baseCount = rows.filter((r) => r.draft.isBaseUnit).length;
    if (participatesInInventory && baseCount !== 1)
      return t(
        "items.packaging.errors.baseUnitRequired",
        "Debe existir una presentación base, por ejemplo UNIDAD X1 con cantidad base 1.",
      );
    if (!participatesInInventory && baseCount > 1)
      return t(
        "items.packaging.errors.baseUnitMaxOne",
        "No puede existir más de una presentación marcada como unidad base.",
      );
    return null;
  };

  const handleAdd = async () => {
    const error = validate(addDraft, null);
    if (error) {
      setAddError(error);
      return;
    }
    const rows = withBaseUnitExclusivity(
      [
        ...active.map((l): PackagingLevelRow => ({
          id: l.id,
          level: l.level,
          draft: toPackagingDraft(l),
        })),
        { id: "__new__", level: null, draft: addDraft },
      ],
      "__new__",
    );
    const rowsError = validateRows(rows);
    if (rowsError) {
      setAddError(rowsError);
      return;
    }
    setBusy(true);
    setSaveError(null);
    idsBeforeAdding.current = renderCommercial ? new Set(levels.map((l) => l.id)) : null;
    try {
      await onSave(buildPackagingPayload(rows, persistedLevels));
      setAdding(false);
      setAddDraft(emptyPackagingDraft);
      setAddError(null);
    } catch (err) {
      idsBeforeAdding.current = null;
      setAddError(
        getErrorMessage(
          err,
          t("items.packaging.errors.saveFailed", "No se pudo guardar el empaque."),
        ),
      );
    } finally {
      setBusy(false);
    }
  };

  const startEdit = (level: ItemPackagingLevelDto) => {
    setEditingId(level.id);
    setEditDraft(toPackagingDraft(level));
    setEditError(null);
  };

  const handleEditSave = async (levelId: string) => {
    const error = validate(editDraft, levelId);
    if (error) {
      setEditError(error);
      return;
    }
    const rows = withBaseUnitExclusivity(
      active.map((l): PackagingLevelRow => ({
        id: l.id,
        level: l.level,
        draft: l.id === levelId ? editDraft : toPackagingDraft(l),
      })),
      levelId,
    );
    const rowsError = validateRows(rows);
    if (rowsError) {
      setEditError(rowsError);
      return;
    }
    setBusy(true);
    setSaveError(null);
    try {
      await onSave(buildPackagingPayload(rows, persistedLevels));
      if (!detailPending) setEditingId(null);
      setEditError(null);
    } catch (err) {
      setEditError(
        getErrorMessage(
          err,
          t("items.packaging.errors.saveFailed", "No se pudo guardar el empaque."),
        ),
      );
    } finally {
      setBusy(false);
    }
  };

  const handleRemove = async (levelId: string) => {
    const rows = active
      .filter((l) => l.id !== levelId)
      .map((l): PackagingLevelRow => ({ id: l.id, level: l.level, draft: toPackagingDraft(l) }));
    const rowsError = validateRows(rows);
    if (rowsError) {
      setSaveError(rowsError);
      return;
    }
    setBusy(true);
    setSaveError(null);
    try {
      await onSave(buildPackagingPayload(rows, persistedLevels));
    } catch (err) {
      setSaveError(
        getErrorMessage(
          err,
          t("items.packaging.errors.saveFailed", "No se pudo guardar el empaque."),
        ),
      );
    } finally {
      setBusy(false);
    }
  };

  const actionsDisabled = disabled || busy;
  /** Un solo detalle abierto: con cambios sin guardar no se pasa a otra presentación. */
  const locked = actionsDisabled || isEditing || detailPending;
  const priceFields = (level: ItemPackagingLevelDto) => renderPrice?.(level) ?? { mode: "—", price: "—" };
  /** El editor de precios envuelve la fila abierta: aporta sus campos al grupo comercial y el resto debajo. */
  const commercial = (
    level: ItemPackagingLevelDto | null,
    values: PackagingLevelDraft,
    layout: PackagingCommercialLayout,
  ) => renderCommercial
    ? renderCommercial(level, values, layout)
    : layout(level ? priceFields(level) : { mode: "—", price: "—" }, null);
  const saveLabel = draft ? t("items.packaging.apply", "Aplicar") : t("common.save", "Guardar");
  const multiplierWarning = (name: string, baseQuantity: string) =>
    packagingNameSuggestsMultiplier(name, baseQuantity)
      ? t("items.packaging.warnings.nameSuggestsMultiplier", "El nombre sugiere una presentación múltiple, pero la cantidad base es 1. Revise el factor; no se infiere automáticamente.")
      : null;
  const viewRow = (l: ItemPackagingLevelDto, detail?: React.ReactNode) => (
    <PackagingLevelViewRow
      t={t} level={l} fields={priceFields(l)} detail={detail}
      warning={multiplierWarning(l.name, String(l.baseQuantity))}
      actions={readOnly ? (
        <ZHBtn type="button" variant="ghost" size="sm" expanded={editingId === l.id}
          onClick={() => setEditingId(editingId === l.id ? null : l.id)}>
          {t("items.packaging.viewPrices", "Ver precios")}
        </ZHBtn>
      ) : (
        <div className="items-row-actions">
          <ZHBtn type="button" variant="ghost" size="sm" disabled={locked} onClick={() => startEdit(l)}>
            {t("common.edit", "Editar")}
          </ZHBtn>
          <ZHBtn type="button" variant="ghost" size="sm" disabled={locked || usedPackagingLevelIds.has(l.id)}
            title={usedPackagingLevelIds.has(l.id)
              ? t("items.packaging.inUse", "En uso por un código de proveedor; no se puede eliminar.")
              : undefined}
            onClick={() => void handleRemove(l.id)}>
            {t("common.remove", "Quitar")}
          </ZHBtn>
        </div>
      )}
    />
  );

  return (
    <div className="pg-section">
      <ItemCodeConflicts enabled={!disabled && (adding || !!editingId)} codes={[
        ...active.map((level, i) => ({ kind: "Barcode" as const,
          code: level.id === editingId ? editDraft.barcode : level.barcode ?? "",
          excludeId: draft ? undefined : level.id, row: String(i + 1), targetKey: level.id })),
        ...(adding ? [{ kind: "Barcode" as const, code: addDraft.barcode,
          row: String(active.length + 1), targetKey: "new" }] : []),
      ]} />
      <div className="pg-section-header">
        <div className="pg-section-header-left">
          <span className="material-symbols-outlined pg-section-icon">
            inventory_2
          </span>
          <span className="pg-section-label">
            {t("items.packaging.sectionTitle", "Presentaciones y empaques")} (
            {active.length})
          </span>
        </div>
        <ZHBtn
          type="button"
          variant="secondary"
          size="sm"
          disabled={locked}
          onClick={() => {
            setEditingId(null);
            setAdding(true);
            setAddDraft(emptyPackagingDraft);
            setAddError(null);
            setSaveError(null);
          }}
        >
          {t("items.packaging.add", "Agregar presentación")}
        </ZHBtn>
      </div>

      <p className="zh-field-hint items-section-hint">
        {t(
          "items.packaging.hint",
          "El inventario vive en la unidad base. Las presentaciones convierten compras/ventas a esa unidad. Ejemplo: 1 PACA x12 = 12 UNIDADES.",
        )}
      </p>

      {active.length === 0 && !adding && (
        <div className="pg-pad-40">
          <EmptyState
            message={t(
              "items.packaging.empty",
              "No hay niveles de empaque configurados. Cree primero una presentación base UNIDAD X1 y luego agregue PACA x12 o CAJA x24.",
            )}
          />
          <ZHBtn
            type="button"
            variant="secondary"
            size="sm"
            disabled={actionsDisabled || !baseUomCode}
            onClick={() => {
              setAdding(true);
              setAddDraft(buildBaseUnitDraft());
              setAddError(null);
              setSaveError(null);
            }}
          >
            {t("items.packaging.createBaseUnit", "Crear UNIDAD X1")}
          </ZHBtn>
        </div>
      )}

      {saveError && (
        <p className="zh-field-hint zh-field-hint--error">{saveError}</p>
      )}

      {(active.length > 0 || adding) && (
        <div className="items-packaging-table">
          <table className="table table--grid-rows">
            <PackagingLevelsHead t={t} />
            <tbody>
              {active.map((l) => (
                <Fragment key={l.id}>
                  {editingId !== l.id
                    ? viewRow(l)
                    : commercial(l, readOnly ? toPackagingDraft(l) : editDraft, (fields, detail) => readOnly
                      ? viewRow(l, detail)
                      : (
                        <PackagingLevelEditRow
                          t={t} draft={editDraft} uomOptions={uomOptions} busy={busy}
                          onChange={(change) => setEditDraft((d) => ({ ...d, ...change }))}
                          baseLocked={onlyBaseUnitId === l.id} changed={editChanged}
                          error={editError} warning={multiplierWarning(editDraft.name, editDraft.baseQuantity)}
                          saveLabel={saveLabel}
                          closeLabel={editChanged || detailPending ? t("common.cancel", "Cancelar") : t("common.close", "Cerrar")}
                          onSave={() => void handleEditSave(l.id)} onClose={() => setEditingId(null)}
                          fields={fields} detail={detail}
                        />
                      ))}
                </Fragment>
              ))}
              {adding && commercial(null, addDraft, (fields, detail) => (
                <PackagingLevelEditRow
                  t={t} draft={addDraft} uomOptions={uomOptions} busy={busy}
                  namePlaceholder={t("items.packaging.namePlaceholder", "PACA x12")}
                  onChange={(change) => setAddDraft((d) => ({ ...d, ...change }))}
                  changed={JSON.stringify(addDraft) !== JSON.stringify(emptyPackagingDraft)}
                  error={addError} warning={multiplierWarning(addDraft.name, addDraft.baseQuantity)}
                  saveLabel={saveLabel} closeLabel={t("common.cancel", "Cancelar")}
                  onSave={() => void handleAdd()}
                  onClose={() => { setAdding(false); setAddError(null); }}
                  fields={fields} detail={detail}
                />
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}
