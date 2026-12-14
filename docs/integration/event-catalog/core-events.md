# Core Events — ERP SaaS ZH Technologies

Inventario descriptivo de definiciones existentes en código en
`backend/src/ERP.Domain/Modules/*/Events/`, limitado a los once módulos enumerados
abajo. La clasificación «existente en código» acredita la definición del tipo;
no acredita emisión efectiva, persistencia en Outbox ni consumidores activos.
No se infieren payloads, versiones ni garantías transaccionales de su inclusión.

Normativa de eventos y Outbox: [events.md](../events.md).
Entity Audit FROZEN y diseño futuro de Process Audit:
[audit-infrastructure.md](../../security/audit-infrastructure.md).
Propuestas y clasificaciones anteriores: [catálogo histórico](../../archive/event-catalog/core-events-historical.md),
sin autoridad normativa ni autorización de ejecución.

**Definiciones concretas de eventos catalogadas: 81.** La base abstracta y los
tipos auxiliares se identifican aparte y no se cuentan como eventos concretos.

## ElectronicDocuments

Clasificación: **existentes en código**.

| Nombre exacto | Módulo | Archivo fuente |
|---------------|--------|----------------|
| `ElectronicDocumentAnnulmentPendingEvent` | ElectronicDocuments | [ElectronicDocumentAnnulmentPendingEvent.cs](../../../backend/src/ERP.Domain/Modules/ElectronicDocuments/Events/ElectronicDocumentAnnulmentPendingEvent.cs) |
| `ElectronicDocumentAnnulmentRevertedEvent` | ElectronicDocuments | [ElectronicDocumentAnnulmentRevertedEvent.cs](../../../backend/src/ERP.Domain/Modules/ElectronicDocuments/Events/ElectronicDocumentAnnulmentRevertedEvent.cs) |
| `ElectronicDocumentAuthorizedEvent` | ElectronicDocuments | [ElectronicDocumentAuthorizedEvent.cs](../../../backend/src/ERP.Domain/Modules/ElectronicDocuments/Events/ElectronicDocumentAuthorizedEvent.cs) |
| `ElectronicDocumentCancelledEvent` | ElectronicDocuments | [ElectronicDocumentCancelledEvent.cs](../../../backend/src/ERP.Domain/Modules/ElectronicDocuments/Events/ElectronicDocumentCancelledEvent.cs) |
| `ElectronicDocumentCreatedEvent` | ElectronicDocuments | [ElectronicDocumentCreatedEvent.cs](../../../backend/src/ERP.Domain/Modules/ElectronicDocuments/Events/ElectronicDocumentCreatedEvent.cs) |
| `ElectronicDocumentDeadLetterEvent` | ElectronicDocuments | [ElectronicDocumentDeadLetterEvent.cs](../../../backend/src/ERP.Domain/Modules/ElectronicDocuments/Events/ElectronicDocumentDeadLetterEvent.cs) |
| `ElectronicDocumentDiscardedEvent` | ElectronicDocuments | [ElectronicDocumentDiscardedEvent.cs](../../../backend/src/ERP.Domain/Modules/ElectronicDocuments/Events/ElectronicDocumentDiscardedEvent.cs) |
| `ElectronicDocumentDispatchingEvent` | ElectronicDocuments | [ElectronicDocumentDispatchingEvent.cs](../../../backend/src/ERP.Domain/Modules/ElectronicDocuments/Events/ElectronicDocumentDispatchingEvent.cs) |
| `ElectronicDocumentFailedEvent` | ElectronicDocuments | [ElectronicDocumentFailedEvent.cs](../../../backend/src/ERP.Domain/Modules/ElectronicDocuments/Events/ElectronicDocumentFailedEvent.cs) |
| `ElectronicDocumentReactivatedEvent` | ElectronicDocuments | [ElectronicDocumentReactivatedEvent.cs](../../../backend/src/ERP.Domain/Modules/ElectronicDocuments/Events/ElectronicDocumentReactivatedEvent.cs) |
| `ElectronicDocumentReceivedEvent` | ElectronicDocuments | [ElectronicDocumentReceivedEvent.cs](../../../backend/src/ERP.Domain/Modules/ElectronicDocuments/Events/ElectronicDocumentReceivedEvent.cs) |
| `ElectronicDocumentReconciliationRecordedEvent` | ElectronicDocuments | [ElectronicDocumentReconciliationRecordedEvent.cs](../../../backend/src/ERP.Domain/Modules/ElectronicDocuments/Events/ElectronicDocumentReconciliationRecordedEvent.cs) |
| `ElectronicDocumentRejectedEvent` | ElectronicDocuments | [ElectronicDocumentRejectedEvent.cs](../../../backend/src/ERP.Domain/Modules/ElectronicDocuments/Events/ElectronicDocumentRejectedEvent.cs) |
| `ElectronicDocumentRetransmissionClaimedEvent` | ElectronicDocuments | [ElectronicDocumentRetransmissionClaimedEvent.cs](../../../backend/src/ERP.Domain/Modules/ElectronicDocuments/Events/ElectronicDocumentRetransmissionClaimedEvent.cs) |
| `ElectronicDocumentRetryAttemptedEvent` | ElectronicDocuments | [ElectronicDocumentRetryAttemptedEvent.cs](../../../backend/src/ERP.Domain/Modules/ElectronicDocuments/Events/ElectronicDocumentRetryAttemptedEvent.cs) |
| `ElectronicDocumentSentEvent` | ElectronicDocuments | [ElectronicDocumentSentEvent.cs](../../../backend/src/ERP.Domain/Modules/ElectronicDocuments/Events/ElectronicDocumentSentEvent.cs) |
| `ElectronicDocumentSignedEvent` | ElectronicDocuments | [ElectronicDocumentSignedEvent.cs](../../../backend/src/ERP.Domain/Modules/ElectronicDocuments/Events/ElectronicDocumentSignedEvent.cs) |
| `ElectronicDocumentXmlGeneratedEvent` | ElectronicDocuments | [ElectronicDocumentXmlGeneratedEvent.cs](../../../backend/src/ERP.Domain/Modules/ElectronicDocuments/Events/ElectronicDocumentXmlGeneratedEvent.cs) |

