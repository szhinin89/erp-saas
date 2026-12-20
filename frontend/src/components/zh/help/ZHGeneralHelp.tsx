import "./zh-help.css";
import type { HelpKeyId } from "../../../help";
import { ZHHelpIcon } from "./ZHHelpIcon";
import { ZHHelpPopover } from "./ZHHelpPopover";
import { useHelpDisclosure } from "./useHelpDisclosure";
import { useLocalizedHelp } from "./useLocalizedHelp";

/** DS-HELP-01 — Ayuda general de una pantalla o formulario: icono junto al título que abre el
 * popover oficial. Se carga solo vía ZHLazyGeneralHelp para no arrastrar el registro de ayuda
 * a los encabezados compartidos. */
export function ZHGeneralHelp({ helpKey }: { helpKey: HelpKeyId }) {
  const { open, pinned, triggerRef, titleId, openByHover, toggleByClick, close } =
    useHelpDisclosure();
  const content = useLocalizedHelp(helpKey);
  if (!content) return null;

  return (
    <>
      <ZHHelpIcon
        className="zh-help-icon--general"
        ariaLabel={content.title}
        expanded={open}
        describedById={titleId}
        triggerRef={triggerRef}
        onClick={toggleByClick}
        onMouseEnter={openByHover}
      />
      <ZHHelpPopover
        open={open}
        onClose={close}
        anchorRef={triggerRef}
        titleId={titleId}
        title={content.title}
        closeOnMouseLeave={!pinned}
      >
        <p className="zh-help-popover__short">{content.short}</p>
        {content.long && <p className="zh-help-popover__long">{content.long}</p>}
      </ZHHelpPopover>
    </>
  );
}
