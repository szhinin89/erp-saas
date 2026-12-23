import { ZHBtn } from "../../../components/zh/ZHForm";
import type { SalesPageContext } from "../hooks/useSalesPage";
import {
  isCheckoutCorrectableBlocker,
  type SalesCheckout,
} from "../hooks/useSalesCheckout";

export interface EmitButtonProps {
  ctx: SalesPageContext;
  checkout: SalesCheckout;
}

// ── Cobrar (F8) ─────────────────────────────────────────────────────────
// ZH-COLLECTION-01 C03: la acción principal abre el checkout (useSalesCheckout) antes de
// completar el cobro; la emisión se confirma una sola vez dentro del checkout (`canEmit`).
// Habilitación y motivo salen de `emitBlockers` (POS-CANEMIT-SSOT-01): solo bloquean los
// bloqueantes previos al cobro; con líneas observadas el clic lleva a la primera.
export function EmitButton({ ctx, checkout }: EmitButtonProps) {
  const priorBlocker = ctx.emitBlockers.find(
    (b) => !isCheckoutCorrectableBlocker(b, ctx.configBlocksBeforeCollection),
  );
  const hasLineIssues = !!ctx.lineIssues?.length;

  return (
    <div className="sales-emit-wrap">
      <ZHBtn
        variant="cta"
        onClick={checkout.openCheckout}
        disabled={!checkout.canOpen && !hasLineIssues}
        aria-disabled={!checkout.canOpen}
        title={
          !checkout.canOpen && priorBlocker
            ? `No se puede cobrar: ${priorBlocker.message}`
            : undefined
        }
      >
        <span className="material-symbols-outlined zh-icon-lg">
          point_of_sale
        </span>
        Cobrar (F8)
      </ZHBtn>
    </div>
  );
}
