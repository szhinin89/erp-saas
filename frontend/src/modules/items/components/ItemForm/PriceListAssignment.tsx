import { useEffect, useId, useState, type ReactNode } from "react";
import { ZHBtn, ZHFormAlert, ZHFormSection } from "../../../../components/zh/ZHForm";
import { ZhCheckbox } from "../../../../components/zh/inputs";
import { useUnsavedChangesGuard } from "../../../../hooks/useUnsavedChangesGuard";
import { message } from "../../../../lib/messages";
import { formatApiRequestError } from "../../../lib/apiError";
import type { ItemPriceList } from "../../hooks/useItemPricingSetup";

type Props = {
  t: (key: string, fallback?: string) => string;
  lists: ItemPriceList[];
  assignedIds: string[];
  disabled: boolean;
  /** Consulta: solo muestra las listas asignadas. */
  readOnly: boolean;
  /** Ítem en creación: cada cambio pasa al borrador. Ítem guardado: se confirma con su propio guardado. */
  draft: boolean;
  /** Mensaje de confirmación si retirar estas listas pierde configuración; null = no hace falta. */
  removalWarning: (removedIds: string[]) => string | null;
  onSave: (priceListIds: string[]) => Promise<void> | void;
  onEditingChange?: (editing: boolean) => void;
  /** Precios en las listas asignadas, dentro de la sección. */
  children?: ReactNode;
};

export function PriceListAssignment({
  t, lists, assignedIds, disabled, readOnly, draft, removalWarning, onSave, onEditingChange, children,
}: Props) {
  const optionsId = useId();
  const [open, setOpen] = useState(false);
  const [pending, setPending] = useState<string[] | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const selected = pending ?? assignedIds;
  const isEditing = pending !== null;
  useUnsavedChangesGuard(isEditing);
  useEffect(() => onEditingChange?.(isEditing), [isEditing, onEditingChange]);

  const save = async (next: string[]) => {
    const removed = assignedIds.filter((id) => !next.includes(id));
    const warning = removed.length > 0 ? removalWarning(removed) : null;
    if (
      warning &&
      !(await message.confirm({
        title: t("items.commercial.lists.removeTitle", "Retirar de listas de precios"),
        message: warning,
        variant: "warning",
        confirmLabel: t("items.commercial.lists.removeConfirm", "Retirar"),
        cancelLabel: t("common.cancel", "Cancelar"),
      }))
    )
      return;
    setBusy(true);
    setError(null);
    try {
      await onSave(next);
      setPending(null);
      if (!draft) setOpen(false);
    } catch (err) {
      setError(
        formatApiRequestError(err, {
          generic: t("items.commercial.lists.saveError", "No se pudieron guardar las listas de precios."),
        }),
      );
    } finally {
      setBusy(false);
    }
  };

  const toggle = (id: string, checked: boolean) => {
    // Solo se envían listas activas: el contrato no admite otras.
    const next = lists.map((l) => l.id).filter((l) => (l === id ? checked : selected.includes(l)));
    if (draft) return void save(next);
    const unchanged = lists.every((l) => next.includes(l.id) === assignedIds.includes(l.id));
    setPending(unchanged ? null : next);
  };

  const nameOf = (l: ItemPriceList) =>
    l.inForce ? l.name : `${l.name} (${t("items.commercial.notInForce", "Fuera de vigencia")})`;
  const assigned = lists.filter((l) => assignedIds.includes(l.id));

  return (
    <ZHFormSection title={t("items.commercial.lists.title", "Listas de precios")}>
      {lists.length > 0 && (
        <div className="items-row-actions">
          <span>
            {assigned.map(nameOf).join(", ") || t("items.commercial.lists.none", "Sin listas asignadas")}
          </span>
          {!readOnly && (
            <ZHBtn type="button" size="sm" variant="ghost" expanded={open} aria-controls={optionsId}
              disabled={disabled || busy || isEditing} onClick={() => setOpen((v) => !v)}>
              {t("items.commercial.lists.change", "Modificar asignación")}
            </ZHBtn>
          )}
        </div>
      )}
      {lists.length === 0 ? (
        <p className="zh-inline-empty">
          {t("items.commercial.lists.empty", "La empresa no tiene listas de precios activas.")}
        </p>
      ) : open && (
        <div id={optionsId} className="items-option-grid items-commercial__block">
          {lists.map((l) => (
            <ZhCheckbox
              key={l.id}
              checked={selected.includes(l.id)}
              disabled={disabled || busy}
              onChange={(e) => toggle(l.id, e.target.checked)}
              label={nameOf(l)}
            />
          ))}
        </div>
      )}
      {error && <ZHFormAlert type="error" message={error} />}
      {isEditing && (
        <div className="items-row-actions items-commercial__block">
          <ZHBtn type="button" size="sm" variant="primary" disabled={disabled || busy} onClick={() => void save(selected)}>
            {t("items.commercial.lists.save", "Guardar listas")}
          </ZHBtn>
          <ZHBtn type="button" size="sm" variant="ghost" disabled={busy}
            onClick={() => { setPending(null); setError(null); }}>
            {t("common.cancel", "Cancelar")}
          </ZHBtn>
        </div>
      )}
      {children}
    </ZHFormSection>
  );
}
