# ADR-052 — Anticipos de Clientes V1 (Finance)

Estado: **ACCEPTED / APROBADO** — aprobación formal del propietario el **2026-11-26**, decisiones TA-01 a TA-13 incluidas;
precisión cronológica del 2026-11-27 (§17); origen por devolución de venta y saldo utilizable del 2026-12-20 (§18);
aplicación directa a facturas de venta del 2026-12-21 (§19). Anticipos de clientes V1 está implementado y **CLOSED** en su alcance actual
(CA-F1 a CA-F6, 2026-11-27).

Comportamiento vigente: [SSOT de Anticipos](../functional/customer-advances.md), que prevalece sobre este ADR en el detalle
operativo. Fundamento funcional: [diseño](../specifications/customer-advances-design.md). Aceptación, CI y límites:
[STATUS](../../STATUS.md).

**Etiquetas:** **APROBADO** (decisión funcional del propietario, diseño §0.1) · **EXISTENTE** (comprobado en el código al
decidir; describe el contexto de la decisión).

## 1. Contexto de la decisión (2026-11-26)

- EXISTENTE: un cobro sin CxC es imposible (`Payment.Apply` exige líneas balanceadas); no hay libro de saldo a favor de
  cliente ni hecho contable de anticipo; la cuenta `2.1.01.002 Anticipos de clientes` está sembrada y sin uso.
