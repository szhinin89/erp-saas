namespace ERP.Application.Common;

/// <summary>
/// Códigos públicos y estables del campo <c>code</c> del envelope de respuesta
/// (<c>ApiResponse&lt;T&gt;</c>). Formato SCREAMING_SNAKE_CASE. Fuente única de
/// verdad: <see cref="MessageCatalog"/> deriva <c>severity</c> y los mensajes
/// (<c>message.user</c> / <c>message.dev</c>) a partir de estos valores.
/// </summary>
/// <remarks>
/// Organización por dominio: los códigos transversales viven en
/// <see cref="Common"/>. Nuevos módulos del ERP (Items, Clientes, Proveedores,
/// Inventario, Ventas, Compras, Contabilidad, ...) agregan su propia clase
/// estática anidada (p. ej. <c>ApiResponseCodes.Inventory</c>) con sus
/// constantes <c>SCREAMING_SNAKE_CASE</c>. Cada código nuevo requiere una
/// entrada en <see cref="MessageCatalog"/>: la regla de arquitectura
/// <c>MessageCatalog_has_exactly_one_entry_per_ApiResponseCode</c> recorre
/// <see cref="ApiResponseCodes"/> y todas sus clases anidadas, por lo que la
/// cobertura se exige automáticamente sin tocar el test.
/// </remarks>
public static class ApiResponseCodes
{
    public static class Purchases
    {
        public const string CancellationSubsequentInventoryExit = "PURCHASE_CANCELLATION_SUBSEQUENT_INVENTORY_EXIT";

        /// <summary>Revisión obsoleta de una distribución de costos: el cliente recarga la compra.</summary>
        public const string CostDistributionStale = ERP.Domain
            .Modules
            .Purchases
            .Exceptions
            .PurchaseCostDistributionStaleException
            .ErrorCode;
    }

    /// <summary>ZH-LABEL-ENGINE-01 L3-C.2 — generación operativa de etiquetas.</summary>
    public static class Labels
    {
        /// <summary>La información material cambió desde prepare: el cliente prepara nuevamente.</summary>
        public const string PreparationStale = "LABEL_PREPARATION_STALE";
    }

    /// <summary>Códigos transversales (éxito genérico, errores HTTP comunes, infraestructura).</summary>
    public static class Common
    {
        public const string Ok = "OK";
        public const string Created = "CREATED";
        public const string ValidationError = "VALIDATION_ERROR";
        public const string NotFound = "NOT_FOUND";
        public const string Conflict = "CONFLICT";
        public const string UniqueViolation = "UNIQUE_VIOLATION";
        public const string Forbidden = "FORBIDDEN";
        public const string Unauthorized = "UNAUTHORIZED";
        public const string DomainRuleViolation = "DOMAIN_RULE_VIOLATION";
        public const string ConcurrencyConflict = "CONCURRENCY_CONFLICT";
        public const string DatabaseUnavailable = "DATABASE_UNAVAILABLE";
        public const string InvalidDateTimeKind = "INVALID_DATETIME_KIND";
        public const string SriCommunicationError = "SRI_COMMUNICATION_ERROR";
        public const string CompanyScopeForbidden = "COMPANY_SCOPE_FORBIDDEN";
        public const string BranchScopeForbidden = "BRANCH_SCOPE_FORBIDDEN";
        public const string CompanyRucAlreadyExists = "COMPANY_RUC_ALREADY_EXISTS";
        public const string BadRequest = "BAD_REQUEST";
        public const string InternalError = "INTERNAL_ERROR";
        public const string RateLimited = "RATE_LIMITED";
    }

    /// <summary>
    /// SEC-A01 — Redis de los límites de login configurado pero no disponible: el login se rechaza
    /// (fail-closed) sin verificar la contraseña.
    /// </summary>
    public static class Auth
    {
        public const string LoginThrottleUnavailable = "LOGIN_THROTTLE_UNAVAILABLE";
    }

    /// <summary>
    /// ZH-PLATFORM-F2 — frontera de integración: credenciales técnicas rechazadas (siempre el mismo
    /// código, sin revelar la causa) y transporte sin HTTPS rechazado antes de leer credenciales.
    /// </summary>
    public static class Integration
    {
        public const string InvalidClient = "INTEGRATION_INVALID_CLIENT";
        public const string HttpsRequired = "INTEGRATION_HTTPS_REQUIRED";

