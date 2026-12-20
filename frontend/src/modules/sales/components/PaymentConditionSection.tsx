import { useOptionalI18n } from "../../../i18n/i18n";
import { ZHField } from "../../../components/zh/ZHForm";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { ZhSelect } from "../../../components/zh/inputs";
import type { SalesPageContext } from "../hooks/useSalesPage";

/** The selection remains available when a fully paid draft returns to credit. */
export function PaymentConditionSection({ ctx, commercialLocked }: {
  ctx: SalesPageContext; commercialLocked: boolean;
}) {
  const { t } = useOptionalI18n();
  const hasCredit = ctx.payments.some(p => p.amount > 0 &&
    ctx.paymentMethods.some(pm => pm.id === p.paymentMethodId && pm.isCreditAllowed));
  const fullyPaid = ctx.collection.appliedOk && !hasCredit;
  return <>
    {!commercialLocked && !ctx.isConsumerFinalCustomer && !!ctx.paymentTermsList?.length && (
      <ZHField label={t("sales.paymentCondition.selection")} fieldError={ctx.errors?.paymentTermId?.message}>
        <ZhSelect value={ctx.formWatch.paymentTermId ?? ""} disabled={ctx.fieldDisabled}
          onChange={e => ctx.setValue("paymentTermId", e.target.value, { shouldDirty: true })}>
          <option value="">{t("sales.paymentCondition.select")}</option>
          {ctx.paymentTermsList.filter(p => p.isActive).map(p =>
            <option key={p.id} value={p.id}>{p.name}</option>)}
        </ZhSelect>
      </ZHField>
    )}
    {fullyPaid && !commercialLocked && (
      <ZHPageNotice variant="info" message={t("sales.paymentCondition.cash")} />
    )}
    {ctx.isCreditTerm && !hasCredit && (!fullyPaid || commercialLocked) && (
      <ZHPageNotice variant="info" message={t(commercialLocked
        ? "sales.paymentCondition.order" : "sales.paymentCondition.credit")} />
    )}
  </>;
}
