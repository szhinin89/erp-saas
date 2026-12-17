import { useFormContext } from "react-hook-form";
import { ZHField, ZHGrid } from "../../../components/zh/ZHForm";
import { ZhCheckbox, ZhSelect, ZhTextarea, ZhTextInput } from "../../../components/zh/inputs";
import { useI18n } from "../../../i18n/i18n";
import { physicalInput, pointInput, textFields, type LabelDefinition, type LabelElement } from "./labelDefinition";

export function LabelElementFields({ element, index, fonts, disabled }: { element: LabelElement; index: number; fonts: string[]; disabled: boolean }) {
  const { t } = useI18n();
  const { register, unregister, setValue, getFieldState, formState } = useFormContext<LabelDefinition>();
  const field = (key: "xMm" | "yMm" | "widthMm" | "heightMm" | "strokeMm" | "fontSizePt") => {
    const path = `elements.${index}.${key}` as const;
    return <ZHField key={key} label={`${t(`labels.design.${key}`)} ${key === "fontSizePt" ? "(pt)" : "(mm)"}`} error={getFieldState(path, formState).error?.message}>
      <ZhTextInput inputMode="decimal" {...register(path, key === "fontSizePt" ? pointInput : physicalInput)} disabled={disabled} />
    </ZHField>;
  };
  return <ZHGrid cols={2}>
    {(["xMm", "yMm", "widthMm", "heightMm"] as const).map(field)}
    {element.type === "Text" && <>
      <ZHField label={t("labels.design.source")}><ZhSelect value={element.field === undefined ? "text" : "field"} disabled={disabled} onChange={e => {
        if (e.target.value === "text") { unregister(`elements.${index}.field`); setValue(`elements.${index}.text`, "", { shouldDirty: true }); }
        else { unregister(`elements.${index}.text`); setValue(`elements.${index}.field`, "product.name", { shouldDirty: true }); }
      }}><option value="field">{t("labels.design.dynamic")}</option><option value="text">{t("labels.design.fixed")}</option></ZhSelect></ZHField>
      {element.field !== undefined
        ? <ZHField label={t("labels.design.field")}><ZhSelect {...register(`elements.${index}.field`)} disabled={disabled}>{textFields.map(v => <option key={v} value={v}>{t(`labels.design.field.${v}`)}</option>)}</ZhSelect></ZHField>
        : <ZHField label={t("labels.design.text")} error={getFieldState(`elements.${index}.text`, formState).error?.message}><ZhTextarea {...register(`elements.${index}.text`)} disabled={disabled} /></ZHField>}
      <ZHField label={t("labels.design.font")}><ZhSelect {...register(`elements.${index}.fontFamily`)} disabled={disabled}>
        {!fonts.includes(element.fontFamily) && <option value={element.fontFamily} disabled>{element.fontFamily || t("labels.select")}</option>}
        {fonts.map(font => <option key={font}>{font}</option>)}
      </ZhSelect></ZHField>
      {field("fontSizePt")}
      <ZHField label={t("labels.design.alignment")}><ZhSelect {...register(`elements.${index}.alignment`)} disabled={disabled}>{["Left", "Center", "Right"].map(v => <option key={v} value={v}>{t(`labels.design.${v}`)}</option>)}</ZhSelect></ZHField>
      <ZHField label={t("labels.design.overflow")}><ZhSelect {...register(`elements.${index}.overflow`)} disabled={disabled}>{["Reject", "Wrap", "Truncate"].map(v => <option key={v} value={v}>{t(`labels.design.${v}`)}</option>)}</ZhSelect></ZHField>
      <ZHField label={t("labels.design.bold")}><ZhCheckbox {...register(`elements.${index}.bold`)} disabled={disabled} /></ZHField>
    </>}
    {element.type === "Barcode" && <ZHField label={t("labels.design.showText")}><ZhCheckbox {...register(`elements.${index}.showText`)} disabled={disabled} /></ZHField>}
    {(element.type === "Line" || element.type === "Rectangle") && field("strokeMm")}
    {element.type === "Line" && <ZHField label={t("labels.design.orientation")}><ZhSelect {...register(`elements.${index}.orientation`)} disabled={disabled}>{["Horizontal", "Vertical"].map(v => <option key={v} value={v}>{t(`labels.design.${v}`)}</option>)}</ZhSelect></ZHField>}
  </ZHGrid>;
}
