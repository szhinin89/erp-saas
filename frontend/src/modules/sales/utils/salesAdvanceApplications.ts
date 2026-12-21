/**
 * SALES-RETURN-CUSTOMER-ADVANCE-01 (B04) — reglas de presentación de los anticipos aplicados en la
 * liquidación de Ventas/POS. La suma alimenta `computeSalesCollectionStatus` (única fórmula del
 * cobro); la validación aquí solo previene en pantalla: el backend revalida todo al confirmar.
 */
export interface SalesAdvanceApplicationValue {
  customerAdvanceId: string;
  amount: number;
}

function roundMoney(value: number, moneyDecimals: number): number {
  const factor = 10 ** moneyDecimals;
  return Math.round(value * factor) / factor;
}

/** Σ importes aplicados (positivos), redondeada a la escala de dinero de la empresa. */
export function sumAdvanceApplications(
  applications: readonly SalesAdvanceApplicationValue[] | undefined,
  moneyDecimals: number,
): number {
  return roundMoney(
    (applications ?? []).reduce((s, a) => s + Math.max(Number(a.amount) || 0, 0), 0),
    moneyDecimals,
  );
}

/**
 * Primer problema de la selección o `null`: importe sobre el saldo utilizable conocido del anticipo
 * (un anticipo ya no utilizable cuenta con saldo 0) o anticipos que superan el total de la factura.
 * `usableById` null = saldos no disponibles en pantalla (sin permiso o sin cargar): no se valida.
 */
export function advanceApplicationsIssue(
  applications: readonly SalesAdvanceApplicationValue[] | undefined,
  usableById: Readonly<Record<string, number>> | null,
  total: number | null,
  moneyDecimals: number,
): string | null {
  const inUse = (applications ?? []).filter((a) => (Number(a.amount) || 0) > 0);
  if (inUse.length === 0) return null;
  if (usableById) {
    const over = inUse.find(
      (a) =>
        roundMoney(a.amount, moneyDecimals) >
        roundMoney(usableById[a.customerAdvanceId] ?? 0, moneyDecimals),
    );
    if (over)
      return "El importe aplicado de un anticipo supera su saldo utilizable. Corrija los anticipos aplicados.";
  }
  if (
    total !== null &&
    sumAdvanceApplications(inUse, moneyDecimals) > roundMoney(total, moneyDecimals)
  )
    return "Los anticipos aplicados superan el total de la factura. Corrija los anticipos aplicados.";
  return null;
}