        /// <summary>
        /// ZH-PLATFORM-F5-A — el contexto facturador configurado no coincide con la persistencia (tenant,
        /// empresa, sucursal, caja o punto de emisión inexistentes o no asociados). Error de configuración
        /// del despliegue, distinto de la indisponibilidad operativa; respuesta uniforme sin detalle.
        /// </summary>
        public const string FinanceContextInvalid = "INTEGRATION_FINANCE_CONTEXT_INVALID";

        /// <summary>
        /// ZH-PLATFORM-F5-B1 — contexto coherente pero no operable ahora (identidad operativa, membresía,
        /// sucursal, caja o estados inactivos), operación fuera de la lista cerrada o sin permiso de la
        /// identidad operativa. La ejecución falla cerrada sin efectos.
        /// </summary>
        public const string FinanceExecutionRejected = "INTEGRATION_FINANCE_EXECUTION_REJECTED";

        /// <summary>ZH-PLATFORM-F5-B2 — solicitud de facturación inválida para la empresa facturadora (motivo cerrado).</summary>
        public const string FinanceInvoiceInvalid = "INTEGRATION_FINANCE_INVOICE_INVALID";

        /// <summary>ZH-PLATFORM-F5-B2 — misma obligación con contenido distinto: nunca se emite otra factura.</summary>
        public const string FinanceInvoiceConflict = "INTEGRATION_FINANCE_INVOICE_CONFLICT";

        /// <summary>ZH-PLATFORM-F5-B2 — la obligación se está procesando en otra solicitud (reintentable).</summary>
        public const string FinanceInvoiceInProgress = "INTEGRATION_FINANCE_INVOICE_IN_PROGRESS";

        /// <summary>ZH-PLATFORM-F5-B2 — la obligación pertenece a otra empresa emisora: nunca se redirige.</summary>
        public const string FinanceInvoiceIssuerMismatch = "INTEGRATION_FINANCE_INVOICE_ISSUER_MISMATCH";

        /// <summary>ZH-PLATFORM-F5-B2 — el motor de Ventas rechazó el borrador o la autorización (sin efectos fiscales nuevos).</summary>
        public const string FinanceInvoiceRejected = "INTEGRATION_FINANCE_INVOICE_REJECTED";

        /// <summary>ZH-PLATFORM-F5-C — solicitud de cobro inválida para la empresa facturadora (motivo cerrado, sin efectos).</summary>
        public const string FinanceCollectionInvalid = "INTEGRATION_FINANCE_COLLECTION_INVALID";

        /// <summary>ZH-PLATFORM-F5-C — misma operación de cobro con contenido distinto: nunca se registra otro cobro.</summary>
        public const string FinanceCollectionConflict = "INTEGRATION_FINANCE_COLLECTION_CONFLICT";

        /// <summary>ZH-PLATFORM-F5-C — la operación de cobro pertenece a otra empresa emisora: nunca se redirige.</summary>
        public const string FinanceCollectionIssuerMismatch = "INTEGRATION_FINANCE_COLLECTION_ISSUER_MISMATCH";

        /// <summary>ZH-PLATFORM-F5-C — el motor de Finanzas rechazó el cobro (sin cobro, asiento ni cambio de cartera).</summary>
        public const string FinanceCollectionRejected = "INTEGRATION_FINANCE_COLLECTION_REJECTED";
    }

    /// <summary>
    /// ZH-PLATFORM-F4-B — aprovisionamiento automatizado de clientes ManagedSaaS e invitación del
    /// administrador inicial.
    /// </summary>
    public static class Provisioning
    {
        /// <summary>Instalación Standalone: no admite aprovisionamiento automatizado.</summary>
        public const string NotApplicable = "PROVISIONING_NOT_APPLICABLE";

        /// <summary>Solicitud inválida (motivo cerrado en <c>data.errors</c>).</summary>
        public const string Invalid = "PROVISIONING_INVALID";

        /// <summary>Misma clave idempotente con un contenido distinto.</summary>
        public const string IdempotencyConflict = "PROVISIONING_IDEMPOTENCY_CONFLICT";

        /// <summary>Recurso solicitado ya existente (slug, identidad del administrador): nunca se adopta.</summary>
        public const string ResourceConflict = "PROVISIONING_RESOURCE_CONFLICT";

