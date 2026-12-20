// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { HELP_KEYS, resolveHelp } from "../../../help";
import { I18nProvider } from "../../../i18n/i18n";
import { ensureLocaleLoaded, storageKey } from "../../../i18n/dictionaries";
import { en } from "../../../test/localeDictionaries";
import { PageShell } from "../../PageShell";
import { ErpPageTemplate } from "../../../templates/ErpPageTemplate";
import { ZHScreenHeading } from "../ZHLayout";
import { ZHModal } from "../ZHModal";

const KEY = HELP_KEYS.PURCHASES_RECEPTION_OVERVIEW;
const TITLE = resolveHelp(KEY)!.title;
const popover = () => document.querySelector<HTMLElement>(".zh-help-popover");

afterEach(() => { cleanup(); localStorage.removeItem(storageKey); });

describe("DS-HELP-01 ayuda general en encabezados", () => {
  it("sin helpKey conserva el render del encabezado", () => {
    const { container } = render(<ZHScreenHeading title="Compras" subtitle="Sub" />);
    expect(container.querySelector(".zh-screen-heading-copy")!.firstElementChild!.tagName).toBe("H1");
    expect(container.querySelector(".zh-screen-heading-title-row")).toBeNull();
    expect(container.querySelector(".zh-help-icon")).toBeNull();
  });

  it.each([
    ["PageShell", (k?: typeof KEY) => <PageShell title="Recepción" helpKey={k}>x</PageShell>],
    ["ErpPageTemplate", (k?: typeof KEY) => <ErpPageTemplate title="Recepción" helpKey={k}>x</ErpPageTemplate>],
  ])("%s propaga helpKey: icono en la misma fila del título, sin duplicarlo", async (_, view) => {
    const { container, rerender } = render(view(KEY));
    const icon = await screen.findByRole("button", { name: TITLE });
    const row = container.querySelector(".zh-screen-heading-title-row")!;
    expect(row.contains(icon)).toBe(true);
    expect(row.querySelectorAll("h1")).toHaveLength(1);
    expect(screen.getAllByRole("heading", { name: "Recepción" })).toHaveLength(1);
    fireEvent.click(icon);
    expect(popover()!.textContent).toContain(resolveHelp(KEY)!.short);
    rerender(view(undefined));
    expect(container.querySelector(".zh-help-icon")).toBeNull();
  });

  it("aplica el catálogo i18n del idioma activo", async () => {
    await ensureLocaleLoaded("en");
    localStorage.setItem(storageKey, "en");
    const key = HELP_KEYS.COMPANY_FISCAL_TAX_REGIME;
    const prefix = resolveHelp(key)!.i18nPrefix!;
    render(<I18nProvider><ZHScreenHeading title="Company" helpKey={key} /></I18nProvider>);
    const title = en[`${prefix}.title` as keyof typeof en];
    fireEvent.click(await screen.findByRole("button", { name: title }));
    expect(popover()!.textContent).toContain(en[`${prefix}.short` as keyof typeof en]);
  });
});

describe("DS-HELP-01 ayuda general dentro de ZHModal", () => {
  const Modal = ({ open, onClose, helpKey }: { open: boolean; onClose: () => void; helpKey?: typeof KEY }) => (
    <ZHModal open={open} onClose={onClose} title="Recepción" helpKey={helpKey} closeLabel="Cerrar">
      <input aria-label="Nombre" defaultValue="" />
    </ZHModal>
  );

  it("sin helpKey conserva cabecera y foco inicial", () => {
    render(<Modal open onClose={vi.fn()} />);
    expect(document.querySelector(".zh-form-title-row")).toBeNull();
    expect(document.querySelector(".zh-help-icon")).toBeNull();
    expect(document.activeElement).toBe(screen.getByRole("button", { name: "Cerrar" }));
  });

  it("no recibe el foco inicial ni se abre al montar el modal", async () => {
    const onClose = vi.fn();
    const { rerender } = render(<Modal open onClose={onClose} helpKey={KEY} />);
    await screen.findByRole("button", { name: TITLE });
    // Reapertura con el chunk ya cargado: el icono existe cuando el modal enfoca su primer control.
    rerender(<Modal open={false} onClose={onClose} helpKey={KEY} />);
    rerender(<Modal open onClose={onClose} helpKey={KEY} />);
    expect(screen.getByRole("button", { name: TITLE })).toBeTruthy();
    expect(document.activeElement).toBe(screen.getByRole("button", { name: "Cerrar" }));
    expect(popover()).toBeNull();
  });

  it("Escape cierra primero la ayuda, devuelve el foco sin reabrirla y luego cierra el modal", async () => {
    const onClose = vi.fn();
    render(<Modal open onClose={onClose} helpKey={KEY} />);
    const icon = await screen.findByRole("button", { name: TITLE });
    const field = screen.getByRole<HTMLInputElement>("textbox", { name: "Nombre" });

    fireEvent.click(icon);
    expect(popover()).not.toBeNull();
    fireEvent.pointerDown(popover()!);
    expect(popover()).not.toBeNull();

    fireEvent.keyDown(field, { key: "Escape" });
    expect(popover()).toBeNull();
    expect(onClose).not.toHaveBeenCalled();
    expect(document.activeElement).toBe(icon);
    expect(icon.getAttribute("aria-expanded")).toBe("false");

    fireEvent.keyDown(icon, { key: "Escape" });
    expect(onClose).toHaveBeenCalledOnce();
  });

  it("preserva los campos editables y cierra la ayuda al tocar fuera", async () => {
    render(<Modal open onClose={vi.fn()} helpKey={KEY} />);
    const icon = await screen.findByRole("button", { name: TITLE });
    const field = screen.getByRole<HTMLInputElement>("textbox", { name: "Nombre" });
    fireEvent.click(icon);
    fireEvent.pointerDown(field, { pointerType: "touch" });
    expect(popover()).toBeNull();
    field.focus();
    fireEvent.change(field, { target: { value: "Lote 7" } });
    expect(field.value).toBe("Lote 7");
    expect(document.activeElement).toBe(field);
  });
});
