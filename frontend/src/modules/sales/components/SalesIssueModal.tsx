import { useCallback, useEffect, useRef, useState } from "react";
import { ZHModal } from "../../../components/zh/ZHModal";
import { ZHBtn } from "../../../components/zh/ZHForm";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { ZHMoneyValue } from "../../../components/zh/ZHMoneyValue";
import { useI18n } from "../../../i18n/i18n";
import { SalesElectronicStatusBadge } from "./SalesStatusBadges";
import { salesElectronicStatusPresentation } from "../utils/salesStatusPresentation";
import { formatDateTime } from "../../../lib/formatters/dateFormatters";
import { salesService, type SalesInvoiceDto } from "../api/salesService";
import {
  buildReceiptPrintJobRequest,
  PrintAgentError,
  printAgentUserMessage,
  retryReceiptPrintJob,
  submitReceiptPrintJob,
  type PrintJobResponse,
} from "../api/printAgentClient";
import { operationalPreferencesLookupFacade } from "../../configuracion/facades/operationalPreferencesLookupFacade";
import type { IssuePhase, IssueErrorInfo } from "../hooks/useSalesPage";
import { persistedCashTendered } from "../utils/salesCashTendered";
import "../styles/sales-invoice.css";

interface SalesIssueModalProps {
  phase: IssuePhase;
  isElectronic: boolean;

  // Confirm
  customerName: string;
  isConsumerFinalCustomer?: boolean;
  lineCount: number;
  /** Importes oficiales del documento (ADR-053); null mientras no hay cálculo vigente. */
  subtotal: number | null;
  discount: number | null;
  vat: number | null;
  /** ICE e IRBPNR declarados; solo se muestran cuando el documento los tiene. */
  ice?: number | null;
  irbpnr?: number | null;
  total: number | null;

  // Processing — pasos reales que el frontend conoce (issueStepsFor, POS-ISSUE-REAL-PROGRESS-01)
  steps: readonly string[];
  stepIndex: number;

  // Success
  result: SalesInvoiceDto | null;
  ridePending: boolean;
  xmlDownloading: boolean;
  onPrintRide: () => void;
  onDownloadPdf: () => void;
  onDownloadXml: () => void;

  // Error (solo fallas de infraestructura — interno/comunicación)
  error: IssueErrorInfo | null;
  onRetry: () => void;

  // Shared
  onCancel: () => void;
  onConfirm: () => void;
  onNewSale: () => void;
}

type ReceiptPrintState = "idle" | "printing" | "success" | "error";