        /// <summary>Operación no admitida en la etapa confirmada (incompleta o ya superada).</summary>
        public const string StageConflict = "PROVISIONING_STAGE_CONFLICT";

        /// <summary>La activación no superó sus comprobaciones (motivo cerrado en <c>data.errors</c>).</summary>
        public const string ActivationRejected = "PROVISIONING_ACTIVATION_REJECTED";

        /// <summary>Invitación inexistente, vencida, revocada o ya utilizada (respuesta uniforme).</summary>
        public const string InvitationInvalid = "PROVISIONING_INVITATION_INVALID";
    }

    /// <summary>
    /// ZH-PLATFORM-F3 — publicación de la proyección de derechos comerciales (Platform → ERP).
    /// </summary>
    public static class Entitlements
    {
        /// <summary>Proyección inválida (motivo cerrado en <c>data.errors</c>).</summary>
        public const string Invalid = "ENTITLEMENT_INVALID";

        /// <summary>Versión menor que la vigente.</summary>
        public const string VersionStale = "ENTITLEMENT_VERSION_STALE";

        /// <summary>Misma versión que la vigente con contenido distinto.</summary>
        public const string VersionConflict = "ENTITLEMENT_VERSION_CONFLICT";

        /// <summary>Instalación Standalone: no admite proyecciones comerciales.</summary>
        public const string NotApplicable = "ENTITLEMENTS_NOT_APPLICABLE";
    }

    /// <summary>
    /// ZH-PLATFORM-F3 — techo comercial del tenant (ManagedSaaS). Distintos de la denegación RBAC para
    /// que el cliente explique la causa; nunca sustituyen el permiso operativo.
    /// </summary>
    public static class Commercial
    {
        /// <summary>La capacidad no está contratada (ni lo estuvo).</summary>
        public const string CapabilityUnavailable = "COMMERCIAL_CAPABILITY_UNAVAILABLE";

        /// <summary>Capacidad limitada (retirada, restricción o suspensión): solo consulta, continuidad y correcciones.</summary>
        public const string AccessRestricted = "COMMERCIAL_ACCESS_RESTRICTED";

        /// <summary>ZH-PLATFORM-F4-A — sin cupo disponible del recurso (empresas, usuarios, sucursales o bodegas).</summary>
        public const string LimitExceeded = ERP.Domain.CommercialEntitlements.CommercialLimitExceededException.LimitExceededCode;

        /// <summary>
        /// ZH-PLATFORM-F4-A — sin derechos comerciales que autoricen incrementar el consumo (proyección
        /// ausente, restringida, suspendida o vencida).
        /// </summary>
        public const string LimitUnavailable = ERP.Domain.CommercialEntitlements.CommercialLimitExceededException.UnavailableCode;
    }

    /// <summary>
    /// SEC-06 — invalidación de la caché de permisos efectivos (fail-closed). Estables: el cliente
    /// distingue "no se aplicó nada" de "se guardó con propagación en modo protegido".
    /// </summary>
    public static class Access
    {
        public const string PermissionsInvalidationUnavailable =
            "PERMISSIONS_INVALIDATION_UNAVAILABLE";
        public const string PermissionsInvalidationIncomplete =
            "PERMISSIONS_INVALIDATION_INCOMPLETE";
    }

    /// <summary>
    /// ADR-036 — ciclo de vida electrónico frente al documento de origen. Estables: el frontend
    /// puede distinguirlos sin interpretar el texto del mensaje.
    /// </summary>
    public static class ElectronicDocuments
    {
        /// <summary>El documento de origen ya no permite procesamiento electrónico (p.ej. retención anulada).</summary>
        public const string SourceNotProcessable = "ELECTRONIC_DOCUMENT_SOURCE_NOT_PROCESSABLE";

        /// <summary>SRI-TOGGLE-02 — la empresa tiene deshabilitada la emisión electrónica (o el pendiente requiere reanudación explícita).</summary>
        public const string EmissionDisabled = "ELECTRONIC_DOCUMENT_EMISSION_DISABLED";

        /// <summary>El comprobante salió o pudo salir al SRI y su resultado no es definitivo: el origen no puede anularse.</summary>
        public const string SourceCancellationInProcess = "ELECTRONIC_DOCUMENT_IN_PROCESS";

        /// <summary>El comprobante ya está autorizado: anular el origen requiere la anulación electrónica ante el SRI.</summary>
        public const string SourceCancellationRequiresSriAnnulment =
            "ELECTRONIC_DOCUMENT_REQUIRES_SRI_ANNULMENT";

