import { useUnsavedChangesGuard } from "../../../hooks/useUnsavedChangesGuard";
import { purchaseReceptionService } from "../api/purchaseReceptionService";
import { formatMoney } from "../../../lib/sanitizers";
import { usePrecisionDecimals } from "../../../hooks/usePrecisionPolicy";
import { useEffect, useState } from "react";
import { useForm, useFieldArray } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { useNavigate, useSearchParams } from "react-router-dom";
import { PageShell, Badge } from "../../../components/PageShell";
import { ZHCard } from "../../../components/zh/ZHCard";
import { ZHBtn, ZHField, ZHFormActions } from "../../../components/zh/ZHForm";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { ZHFieldHelp } from "../../../components/zh/help";
import { HELP_KEYS } from "../../../help";
import { ZHMoneyValue } from "../../../components/zh/ZHMoneyValue";
import { ZhTextInput } from "../../../components/zh/inputs/ZhTextInput";
import { ZhTextarea, ZhSelect } from "../../../components/zh/inputs";
import { ZhDateInput } from "../../../components/zh/inputs/ZhDateInput";
import { formatDate } from "../../../lib/formatters/dateFormatters";
import { message } from "../../../lib/messages";
import { useI18n } from "../../../i18n/i18n";
import { formatApiRequestError } from "../../lib/apiError";
import { applyServerErrors } from "../../lib/validationErrors";
import { purchaseService, type PurchaseInvoiceDto, type PurchaseInvoiceTaxSummaryDto, type PurchaseListItemDto, } from "../api/purchaseService";
import {
  purchaseCreditNoteService,
  type PurchaseCreditNoteApplicationType,
} from "../api/purchaseCreditNoteService";
import { purchaseReturnService, type ReturnableLineDto, type PurchaseReturnDto } from "../api/purchaseReturnService";
import { purchaseReturnPreview } from "../utils/purchaseReturnPreview";
import { PurchaseReturnableLinesEditor } from "../components/PurchaseReturnableLinesEditor";
import { PurchaseCreditNoteTaxSummaryLinesEditor } from "../components/PurchaseCreditNoteTaxSummaryLinesEditor";
import { PurchaseInvoiceLinesDetailTable } from "../components/PurchaseInvoiceLinesDetailTable";
import { SupplierSearchSelect } from "../../masterData/facades/supplierPickerFacade";
import { PurchaseInvoicePicker } from "../components/PurchaseInvoicePicker";
import {
  purchaseCreditNoteDraftSchema,
  emptyPurchaseCreditNoteDraftForm,
  type PurchaseCreditNoteDraftFormValues,
} from "../schemas/purchaseCreditNoteSchema";
import "../styles/purchase-credit-note.css";

type CreditNoteType = PurchaseCreditNoteApplicationType;

function computeTaxPreview(taxableBase: number, vatRate: number, iceRate: number) {
  const round2 = (n: number) => Math.round((n + Number.EPSILON) * 100) / 100;
  const ice = iceRate > 0 ? round2((taxableBase * iceRate) / 100) : 0;
  const vatBase = taxableBase + ice;
  const vat = vatRate > 0 ? round2((vatBase * vatRate) / 100) : 0;
  return { ice, vat };
}

