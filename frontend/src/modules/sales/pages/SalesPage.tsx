import { salesLineCorrectionSummary } from "../utils/salesLineIssues";
import { useEffect, useRef, useState } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { ZHBtn, ZHField } from "../../../components/zh/ZHForm";
import { ZHSriServiceHealth } from "../../../components/zh/ZHSriServiceHealth";
import { ZHIconButton } from "../../../components/zh/ZHIconButton";
import { ZHMoneyValue } from "../../../components/zh/ZHMoneyValue";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { ZHSectionHelp } from "../../../components/zh/help";
import { HELP_KEYS } from "../../../help";
import { formatMoney } from "../../../lib/sanitizers";
import { usePrecisionDecimals } from "../../../hooks/usePrecisionPolicy";
import { CustomerPicker } from "../components/CustomerPicker";
import { SalesPriceListContext } from "../components/SalesPriceListContext";
import { SalesInvoiceDetailsSection } from "../components/SalesInvoiceDetailsSection";
import { SalesInvoiceOrderOrigin } from "../orders/components/SalesInvoiceOrderOrigin";
import { useSalesInvoiceOrderOrigin } from "../orders/hooks/useSalesInvoiceOrderOrigin";
import { CashSessionNotice } from "../components/CashSessionNotice";
import { SalesFormChecklist } from "../components/SalesFormChecklist";
import { SalesOperationalHeader } from "../components/SalesOperationalHeader";
import { EmitButton } from "../components/EmitButton";
import { PaymentMethodsSection } from "../components/PaymentMethodsSection";
import { SalesInvoiceLookupModal } from "../components/SalesInvoiceLookupModal";
import { SalesPageDialogs } from "../components/SalesPageDialogs";
import { useSalesCheckout } from "../hooks/useSalesCheckout";
import { useSalesPage } from "../hooks/useSalesPage";
import { useRideActions } from "../../ride/facades/rideGenerationFacade";
import { useDocumentTitle } from "../../../hooks/useDocumentTitle";
import "../styles/sales-invoice.css";
import "../../../styles/shared/erp-form-core.css";
import "./SalesPage.css";

