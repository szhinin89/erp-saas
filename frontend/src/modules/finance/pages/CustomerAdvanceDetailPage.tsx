import { useCallback, useEffect, useMemo, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { Badge, PageShell } from "../../../components/PageShell";
import { ZHBtn, ZHGrid } from "../../../components/zh/ZHForm";
import { ZHCard } from "../../../components/zh/ZHCard";
import { ZHMoneyValue } from "../../../components/zh/ZHMoneyValue";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { usePermissionsUi } from "../../../access/usePermissionsUi";
import { useI18n } from "../../../i18n/i18n";
import { formatDate } from "../../../lib/formatters/dateFormatters";
import { formatApiRequestError } from "../../lib/apiError";
import { salesLookupFacade } from "../../sales/facades/salesLookupFacade";
import {
  customerAdvanceService,
  type CustomerAdvanceDto,
  type CustomerAdvanceMovementDto,
  type CustomerAdvanceRefundTransactionDto,
} from "../api/customerAdvanceService";
import { ApplyCustomerAdvanceModal } from "../components/ApplyCustomerAdvanceModal";
import {
  CustomerAdvanceCompensationModal,
  type CompensationTarget,
} from "../components/CustomerAdvanceCompensationModal";
import { CustomerAdvanceHistory } from "../components/CustomerAdvanceHistory";
import { RefundCustomerAdvanceModal } from "../components/RefundCustomerAdvanceModal";
import { useCustomerAdvanceCatalogs } from "../hooks/useCustomerAdvanceCatalogs";
import { useCustomerReceivables } from "../hooks/useCustomerReceivables";
import {
  advanceOriginKey,
  advanceStatusKey,
  advanceStatusVariant,
  CUSTOMER_ADVANCE_LOOKUP_PERMISSIONS,
  CUSTOMER_ADVANCE_PERMISSIONS,
  CUSTOMER_ADVANCES_ROUTE,
  isIntactAdvance,
  SALES_DOCUMENT_ROUTES,
} from "../utils/customerAdvance";

/** Documento vinculado: nombre y enlace (null si su consulta no está autorizada o falló). */
type LinkedDocument = { label: string; href: string | null };

/**
 * Detalle de un anticipo: datos del ingreso, saldo oficial (nunca recalculado aquí), historial y
 * las operaciones que permiten el estado y los permisos. El servidor decide la elegibilidad.
 */
export function CustomerAdvanceDetailPage() {
  const { t } = useI18n();
  const { id } = useParams<{ id: string }>();
  const navigate = useNavigate();
  const { canShow } = usePermissionsUi();
  const catalogs = useCustomerAdvanceCatalogs();
  const [advance, setAdvance] = useState<CustomerAdvanceDto | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [applying, setApplying] = useState(false);
  const [refunding, setRefunding] = useState(false);
  const [compensation, setCompensation] = useState<CompensationTarget | null>(null);
  const hasApplications = !!advance?.movements.some((m) => m.receivableId);
  const canListReceivables = canShow(CUSTOMER_ADVANCE_LOOKUP_PERMISSIONS.receivables);
  const canViewSalesDocuments = canShow(CUSTOMER_ADVANCE_LOOKUP_PERMISSIONS.salesDocuments);
  // B04/B05 — número de la factura de origen y de las aplicaciones directas (sales.view; sin
  // permiso o si la consulta falla se indica y no se enlaza).
  const invoiceIds = useMemo(
    () => [
      ...new Set([
        ...(advance?.salesInvoiceId ? [advance.salesInvoiceId] : []),
        ...(advance?.movements ?? []).flatMap((m) => (m.salesInvoiceId ? [m.salesInvoiceId] : [])),
      ]),
    ],
    [advance],
  );
  // Los números solo valen para el anticipo y las facturas con que se consultaron: al cambiar de
  // anticipo o de contexto no se conservan referencias de otro.
  const invoiceLookupKey = `${advance?.id ?? ""}|${invoiceIds.join(",")}`;
  const [invoiceLookup, setInvoiceLookup] = useState<{
    key: string;
    numbers: Record<string, string>;
  }>({ key: "", numbers: {} });
  const invoiceNumbers =
    canViewSalesDocuments && invoiceLookup.key === invoiceLookupKey ? invoiceLookup.numbers : {};
  useEffect(() => {
    if (!canViewSalesDocuments || invoiceIds.length === 0) return;
    let alive = true;
    void Promise.all(
      invoiceIds.map((invoiceId) =>
        salesLookupFacade
          .getById(invoiceId)
          .then((invoice) => [invoiceId, invoice.invoiceNumber] as const)
          .catch(() => null),
      ),
    ).then((pairs) => {
      if (alive)
        setInvoiceLookup({
          key: invoiceLookupKey,
          numbers: Object.fromEntries(
            pairs.filter((p): p is readonly [string, string] => p !== null),
          ),
        });
    });
    return () => {
      alive = false;
    };
  }, [canViewSalesDocuments, invoiceIds, invoiceLookupKey]);
  const {
    receivables,
    hasMore,
    loading: loadingReceivables,
    loadMore,
    reload: reloadReceivables,
  } = useCustomerReceivables(
    hasApplications && canListReceivables ? (advance?.customerId ?? null) : null,
  );

  const load = useCallback(async () => {
    if (!id) return;
    // Otro anticipo: no se muestran datos ni documentos del anterior mientras carga.
    setAdvance((current) => (current?.id === id ? current : null));
    setLoading(true);
    setError("");
    try {
      setAdvance(await customerAdvanceService.getById(id));
    } catch (err: unknown) {
      setError(formatApiRequestError(err, { generic: t("finance.customerAdvances.detail.error") }));
    } finally {
      setLoading(false);
    }
  }, [id, t]);

  useEffect(() => {
    void load();
  }, [load]);

  const back = (
    <ZHBtn type="button" variant="ghost" onClick={() => navigate(CUSTOMER_ADVANCES_ROUTE)}>
      {t("common.back")}
    </ZHBtn>
  );

  if (!advance) {
    return (
      <PageShell title={t("finance.customerAdvances.detail.title")} action={back}>
        {loading ? <p>{t("common.loading")}</p> : null}
        {error ? (
          <>
            <ZHPageNotice variant="error" message={error} />
            <ZHBtn type="button" variant="ghost" onClick={() => void load()}>
              {t("common.retry")}
            </ZHBtn>
          </>
        ) : null}
      </PageShell>
    );
  }

  const receivableLabel = (receivableId: string) =>
    receivables.find((r) => r.id === receivableId)?.invoiceNumber ??
    t("finance.customerAdvances.history.receivableUnavailable");
  // Solo se enlaza un documento cuya consulta se resolvió: la factura con su número consultado; la
  // devolución de origen cuando su factura (misma empresa y permiso) se pudo consultar.
  const invoiceDocument = (invoiceId: string): LinkedDocument =>
    invoiceNumbers[invoiceId]
      ? {
          label: t("finance.customerAdvances.history.invoice", { number: invoiceNumbers[invoiceId] }),
          href: SALES_DOCUMENT_ROUTES.invoice(invoiceId),
        }
      : { label: t("finance.customerAdvances.history.invoiceUnavailable"), href: null };
  const originInvoice = advance.salesInvoiceId ? invoiceDocument(advance.salesInvoiceId) : null;
  const salesReturnDocument: LinkedDocument | null = advance.salesReturnId
    ? originInvoice?.href
      ? {
          label: t("finance.customerAdvances.history.salesReturn"),
          href: SALES_DOCUMENT_ROUTES.salesReturn(advance.salesReturnId),
        }
      : { label: t("finance.customerAdvances.history.salesReturnUnavailable"), href: null }
    : null;
  const documentOf = (m: CustomerAdvanceMovementDto): LinkedDocument | null => {
    if (m.receivableId) {
      const receivable = receivables.find((r) => r.id === m.receivableId);
      if (!receivable)
        return { label: t("finance.customerAdvances.history.receivableUnavailable"), href: null };
      return {
        label: receivable.invoiceNumber,
        href: receivable.invoiceId ? SALES_DOCUMENT_ROUTES.invoice(receivable.invoiceId) : null,
      };
    }
    if (m.salesInvoiceId) return invoiceDocument(m.salesInvoiceId);
    if (m.movementType === "SalesReturnCredit") return salesReturnDocument;
    return null;
  };
  const documentNode = (document: LinkedDocument | null) =>
    !document ? "—" : document.href ? <Link to={document.href}>{document.label}</Link> : document.label;
  const fromSalesReturn = advance.origin === "SalesReturn";
  const destination = catalogs.destination(advance.companyBankAccountId, advance.cashRegisterId);
  const destinationText = `${t(
    destination.isCash
      ? "finance.customerAdvances.field.cashRegister"
      : "finance.customerAdvances.field.bankAccount",
  )}: ${destination.name}`;
  const hasBalance = advance.status === "Confirmed" && advance.usableAmount > 0;
  const intact = isIntactAdvance(advance);
  const canRefund = canShow(CUSTOMER_ADVANCE_PERMISSIONS.refund);
  const canReverse = canShow(CUSTOMER_ADVANCE_PERMISSIONS.reverse);

  const onUpdated = (updated: CustomerAdvanceDto) => {
    setAdvance(updated);
    reloadReceivables();
  };

  const wholeAdvance = (kind: "reverseIncome" | "cancel") =>
    setCompensation({
      kind,
      targetId: "",
      amount: advance.originalAmount,
      originalDate: advance.advanceDate,
      destination: destinationText,
    });

  const reverseApplication = (operationId: string) => {
    const lines = advance.movements.filter(
      (m) => m.movementType === "Application" && m.operationId === operationId,
    );
    setCompensation({
      kind: "reverseApplication",
      targetId: operationId,
      amount: lines.reduce((sum, m) => Math.round((sum + m.amount) * 100) / 100, 0),
      originalDate: lines[0]?.effectiveDate ?? advance.advanceDate,
      affected: lines.map((m) => ({
        label: receivableLabel(m.receivableId ?? ""),
        amount: m.amount,
      })),
    });
  };

  const reverseRefund = (transaction: CustomerAdvanceRefundTransactionDto) => {
    const original = catalogs.destination(
      transaction.companyBankAccountId,
      transaction.cashRegisterId,
    );
    setCompensation({
      kind: "reverseRefund",
      targetId: transaction.id,
      amount: transaction.amount,
      originalDate: transaction.effectiveDate,
      destination: `${t(
        original.isCash
          ? "finance.customerAdvances.field.cashRegister"
          : "finance.customerAdvances.field.bankAccount",
      )}: ${original.name}`,
    });
  };

  // Lo que decide la siguiente operación: importes y estado.
  const highlights: [string, React.ReactNode][] = [
    [
      "originalAmount",
      <ZHMoneyValue
        key="o"
        precision="money"
        value={advance.originalAmount}
        emphasis="grand"
        align="start"
      />,
    ],
    [
      "available",
      <ZHMoneyValue
        key="a"
        precision="money"
        value={advance.availableAmount}
        emphasis="grand"
        align="start"
      />,
    ],
    [
      // Saldo utilizable del servidor; con saldo financiero positivo puede ser 0 (§1.1).
      "usable",
      <ZHMoneyValue
        key="u"
        precision="money"
        value={advance.usableAmount}
        emphasis="grand"
        align="start"
      />,
    ],
    [
      "status",
      <div key="s">
        <Badge
          variant={advanceStatusVariant(advance.status)}
          label={t(advanceStatusKey(advance.status))}
        />
      </div>,
    ],
  ];
  // Un saldo por devolución no tiene medio de pago ni destino financiero: muestra sus documentos.
  const rows: [string, React.ReactNode][] = [
    ["origin", t(advanceOriginKey(advance.origin))],
    ["customer", advance.customerName ?? "—"],
    ["advanceDate", formatDate(advance.advanceDate)],
    ["branch", catalogs.branchName(advance.branchId)],
    ...(fromSalesReturn
      ? ([
          ["originalInvoice", documentNode(originInvoice)],
          ["salesReturn", documentNode(salesReturnDocument)],
          ["creditNote", advance.creditNoteDocumentNumber ?? "—"],
        ] as [string, React.ReactNode][])
      : ([
          ["paymentMethod", catalogs.methodName(advance.paymentMethodId)],
          ["destination", destinationText],
          ["reference", advance.externalReference ?? "—"],
        ] as [string, React.ReactNode][])),
    ["reason", advance.note ?? "—"],
  ];
  const usableBlocked =
    fromSalesReturn &&
    advance.status === "Confirmed" &&
    advance.usableAmount < advance.availableAmount;

  return (
    <PageShell
      kicker={t("finance.customerAdvances.title")}
      title={t("finance.customerAdvances.detail.title")}
      subtitle={advance.customerName ?? undefined}
      action={back}
    >
      {error ? <ZHPageNotice variant="error" message={error} /> : null}
      <ZHCard>
        <ZHGrid cols={1}>
          <ZHGrid cols={4}>
            {highlights.map(([field, value]) => (
              <div className="zh-stack" key={field}>
                <span className="zh-summary-grid__label">
                  {t(`finance.customerAdvances.field.${field}`)}
                </span>
                {value}
              </div>
            ))}
          </ZHGrid>
          <div className="zh-summary-grid">
            {rows.map(([field, value]) => (
              <div key={field}>
                <span className="zh-summary-grid__label">
                  {t(`finance.customerAdvances.field.${field}`)}
                </span>
                <span className="zh-summary-grid__value">{value}</span>
              </div>
            ))}
          </div>
          {usableBlocked ? (
            <ZHPageNotice variant="warning" message={t("finance.customerAdvances.usable.blocked")} />
          ) : null}
        </ZHGrid>
        <div className="zh-actions">
          {hasBalance && canShow(CUSTOMER_ADVANCE_PERMISSIONS.apply) ? (
            <ZHBtn type="button" onClick={() => setApplying(true)}>
              {t("finance.customerAdvances.apply.title")}
            </ZHBtn>
          ) : null}
          {hasBalance && canRefund ? (
            <ZHBtn type="button" variant="secondary" onClick={() => setRefunding(true)}>
              {t("finance.customerAdvances.refund.title")}
            </ZHBtn>
          ) : null}
          {intact && canRefund ? (
            <ZHBtn type="button" variant="secondary" onClick={() => wholeAdvance("reverseIncome")}>
              {t("finance.customerAdvances.reverseIncome.title")}
            </ZHBtn>
          ) : null}
          {intact && canReverse && !advance.cashRegisterId ? (
            <ZHBtn type="button" variant="ghost" onClick={() => wholeAdvance("cancel")}>
              {t("finance.customerAdvances.cancel.title")}
            </ZHBtn>
          ) : null}
        </div>
      </ZHCard>

      {hasApplications && !canListReceivables ? (
        <ZHPageNotice
          variant="warning"
          message={t("finance.customerAdvances.access.receivables")}
        />
      ) : null}
      {hasMore &&
      advance.movements.some(
        (m) => m.receivableId && !receivables.some((r) => r.id === m.receivableId),
      ) ? (
        <ZHBtn type="button" variant="ghost" disabled={loadingReceivables} onClick={loadMore}>
          {t("finance.customerAdvances.history.loadMoreDocuments")}
        </ZHBtn>
      ) : null}

      <CustomerAdvanceHistory
        advance={advance}
        catalogs={catalogs}
        documentOf={documentOf}
        canReverseApplication={canReverse}
        canReverseRefund={canRefund}
        onReverseApplication={reverseApplication}
        onReverseRefund={reverseRefund}
      />

      <ApplyCustomerAdvanceModal
        open={applying}
        advance={advance}
        onClose={() => setApplying(false)}
        onApplied={onUpdated}
      />
      <RefundCustomerAdvanceModal
        open={refunding}
        advance={advance}
        onClose={() => setRefunding(false)}
        onRefunded={onUpdated}
      />
      <CustomerAdvanceCompensationModal
        advance={advance}
        target={compensation}
        onClose={() => setCompensation(null)}
        onCompensated={onUpdated}
      />
    </PageShell>
  );
}
