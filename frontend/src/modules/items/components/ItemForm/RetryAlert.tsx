import { ZHBtn, ZHFormAlert } from "../../../../components/zh/ZHForm";

/** Error de una consulta comercial, junto al dato que falta, con su reintento. */
export function RetryAlert({ t, message, onRetry }: {
  t: (key: string, fallback?: string) => string;
  message: string;
  onRetry: () => void;
}) {
  return (
    <div role="alert">
      <ZHFormAlert type="error" message={message} />
      <ZHBtn type="button" variant="secondary" size="sm" onClick={onRetry}>
        {t("common.retry", "Reintentar")}
      </ZHBtn>
    </div>
  );
}