export function SalesPage() {
  const ctx = useSalesPage();
  // SALES-POS-WORKSPACE-01: la consulta rápida cubre el POS (solo lectura) sin tocar la venta activa;
  // mientras está abierta suspende F2/F4/Escape (detalle de líneas) y F8 (checkout).
  const [invoiceLookupOpen, setInvoiceLookupOpen] = useState(false);
  const checkout = useSalesCheckout(ctx, !invoiceLookupOpen); // ZH-COLLECTION-01 C03
  const ride = useRideActions("Sales");
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const openedFromParam = useRef(false);
  const [sriDiagnosticOpen, setSriDiagnosticOpen] = useState(false);
  const moneyDecimals = usePrecisionDecimals("money"); // texto de ayuda (04E)
  const order = useSalesInvoiceOrderOrigin(ctx.editing?.id); // datos comerciales protegidos

  // Anulación confirmada → listado de facturas (la navegación respeta el guard de cambios sin
  // guardar). Ante un fallo el documento permanece abierto con el aviso de error existente.
  const handleConfirmCancel = async (reason: string) => {
    if (await ctx.handleCancel(reason)) navigate("/sales/invoices");
  };

  // Esta pantalla tiene layout propio (sf-layout) y no pasa por PageShell, así que
  // debe sincronizar el título de la pestaña explícitamente. Los textos de esta
  // página son literales en español (misma convención que "Nueva Factura" abajo).
  useDocumentTitle(
    ctx.editing
      ? `Factura ${ctx.editing.invoiceNumber}`
      : "Punto de venta",
  );

  // Entrada cruzada desde el Kardex ("Ver documento origen"): abre la factura referida.
  useEffect(() => {
    const invoiceId = searchParams.get("invoiceId");
    if (invoiceId && !openedFromParam.current) {
      openedFromParam.current = true;
      void ctx.loadForEdit(invoiceId);
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [searchParams]);

  return (
    // POS-VIEWPORT-LAYOUT-01: la página ocupa exactamente el alto disponible (opt-in del shell
    // `.shell-fill-viewport`): no hace scroll, solo el detalle de líneas. El historial vive en
    // /sales/invoices (SALES-POS-WORKSPACE-01).
    <div className="sales-page-root sales-page-root--pos shell-fill-viewport">
      {/* ── Aviso caja no abierta / no se pudo verificar ────────────── */}
      <CashSessionNotice ctx={ctx} />

      {/* ── Aviso de error de guardado/emisión — área superior, siempre visible sin
          depender del scroll del sidebar (ver SalesErrorNotice en useSalesPage.ts). */}
      {ctx.saveError && (
        <div className="sales-page-save-error">
          <ZHPageNotice
            variant="error"
            message={ctx.saveError.title}
            detail={ctx.saveError.detail}
          />
          <ZHBtn variant="secondary" onClick={() => ctx.setSaveError(null)}>Revisar y reintentar</ZHBtn>
        </div>
      )}

      {/* ═══════════════════════════ POS Layout (nueva / editar) ═══════════════════════════ */}
      <div className="sf-layout">
        {/* POS-OPERATIONAL-HEADER-01: header operativo compacto — título + Consultar factura +
            contexto fiscal (sucursal, establecimiento, punto, tipo de emisión, ambiente si es
            electrónica) + Configuración. Siempre visible, primera fila del layout. El ambiente
            SRI solo se muestra en ventas electrónicas (fuente única ctx.isElectronic). */}
        <SalesOperationalHeader ctx={ctx} onOpenInvoiceLookup={() => setInvoiceLookupOpen(true)} />

        {/* ── SIDEBAR — Cliente + Cobro (POS-OPERATIONAL-HEADER-01) ── */}
        <div className="sf-sidebar">
          <SalesInvoiceOrderOrigin origin={order.origin} />
          {/* Cliente */}
          <div className="sf-sidebar__section sf-sidebar__section--customer">
            <div className="sf-sidebar__header zh-section-title">
              <span className="material-symbols-outlined sf-sidebar__header-icon">
                person
              </span>
              Cliente
              <span
                className="material-symbols-outlined sf-sidebar__header-right"
                title="Nuevo cliente"
              >
                person_add
              </span>
            </div>
            <ZHField
              density="compact"
              fieldError={ctx.errors.customerId?.message}
            >
              <CustomerPicker
                value={ctx.formWatch.customerId || null}
                onChange={ctx.handleCustomerChange}
                disabled={ctx.fieldDisabled || ctx.repricingLoading || order.locked}
                onCreateNew={order.locked ? undefined : ctx.openNewCustomerModal}
                onEditSelected={
                  ctx.customerProfile ? ctx.openEditCustomerModal : undefined
                }
                editLabel="Editar datos"
              />
            </ZHField>
            <SalesPriceListContext state={ctx.priceListHeader} />
            {ctx.customerProfile && (
              <div className="sales-form-customer-profile">
                {ctx.customerProfile.address && (
                  <div
                    className="sales-form-profile-row"
                    title={ctx.customerProfile.address}
                  >
                    <span className="material-symbols-outlined zh-icon-sm">
                      location_on
                    </span>
                    {ctx.customerProfile.address}
                  </div>
                )}
                {ctx.customerProfile.email && (
                  <div
                    className="sales-form-profile-row"
                    title={ctx.customerProfile.email}
                  >
                    <span className="material-symbols-outlined zh-icon-sm">
                      mail
                    </span>
                    {ctx.customerProfile.email}
                  </div>
                )}
                {ctx.customerProfile.phone && (
                  <div
                    className="sales-form-profile-row"
                    title={ctx.customerProfile.phone}
                  >
                    <span className="material-symbols-outlined zh-icon-sm">
                      phone
                    </span>
                    {ctx.customerProfile.phone}
                  </div>
                )}
              </div>
            )}
            {ctx.isConsumerFinalCustomer &&
              ctx.consumerFinalPolicy &&
              (ctx.consumerFinalAmountExceeded ? (
                <ZHPageNotice
                  variant="error"
                  message={ctx.consumerFinalPolicy.amountExceededMessage}
                />
              ) : (
                <ZHSectionHelp
                  className="sales-consumer-final-help"
                  helpKey={HELP_KEYS.SALES_CUSTOMER_CONSUMER_FINAL}
                  variables={{
                    maxConsumerFinalAmount: formatMoney(
                      ctx.consumerFinalPolicy.consumerFinalMaxAmount,
                      moneyDecimals,
                    ),
                  }}
                />
              ))}
          </div>

          {/* Total a cobrar (protagonista del flujo B) + desglose de impuestos compacto */}
          <div className="sf-sidebar__section sales-form-tax-section">
            <div className="sf-total-box">
              <div className="sf-total-box__header">
                <span className="sf-total-box__label zh-section-title">
                  Total a Cobrar
                </span>
              </div>
              <div className="sf-total-box__amount">
                <ZHMoneyValue
                  value={ctx.grandTotal}
                  precision="money"
                  emphasis="total"
                />
              </div>
              {/* Base e IVA siempre; ICE e IRBPNR solo si el documento los declara (ADR-053).
                  Cada par etiqueta-importe es indivisible y el resumen envuelve sin desbordar. */}
              <div className="sales-tax-summary" aria-label="Resumen de impuestos">
                {([["Base", ctx.summary.netSubtotal, "money", true], ["IVA", ctx.summary.vat, "tax", true],
                  ["ICE", ctx.summary.ice, "tax", false], ["IRBPNR", ctx.summary.irbpnr, "tax", false]] as const)
                  .filter(([, amount, , always]) => always || (amount ?? 0) > 0).map(([label, amount, precision]) => (
                    <span key={label} className="sales-tax-summary__item">{label} <ZHMoneyValue value={amount} precision={precision} /></span>
                  ))}
              </div>
              {(ctx.totalDiscount ?? 0) > 0 && (
                <div className="sf-summary__discount-total">
                  <span>Descuento:</span>
                  <span>
                    -
                    <ZHMoneyValue value={ctx.totalDiscount} precision="money" />
                  </span>
                </div>
              )}
            </div>
          </div>

          {/* ZH-COLLECTION-01 C03: la captura del cobro vive en el checkout (Cobrar F8);
              aquí solo queda la consulta histórica de una factura emitida. */}
          {ctx.readOnly && <PaymentMethodsSection ctx={ctx} commercialLocked={order.locked} />}

          {/* Errors */}
          {ctx.errors.lines && (
            <div className="sf-sidebar__section">
              <ZHPageNotice
                variant="error"
                message={
                  ctx.errors.lines.message ??
                  ctx.errors.lines.root?.message ??
                  ""
                }
              />
            </div>
          )}
        </div>

        {/* ── MAIN AREA ── */}
        <div className="sf-main">
          {!!ctx.lineIssues?.length && <div className="sf-line-error-summary" role="status">
            <span>{salesLineCorrectionSummary(ctx.lineIssues)}</span>
            <ZHBtn variant="secondary" onClick={ctx.focusFirstInvalidLine}>Ir al primero</ZHBtn>
          </div>}
          <SalesInvoiceDetailsSection
            lines={ctx.lines}
            lineIssues={ctx.lineIssues}
            backendLines={ctx.editing?.lines}
            readOnly={ctx.readOnly}
            commercialLocked={order.locked}
            disabled={ctx.fieldDisabled}
            onRemoveLine={ctx.removeLine}
            onUpdateLine={ctx.updateLine}
            onAddItemLine={ctx.addLineWithItem}
            onUpdateLineWarehouse={ctx.onUpdateLineWarehouse}
            onUpdateLinePresentation={ctx.onUpdateLinePresentation}
            warehouses={ctx.warehouses}
            selectedWarehouseId={ctx.selectedWarehouseId}
            onWarehouseChange={ctx.handleWarehouseChange}
            vatRates={ctx.vatRatesMap}
            calculatedLines={ctx.summary.lines}
            stockShortages={ctx.stockShortages}
            focusSignal={ctx.productSearchFocusKey + checkout.productFocusSignal}
            customerId={ctx.formWatch.customerId || undefined}
            lineAddMode={ctx.lineAddMode}
            onLineAddModeChange={ctx.setLineAddMode}
            shortcutsSuspended={invoiceLookupOpen}
          />
        </div>

        {/* ── BOTTOM BAR ── */}
        <div className="sf-bottombar">
          {ctx.isElectronic && (
            <div className="sf-bottombar__sri">
              <span className="sf-bottombar__sri-label">
                <span className="material-symbols-outlined zh-icon-sm sales-page-sri-icon">
                  qr_code_2
                </span>
                Clave de Acceso SRI
              </span>
              <span className="sf-bottombar__sri-key zh-code-value">
                {ctx.editing?.accessKey ?? "— se genera al emitir —"}
              </span>
              {/* Salud técnica SRI (monitor central): único indicador visible. El ping de
                  entrada y el aviso al emitir (refreshSriConnectivity en useSalesPage.ts) se
                  conservan y alimentan el mismo monitor — nunca bloquea la captura ni la emisión. */}
              <ZHSriServiceHealth />
            </div>
          )}

          {/* POS-OPERATIONAL-HEADER-01: "Siguiente paso" / "Listo para emitir" en una línea,
              junto a Emitir (misma fuente ctx.emitBlockers / ctx.canEmit). */}
          {ctx.isDraft && !ctx.readOnly && <SalesFormChecklist ctx={ctx} compact />}

          {/* POS-VIEWPORT-LAYOUT-01: contador discreto de líneas (no es un KPI). */}
          {ctx.lines.length > 0 && (
            <span className="sf-bottombar__count">
              {ctx.lines.length === 1 ? "1 producto" : `${ctx.lines.length} productos`}
            </span>
          )}

          <div className="sf-bottombar__spacer" />

          <div className="sf-bottombar__primary-actions">
            {/* SALES-MANUAL-CASH-MOVEMENT-INTEGRATION-08 — misma regla de disponibilidad que
                /treasury/cash (empresa lo permite + usuario tiene caja.record + turno abierto),
                resuelta por el mismo hook compartido; nunca decidida aquí. `myCashSession` no
                nulo ya significa "hay un turno abierto para este usuario" (ver useSalesPage.ts,
                GET /cash-sessions/my). Fail-closed: cualquier condición en falso/cargando/error
                oculta el botón. */}
            {ctx.manualCashMovement.allowManualMovements &&
              ctx.manualCashMovement.canRecordManualMovements &&
              ctx.myCashSession?.status === "Open" && (
                <ZHBtn
                  type="button"
                  variant="secondary"
                  size="sm"
                  onClick={ctx.manualCashMovement.openMovementModal}
                >
                  <span className="material-symbols-outlined zh-icon-lg">
                    add
                  </span>
                  Movimiento de caja
                </ZHBtn>
              )}

            <ZHBtn
              type="button"
              variant="secondary"
              size="sm"
              onClick={() => void ctx.clearForm()}
            >
              <span className="material-symbols-outlined zh-icon-lg">
                delete_sweep
              </span>
              Limpiar Todo
            </ZHBtn>

            {ctx.isDraft && !order.released && <EmitButton ctx={ctx} checkout={checkout} />}

            {ctx.editing &&
              ctx.isElectronic &&
              ctx.editing.status === "Authorized" &&
              ctx.editing.electronicStatus === "None" && (
                <ZHBtn
                  variant="secondary"
                  size="sm"
                  onClick={() => void ctx.handleGenerateElectronicDocument()}
                  disabled={ctx.saving}
                  title="Esta factura fue autorizada pero nunca generó su documento electrónico — regenera el registro en el Monitor."
                >
                  <span className="material-symbols-outlined zh-icon-lg">
                    bolt
                  </span>
                  Generar documento electrónico
                </ZHBtn>
              )}

            {ctx.editing && ctx.editing.status === "Authorized" && (
              <ZHBtn
                variant="secondary"
                size="sm"
                className="sales-bottombar-btn--danger"
                onClick={() => ctx.setModalCancelReason(true)}
              >
                <span className="material-symbols-outlined zh-icon-lg">
                  block
                </span>
                Anular
              </ZHBtn>
            )}
          </div>

          {/* POS-EMISSION-VISIBILITY-01: acciones secundarias = solo electrónicas (diagnóstico SRI,
              RIDE). Una venta física no tiene ninguna. */}
          {ctx.editing && ctx.isElectronic && (
            <div
              className="sf-bottombar__secondary-actions"
              aria-label="Acciones secundarias de factura"
            >
              {ctx.editing && ctx.isElectronic && (
                <ZHIconButton
                  icon="troubleshoot"
                  title="Ver diagnóstico SRI"
                  onClick={() => setSriDiagnosticOpen(true)}
                />
              )}

              {ctx.editing && ctx.isElectronic && ctx.editing.status === "Authorized" && (
                <ZHBtn
                  variant="secondary"
                  size="sm"
                  disabled={ride.ridePending}
                  onClick={() => void ride.handleViewRide(ctx.editing!.id)}
                  title="Abre el PDF del RIDE en una pestaña nueva. Reutiliza el ya generado si no cambió nada."
                >
                  <span className="material-symbols-outlined zh-icon-lg">
                    picture_as_pdf
                  </span>
                  Ver RIDE
                </ZHBtn>
              )}

              {ctx.editing && ctx.isElectronic && ctx.editing.status === "Authorized" && (
                <ZHBtn
                  variant="secondary"
                  size="sm"
                  disabled={ride.ridePending}
                  onClick={() =>
                    void ride.handleDownloadRide(
                      ctx.editing!.id,
                      ctx.editing!.invoiceNumber,
                    )
                  }
                >
                  <span className="material-symbols-outlined zh-icon-lg">
                    download
                  </span>
                  Descargar RIDE
                </ZHBtn>
              )}

              {ctx.editing && ctx.isElectronic && ctx.editing.status === "Authorized" && (
                <ZHBtn
                  variant="secondary"
                  size="sm"
                  disabled={ride.ridePending}
                  onClick={() =>
                    void ride.handleRegenerateRide(ctx.editing!.id)
                  }
                  title="Fuerza una nueva generación del RIDE aunque el ya almacenado siga siendo válido."
                >
                  <span className="material-symbols-outlined zh-icon-lg">
                    refresh
                  </span>
                  Regenerar RIDE
                </ZHBtn>
              )}
            </div>
          )}
        </div>
      </div>

      <SalesPageDialogs
        ctx={ctx}
        checkout={checkout}
        ride={ride}
        commercialLocked={order.locked}
        sriDiagnosticOpen={sriDiagnosticOpen}
        onCloseSriDiagnostic={() => setSriDiagnosticOpen(false)}
        onConfirmCancel={(reason) => void handleConfirmCancel(reason)}
      />

      {invoiceLookupOpen && <SalesInvoiceLookupModal onClose={() => setInvoiceLookupOpen(false)} />}
    </div>
  );
}
