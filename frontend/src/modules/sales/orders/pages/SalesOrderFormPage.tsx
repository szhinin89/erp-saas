import { Controller, FormProvider } from "react-hook-form";
import { useNavigate, useParams } from "react-router-dom";
import { LoadingState, NoAccessPage, PageShell } from "../../../../components/PageShell";
import { ZHBtn, ZHField, ZHFormSection } from "../../../../components/zh/ZHForm";
import { ZHCard } from "../../../../components/zh/ZHCard";
import { ZHMoneyValue } from "../../../../components/zh/ZHMoneyValue";
import { ZHPageNotice } from "../../../../components/zh/ZHPageNotice";
import { ZHPickerSelectedValue } from "../../../../components/zh/ZHPickerSelectedValue";
import { ZhDateInput, ZhSelect, ZhTextarea } from "../../../../components/zh/inputs";
import { usePermissionsUi } from "../../../../access/usePermissionsUi";
import { useI18n } from "../../../../i18n/i18n";
import { CustomerPicker } from "../../components/CustomerPicker";
import {
  SALES_ORDERS_LIST_ROUTE,
  SALES_ORDERS_ROUTE,
  SALES_ORDER_PERMISSIONS,
} from "../api/salesOrderService";
import { SalesOrderLinesEditor } from "../components/SalesOrderLinesEditor";
import { SalesOrderTotals } from "../components/SalesOrderTotals";
import { useSalesOrderForm } from "../hooks/useSalesOrderForm";
import { useSalesOrderTotals } from "../hooks/useSalesOrderTotals";
import { HELP_KEYS } from "../../../../help";
import "../../styles/sales-invoice.css";
import "../styles/sales-orders.css";

/** Permiso oficial de consulta de terceros, exigido por el selector de clientes. */
const CUSTOMER_SEARCH_PERMISSION = "masterdata.businesspartners.view";

/** Alta y edición comercial de un pedido en borrador. No reserva existencias. */
export function SalesOrderFormPage() {
  const { id } = useParams<{ id: string }>();
  const { canShow } = usePermissionsUi();
  const required = id ? SALES_ORDER_PERMISSIONS.update : SALES_ORDER_PERMISSIONS.create;
  const { t } = useI18n();
  if (!canShow(required)) return <NoAccessPage title={t("app.accessDenied.title")} />;
  return <SalesOrderForm key={id ?? "new"} orderId={id ?? null} />;
}

