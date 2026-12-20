import { useUnsavedChangesGuard } from "../../../../hooks/useUnsavedChangesGuard";
import { useCallback, useEffect, useRef, useState } from "react";
import { useNavigate } from "react-router-dom";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { z } from "zod";
import { Badge } from "../../../../components/PageShell";
import { ZHBtn, ZHField } from "../../../../components/zh/ZHForm";
import { ZHCard } from "../../../../components/zh/ZHCard";
import { ZHDataTable, type ZHDataTableColumn } from "../../../../components/zh/ZHDataTable";
import { ZHConfirmModal } from "../../../../components/zh/ZHConfirmModal";
import { ZHModal } from "../../../../components/zh/ZHModal";
import { ZHMoneyValue } from "../../../../components/zh/ZHMoneyValue";
import { ZHPageNotice } from "../../../../components/zh/ZHPageNotice";
import { ZhTextarea } from "../../../../components/zh/inputs";
import { usePermissionsUi } from "../../../../access/usePermissionsUi";
import { useI18n } from "../../../../i18n/i18n";
import { formatDate } from "../../../../lib/formatters/dateFormatters";
import { message } from "../../../../lib/messages";
import { applyServerErrors } from "../../../lib/validationErrors";
import { formatApiRequestError, readApiErrorMessage } from "../../../lib/apiError";
import {
  SALES_BILLING_PERMISSIONS,
  SALES_ORDER_PERMISSIONS,
  salesOrderService,
  type SalesOrderDto,
  type SalesOrderInvoiceLinkDto,
  type SalesOrderInvoicePreviewDto,
} from "../api/salesOrderService";
import { salesCommercialStatusPresentation } from "../../utils/salesStatusPresentation";
import { SalesOrderTotals } from "./SalesOrderTotals";

/** Estado interno de la venta con la presentación oficial de Facturación («Confirmada», no SRI). */
function InvoiceStatusBadge({ status }: { status: string }) {
  const { t } = useI18n();
  const presentation = salesCommercialStatusPresentation(status, t);
  return (
    <span title={presentation.hint ?? undefined}>
      <Badge variant={presentation.variant} label={presentation.label} />
    </span>
  );
}

interface Props {
  order: SalesOrderDto;
  /** Vuelve a leer el pedido tras una operación o un rechazo que revele cambios. */
  onChanged: () => Promise<void>;
}

