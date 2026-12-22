import { Link } from "react-router-dom";
import { useI18n } from "../../../../i18n/i18n";
import { ErpPageTemplate } from "../../../../templates/ErpPageTemplate";
import { ZHPageNotice } from "../../../../components/zh/ZHPageNotice";
import { ZHGrid, ZHField, ZHBtn } from "../../../../components/zh/ZHForm";
import { ZHCard } from "../../../../components/zh/ZHCard";
import { ZHFieldLabel } from "../../../../components/zh/ZHFieldLabel";
import { ZHInfoRow } from "../../../../components/zh/ZHInfoRow";
import { ZHDataValue } from "../../../../components/zh/ZHDataValue";
import { ZHLineCard } from "../../../../components/zh/ZHLineCard";
import { ZHRowDeleteAction } from "../../../../components/zh/ZHRowDeleteAction";
import { ZhWarehouseSelector } from "../../../../components/zh/inputs/ZhWarehouseSelector";
import { ZhDecimalInput } from "../../../../components/zh/inputs/ZhDecimalInput";
import { ZhTextInput } from "../../../../components/zh/inputs/ZhTextInput";
import { Badge, EmptyState } from "../../../../components/PageShell";
import { StockItemPicker } from "../../components/StockItemPicker";
import { useStockTransferPage } from "../hooks/useStockTransferPage";
import { compareDecimal, type DecimalText } from "../../../../lib/sanitizers";
import { usePrecisionFormatter } from "../../../../hooks/usePrecisionPolicy";
import { HELP_KEYS } from "../../../../help";
import "./StockTransferPage.css";

function statusBadge(
  status: string,
  t: (key: string, fallback?: string) => string,
): { label: string; variant: "orange" | "green" | "gray" } {
  if (status === "Confirmed")
    return { label: t("inventory.transfers.status.confirmed", "Confirmada"), variant: "green" };
  if (status === "Cancelled")
    return { label: t("inventory.transfers.status.cancelled", "Anulada"), variant: "gray" };
  return { label: t("inventory.transfers.status.draft", "Borrador"), variant: "orange" };
}

function availabilityBadge(
  available: DecimalText,
  availableText: string,
  quantity: number,
  t: (key: string, fallbackOrParams?: string | Record<string, string | number>) => string,
): { label: string; variant: "red" | "orange" | "green" } {
  const label = t("inventory.transfers.labels.available", { count: availableText });
  if (compareDecimal(quantity, available) > 0) return { label, variant: "red" };
  if (compareDecimal(available, 5) <= 0) return { label, variant: "orange" };
  return { label, variant: "green" };
}

/**
 * P1-INVENTORY-WAREHOUSE-TRANSFER-UI-01 / -POLISH-01 — pantalla independiente de
 * transferencias entre bodegas, consumiendo el backend existente (POST
 * /inventory/stock/transfers + /transfers/{id}/confirm). No es un modal de Kardex ni se
 * mezcla con ajustes de inventario. Backend es la autoridad: esta UI solo previene
 * combinaciones inválidas antes de enviar (origen=destino, líneas vacías, cantidad<=0,
 * cantidad>stock conocido) — el backend vuelve a validar todo al confirmar.
 * Ancho máximo (`.itf-page`) y tarjetas ZHCard son puro ajuste visual — sin cambios de
 * lógica ni de contrato respecto a la versión anterior.
 */