function SalesOrderForm({ orderId }: { orderId: string | null }) {
  const { t } = useI18n();
  const navigate = useNavigate();
  const { canShow } = usePermissionsUi();
  const state = useSalesOrderForm(orderId, (saved) =>
    navigate(`${SALES_ORDERS_ROUTE}/${saved.id}`),
  );
  const { form, order } = state;
  const saving = state.saving;
  const busy = saving || state.resolvingPrices;
  const {
    register,
    control,
    formState: { errors },
  } = form;
  const calculation = useSalesOrderTotals(control);
  const calculating = calculation.status === "calculating";
  const saveDisabled = busy || calculating || calculation.status === "error";
  const back = orderId ? `${SALES_ORDERS_ROUTE}/${orderId}` : SALES_ORDERS_LIST_ROUTE;
  const title = orderId
    ? `${t("sales.orders.form.editTitle")} ${order?.orderNumber ?? ""}`.trim()
    : t("sales.orders.new");
  const editable = !order || (order.status === "Draft" && order.billing.canEdit);

  return (
    <PageShell
      helpKey={HELP_KEYS.SALES_ORDER_FORM}
      kicker={t("sales.orders.title")}
      title={title}
      subtitle={t("sales.orders.form.subtitle")}
      action={
        <ZHBtn type="button" variant="ghost" onClick={() => navigate(back)}>
          {t(orderId ? "common.back" : "sales.orders.form.viewOrders")}
        </ZHBtn>
      }
    >
      {state.loading ? (
        <LoadingState />
      ) : state.loadError ? (
        <>
          <ZHPageNotice variant="error" message={state.loadError} />
          <ZHBtn type="button" variant="ghost" onClick={() => void state.reload()}>
            {t("common.retry")}
          </ZHBtn>
        </>
      ) : !editable ? (
        <ZHPageNotice
          variant="warning"
          message={t(
            order?.status === "Draft"
              ? "sales.orders.form.hasInvoice"
              : "sales.orders.form.notDraft",
          )}
        />
      ) : (
        <FormProvider {...form}>
          <form
            key={state.entryKey}
            className="zh-stack shell-sticky-context"
            noValidate
            onSubmit={(event) => void state.submit(event, orderId ? "view" : "new")}
          >
            {state.catalogError ? (
              <ZHPageNotice variant="warning" message={state.catalogError} />
            ) : null}
            <ZHCard className="so-header-card">
              <div className="so-header">
                <ZHField
                  density="compact"
                  label={t("sales.orders.field.customer")}
                  required
                  fieldError={errors.customerId?.message}
                >
                  <Controller
                    name="customerId"
                    control={control}
                    render={({ field }) =>
                      // El cliente del pedido se muestra con los datos del documento: no requiere
                      // permiso sobre terceros. Cambiarlo sí, y usa el selector oficial.
                      order && field.value === order.customerId ? (
                        <ZHPickerSelectedValue
                          title={
                            <>
                              {order.customerName}
                              <span className="zh-text-muted"> · {order.customerTaxId}</span>
                            </>
                          }
                          clearLabel={t("sales.orders.form.changeCustomer")}
                          onClear={
                            canShow(CUSTOMER_SEARCH_PERMISSION) && !busy
                              ? () => void state.changeCustomer("")
                              : undefined
                          }
                        />
                      ) : (
                        <CustomerPicker
                          value={field.value || null}
                          disabled={busy}
                          autoFocus={state.entryKey > 0}
                          onChange={(customer) => void state.changeCustomer(customer?.id ?? "")}
                        />
                      )
                    }
                  />
                </ZHField>
                <ZHField
                  density="compact"
                  label={t("sales.orders.field.orderDate")}
                  required
                  fieldError={errors.orderDate?.message}
                >
                  <ZhDateInput disabled={busy} {...register("orderDate")} />
                </ZHField>
                <ZHField
                  density="compact"
                  label={t("sales.orders.field.paymentTerm")}
                  required
                  fieldError={errors.paymentTermId?.message}
                >
                  <ZhSelect disabled={busy} {...register("paymentTermId")}>
                    <option value="">{t("sales.orders.form.selectPaymentTerm")}</option>
                    {state.paymentTermOptions.map((term) => (
                      <option key={term.id} value={term.id}>
                        {term.name}
                      </option>
                    ))}
                  </ZhSelect>
                </ZHField>
                <ZHField
                  density="compact"
                  label={t("sales.orders.field.notes")}
                  fieldError={errors.notes?.message}
                >
                  <ZhTextarea rows={1} maxLength={1000} disabled={busy} {...register("notes")} />
                </ZHField>
              </div>
            </ZHCard>

            <ZHFormSection title={t("sales.orders.lines.title")}>
              <SalesOrderLinesEditor
                onChangePresentation={state.changePresentation}
                warehouses={state.warehouseOptions}
                searchWarehouseId={state.searchWarehouseId}
                onSearchWarehouseChange={state.setSearchWarehouseId}
                onAddItem={state.addItem}
                canSearch={
                  canShow(SALES_ORDER_PERMISSIONS.create) ||
                  canShow(SALES_ORDER_PERMISSIONS.update)
                }
                disabled={busy}
                calculated={calculation.result?.lines ?? null}
              />
            </ZHFormSection>

            {calculation.status === "ready" ? (
              <SalesOrderTotals totals={calculation.result.totals} />
            ) : calculation.status === "error" ? (
              <ZHPageNotice
                variant="error"
                message={t("sales.orders.totals.error")}
                detail={calculation.error}
              />
            ) : calculation.status !== "empty" ? (
              <p className="zh-inline-empty" role="status">
                {t(`sales.orders.totals.${calculation.status}`)}
              </p>
            ) : null}

            {state.submitError ? (
              <ZHPageNotice
                variant="error"
                message={t("sales.orders.form.saveError")}
                detail={state.submitError}
              />
            ) : null}
            <div className="pg-actions-bar so-actionbar">
              <div className="pg-actions-info">
                <span>{t("sales.orders.form.referenceTotal")}</span>
                {calculation.status === "ready" ? (
                  <ZHMoneyValue
                    precision="money"
                    value={calculation.result.totals.totalAmount}
                    emphasis="total"
                  />
                ) : (
                  <strong aria-live="polite">
                    {calculating ? t("sales.orders.totals.calculating") : "—"}
                  </strong>
                )}
              </div>
              <div className="pg-actions-buttons">
                <ZHBtn
                  type="button"
                  variant="ghost"
                  disabled={busy}
                  onClick={() => navigate(back)}
                >
                  {t("common.cancel")}
                </ZHBtn>
                {orderId ? null : (
                  <ZHBtn
                    type="button"
                    variant="secondary"
                    disabled={saveDisabled}
                    onClick={() => void state.submit(undefined, "view")}
                  >
                    {t("sales.orders.form.saveAndView")}
                  </ZHBtn>
                )}
                <ZHBtn type="submit" variant="primary" disabled={saveDisabled}>
                  {saving
                    ? t("common.saving")
                    : t(orderId ? "sales.orders.form.save" : "sales.orders.form.saveAndNew")}
                </ZHBtn>
              </div>
            </div>
          </form>
        </FormProvider>
      )}
    </PageShell>
  );
}
