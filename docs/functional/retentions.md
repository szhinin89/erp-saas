# Retenciones — SSOT funcional

## Propósito, alcance y fronteras

Fuente funcional única de las retenciones emitidas por la empresa: elegibilidad, documentos de
origen, emisión, estados, configuración del proveedor, registro electrónico, anulación, verificación
SRI, desistimiento y finalización. Aplica la [jerarquía global](../../CLAUDE.md#jerarquía-documental)
y la [política anti-drift](../architecture/enforcement.md#no-duplicar-reglas).

Fronteras: el ciclo comercial del origen pertenece a [Compras](./purchases.md) y [Gastos](./expenses.md);
el saldo de CxP a [Cuentas por pagar](./payables.md); asientos y reversos a
[Accounting](./accounting.md#10-integración-y-matriz-de-atomicidad). El pipeline electrónico único,
sus respuestas inciertas, el interruptor de emisión, la retransmisión corregida y la conciliación
manual se rigen por [Backend](../architecture/backend.md#límites-y-finalización) e
[infraestructura congelada](../architecture/frozen-infrastructure.md#electronicdocuments-v10-facturación-electrónica-sri);
secuencias, por [Secuencias Documentales](../architecture/frozen-infrastructure.md#secuencias-documentales);
datos fiscales del emisor, por [Configuración empresarial](./company-configuration.md); recuperación
recurrente, por [Background Processing](../architecture/backend.md#background-processing).
Decisiones: [diseño del módulo](../specifications/retentions-module-design.md),
[integración XML](../specifications/retentions-sri-authorization-wiring-design.md) y
[ADR-036](../decisions/ADR-036-retention-electronic-document-cancellation.md).

## Modelo y capacidad única

Capacidad única del módulo `Retentions`, compartida por todo origen: `RetentionIssuer.IssueAsync`
(unicidad por origen + revalidación server-side de elegibilidad con `IRetentionEligibilityService` +
secuencia SRI "07" vía `CaptureNextAsync` + `RetentionDocument.Issue`, solo staging) y
`RetentionCanceller` (anula y revierte `AccountsPayable.ApplyRetention`, bloquea si la CxP tiene pagos).
Invariante 1:1: a lo sumo una retención no anulada por origen (`ExistsActiveBySourceAsync` + índice
único parcial `uq_retention_documents_active_source`). La parte SRI es otro agregado
(`ElectronicDocument`), sin un segundo emisor ni pipeline fiscal.

| Agregado | Responsabilidad |
|---|---|
| `RetentionDocument` | Retención del origen (Compra o Gasto), número "07", líneas por impuesto y efecto sobre la CxP. |
| `RetentionAnnulmentRequest` | Solicitud asistida de anulación ante el SRI de una retención autorizada; a lo sumo una abierta por retención. |
| `SupplierRetentionDefault` | Códigos predeterminados del proveedor por empresa (ver [configuración](#configuración-del-proveedor)). |

## Elegibilidad

`IRetentionEligibilityService` es de solo lectura, resuelve la empresa del contexto (fail-closed por
tenant) y evalúa IVA y Renta por separado, en este orden: (1) la empresa retiene ese impuesto
(`Company.WithholdsVat` / `WithholdsRenta`); (2) el proveedor no está exento
(`SupplierRoleConfig.IsRetentionExempt`); (3) el documento tiene base retenible para ese impuesto;
(4) existe al menos un predeterminado activo del proveedor con código vigente en el catálogo SRI.
Nunca lanza por una regla de negocio incumplida: devuelve un resultado controlado con motivos.
La obligación del proveedor de llevar contabilidad es solo informativa y no modifica la elegibilidad
ni el porcentaje, que resuelve `RetentionCalculator`. La elegibilidad tributaria no es un permiso de
usuario y la emisión la revalida en servidor.

## Configuración del proveedor

Los predeterminados (`SupplierRetentionDefault`) se registran por empresa y proveedor: exigen
tercero activo con rol Proveedor activo y un código seleccionable del catálogo `sri_retention_code`;
un mismo código no se repite para el proveedor en la empresa (`uq_srd_company_bp_code`, conflicto
también ante concurrencia). Se activan o desactivan con orden de presentación, sin borrado físico.
Admiten 0..N candidatos por impuesto; el tipo de impuesto se resuelve siempre desde el catálogo
vigente, nunca desde la fila del proveedor. La exención y demás datos del rol pertenecen a
[Clientes y proveedores](./business-partners.md#roles). La configuración no altera `Company` ni
`SupplierRoleConfig` ni agrega requisitos fiscales por interpretación.

## Documentos de origen y emisión

La retención de una Compra o un Gasto se define ANTES de confirmar el documento origen y, si hay
`RetentionIntent` (`Retentions/UseCases/RetentionIntent.cs`, contrato único con
`RetentionIntentValidator`), se emite DENTRO de la misma unidad de trabajo de la confirmación:
documento confirmado + CxP creada con la retención aplicada + `RetentionDocument` emitido, en la misma
transacción. Si falla el núcleo operativo/tributario (elegibilidad, punto de emisión, saldo de CxP),
falla toda la confirmación y el documento sigue en borrador. Sin intención, la confirmación es
exactamente la de siempre. No existe emisión posterior sobre un documento ya confirmado
(`IssueRetentionCommand` y `POST /purchases/{id}/retention` fueron retirados).

| | Gastos | Compras |
|---|---|---|
| Vista previa (borrador) | `GET /expenses/{id}/retention-eligibility` — elegibilidad; montos los escribe el usuario | `GET /purchases/{id}/retention-preview` (`CalculateRetentionHandler`) — misma `IRetentionEligibilityService` sobre las mismas bases que la emisión (`PurchaseRetentionSource`: IVA total / suma de bases imponibles) + `RetentionCalculator` para los montos propuestos (precargados, no editables). Solo sobre borradores |
| Emisión | `RetentionIntent` en `ConfirmExpenseDocumentCommand`/`CreateConfirmedExpenseCommand` | `RetentionIntent` en `ConfirmPurchaseCommand` (`POST /purchases/{id}/confirm`, campo `retention`) |
| Orden de efectos | confirmar gasto → emitir retención → CxP staged con `ApplyRetention` → `SaveChanges` del núcleo | precondiciones → recalcular impuestos → `Confirm` (congela costos) → cronograma → inventario/Kardex → CxP staged → **emitir retención + `ApplyRetention` (paso 4b)** → PVP → comunicación → persistencia del núcleo |
| Concurrencia | `xmin` del gasto + índice 1:1 | `xmin` de la compra + índice único de CxP por origen + índice 1:1 (sin lock nuevo) |
| Anular | Solo anulando el gasto (cascada `RetentionCanceller`) | Solo anulando la compra (cascada `RetentionCanceller`) |
| Permisos | `expenses.documents.confirm` | `purchases.update` (confirmar) / `purchases.view` (vista previa); ningún permiso de Gastos |

Integración contable de emisión y anulación: [Accounting](./accounting.md#10-integración-y-matriz-de-atomicidad).

## Estados

Retención: `Draft` (solo en memoria, dentro de la emisión) → `Issued` (nace, recibe número "07",
aplica a la CxP) → `Cancelled`. `Cancelled` es terminal: no hay reemisión ni reemplazo, y una retención
anulada no se registra ante el SRI.

Solicitud de anulación: `PendingSubmission` (registrada, aún no presentada en SRI en Línea) →
`PendingSriResolution` (presentada; se consulta el SRI) → `Accepted` (el SRI informó ANULADO) o
`Abandoned` (desistida). `Rejected` y `Expired` son valores persistidos reservados, sin transición
operativa. El comprobante electrónico conserva sus propios estados (`AnnulmentPending`, `Cancelled`,
etc.) en ElectronicDocuments.

## Registro electrónico

- **Transmisión automática:** confirmar Compra/Gasto con retención inicia su transmisión DESPUÉS del
  commit, vía `IRetentionElectronicTransmission.StartAsync` → `IElectronicDocumentIssuer.RegisterAsync`
  (único pipeline). `RetentionElectronicRecoveryJob` (cada minuto) retoma retenciones `Issued` sin
  comprobante o con uno en `Draft` (gracia de 2 min). Ambos entran por el mismo `StartAsync`; un solo
  comprobante por origen (`uq_electronic_document_source`). Desde que existe el documento,
  ElectronicDocuments posee su recuperación. `POST /retentions/{id}/electronic/register` queda solo
  como recuperación (`electronic-documents.retry` + permiso de acción del origen).
- **Gate SSOT:** `IElectronicDocumentSourceLifecycleGuard` (resuelto por `SourceModule`; Retentions =
  solo `Issued`) dentro de `ElectronicDocumentIssuer`: antes de registrar, de generar XML, de reactivar
  y de cada consulta externa. Jobs, controllers y handlers no repiten la regla. Un origen sin guard
  (Ventas/NC) conserva el comportamiento v1.0.
- **Despacho:** para orígenes con guard, `XmlGenerated→Signed→Dispatching` se persisten en una
  transacción corta bajo `SELECT … FOR UPDATE` de la retención (revalidando `Issued`); la llamada SOAP
  ocurre después del commit. `Dispatching`, `Signed` histórico y `Received` nunca se reenvían: solo se
  consulta la autorización; una respuesta no concluyente deja el estado intacto (estado compacto
  "Requiere conciliación").
- **XML/RIDE:** autorizados por el origen, server-side (`IRetentionSourceAccess`): Compra →
  `purchases.view`, Gasto → `expenses.documents.view`; sin acceso → 404.
  - `GET /retentions/{id}/electronic/xml` usa, si `ElectronicDocument` está `Authorized`,
    exclusivamente el `comprobante` devuelto por el SRI, conservado en `AuthorizedXmlPath` (incluida
    su firma), mediante `IElectronicDocumentInternalReader`. No lo regenera ni lo reserializa. Sin
    autorización conserva la vista previa generada, que no se presenta como evidencia autorizada.
  - El parámetro opcional `variant=Draft|Signed|Authorized` selecciona la variante almacenada exacta.
    Si falta su ruta o archivo devuelve 404, sin sustituirla por otra variante ni regenerarla; lo mismo
    aplica a la descarga automática y al RIDE de una retención `Authorized` sin archivo fiscal.
  - `GET /retentions/{id}/ride/pdf` usa ese mismo XML fiscal para una retención `Authorized` y recibe
    por separado `ElectronicDocument.AuthorizationDate` (UTC oficial). El servicio RIDE conserva el
    parser existente y compone la fecha fuera de él, con `CompanyTimeZone` en `Company.Timezone`,
    segundos incluidos. Una retención sin autorización conserva su vista previa sin fecha inventada.
    Solo lectura: sin firma, transmisión, escrituras ni caché nuevos.

## Anulación

Una sola semántica para todo origen: la retención forma parte de la confirmación de su documento
origen, así que solo se anula como consecuencia de anular ese origen
(`CancelPurchaseHandler`/`CancelExpenseDocumentHandler` → `RetentionCanceller`: anula la retención,
`ReverseRetention` en la CxP exactamente una vez, bloquea si la CxP tiene pagos, todo en la transacción
operativa de anulación del origen). Corregir una retención = anular el documento origen y registrarlo
de nuevo. No existe anulación aislada (`CancelRetentionCommand` y
`POST /purchases/{id}/retention/{rid}/cancel` fueron retirados); el gate
`RetentionCancellationLifecycleTests` impide reintroducirla. Concurrencia: la anulación del origen
serializa (Compras: Lock A + `xmin`; Gastos: `xmin`) y un reintento sobre el origen ya anulado se
rechaza sin segundo reverso.

`RetentionCanceller` consulta `IElectronicDocumentSourceCancellation` (mismo lock). Sin intento
externo (sin comprobante, `Draft`, `Failed`, `DeadLetter` de un fallo previo a la firma) → se permite
y el comprobante queda `Discarded` en el mismo `SaveChanges`.
`Signed`/`Dispatching`/`Sent`/`Received`/`DeadLetter` de envío → 422 `ELECTRONIC_DOCUMENT_IN_PROCESS`.
`Authorized` → 422 `ELECTRONIC_DOCUMENT_REQUIRES_SRI_ANNULMENT`. En ambos bloqueos no hay `Cancelled`
ni reverso de CxP, asientos o Kardex. Con `requestSriAnnulment: true` el `Authorized` inicia la
anulación asistida.

### Anulación ante el SRI de una retención autorizada

No existe WS para SOLICITAR la anulación (solicitud asistida en SRI en Línea); ConsultaComprobante
(Ficha Técnica v2.34 §8) existe para CONSULTARLA, y el SRI es la fuente de verdad del estado fiscal
(AUTORIZADO / PENDIENTE DE ANULAR / ANULADO). Se preserva ADR-036 §24–§25.

- `CancelPurchase`/`CancelExpense` con `requestSriAnnulment` crea una `RetentionAnnulmentRequest`
  (a lo sumo una abierta por retención). El comprobante pasa a `AnnulmentPending` y la CxP queda
  retenida; el origen sigue Confirmed y no hay reversos.
- "Ya presenté la solicitud" (`/retentions/annulments/{id}/submission`) registra la presentación
  —fecha no anterior a la emisión de la retención, referencia y notas opcionales— y verifica enseguida;
  luego verifica a demanda (`…/sri-verification`) y por polling (`RetentionElectronicRecoveryJob`,
  intervalo 30 min por solicitud).
- Consulta tipada `ISriDocumentStatusQuery` sobre el mismo `SriSoapClient` (no hay segundo cliente
  SOAP). El resultado técnico (`SriStatusQueryOutcome`) es distinto del estado fiscal
  (`SriFiscalStatus`). Siempre se consulta sin transacción y se aplica bajo el lock de la retención.
- ANULADO informado por el SRI: solicitud `Accepted` con evidencia técnica, y comprobante →
  `Cancelled` (`ConfirmExternalAnnulment`, el único camino). Después, `FinalizeAsync` anula el origen
  por su flujo oficial (`IRetentionOriginCancellation`) exactamente una vez.
- AUTORIZADO / PENDIENTE DE ANULAR / NO AUTORIZADO / consulta fallida: sin cambio fiscal ni reversos.
  El usuario **nunca** declara ANULADO: no existe resolución manual.
- CxP retenida: la regla vive en `AccountsPayable` (pagos, créditos de proveedor, notas de crédito y
  devoluciones → 422 `RETENTION_ANNULMENT_PENDING`).
- Plazo ordinario: política versionada GLOBAL por fecha de emisión; detalle en
  [Compras](./purchases.md#5-anulación-confirmed--cancelled). Sin calendario oficial, es informativo.

## Verificación fiscal de la anulación ante el SRI

Contrato vigente de consulta; sin segundo cliente SOAP ni resolución manual.

### Contrato oficial (Ficha Técnica Comprobantes Electrónicos Esquema Offline v2.34, julio 2026, §8; idéntico en v2.32)

| Elemento | Valor |
|---|---|
| WSDL pruebas | `https://celcer.sri.gob.ec/comprobantes-electronicos-ws/ConsultaComprobante?wsdl` |
| WSDL producción | `https://cel.sri.gob.ec/comprobantes-electronicos-ws/ConsultaComprobante?wsdl` |
| Namespace | `http://ec.gob.sri.ws.consultas` |
| Operación | `consultarEstadoAutorizacionComprobante(claveAcceso: String)` → `EstadoAutorizacionComprobante` (`RespuestaConsultaComprobante`) |
| Respuesta exitosa | `claveAcceso`, `mensajes`, `estadoAutorizacion`, `tipoComprobante`, `rucEmisor`, `fechaAutorizacion` (con offset, p.ej. `2024-12-12T10:49:37-05:00`) |
| Estados (§8.4) | `AUTORIZADO`, `NO AUTORIZADO`, `PENDIENTE DE ANULAR`, `ANULADO` |
| Respuesta de error | `estadoConsulta = RECHAZADA` + `mensaje` con `identificador = 99` ("ERROR AL CONSULTAR DATOS DEL SERVICIO WEB"); casos documentados: fecha de emisión fuera del rango permitido, y "No existen datos para los parámetros ingresados" |

La prosa de la ficha llama "estadoAutorizacion = RECHAZADA" al caso de error, pero sus ejemplos XML
usan `estadoConsulta`. El cliente trata `RECHAZADA` en cualquiera de los dos elementos como
**consulta rechazada**, nunca como estado fiscal. La ficha **no** documenta un WS para solicitar la anulación.

### Abstracción (sin duplicar SOAP)

- **`ISriDocumentStatusQuery`** (Application, `Common/Interfaces/SRI`) → `SriDocumentStatusResult`.
  Es el SSOT tipado del estado fiscal.
- Implementación: `SriDocumentStatusQuery` (Infrastructure). Es un adaptador sobre el **mismo**
  `SriSoapClient` de recepción y autorización: comparte HTTP, reintentos, SOAP Fault, parsing de
  `<mensajes>` y `SriSettings.WsdlUrl`. `QueryDocumentStatusAsync` agrega solo el envelope y el parser.
  El endpoint se deriva del `WsdlUrl` de Recepción de la empresa (mismo ambiente celcer/cel). Si el
  `WsdlUrl` no apunta a `RecepcionComprobantesOffline`, la consulta devuelve `Unavailable` y no se
  postea a ningún otro servicio.
- `PostSoapAsync` se generalizó internamente (`PostSoapCoreAsync`) para distinguir timeout de red
  caída. Recepción y autorización no cambian.
- La consulta respeta el interruptor de emisión por empresa: deshabilitada, no se consulta ni se
  registra la consulta ([Backend](../architecture/backend.md#límites-y-finalización)).

### Estados tipados (Domain, `ElectronicDocuments/Enums`)

| `SriStatusQueryOutcome` (técnico) | `SriFiscalStatus` (fiscal, solo con `Success`) |
|---|---|
| `Success`, `Rejected` (RECHAZADA / 99), `Timeout`, `Unavailable` (red, HTTP, SOAP Fault, sin configuración), `Unknown` (no XML, literal no oficial, otra clave de acceso) | `Authorized`, `NotAuthorized`, `PendingAnnulment`, `Annulled`; `Unknown` si la consulta no fue exitosa |

Invariantes, aplicadas por cliente, servicio y dominio:
- una consulta no exitosa **nunca** trae estado fiscal;
- `RECHAZADA` **nunca** se mapea a `NotAuthorized`;
- un timeout **nunca** es `Annulled`.

### Flujo

1. **Solicitar:** crear la solicitud asistida por el flujo del origen, sin reversos locales ni envío
   automático de anulación a SRI.
2. **"Ya presenté la solicitud"** (`POST /retentions/annulments/{id}/submission`): registra la
   presentación y **consulta enseguida** ConsultaComprobante. Si la verificación no se puede aplicar,
   la presentación queda registrada igual y la respuesta informa `RETENTION_ANNULMENT_SRI_VERIFICATION_FAILED`.
3. **Verificar** (`IRetentionAnnulmentService.VerifyWithSriAsync`,
   `POST /retentions/annulments/{id}/sri-verification`, sin body). Solo con la solicitud `PendingSriResolution`.
   - La consulta SOAP corre **sin transacción ni lock**.
   - Después se toma el lock de la retención, se relee la solicitud y, si sigue pendiente, se registra
     la consulta (`RecordSriCheck`: fecha, resultado, estado fiscal, literal crudo, contador).
   - La consulta se audita (`SriChecked`) **solo cuando cambia lo informado**, para que el polling no
     inunde la auditoría.

| SRI informa | Efecto | Código (200) |
|---|---|---|
| `AUTORIZADO` | Sigue vigente: sin finalización, sin reversos. El usuario puede **desistir** | `RETENTION_ANNULMENT_SRI_STILL_AUTHORIZED` — "El SRI todavía mantiene vigente el comprobante" |
| `PENDIENTE DE ANULAR` | Comprobante `AnnulmentPending`, retención `Issued`, origen `Confirmed`, CxP retenida; se re-consulta | `RETENTION_ANNULMENT_SRI_PENDING` — "Pendiente de anulación en SRI" |
| `ANULADO` | `AcceptSriAnnulment` (solo si la última consulta registrada es ese ANULADO). Evidencia: fecha de verificación (empresa), referencia `ConsultaComprobante ANULADO <UTC>` y respuesta SOAP cruda (`sri_annulment_evidence`). Comprobante `Cancelled`. Solicitud `Accepted`. Después, **fuera de la transacción**, la finalización idempotente existente (`FinalizeAsync`), una vez | `RETENTION_ANNULMENT_FINALIZED` (o `…_FINALIZATION_PENDING`) |
| `NO AUTORIZADO` | **Sin acción automática** — Decision Required | `RETENTION_ANNULMENT_SRI_NOT_AUTHORIZED` |
| Rechazada (99) / timeout / red / desconocido | Solo se registra el fallo técnico; sin cambio fiscal ni finalización | `RETENTION_ANNULMENT_SRI_VERIFICATION_FAILED` — "No fue posible verificar el estado en SRI" |

4. **Sin resolución manual de ANULADO.** No existen `ResolveRetentionAnnulmentCommand`,
   `POST …/resolution`, `RetentionAnnulmentResult`, `RetentionAnnulmentRequest.Resolve` y el modal de
   resolución. No queda contingencia manual (preferencia del ticket: no tener fallback hasta
   justificarlo con un caso real). Si se justifica, deberá ser un flujo separado, con permiso fuerte y
   evidencia, y con su propio ADR. El dominio impide aceptar sin un ANULADO consultado.

### Desistimiento

`RetentionAnnulmentRequest.CanBeAbandoned` es la regla única para el agregado y para la UI
(`canAbandon` en el DTO). Permite desistir (`POST /retentions/annulments/{id}/abandon`, motivo obligatorio):
- antes de presentar; o
- ya presentada, **solo** si la última consulta exitosa informa **AUTORIZADO** (el SRI no anuló;
  p.ej. el receptor no aceptó).

Con PENDIENTE DE ANULAR, NO AUTORIZADO o sin una consulta exitosa no se puede, porque el SRI todavía
podría anularlo. Desistir revierte el comprobante a `Authorized` y libera la CxP en una única
transacción; es idempotente sobre una solicitud ya desistida.

### Límites y finalización

NO AUTORIZADO sobre un comprobante previamente autorizado no causa reversos ni finalización
automática; no se inventa una decisión fiscal. Una consulta no exitosa no confirma ANULADO.
Rejected/Expired no tienen transición operativa en este flujo. El polling, lotes y ownership de
recuperación se definen solo en [Background Processing](../architecture/backend.md#background-processing),
no en una política paralela de Retentions. `FinalizeAsync` usa el flujo oficial del origen, idempotente.
Después del commit, `IAccountingPostingDispatcher.DispatchPendingAsync` da el intento inicial a sus
reversos antes de marcar la finalización; un fallo contable conserva la obligación Failed sin revertir
la anulación ni generar reintento contable automático. Contrato: [Accounting](./accounting.md).
El resultado (marcador con su auditoría, o fallo) se guarda en una transacción corta bajo el bloqueo de la
retención y tras releer la solicitud: si otro proceso ya la finalizó, responde ese éxito sin registrar un fallo.
Si la anulación del origen falla tras un ANULADO, `POST /retentions/annulments/{id}/finalization` la
reintenta: solo con la solicitud `Accepted`, idempotente, y un nuevo fallo responde 200
`RETENTION_ANNULMENT_FINALIZATION_PENDING` para otro reintento.

## Permisos, implementación responsable y referencias API

Las rutas orientan; contratos Application/controllers y OpenAPI son la autoridad de payloads y
respuestas ([registro API](../integration/contracts.md)). Las acciones sobre solicitudes de anulación
exigen el permiso de anular el origen (`purchases.update` / `expenses.documents.cancel`); XML y RIDE,
el de lectura del origen.

| API | Responsable |
|---|---|
| `GET /api/v1/retentions/{id}/electronic/xml`, `GET …/{id}/ride/pdf`; `POST …/{id}/electronic/register` (`electronic-documents.retry` + acción del origen) | [RetentionsController](../../backend/src/ERP.API/Controllers/RetentionsController.cs), [RetentionSourceAccess](../../backend/src/ERP.Application/Modules/Retentions/Services/RetentionSourceAccess.cs), [RetentionElectronicTransmission](../../backend/src/ERP.Application/Modules/Retentions/Services/RetentionElectronicTransmission.cs) |
| `POST /api/v1/retentions/annulments/{requestId}/submission`, `sri-verification`, `abandon`, `finalization` | [RetentionAnnulmentService](../../backend/src/ERP.Application/Modules/Retentions/Services/RetentionAnnulmentService.cs), [RetentionAnnulmentUseCases](../../backend/src/ERP.Application/Modules/Retentions/UseCases/RetentionAnnulmentUseCases.cs) |
| Emisión, elegibilidad y anulación en cascada | [RetentionIssuer](../../backend/src/ERP.Application/Modules/Retentions/Services/RetentionIssuer.cs), [RetentionEligibilityService](../../backend/src/ERP.Application/Modules/Retentions/Services/RetentionEligibilityService.cs), [RetentionCanceller](../../backend/src/ERP.Application/Modules/Retentions/Services/RetentionCanceller.cs) |
| `…/business-partners/{bpId}/retention-defaults`: GET (`masterdata.businesspartners.view`), POST y PATCH (`masterdata.businesspartners.configure-company`) | [SupplierRetentionDefaultsController](../../backend/src/ERP.API/Controllers/SupplierRetentionDefaultsController.cs) |

## Evidencias y limitaciones

Cobertura existente: [RetentionsControllerTests](../../backend/src/ERP.API.Tests/Retentions/RetentionsControllerTests.cs),
[PurchasesControllerRetentionTests](../../backend/src/ERP.API.Tests/Purchases/PurchasesControllerRetentionTests.cs),
[RetentionEligibilityServiceTests](../../backend/src/ERP.Application.Tests/Retentions/RetentionEligibilityServiceTests.cs),
[RetentionCancellationLifecycleTests](../../backend/src/ERP.Architecture.Tests/RetentionCancellationLifecycleTests.cs).
Evidencia de Compras con retención: [R2](../evidence/r2-purchases-inventory-e2e-01/README.md).
Estado, gates y riesgos: [STATUS](../../STATUS.md). Cada evidencia conserva su alcance y fecha.

No existen emisión posterior a la confirmación, anulación aislada, reemisión de una retención
anulada ni resolución manual de ANULADO. La anulación ante el SRI se solicita fuera del ERP (SRI en
Línea). NO AUTORIZADO sobre un comprobante autorizado queda sin acción automática.
