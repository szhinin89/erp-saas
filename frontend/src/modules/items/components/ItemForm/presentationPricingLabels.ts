import type { PresentationPriceOrigin } from "../../../pricing/facades/presentationPricingFacade";

type T = (key: string, fallback?: string) => string;

/** Texto del nivel de precedencia que el servidor informó; el cliente nunca lo deduce. */
export function originLabel(t: T, origin: PresentationPriceOrigin): string {
  switch (origin) {
    case "ListPresentationPrice":
      return t("items.commercial.origin.listPrice", "Precio independiente de la lista");
    case "ItemRule":
      return t("items.commercial.origin.itemRule", "Regla del ítem en la lista");
    case "ListGeneralRule":
      return t("items.commercial.origin.listRule", "Regla general de la lista");
    case "GeneralPresentationPrice":
      return t("items.commercial.origin.generalPrice", "Precio general de la presentación");
    case "ProportionalBasePrice":
      return t("items.commercial.origin.proportional", "Proporcional al precio base");
  }
}
