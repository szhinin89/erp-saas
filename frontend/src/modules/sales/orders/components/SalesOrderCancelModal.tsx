import { useUnsavedChangesGuard } from "../../../../hooks/useUnsavedChangesGuard";
import { useEffect, useState } from "react";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { z } from "zod";
import { ZHModal } from "../../../../components/zh/ZHModal";
import { ZHBtn, ZHField } from "../../../../components/zh/ZHForm";
import { ZHPageNotice } from "../../../../components/zh/ZHPageNotice";
import { ZhTextarea } from "../../../../components/zh/inputs";
import { useI18n } from "../../../../i18n/i18n";
import { message } from "../../../../lib/messages";
import { applyServerErrors } from "../../../lib/validationErrors";
import { formatApiRequestError, readApiErrorMessage } from "../../../lib/apiError";
import { salesOrderService, type SalesOrderDto } from "../api/salesOrderService";

interface Props {
  order: SalesOrderDto;
  open: boolean;
  onClose: () => void;
  onCancelled: (order: SalesOrderDto) => void;
}

/** Confirmación de cancelación de un borrador: motivo obligatorio; el documento se conserva. */
export function SalesOrderCancelModal({ order, open, onClose, onCancelled }: Props) {
  const { t } = useI18n();
  const [saving, setSaving] = useState(false);
  const [submitError, setSubmitError] = useState("");
  const schema = z.object({
    reason: z.string().trim().min(1, t("sales.orders.cancel.reasonRequired")).max(500),
  });
  const {
    register,
    handleSubmit,
    reset,
    setError,
    formState: { isDirty: navigationDirty, errors },
  } = useForm<{ reason: string }>({
    resolver: zodResolver(schema),
    defaultValues: { reason: "" },
  });
  useUnsavedChangesGuard((open) && navigationDirty);

  useEffect(() => {
    if (!open) return;
    reset({ reason: "" });
    setSubmitError("");
  }, [open, reset]);

  const close = () => {
    if (!saving) onClose();
  };

  const submit = handleSubmit(async ({ reason }) => {
    setSaving(true);
    setSubmitError("");
    try {
      const cancelled = await salesOrderService.cancel(order.id, {
        rowVersion: order.rowVersion,
        reason,
      });
      message.success(t("sales.orders.cancel.success"));
      onCancelled(cancelled);
      onClose();
    } catch (err: unknown) {
      if (!applyServerErrors<{ reason: string }>(err, setError, setSubmitError))
        setSubmitError(
          readApiErrorMessage(err) ??
            formatApiRequestError(err, { generic: t("sales.orders.cancel.error") }),
        );
    } finally {
      setSaving(false);
    }
  });

  return (
    <ZHModal
      open={open}
      onClose={close}
      size="sm"
      title={t("sales.orders.cancel.title")}
      subtitle={order.orderNumber}
      closeLabel={t("common.close")}
      footer={
        <>
          <ZHBtn type="button" variant="ghost" disabled={saving} onClick={close}>
            {t("common.back")}
          </ZHBtn>
          <ZHBtn type="button" variant="destructive" disabled={saving} onClick={() => void submit()}>
            {t("sales.orders.cancel.action")}
          </ZHBtn>
        </>
      }
    >
      <p className="zh-text-muted">{t("sales.orders.cancel.explanation")}</p>
      <ZHField
        label={t("sales.orders.cancel.reason")}
        required
        fieldError={errors.reason?.message}
      >
        <ZhTextarea maxLength={500} disabled={saving} {...register("reason")} />
      </ZHField>
      {submitError ? (
        <ZHPageNotice variant="error" message={t("common.error")} detail={submitError} />
      ) : null}
    </ZHModal>
  );
}