- EXISTENTE (precedentes): `SupplierCredit` y su reembolso ([ADR-035](ADR-035-supplier-payment-unapplied-advance.md); precedente
  de patrón, no contrato equivalente), idempotencia y locks de [backend.md](../architecture/backend.md#idempotencia-de-comandos-financieros-creadores-de-dinero-zh-financial-command-idempotency-01),
  obligaciones durables y reversos de [Accounting](../functional/accounting.md), Entity Audit
  ([ADR-022](ADR-022-audit-infrastructure-entity-vs-process.md)).

## 2. Decisiones funcionales (APROBADO; no se reabren)

D-01 a D-08 y D-10 a D-12 y los siete criterios del [diseño §0.1](../specifications/customer-advances-design.md#01-aprobación-del-propietario-y-estado-documental-2026-11-24):
Finance propietario; `CustomerAdvance` con un único libro de movimientos; registro sin factura; aplicación parcial o total a CxC
existentes; saldo del cliente y la empresa; aislamiento por tenant y sin operaciones entre empresas; sucursal como origen y
trazabilidad, con aplicación entre sucursales de la misma empresa; efectivo en el turno de caja y transferencia contra cuenta
bancaria sin movimiento de caja; devoluciones con saldo, permiso y evidencia; reversiones trazables; historial inmutable y
auditoría; interfaz junto a CxC; contabilidad oficial; sin cambios en la emisión de facturas. D-09 está **retirada** y no genera
trabajo. Anticipos no se implementa dentro de Spa. La aprobación funcional de D-04, D-05, D-08 y D-10 **no** autoriza tocar
Kernel, Caja, `backend.md` ni Contabilidad.

## 3. Invariantes

| ID | Invariante |
|---|---|
| CA-INV-01 | `0 ≤ AvailableAmount ≤ OriginalAmount`; el disponible se deriva de los movimientos y la BD lo refuerza con `CHECK` |
| CA-INV-02 | Un único libro append-only; nada se edita ni se borra; toda corrección es un movimiento compensatorio |
| CA-INV-03 | Una intención produce como máximo un efecto (idempotencia por operación) y un movimiento se revierte como máximo una vez |
| CA-INV-04 | Anticipo, CxC, destino, caja y turno pertenecen al mismo tenant y empresa; fuera de alcance → 404 |
| CA-INV-05 | La sucursal nunca filtra ni limita saldo o aplicación |
| CA-INV-06 | Una CxC solo se reduce o restaura con `SalesReceivable.RegisterCollection` / `ReverseCollection`; nunca se crea un `Payment` ni se dispara `CollectionApplied` |
| CA-INV-07 | `PaidAmount` de una CxC = cobros vigentes + aplicaciones de anticipo vigentes |
| CA-INV-08 | Cada movimiento con efecto contable genera como máximo una obligación, identificada por su id; un movimiento operativo de caja nunca es fuente contable |
| CA-INV-09 | Ninguna operación deja saldo cero mientras el dinero recibido sigue en la empresa sin tratamiento |
| CA-INV-10 | Operación, movimientos, caja, CxC, obligación contable, auditoría y outbox se confirman en una transacción o no queda ningún efecto |

## 4. Agregado, entidades y ciclo de vida

| Entidad (módulo Finance) | Responsabilidad |
|---|---|
| `CustomerAdvance` (raíz; tenant + empresa) | Origen (`Direct` o `SalesReturn`, §18), cliente, sucursal de origen, moneda de la empresa, original, disponible, fecha de negocio, medio y destino (solo `Direct`), factura, devolución y número de nota de crédito (solo `SalesReturn`), referencia, motivo, estado; token `xmin` |
| `CustomerAdvanceMovement` (append-only) | Inicial según el origen (`Received` o `SalesReturnCredit`), `Application`, `ReversalOfApplication`, `InvoiceApplication`, `ReversalOfInvoiceApplication` (§19), `Refund`, `ReversalOfRefund`, `SourceCancelled`, `IncomeReversed`; monto, `ClientRequestId`, `LineNumber`, huella, `BranchId`, actor, instante UTC, fecha efectiva, motivo, evidencia, `ReceivableId`/`InstallmentId`, `ReversalOfMovementId`, `SalesInvoiceId` (§19), turno y movimiento de caja del ingreso y de su reversa |
| `CustomerAdvanceRefundTransaction` (append-only) | Destino usado, método, referencia, fecha efectiva y vínculo de caja de una devolución y de su reversa (patrón del reembolso de proveedor) |
| `CustomerAdvanceAudit` | Entity Audit oficial, sin modificar la infraestructura FROZEN |

**Ciclo de vida:** sin borrador. `Confirmed` → `Cancelled` solo por anulación administrativa o reversa del ingreso, ambas
exigiendo el anticipo íntegro. Un anticipo agotado sigue `Confirmed`. `Cancelled` es terminal.

**Persistencia y restricciones físicas:** tablas `customer_advances`, `customer_advance_movements`,
`customer_advance_refund_transactions` y `customer_advance_audit`; `numeric(18,2)`; `CHECK` del disponible, de montos positivos,
de los datos de cada origen (`Direct`: medio y exactamente un destino; `SalesReturn`: factura y devolución, sin medio ni
destino), de CxC obligatoria solo en aplicación y su reversa y de referencia de reversa solo en reversas; índices únicos
`(tenant_id, client_request_id, line_number)`, parcial por `reversal_of_movement_id`, un solo movimiento inicial y una sola
terminación por anticipo, y una devolución por `(tenant_id, company_id)`; FK `Restrict` a anticipo y CxC, y FK compuestas
de alcance a la factura `(id, tenant_id, company_id)` y a la devolución `(id, sales_invoice_id, customer_id, tenant_id,
company_id)`, claves alternas inmutables de Ventas (el cliente de la factura no participa: es editable en borrador);
`origin` vale `Direct` por defecto. **`installment_id` sin FK física**: las cuotas se eliminan al
anular la CxC (`Cancel`) y `PaymentApplicationLine` ya la omite.

## 5. Identidad, idempotencia, aplicaciones y reversas

Se adopta el [diseño §14.1](../specifications/customer-advances-design.md#141-idempotencia-de-una-aplicación-a-varias-cxc):
una `ClientRequestId` por operación; líneas `1..N` en aplicación y su reversa y `0` en las demás; huella
`CanonicalRequestFingerprint` versionada **que incluye el tipo de operación**; replay buscado por tenant + empresa + clave
bajo el lock del anticipo (misma huella → resultado original; distinta → 409; violación del índice → conflicto sin efectos).

- **Aplicaciones múltiples:** un comando aplica a una o varias CxC del mismo cliente; una línea inválida rechaza todo
  ([diseño §5](../specifications/customer-advances-design.md#5-aplicación-a-cxc-aplicaciones-múltiples-y-doble-consumo)).
- **Unidad de reversa (TA-04):** se revierte la operación de aplicación completa (todas sus líneas, identificada por la
  `ClientRequestId` original); cada línea genera su movimiento y su espejo contable. Sin reversa parcial.
- **Compensaciones:** las cuatro operaciones y la reversa de devolución del
  [diseño §6](../specifications/customer-advances-design.md#6-anulación-reversas-y-devoluciones), con las condiciones de §6 de este ADR.

## 6. Condiciones exactas de anulación, reversa y devolución

Toda anulación, reversa y devolución exige motivo (≤ 500), referencia textual, usuario autenticado, fecha efectiva,
instante UTC y Entity Audit. Sin adjuntos ni segunda aprobación.

| Operación | Condiciones adicionales |
|---|---|
| Reversa de aplicación | En cada CxC de la operación: no cancelada, cobrado suficiente y **suma de lo cobrado en sus cuotas = `PaidAmount`** (TA-06); si una falla, 422 para toda la operación, sin efectos |
| Anulación administrativa | Solo origen `Direct`; íntegro; declaración explícita «el dinero no fue recibido» del actor con `.reverse` + referencia; sin movimiento de caja (por tanto, nunca un anticipo en efectivo); `AccountingPostingCancellation.PrepareAsync` no devuelve asiento publicado (si lo devuelve, se rechaza sin efectos) |
| Reversa del ingreso | Solo origen `Direct`; íntegro; referencia del deshacer real y su fecha; efectivo: egreso compensatorio en el turno abierto, con titularidad y fondos |
| Devolución | Monto ≤ disponible y saldo utilizable (§18); medio, destino único, fecha efectiva y referencia de ejecución; efectivo: titularidad y fondos |
| Reversa de devolución | Solo no ejecutada; referencia y fecha de la recuperación; monto igual y mismo destino; efectivo: ingreso compensatorio en turno abierto; una sola vez |

Tampoco se crean aplicaciones sobre CxC con inconsistencias conocidas que impedirían su reversa posterior; los saldos no se
corrigen artificialmente.

**Fecha efectiva de toda reversa (TA-07):** la de la propia operación de reversión (fecha de negocio oficial: día de empresa de
su instante, como `AccountingReversalRecorder` usa hoy), que el usuario no selecciona; es también la fecha contable. Rige el gate de período
oficial. La fecha que conste en una evidencia externa es un dato, no la fecha contable.

## 7. Concurrencia (principio D-08 APROBADO)

`FOR UPDATE` de la fila del anticipo acotado a tenant y empresa, recarga y decisión posterior; CxC con
`GetByIdsForUpdateAsync` en Id ascendente; `xmin` y `CHECK` como última barrera. Orden:
anticipo → CxC; o anticipo → destino `FOR SHARE` → cuenta `FOR SHARE` → turno `FOR UPDATE`. Ningún flujo toma CxC y turno a la
vez ([diseño §14.2](../specifications/customer-advances-design.md#142-bloqueos-y-concurrencia-de-customeradvance)). El orden vigente está
incorporado al orden canónico de [backend.md](../architecture/backend.md).

## 8. Aislamiento multiempresa e integración con CxC

- `ITenantScopedEntity` e `ICompanyOperationalEntity`; requests con alcance de empresa y sucursal activa validada; tenant,
  empresa, sucursal y actor nunca llegan del cliente. La aplicación no filtra la CxC por sucursal.
- CxC: reutiliza validaciones y reparto en cuotas del cobro mediante una **regla compartida extraída** del handler de cobros
  (TA-12), sin copiarla. `Payment`, `EnsureBalanced` y `SalesReceivable` no cambian.
- EXISTENTE (consecuencias): los lectores de `PaidAmount` (listado, estados, filtros, KPI) reflejan la aplicación sin cambios;
  una factura con anticipo aplicado no se anula hasta revertirlo; la consulta y anulación de cobros no muestra aplicaciones.
- Frontend: no existen exportaciones ni reportes de CxC o cobros (verificado por búsqueda estática el 2026-11-26; las únicas
  descargas son RIDE, XML, retenciones y plantillas de carga inicial). La columna «Cobrado» incluye lo aplicado por anticipo.
- Devoluciones de venta: `ApplyReturnCredit` ajusta las cuotas existentes conservando su cobrado
  ([CxC](../functional/receivables.md#devolución-y-anulación)), así que una aplicación sigue siendo reversible tras una
  devolución. TA-06 protege a Anticipos frente a CxC con cuotas desalineadas por datos heredados: no admite aplicarlas ni
  revertirlas mientras sigan así.

## 9. Caja y Bancos

- Patrón del reembolso de proveedor: transacción, destino `FOR SHARE`, turno abierto bloqueado, movimiento interno
  `ManualIncome`/`ManualExpense` con `CashReferenceType.CustomerAdvance = 6`. `ReferenceId` = operación original (movimiento
  `Received` para el ingreso y su reversa; transacción de devolución original para la devolución y su reversa).
- **Titular del turno (TA-13):** se aplica la regla vigente `CashSession.IsControlledBy`, usada por todos los flujos de caja
  elegidos por un usuario; solo el titular del turno abierto de esa caja registra o mueve efectivo. Otra regla exigiría cambiar
  Caja y no se propone. La caja puede ser de otra sucursal de la empresa.
- Salidas (devolución y reversa del ingreso): `CashSessionAvailability.OverdraftMessage`.
- Banco: sin `CashMovement`; la evidencia es la referencia.
- **Medio y destino (TA-02):** solo efectivo (`PaymentMethod.AffectsPhysicalCash`) → caja, y transferencia bancaria
  (`PaymentMethod.DetailType = Transfer`, no crediticio ni de efectivo) → cuenta bancaria. Exactamente un destino, validado con
  `PaymentMethodDestinationPolicy` y `RequiresReference`; tarjeta, cheque, crédito y cualquier otro medio se rechazan. La
  restricción vive en Anticipos y no cambia la política para otros flujos. Sustituye el «destino opcional / sin destino» del
  diseño §3, §8 y §10.

## 10. Hechos contables (asientos APROBADOS en D-10)

| Hecho (`Finance`) | Identidad (`SourceEventId`) | Regla sembrada | Fecha |
|---|---|---|---|
| `CustomerAdvanceReceived` | Movimiento `Received` | Debe `1.1.01.001` (sustituido por la cuenta del destino) / Haber `2.1.01.002` | Fecha del anticipo |
| `CustomerAdvanceApplied` | Cada movimiento `Application` | Debe `2.1.01.002` / Haber `1.1.03.001` | Fecha efectiva de la aplicación |
| `CustomerAdvanceRefunded` | Movimiento `Refund` | Debe `2.1.01.002` / Haber `1.1.01.001` (sustituido por el destino) | Fecha efectiva |

Montos `GrandTotal`; reversas por `IAccountingReversalRecorder` (espejo; obligación sin asiento → cancelada); sin motor ni
asientos manuales. Los tres hechos se agregan a la **completitud contable** (vigencia y orígenes sin contabilizar). El origen
documental del asiento queda sin resolver, como los de saldo a favor de proveedor.

**Empresas existentes (verificado):** el bootstrap siembra reglas solo al aprovisionar; en una empresa ya aprovisionada el hecho
aparece «Sin regla» con la acción «Configurar» ([Accounting §23](../functional/accounting.md#23-reglas-contables-y-balance-general)),
y una operación previa a configurarla deja la obligación `Failed` reprocesable. Sin comando de backfill. Las cuentas de
empresas reales no se inspeccionaron.

## 11. Auditoría y permisos

- Eventos desde el agregado (`CustomerAdvanceReceived`, `Applied`, `ApplicationReversed`, `Refunded`, `RefundReversed`,
  `Cancelled`, `IncomeReversed`, `CreditedFromSalesReturn`, con sufijo `Event`) → `CustomerAdvanceAudit`. Nada se audita a
  mano. El alta por devolución no tiene medio ni destino en la auditoría.
- Permisos independientes (APROBADO): `finance.view` para consultas y
  `finance.customer-advances.{create,apply,reverse,refund}` según el [diseño §7](../specifications/customer-advances-design.md#7-historial-trazabilidad-y-permisos);
  toda operación con movimiento real de dinero exige `.refund`. Sin asignación automática a perfiles.

## 12. Contrato API

Base `api/v1/finance/customer-advances`; controller delgado, MediatR, envelope `ApiResponse<T>`. Paginación, filtros y
contrato exacto: [SSOT § API](../functional/customer-advances.md#2-api).

| Método y ruta | Permiso | Entrada principal |
|---|---|---|
| `GET /` · `GET /{id}` | `finance.view` | Filtros: cliente, estado, sucursal; el detalle incluye movimientos |
| `GET /balance?customerId=` | `finance.view` | Saldo = Σ disponibles `Confirmed` de la empresa |
| `GET /by-receivable/{receivableId}` | `finance.view` | Aplicaciones recibidas por la CxC |
| `POST /` → 201 | `.create` | `clientRequestId`, cliente, monto, fecha, medio, destino, referencia, motivo |
| `POST /{id}/applications` | `.apply` | `clientRequestId`, fecha efectiva, líneas `{receivableId, installmentId?, amount}` |
| `POST /{id}/applications/{operationId}/reverse` | `.reverse` | `clientRequestId`, motivo, referencia |
| `POST /{id}/cancel` | `.reverse` | `clientRequestId`, motivo, declaración, referencia de evidencia |

| `POST /{id}/reverse-income` | `.refund` | `clientRequestId`, motivo, referencia y fecha de evidencia |
| `POST /{id}/refunds` | `.refund` | `clientRequestId`, monto, fecha, medio, destino, referencia, motivo |
| `POST /{id}/refunds/{transactionId}/reverse` | `.refund` | `clientRequestId`, motivo, referencia y fecha de recuperación |

Replay: mismo status y cuerpo que la operación original. En las reversas, usuario y fecha efectiva salen del servidor.

**Errores de dominio:** el catálogo del [diseño §10](../specifications/customer-advances-design.md#10-casos-de-prueba-concurrencia-y-errores)
con los códigos vigentes (`VALIDATION_ERROR` 422, `CONFLICT` 409, `DOMAIN_RULE_VIOLATION` 422, 404, 403 y el código de período
existente). No se crean códigos nuevos salvo necesidad demostrada y autorizada. La validación de cliente activo con rol
Cliente activo está en la [SSOT § Registro](../functional/customer-advances.md#3-registro).

## 13. Integración frontend (ubicación APROBADA)

Módulo `finance`: ruta `/finance/customer-advances` (lista → detalle), ítem de menú bajo el grupo «Cuentas por cobrar» y, en
`/finance/receivables`, «Aplicar anticipo» y las aplicaciones recibidas. Reutilización y reglas de UI del
[diseño §9](../specifications/customer-advances-design.md#9-interfaz-mínima-reutilizando-patrones). Sin cambios en Ventas ni en la emisión
de facturas.

## 14. Decisiones técnicas

Estados: **RESUELTA** (confirmada por el propietario; no se vuelve a pedir mientras no cambien las condiciones de despliegue)
· **APROBADA** (aprobación formal del 2026-11-26).

| ID | Mecanismo | Estado |
|---|---|---|
| TA-01 | Agregado `CustomerAdvance`, movimientos append-only, transacción de devolución y Entity Audit (§4); `Payment` sin cambios | APROBADA |
| TA-02 | Destino único y obligatorio: efectivo → caja; transferencia (`DetailType = Transfer`) → cuenta bancaria; otros medios rechazados (§9) | APROBADA |
| TA-03 | Una `ClientRequestId` por operación; único `(tenant_id, client_request_id, line_number)`; huella canónica con tipo de operación; replay o 409 (§5) | APROBADA |
| TA-04 | Reversa de la operación de aplicación completa; un movimiento y un espejo contable por línea, cada uno ligado a su original (§5) | APROBADA |
| TA-05 | `FOR UPDATE` del anticipo, `xmin` y `CHECK`; orden anticipo → CxC (Id asc.) o anticipo → destino → cuenta → turno (§7) | APROBADA |
| TA-06 | Reversa solo si cada CxC está activa, tiene cobrado suficiente y Σ cobrado de cuotas = `PaidAmount`; si no, 422 sin efectos ni ajustes de saldo; CA-F4 evita crear aplicaciones sobre CxC con inconsistencias conocidas (§6) | APROBADA |
| TA-07 | Fecha efectiva = día de empresa de la operación de reversión; período contable oficial (§6) | APROBADA |
| TA-08 | Motivo, referencia, usuario, fecha y Entity Audit obligatorios; sin adjuntos ni doble aprobación; la anulación administrativa conserva la declaración «el dinero no fue recibido» (§6) | APROBADA |
| TA-09 | Tres hechos `Finance/*` con identidad por movimiento, reversas por espejo y completitud; empresas existentes por «Configurar», sin backfill (§10) | APROBADA |
| TA-10 | `finance.view` y `finance.customer-advances.{create,apply,reverse,refund}`; contrato API (§11–§12) | APROBADA |
| TA-11 | El ERP nunca se desplegó en producción y todas las BD son de desarrollo y pruebas: el esquema se incorpora a la [baseline única](../database/database.md#baseline-ef-erp-zh-v1-greenfield), sin migraciones incrementales. Vigente mientras no cambien las condiciones de despliegue. No autoriza eliminar bases de datos | **RESUELTA** |
| TA-12 | Regla compartida de validación cliente/cuota/saldo extraída de `PaymentUseCases`, sin cambiar su comportamiento | APROBADA |
| TA-13 | `CashSession.IsControlledBy`: solo el titular del turno abierto opera efectivo (§9) | APROBADA |

## 15. Alternativas descartadas

Extender `Payment` con remanente sin CxC (rompe un invariante de todos los cobros); reutilizar las tablas de `SupplierCredit`
(atadas a proveedor y CxP); registrar cobros ficticios al aplicar (duplicaría caja y contabilidad); saldo dentro de Spa o
Ventas; motor financiero, contable, de seguridad o de auditoría paralelo.

## 16. Riesgos

| # | Riesgo | Control |
|---|---|---|
| 1 | Una BD de desarrollo que ya aplicó la baseline no recibe las tablas nuevas al editarla en sitio (mismo identificador) | Recrearla solo con autorización expresa para esa operación; nunca automáticamente |
| 2 | Empresa existente opera antes de configurar las tres reglas | Obligaciones `Failed` reprocesables; configurar antes de habilitar permisos |
| 3 | Cobro y anticipo sobre la misma CxC y cuota redistribuyen cuotas al revertir (comportamiento ya existente entre cobros) | Prueba mixta con CA-INV-07 y suma de cuotas |
| 4 | CxC con cuotas desalineadas por datos heredados (§8) | TA-06 en Anticipos |
| 5 | La anulación administrativa solo aplica a anticipos bancarios sin asiento publicado; con Contabilidad activa la ventana es corta | Esperado: usar reversa del ingreso o devolución |
| 6 | Anticipos sin asiento no detectados | Completitud contable en la misma fase que las reglas |
| 7 | Efectivo operable solo por el titular del turno | Regla vigente confirmada (TA-13) |

## 17. Precisión posterior: cronología de las aplicaciones (APROBADO 2026-11-27)

Instruida por el propietario; complementa §5 y §7 sin modificar decisiones anteriores.

- La fecha efectiva de una aplicación es igual o posterior a la fecha del anticipo (`CustomerAdvance.AdvanceDate`) y a la
  fecha de origen contable de **todas** las CxC involucradas, y no posterior al día de negocio oficial de la empresa.
- Fecha de origen contable: CxC de factura → `SalesInvoice.IssueDate`; CxC de saldo inicial →
  `Company.OpeningBalanceDate` (cuando la deuda entra en los libros; la emisión del documento nunca es posterior).
- Una fecha incompatible o que no pueda determinarse rechaza la operación completa (422) sin efectos ni consumo de la clave.
- Se valida después del replay y con anticipo y CxC bloqueados: un reintento de una aplicación aceptada no se reevalúa.
- No cambia TA-07, el gate de modo y período contable ni las fechas de los cobros.
- **Registro:** `CustomerAdvance.AdvanceDate` no puede ser posterior al día de negocio oficial de la empresa; se evalúa
  después del replay y un rechazo (422) no produce efectos ni consume la clave.
- **Devolución:** su fecha efectiva no es anterior a la fecha del anticipo ni posterior al día de negocio.
  Ninguna reversa ni anulación es anterior a la operación que compensa; su fecha contable sigue TA-07 y la fecha de la
  evidencia externa es solo trazabilidad.
- **Fecha de evidencia:** en la reversa del ingreso y de una devolución no es posterior al día de negocio ni anterior a
  la operación que se compensa; se evalúa después del replay y un rechazo (422) no produce efectos ni consume la clave.

## 18. Origen por devolución de venta y saldo utilizable (APROBADO 2026-12-20)

Decisión del propietario (SALES-RETURN-CUSTOMER-ADVANCE-01 B02); el detalle vigente está en la
[SSOT §1](../functional/customer-advances.md#1-modelo).

- **Un solo motor.** El saldo a favor originado por una devolución de venta es un `CustomerAdvance` con origen
  `SalesReturn`, en el mismo libro append-only y con las mismas operaciones de consumo y sus reversas; no hay un
  agregado ni un endpoint de creación paralelos. Su movimiento inicial `SalesReturnCredit` no es ingreso de dinero: no
  exige medio, caja ni banco, no emite `CustomerAdvanceReceivedEvent`, no mueve caja y no tiene hecho contable propio.
  Anular administrativamente o reversar el ingreso presupone dinero recibido y se rechazan para este origen.
- **Saldo financiero ≠ saldo utilizable.** `AvailableAmount` conserva su significado. Una única política de Application
  decide el utilizable con el estado vigente del comprobante (`IElectronicDocumentRepository`), sin copiarlo ni
  persistirlo: origen directo, todo el saldo; origen por devolución, todo el saldo solo con la nota de crédito
  electrónica de la devolución `Authorized`, cualquiera sea la emisión de la factura; en otro caso, cero.
- **Respaldo físico.** Se admitiría solo si un contrato existente del ERP acreditara su validez; no existe, por lo que
  ese saldo queda bloqueado (conservado a favor del cliente). El número de NC no basta, no se exige emisión electrónica
  indiscriminada y no cambia el comportamiento vigente de las devoluciones ni de sus notas de crédito.
- **Alcance de las referencias.** La fábrica recibe la factura y la devolución y exige que se correspondan (empresa,
  factura y cliente); la base lo garantiza con FK compuestas de alcance (§4).
- **Consistencia.** Aplicación y devolución de dinero evalúan la política dentro de su transacción, con el anticipo
  bloqueado y después del replay (un reintento aceptado no se reevalúa); las reversas restituyen saldo y no la evalúan.
  Antes de leer el estado toman el lock de la fila de la devolución, el mismo lock de origen que el guard de Ventas usa
  en las transiciones que pueden sacar la NC de `Authorized` o descartarla; las transiciones no cambian. Orden:
  anticipo → devolución de origen → CxC o destino y turno; esas transiciones no toman anticipos ni CxC (sin ciclo).
  Las consultas usan una lectura agrupada de estados, sin N+1.
- **Liquidación automática de la devolución (B03).** El backend decide los destinos al autorizar, bajo el lock de la
  CxC: crédito = mín(total, saldo pendiente vigente) con `ApplyReturnCredit`; el excedente (todo el total sin CxC)
  crea el anticipo en la misma transacción comercial, tras capturar el número de NC. Sustituye la asignación manual
  Caja/CxC: ningún destino mueve caja ni banco y el cliente no envía asignaciones. Identidad determinista (devolución)
  más el índice único por devolución impiden duplicados. El anticipo viaja como monto explícito del evento
  (`CustomerAdvanceCredited`) y del hecho `Sales/SalesReturn` (AmountKind `CustomerAdvance`, Haber 2.1.01.002); no se
  expresa como `CashApplied` ni crea un hecho propio. Las devoluciones históricas en efectivo conservan su lectura y
  su contabilización. Sin ciclo de locks: el alta inserta un anticipo nuevo, tras devolución → factura → CxC.

## 19. Aplicación directa a facturas de venta (APROBADO 2026-12-21)

Decisión del propietario (SALES-RETURN-CUSTOMER-ADVANCE-01 B04); el detalle vigente está en la
[SSOT §4.1](../functional/customer-advances.md#41-aplicación-directa-a-una-factura-de-venta) y en
[Ventas](../functional/sales.md#aplicación-de-anticipos-del-cliente-al-confirmar). Sustituye, para la
confirmación y la anulación de facturas, el «sin cambios en Ventas ni en la emisión de facturas» de §2 y §13.

- **Mismo motor.** La confirmación de una factura consume anticipos del cliente con movimientos
  `InvoiceApplication` en el libro único (uno por factura y anticipo, con la factura destino y la emisión
  como fecha efectiva) y la anulación los restituye con `ReversalOfInvoiceApplication` ligados a la
  aplicación original. No se crea una CxC artificial ni dinero de caja o bancos; las aplicaciones a CxC
  (§5) no cambian.
- **Liquidación.** Total = cobros reales + anticipos aplicados + deuda comercial (`SalesSettlementPolicy`);
  la CxC nace solo por la deuda comercial. La selección del borrador no reserva saldo.
- **Consistencia.** Una transacción explícita para toda la confirmación; locks: factura → anticipos en Id
  ascendente → devoluciones de origen (`CustomerAdvanceConsumptionGuard`) → secuencial → inventario →
  contabilidad. La anulación toma factura → anticipos → CxC. Ningún flujo de anticipos toma facturas.
  La captura del secuencial dentro de esa transacción sigue el contrato de
  [ADR-060](ADR-060-sales-authorization-sequence-transaction.md).
- **Contabilidad.** Sin hecho propio: `Sales/InvoiceIssued` transporta el importe (`AmountKind
  CustomerAdvance`, Debe `2.1.01.002`) y su reverso común cubre la anulación; el traductor de
  `CustomerAdvanceApplied` y la completitud contable no incluyen los nuevos tipos.
- **Tributario.** La forma de pago SRI de los anticipos es configuración por empresa (sin valor
  predeterminado), exigida solo a la factura electrónica con anticipos y congelada en la factura.

## Referencias

[SSOT](../functional/customer-advances.md) · [Diseño](../specifications/customer-advances-design.md) ·
[CxC](../functional/receivables.md) · [Accounting](../functional/accounting.md) · [Backend](../architecture/backend.md) ·
[Seguridad](../security/security.md) · [Estándares de datos](../architecture/data-standards.md) ·
[Auditoría](../security/audit-infrastructure.md) · [Enforcement](../architecture/enforcement.md)