## Employees

Clasificación: **existentes en código**.

| Nombre exacto | Módulo | Archivo fuente |
|---------------|--------|----------------|
| `EmployeeBranchAssignmentChangedEvent` | Employees | [EmployeeLifecycleEvents.cs](../../../backend/src/ERP.Domain/Modules/Employees/Events/EmployeeLifecycleEvents.cs) |
| `EmployeeCatalogChangedEvent` | Employees | [EmployeeCatalogChangedEvent.cs](../../../backend/src/ERP.Domain/Modules/Employees/Events/EmployeeCatalogChangedEvent.cs) |
| `EmployeeCreatedEvent` | Employees | [EmployeeCreatedEvent.cs](../../../backend/src/ERP.Domain/Modules/Employees/Events/EmployeeCreatedEvent.cs) |
| `EmployeeFieldChangedEvent` | Employees | [EmployeeFieldChangedEvent.cs](../../../backend/src/ERP.Domain/Modules/Employees/Events/EmployeeFieldChangedEvent.cs) |
| `EmployeeRehiredEvent` | Employees | [EmployeeLifecycleEvents.cs](../../../backend/src/ERP.Domain/Modules/Employees/Events/EmployeeLifecycleEvents.cs) |
| `EmployeeTerminatedEvent` | Employees | [EmployeeLifecycleEvents.cs](../../../backend/src/ERP.Domain/Modules/Employees/Events/EmployeeLifecycleEvents.cs) |
| `EmployeeUserLinkChangedEvent` | Employees | [EmployeeUserLinkEvents.cs](../../../backend/src/ERP.Domain/Modules/Employees/Events/EmployeeUserLinkEvents.cs) |

