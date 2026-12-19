import { lazy, Suspense } from "react";
import type { HelpKeyId } from "../../../help/helpKeys";

const ZHGeneralHelp = lazy(() =>
  import("./ZHGeneralHelp").then((m) => ({ default: m.ZHGeneralHelp })),
);

/** Punto de entrada diferido de la ayuda general (DS-HELP-01) para encabezados compartidos. */
export function ZHLazyGeneralHelp({ helpKey }: { helpKey: HelpKeyId }) {
  return (
    <Suspense fallback={null}>
      <ZHGeneralHelp helpKey={helpKey} />
    </Suspense>
  );
}
