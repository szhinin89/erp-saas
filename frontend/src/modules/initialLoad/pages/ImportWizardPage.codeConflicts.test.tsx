// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { act, cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { I18nProvider } from "../../../i18n/i18n";
import { useSessionStore } from "../../../store/sessionStore";
import { api } from "../../lib/api";
import { ImportWizardPage } from "./ImportWizardPage";

// Página, hooks, servicios y componente de conflictos reales: solo se simula el cliente HTTP.
const BASE = "/api/v1/initial-load/batches";
const CONFLICTS_URL = "/api/v1/items/code-conflicts";
const conflict = { kind: "Sku", code: "SKU-1", itemId: "i1", itemName: "Arroz 1 kg", rows: ["2"] };

let batchNumber = 0;
let confirmed = false;
let conflictResponse: () => Promise<unknown>;
let confirmResponse: () => Promise<unknown>;
let statusResponse: () => Promise<unknown>;
let post: ReturnType<typeof vi.spyOn>;

const batch = (status: string) => ({
  id: `b${batchNumber}`, importType: "Items", status, autoCreateCatalogValues: false,
  totalRows: 1, validRows: 1, issueRows: 0, warningRows: 0, importedRows: confirmed ? 1 : 0,
});
const conflictChecks = () =>
  post.mock.calls.filter(([url]: unknown[]) => url === CONFLICTS_URL).map(([, body]: unknown[]) =>
    (body as { codes: { code: string }[] }).codes.map((c) => c.code));
const confirmOk = async () => {
  confirmed = true;
  return { importBatchId: `b${batchNumber}`, status: "Completed", importedRows: 1, failedRows: 0 };
};
// Supera la pausa de 300 ms con la que el hook agrupa las consultas.
const settle = () => act(() => new Promise<void>((resolve) => { setTimeout(resolve, 450); }));

beforeEach(() => {
  batchNumber = 0;
  confirmed = false;
  // Como el backend: los códigos tienen dueño en cuanto los productos existen.
  conflictResponse = async () => (confirmed ? [conflict] : []);
  confirmResponse = confirmOk;
  statusResponse = async () => batch("Completed");
  useSessionStore.setState({ isLoaded: true, authorization: { permissions: ["items.view"] } } as never);

  post = vi.spyOn(api, "post").mockImplementation((async (url: string) => {
    if (url === CONFLICTS_URL) return { data: { data: await conflictResponse() } };
    if (url === BASE) {
      batchNumber++;
      confirmed = false;
      return { data: { data: batch("Draft") } };
    }
    if (url.endsWith("/upload")) return { data: { data: batch("Uploaded") } };
    if (url.endsWith("/validate")) return { data: { data: batch("Validated") } };
    if (url.endsWith("/confirm")) return { data: { data: await confirmResponse() } };
    throw new Error(`POST no esperado: ${url}`);
  }) as never);
  vi.spyOn(api, "get").mockImplementation((async (url: string) => {
    if (!url.endsWith("/preview")) return { data: { data: await statusResponse() } };
    const code = `SKU-${batchNumber}`;
    return { data: { data: { pageNumber: 1, pageSize: 25, totalCount: 1, items: [{
      id: `r${batchNumber}`, rowNumber: 2, hasBlockingIssue: false, isImported: false,
      createdBusinessPartnerId: null, rawData: { SKU: code }, issues: [],
      itemCodes: [{ kind: "Sku", code, row: "2", targetKey: `r${batchNumber}` }],
    }] } } };
  }) as never);
});
afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
});

function renderWizard() {
  return render(
    <I18nProvider>
      <MemoryRouter>
        <ImportWizardPage
          importType="Items"
          templateFileName="plantilla.xlsx"
          title="Catálogo de Productos"
          helpText=""
          requiredFieldsHint=""
          resultRoute="/products/items"
          resultRouteLabel="Ver ítems"
          resultEntityLabelPlural="productos"
        />
      </MemoryRouter>
    </I18nProvider>,
  ).container;
}
function upload(container: HTMLElement) {
  fireEvent.change(container.querySelector("input[type=file]")!, {
    target: { files: [new File(["x"], "productos.xlsx")] },
  });
}
async function confirm() {
  fireEvent.click(await screen.findByRole("button", { name: "Confirmar importación" }));
  fireEvent.click(await screen.findByRole("button", { name: "Confirmar" }));
}
const conflictAlert = () => screen.queryByText(/duplicado: SKU-/);