export function PurchaseCreditNoteFormPage() {
  const moneyDecimals = usePrecisionDecimals("money"); // mensaje de cuadre (06)
  const [searchParams] = useSearchParams();
  const invoiceIdParam = searchParams.get("invoiceId") ?? "";
  const receptionDocumentId = searchParams.get("receptionDocumentId") ?? "";
  const navigate = useNavigate();
  const { t } = useI18n();

  // searchParams no cambia durante la selección manual (nunca se llama setSearchParams aquí).
  const isManualMode = !invoiceIdParam;
  const [manualSupplierId, setManualSupplierId] = useState<string | null>(null);
  const [manualInvoice, setManualInvoice] = useState<PurchaseListItemDto | null>(null);
  const invoiceId = invoiceIdParam || manualInvoice?.id || "";

  const [invoice, setInvoice] = useState<PurchaseInvoiceDto | null>(null);
  const [taxSummaries, setTaxSummaries] = useState<PurchaseInvoiceTaxSummaryDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState("");
  const [creditNoteType, setCreditNoteType] = useState<CreditNoteType | null>(null);
  const [returnableLines, setReturnableLines] = useState<ReturnableLineDto[]>([]);
  const [returnLoadError, setReturnLoadError] = useState("");
  const [historicalReturns, setHistoricalReturns] = useState<PurchaseReturnDto[]>([]);
  const [historicalReturnId, setHistoricalReturnId] = useState("");
  const historicalReturn = historicalReturns.find((r) => r.id === historicalReturnId);
  const [receivedTotal, setReceivedTotal] = useState<number | null>(null);
  const [clientRequestId] = useState(() => crypto.randomUUID());

  const {
    register,
    setValue,
    handleSubmit,
    setError,
    control,
    watch,
    formState: { isDirty: navigationDirty, errors, isSubmitting },
  } = useForm<PurchaseCreditNoteDraftFormValues>({
    resolver: zodResolver(purchaseCreditNoteDraftSchema),
    defaultValues: emptyPurchaseCreditNoteDraftForm(),
  });
  const markNavigationSaved = useUnsavedChangesGuard(navigationDirty);
  const { fields: returnFields, append: appendReturn, remove: removeReturn } = useFieldArray({ control, name: "returnLines" });
  const {
    fields: taxSummaryFields,
    append: appendTaxSummaryLine,
    remove: removeTaxSummaryLine,
  } = useFieldArray({ control, name: "taxSummaryLines" });
  const returnLines = watch("returnLines");
  const taxSummaryLines = watch("taxSummaryLines");

  const isDiscount = creditNoteType === "Discount";
  const returnTotals = returnLines.reduce((totals, line) => {
    const preview = purchaseReturnPreview(invoice?.lines.find((l) => l.id === line.originalInvoiceDetailId), Number(line.quantity));
    return { base: totals.base + preview.base, vat: totals.vat + preview.vat,
      ice: totals.ice + preview.ice, irbpnr: totals.irbpnr + preview.irbpnr, total: totals.total + preview.total };
  }, { base: 0, vat: 0, ice: 0, irbpnr: 0, total: 0 });
  const invalidReturn = !historicalReturn && returnLines.some((line) => {
    const source = returnableLines.find((l) => l.invoiceDetailId === line.originalInvoiceDetailId);
    return !source || line.quantity <= 0 || line.quantity > source.remainingQuantity;
  });

  const taxSummaryTotals = taxSummaryLines.reduce(
    (acc, l) => {
      const source = taxSummaries.find((s) => s.id === l.sourcePurchaseInvoiceTaxSummaryId);
      if (!source) return acc;
      const base = Number(l.taxableBase) || 0;
      const preview = computeTaxPreview(base, source.vatRate, source.iceRate);
      return {
        subtotal: acc.subtotal + base,
        ice: acc.ice + preview.ice,
        vat: acc.vat + preview.vat,
      };
    },
    { subtotal: 0, ice: 0, vat: 0 },
  );

  const subtotal = isDiscount ? taxSummaryTotals.subtotal : historicalReturn?.authorizedSubtotal ?? returnTotals.base;
  const iceAmount = isDiscount ? taxSummaryTotals.ice : historicalReturn?.authorizedIceTotal ?? returnTotals.ice;
  const vatAmount = isDiscount ? taxSummaryTotals.vat : historicalReturn?.authorizedVatTotal ?? returnTotals.vat;
  const totalAmount = !isDiscount && historicalReturn ? historicalReturn.authorizedGrandTotal ?? 0 : subtotal + iceAmount + vatAmount + (isDiscount ? 0 : returnTotals.irbpnr);
  const xmlMismatch = !isDiscount && receivedTotal !== null && Math.abs(totalAmount - receivedTotal) > 0.0100001;

  const anyTaxSummaryLineExceeds = taxSummaryLines.some((l) => {
    const source = taxSummaries.find((s) => s.id === l.sourcePurchaseInvoiceTaxSummaryId);
    return source ? Number(l.taxableBase) > source.availableTaxableBase : false;
  });

  useEffect(() => {
    if (!invoiceId) {
      // Modo manual: aún no se eligió proveedor/factura — no es un error, se muestra el
      // selector (ver el render de abajo); el modo XML/`invoiceId` por URL sigue exigiéndolo.
      if (!isManualMode) {
        setLoadError(t("purchases.creditNote.errors.missingInvoice", "Falta la factura afectada."));
      }
      setLoading(false);
      return;
    }
    let cancelled = false;
    setLoading(true);
    setHistoricalReturnId("");
    setHistoricalReturns([]);
    Promise.all([purchaseService.getById(invoiceId), purchaseService.getTaxSummaries(invoiceId), purchaseReturnService.getReturnableLines(invoiceId).catch(() => {
      if (!cancelled) setReturnLoadError("No se pudieron cargar las cantidades disponibles para devolución.");
      return [];
    }),
      receptionDocumentId ? purchaseReceptionService.getXmlView(receptionDocumentId) : Promise.resolve(null),
      purchaseCreditNoteService.historicalReturns(invoiceId)])
      .then(([inv, summaries, returnable, reception, historical]) => {
        if (cancelled) return;
        if (reception) {
          if (reception.documentType !== "CREDIT_NOTE") throw new Error("El documento recibido no es una nota de crédito.");
          setReceivedTotal(reception.totalAmount);
          setValue("accessKey", reception.accessKey);
          setValue("creditNoteNumber", reception.documentNumber);
          setValue("issueDate", reception.issueDate);
          setValue("authorizationNumber", reception.authorizationNumber ?? "");
          setValue("authorizationDate", reception.authorizationDate ?? "");
          setValue("reason", reception.modificationReason ?? "");
        }
        setHistoricalReturns(historical);
        setReturnableLines(returnable);
        setInvoice(inv);
        setTaxSummaries(summaries);
      })
      .catch((err: unknown) => {
        if (cancelled) return;
        setLoadError(
          formatApiRequestError(err, {
            generic: t(
              "purchases.creditNote.errors.loadInvoice",
              "No se pudo cargar la factura afectada.",
            ),
          }),
        );
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });
    return () => {
      cancelled = true;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [invoiceId, receptionDocumentId, setValue]);

  const onSubmitFiscal = async (values: PurchaseCreditNoteDraftFormValues) => {
    if (!invoice || !creditNoteType) return;
    if (creditNoteType === "Return" && (invalidReturn || xmlMismatch || (!historicalReturn && returnLines.length === 0))) return;
    try {
      const dto = await purchaseCreditNoteService.createDraft({
        clientRequestId,
        purchaseInvoiceId: invoice.id,
        receptionDocumentId: receptionDocumentId || null,
        applicationType: creditNoteType,
        creditNoteNumber: values.creditNoteNumber,
        accessKey: values.accessKey?.trim() || null,
        authorizationNumber: values.authorizationNumber?.trim() || null,
        authorizationDate: values.authorizationDate?.trim() || null,
        issueDate: values.issueDate,
        reason: values.reason,
        lines: [],
        historicalPurchaseReturnId: creditNoteType === "Return" ? historicalReturnId || null : null,
        returnLines: creditNoteType === "Return" && !historicalReturn ? values.returnLines : [],
        taxSummaryLines:
          creditNoteType === "Discount"
            ? values.taxSummaryLines.map((l) => ({
                sourcePurchaseInvoiceTaxSummaryId: l.sourcePurchaseInvoiceTaxSummaryId,
                taxableBase: l.taxableBase,
              }))
            : [],
      });

      if (creditNoteType === "Discount") {
        message.success(
          t("purchases.creditNote.messages.created", "Borrador de nota de crédito creado correctamente."),
        );
        markNavigationSaved();
        navigate(`/purchases/credit-notes/${dto.id}`, { replace: true });
        return;
      }

      message.success("Borrador de nota de crédito creado correctamente.");
      markNavigationSaved();
      navigate(`/purchases/credit-notes/${dto.id}`, { replace: true });
    } catch (err: unknown) {
      const applied = applyServerErrors(err, setError, (msg) => message.error(msg));
      if (!applied) {
        message.error(
          formatApiRequestError(err, {
            generic: t(
              "purchases.creditNote.errors.createFailed",
              "No se pudo crear el borrador de la nota de crédito.",
            ),
          }),
        );
      }
    }
  };

  if (loading) {
    return (
      <PageShell
        title={t("purchases.creditNote.title", "Nota de crédito de compra")}
        subtitle={t("common.loading", "Cargando...")}
      >
        <ZHCard>
          <p>{t("common.loading", "Cargando...")}</p>
        </ZHCard>
      </PageShell>
    );
  }

  if (loadError) {
    return (
      <PageShell title={t("purchases.creditNote.title", "Nota de crédito de compra")}>
        <ZHPageNotice
          variant="error"
          message={t("purchases.creditNote.errors.cannotStart", "No se pudo iniciar la nota de crédito")}
          detail={loadError}
        />
      </PageShell>
    );
  }

  // PURCHASE-CREDIT-NOTE-ENTRY-SCREEN-DUAL-MODE-01 — modo manual sin factura elegida todavía:
  // mismo `PageShell`/`ZHCard` de siempre, selector de proveedor + factura Confirmed en vez del
  // error "Falta la factura afectada" del modo XML. Al elegir factura, `invoiceId` deja de estar
  // vacío y el effect de arriba (idéntico al de siempre) carga todo lo demás.
  if (!invoice) {
    return (
      <PageShell
        helpKey={HELP_KEYS.PURCHASES_CREDIT_NOTE_FORM}
        title={t("purchases.creditNote.title", "Nota de crédito de compra")}
        subtitle={t(
          "purchases.creditNote.manual.subtitle",
          "Seleccione el proveedor y la factura de compra afectada",
        )}
        action={
          // PURCHASE-CREDIT-NOTE-FULL-UX-FLOW-01 — esta pantalla pertenece al módulo Notas de
          // Crédito de Compra: "Volver" regresa a su listado, nunca a Facturas de compra.
          <ZHBtn
            type="button"
            variant="ghost"
            onClick={() => navigate("/purchases/credit-notes")}
          >
            {t("common.back", "Volver")}
          </ZHBtn>
        }
      >
        <ZHCard title={t("purchases.creditNote.affectedInvoice.title", "Factura afectada")}>
          <ZHField
            label={t("purchases.creditNote.affectedInvoice.supplier", "Proveedor")}
            required
          >
            <SupplierSearchSelect
              value={manualSupplierId}
              onChange={(supplier) => {
                setManualSupplierId(supplier?.id ?? null);
                setManualInvoice(null);
              }}
            />
          </ZHField>
          {manualSupplierId && (
            <ZHField
              label={t(
                "purchases.creditNote.affectedInvoice.invoiceNumber",
                "Factura de compra confirmada",
              )}
              required
            >
              <PurchaseInvoicePicker
                supplierId={manualSupplierId}
                value={manualInvoice}
                onChange={setManualInvoice}
              />
            </ZHField>
          )}
        </ZHCard>
      </PageShell>
    );
  }

  const showFiscalForm = creditNoteType !== null;
  const linesCount = creditNoteType === "Discount" ? taxSummaryFields.length : historicalReturn ? 1 : returnFields.length;

  return (
    <PageShell
      helpKey={HELP_KEYS.PURCHASES_CREDIT_NOTE_FORM}
      title={t("purchases.creditNote.title", "Nota de crédito de compra")}
      subtitle={`${invoice.invoiceNumber} — ${invoice.supplierName}`}
    >
      {/* Sección 1: Factura afectada */}
      <ZHCard title={t("purchases.creditNote.affectedInvoice.title", "Factura afectada")}>
        <div className="zh-summary-grid">
          <div>
            <span className="zh-summary-grid__label">
              {t("purchases.creditNote.affectedInvoice.supplier", "Proveedor")}
            </span>
            <span className="zh-summary-grid__value">{invoice.supplierName}</span>
          </div>
          <div>
            <span className="zh-summary-grid__label">
              {t("purchases.creditNote.affectedInvoice.ruc", "RUC")}
            </span>
            <span className="zh-summary-grid__value">{invoice.supplierTaxId}</span>
          </div>
          <div>
            <span className="zh-summary-grid__label">
              {t("purchases.creditNote.affectedInvoice.invoiceNumber", "N.º factura")}
            </span>
            <span className="zh-summary-grid__value">{invoice.invoiceNumber}</span>
          </div>
          <div>
            <span className="zh-summary-grid__label">
              {t("purchases.creditNote.affectedInvoice.issueDate", "Fecha")}
            </span>
            <span className="zh-summary-grid__value">{formatDate(invoice.issueDate)}</span>
          </div>
          <div>
            <span className="zh-summary-grid__label">
              {t("purchases.creditNote.affectedInvoice.total", "Total")}
            </span>
            <span className="zh-summary-grid__value">
              <ZHMoneyValue precision="money" value={invoice.grandTotal} currencySymbol="" />
            </span>
          </div>
          <div>
            <span className="zh-summary-grid__label">
              {t("purchases.creditNote.affectedInvoice.balanceDue", "Saldo pendiente")}
            </span>
            <span className="zh-summary-grid__value">—</span>
          </div>
        </div>
        <p className="pcn-hint">
          {t(
            "purchases.creditNote.affectedInvoice.balanceHint",
            "El saldo pendiente se valida en el servidor al crear/autorizar la nota de crédito.",
          )}
        </p>
      </ZHCard>

      {/* Sección 2: Detalle de compra afectada — siempre visible, líneas reales, solo lectura */}
      <ZHCard title={t("purchases.creditNote.invoiceLines.title", "Detalle de compra afectada")}>
        <PurchaseInvoiceLinesDetailTable lines={invoice.lines} />
      </ZHCard>

      {/* Sección 3: Tipo de nota de crédito — inmutable una vez guardada la NC fiscal */}
      <ZHCard
        title={
          <>
            {t("purchases.creditNote.type.title", "Tipo de nota de crédito")}
            <ZHFieldHelp helpKey={HELP_KEYS.PURCHASES_CREDIT_NOTE} />
          </>
        }
      >
        <div className="zh-radio-group">
          <label className="zh-radio-option">
            <input
              type="radio"
              name="creditNoteType"
              checked={creditNoteType === "Return"}
              disabled={isSubmitting}
              onChange={() => setCreditNoteType("Return")}
            />
            <span className="pcn-radio-label">
              {t("purchases.creditNote.type.return", "Devolución de productos")}
            </span>
          </label>
          <label className="zh-radio-option">
            <input
              type="radio"
              name="creditNoteType"
              checked={creditNoteType === "Discount"}
              disabled={isSubmitting}
              onChange={() => setCreditNoteType("Discount")}
            />
            <span className="pcn-radio-label">
              {t("purchases.creditNote.type.discount", "Descuento / promoción")}
            </span>
          </label>
        </div>
      </ZHCard>

      {/* Sección 4: Datos fiscales de la NC — común a ambos tipos, obligatoria antes de continuar */}
      {showFiscalForm && (
        <form onSubmit={(e) => void handleSubmit(onSubmitFiscal)(e)}>
          <ZHCard title={t("purchases.creditNote.fiscal.title", "Nota de crédito recibida / datos fiscales")}>
            <div className="pcn-fiscal-grid">
              <ZHField
                label={t("purchases.creditNote.fiscal.number", "Número NC")}
                required
                fieldError={errors.creditNoteNumber?.message}
              >
                <ZhTextInput className="zh-input" maxLength={17} {...register("creditNoteNumber")} />
              </ZHField>
              <ZHField
                label={t("purchases.creditNote.fiscal.accessKey", "Clave de acceso")}
                fieldError={errors.accessKey?.message}
              >
                <ZhTextInput className="zh-input" maxLength={49} readOnly={!!receptionDocumentId} {...register("accessKey")} />
              </ZHField>
              <ZHField
                label={t("purchases.creditNote.fiscal.authorizationNumber", "Autorización")}
                fieldError={errors.authorizationNumber?.message}
              >
                <ZhTextInput
                  className="zh-input"
                  maxLength={49}
                  {...register("authorizationNumber")}
                />
              </ZHField>
              <ZHField
                label={t("purchases.creditNote.fiscal.issueDate", "Fecha emisión")}
                required
                fieldError={errors.issueDate?.message}
              >
                <ZhDateInput {...register("issueDate")} />
              </ZHField>
            </div>
          </ZHCard>

          <ZHCard title={t("purchases.creditNote.reason.title", "Concepto / motivo")}>
            <ZHField
              label={t("purchases.creditNote.reason.label", "Motivo")}
              required
              fieldError={errors.reason?.message}
            >
              <ZhTextarea
                className="zh-input"
                rows={3}
                maxLength={500}
                {...register("reason")}
              />
            </ZHField>
          </ZHCard>

          {creditNoteType === "Discount" ? (
            <ZHCard
              title={t(
                "purchases.creditNote.taxSummaryLines.title",
                "Descuento por resumen fiscal de compra",
              )}
            >
              <PurchaseCreditNoteTaxSummaryLinesEditor
                taxSummaries={taxSummaries}
                selected={taxSummaryFields}
                append={appendTaxSummaryLine}
                remove={removeTaxSummaryLine}
                disabled={isSubmitting}
              />
            </ZHCard>
          ) : (
            <ZHCard title="Productos a devolver">
              {returnLoadError && <ZHPageNotice variant="error" message={returnLoadError} />}
              {historicalReturns.length > 0 && <ZHField label="Devolución histórica pendiente de NC">
                <ZhSelect value={historicalReturnId} disabled={isSubmitting} onChange={(e) => setHistoricalReturnId(e.target.value)}>
                  <option value="">Nueva devolución con esta NC</option>
                  {historicalReturns.map((r) => <option key={r.id} value={r.id}>{r.returnNumber} — {formatMoney(r.authorizedGrandTotal ?? 0, moneyDecimals)}</option>)}
                </ZhSelect>
              </ZHField>}
              {historicalReturn ? <ZHPageNotice variant="info" message="Se vinculará la NC a esta devolución histórica. No se repetirán inventario, CxP, saldo a favor ni asientos." /> :
                <PurchaseReturnableLinesEditor returnableLines={returnableLines} invoiceLines={invoice.lines}
                  selected={returnFields} append={appendReturn} remove={removeReturn} disabled={isSubmitting} />}

              {xmlMismatch && <ZHPageNotice variant="error" message={`El total a devolver debe coincidir con la NC/XML recibido (${receivedTotal == null ? "" : formatMoney(receivedTotal, moneyDecimals)}).`} />}
            </ZHCard>
          )}

          <ZHCard title={t("purchases.creditNote.summary.title", "Resumen de afectación")}>
            <div className="pcn-totals">
              <div>
                <span className="zh-summary-grid__label">
                  {t("purchases.creditNote.lines.subtotal", "Subtotal")}
                </span>
                <span className="zh-summary-grid__value">
                  <ZHMoneyValue precision="money" value={subtotal} currencySymbol="" />
                </span>
              </div>
              {(isDiscount || iceAmount > 0) && (
                <div>
                  <span className="zh-summary-grid__label">
                    {t("purchases.creditNote.taxSummaryLines.iceCredit", "ICE crédito")}
                  </span>
                  <span className="zh-summary-grid__value">
                    <ZHMoneyValue precision="tax" value={iceAmount} currencySymbol="" />
                  </span>
                </div>
              )}
              <div>
                <span className="zh-summary-grid__label">
                  {t("purchases.creditNote.lines.vatAmount", "IVA")}
                </span>
                <span className="zh-summary-grid__value">
                  <ZHMoneyValue precision="tax" value={vatAmount} currencySymbol="" />
                </span>
              </div>
              {!isDiscount && returnTotals.irbpnr > 0 && <div>
                <span className="zh-summary-grid__label">IRBPNR</span>
                <ZHMoneyValue precision="tax" value={returnTotals.irbpnr} currencySymbol="" />
              </div>}
              <div>
                <span className="zh-summary-grid__label">
                  {t("purchases.creditNote.lines.total", "Total crédito")}
                </span>
                <span className="zh-summary-grid__value">
                  <ZHMoneyValue precision="money" value={totalAmount} currencySymbol="" />
                </span>
              </div>
              <div>
                <span className="zh-summary-grid__label">
                  {t("purchases.creditNote.summary.reducesPayable", "Reduce CxP")}
                </span>
                <span className="zh-summary-grid__value">{t("common.yes", "Sí")}</span>
              </div>
              <div>
                <span className="zh-summary-grid__label">
                  {t("purchases.creditNote.summary.movesInventory", "Mueve inventario")}
                </span>
                <span className="zh-summary-grid__value">
                  {creditNoteType === "Return" && !historicalReturn ? t("common.yes", "Sí") : t("common.no", "No")}
                </span>
              </div>
              <div>
                <span className="zh-summary-grid__label">
                  {t("purchases.creditNote.summary.accounting", "Contabilidad")}
                </span>
                <span className="zh-summary-grid__value">
                  {historicalReturn && !isDiscount ? "Sin nuevos asientos (vinculación histórica)" : "Al autorizar la nota de crédito"}
                </span>
              </div>
            </div>
          </ZHCard>

          {receptionDocumentId && (
            <ZHCard
              title={t("purchases.creditNote.xmlDetail.title", "Detalle XML recibido")}
            >
              <Badge
                variant="neutral"
                label={t("purchases.creditNote.xmlDetail.badge", "Referencia del proveedor")}
              />
              <p className="pcn-hint">
                {t(
                  "purchases.creditNote.xmlDetail.help",
                  "Este detalle proviene del XML/TXT del proveedor y se usa solo para revisión.",
                )}
              </p>
              <p className="pcn-hint">
                {t("purchases.creditNote.xmlDetail.documentId", "Documento de recepción")}:{" "}
                {receptionDocumentId}
              </p>
            </ZHCard>
          )}

          <ZHFormActions
            // PURCHASE-CREDIT-NOTE-FULL-UX-FLOW-01 — "Volver" desde /purchases/credit-notes/new
            // (XML o manual) regresa al listado de NC, nunca a Facturas de compra.
            onCancel={() => navigate("/purchases/credit-notes")}
            onSave={() => void handleSubmit(onSubmitFiscal)()}
            hideDraft
            disableSave={isSubmitting || linesCount === 0 || (isDiscount ? anyTaxSummaryLineExceeds : invalidReturn || xmlMismatch)}
            labels={{
              cancel: t("common.back", "Volver"),
              save: isSubmitting
                ? t("common.saving", "Guardando...")
                : creditNoteType === "Discount"
                  ? t("purchases.creditNote.actions.create", "Crear nota de crédito")
                  : t("purchases.creditNote.actions.saveFiscal", "Guardar nota de crédito fiscal"),
            }}
          />
        </form>
      )}

    </PageShell>
  );
}
