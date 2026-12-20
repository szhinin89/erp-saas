import type { ReactNode } from "react";
import { ZHFieldHelp } from "../../../components/zh/help";
import type { HelpKeyId } from "../../../help";

/** Group of related fields of the Labels module, titled with its official contextual help (no global DS component). */
export function LabelFieldGroup({ title, help, children }: { title: string; help?: HelpKeyId; children: ReactNode }) {
  return <fieldset className="lbl-group">
    <legend className="zh-help-section"><span className="zh-help-section__title">{title}</span>{help && <ZHFieldHelp helpKey={help} />}</legend>
    {children}
  </fieldset>;
}