describe("ImportWizardPage — conflictos de códigos por etapa", () => {
  it("consulta y muestra los conflictos reales antes de confirmar", async () => {
    conflictResponse = async () => [conflict];
    upload(renderWizard());

    expect(await screen.findByText("SKU duplicado: SKU-1")).toBeTruthy();
    expect(screen.getByText(/Arroz 1 kg/)).toBeTruthy();
    expect(conflictChecks()).toEqual([["SKU-1"]]);
  });

  it("no vuelve a consultar ni advierte después de confirmar", async () => {
    upload(renderWizard());
    await waitFor(() => expect(conflictChecks()).toHaveLength(1));
    await confirm();

    await screen.findByText(/Se importaron 1 productos correctamente/);
    await settle();
    expect(conflictChecks()).toHaveLength(1);
    expect(conflictAlert()).toBeNull();
  });

  it("descarta una respuesta de conflictos que llega después de confirmar", async () => {
    let answerLate!: (value: unknown) => void;
    conflictResponse = () => new Promise((resolve) => { answerLate = resolve; });
    upload(renderWizard());
    await waitFor(() => expect(conflictChecks()).toHaveLength(1));
    await confirm();
    await screen.findByText(/Se importaron 1 productos correctamente/);

    await act(async () => answerLate([conflict]));
    await settle();
    expect(conflictChecks()).toHaveLength(1);
    expect(conflictAlert()).toBeNull();
  });

  it("conserva el éxito y solo avisa si falla la lectura posterior del estado", async () => {
    statusResponse = () => Promise.reject(new Error("red"));
    upload(renderWizard());
    await waitFor(() => expect(conflictChecks()).toHaveLength(1));
    await confirm();

    await screen.findByText(/Se importaron 1 productos correctamente/);
    await settle();
    expect(screen.getByText("No se pudo actualizar el estado del lote.")).toBeTruthy();
    expect(screen.queryByText("No se pudo completar la operación.")).toBeNull();
    expect(screen.getByText(/Se importaron 1 productos correctamente/)).toBeTruthy();
    expect(screen.queryByRole("button", { name: "Confirmar importación" })).toBeNull();
    expect(post.mock.calls.filter(([url]: unknown[]) => String(url).endsWith("/confirm"))).toHaveLength(1);
    expect(conflictChecks()).toHaveLength(1);
    expect(conflictAlert()).toBeNull();
  });

  it("repite la comprobación y muestra conflictos si la confirmación falla", async () => {
    confirmResponse = () => {
      // Otro usuario creó el código entre la validación y la confirmación.
      conflictResponse = async () => [conflict];
      return Promise.reject(new Error("Ya existe un ítem con SKU 'SKU-1'."));
    };
    upload(renderWizard());
    await waitFor(() => expect(conflictChecks()).toHaveLength(1));
    expect(conflictAlert()).toBeNull();
    await confirm();

    expect(await screen.findByText("SKU duplicado: SKU-1")).toBeTruthy();
    expect(conflictChecks()).toHaveLength(2);
    expect(screen.getByText("No se pudo completar la operación.")).toBeTruthy();
    expect(screen.queryByText(/Se importaron|Importación confirmada/)).toBeNull();
    expect(screen.getByRole("button", { name: "Confirmar importación" })).toBeTruthy();
  });

  it("vuelve a detectar conflictos en una nueva importación", async () => {
    const container = renderWizard();
    upload(container);
    await waitFor(() => expect(conflictChecks()).toHaveLength(1));
    await confirm();
    fireEvent.click(await screen.findByRole("button", { name: "Nueva importación" }));
    conflictResponse = async () => [{ ...conflict, code: "SKU-2" }];
    upload(container);

    expect(await screen.findByText("SKU duplicado: SKU-2")).toBeTruthy();
    expect(conflictChecks()).toEqual([["SKU-1"], ["SKU-2"]]);
  });
});
