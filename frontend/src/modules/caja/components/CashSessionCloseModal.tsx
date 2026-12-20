import { useId, type FormEventHandler } from "react";
import type { FieldErrors, UseFormRegister } from "react-hook-form";
import { ZHModal } from "../../../components/zh/ZHModal";
import { ZHBtn, ZHField, ZHGrid } from "../../../components/zh/ZHForm";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { ZHMoneyValue } from "../../../components/zh/ZHMoneyValue";
import { ZhNumberInput, ZhTextarea } from "../../../components/zh/inputs";
import { useI18n } from "../../../i18n/i18n";
import type { CloseCashSessionFormValues } from "../schemas/cajaSchema";
import "../styles/cash-session-close.css";

type Props = {
  branchName: string;
  registerName: string;
  expected: number;
  countedTotal: number;
  counts: CloseCashSessionFormValues["closingCounts"];
  register: UseFormRegister<CloseCashSessionFormValues>;
  errors: FieldErrors<CloseCashSessionFormValues>;
  saving: boolean;
  saveError: string;
  onSubmit: FormEventHandler<HTMLFormElement>;
  onClose: () => void;
};

/** Solo presentación: conserva el formulario, los índices y los importes del arqueo vigente. */
export function CashSessionCloseModal(props: Props) {
  const { t } = useI18n();
  const formId = useId();
  const difference = props.countedTotal - props.expected;
  const differenceState = difference === 0 ? "balanced" : difference < 0 ? "shortage" : "surplus";
  const rows = props.counts.map((count, index) => ({ count, index }));

  return (
    <ZHModal open size="lg" title={t("caja.session.closeModalTitle")}
      closeLabel={t("common.close")} closeOnBackdrop={false} onClose={props.onClose}
      footer={<>
        <ZHBtn type="button" variant="secondary" size="md" disabled={props.saving} onClick={props.onClose}>
          {t("common.cancel")}
        </ZHBtn>
        <ZHBtn type="submit" form={formId} variant="destructive" size="md" disabled={props.saving}>
          {props.saving ? t("caja.session.closingProgress") : t("caja.session.confirmClose")}
        </ZHBtn>
      </>}
    >
      <form id={formId} onSubmit={props.onSubmit} noValidate aria-busy={props.saving}>
        <ZHGrid cols={1}>
          {props.saveError && <ZHPageNotice variant="error" message={props.saveError} />}
          {props.errors.closingCounts?.message && (
            <ZHPageNotice variant="error" message={props.errors.closingCounts.message} />
          )}
          <div className="zh-summary-grid">
            <div><div className="zh-summary-grid__label">{t("caja.session.branch")}</div>
              <div className="zh-summary-grid__value">{props.branchName}</div></div>
            <div><div className="zh-summary-grid__label">{t("caja.session.register")}</div>
              <div className="zh-summary-grid__value">{props.registerName}</div></div>
          </div>
          <div className="cj-closing-summary" aria-live="polite">
            <div><div className="zh-summary-grid__label">{t("caja.session.expectedBalance")}</div>
              <ZHMoneyValue value={props.expected} precision="money" /></div>
            <div><div className="zh-summary-grid__label">{t("caja.session.totalCounted")}</div>
              <ZHMoneyValue value={props.countedTotal} precision="money" emphasis="grand" /></div>
            <div className={`cj-closing-difference--${differenceState}`}>
              <div className="zh-summary-grid__label">{t("caja.session.difference")}</div>
              <ZHMoneyValue value={difference} precision="money" emphasis="strong" />
              <div className="zh-text-xs">{t(`caja.session.${differenceState}`)}</div>
            </div>
          </div>
          <ZHGrid cols={2}>
            {(["banknotes", "coins"] as const).map((group) => (
              <section key={group} aria-labelledby={`${formId}-${group}`}>
                <h3 id={`${formId}-${group}`} className="zh-section-title">{t(`caja.session.${group}`)}</h3>
                <div className="cj-closing-denominations">
                  {rows.filter(({ count }) => group === "banknotes"
                    ? count.denominationValue >= 1 : count.denominationValue < 1).map(({ count, index }) => (
                    <div key={count._key} className="cj-closing-denomination">
                      <ZHField density="compact" label={`${t("caja.session.quantity")} · ${count.denominationLabel}`}
                        fieldError={props.errors.closingCounts?.[index]?.quantity?.message}>
                        <ZhNumberInput positiveOnly disabled={props.saving}
                          {...props.register(`closingCounts.${index}.quantity`, { valueAsNumber: true })} />
                      </ZHField>
                      <div className="cj-closing-amount">
                        <span className="zh-summary-grid__label">{t("common.total")}</span>
                        <ZHMoneyValue value={count.denominationValue * count.quantity} precision="money" />
                      </div>
                    </div>
                  ))}
                </div>
              </section>
            ))}
          </ZHGrid>
          <ZHField density="compact" label={t("caja.session.closeNotes")} fieldError={props.errors.closeNotes?.message}>
            <ZhTextarea {...props.register("closeNotes")} rows={2} disabled={props.saving} />
          </ZHField>
        </ZHGrid>
      </form>
    </ZHModal>
  );
}
