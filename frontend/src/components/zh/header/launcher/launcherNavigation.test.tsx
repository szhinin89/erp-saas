import { UnsavedChangesTestBoundary } from "../../../../test/UnsavedChangesTestBoundary";
// @vitest-environment jsdom
import { afterEach, describe, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { createMemoryRouter, Outlet, RouterProvider, useLocation } from "react-router-dom";
import { useState } from "react";
import { ZHAppLauncher } from "../ZHAppLauncher";
import { I18nProvider } from "../../../../i18n/i18n";
import { useUnsavedChangesGuard } from "../../../../hooks/useUnsavedChangesGuard";
import { useAuthStore } from "../../../../store/authStore";
import { message } from "../../../../lib/messages";
import { LauncherMenuItem } from "./LauncherMenuItem";

vi.mock("../../../../lib/messages", () => ({ message: { confirm: vi.fn() } }));
afterEach(() => { cleanup(); vi.clearAllMocks(); });
const item = { id: "products", to: "/items", label: "Productos" };
const t = (key: string) => key;

describe("navegación segura del launcher", () => {
  it.each(["/items", "/purchases", "/sales", "/customers", "/suppliers", "/unknown"])("el clic normal navega en la misma pestaña desde %s", (path) => {
    const onNavigate = vi.fn();
    render(<LauncherMenuItem item={item} currentPath={path} depth={0} onNavigate={onNavigate} isFavorite={() => false} toggleFavorite={vi.fn()} t={t} />);
    const link = screen.getByRole("link", { name: "Productos" });
    expect(link.getAttribute("target")).toBeNull();
    expect(fireEvent.click(link)).toBe(false);
    expect(onNavigate).toHaveBeenCalledWith("/items");
  });
  it("no intercepta clics modificados y mantiene una acción externa independiente", () => {
    const onNavigate = vi.fn();
    render(<LauncherMenuItem item={item} currentPath="/dashboard" depth={0} onNavigate={onNavigate} isFavorite={() => false} toggleFavorite={vi.fn()} t={t} />);
    const link = screen.getByRole("link", { name: "Productos" });
    expect(link.getAttribute("target")).toBeNull();
    // Observa el evento DESPUÉS de React y evita que jsdom intente abrir un documento.
    const prevented: boolean[] = [];
    const stopNative = (event: MouseEvent) => { prevented.push(event.defaultPrevented); event.preventDefault(); };
    document.addEventListener("click", stopNative);
    try {
    for (const modifier of [{ ctrlKey: true }, { metaKey: true }, { shiftKey: true }, { altKey: true }, { button: 1 }]) {
      fireEvent.click(link, modifier);
      expect(prevented.at(-1)).toBe(false);
    }
    expect(onNavigate).not.toHaveBeenCalled();
    const external = screen.getByRole("link", { name: /openInNewTab/ });
    expect(external.getAttribute("target")).toBe("_blank");
    fireEvent.click(external);
    expect(onNavigate).not.toHaveBeenCalled();
    fireEvent.click(link);
    expect(prevented.at(-1)).toBe(true);
    expect(onNavigate).toHaveBeenCalledWith("/items");
    } finally { document.removeEventListener("click", stopNative); }
  });

  it.each([false, true])("favoritos: confirmar=%s usa el guard oficial y conserva el formulario al cancelar", async (confirmed) => {
    useAuthStore.setState({ isAuthenticated: true });
    vi.mocked(message.confirm).mockResolvedValue(confirmed);
    function Form() {
      const [value, setValue] = useState("");
      useUnsavedChangesGuard(value !== "");
      return <input aria-label="dato" value={value} onChange={(e) => setValue(e.target.value)} />;
    }
    function Shell() {
      const location = useLocation();
      return <><ZHAppLauncher mainMenuGroups={[{ id: "inventory", label: "Inventario", icon: "inventory", isActive: true, items: [item] }]} loading={false} isFavorite={() => true} toggleFavorite={vi.fn()} t={t} /><div data-testid="path">{location.pathname}</div><Outlet /></>;
    }
    const router = createMemoryRouter([{ element: <UnsavedChangesTestBoundary />, children: [{ element: <Shell />, children: [{ path: "/customers/id", element: <Form /> }, { path: "/items", element: <p>Destino</p> }] }] }], { initialEntries: ["/customers/id"] });
    render(<I18nProvider><RouterProvider router={router} /></I18nProvider>);
    fireEvent.change(screen.getByLabelText("dato"), { target: { value: "sin guardar" } });
    fireEvent.click(screen.getByRole("button", { name: "app.header.appLauncher" }));
    fireEvent.click(screen.getAllByRole("link", { name: "Productos" })[0]);
    await waitFor(() => expect(message.confirm).toHaveBeenCalledTimes(1));
    await waitFor(() => expect(screen.getByTestId("path").textContent).toBe(confirmed ? "/items" : "/customers/id"));
    if (!confirmed) expect((screen.getByLabelText("dato") as HTMLInputElement).value).toBe("sin guardar");
  });
});
