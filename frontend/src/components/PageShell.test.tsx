// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { NoAccessPage, PageShell } from "./PageShell";
import { ReportPage } from "./ReportPageTemplate";
import { ErpPageTemplate } from "../templates/ErpPageTemplate";
import { ConfigTabsLayout } from "./shared/ConfigTabsLayout";
import { DEFAULT_DOCUMENT_TITLE } from "../hooks/useDocumentTitle";
import { I18nProvider } from "../i18n/i18n";

beforeEach(() => {
  document.title = DEFAULT_DOCUMENT_TITLE;
});

afterEach(cleanup);

describe("PageShell — título de pestaña", () => {
  it("fija document.title a partir del prop title", () => {
    render(
      <PageShell title="Ubicaciones geográficas">
        <div>contenido</div>
      </PageShell>,
    );

    expect(document.title).toBe("Ubicaciones geográficas");
  });

  it("ErpPageTemplate propaga el título a la pestaña vía PageShell", () => {
    render(
      <ErpPageTemplate title="Ajustes de inventario">
        <div>contenido</div>
      </ErpPageTemplate>,
    );

    expect(document.title).toBe("Ajustes de inventario");
  });

  it("ReportPage propaga el título a la pestaña", () => {
    const { rerender } = render(
      <ReportPage title="Reporte de Stock">
        <div>contenido</div>
      </ReportPage>,
    );

    expect(document.title).toBe("Reporte de Stock");
    rerender(<ReportPage title="Reporte de Ventas"><div>contenido</div></ReportPage>);
    expect(document.title).toBe("Reporte de Ventas");
  });

  it("un re-render con nuevo título actualiza la pestaña", () => {
    const { rerender } = render(
      <PageShell title="Nuevo ajuste">
        <div>contenido</div>
      </PageShell>,
    );

    rerender(
      <PageShell title="Ajuste AJ-000001">
        <div>contenido</div>
      </PageShell>,
    );

    expect(document.title).toBe("Ajuste AJ-000001");
  });

  it("ConfigTabsLayout no duplica cabecera/título al usarse dentro de ErpPageTemplate", () => {
    render(
      <ErpPageTemplate title="Políticas de documentos">
        <ConfigTabsLayout
          activeTab="list"
          onTabChange={() => {}}
          editorLabel="Editar flujo documental"
          listContent={<div>lista de flujos</div>}
          editorContent={<div>editor de flujo</div>}
        />
      </ErpPageTemplate>,
    );

    // El título de pestaña sigue siendo responsabilidad única de PageShell.
    expect(document.title).toBe("Políticas de documentos");
    // ConfigTabsLayout solo aporta el tab-switcher + contenido, no un h1/kicker propio.
    expect(screen.getAllByText("Políticas de documentos")).toHaveLength(1);
    expect(screen.getByRole("tablist")).toBeTruthy();
    expect(screen.getByText("lista de flujos")).toBeTruthy();
  });
});