        /// <summary>ZH-RETENTION-SRI-ANNULMENT-01 — el comprobante tiene una anulación en trámite ante el SRI.</summary>
        public const string AnnulmentPending = "ELECTRONIC_DOCUMENT_ANNULMENT_PENDING";

        /// <summary>R12 Fase B — el comprobante rechazado no cumple las condiciones de retransmisión corregida.</summary>
        public const string RetransmissionNotAllowed = "ELECTRONIC_DOCUMENT_RETRANSMISSION_NOT_ALLOWED";

        /// <summary>R12 Fase B — el XML regenerado no demuestra una corrección compatible con la misma clave.</summary>
        public const string RetransmissionWithoutCorrection =
            "ELECTRONIC_DOCUMENT_RETRANSMISSION_WITHOUT_CORRECTION";

        /// <summary>R12 Fase B — el historial del SRI para la clave es incierto, inconsistente o ya autorizado.</summary>
        public const string RetransmissionSriHistoryBlocked =
            "ELECTRONIC_DOCUMENT_RETRANSMISSION_SRI_HISTORY_BLOCKED";

        /// <summary>
        /// ZH-SRI-RETENTION-CATALOG-SSOT-01 (ADR-037 D7) — el catálogo global SRI no permite resolver una
        /// representación oficial única y coherente (sin versión vigente, ambigua, sin código XML o tasa
        /// distinta). Error de configuración fiscal: el XML no se genera (fail-closed).
        /// </summary>
        public const string FiscalCatalogConfigurationError =
            "SRI_FISCAL_CATALOG_CONFIGURATION_ERROR";

        /// <summary>
        /// ZH-SRI-ANEXO26-PROVIDER-RUC-01 (ADR-038 D6) — la información adicional compuesta viola una
        /// regla del SRI (nombre o valor vacío o &gt; 300, nombre duplicado o reservado, más de 15
        /// campos). El XML no se genera (fail-closed).
        /// </summary>
        public const string AdditionalInfoInvalid = "ELECTRONIC_DOCUMENT_ADDITIONAL_INFO_INVALID";

        /// <summary>
        /// ZH-SRI-ANEXO26-PROVIDER-RUC-01 (ADR-038 D7) — el RUC Proveedor (Ficha 2.34 Anexo 26) es
        /// exigible para el comprobante y la configuración global del proveedor está incompleta
        /// (deshabilitada, sin fecha de vigencia o sin RUC válido). El XML no se genera (fail-closed).
        /// </summary>
        public const string SystemProviderRucNotConfigured =
            "SRI_SYSTEM_PROVIDER_RUC_NOT_CONFIGURED";

        /// <summary>
        /// READINESS-PREVENTIVE-1B — gate fiscal preventivo (01/04/07): faltan requisitos locales del
        /// emisor para iniciar la emisión electrónica. Se devuelve antes de capturar secuencial o
        /// generar efectos comerciales; el detalle lista cada requisito como <c>[código] mensaje</c>
        /// (<c>ElectronicEmissionRequirementCodes</c>).
        /// </summary>
        public const string EmissionRequirementsMissing = "SRI_EMISSION_REQUIREMENTS_MISSING";
    }

    /// <summary>
    /// PHYSICAL-FISCAL-F1..F5 — gate fiscal preventivo de la emisión física: faltan requisitos
    /// verificables (RUC oficial, régimen, autorización de impresión vigente, rango). Se devuelve
    /// antes de capturar secuencial o generar efectos; el detalle lista cada requisito como
    /// <c>[código] mensaje</c> (<c>PhysicalEmissionRequirementCodes</c>).
    /// </summary>
    public static class PhysicalEmission
    {
        public const string RequirementsMissing = "PHYSICAL_EMISSION_REQUIREMENTS_MISSING";
    }

    /// <summary>
    /// ZH-COMMUNICATIONS-TEMPLATES-01 (ADR-039 D12/D13) — fallos de template al encolar: configuración
    /// o validación, nunca SMTP. Ocurren antes de persistir la comunicación.
    /// </summary>
    public static class Communications
    {
        /// <summary>No existe template (default ni override) para la TemplateKey.</summary>
        public const string TemplateNotFound = "COMMUNICATION_TEMPLATE_NOT_FOUND";

