import type { ComponentProps, ReactNode, Ref } from "react";
import { ZhDecimalInput } from "../inputs";
import { ZHBtn } from "../ZHForm";
import "./collection.css";
export interface ZHCollectionCashCaptureProps {
  inputProps: Omit<ComponentProps<typeof ZhDecimalInput>, "ref" | "precision" | "defaultValue"> & { id: string; value: string; "data-collection-autofocus"?: string };
  inputRef?: Ref<HTMLInputElement>;
  help?: ReactNode;
  exactAmount?: number;
  quickAmounts: readonly number[];
  onQuickAmount: (amount: number) => void;
  onClear: () => void;
}
export function ZHCollectionCashCapture({ inputProps, inputRef, help, exactAmount, quickAmounts,
  onQuickAmount, onClear }: ZHCollectionCashCaptureProps) {
  return (
    <div className="zh-collection-tender">
      <div className="zh-collection-tender__label">
        <label htmlFor={inputProps.id}>Efectivo recibido</label>
        {help}
      </div>
      <div className="zh-collection-tender__field">
        <span className="zh-collection-tender__currency" aria-hidden="true">
          $
        </span>
        <ZhDecimalInput {...inputProps} ref={inputRef} precision="money" positiveOnly className="zh-collection-tender__input" />
      </div>
      {/* POS-OPERATIONAL-HEADER-01: en multipago el monto aplicado ya se ve rotulado
          ("APLICADO") en la celda de Efectivo — sin texto repetido aquí. */}
      {!inputProps.disabled && (
        <div className="zh-collection-tender__quick" aria-label="Montos rápidos de efectivo">
          {exactAmount !== undefined && (
            <ZHBtn type="button" variant="primary" size="sm"
              className="zh-collection-tender__quick-btn"
              onClick={() => onQuickAmount(exactAmount)}>Exacto</ZHBtn>
          )}
          {quickAmounts.map((amount) => (
            <ZHBtn
              key={amount}
              type="button"
              variant="secondary"
              size="xs"
              className="zh-collection-tender__quick-btn"
              onClick={() => {
                onQuickAmount(amount);
              }}
            >
              ${amount}
            </ZHBtn>
          ))}
          <ZHBtn
            type="button"
            variant="ghost"
            size="xs"
            className="zh-collection-tender__quick-btn"
            onClick={() => {
              onClear();
            }}
          >
            Limpiar
          </ZHBtn>
        </div>
      )}
    </div>
  );
}