/** Facturas relacionadas del pedido y sus acciones: facturar, abrir y liberar el borrador. */
export function SalesOrderInvoicePanel({ order, onChanged }: Props) {
  const { t } = useI18n();
  const navigate = useNavigate();
  const { canShow } = usePermissionsUi();
  const [links, setLinks] = useState<SalesOrderInvoiceLinkDto[] | null>(null);
  const [linksError, setLinksError] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [preview, setPreview] = useState<SalesOrderInvoicePreviewDto | null>(null);
  const [releasing, setReleasing] = useState(false);
  const [confirming, setConfirming] = useState(false);
  const inFlight = useRef(false);
  const { billing } = order;

  const loadLinks = useCallback(async () => {
    setLinksError("");
    try {
      setLinks((await salesOrderService.invoices(order.id)).links);
    } catch (err: unknown) {
      setLinks(null);
      setLinksError(
        formatApiRequestError(err, { generic: t("sales.orders.billing.loadError") }),
      );
    }
  }, [order.id, t]);

  useEffect(() => {
    void loadLinks();
  }, [loadLinks, order.rowVersion, billing.state]);

  const canOpen = canShow(SALES_BILLING_PERMISSIONS.view);
  const canInvoice =
    order.status === "Draft" &&
    (billing.state === "None" || billing.state === "Annulled") &&
    canShow(SALES_ORDER_PERMISSIONS.invoice) &&
    canShow(SALES_BILLING_PERMISSIONS.create);
  const canRelease = billing.state === "Draft" && canShow(SALES_ORDER_PERMISSIONS.release);
  const open = (invoiceId: string) => navigate(`/sales?invoiceId=${invoiceId}`);
  // Factura vigente: borrador en proceso o venta confirmada. Liberadas y anuladas son historial.
  const current =
    billing.invoiceId && (billing.state === "Draft" || billing.state === "Invoiced")
      ? { id: billing.invoiceId, number: billing.invoiceNumber ?? "", draft: billing.state === "Draft" }
      : null;
  const history = (links ?? []).filter((link) => link.linkState !== "Active");
  const historyColumns: ZHDataTableColumn<SalesOrderInvoiceLinkDto>[] = [
    {
      key: "invoice",
      header: t("sales.orders.billing.history.invoice"),
      render: (link) => (
        <div className="so-billing__invoice">
          <strong>{link.invoiceNumber}</strong>
          <span className="zh-text-muted">{formatDate(link.issueDate)}</span>
          {canOpen ? (
            <ZHBtn
              type="button"
              variant="ghost"
              size="xs"
              aria-label={`${t("sales.orders.billing.open")} ${link.invoiceNumber}`}
              onClick={() => open(link.invoiceId)}
            >
              {t("sales.orders.billing.open")}
            </ZHBtn>
          ) : null}
        </div>
      ),
    },
    {
      key: "status",
      header: t("common.status"),
      render: (link) => <InvoiceStatusBadge status={link.invoiceStatus} />,
    },
    {
      key: "link",
      header: t("sales.orders.billing.history.link"),
      render: (link) => (
        <div className="zh-stack">
          <span>{t(`sales.orders.billing.linkState.${link.linkState}`)}</span>
          {link.closeReason ? <span className="zh-text-muted">{link.closeReason}</span> : null}
        </div>
      ),
    },
  ];

  /** Un solo envío a la vez: un doble clic no repite la operación. */
  const run = async (operation: () => Promise<void>) => {
    if (inFlight.current) return;
    inFlight.current = true;
    setBusy(true);
    setError("");
    try {
      await operation();
    } catch (err: unknown) {
      setPreview(null);
      setError(
        readApiErrorMessage(err) ??
          formatApiRequestError(err, { generic: t("sales.orders.billing.error") }),
      );
      await onChanged();
    } finally {
      inFlight.current = false;
      setBusy(false);
    }
  };

  const create = async (confirmationToken: string | null) => {
    const created = await salesOrderService.createInvoice(order.id, confirmationToken);
    setPreview(null);
    message.success(
      t(created.reused ? "sales.orders.billing.reused" : "sales.orders.billing.created"),
    );
    if (canOpen) open(created.invoiceId);
    else await onChanged();
  };

  /**
   * Nunca crea sin confirmar: con diferencias, su diálogo es la única confirmación; sin ellas, se pide
   * confirmación explícita. Cancelar, cerrar o Escape no generan ningún documento.
   */
  const invoice = () =>
    run(async () => {
      const compared = await salesOrderService.previewInvoice(order.id);
      if (compared.hasDifferences) setPreview(compared);
      else setConfirming(true);
    });

  const confirmInvoice = () => {
    setConfirming(false);
    void run(() => create(null));
  };

  return (
    <ZHCard>
      <section className="zh-stack" aria-label={t("sales.orders.billing.current")}>
        <div className="so-billing__header">
          <span className="zh-summary-grid__label">{t("sales.orders.billing.current")}</span>
          {current ? (
            <div className="so-billing__invoice">
              <strong>{current.number}</strong>
              <InvoiceStatusBadge status={current.draft ? "Draft" : "Authorized"} />
            </div>
          ) : (
            <span className="zh-text-muted">{t("sales.orders.billing.noCurrent")}</span>
          )}
          <div className="so-actions">
            {canRelease ? (
              <ZHBtn
                type="button"
                variant="ghost"
                size="sm"
                disabled={busy}
                onClick={() => setReleasing(true)}
              >
                {t("sales.orders.billing.release")}
              </ZHBtn>
            ) : null}
            {current && canOpen ? (
              <ZHBtn
                type="button"
                size="sm"
                variant={current.draft ? "primary" : "ghost"}
                onClick={() => open(current.id)}
              >
                {t(current.draft ? "sales.orders.billing.continue" : "sales.orders.billing.open")}
              </ZHBtn>
            ) : null}
            {canInvoice ? (
              <ZHBtn type="button" size="sm" disabled={busy} onClick={() => void invoice()}>
                {busy ? t("common.loading") : t("sales.orders.billing.invoice")}
              </ZHBtn>
            ) : null}
          </div>
        </div>
        {error ? <ZHPageNotice variant="error" message={error} /> : null}
        {linksError ? (
          <>
            <ZHPageNotice variant="error" message={linksError} />
            <ZHBtn type="button" variant="ghost" size="sm" onClick={() => void loadLinks()}>
              {t("common.retry")}
            </ZHBtn>
          </>
        ) : null}
        {history.length > 0 ? (
          <section className="zh-stack" aria-label={t("sales.orders.billing.history.title")}>
            <span className="zh-summary-grid__label">
              {t("sales.orders.billing.history.title")} ({history.length})
            </span>
            <ZHDataTable
              columns={historyColumns}
              rows={history}
              rowKey={(link) => link.invoiceId}
              tableClassName="table--compact table--align-top"
            />
          </section>
        ) : null}
      </section>
      <ZHModal
        open={!!preview}
        onClose={() => {
          if (!busy) setPreview(null);
        }}
        size="md"
        title={t("sales.orders.billing.differences.title")}
        subtitle={order.orderNumber}
        closeLabel={t("common.close")}
        footer={
          <>
            <ZHBtn type="button" variant="ghost" disabled={busy} onClick={() => setPreview(null)}>
              {t("common.back")}
            </ZHBtn>
            <ZHBtn
              type="button"
              disabled={busy}
              onClick={() => void run(() => create(preview!.confirmationToken))}
            >
              {t("sales.orders.billing.differences.confirm")}
            </ZHBtn>
          </>
        }
      >
        {preview ? (
          <div className="zh-stack">
            <p className="zh-text-muted">{t("sales.orders.billing.differences.explanation")}</p>
            <div className="so-billing__compare">
              <section aria-label={t("sales.orders.billing.differences.order")}>
                <strong>{t("sales.orders.billing.differences.order")}</strong>
                <SalesOrderTotals totals={preview.orderTotals} />
              </section>
              <section aria-label={t("sales.orders.billing.differences.invoice")}>
                <strong>{t("sales.orders.billing.differences.invoice")}</strong>
                <SalesOrderTotals totals={preview.currentTotals} />
              </section>
            </div>
          </div>
        ) : null}
      </ZHModal>
      <ZHConfirmModal
        open={confirming}
        title={t("sales.orders.billing.confirm.title")}
        message={
          <div className="zh-stack">
            <p className="zh-confirm-message">{t("sales.orders.billing.confirm.message")}</p>
            <div className="zh-summary-grid">
              <div>
                <span className="zh-summary-grid__label">
                  {t("sales.orders.billing.confirm.order")}
                </span>
                <span className="zh-summary-grid__value">{order.orderNumber}</span>
              </div>
              <div>
                <span className="zh-summary-grid__label">
                  {t("sales.orders.billing.confirm.total")}
                </span>
                <ZHMoneyValue precision="money" value={order.totals.totalAmount} align="start" />
              </div>
            </div>
          </div>
        }
        confirmLabel={t("sales.orders.billing.confirm.continue")}
        cancelLabel={t("common.cancel")}
        onConfirm={confirmInvoice}
        onCancel={() => setConfirming(false)}
      />
      <ReleaseModal
        order={order}
        open={releasing}
        onClose={() => setReleasing(false)}
        onReleased={onChanged}
      />
    </ZHCard>
  );
}

