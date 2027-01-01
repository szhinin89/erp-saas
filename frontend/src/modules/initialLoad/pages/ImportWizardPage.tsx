import { useNavigate } from "react-router-dom";
import { ItemCodeConflicts } from "../../../components/items/ItemCodeConflicts";
import { ErpPageTemplate } from "../../../templates/ErpPageTemplate";
import { ZHBtn } from "../../../components/zh/ZHForm";
import { ZHCard } from "../../../components/zh/ZHCard";
import { ZhFileUpload } from "../../../components/zh/ZhFileUpload";
import { ZHDataTable, type ZHDataTableColumn } from "../../../components/zh/ZHDataTable";
import { ZHPageNotice } from "../../../components/zh/ZHPageNotice";
import { ZHModal } from "../../../components/zh/ZHModal";
import { Badge } from "../../../components/PageShell";
import { importSuccessMessage } from "./importResultMessage";
import { useImportWizard } from "./useImportWizard";
import type { ImportBatchRowPreviewDto, ImportType } from "../types/importBatch.types";
import "./initial-load.css";
import { ZhCheckbox } from "../../../components/zh/inputs";
import { HELP_KEYS } from "../../../help";

const SEVERITY_FILTERS: { key: "all" | "errors" | "warnings"; label: string }[] = [
  { key: "all", label: "Todas" },
  { key: "errors", label: "Con error" },
  { key: "warnings", label: "Importables con advertencia" },
];

function buildColumns(
  primaryColumnKey: string,
  primaryColumnLabel: string,
  secondaryColumnKey: string,
  secondaryColumnLabel: string,
): ZHDataTableColumn<ImportBatchRowPreviewDto>[] {
  return [
    { key: "row", header: "Fila", render: (r) => r.rowNumber },
    {
      key: "primary",
      header: primaryColumnLabel,
      render: (r) => r.rawData[primaryColumnKey] ?? "—",
    },
    {
      key: "secondary",
      header: secondaryColumnLabel,
      render: (r) => r.rawData[secondaryColumnKey] ?? "—",
    },
    {
      key: "status",
      header: "Estado",
      render: (r) =>
        r.isImported ? (
          <Badge label="Importado" variant="success" />
        ) : r.hasBlockingIssue ? (
          <Badge label="Error" variant="error" />
        ) : (
          <Badge label="Válido" variant="neutral" />
        ),
    },
    {
      key: "issues",
      header: "Detalle",
      render: (r) => (r.issues.length === 0 ? "—" : r.issues.map((i) => i.message).join(" · ")),
    },
  ];
}

interface ImportWizardPageProps {
  importType: ImportType;
  templateFileName: string;
  title: string;
  helpText: string;
  requiredFieldsHint: string;
  resultRoute: string;
  resultRouteLabel: string;
  resultEntityLabelPlural: string;
  /** Singular para el mensaje final cuando se importa exactamente 1 fila (p. ej. "proveedor"). */
  resultEntityLabelSingular?: string;
  /** Columna cruda de "identificación"/código a mostrar en el preview — clave exacta de la plantilla. Default: Clientes/Proveedores. */
  primaryColumnKey?: string;
  primaryColumnLabel?: string;
  /** Columna cruda de "nombre" a mostrar en el preview — clave exacta de la plantilla. Default: Clientes/Proveedores. */
  secondaryColumnKey?: string;
  secondaryColumnLabel?: string;
  /** Solo Catálogo de Productos: permite crear Categoría/Marca automáticamente si no existen. */
  showAutoCreateCatalogOption?: boolean;
  /** Si viene, el lote se puede validar y revisar pero no confirmar todavía (p. ej. CxP Inicial IL-6A). */
  confirmUnavailableReason?: string;
}