describe("PageShell — encabezado compacto predeterminado", () => {
  it.each([
    ["Reporte de Compras", "Compras por proveedor — resumen y detalle de facturas."],
    ["Reporte de Ventas", "Ventas del día — resumen y detalle de facturas."],
    ["Reporte de Stock", "Stock actual por bodega."],
  ])("ReportPage usa la cabecera estándar para %s, conservando acciones y contenido", (title, subtitle) => {
    const onAction = vi.fn();
    const action = <button type="button" onClick={onAction}>Exportar</button>;
    const children = <div>Contenido del reporte</div>;
    const { container, rerender } = render(
      <ErpPageTemplate title={title} subtitle={subtitle} action={action}>{children}</ErpPageTemplate>,
    );
    const standardHeading = container.querySelector("header")!.outerHTML;

    rerender(
      <ReportPage breadcrumb={["ERP", "REPORTES"]} title={title} subtitle={subtitle} actions={action}>
        {children}
      </ReportPage>,
    );

    expect(container.querySelector("header")!.outerHTML).toBe(standardHeading);
    expect(container.querySelector("header")!.className).toBe("zh-screen-heading zh-screen-heading--compact");
    expect(container.querySelectorAll("h1")).toHaveLength(1);
    expect(container.querySelector("h1")!.textContent).toBe(title);
    expect(container.querySelector(".zh-screen-heading-sub")!.textContent).toBe(subtitle);
    expect(container.querySelector(".zh-screen-heading-chip")!.getAttribute("aria-hidden")).toBe("true");
    expect(container.querySelectorAll(".page-shell")).toHaveLength(1);
    expect(container.querySelectorAll(".pg-page")).toHaveLength(1);
    expect(container.querySelector(".page-shell > .pg-page")!.textContent).toBe("Contenido del reporte");
    expect(container.querySelector(".pg-header-row, .pg-breadcrumb, .zh-screen-heading-kicker")).toBeNull();
    expect(container.textContent).not.toContain("ERP");
    expect(container.textContent).not.toContain("REPORTES");
    expect(document.title).toBe(title);
    fireEvent.click(screen.getByRole("button", { name: "Exportar" }));
    expect(onAction).toHaveBeenCalledOnce();
  });

  it("aplica compact por defecto y equivale a pedirlo explícitamente", () => {
    const props = { title: "Catálogo", kicker: "Maestros", subtitle: "Descripción", action: <button>Crear</button>, children: <div>contenido</div> };
    const { container, rerender } = render(<PageShell {...props} />);
    const markup = container.innerHTML;
    expect(container.querySelector("header")?.className).toBe("zh-screen-heading zh-screen-heading--compact");
    rerender(<PageShell {...props} headingVariant="compact" />);
    expect(container.innerHTML).toBe(markup);
  });

  it("propaga el default por la plantilla sin renderizar el kicker, con contexto y acciones", () => {
    const { container } = render(
      <ErpPageTemplate title="Catálogo" kicker="Maestros" subtitle="Descripción extensa" action={<button>Crear</button>}>
        <div>contenido</div>
      </ErpPageTemplate>,
    );
    const header = container.querySelector("header")!;
    expect(header.className).toBe("zh-screen-heading zh-screen-heading--compact");
    expect(header.querySelectorAll("h1")).toHaveLength(1);
    expect(header.querySelector("h1")?.textContent).toBe("Catálogo");
    // La prop kicker se acepta pero no se renderiza: ni elemento ni texto en el DOM.
    expect([...header.children].map((el) => el.className)).toEqual(["zh-screen-heading-row"]);
    expect(header.querySelector(".zh-screen-heading-kicker")).toBeNull();
    expect(container.textContent).not.toContain("Maestros");
    expect(header.querySelector("p")?.textContent).toBe("Descripción extensa");
    expect(header.querySelector(".zh-screen-heading-right button")?.textContent).toBe("Crear");
    expect(header.querySelector(".zh-screen-heading-chip")?.getAttribute("aria-hidden")).toBe("true");
    expect(document.title).toBe("Catálogo");
  });

  it("stacked es la excepción explícita: mismo contenido sin el modificador compacto", () => {
    const props = { title: "Catálogo", kicker: "Maestros", subtitle: "Descripción", action: <button>Crear</button>, children: <div>contenido</div> };
    const { container, rerender } = render(<ErpPageTemplate {...props} headingVariant="stacked" />);
    const header = container.querySelector("header")!;
    expect(header.className).toBe("zh-screen-heading");
    expect(header.querySelector(".zh-screen-heading-kicker")).toBeNull();
    const stacked = header.innerHTML;
    rerender(<ErpPageTemplate {...props} />);
    expect(container.querySelector("header")?.innerHTML).toBe(stacked);
  });

  it("NoAccessPage hereda el encabezado compacto", () => {
    const { container } = render(<I18nProvider><NoAccessPage title="Permisos" /></I18nProvider>);
    const header = container.querySelector("header")!;
    expect(header.className).toBe("zh-screen-heading zh-screen-heading--compact");
    expect(header.querySelector("h1")?.textContent).toBe("Permisos");
    expect(header.querySelector(".zh-screen-heading-kicker")).toBeNull();
  });

  it("admite compact con solo título", () => {
    const { container } = render(<PageShell title="Solo título"><div>contenido</div></PageShell>);
    expect(container.querySelector("header h1")?.textContent).toBe("Solo título");
    expect(container.querySelector("header p")).toBeNull();
    expect(container.querySelector(".zh-screen-heading-right")).toBeNull();
    expect(container.querySelector(".zh-screen-heading-kicker")).toBeNull();
  });
});
