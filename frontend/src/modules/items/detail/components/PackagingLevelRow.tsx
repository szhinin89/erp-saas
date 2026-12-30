import { useId, type ReactNode } from "react";
import { ZHBtn, ZHField } from "../../../../components/zh/ZHForm";
import { ZhCheckbox } from "../../../../components/zh/inputs/ZhCheckbox";
import { ZhDecimalInput } from "../../../../components/zh/inputs/ZhDecimalInput";
import { ZhSelect } from "../../../../components/zh/inputs/ZhSelect";
import { ZhTextInput } from "../../../../components/zh/inputs/ZhTextInput";
import type { ItemPackagingLevelDto } from "../../../../types/items";
import type { PackagingLevelDraft } from "./packagingLevelDraft";

type T = (key: string, fallback?: string) => string;

/** Grupo comercial de una fila: modalidad (primer nivel) y precio sin IVA (segundo nivel). */
export type PackagingPriceFields = { mode: ReactNode; price: ReactNode };

/** Coloca en la fila lo que resuelve el editor de precios: sus dos campos y el contexto comercial de debajo. */
export type PackagingCommercialLayout = (fields: PackagingPriceFields, detail: ReactNode) => ReactNode;

/** Rótulo y valor (texto o botones) con la misma estructura que ZHField, sin ser el `<label>` de un control. */
function Slot({ label, children }: { label: string; children: ReactNode }) {
  const id = useId();
  return (
    <div className="zh-field" role="group" aria-labelledby={id}>
      <span id={id} className="zh-field-label">{label}</span>
      <div className="zh-field-control items-packaging-value">{children}</div>
    </div>
  );
}

const labels = (t: T) => ({
  name: t("items.packaging.col.name", "Nombre"),
  uom: t("items.packaging.table.uom", "Unidad de medida"),
  factor: t("items.packaging.table.factor", "Factor"),
  barcode: t("items.packaging.col.barcode", "Código de barras"),
  weight: t("items.packaging.col.weight", "Peso"),
  mode: t("items.commercial.mode", "Modalidad de precio"),
  price: t("items.commercial.salePrice", "Precio de venta sin IVA"),
  flags: [
    ["isBaseUnit", t("items.packaging.table.base", "Base")],
    ["isPurchaseDefault", t("items.packaging.col.isPurchaseDefault", "Compra")],
    ["isSaleDefault", t("items.packaging.col.isSaleDefault", "Venta")],
  ] as const,
});

function PriceGroup({ t, fields }: { t: T; fields: PackagingPriceFields }) {
  const { mode, price } = labels(t);
  return (
    <td className="items-packaging-commercial">
      <Slot label={mode}>{fields.mode}</Slot>
      <Slot label={price}>{fields.price}</Slot>
    </td>
  );
}

export function PackagingLevelsHead({ t }: { t: T }) {
  return (
    <thead>
      <tr>
        <th>{t("items.packaging.table.name", "Presentación")}</th>
        <th>{t("items.packaging.group.conversion", "Conversión")}</th>
        <th>{t("items.packaging.group.identification", "Identificación")}</th>
        <th>{t("items.packaging.group.settings", "Configuración")}</th>
        <th>{t("items.packaging.group.commercial", "Comercial")}</th>
        <th>{t("common.actions", "Acciones")}</th>
      </tr>
    </thead>
  );
}

/** Presentación en consulta: los mismos grupos, en texto. */
export function PackagingLevelViewRow({ t, level, warning, fields, actions, detail }: {
  t: T;
  level: ItemPackagingLevelDto;
  warning: string | null;
  fields: PackagingPriceFields;
  actions: ReactNode;
  /** Contexto comercial, si está abierto. */
  detail?: ReactNode;
}) {
  const label = labels(t);
  return (
    <tr>
      <td>
        <Slot label={label.name}>
          <strong>{level.name}</strong>
          {warning && <p className="zh-field-hint zh-field-hint--warning">{warning}</p>}
        </Slot>
        <Slot label={label.uom}><code title={level.uomCode}>{level.uomAbbrev}</code></Slot>
      </td>
      <td><Slot label={label.factor}>{level.baseQuantity}</Slot></td>
      <td>
        <Slot label={label.barcode}>{level.barcode ? <code>{level.barcode}</code> : "—"}</Slot>
        <Slot label={label.weight}>{level.weight ?? "—"}</Slot>
      </td>
      <td className="items-packaging-flags">
        {label.flags.map(([key, text]) => (
          <span key={key} className="items-packaging-flag">
            <span className="zh-field-label">{text}</span>
            <span>{level[key] ? t("common.yes", "Sí") : "—"}</span>
          </span>
        ))}
      </td>
      <PriceGroup t={t} fields={fields} />
      <td className="items-packaging-actions">{actions}</td>
      {detail && <td className="items-packaging-detail">{detail}</td>}
    </tr>
  );
}