        /// <summary>El template (p. ej. un override de empresa) no cumple el contrato: no se usa ni se reemplaza en silencio.</summary>
        public const string TemplateInvalid = "COMMUNICATION_TEMPLATE_INVALID";

        /// <summary>Las variables no cumplen el contrato del template (faltante, no declarada o resultado fuera de límites).</summary>
        public const string TemplateRenderFailed = "COMMUNICATION_TEMPLATE_RENDER_FAILED";

        /// <summary>ZH-EDOC-COMMUNICATIONS-01 — el destinatario no tiene correo válido: evidencia Failed/Permanent, no se envía.</summary>
        public const string RecipientMissing = "COMMUNICATION_RECIPIENT_MISSING";

        /// <summary>Ningún contributor soporta el par módulo origen / tipo de documento.</summary>
        public const string SourceNotSupported = "COMMUNICATION_SOURCE_NOT_SUPPORTED";

        /// <summary>El documento de origen no existe (o no es visible) en su módulo dueño.</summary>
        public const string SourceNotFound = "COMMUNICATION_SOURCE_NOT_FOUND";

        /// <summary>El documento de origen existe pero su estado de negocio no admite la comunicación (p. ej. factura no autorizada).</summary>
        public const string SourceNotEligible = "COMMUNICATION_SOURCE_NOT_ELIGIBLE";

        /// <summary>Un adjunto por referencia no pudo resolverse en su módulo dueño al enviar.</summary>
        public const string AttachmentUnavailable = "COMMUNICATION_ATTACHMENT_UNAVAILABLE";
    }

    /// <summary>
    /// ZH-B-MSG (API-DOC F-10): rechazos de negocio de Contabilidad (asientos manuales, reverso, cierre
    /// anual) que viajan como <c>Result.ValidationFailure(msg, code)</c>. Los valores son el contrato
    /// público histórico del campo <c>code</c>; solo se catalogan (categoría Validation → 422).
    /// </summary>
    public static class Accounting
    {
        /// <summary>No existe período abierto para la fecha contable (o el período está cerrado/bloqueado).</summary>
        public const string PeriodNotOpen = "PERIOD_NOT_OPEN";

        /// <summary>La fecha contable de un asiento manual es futura según la fecha de la empresa.</summary>
        public const string ManualFutureDate = "MANUAL_FUTURE_DATE";

        /// <summary>Contabilidad no está habilitada en la fecha contable.</summary>
        public const string NotEnabled = "ACCOUNTING_NOT_ENABLED";

        /// <summary>
        /// La publicación manual falló por una excepción técnica inesperada (no una regla de negocio): categoría
        /// InternalError (500); el intento queda registrado con este código y se reproduce en los reintentos.
        /// </summary>
        public const string ManualPostInternal = "MANUAL_POST_INTERNAL";

        /// <summary>El asiento de apertura de la Carga Inicial no se reversa por el flujo genérico.</summary>
        public const string OpeningReversalRequiresCorrectionFlow = "OPENING_REVERSAL_REQUIRES_CORRECTION_FLOW";

        public const string FiscalYearPeriodsIncomplete = "FISCAL_YEAR_PERIODS_INCOMPLETE";
        public const string FiscalYearLastPeriodNotOpen = "FISCAL_YEAR_LAST_PERIOD_NOT_OPEN";
        public const string FiscalYearPreviousPeriodsOpen = "FISCAL_YEAR_PREVIOUS_PERIODS_OPEN";
        public const string FiscalYearNotEnded = "FISCAL_YEAR_NOT_ENDED";
        public const string FiscalYearAccountingIncomplete = "FISCAL_YEAR_ACCOUNTING_INCOMPLETE";
        public const string FiscalYearDraftEntries = "FISCAL_YEAR_DRAFT_ENTRIES";
        public const string YearEndResultAccountInvalid = "YEAR_END_RESULT_ACCOUNT_INVALID";
        public const string YearEndClosingDraftExists = "YEAR_END_CLOSING_DRAFT_EXISTS";
        public const string YearEndClosingAlreadyPosted = "YEAR_END_CLOSING_ALREADY_POSTED";
        public const string YearEndClosingNothingToClose = "YEAR_END_CLOSING_NOTHING_TO_CLOSE";
        public const string YearEndClosingOutdated = "YEAR_END_CLOSING_OUTDATED";
        public const string YearEndClosingNotEditable = "YEAR_END_CLOSING_NOT_EDITABLE";
        public const string YearEndClosingReversalDate = "YEAR_END_CLOSING_REVERSAL_DATE";
    }

