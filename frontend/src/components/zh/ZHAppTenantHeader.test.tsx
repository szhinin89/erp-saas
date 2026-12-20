// @vitest-environment jsdom
import { act, cleanup, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { I18nProvider } from "../../i18n/i18n";
import { useActiveBranchStore } from "../../store/activeBranchStore";
import { useAuthStore } from "../../store/authStore";
import { useSessionStore } from "../../store/sessionStore";
import { ZHAppTenantHeader } from "./ZHAppTenantHeader";

function renderHeader() {
  return render(
    <I18nProvider>
      <ZHAppTenantHeader />
    </I18nProvider>,
  );
}

describe("ZHAppTenantHeader", () => {
  beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
    useAuthStore.setState({
      user: {
        userId: "user-1",
        fullName: "Ana Perez",
        username: "ana",
        email: "ana@test.com",
        role: "Admin",
        tenantId: "tenant-1",
        companyId: "company-1",
      },
      token: null,
      isAuthenticated: true,
      hasHydrated: true,
      companySessionVersion: 0,
    });
    useSessionStore.setState({
      tenant: {
        id: "company-1",
        displayName: "Comercial Andrade S.A.",
        logo: null,
        timezone: "America/Guayaquil",
      },
    });
    useActiveBranchStore.setState({
      branch: { id: "branch-1", name: "Matriz", isMainBranch: true },
    });
  });

  afterEach(() => {
    cleanup();
    useAuthStore.setState({
      user: null,
      token: null,
      isAuthenticated: false,
      hasHydrated: false,
      companySessionVersion: 0,
    });
    useSessionStore.setState({
      tenant: null,
      identity: null,
      authorization: null,
      preferences: null,
      isLoaded: false,
    });
    useActiveBranchStore.setState({ branch: null });
    localStorage.clear();
    sessionStorage.clear();
  });

  it("muestra empresa activa, sucursal activa y rol", () => {
    renderHeader();

    expect(screen.queryByText(/Modo empresa|Company mode/)).toBeNull();
    expect(screen.getByText("Matriz")).toBeTruthy();
    expect(screen.getAllByText("Admin")).toHaveLength(1);
    expect(screen.getByText("Sesi\u00f3n")).toBeTruthy();
    expect(screen.getByText("Comercial Andrade S.A.")).toBeTruthy();
    expect(screen.queryByRole("button", { name: /pr\u00f3ximamente/i })).toBeNull();
    expect(document.querySelector(".zh-app-tenantAvatarStatus, .zh-app-header__actionDot")).toBeNull();
  });

  it("muestra fallback cuando hay empresa pero no hay sucursal activa", () => {
    useActiveBranchStore.setState({ branch: null });

    renderHeader();

    expect(
      screen.getByText("Seleccionar sucursal"),
    ).toBeTruthy();
    expect(screen.getByText("Admin")).toBeTruthy();
  });

  it("deja de mostrar la sucursal anterior cuando se limpia activeBranchStore", () => {
    renderHeader();

    expect(screen.getByText("Matriz")).toBeTruthy();

    act(() => {
      useActiveBranchStore.getState().clear();
    });

    expect(screen.queryByText("Matriz")).toBeNull();
    expect(
      screen.getByText("Seleccionar sucursal"),
    ).toBeTruthy();
  });
});