export function StockTransferPage() {
  const { t } = useI18n();
  const baseQuantity = usePrecisionFormatter("baseQuantity");
  const ctx = useStockTransferPage();

  const badge = ctx.transfer ? statusBadge(ctx.transfer.status, t) : null;

  return (
    <ErpPageTemplate
      helpKey={HELP_KEYS.INVENTORY_TRANSFERS_OVERVIEW}
      title={t("inventory.transfers.title", "Transferencias entre bodegas")}
      subtitle={t(
        "inventory.transfers.description",
        "Mueve stock entre bodegas de la misma empresa manteniendo trazabilidad en Kardex.",
      )}
    >
      <div className="itf-page">
        {ctx.error && (
          <ZHPageNotice
            variant="error"
            message={t("inventory.transfers.messages.error", "Error")}
            detail={ctx.error}
          />
        )}
        {ctx.successMessage && (
          <ZHPageNotice variant="success" message={ctx.successMessage} />
        )}

        <ZHCard title={t("inventory.transfers.sections.originDestination", "Origen y destino")}>
          <ZHGrid cols={2}>
            <ZHField
              label={t("inventory.transfers.fields.sourceWarehouse", "Bodega origen")}
              required
              hint={
                ctx.sourceWarehouseId
                  ? (ctx.branchNameForWarehouse(ctx.sourceWarehouseId) ??
                    t("inventory.transfers.messages.branchUnavailable", "Sucursal no disponible"))
                  : undefined
              }
            >
              <ZhWarehouseSelector
                value={ctx.sourceWarehouseId || null}
                onChange={(id) => ctx.setSourceWarehouseId(id)}
                fallbackWarehouses={ctx.warehouses}
                disabled={ctx.formLocked}
                placeholder={t(
                  "inventory.transfers.placeholders.sourceWarehouse",
                  "Seleccione bodega origen",
                )}
              />
            </ZHField>
            <ZHField
              label={t("inventory.transfers.fields.targetWarehouse", "Bodega destino")}
              required
              hint={
                ctx.targetWarehouseId
                  ? (ctx.branchNameForWarehouse(ctx.targetWarehouseId) ??
                    t("inventory.transfers.messages.branchUnavailable", "Sucursal no disponible"))
                  : undefined
              }
            >
              <ZhWarehouseSelector
                value={ctx.targetWarehouseId || null}
                onChange={(id) => ctx.setTargetWarehouseId(id)}
                fallbackWarehouses={ctx.warehouses}
                disabled={ctx.formLocked}
                placeholder={t(
                  "inventory.transfers.placeholders.targetWarehouse",
                  "Seleccione bodega destino",
                )}
              />
            </ZHField>
          </ZHGrid>
          {ctx.sameWarehouse && (
            <ZHPageNotice
              variant="warning"
              message={t(
                "inventory.transfers.messages.sameWarehouse",
                "La bodega origen y destino no pueden ser la misma.",
              )}
            />
          )}
        </ZHCard>

        <ZHCard title={t("inventory.transfers.sections.products", "Productos")}>
          {!ctx.formLocked && (
            <div className="itf-picker-wrap">
              <StockItemPicker
                onSelect={(p) => void ctx.addLine(p)}
                disabled={ctx.formLocked}
                placeholder={t(
                  "inventory.transfers.placeholders.searchProduct",
                  "Buscar por SKU o nombre...",
                )}
                emptyText={(query) => t("inventory.transfers.messages.noResults", { query })}
              />
            </div>
          )}

          {ctx.lines.length === 0 ? (
            <EmptyState
              message={t(
                "inventory.transfers.messages.emptyProductsHint",
                "Agregue al menos un producto para transferir.",
              )}
            />
          ) : (
            <div className="itf-lines">
              {ctx.lines.map((line, index) => (
                <ZHLineCard
                  key={line._key}
                  className="itf-line"
                  rail={
                    <>
                      <span className="itf-line__index zh-text-muted zh-text-xs">
                        {String(index + 1).padStart(2, "0")}
                      </span>
                      {!ctx.formLocked && (
                        <ZHRowDeleteAction
                          compact
                          showText={false}
                          title={t("inventory.transfers.actions.removeLine", "Quitar línea")}
                          ariaLabel={t("inventory.transfers.actions.removeLineAria", {
                            name: line.name,
                          })}
                          onClick={() => ctx.removeLine(line._key)}
                        />
                      )}
                    </>
                  }
                >
                  <div className="itf-line__main">
                    <div className="itf-line__info">
                      <div className="itf-line__title-row">
                        {line.sku && (
                          <span className="itf-line__code zh-code-value">{line.sku}</span>
                        )}
                      </div>
                      <div className="itf-line__name zh-row-title" title={line.name}>
                        {line.name}
                      </div>
                    </div>

                    <div className="itf-line__qty">
                      <ZHFieldLabel size="sm">
                        {t("inventory.transfers.fields.quantity", "Cantidad")}
                      </ZHFieldLabel>
                      <ZhDecimalInput
                        precision="quantity"
                        positiveOnly
                        density="compact"
                        defaultValue={line.quantity}
                        disabled={ctx.formLocked}
                        // 04A1: commit solo tras edición real (no por foco/blur ni por escala oculta).
                        onValueCommit={(value) => ctx.updateLineQuantity(line._key, Number(value) || 0)}
                      />
                    </div>

                    {line.availableAtSource !== null && (
                      <div className="itf-line__stock">
                        <ZHFieldLabel size="sm">
                          {t("inventory.transfers.fields.availableAtSource", "En origen")}
                        </ZHFieldLabel>
                        <Badge
                          {...availabilityBadge(
                            line.availableAtSource,
                            baseQuantity(line.availableAtSource),
                            line.quantity,
                            t,
                          )}
                        />
                      </div>
                    )}
                  </div>
                </ZHLineCard>
              ))}
            </div>
          )}
        </ZHCard>

        {!ctx.formLocked && (
          <ZHCard
            title={t("inventory.transfers.sections.observations", "Observaciones")}
            className="itf-details"
          >
            <ZHGrid cols={2}>
              <ZHField label={t("inventory.transfers.fields.reason", "Motivo")}>
                <ZhTextInput
                  value={ctx.reason}
                  onChange={(e) => ctx.setReason(e.target.value)}
                  maxLength={200}
                  placeholder={t(
                    "inventory.transfers.placeholders.reason",
                    "Ej. Reabastecimiento sucursal",
                  )}
                />
              </ZHField>
              <ZHField label={t("inventory.transfers.fields.notes", "Notas")}>
                <ZhTextInput
                  value={ctx.notes}
                  onChange={(e) => ctx.setNotes(e.target.value)}
                  maxLength={500}
                />
              </ZHField>
            </ZHGrid>
          </ZHCard>
        )}

        <ZHCard title={t("inventory.transfers.sections.summary", "Resumen")} className="itf-summary">
          <ZHInfoRow
            label={<ZHFieldLabel size="sm">{t("inventory.transfers.fields.lines", "Líneas")}</ZHFieldLabel>}
            value={<ZHDataValue variant="numeric">{ctx.lines.length}</ZHDataValue>}
          />
          <ZHInfoRow
            label={
              <ZHFieldLabel size="sm">
                {t("inventory.transfers.fields.totalUnits", "Total unidades")}
              </ZHFieldLabel>
            }
            value={<ZHDataValue variant="numeric">{ctx.totalUnits}</ZHDataValue>}
          />
          <ZHInfoRow
            label={
              <ZHFieldLabel size="sm">
                {t("inventory.transfers.fields.originToDestination", "Origen → Destino")}
              </ZHFieldLabel>
            }
            value={
              <ZHDataValue>
                {ctx.sourceWarehouse?.name ?? "—"} → {ctx.targetWarehouse?.name ?? "—"}
              </ZHDataValue>
            }
          />
          {ctx.transfer && badge && (
            <ZHInfoRow
              label={<ZHFieldLabel size="sm">{t("inventory.transfers.fields.status", "Estado")}</ZHFieldLabel>}
              value={<Badge label={badge.label} variant={badge.variant} />}
            />
          )}
          {ctx.transfer && (
            <ZHInfoRow
              label={
                <ZHFieldLabel size="sm">
                  {t("inventory.transfers.fields.transferNumber", "N.º transferencia")}
                </ZHFieldLabel>
              }
              value={<ZHDataValue variant="code">{ctx.transfer.transferNumber}</ZHDataValue>}
            />
          )}
        </ZHCard>

        <div className="zh-form-actions-row zh-form-actions-row--end itf-actions">
          {!ctx.transfer ? (
            <>
              <ZHBtn
                variant="ghost"
                size="sm"
                type="button"
                onClick={ctx.resetForm}
                disabled={ctx.creating}
              >
                {t("inventory.transfers.actions.clear", "Limpiar")}
              </ZHBtn>
              <ZHBtn
                variant="primary"
                size="sm"
                type="button"
                onClick={() => void ctx.createTransfer()}
                disabled={ctx.creating}
              >
                {ctx.creating
                  ? t("inventory.transfers.actions.creating", "Creando...")
                  : t("inventory.transfers.actions.create", "Crear transferencia")}
              </ZHBtn>
            </>
          ) : ctx.isDraft ? (
            <>
              <ZHBtn
                variant="ghost"
                size="sm"
                type="button"
                onClick={ctx.resetForm}
                disabled={ctx.confirming}
              >
                {t("inventory.transfers.actions.newTransfer", "Nueva transferencia")}
              </ZHBtn>
              <ZHBtn
                variant="primary"
                size="sm"
                type="button"
                onClick={() => void ctx.confirmTransfer()}
                disabled={ctx.confirming}
              >
                {ctx.confirming
                  ? t("inventory.transfers.actions.confirming", "Confirmando...")
                  : t("inventory.transfers.actions.confirm", "Confirmar transferencia")}
              </ZHBtn>
            </>
          ) : (
            <>
              <Link
                to={`/inventory/kardex?warehouseId=${ctx.sourceWarehouseId}`}
                className="zh-link"
              >
                {t("inventory.transfers.actions.viewSourceKardex", "Ver Kardex — bodega origen")}
              </Link>
              <Link
                to={`/inventory/kardex?warehouseId=${ctx.targetWarehouseId}`}
                className="zh-link"
              >
                {t("inventory.transfers.actions.viewTargetKardex", "Ver Kardex — bodega destino")}
              </Link>
              <ZHBtn variant="primary" size="sm" type="button" onClick={ctx.resetForm}>
                {t("inventory.transfers.actions.newTransfer", "Nueva transferencia")}
              </ZHBtn>
            </>
          )}
        </div>
      </div>
    </ErpPageTemplate>
  );
}
