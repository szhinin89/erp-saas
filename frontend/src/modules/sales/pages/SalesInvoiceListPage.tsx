import { useNavigate } from "react-router-dom";
import { PageShell } from "../../../components/PageShell";
import { ZHCard } from "../../../components/zh/ZHCard";
import { ZHBtn } from "../../../components/zh/ZHForm";
import { ZHIconButton } from "../../../components/zh/ZHIconButton";
import { useRideActions } from "../../ride/facades/rideGenerationFacade";
import type { SalesListItemDto } from "../api/salesService";
import { SalesInvoiceList } from "../components/SalesInvoiceList";
import { useSalesInvoiceList } from "../hooks/useSalesInvoiceList";
import { isSalesInvoiceRideAvailable } from "../utils/salesEmissionType";
import "../styles/sales-invoice.css";

/**
 * SALES-POS-WORKSPACE-01 — Facturas de venta (`/sales/invoices`): historial administrativo,
 * separado del Punto de venta (`/sales`). Reabrir una factura o borrador usa la entrada
 * existente `/sales?invoiceId=`, que hidrata el POS por el flujo vigente (`loadForEdit`).
 */
export function SalesInvoiceListPage() {
  const navigate = useNavigate();
  const ride = useRideActions("Sales");
  const list = useSalesInvoiceList();

  const renderActions = (inv: SalesListItemDto) => {
    const verb = inv.status === "Draft" ? "Reintentar emisión de" : "Ver / Editar";
    return (
      <>
        <ZHIconButton
          icon={inv.status === "Draft" ? "replay" : "edit"}
          title={`${verb} factura ${inv.invoiceNumber}`}
          ariaLabel={`${verb} factura ${inv.invoiceNumber}`}
          onClick={() => navigate(`/sales?invoiceId=${encodeURIComponent(inv.id)}`)}
        />
        {inv.status === "Authorized" && (
          <ZHIconButton
            icon="history"
            title="Ver Movimiento de Inventario"
            ariaLabel={`Ver movimiento de inventario de factura ${inv.invoiceNumber}`}
            onClick={() => navigate(`/inventory/kardex?docId=${inv.id}&docType=SalesInvoice`)}
          />
        )}
        {isSalesInvoiceRideAvailable(inv) && (
          <ZHIconButton
            icon="picture_as_pdf"
            title="Ver RIDE"
            ariaLabel={`Ver RIDE de factura ${inv.invoiceNumber}`}
            disabled={ride.ridePending}
            onClick={() => void ride.handleViewRide(inv.id)}
          />
        )}
      </>
    );
  };

  return (
    <PageShell
      title="Facturas de venta"
      subtitle="Historial de facturas y borradores; la venta se registra en el Punto de venta"
      action={
        <ZHBtn type="button" variant="primary" onClick={() => navigate("/sales")}>
          <span className="material-symbols-outlined zh-icon-md">point_of_sale</span>
          Punto de venta
        </ZHBtn>
      }
    >
      <ZHCard
        title="Listado"
        actions={
          <ZHBtn variant="ghost" size="sm" type="button" onClick={list.refresh} disabled={list.loading}>
            Actualizar
          </ZHBtn>
        }
      >
        <SalesInvoiceList list={list} renderActions={renderActions} />
      </ZHCard>
    </PageShell>
  );
}