    /// <summary>
    /// ZH-B-MSG (API-DOC F-33): rechazos de negocio de la Carga Inicial (cierre, contabilización y
    /// reverso del asiento de apertura, preflight por lote) que viajan como
    /// <c>Result.ValidationFailure(msg, code)</c>. Valores = contrato público histórico.
    /// </summary>
    public static class InitialLoad
    {
        public const string Closed = "INITIAL_LOAD_CLOSED";
        public const string CloseBlocked = "INITIAL_LOAD_CLOSE_BLOCKED";
        public const string OpeningSourceChanged = "OPENING_SOURCE_CHANGED";
        public const string OpeningDateMissing = "OPENING_DATE_MISSING";
        public const string OpeningDateMismatch = "OPENING_DATE_MISMATCH";
        public const string OpeningAccountingNotApplicable = "OPENING_ACCOUNTING_NOT_APPLICABLE";
        public const string OpeningAsiRuleHasFixedLines = "OPENING_ASI_RULE_HAS_FIXED_LINES";
        public const string OpeningControlRuleMissing = "OPENING_CONTROL_RULE_MISSING";
        public const string OpeningBridgeAmbiguous = "OPENING_BRIDGE_AMBIGUOUS";
        public const string OpeningControlAccountBlocked = "OPENING_CONTROL_ACCOUNT_BLOCKED";
        public const string OpeningBridgeNotCleared = "OPENING_BRIDGE_NOT_CLEARED";
        public const string OpeningAsiNotCurrent = "OPENING_ASI_NOT_CURRENT";
        public const string OpeningAsiNotPosted = "OPENING_ASI_NOT_POSTED";
        public const string OpeningAsiJournalMismatch = "OPENING_ASI_JOURNAL_MISMATCH";

        // Preflight de contabilización por lote (IL-7B).
        public const string BatchNotAccountable = "BATCH_NOT_ACCOUNTABLE";
        public const string BatchNotCompleted = "BATCH_NOT_COMPLETED";
        public const string AlreadyPosted = "ALREADY_POSTED";
        public const string SourceEmpty = "SOURCE_EMPTY";
        public const string SourceCostMissing = "SOURCE_COST_MISSING";
        public const string AmountNotPositive = "AMOUNT_NOT_POSITIVE";
    }

    /// <summary>ZH-RETENTION-SRI-ANNULMENT-01 — anulación ante el SRI de retenciones autorizadas.</summary>
    public static class Retentions
    {
        /// <summary>Éxito: se registró la solicitud de anulación ante el SRI; el documento origen sigue confirmado.</summary>
        public const string AnnulmentRequested = "RETENTION_ANNULMENT_REQUESTED";

        /// <summary>Éxito: el SRI confirmó ANULADO y el documento origen quedó anulado.</summary>
        public const string AnnulmentFinalized = "RETENTION_ANNULMENT_FINALIZED";

        /// <summary>Éxito parcial: ANULADO registrado, pero la anulación del origen quedó pendiente de reintento.</summary>
        public const string AnnulmentFinalizationPending =
            "RETENTION_ANNULMENT_FINALIZATION_PENDING";

        // ZH-RETENTION-SRI-ANNULMENT-01B — resultado de la verificación en ConsultaComprobante (200: la
        // consulta se ejecutó; el estado fiscal lo informa el SRI, nunca el usuario).

        /// <summary>El SRI informa AUTORIZADO: el comprobante sigue vigente; nada cambia.</summary>
        public const string SriStillAuthorized = "RETENTION_ANNULMENT_SRI_STILL_AUTHORIZED";

        /// <summary>El SRI informa PENDIENTE DE ANULAR: se vuelve a consultar más tarde.</summary>
        public const string SriAnnulmentPending = "RETENTION_ANNULMENT_SRI_PENDING";

        /// <summary>El SRI informa NO AUTORIZADO: sin acción automática (ADR-036 §24, Decision Required).</summary>
        public const string SriNotAuthorized = "RETENTION_ANNULMENT_SRI_NOT_AUTHORIZED";

