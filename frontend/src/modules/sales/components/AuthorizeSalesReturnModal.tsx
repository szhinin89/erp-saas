import Decimal from "decimal.js";
import { receivableLookupFacade } from "../../finance/facades/receivableLookupFacade";
import { useEffect, useRef, useState } from "react";
import { ZHModal } from "../../../components/zh/ZHModal";
import { ZHFormActions, ZHBtn } from "../../../components/zh/ZHForm";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { message } from "../../../lib/messages";
import { formatApiRequestError, readApiErrorMessage } from "../../lib/apiError";
import { ZHMoneyValue } from "../../../components/zh/ZHMoneyValue";
import { formatMoney } from "../../../lib/sanitizers";
import {
  salesReturnService,
  type SalesReturnDto,
} from "../api/salesReturnService";
import { REFUND_METHOD_LABELS } from "../constants/salesReturnRefundMethods";
import { usePrecisionDecimals } from "../../../hooks/usePrecisionPolicy";

interface Props {
  open: boolean;
  salesReturn: SalesReturnDto | null;
  onClose: () => void;
  onAuthorized: (updated: SalesReturnDto) => void;
}

/**
 * SALES-RETURN-CUSTOMER-ADVANCE-01 — confirma la autorización de la devolución. El backend
 * liquida el total bajo el lock de la CxC: crédito a la CxC hasta su saldo pendiente vigente y
 * el excedente como anticipo del cliente, sin caja ni banco. El modal solo muestra la
 * liquidación prevista con el saldo consultado (informativa: puede cambiar si hay cobros
 * concurrentes) y llama a `POST /api/v1/sales/returns/{id}/authorize` sin asignaciones.
 */
export function AuthorizeSalesReturnModal({
  open,
  salesReturn,
  onClose,
  onAuthorized,
}: Props) {
  const moneyDecimals = usePrecisionDecimals("money"); // presentación (04F)
  const [saving, setSaving] = useState(false);
  const [submitError, setSubmitError] = useState("");
  const submittingRef = useRef(false);
  const [reload, setReload] = useState(0);
  const [lookup, setLookup] = useState<{
    key: string; status: "loading" | "ready" | "error"; balance?: number; detail?: string;
  }>({ key: "", status: "loading" });
  const returnId = salesReturn?.id;
  const invoiceId = salesReturn?.salesInvoiceId;
  const lookupKey = `${returnId}:${invoiceId}:${salesReturn?.grandTotal}`;
  const ready = open && lookup.key === lookupKey && lookup.status === "ready";
  const blocked = saving || !ready;

  const grandTotal = salesReturn?.grandTotal ?? 0;

  useEffect(() => {
    setSubmitError("");
  }, [open, returnId, invoiceId, grandTotal]);

  useEffect(() => {
    if (!open || !invoiceId) return;
    let active = true;
    setLookup({ key: lookupKey, status: "loading" });
    void receivableLookupFacade.byInvoice(invoiceId).then((receivable) => {
      if (!active) return;
      if (receivable?.status === "cancelled") {
        setLookup({ key: lookupKey, status: "error", detail: "La CxC asociada está anulada. Revise la factura antes de autorizar." });
        return;
      }
      setLookup({ key: lookupKey, status: "ready", balance: receivable?.balanceDue ?? 0,
        detail: receivable ? undefined : "La factura no tiene CxC asociada." });
    }).catch((error: unknown) => {
      if (!active) return;
      setLookup({ key: lookupKey, status: "error", detail: formatApiRequestError(error, {
        generic: "No se pudo consultar el saldo de la CxC. Reintente para continuar.",
      }) });
    });
    return () => { active = false; };
  }, [open, invoiceId, lookupKey, reload]);

  const receivableCredit = Decimal.min(grandTotal, Decimal.max(lookup.balance ?? 0, 0));
  const customerAdvance = new Decimal(grandTotal).minus(receivableCredit);
  const preview = [
    { method: "ReceivableCredit" as const, amount: receivableCredit },
    { method: "CustomerAdvance" as const, amount: customerAdvance },
  ].filter((row) => row.amount.greaterThan(0));

  const handleClose = () => {
    if (saving) return;
    setSubmitError("");
    onClose();
  };

  const onConfirm = async () => {
    if (submittingRef.current || !salesReturn || !ready) return;
    submittingRef.current = true;
    setSubmitError("");
    setSaving(true);
    try {
      const updated = await salesReturnService.authorize(salesReturn.id);
      message.success(`Devolución ${updated.returnNumber} autorizada correctamente.`);
      onAuthorized(updated);
      onClose();
    } catch (err: unknown) {
      setLookup({ key: lookupKey, status: "error", detail: "Actualice el saldo antes de volver a confirmar." });
      setSubmitError(
        readApiErrorMessage(err) ||
          formatApiRequestError(err, { generic: "No se pudo autorizar la devolución." }),
      );
    } finally {
      submittingRef.current = false;
      setSaving(false);
    }
  };

  if (!salesReturn) return null;

  return (
    <ZHModal
      open={open}
      onClose={handleClose}
      size="md"
      title="Autorizar devolución"
      subtitle={`${salesReturn.returnNumber} — Total de la devolución: ${formatMoney(grandTotal, moneyDecimals)}`}
      footer={
        <ZHFormActions
          onCancel={handleClose}
          onSave={() => { void onConfirm(); }}
          hideDraft
          disableSave={blocked}
          labels={{ cancel: "Cancelar", save: saving ? "Autorizando..." : "Autorizar" }}
        />
      }
    >
      <div>
        {!ready ? (
          <ZHPageNotice variant={lookup.status === "error" ? "error" : "info"}
            message={lookup.status === "error" ? "No se puede autorizar" : "Consultando saldo de CxC..."}
            detail={lookup.key === lookupKey ? lookup.detail : undefined} />
        ) : (
          <ZHPageNotice variant="info" message={`Saldo pendiente CxC: ${formatMoney(lookup.balance ?? 0, moneyDecimals)}`}
            detail={`${lookup.detail ?? ""} El sistema acredita la CxC hasta su saldo pendiente y registra el excedente como anticipo del cliente. Sin movimiento de caja.`.trim()} />
        )}
        <ZHBtn type="button" variant="secondary" disabled={saving || (lookup.status === "loading" && lookup.key === lookupKey)}
          onClick={() => setReload((value) => value + 1)}>
          {lookup.status === "error" ? "Reintentar consulta" : "Actualizar saldo"}
        </ZHBtn>

        {ready && preview.map((row) => (
          <div key={row.method} className="sr-refund-summary">
            <span>{REFUND_METHOD_LABELS[row.method]}</span>
            <ZHMoneyValue value={row.amount.toNumber()} precision="money" currencySymbol="" />
          </div>
        ))}

        {submitError ? (
          <ZHPageNotice variant="error" message="Error" detail={submitError} />
        ) : null}

      </div>
    </ZHModal>
  );
}
