import { useFormContext } from "react-hook-form";
import { ZHField, ZHGrid } from "../../../components/zh/ZHForm";
import { ZhCheckbox, ZhSelect, ZhTextarea, ZhTextInput } from "../../../components/zh/inputs";
import { LabelFieldGroup as DesignerGroup } from "../components/LabelFieldGroup";
import { HELP_KEYS } from "../../../help";
import { useI18n } from "../../../i18n/i18n";
import { physicalInput, pointInput, textFields, type LabelDefinition, type LabelElement } from "./labelDefinition";

type Measure = "xMm" | "yMm" | "widthMm" | "heightMm" | "strokeMm" | "fontSizePt";
export function LabelElementFields({ element, index, fonts, disabled }: { element: LabelElement; index: number; fonts: string[]; disabled: boolean }) {
  const { t } = useI18n();
  const { register, unregister, setValue, getFieldState, formState } = useFormContext<LabelDefinition>();
  const error = (key: string) => getFieldState(`elements.${index}.${key}` as `elements.${number}.xMm`, formState).error?.message;
  const field = (key: Measure) => <ZHField key={key} density="compact" label={`${t(`labels.design.${key}`)} ${key === "fontSizePt" ? "(pt)" : "(mm)"}`} error={error(key)}>
    <ZhTextInput inputMode="decimal" {...register(`elements.${index}.${key}` as `elements.${number}.xMm`, key === "fontSizePt" ? pointInput : physicalInput)} disabled={disabled} />
  </ZHField>;
  return <>
    <DesignerGroup title={t("labels.design.group.geometry")} help={HELP_KEYS.LABELS_DESIGN_GEOMETRY}>
      <ZHGrid cols={2}>{(["xMm", "yMm", "widthMm", "heightMm"] as const).map(field)}</ZHGrid>
    </DesignerGroup>
    {element.type === "Text" && <>
      <DesignerGroup title={t("labels.design.group.content")}>
        <ZHGrid cols={1}>
          <ZHField density="compact" label={t("labels.design.source")}><ZhSelect value={element.field === undefined ? "text" : "field"} disabled={disabled} onChange={e => {
            if (e.target.value === "text") { unregister(`elements.${index}.field`); setValue(`elements.${index}.text`, "", { shouldDirty: true, shouldValidate: true }); }
            else { unregister(`elements.${index}.text`); setValue(`elements.${index}.field`, "product.name", { shouldDirty: true, shouldValidate: true }); }
          }}><option value="field">{t("labels.design.dynamic")}</option><option value="text">{t("labels.design.fixed")}</option></ZhSelect></ZHField>
          {element.field !== undefined
            ? <ZHField density="compact" label={t("labels.design.field")} hint={t("labels.design.fieldHint")}><ZhSelect {...register(`elements.${index}.field`)} disabled={disabled}>{textFields.map(v => <option key={v} value={v}>{t(`labels.design.field.${v}`)}</option>)}</ZhSelect></ZHField>
            : <ZHField density="compact" label={t("labels.design.text")} error={error("text")}><ZhTextarea rows={2} maxLength={500} {...register(`elements.${index}.text`)} disabled={disabled} /></ZHField>}
        </ZHGrid>
      </DesignerGroup>
      <DesignerGroup title={t("labels.design.group.typography")} help={HELP_KEYS.LABELS_DESIGN_TYPOGRAPHY}>
        <ZHGrid cols={2}>
          <ZHField density="compact" label={t("labels.design.font")} error={error("fontFamily")}><ZhSelect {...register(`elements.${index}.fontFamily`)} disabled={disabled}>
            {!fonts.includes(element.fontFamily) && <option value={element.fontFamily} disabled>{element.fontFamily || t("labels.select")}</option>}
            {fonts.map(font => <option key={font}>{font}</option>)}
          </ZhSelect></ZHField>
          {field("fontSizePt")}
          <ZHField density="compact" label={t("labels.design.bold")}><ZhCheckbox {...register(`elements.${index}.bold`)} disabled={disabled} /></ZHField>
        </ZHGrid>
      </DesignerGroup>
      <DesignerGroup title={t("labels.design.group.layout")} help={HELP_KEYS.LABELS_DESIGN_OVERFLOW}>
        <ZHGrid cols={2}>
          <ZHField density="compact" label={t("labels.design.alignment")}><ZhSelect {...register(`elements.${index}.alignment`)} disabled={disabled}>{["Left", "Center", "Right"].map(v => <option key={v} value={v}>{t(`labels.design.${v}`)}</option>)}</ZhSelect></ZHField>
          <ZHField density="compact" label={t("labels.design.overflow")} error={error("overflow")}><ZhSelect {...register(`elements.${index}.overflow`)} disabled={disabled}>{["Reject", "Wrap", "Truncate"].map(v => <option key={v} value={v}>{t(`labels.design.${v}`)}</option>)}</ZhSelect></ZHField>
        </ZHGrid>
      </DesignerGroup>
    </>}
    {element.type === "Barcode" && <DesignerGroup title={t("labels.design.group.content")}>
      <p className="zh-text-muted">{t("labels.design.barcodeHint")}</p>
      <ZHField density="compact" label={t("labels.design.showText")}><ZhCheckbox {...register(`elements.${index}.showText`)} disabled={disabled} /></ZHField>
    </DesignerGroup>}
    {element.type === "Logo" && <DesignerGroup title={t("labels.design.group.content")}><p className="zh-text-muted">{t("labels.design.logoHint")}</p></DesignerGroup>}
    {(element.type === "Line" || element.type === "Rectangle") && <DesignerGroup title={t("labels.design.group.stroke")}>
      <ZHGrid cols={2}>
        {field("strokeMm")}
        {element.type === "Line" && <ZHField density="compact" label={t("labels.design.orientation")}><ZhSelect {...register(`elements.${index}.orientation`)} disabled={disabled}>{["Horizontal", "Vertical"].map(v => <option key={v} value={v}>{t(`labels.design.${v}`)}</option>)}</ZhSelect></ZHField>}
      </ZHGrid>
    </DesignerGroup>}
  </>;
}