        /// <summary>La consulta no produjo un estado fiscal (rechazada/99, timeout, red, respuesta no reconocida).</summary>
        public const string SriVerificationFailed = "RETENTION_ANNULMENT_SRI_VERIFICATION_FAILED";

        /// <summary>La CxP del origen está retenida por una anulación en trámite (pagos/créditos/ajustes bloqueados).</summary>
        public const string AnnulmentPending = ERP.Domain
            .Modules
            .Payables
            .Exceptions
            .RetentionAnnulmentPendingException
            .ErrorCode;
    }

    /// <summary>EMP-E3 (ADR-050 §12) — protección de BusinessPartner frente a fichas laborales activas.</summary>
    public static class MasterData
    {
        /// <summary>El BP tiene una ficha de empleado activa en alguna empresa del tenant: no se desactiva ni pierde el rol Employee.</summary>
        public const string BpHasActiveEmployment = "BP_HAS_ACTIVE_EMPLOYMENT";
    }

    /// <summary>EMP-E4 (EMPLOYEES-V1-CONTRACT-SPEC-01 §10) — ficha de empleado y catálogos laborales.</summary>
    public static class Employees
    {
        public const string NotFound = "EMPLOYEE_NOT_FOUND";
        public const string AlreadyExists = "EMPLOYEE_ALREADY_EXISTS";
        public const string BpInactive = "EMPLOYEE_BP_INACTIVE";
        public const string BpRoleMissing = "EMPLOYEE_BP_ROLE_MISSING";
        public const string IdentificationNotAllowed = "EMPLOYEE_IDENTIFICATION_NOT_ALLOWED";
        public const string PeriodOverlap = "EMPLOYEE_PERIOD_OVERLAP";
        public const string InvalidDate = "EMPLOYEE_INVALID_DATE";
        public const string CatalogInactive = "EMPLOYEE_CATALOG_INACTIVE";
        public const string CatalogDuplicate = "EMPLOYEE_CATALOG_DUPLICATE";

        // EMP-E5 — ciclo laboral y asignaciones a sucursales.
        public const string AlreadyTerminated = "EMPLOYEE_ALREADY_TERMINATED";
        public const string AlreadyActive = "EMPLOYEE_ALREADY_ACTIVE";
        public const string TerminationBlockedByFutureAssignments = "EMPLOYEE_TERMINATION_BLOCKED_BY_FUTURE_ASSIGNMENTS";
        public const string AssignmentOverlap = "EMPLOYEE_ASSIGNMENT_OVERLAP";
        public const string AssignmentOutsidePeriod = "EMPLOYEE_ASSIGNMENT_OUTSIDE_PERIOD";
        public const string BranchInvalid = "EMPLOYEE_BRANCH_INVALID";

        // EMP-E6 — vinculación de usuarios.
        public const string UserAlreadyLinked = "EMPLOYEE_USER_ALREADY_LINKED";
        public const string UserNoMembership = "EMPLOYEE_USER_NO_MEMBERSHIP";
        public const string UserNotLinked = "EMPLOYEE_USER_NOT_LINKED";

        /// <summary>Advertencia (no es error) de la baja: el usuario vinculado conserva membresía activa.</summary>
        public const string ActiveMembership = "ACTIVE_MEMBERSHIP";
    }

    /// <summary>PEDIDOS-VENTA-V1 F1 (ADR-049) — Orden de Pedido de venta.</summary>
    public static class SalesOrders
    {
        public const string InvalidState = "SALES_ORDER_INVALID_STATE";
        public const string ReasonRequired = "SALES_ORDER_REASON_REQUIRED";
        public const string HasActiveInvoice = "SALES_ORDER_HAS_ACTIVE_INVOICE";
        public const string HasInvoiceHistory = "SALES_ORDER_HAS_INVOICE_HISTORY";
        public const string AlreadyInvoiced = "SALES_ORDER_ALREADY_INVOICED";
        public const string DifferencesUnconfirmed = "SALES_ORDER_INVOICE_DIFFERENCES_UNCONFIRMED";
        public const string LinkNotActive = "SALES_ORDER_LINK_NOT_ACTIVE";
        public const string InvoiceNotDraft = "SALES_ORDER_INVOICE_NOT_DRAFT";
        public const string InvoiceReleased = "SALES_ORDER_INVOICE_RELEASED";
        public const string CommercialDataLocked = "SALES_INVOICE_COMMERCIAL_DATA_LOCKED";
    }
}