/**
 * Wizard genérico de Carga Inicial — upload → validar → preview → confirmar → resultado
 * (INITIAL-LOAD-ARCH-01, extraído a componente reusable en INITIAL-LOAD-SUPPLIERS-01, columnas de
 * preview parametrizadas en INITIAL-LOAD-ITEMS-01 porque Ítems no tiene identificación/razón
 * social). El único contenido específico de cada import type son los textos, la ruta de
 * resultado y qué dos columnas crudas mostrar en el preview.
 */
export function ImportWizardPage({
  importType,
  templateFileName,
  title,
  helpText,
  requiredFieldsHint,
  resultRoute,
  resultRouteLabel,
  resultEntityLabelPlural,
  resultEntityLabelSingular,
  primaryColumnKey = "Número Identificación",
  primaryColumnLabel = "Identificación",
  secondaryColumnKey = "Razón Social",
  secondaryColumnLabel = "Razón Social",
  confirmUnavailableReason,
  showAutoCreateCatalogOption = false,
}: ImportWizardPageProps) {
  const columns = buildColumns(
    primaryColumnKey,
    primaryColumnLabel,
    secondaryColumnKey,
    secondaryColumnLabel,
  );
  const navigate = useNavigate();
  const {
    batch,
    step,
    uploadProgress,
    error,
    preview,
    previewPage,
    previewLoading,
    severityFilter,
    confirmModalOpen,
    confirmResult,
    autoCreateCatalogValues,
    setAutoCreateCatalogValues,
    downloadTemplate,
    handleFileSelected,
    loadPreview,
    changeSeverityFilter,
    setConfirmModalOpen,
    confirmBatch,
    reset,
  } = useImportWizard(importType, templateFileName);
  // Todo-o-nada: una fila con error bloquea la confirmación del lote (Items IL-1, Clientes IL-2A, Proveedores IL-3A, Inventario Inicial IL-4A).
  const requiresAllValid =
    importType === "Items" ||
    importType === "Customers" ||
    importType === "Suppliers" ||
    importType === "InitialStock" ||
    importType === "InitialReceivables" ||
    importType === "InitialPayables";
  // Solo en revisión: tras confirmar, los códigos del preview ya pertenecen a los productos importados.
  const reviewsItemCodes =
    importType === "Items" &&
    step === "validated" &&
    batch?.status === "Validated" &&
    !confirmResult;
  const previewRows = preview?.items ?? [];
  const previewIssues = previewRows.flatMap((row) => row.issues);
  // Un mismo valor repetido en varias filas se crea una sola vez: contar valores distintos, no filas.
  const distinctIssueMessages = (code: string) =>
    new Set(previewIssues.filter((issue) => issue.code === code).map((issue) => issue.message)).size;
  const categoryCreationWarnings = distinctIssueMessages("CATEGORY_WILL_BE_CREATED");
  const brandCreationWarnings = distinctIssueMessages("BRAND_WILL_BE_CREATED");
  const hasCatalogCreationWarnings =
    batch?.autoCreateCatalogValues === true &&
    (categoryCreationWarnings > 0 || brandCreationWarnings > 0);
  const catalogCreationWarningCount = categoryCreationWarnings + brandCreationWarnings;
  const catalogCreationDetail = [
    categoryCreationWarnings > 0
      ? `${categoryCreationWarnings} ${
          categoryCreationWarnings === 1 ? "categoría" : "categorías"
        }`
      : null,
    brandCreationWarnings > 0
      ? `${brandCreationWarnings} ${brandCreationWarnings === 1 ? "marca" : "marcas"}`
      : null,
  ]
    .filter(Boolean)
    .join(" y ");
  const catalogCreationNoticeDetail =
    catalogCreationWarningCount === 1
      ? `El preview muestra ${catalogCreationDetail} pendiente de creación. Se creará automáticamente porque AutoCreateCatalogValues está activo.`
      : `El preview muestra ${catalogCreationDetail} pendientes de creación. Se crearán automáticamente porque AutoCreateCatalogValues está activo.`;

  return (
    <ErpPageTemplate
      helpKey={HELP_KEYS.INITIAL_LOAD_IMPORT_WIZARD}
      kicker="Configuración / Implementación"
      title={title}
      subtitle="Subir, validar, revisar y confirmar desde una plantilla Excel."
      action={
        <ZHBtn variant="ghost" onClick={() => navigate("/initial-load")}>
          Volver
        </ZHBtn>
      }
    >
      {reviewsItemCodes && <ItemCodeConflicts codes={previewRows.flatMap(r => r.itemCodes ?? [])}
        refreshKey={error ?? ""} />}
      {error && (step === "done" ? (
        <ZHPageNotice variant="warning" message={error} />
      ) : (
        <ZHPageNotice
          variant="error"
          message="No se pudo completar la operación."
          detail={error}
        />
      ))}

      {step === "done" && confirmResult ? (
        <ZHCard title="Importación confirmada">
          <ZHPageNotice
            variant={confirmResult.failedRows > 0 ? "warning" : "success"}
            message={
              confirmResult.failedRows > 0
                ? `Se importaron ${confirmResult.importedRows} ${resultEntityLabelPlural}. ${confirmResult.failedRows} fila(s) quedaron con error.`
                : importSuccessMessage(
                    confirmResult.importedRows,
                    resultEntityLabelPlural,
                    resultEntityLabelSingular,
                  )
            }
          />
          <div className="zh-form-actions-row">
            <ZHBtn onClick={() => navigate(resultRoute)}>{resultRouteLabel}</ZHBtn>
            <ZHBtn variant="ghost" onClick={reset}>
              Nueva importación
            </ZHBtn>
          </div>
        </ZHCard>
      ) : (
        <>
          <ZHCard title="1. Plantilla y archivo">
            <p>
              {helpText} {requiredFieldsHint}
            </p>
            <div className="zh-form-actions-row">
              <ZHBtn variant="secondary" onClick={downloadTemplate}>
                Descargar plantilla
              </ZHBtn>
            </div>
            {showAutoCreateCatalogOption && (
              <label className="il-autocreate-option">
                <ZhCheckbox
                  checked={autoCreateCatalogValues}
                  disabled={step !== "idle"}
                  onChange={(e) => setAutoCreateCatalogValues(e.target.checked)}
                />{" "}
                Crear categorías/marcas nuevas si no existen en el catálogo
              </label>
            )}
            <ZhFileUpload
              accept=".xlsx"
              onFileSelected={handleFileSelected}
              disabled={step !== "idle"}
              uploading={step === "uploading" || step === "validating"}
              progress={uploadProgress}
              selectLabel="Seleccionar archivo Excel"
              dropLabel="O arrastra el archivo aquí"
              uploadingLabel={
                step === "uploading" ? "Subiendo archivo…" : "Validando filas…"
              }
              noFileLabel="Ningún archivo subido todavía."
            />
          </ZHCard>

          {batch && (batch.status === "Validated" || batch.status === "PartiallyCompleted") && (
            <ZHCard title="2. Resultado de la validación">
              <div className="zh-form-actions-row">
                <Badge label={`${batch.validRows} válidas`} variant="success" />
                <Badge label={`${batch.issueRows} con error`} variant="error" />
                <Badge label={`${batch.warningRows} con advertencia`} variant="warning" />
                <Badge label={`${batch.totalRows} total`} variant="neutral" />
              </div>
            </ZHCard>
          )}

          {batch && step === "validated" && (
            <ZHCard title="3. Vista previa">
              <div className="zh-form-actions-row">
                {SEVERITY_FILTERS.map((f) => (
                  <ZHBtn
                    key={f.key}
                    size="sm"
                    variant={severityFilter === f.key ? "primary" : "ghost"}
                    onClick={() => changeSeverityFilter(f.key)}
                  >
                    {f.label}
                  </ZHBtn>
                ))}
              </div>
              <ZHDataTable
                columns={columns}
                rows={previewRows}
                rowKey={(r) => r.id}
                loading={previewLoading}
                showRowNumber
                rowNumberOffset={(previewPage - 1) * 25}
                emptyMessage="No hay filas para este filtro."
                page={previewPage}
                pageSize={25}
                total={preview?.totalCount}
                onPageChange={(page) => loadPreview(page, severityFilter)}
              />
              {confirmUnavailableReason && (
                <ZHPageNotice variant="info" message={confirmUnavailableReason} />
              )}
              <div className="zh-form-actions-row">
                <ZHBtn
                  disabled={
                    Boolean(confirmUnavailableReason) ||
                    batch.validRows === 0 ||
                    (requiresAllValid && batch.issueRows > 0)
                  }
                  onClick={() => setConfirmModalOpen(true)}
                >
                  Confirmar importación
                </ZHBtn>
              </div>
            </ZHCard>
          )}

          {step === "confirming" && (
            <ZHPageNotice variant="info" message="Confirmando importación…" />
          )}
        </>
      )}

      <ZHModal
        open={confirmModalOpen}
        onClose={() => setConfirmModalOpen(false)}
        title="Confirmar importación"
        subtitle={
          batch
            ? requiresAllValid
              ? `Se importará el lote completo de ${batch.totalRows} ${resultEntityLabelPlural}. Todas las filas deben ser válidas.`
              : `Se importarán ${batch.validRows} ${resultEntityLabelPlural} válidos. ${batch.issueRows} fila(s) con error serán omitidas.`
            : undefined
        }
        footer={
          <>
            <ZHBtn variant="ghost" onClick={() => setConfirmModalOpen(false)}>
              Cancelar
            </ZHBtn>
            <ZHBtn onClick={confirmBatch}>Confirmar</ZHBtn>
          </>
        }
      >
        <div className="il-confirm-summary">
          <p className="zh-form-help il-confirm-summary__intro">
            {importType === "Items"
              ? "Esta acción importa el lote completo. Si una fila falla, no se guardará ningún producto, categoría o marca de esta importación."
              : importType === "Customers"
                ? "Esta acción importa el lote completo. Si una fila falla, no se guardará ningún cliente, rol, contacto ni condición de pago de esta importación."
                : importType === "Suppliers"
                  ? "Esta acción importa el lote completo. Si una fila falla, no se guardará ningún proveedor, rol, contacto ni condición de pago de esta importación."
                  : importType === "InitialStock"
                    ? "Esta acción registra el saldo inicial al corte: un documento de apertura por bodega. Si una fila falla, no se registra ningún saldo ni movimiento de esta importación."
                    : importType === "InitialReceivables"
                      ? "Esta acción registra los saldos pendientes de cobro al corte: una cuenta por cobrar por documento, sin facturas ni cobros históricos. Si una fila falla, no se registra ningún saldo de esta importación."
                      : importType === "InitialPayables"
                        ? "Esta acción registra los saldos netos pendientes de pago al corte: una cuenta por pagar por documento, sin compras, gastos, pagos ni retenciones históricas. Si una fila falla, no se registra ningún saldo de esta importación."
                        : "Esta acción crea los registros válidos en el sistema. No se puede deshacer."}
          </p>
          {batch && (
            <>
              <div className="zh-form-actions-row">
                <Badge label={`${batch.validRows} filas válidas`} variant="success" />
                <Badge
                  label={`${batch.warningRows} con advertencias`}
                  variant={batch.warningRows > 0 ? "warning" : "neutral"}
                />
                <Badge
                  label={`${batch.issueRows} con errores`}
                  variant={batch.issueRows > 0 ? "error" : "neutral"}
                />
              </div>
              {hasCatalogCreationWarnings && (
                <ZHPageNotice
                  variant="warning"
                  message="Se crearán valores de catálogo al confirmar."
                  detail={catalogCreationNoticeDetail}
                />
              )}
            </>
          )}
        </div>
      </ZHModal>
    </ErpPageTemplate>
  );
}