## Expenses

Clasificación: **existentes en código**.

| Nombre exacto | Módulo | Archivo fuente |
|---------------|--------|----------------|
| `ExpenseDocumentCancelledEvent` | Expenses | [ExpenseDocumentCancelledEvent.cs](../../../backend/src/ERP.Domain/Modules/Expenses/Events/ExpenseDocumentCancelledEvent.cs) |
| `ExpenseDocumentConfirmedEvent` | Expenses | [ExpenseDocumentConfirmedEvent.cs](../../../backend/src/ERP.Domain/Modules/Expenses/Events/ExpenseDocumentConfirmedEvent.cs) |

## Inventory

Clasificación: **existentes en código**.

| Nombre exacto | Módulo | Archivo fuente |
|---------------|--------|----------------|
| `SaleCostRecognizedEvent` | Inventory | [SaleCostRecognizedEvent.cs](../../../backend/src/ERP.Domain/Modules/Inventory/Events/SaleCostRecognizedEvent.cs) |
| `StockAdjustmentCancelledEvent` | Inventory | [StockAdjustmentEvents.cs](../../../backend/src/ERP.Domain/Modules/Inventory/Events/StockAdjustmentEvents.cs) |
| `StockAdjustmentExecutedEvent` | Inventory | [StockAdjustmentEvents.cs](../../../backend/src/ERP.Domain/Modules/Inventory/Events/StockAdjustmentEvents.cs) |

## Items

Clasificación: **existentes en código**.

| Nombre exacto | Módulo | Archivo fuente |
|---------------|--------|----------------|
| `ItemCreatedEvent` | Items | [ItemCreatedEvent.cs](../../../backend/src/ERP.Domain/Modules/Items/Events/ItemCreatedEvent.cs) |
| `ItemDisabledEvent` | Items | [ItemDisabledEvent.cs](../../../backend/src/ERP.Domain/Modules/Items/Events/ItemDisabledEvent.cs) |
| `ItemEnabledEvent` | Items | [ItemEnabledEvent.cs](../../../backend/src/ERP.Domain/Modules/Items/Events/ItemEnabledEvent.cs) |
| `ItemPriceChangedEvent` | Items | [ItemPriceChangedEvent.cs](../../../backend/src/ERP.Domain/Modules/Items/Events/ItemPriceChangedEvent.cs) |
| `ItemUpdatedEvent` | Items | [ItemUpdatedEvent.cs](../../../backend/src/ERP.Domain/Modules/Items/Events/ItemUpdatedEvent.cs) |
| `ItemVariantAddedEvent` | Items | [ItemVariantAddedEvent.cs](../../../backend/src/ERP.Domain/Modules/Items/Events/ItemVariantAddedEvent.cs) |
| `ItemVariantDisabledEvent` | Items | [ItemVariantDisabledEvent.cs](../../../backend/src/ERP.Domain/Modules/Items/Events/ItemVariantDisabledEvent.cs) |

## Payables

Clasificación: **existentes en código**.

| Nombre exacto | Módulo | Archivo fuente |
|---------------|--------|----------------|
| `SupplierPaymentConfirmedEvent` | Payables | [SupplierPaymentConfirmedEvent.cs](../../../backend/src/ERP.Domain/Modules/Payables/Events/SupplierPaymentConfirmedEvent.cs) |
| `SupplierPaymentReversedEvent` | Payables | [SupplierPaymentReversedEvent.cs](../../../backend/src/ERP.Domain/Modules/Payables/Events/SupplierPaymentReversedEvent.cs) |

## Pricing

Clasificación: **existentes en código**.

