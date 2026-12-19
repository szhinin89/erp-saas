import { useOptionalI18n } from "../../../i18n/i18n";
import { resolveHelp, type HelpContent, type HelpKeyId, type HelpVariables } from "../../../help";

/** Resuelve una helpKey y aplica el catálogo i18n cuando la entrada declara `i18nPrefix`. */
export function useLocalizedHelp(helpKey: HelpKeyId, variables?: HelpVariables): HelpContent | null {
  const { t } = useOptionalI18n();
  const resolved = resolveHelp(helpKey, variables);
  return resolved?.i18nPrefix ? {
    title: t(`${resolved.i18nPrefix}.title`, resolved.title),
    short: t(`${resolved.i18nPrefix}.short`, resolved.short),
    long: t(`${resolved.i18nPrefix}.long`, resolved.long ?? ""),
  } : resolved;
}
