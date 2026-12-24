import { useEffect, useState } from "react";
import { ZHBtn } from "../../../components/zh/ZHForm";
import { ZHIconButton } from "../../../components/zh/ZHIconButton";
import { ZHModal } from "../../../components/zh/ZHModal";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { LoadingState } from "../../../components/PageShell";
import { useRideActions } from "../../ride/facades/rideGenerationFacade";
import type { SalesListItemDto } from "../api/salesService";
import { useSalesInvoiceDetail } from "../hooks/useSalesInvoiceDetail";
import { useSalesInvoiceList } from "../hooks/useSalesInvoiceList";
import { isSalesInvoiceRideAvailable } from "../utils/salesEmissionType";
import { SalesInvoiceList } from "./SalesInvoiceList";
import { SalesInvoiceReadOnlyDetail } from "./SalesInvoiceReadOnlyDetail";

/**
 * SALES-POS-WORKSPACE-01 — «Consultar factura» desde el POS: listado + detalle de solo lectura en
 * un `ZHModal`. Se monta únicamente mientras está abierto, así que la consulta ocurre al abrirlo y
 * desmontarlo descarta cualquier respuesta pendiente. No recibe el contexto del POS: nunca ejecuta
 * `resetForm`/`loadForEdit` ni altera la venta activa. Al cerrarse devuelve el foco al control que
 * lo abrió.
 */
export function SalesInvoiceLookupModal({ onClose }: { onClose: () => void }) {
  const list = useSalesInvoiceList();
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const detail = useSalesInvoiceDetail(selectedId);
  const ride = useRideActions("Sales");

  // Punto de entrada capturado en el primer render: antes de que ZHModal enfoque su primer control.
  const [entryPoint] = useState(() =>
    document.activeElement instanceof HTMLElement ? document.activeElement : null,
  );
  useEffect(() => () => entryPoint?.focus(), [entryPoint]);

  const renderActions = (inv: SalesListItemDto) => (
    <>
      <ZHIconButton
        icon="visibility"
        title={`Ver detalle de factura ${inv.invoiceNumber}`}
        ariaLabel={`Ver detalle de factura ${inv.invoiceNumber}`}
        onClick={() => setSelectedId(inv.id)}
      />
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

  // Solo el detalle de la factura seleccionada: nunca uno anterior mientras llega el nuevo.
  const invoice = detail.invoice?.id === selectedId ? detail.invoice : null;
  const footer = selectedId ? (
    <>
      {invoice && isSalesInvoiceRideAvailable(invoice) && (
        <>
          <ZHBtn variant="secondary" size="sm" disabled={ride.ridePending} onClick={() => void ride.handleViewRide(invoice.id)}>
            <span className="material-symbols-outlined zh-icon-lg">picture_as_pdf</span>
            Ver RIDE
          </ZHBtn>
          <ZHBtn
            variant="secondary"
            size="sm"
            disabled={ride.ridePending}
            onClick={() => void ride.handleDownloadRide(invoice.id, invoice.invoiceNumber)}
          >
            <span className="material-symbols-outlined zh-icon-lg">download</span>
            Descargar RIDE
          </ZHBtn>
        </>
      )}
      <ZHBtn variant="secondary" onClick={() => setSelectedId(null)}>Volver al listado</ZHBtn>
      <ZHBtn variant="primary" onClick={onClose}>Cerrar</ZHBtn>
    </>
  ) : (
    <>
      <ZHBtn variant="secondary" onClick={list.refresh} disabled={list.loading}>Actualizar</ZHBtn>
      <ZHBtn variant="primary" onClick={onClose}>Cerrar</ZHBtn>
    </>
  );

  return (
    <ZHModal
      open
      onClose={onClose}
      size="2xl"
      title={invoice ? `Factura ${invoice.invoiceNumber}` : "Consultar factura"}
      subtitle="Solo lectura — la venta en curso no se modifica"
      footer={footer}
    >
      {!selectedId && <SalesInvoiceList list={list} renderActions={renderActions} />}
      {selectedId && detail.loading && <LoadingState />}
      {selectedId && detail.error && (
        <ZHPageNotice variant="error" message="No se pudo cargar la factura." detail={detail.error} />
      )}
      {selectedId && invoice && <SalesInvoiceReadOnlyDetail invoice={invoice} />}
    </ZHModal>
  );
}