| Nombre exacto | Módulo | Archivo fuente |
|---------------|--------|----------------|
| `PriceListCreatedEvent` | Pricing | [PriceListEvents.cs](../../../backend/src/ERP.Domain/Modules/Pricing/Events/PriceListEvents.cs) |
| `PriceListCustomerAssignedEvent` | Pricing | [PriceListCustomerEvents.cs](../../../backend/src/ERP.Domain/Modules/Pricing/Events/PriceListCustomerEvents.cs) |
| `PriceListCustomerDisabledEvent` | Pricing | [PriceListCustomerEvents.cs](../../../backend/src/ERP.Domain/Modules/Pricing/Events/PriceListCustomerEvents.cs) |
| `PriceListCustomerEnabledEvent` | Pricing | [PriceListCustomerEvents.cs](../../../backend/src/ERP.Domain/Modules/Pricing/Events/PriceListCustomerEvents.cs) |
| `PriceListDisabledEvent` | Pricing | [PriceListEvents.cs](../../../backend/src/ERP.Domain/Modules/Pricing/Events/PriceListEvents.cs) |
| `PriceListEnabledEvent` | Pricing | [PriceListEvents.cs](../../../backend/src/ERP.Domain/Modules/Pricing/Events/PriceListEvents.cs) |
| `PriceListItemAssignedEvent` | Pricing | [PriceListItemEvents.cs](../../../backend/src/ERP.Domain/Modules/Pricing/Events/PriceListItemEvents.cs) |
| `PriceListItemDisabledEvent` | Pricing | [PriceListItemEvents.cs](../../../backend/src/ERP.Domain/Modules/Pricing/Events/PriceListItemEvents.cs) |
| `PriceListItemEnabledEvent` | Pricing | [PriceListItemEvents.cs](../../../backend/src/ERP.Domain/Modules/Pricing/Events/PriceListItemEvents.cs) |
| `PriceListUpdatedEvent` | Pricing | [PriceListUpdatedEvent.cs](../../../backend/src/ERP.Domain/Modules/Pricing/Events/PriceListUpdatedEvent.cs) |
| `PricingRuleDisabledEvent` | Pricing | [PricingRuleDisabledEvent.cs](../../../backend/src/ERP.Domain/Modules/Pricing/Events/PricingRuleDisabledEvent.cs) |
| `PricingRuleEnabledEvent` | Pricing | [PricingRuleEnabledEvent.cs](../../../backend/src/ERP.Domain/Modules/Pricing/Events/PricingRuleEnabledEvent.cs) |
| `PricingRuleUpdatedEvent` | Pricing | [PricingRuleUpdatedEvent.cs](../../../backend/src/ERP.Domain/Modules/Pricing/Events/PricingRuleUpdatedEvent.cs) |

## Purchases

Clasificación: **existentes en código**.