export function SalesIssueModal({
  phase,
  isElectronic,
  customerName,
  isConsumerFinalCustomer = false,
  lineCount,
  subtotal,
  discount,
  vat,
  ice = null,
  irbpnr = null,
  total,
  steps,
  stepIndex,
  result,
  ridePending,
  xmlDownloading,
  onPrintRide,
  onDownloadPdf,
  onDownloadXml,
  error,
  onRetry,
  onCancel,
  onConfirm,
  onNewSale,
}: SalesIssueModalProps) {
  // Durante la emisión no se puede cerrar el flujo (Escape, backdrop y la X
  // del header quedan neutralizados porque onClose ignora la llamada).
  const canClose = phase !== "processing";
  const { t } = useI18n();
  // POS-CASH-TENDERED-01: Recibido/Vuelto salen de lo PERSISTIDO en los pagos de la factura
  // emitida (mismo dato que la tirilla y la reimpresión), nunca del estado del POS.
  const cashTendered = persistedCashTendered(result?.payments);
  // POS-EMISSION-VISIBILITY-01: el resultado se decide por el snapshot de la factura emitida.
  const resultIsElectronic = result?.emissionType === "Electronic";
  const rideAvailable = resultIsElectronic && result?.electronicStatus === "Authorized";
  const confirmBtnRef = useRef<HTMLButtonElement>(null);
  const [receiptPrintState, setReceiptPrintState] =
    useState<ReceiptPrintState>("idle");
  const [receiptPrintMessage, setReceiptPrintMessage] = useState<string | null>(
    null,
  );
  const [receiptPrintDetail, setReceiptPrintDetail] = useState<string | null>(
    null,
  );
  const [lastFailedReceiptJobId, setLastFailedReceiptJobId] = useState<
    string | null
  >(null);
  // Preferencia operativa printing.salesReceipt.mode/copies (CONFIG-DYNAMIC-OPERATIONS-01).
  // Falla abierta al comportamiento actual (AskBeforePrint, 1 copia) si no se puede cargar —
  // la impresión de tirilla no debe bloquearse por un problema al leer esta preferencia.
  const [printingPrefs, setPrintingPrefs] = useState<{
    mode: "AskBeforePrint" | "AlwaysPrint" | "NeverAutoPrint";
    copies: number;
  }>({ mode: "AskBeforePrint", copies: 1 });

  useEffect(() => {
    let cancelled = false;
    operationalPreferencesLookupFacade
      .getPreferences()
      .then((dto) => {
        if (cancelled) return;
        setPrintingPrefs({
          mode: dto.printing.salesReceiptMode,
          copies: dto.printing.salesReceiptCopies,
        });
      })
      .catch(() => {
        // Mantener el default (AskBeforePrint, 1 copia) — ver comentario arriba.
      });
    return () => {
      cancelled = true;
    };
  }, []);

  // ZHModal enfoca automáticamente el primer elemento focusable del cuerpo/footer
  // en orden de documento — el cuerpo de 'confirm' no tiene campos, así que ese
  // primer elemento sería "Cancelar". Se sobrescribe a propósito para que Enter
  // confirme la emisión de inmediato (flujo rápido de cajero).
  useEffect(() => {
    if (phase === "confirm") confirmBtnRef.current?.focus();
  }, [phase]);

  useEffect(() => {
    setReceiptPrintState("idle");
    setReceiptPrintMessage(null);
    setReceiptPrintDetail(null);
    setLastFailedReceiptJobId(null);
  }, [result?.id]);

  // Memoizado: ZHModal reejecuta su efecto de foco/Escape cuando `onClose`
  // cambia de identidad (dependencia de su useEffect) — sin useCallback se
  // recreaba en cada render y robaba el foco repetidamente durante 'processing'.
  const handleClose = useCallback(() => {
    if (!canClose) return;
    if (phase === "success") onNewSale();
    else onCancel();
  }, [canClose, phase, onNewSale, onCancel]);

  const handlePrintReceipt = useCallback(async () => {
    if (!result) return;

    const deterministicJobId = `invoice-${result.id}-receipt`;
    setReceiptPrintState("printing");
    setReceiptPrintMessage("Imprimiendo...");
    setReceiptPrintDetail(null);

    try {
      // POS-CASH-TENDERED-01: el payload oficial ya trae Efectivo recibido / Vuelto desde los
      // pagos persistidos — la tirilla inicial y cualquier reimpresión imprimen lo mismo.
      const payload = await salesService.getReceiptPrintPayload(result.id);
      const request = buildReceiptPrintJobRequest(
        payload,
        undefined,
        printingPrefs.copies,
      );
      const response: PrintJobResponse =
        lastFailedReceiptJobId === request.jobId
          ? await retryReceiptPrintJob(request.jobId)
          : await submitReceiptPrintJob(request);

      setReceiptPrintState("success");
      setReceiptPrintMessage(
        response.duplicate
          ? "La tirilla ya estaba registrada en el agente de impresión."
          : "Tirilla enviada a impresión.",
      );
      setReceiptPrintDetail(null);
      setLastFailedReceiptJobId(null);
    } catch (err) {
      setReceiptPrintState("error");
      setReceiptPrintMessage(printAgentUserMessage(err));
      setReceiptPrintDetail(
        err instanceof PrintAgentError
          ? (err.detail ?? null)
          : "Error de impresión; puede reintentar.",
      );
      setLastFailedReceiptJobId(
        err instanceof PrintAgentError && err.kind === "job-failed"
          ? deterministicJobId
          : null,
      );
    }
  }, [lastFailedReceiptJobId, result, printingPrefs.copies]);

  // printing.salesReceipt.mode = AlwaysPrint: imprime automáticamente al llegar a "success",
  // sin esperar el clic manual — una sola vez por factura (guardado por receiptPrintState).
  useEffect(() => {
    if (
      phase === "success" &&
      result &&
      printingPrefs.mode === "AlwaysPrint" &&
      receiptPrintState === "idle"
    ) {
      void handlePrintReceipt();
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [phase, result, printingPrefs.mode, receiptPrintState]);

  if (phase === "idle") return null;

  const TITLE_BY_PHASE: Record<Exclude<IssuePhase, "idle">, string> = {
    confirm: isElectronic ? "Emitir Factura Electrónica" : "Emitir Factura",
    processing: isElectronic ? "Procesando factura electrónica..." : "Procesando venta...",
    success: "Venta completada",
    error: "No se pudo emitir la factura",
  };
  const title = TITLE_BY_PHASE[phase];

  const footer =
    phase === "confirm" ? (
      <>
        <ZHBtn type="button" variant="ghost" size="md" onClick={onCancel}>
          Cancelar
        </ZHBtn>
        <ZHBtn
          ref={confirmBtnRef}
          type="button"
          variant="primary"
          size="md"
          onClick={onConfirm}
        >
          Emitir Factura
        </ZHBtn>
      </>
    ) : phase === "success" ? (
      <>
        {printingPrefs.mode !== "NeverAutoPrint" && (
          <ZHBtn
            type="button"
            variant="ghost"
            size="md"
            disabled={receiptPrintState === "printing"}
            onClick={() => void handlePrintReceipt()}
          >
            <span className="material-symbols-outlined zh-icon-md">
              receipt_long
            </span>
            {receiptPrintState === "printing"
              ? "Imprimiendo..."
              : receiptPrintState === "success"
                ? "Reimprimir tirilla"
                : "Imprimir tirilla"}
          </ZHBtn>
        )}
        {/* RIDE = representación del XML AUTORIZADO por el SRI: solo electrónica autorizada. */}
        {rideAvailable && (
          <>
            <ZHBtn
              type="button"
              variant="ghost"
              size="md"
              disabled={ridePending}
              onClick={onPrintRide}
            >
              Imprimir RIDE
            </ZHBtn>
            <ZHBtn
              type="button"
              variant="ghost"
              size="md"
              disabled={ridePending}
              onClick={onDownloadPdf}
            >
              Descargar PDF
            </ZHBtn>
          </>
        )}
        {resultIsElectronic && (
          <ZHBtn
            type="button"
            variant="ghost"
            size="md"
            disabled={xmlDownloading}
            onClick={onDownloadXml}
          >
            {xmlDownloading ? "Descargando..." : "Descargar XML"}
          </ZHBtn>
        )}
        <ZHBtn type="button" variant="primary" size="md" onClick={onNewSale}>
          Nueva venta
        </ZHBtn>
      </>
    ) : phase === "error" ? (
      <>
        <ZHBtn type="button" variant="ghost" size="md" onClick={onCancel}>
          Cerrar
        </ZHBtn>
        <ZHBtn type="button" variant="primary" size="md" onClick={onRetry}>
          Reintentar
        </ZHBtn>
      </>
    ) : undefined; // 'processing' — sin acciones disponibles

  return (
    <ZHModal
      open
      size="sm"
      title={title}
      onClose={handleClose}
      closeOnBackdrop={canClose}
      footer={footer}
    >
      {phase === "confirm" && (
        <div className="sf-authorize-summary">
          {isElectronic && isConsumerFinalCustomer && (
            <ZHPageNotice variant="warning"
              message="Desde el 01/01/2026, una vez transmitida al SRI, esta factura no admite notas de crédito. Verifique el receptor antes de emitir; si necesita identificar al cliente, cámbielo ahora." />
          )}
          <dl className="zh-description-grid">
            <dt>Cliente</dt>
            <dd>{customerName || "—"}</dd>
            <dt>Nro. de productos</dt>
            <dd>{lineCount}</dd>
            <dt>Subtotal</dt>
            <dd>
              <ZHMoneyValue value={subtotal} precision="money" />
            </dd>
            <dt>Descuento</dt>
            <dd>
              <ZHMoneyValue value={discount} precision="money" />
            </dd>
            <dt>IVA</dt>
            <dd>
              <ZHMoneyValue value={vat} precision="tax" />
            </dd>
            {(ice ?? 0) > 0 && (
              <>
                <dt>ICE</dt>
                <dd>
                  <ZHMoneyValue value={ice} precision="tax" />
                </dd>
              </>
            )}
            {(irbpnr ?? 0) > 0 && (
              <>
                <dt>IRBPNR</dt>
                <dd>
                  <ZHMoneyValue value={irbpnr} precision="tax" />
                </dd>
              </>
            )}
            <dt>Total</dt>
            <dd>
              <ZHMoneyValue value={total} precision="money" emphasis="total" />
            </dd>
          </dl>
          <p className="zh-confirm-message">
            {isElectronic
              ? "Esta acción emitirá la factura electrónica y no podrá editarse posteriormente."
              : "Esta acción emitirá la factura y no podrá editarse posteriormente."}
          </p>
        </div>
      )}

      {phase === "processing" && (
        <ul className="sf-issue-steps">
          {steps.map((label, i) => (
            <li
              key={label}
              className={`sf-issue-step${i < stepIndex ? " sf-issue-step--done" : i === stepIndex ? " sf-issue-step--active" : ""}`}
            >
              <span className="sf-issue-step__num">
                {i < stepIndex ? (
                  <span className="material-symbols-outlined zh-icon-sm">
                    check
                  </span>
                ) : (
                  i + 1
                )}
              </span>
              <span className="sf-issue-step__label">{label}</span>
              {i === stepIndex && (
                <span className="sf-search-spinner" aria-hidden="true" />
              )}
            </li>
          ))}
        </ul>
      )}

      {phase === "success" && result && (
        <div className="sf-issue-success">
          <div className="sf-issue-success__number zh-code-value">{result.invoiceNumber}</div>
          <dl className="zh-description-grid">
            {resultIsElectronic && (
              <>
                <dt>Estado electrónico</dt>
                <dd>
                  <SalesElectronicStatusBadge
                    emissionType={result.emissionType}
                    electronicStatus={result.electronicStatus}
                    size="md"
                  />
                </dd>
              </>
            )}
            {resultIsElectronic && result.accessKey && (
              <>
                <dt>Clave de acceso</dt>
                <dd className="sf-issue-success__mono zh-code-value">{result.accessKey}</dd>
              </>
            )}
            {resultIsElectronic && result.authorizationNumber && (
              <>
                <dt>Nro. de autorización</dt>
                <dd className="sf-issue-success__mono zh-code-value">
                  {result.authorizationNumber}
                </dd>
              </>
            )}
            <dt>Fecha/hora</dt>
            <dd>
              {formatDateTime(result.authorizationDate ?? result.createdAt)}
            </dd>
            <dt>Total</dt>
            <dd>
              <ZHMoneyValue value={result.grandTotal} precision="money" emphasis="total" />
            </dd>
            {cashTendered && (
              <>
                <dt>Recibido</dt>
                <dd>
                  <ZHMoneyValue value={cashTendered.cashReceived} precision="money" />
                </dd>
                <dt>Vuelto</dt>
                <dd>
                  <ZHMoneyValue value={cashTendered.cashChange} precision="money" emphasis="total" />
                </dd>
              </>
            )}
          </dl>
          {resultIsElectronic &&
            (result.electronicIssueError || result.electronicStatus !== "Authorized") && (
            <ZHPageNotice
              variant="warning"
              message={
                result.electronicIssueError
                  ? `El documento electrónico quedó pendiente de autorización: ${result.electronicIssueError} Puede reintentarlo desde el Monitor de comprobantes.`
                  : `El documento electrónico quedó en estado "${salesElectronicStatusPresentation(result.emissionType, result.electronicStatus, t).label}", pendiente de autorización. Puede reintentarlo desde el Monitor de comprobantes.`
              }
            />
          )}
          {receiptPrintState !== "idle" && receiptPrintMessage && (
            <ZHPageNotice
              variant={receiptPrintState === "error" ? "error" : "info"}
              message={receiptPrintMessage}
              detail={
                receiptPrintState === "error"
                  ? (receiptPrintDetail ?? undefined)
                  : undefined
              }
            />
          )}
        </div>
      )}

      {phase === "error" && error && (
        <ZHPageNotice
          variant="error"
          message={error.message}
          detail="La factura conserva su número asignado — puede reintentar sin riesgo de duplicarlo."
        />
      )}
    </ZHModal>
  );
}