/** La misma fila convertida en editor; sirve al alta y a la edición. */
export function PackagingLevelEditRow({
  t, draft, namePlaceholder, onChange, uomOptions, busy, baseLocked = false, changed, error, warning, saveLabel, closeLabel,
  onSave, onClose, fields, detail,
}: {
  t: T;
  draft: PackagingLevelDraft;
  namePlaceholder?: string;
  onChange: (change: Partial<PackagingLevelDraft>) => void;
  uomOptions: { code: string; name: string }[];
  busy: boolean;
  /** Única presentación base: no puede dejar de serlo desde su propia fila. */
  baseLocked?: boolean;
  /** Hay cambios estructurales que guardar. */
  changed: boolean;
  error: string | null;
  warning: string | null;
  saveLabel: string;
  closeLabel: string;
  onSave: () => void;
  onClose: () => void;
  fields: PackagingPriceFields;
  detail: ReactNode;
}) {
  const label = labels(t);
  return (
    <tr className="items-packaging-editing">
      <td>
        <ZHField label={label.name}>
          <ZhTextInput density="compact" placeholder={namePlaceholder}
            value={draft.name} disabled={busy} onChange={(e) => onChange({ name: e.target.value })} />
        </ZHField>
        <ZHField label={label.uom}>
          <ZhSelect density="compact" value={draft.uomCode} disabled={busy}
            onChange={(e) => onChange({ uomCode: e.target.value })}>
            <option value="">{t("common.selectOption", "— Seleccionar —")}</option>
            {uomOptions.map((u) => (
              <option key={u.code} value={u.code}>{u.code} — {u.name}</option>
            ))}
          </ZhSelect>
        </ZHField>
      </td>
      <td>
        <ZHField label={label.factor}>
          <ZhDecimalInput density="compact" precision="conversionFactor" positiveOnly
            value={draft.baseQuantity} disabled={busy} onChange={(e) => onChange({ baseQuantity: e.target.value })} />
        </ZHField>
      </td>
      <td>
        <ZHField label={label.barcode}>
          <ZhTextInput density="compact" value={draft.barcode} disabled={busy}
            onChange={(e) => onChange({ barcode: e.target.value })} />
        </ZHField>
        <ZHField label={label.weight}>
          <ZhDecimalInput density="compact" precision="packagingWeight" positiveOnly
            value={draft.weight} disabled={busy} onChange={(e) => onChange({ weight: e.target.value })} />
        </ZHField>
      </td>
      <td className="items-packaging-flags">
        {label.flags.map(([key, text]) => (
          <ZhCheckbox key={key} label={text} checked={draft[key]}
            disabled={busy || (key === "isBaseUnit" && baseLocked && draft.isBaseUnit)}
            onChange={(e) => onChange({ [key]: e.target.checked })} />
        ))}
      </td>
      <PriceGroup t={t} fields={fields} />
      <td className="items-packaging-detail">
        {detail}
        <div className="items-packaging-footer">
          {error && <p className="zh-field-hint zh-field-hint--error">{error}</p>}
          {!error && warning && <p className="zh-field-hint zh-field-hint--warning">{warning}</p>}
          <div className="items-row-actions">
            {changed && (
              <ZHBtn type="button" variant="primary" size="sm" disabled={busy} onClick={onSave}>{saveLabel}</ZHBtn>
            )}
            <ZHBtn type="button" variant="ghost" size="sm" disabled={busy} onClick={onClose}>{closeLabel}</ZHBtn>
          </div>
        </div>
      </td>
    </tr>
  );
}