| Nombre exacto | Módulo | Archivo fuente |
|---------------|--------|----------------|
| `PurchaseCreditNoteAuthorizedEvent` | Purchases | [PurchaseCreditNoteAuthorizedEvent.cs](../../../backend/src/ERP.Domain/Modules/Purchases/Events/PurchaseCreditNoteAuthorizedEvent.cs) |
| `PurchaseCreditNoteCancelledEvent` | Purchases | [PurchaseCreditNoteCancelledEvent.cs](../../../backend/src/ERP.Domain/Modules/Purchases/Events/PurchaseCreditNoteCancelledEvent.cs) |
| `PurchaseDraftDiscardedEvent` | Purchases | [PurchaseDraftDiscardedEvent.cs](../../../backend/src/ERP.Domain/Modules/Purchases/Events/PurchaseDraftDiscardedEvent.cs) |
| `PurchaseInvoiceCancelledEvent` | Purchases | [PurchaseInvoiceCancelledEvent.cs](../../../backend/src/ERP.Domain/Modules/Purchases/Events/PurchaseInvoiceCancelledEvent.cs) |
| `PurchaseInvoiceConfirmedEvent` | Purchases | [PurchaseInvoiceConfirmedEvent.cs](../../../backend/src/ERP.Domain/Modules/Purchases/Events/PurchaseInvoiceConfirmedEvent.cs) |
| `PurchaseLinePvpUpdatedEvent` | Purchases | [PurchaseLinePvpUpdatedEvent.cs](../../../backend/src/ERP.Domain/Modules/Purchases/Events/PurchaseLinePvpUpdatedEvent.cs) |
| `PurchaseReturnAuthorizedEvent` | Purchases | [PurchaseReturnAuthorizedEvent.cs](../../../backend/src/ERP.Domain/Modules/Purchases/Events/PurchaseReturnAuthorizedEvent.cs) |
| `PurchaseReturnCancelledEvent` | Purchases | [PurchaseReturnCancelledEvent.cs](../../../backend/src/ERP.Domain/Modules/Purchases/Events/PurchaseReturnCancelledEvent.cs) |
| `PurchaseReturnSupplierCreditNoteLinkedEvent` | Purchases | [PurchaseReturnSupplierCreditNoteLinkedEvent.cs](../../../backend/src/ERP.Domain/Modules/Purchases/Events/PurchaseReturnSupplierCreditNoteLinkedEvent.cs) |
| `SupplierCreditApplicationReversedEvent` | Purchases | [SupplierCreditApplicationReversedEvent.cs](../../../backend/src/ERP.Domain/Modules/Purchases/Events/SupplierCreditApplicationReversedEvent.cs) |
| `SupplierCreditAppliedEvent` | Purchases | [SupplierCreditAppliedEvent.cs](../../../backend/src/ERP.Domain/Modules/Purchases/Events/SupplierCreditAppliedEvent.cs) |
| `SupplierCreditRefundReversedEvent` | Purchases | [SupplierCreditRefundReversedEvent.cs](../../../backend/src/ERP.Domain/Modules/Purchases/Events/SupplierCreditRefundReversedEvent.cs) |
| `SupplierCreditRefundedEvent` | Purchases | [SupplierCreditRefundedEvent.cs](../../../backend/src/ERP.Domain/Modules/Purchases/Events/SupplierCreditRefundedEvent.cs) |

## Retentions

Clasificación: **existentes en código**.

| Nombre exacto | Módulo | Archivo fuente |
|---------------|--------|----------------|
| `RetentionAnnulmentRequestTransitionedEvent` | Retentions | [RetentionAnnulmentRequestTransitionedEvent.cs](../../../backend/src/ERP.Domain/Modules/Retentions/Events/RetentionAnnulmentRequestTransitionedEvent.cs) |
| `RetentionDocumentCancelledEvent` | Retentions | [RetentionDocumentCancelledEvent.cs](../../../backend/src/ERP.Domain/Modules/Retentions/Events/RetentionDocumentCancelledEvent.cs) |
| `RetentionDocumentIssuedEvent` | Retentions | [RetentionDocumentIssuedEvent.cs](../../../backend/src/ERP.Domain/Modules/Retentions/Events/RetentionDocumentIssuedEvent.cs) |

## Ride

Clasificación: **existentes en código**.

| Nombre exacto | Módulo | Archivo fuente |
|---------------|--------|----------------|
| `RidePdfGeneratedEvent` | Ride | [RidePdfGeneratedEvent.cs](../../../backend/src/ERP.Domain/Modules/Ride/Events/RidePdfGeneratedEvent.cs) |
| `RidePdfGenerationFailedEvent` | Ride | [RidePdfGenerationFailedEvent.cs](../../../backend/src/ERP.Domain/Modules/Ride/Events/RidePdfGenerationFailedEvent.cs) |
| `RidePdfRegeneratedEvent` | Ride | [RidePdfRegeneratedEvent.cs](../../../backend/src/ERP.Domain/Modules/Ride/Events/RidePdfRegeneratedEvent.cs) |

## Sales

Clasificación: **existentes en código**.

