import type { ReactElement } from "react";
import { fireEvent, render, screen, type RenderOptions } from "@testing-library/react";
import { I18nProvider } from "../../../i18n/i18n";

/** Real application provider; Testing Library preserves it on rerender. */
export function renderSalesUi(ui: ReactElement, options?: Omit<RenderOptions, "wrapper">) {
  return render(ui, {
    ...options,
    wrapper: ({ children }) => <I18nProvider>{children}</I18nProvider>,
  });
}

/** ZH-COLLECTION-01 C03: la captura del cobro vive en el checkout — se abre como el cajero (Cobrar F8). */
export function openSalesCheckout() {
  fireEvent.click(screen.getByRole("button", { name: /Cobrar \(F8\)/ }));
}
