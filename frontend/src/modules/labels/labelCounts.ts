/** Counted nouns of the Labels module with singular/plural agreement (i18n keys labels.count.{noun}.one/other). */
export type LabelCountNoun = "label" | "page" | "row" | "column";
export function countText(t: (key: string) => string, noun: LabelCountNoun, n: number) {
  return n === 1 ? t(`labels.count.${noun}.one`) : t(`labels.count.${noun}.other`).replace("{n}", String(n));
}