| Nombre exacto | Módulo | Archivo fuente |
|---------------|--------|----------------|
| `SalesInvoiceAuthorizedEvent` | Sales | [SalesInvoiceAuthorizedEvent.cs](../../../backend/src/ERP.Domain/Modules/Sales/Events/SalesInvoiceAuthorizedEvent.cs) |
| `SalesInvoiceCancelledEvent` | Sales | [SalesInvoiceCancelledEvent.cs](../../../backend/src/ERP.Domain/Modules/Sales/Events/SalesInvoiceCancelledEvent.cs) |
| `SalesOrderCancelledEvent` | Sales | [SalesOrderEvents.cs](../../../backend/src/ERP.Domain/Modules/Sales/Events/SalesOrderEvents.cs) |
| `SalesOrderDraftCreatedEvent` | Sales | [SalesOrderEvents.cs](../../../backend/src/ERP.Domain/Modules/Sales/Events/SalesOrderEvents.cs) |
| `SalesOrderDraftUpdatedEvent` | Sales | [SalesOrderEvents.cs](../../../backend/src/ERP.Domain/Modules/Sales/Events/SalesOrderEvents.cs) |
| `SalesOrderInvoiceLinkedEvent` | Sales | [SalesOrderEvents.cs](../../../backend/src/ERP.Domain/Modules/Sales/Events/SalesOrderEvents.cs) |
| `SalesOrderInvoiceReleasedEvent` | Sales | [SalesOrderEvents.cs](../../../backend/src/ERP.Domain/Modules/Sales/Events/SalesOrderEvents.cs) |
| `SalesReturnAuthorizedEvent` | Sales | [SalesReturnAuthorizedEvent.cs](../../../backend/src/ERP.Domain/Modules/Sales/Events/SalesReturnAuthorizedEvent.cs) |
| `SalesReturnCancelledEvent` | Sales | [SalesReturnCancelledEvent.cs](../../../backend/src/ERP.Domain/Modules/Sales/Events/SalesReturnCancelledEvent.cs) |
| `SalesReturnDraftCreatedEvent` | Sales | [SalesReturnDraftCreatedEvent.cs](../../../backend/src/ERP.Domain/Modules/Sales/Events/SalesReturnDraftCreatedEvent.cs) |

## Base abstracta existente en código

Definición base; no es un evento concreto instanciable.

| Nombre exacto | Módulo | Archivo fuente |
|---------------|--------|----------------|
| `SalesOrderAuditEvent` | Sales | [SalesOrderEvents.cs](../../../backend/src/ERP.Domain/Modules/Sales/Events/SalesOrderEvents.cs) |

## Tipos auxiliares existentes en los archivos fuente

Tipos de apoyo; no se clasifican como eventos. Sus campos no se reproducen aquí.

| Nombre exacto | Módulo | Archivo fuente |
|---------------|--------|----------------|
| `ExpenseDocumentConfirmedLineAllocation` | Expenses | [ExpenseDocumentConfirmedEvent.cs](../../../backend/src/ERP.Domain/Modules/Expenses/Events/ExpenseDocumentConfirmedEvent.cs) |
| `SalesInvoiceCollectionDestination` | Sales | [SalesInvoiceAuthorizedEvent.cs](../../../backend/src/ERP.Domain/Modules/Sales/Events/SalesInvoiceAuthorizedEvent.cs) |
| `SalesOrderLineSnapshot` | Sales | [SalesOrderEvents.cs](../../../backend/src/ERP.Domain/Modules/Sales/Events/SalesOrderEvents.cs) |
| `SalesOrderSnapshot` | Sales | [SalesOrderEvents.cs](../../../backend/src/ERP.Domain/Modules/Sales/Events/SalesOrderEvents.cs) |
| `SupplierPaymentConfirmedMethodLine` | Payables | [SupplierPaymentConfirmedEvent.cs](../../../backend/src/ERP.Domain/Modules/Payables/Events/SupplierPaymentConfirmedEvent.cs) |
| `SupplierPaymentReversedApplicationLine` | Payables | [SupplierPaymentReversedEvent.cs](../../../backend/src/ERP.Domain/Modules/Payables/Events/SupplierPaymentReversedEvent.cs) |
