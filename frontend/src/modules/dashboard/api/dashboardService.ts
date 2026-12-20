import { apiGet } from "../../lib/apiEnvelope";

export interface DashboardKpisDto {
  salesMtd: number;
  invoicesMtd: number;
  salesYtd: number;

  pendingArTotal: number;
  pendingArCount: number;
  overdueArTotal: number;
  overdueArCount: number;

  pendingApTotal: number;
  pendingApCount: number;
  overdueApTotal: number;
  overdueApCount: number;

  lowStockSkuCount: number;
  outOfStockSkuCount: number;

  asOf: string;
  month: number;
  year: number;
  /** ZH-PLATFORM-F3: secciones fuera del techo comercial (valores en cero). Vacío en Standalone. */
  hiddenSections?: Array<
    "sales" | "receivables" | "payables" | "inventory"
  > | null;
}

export const dashboardService = {
  getKpis: () => {
    return apiGet<DashboardKpisDto>("/api/v1/dashboard/kpis");
  },
};