/** Liberación del borrador: motivo obligatorio e irreversible; la factura se conserva. */
function ReleaseModal({
  order,
  open,
  onClose,
  onReleased,
}: {
  order: SalesOrderDto;
  open: boolean;
  onClose: () => void;
  onReleased: () => Promise<void>;
}) {
  const { t } = useI18n();
  const [saving, setSaving] = useState(false);
  const [submitError, setSubmitError] = useState("");
  const schema = z.object({
    reason: z.string().trim().min(1, t("sales.orders.billing.releaseReasonRequired")).max(500),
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
    if (!order.billing.invoiceId) return;
    setSaving(true);
    setSubmitError("");
    try {
      await salesOrderService.releaseInvoice(order.id, order.billing.invoiceId, reason);
      message.success(t("sales.orders.billing.releaseSuccess"));
      onClose();
      await onReleased();
    } catch (err: unknown) {
      if (!applyServerErrors<{ reason: string }>(err, setError, setSubmitError))
        setSubmitError(
          readApiErrorMessage(err) ??
            formatApiRequestError(err, { generic: t("sales.orders.billing.error") }),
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
      title={t("sales.orders.billing.releaseTitle")}
      subtitle={`${order.orderNumber} · ${order.billing.invoiceNumber ?? ""}`}
      closeLabel={t("common.close")}
      footer={
        <>
          <ZHBtn type="button" variant="ghost" disabled={saving} onClick={close}>
            {t("common.back")}
          </ZHBtn>
          <ZHBtn type="button" variant="destructive" disabled={saving} onClick={() => void submit()}>
            {t("sales.orders.billing.release")}
          </ZHBtn>
        </>
      }
    >
      <p className="zh-text-muted">{t("sales.orders.billing.releaseExplanation")}</p>
      <ZHField
        label={t("sales.orders.billing.releaseReason")}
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
