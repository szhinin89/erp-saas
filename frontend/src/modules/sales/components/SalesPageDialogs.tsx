import { ZHConfirmModal, ZHPromptModal } from "../../../components/zh/ZHConfirmModal";
import { ManualCashMovementModal } from "../../caja/facades/manualCashMovementFacade";
import type { useRideActions } from "../../ride/facades/rideGenerationFacade";
import type { SalesCheckout } from "../hooks/useSalesCheckout";
import type { SalesPageContext } from "../hooks/useSalesPage";
import { issueStepsFor } from "../utils/salesIssueSteps";
import { QuickCustomerModal } from "./QuickCustomerModal";
import { SalesCheckoutModal } from "./SalesCheckoutModal";
import { SalesElectronicDiagnosticDrawer } from "./SalesElectronicDiagnosticDrawer";
import { SalesIssueModal } from "./SalesIssueModal";
import { SalesRepricingTable } from "./SalesRepricingTable";

interface SalesPageDialogsProps {
  ctx: SalesPageContext;
  checkout: SalesCheckout;
  ride: ReturnType<typeof useRideActions>;
  commercialLocked: boolean;
  sriDiagnosticOpen: boolean;
  onCloseSriDiagnostic: () => void;
  /** Confirmación del motivo de anulación; la página resuelve la navegación posterior. */
  onConfirmCancel: (reason: string) => void;
}

/**
 * SALES-POS-WORKSPACE-01 — modales y paneles del POS extraídos de `SalesPage.tsx` sin cambiar sus
 * propiedades ni callbacks: movimiento de caja, checkout, emisión, anulación, cambio de cliente,
 * diagnóstico SRI y cliente rápido.
 */
export function SalesPageDialogs({
  ctx,
  checkout,
  ride,
  commercialLocked,
  sriDiagnosticOpen,
  onCloseSriDiagnostic,
  onConfirmCancel,
}: SalesPageDialogsProps) {
  return (
    <>
      {/* SALES-MANUAL-CASH-MOVEMENT-INTEGRATION-08 — exactamente el mismo componente que usa
          /treasury/cash (ManualCashMovementModal), controlado por el mismo hook compartido
          (useManualCashMovementFlow, vía ctx.manualCashMovement) — cero lógica de negocio nueva
          en Sales, mismo endpoint/permiso/configuración de empresa que Caja. */}
      <ManualCashMovementModal
        open={ctx.manualCashMovement.movementModalOpen}
        saving={ctx.manualCashMovement.saving}
        saveError={ctx.manualCashMovement.saveError}
        register={ctx.manualCashMovement.movementForm.register}
        errors={ctx.manualCashMovement.movementForm.formState.errors}
        selectedMovementType={ctx.manualCashMovement.selectedMovementType}
        movementTypes={ctx.manualCashMovement.movementTypes}
        reasons={ctx.manualCashMovement.reasons}
        reasonsLoading={ctx.manualCashMovement.reasonsLoading}
        onSubmit={ctx.manualCashMovement.handleRecordMovement}
        onClose={ctx.manualCashMovement.closeMovementModal}
      />

      <SalesCheckoutModal ctx={ctx} checkout={checkout} commercialLocked={commercialLocked} />

      <SalesIssueModal
        phase={ctx.issuePhase}
        isElectronic={ctx.isElectronic}
        steps={issueStepsFor(ctx.isElectronic)}
        stepIndex={ctx.issueStepIndex}
        result={ctx.issueResult}
        ridePending={ride.ridePending}
        xmlDownloading={ctx.xmlDownloading}
        onPrintRide={() =>
          ctx.issueResult && void ride.handleViewRide(ctx.issueResult.id)
        }
        onDownloadPdf={() =>
          ctx.issueResult &&
          void ride.handleDownloadRide(
            ctx.issueResult.id,
            ctx.issueResult.invoiceNumber,
          )
        }
        onDownloadXml={() => void ctx.handleDownloadXml()}
        error={ctx.issueError}
        onRetry={ctx.retryIssue}
        onCancel={ctx.closeIssueFlow}
        onNewSale={() => { checkout.dismiss(); ctx.startNewSale(); }}
      />

      <ZHPromptModal
        open={ctx.modalCancelReason}
        variant="danger"
        title="Anular Factura"
        message={
          ctx.editing
            ? `¿ANULAR factura ${ctx.editing.invoiceNumber}? Esta acción NO se puede deshacer.`
            : ""
        }
        label="Motivo de anulación"
        placeholder="Ingrese el motivo..."
        confirmLabel="Anular"
        onCancel={() => ctx.setModalCancelReason(false)}
        onConfirm={onConfirmCancel}
      />

      <ZHConfirmModal
        open={!!ctx.repricingModal}
        variant="warning"
        title="Cambio de cliente"
        message={
          ctx.repricingModal && (
            <div className="sales-repricing-modal">
              <p className="zh-confirm-message">
                El cambio de cliente modifica los precios de{" "}
                {ctx.repricingModal.rows.length} producto
                {ctx.repricingModal.rows.length === 1 ? "" : "s"}.
              </p>
              <SalesRepricingTable rows={ctx.repricingModal.rows} />
            </div>
          )
        }
        confirmLabel="Cambiar cliente y recalcular"
        cancelLabel="Cancelar"
        onCancel={ctx.cancelRepricing}
        onConfirm={ctx.confirmRepricing}
      />

      {ctx.editing && (
        <SalesElectronicDiagnosticDrawer
          open={sriDiagnosticOpen}
          invoiceId={ctx.editing.id}
          invoiceNumber={ctx.editing.invoiceNumber}
          onClose={onCloseSriDiagnostic}
        />
      )}

      <QuickCustomerModal
        open={ctx.modalNewCustomer}
        isEdit={ctx.newCustIsEdit}
        saving={ctx.newCustSaving}
        error={ctx.newCustError}
        custId={ctx.newCustId}
        custName={ctx.newCustName}
        custIdType={ctx.newCustIdType}
        custAddress={ctx.newCustAddress}
        custEmail={ctx.newCustEmail}
        custPhone={ctx.newCustPhone}
        sriIdTypes={ctx.sriIdTypes}
        onCustIdChange={ctx.setNewCustId}
        onCustNameChange={ctx.setNewCustName}
        onCustIdTypeChange={ctx.setNewCustIdType}
        onCustAddressChange={ctx.setNewCustAddress}
        onCustEmailChange={ctx.setNewCustEmail}
        onCustPhoneChange={ctx.setNewCustPhone}
        onSave={ctx.handleSaveQuickCustomer}
        onCancel={() => ctx.setModalNewCustomer(false)}
      />
    </>
  );
}
