// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { useAuthStore } from "../../store/authStore";
import { useActiveBranchStore } from "../../store/activeBranchStore";
import { useSessionStore } from "../../store/sessionStore";
import { useElectronicInvoicingStatusStore } from "../../store/electronicInvoicingStatusStore";
import type { AuthResponse } from "../../types/auth";
import { companyLookupFacade } from "../company-management/facades/companyLookupFacade";
import { loadPrecisionPolicy } from "../../lib/config/precisionPolicy.config";
import { clearOperationalContext } from "./clearOperationalContext";
import { syncCompanySelection } from "./syncCompanySelection";

vi.mock("../company-management/facades/companyLookupFacade", () => ({
  companyLookupFacade: { getCurrent: vi.fn() },
}));

vi.mock("../../lib/config/precisionPolicy.config", () => ({
  loadPrecisionPolicy: vi.fn(),
  clearPrecisionPolicy: vi.fn(),
}));

vi.mock("../../lib/session/devSessionLog", () => ({
  logDevSessionContext: vi.fn(),
}));

vi.mock("./clearOperationalContext", () => ({
  clearOperationalContext: vi.fn(),
}));

const authResponse: AuthResponse = {
  userId: "user-1",
  fullName: "Ana Perez",
  username: "ana",
  email: "ana@test.com",
  role: "Admin",
  tenantId: "tenant-1",
  companyId: "company-2",
  token: "access-token",
  refreshToken: "refresh-token",
  refreshTokenExpiry: "2026-09-01T12:00:00Z",
};

const originalAuthLogin = useAuthStore.getState().login;
const originalSessionRefresh = useSessionStore.getState().refresh;
const originalElectronicStatusRefresh =
  useElectronicInvoicingStatusStore.getState().refresh;

describe("syncCompanySelection", () => {
  const order: string[] = [];

  beforeEach(() => {
    order.length = 0;
    vi.clearAllMocks();

    useAuthStore.setState({
      user: {
        userId: "user-1",
        fullName: "Ana Perez",
        username: "ana",
        email: "ana@test.com",
        role: "User",
        tenantId: "tenant-1",
        companyId: "company-1",
      },
      token: "old-token",
      isAuthenticated: true,
      hasHydrated: true,
      companySessionVersion: 0,
      login: vi.fn((response: AuthResponse) => {
        order.push("login");
        originalAuthLogin(response);
      }),
    });

    useActiveBranchStore.setState({
      branch: { id: "old-branch", name: "Sucursal anterior", isMainBranch: false },
    });

    useSessionStore.setState({
      refresh: vi.fn(async () => {
        order.push("sessionStore.refresh");
      }),
    });
    useElectronicInvoicingStatusStore.setState({
      refresh: vi.fn(async () => {
        order.push("electronicInvoicingStatusStore.refresh");
      }),
    });

    vi.mocked(clearOperationalContext).mockImplementation(() => {
      order.push("clearOperationalContext");
    });
    vi.mocked(companyLookupFacade.getCurrent).mockImplementation(async () => {
      order.push("companyLookupFacade.getCurrent");
      return null;
    });
    vi.mocked(loadPrecisionPolicy).mockImplementation(async () => {
      order.push("loadPrecisionPolicy");
      return {
        profileType: "StandardCommercial",
        salesUnitPriceDecimals: 2,
        purchaseUnitPriceDecimals: 4,
        quantityDecimals: 4,
        percentageDecimals: 2,
        unitCostDecimals: 6,
        averageCostDecimals: 6,
        conversionFactorDecimals: 6,
        settlementToleranceAmount: 0.01,
        isLocked: false,
        lockedAt: null,
        lockedReason: null,
        moneyDecimals: 2,
        taxDecimals: 2,
        accountingDecimals: 2,
        fiscalPercentageDecimals: 2,
        warehouseCapacityDecimals: 4,
        creditInstallmentPercentageDecimals: 2,
        packagingWeightDecimals: 3,
        costAllocationDecimals: 6,
        exactAmountDecimals: 20,
        baseQuantityDecimals: 16,
      };
    });
  });

  afterEach(() => {
    useAuthStore.setState({
      user: null,
      token: null,
      isAuthenticated: false,
      hasHydrated: false,
      companySessionVersion: 0,
      login: originalAuthLogin,
    });
    useActiveBranchStore.setState({ branch: null });
    useSessionStore.setState({ refresh: originalSessionRefresh });
    useElectronicInvoicingStatusStore.setState({
      refresh: originalElectronicStatusRefresh,
    });
  });

  it("aplica login nuevo, limpia el contexto operativo antes de refrescar secundarios y actualiza companyId", async () => {
    await syncCompanySelection(authResponse);

    expect(order[0]).toBe("login");
    expect(order[1]).toBe("clearOperationalContext");
    expect(order.slice(2).sort()).toEqual(
      [
        "companyLookupFacade.getCurrent",
        "electronicInvoicingStatusStore.refresh",
        "loadPrecisionPolicy",
        "sessionStore.refresh",
      ].sort(),
    );

    expect(useAuthStore.getState().user?.companyId).toBe("company-2");
    expect(clearOperationalContext).toHaveBeenCalledTimes(1);
  });

  it("no deja pendiente la limpieza del contexto si un refresh secundario falla", async () => {
    vi.mocked(loadPrecisionPolicy).mockImplementation(async () => {
      order.push("loadPrecisionPolicy");
      throw new Error("network error");
    });

    await syncCompanySelection(authResponse);

    expect(order).toContain("clearOperationalContext");
    expect(order.indexOf("clearOperationalContext")).toBeLessThan(
      order.indexOf("loadPrecisionPolicy"),
    );
  });
});
