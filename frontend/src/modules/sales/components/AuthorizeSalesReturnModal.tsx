import { useUnsavedChangesGuard } from "../../../hooks/useUnsavedChangesGuard";
import Decimal from "decimal.js";
import { receivableLookupFacade } from "../../finance/facades/receivableLookupFacade";
import { useEffect, useRef, useState } from "react";
import { useFieldArray, useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { ZHModal } from "../../../components/zh/ZHModal";
import { ZHField, ZHFormActions, ZHBtn } from "../../../components/zh/ZHForm";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { ZhDecimalInput } from "../../../components/zh/inputs/ZhDecimalInput";
import { ZhSelect } from "../../../components/zh/inputs/ZhSelect";
import { message } from "../../../lib/messages";
import { applyServerErrors } from "../../lib/validationErrors";
import { formatApiRequestError, readApiErrorMessage } from "../../lib/apiError";
import { ZHMoneyValue } from "../../../components/zh/ZHMoneyValue";
import { formatMoney } from "../../../lib/sanitizers";
import {
  buildAuthorizeSalesReturnSchema,
  type AuthorizeSalesReturnFormValues,
} from "../schemas/salesReturnSchema";
import {
  salesReturnService,
  type SalesReturnDto,
  type SalesReturnRefundMethod,
} from "../api/salesReturnService";
import { usePrecisionDecimals } from "../../../hooks/usePrecisionPolicy";

interface Props {
  open: boolean;
  salesReturn: SalesReturnDto | null;
  onClose: () => void;
  onAuthorized: (updated: SalesReturnDto) => void;
}

const METHOD_OPTIONS: { value: SalesReturnRefundMethod; label: string }[] = [
  { value: "Cash", label: "Efectivo (Caja)" },
  { value: "ReceivableCredit", label: "Crédito a Cuenta por Cobrar" },
];

/**
 * Propone el reembolso con el saldo vigente; el operador edita y confirma
 * explícitamente las asignaciones antes de llamar a
 * `POST /api/v1/sales/returns/{id}/authorize`. La validación real de
 * Σ Amount == GrandTotal la hace el dominio en el backend — este modal solo
 * anticipa el mismo chequeo para dar feedback inmediato (misma filosofía que
 * RegisterCollectionModal en Finance).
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
  const proposalInitialized = useRef(false);
  const returnId = salesReturn?.id;
  const invoiceId = salesReturn?.salesInvoiceId;
  const lookupKey = `${returnId}:${invoiceId}:${salesReturn?.grandTotal}`;
  const ready = open && lookup.key === lookupKey && lookup.status === "ready";
  const blocked = saving || !ready;

  const grandTotal = salesReturn?.grandTotal ?? 0;
  const {
    control,
    register,
    handleSubmit,
    reset,
    setError,
    watch,
    formState: { isDirty: navigationDirty, errors },
  } = useForm<AuthorizeSalesReturnFormValues>({
    resolver: zodResolver(buildAuthorizeSalesReturnSchema(grandTotal, moneyDecimals)),
    defaultValues: { refundAllocations: [] },
  });
  useUnsavedChangesGuard((open) && navigationDirty);
  const { fields, append, remove } = useFieldArray({
    control,
    name: "refundAllocations",
  });

  useEffect(() => {
    proposalInitialized.current = false;
    reset({ refundAllocations: [] });
    setSubmitError("");
  }, [open, returnId, invoiceId, grandTotal, reset]);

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
      const balance = receivable?.balanceDue ?? 0;
      if (!proposalInitialized.current) {
        const credit = Decimal.min(grandTotal, balance);
        const cash = new Decimal(grandTotal).minus(credit);
        reset({ refundAllocations: [
          ...(credit.greaterThan(0) ? [{ method: "ReceivableCredit" as const, amount: credit.toNumber() }] : []),
          ...(cash.greaterThan(0) ? [{ method: "Cash" as const, amount: cash.toNumber() }] : []),
        ] });
        proposalInitialized.current = true;
      }
      setLookup({ key: lookupKey, status: "ready", balance,
        detail: receivable ? undefined : "La factura no tiene CxC asociada." });
    }).catch((error: unknown) => {
      if (!active) return;
      setLookup({ key: lookupKey, status: "error", detail: formatApiRequestError(error, {
        generic: "No se pudo consultar el saldo de la CxC. Reintente para continuar.",
      }) });
    });
    return () => { active = false; };
  }, [open, invoiceId, lookupKey, grandTotal, reset, reload]);

  const allocations = watch("refundAllocations");
  const sum = (allocations ?? []).reduce((acc, a) => acc.plus(Number(a.amount) || 0), new Decimal(0)).toNumber();
  const remaining = new Decimal(grandTotal).minus(sum).toNumber();

  const handleClose = () => {
    if (saving) return;
    setSubmitError("");
    onClose();
  };

  const onValid = handleSubmit(async (values) => {
    if (submittingRef.current || !salesReturn || !ready) return;
    submittingRef.current = true;
    setSubmitError("");
    setSaving(true);
    try {
      const updated = await salesReturnService.authorize(salesReturn.id, {
        refundAllocations: values.refundAllocations,
      });
      message.success(`Devolución ${updated.returnNumber} autorizada correctamente.`);
      onAuthorized(updated);
      onClose();
    } catch (err: unknown) {
      setLookup({ key: lookupKey, status: "error", detail: "Actualice el saldo y revise las asignaciones antes de volver a confirmar. Se conservan los importes ingresados." });
      const applied = applyServerErrors(err, setError, (msg) => setSubmitError(msg));
      if (!applied) {
        const fromApi = readApiErrorMessage(err);
        setSubmitError(
          fromApi ||
            formatApiRequestError(err, {
              generic: "No se pudo autorizar la devolución.",
            }),
        );
      }
    } finally {
      submittingRef.current = false;
      setSaving(false);
    }
  });

  if (!salesReturn) return null;

  return (
    <ZHModal
      open={open}
      onClose={handleClose}
      size="md"
      title="Autorizar devolución"
      subtitle={`${salesReturn.returnNumber} — Total a reembolsar: ${formatMoney(grandTotal, moneyDecimals)}`}
      footer={
        <ZHFormActions
          onCancel={handleClose}
          onSave={() => { void onValid(); }}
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
            detail={`${lookup.detail ?? ""} Distribución sugerida editable. Revise los importes y pulse Autorizar para confirmar.`.trim()} />
        )}
        <ZHBtn type="button" variant="secondary" disabled={saving || (lookup.status === "loading" && lookup.key === lookupKey)}
          onClick={() => setReload((value) => value + 1)}>
          {lookup.status === "error" ? "Reintentar consulta" : "Actualizar saldo"}
        </ZHBtn>
        {fields.map((field, idx) => (
          <div key={field.id} className="sr-refund-row">
            <ZHField
              label="Forma de reembolso"
              density="compact"
              fieldError={errors.refundAllocations?.[idx]?.method?.message}
            >
              <ZhSelect
                className="zh-input"
                disabled={blocked}
                {...register(`refundAllocations.${idx}.method` as const)}
              >
                {METHOD_OPTIONS.map((o) => (
                  <option key={o.value} value={o.value}>
                    {o.label}
                  </option>
                ))}
              </ZhSelect>
            </ZHField>
            <ZHField
              label="Monto"
              density="compact"
              fieldError={errors.refundAllocations?.[idx]?.amount?.message}
            >
              <ZhDecimalInput
                precision="money"
                positiveOnly
                disabled={blocked}
                {...register(`refundAllocations.${idx}.amount` as const, {
                  valueAsNumber: true,
                })}
              />
            </ZHField>
            <ZHBtn
              type="button"
              variant="ghost"
              size="sm"
              disabled={blocked || fields.length <= 1}
              onClick={() => remove(idx)}
              title="Quitar asignación"
            >
              <span className="material-symbols-outlined">delete</span>
            </ZHBtn>
          </div>
        ))}

        <ZHBtn
          type="button"
          variant="secondary"
          size="sm"
          disabled={blocked}
          onClick={() => append({ method: "Cash", amount: 0 })}
        >
          + Agregar asignación
        </ZHBtn>

        <div className="sr-refund-summary">
          <span>
            Asignado:{" "}
            <ZHMoneyValue value={sum} precision="money" currencySymbol="" />
          </span>
          <span className={remaining !== 0 ? "sr-refund-summary--pending" : ""}>
            {remaining === 0 ? (
              "Coincide con el total"
            ) : (
              <>
                Diferencia:{" "}
                <ZHMoneyValue
                  value={remaining}
                  precision="money"
                  currencySymbol=""
                />
              </>
            )}
          </span>
        </div>

        {errors.refundAllocations?.message && (
          <ZHPageNotice
            variant="warning"
            message={errors.refundAllocations.message}
          />
        )}

        {submitError ? (
          <ZHPageNotice variant="error" message="Error" detail={submitError} />
        ) : null}

      </div>
    </ZHModal>
  );
}
