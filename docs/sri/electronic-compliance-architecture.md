# SRI — Arquitectura de cumplimiento electrónico

Arquitectura implementada de ElectronicDocuments para 01/04/07. Decisiones, fundamento y restricciones:
[ADR-038](../decisions/ADR-038-sri-electronic-compliance-architecture.md), sin sustituir los cierres de ADR-023,
ADR-024, ADR-025, ADR-031 y ADR-036. Cumplimiento, evidencias y limitaciones fiscales:
[SRI 2.34](sri-2.34-compliance-closure.md). Entrega y producción: [STATUS](../../STATUS.md).

## A. Mapa de la arquitectura actual

```text
Origen comercial → provider del tipo → modelo fiscal
  → supplier / orquestador → composer de infoAdicional → builder del tipo
  → validación XSD → firma PKCS#12/XAdES-BES → XML almacenado
  → recepción SOAP → autorización SOAP → estado y auditoría PostgreSQL
  → XML autorizado → RIDE / evento para Communications
```

`ElectronicDocumentIssuer` es el único pipeline fiscal; `ElectronicDocument` controla las transiciones.
Los servicios de firma, recepción, autorización y almacenamiento se resuelven por sus interfaces existentes.
No existe un segundo SRI Core. El secuencial lo captura el origen; el provider lo extrae del número confirmado.
El pipeline no crea una segunda numeración.

| Tipo | Provider | Builder / XSD efectivo | Orquestador |
|---|---|---|---|
| Factura 01 | `SalesInvoiceElectronicDocumentDataProvider` | `InvoiceXmlBuilder`, 1.1.0 | `CommercialElectronicDocumentXmlSupplier` |
| Nota de crédito 04 | `SalesReturnCreditNoteDataProvider` | `CreditNoteXmlBuilder`, 1.1.0 | `CommercialElectronicDocumentXmlSupplier` |
| Retención 07 | `RetentionElectronicDocumentDataProvider` | `RetentionXmlBuilder`, 1.0.0 | `RetentionElectronicDocumentXmlService`, vía supplier de retenciones |

Los guards de Sales y Retentions revalidan el origen bajo sus locks. La anulación de retenciones conserva
su ciclo propio de ADR-036. Las plantillas y parsers RIDE son específicos por tipo; no se igualan sus cuerpos.

## D. Modelo fiscal canónico

El modelo comercial es `ElectronicDocumentData`; retenciones usa `RetentionElectronicDocumentData`.
Comparten `ElectronicDocumentEmissionContext`, `ElectronicDocumentIssuerData` y
`ElectronicDocumentAdditionalField`. La clave viaja en `ElectronicDocumentXml`.
Los cuerpos son tipados: la retención no se representa como una factura sin detalles.
No se agrega un sobre genérico ni propiedades sectoriales especulativas.

## E. Source providers (Fiscal Source Adapters)

Cada provider carga el origen y sus snapshots dentro del tenant/empresa, valida los datos necesarios,
resuelve representaciones fiscales por fecha de negocio y transcribe importes sin recalcularlos.
Aporta los campos propios del documento; los normativos los compone ElectronicDocuments.
No firma, no interpreta SOAP, no obtiene secuenciales ni lee `SystemProviderSettings`.

## F. Especificación SRI y versionado

La Ficha Técnica 2.34 y la versión XML de cada tipo son conceptos distintos.
`ElectronicDocument.XmlVersion` y `SchemaVersion` se persisten al generar el XML.
Los builders y validadores efectivos usan 1.1.0/1.1.0/1.0.0 para 01/04/07.
`manifest.json` es el índice de recursos: `Retention.activeVersion = null` es informativo y
no impide validar ni emitir 07. No existe `ElectronicDocument.SpecificationVersion` ni
`SriTechnicalSpecification.Current` en el código vigente; el diseño de ADR-038 D10 requiere
una actuación futura autorizada y no constituye una funcionalidad V1 faltante.

El XML firmado/autorizado almacenado es la evidencia definitiva. Las versiones no autorizan
regenerarlo ni reinterpretarlo. El timeline de `ElectronicDocumentAudit` acredita las etapas;
los `Draft`/`Failed` regenerables se evalúan contra su fecha de emisión (ADR-034 y ADR-038 D11).

## G. Catálogos globales

Gobierno y fundamento: [ADR-037](../decisions/ADR-037-sri-global-catalog-governance.md).
Definición vigente: [GLOBAL](../architecture/architecture.md#global-immutable-schema-global).
El concepto del snapshot pasa por el resolver del catálogo con fecha de negocio; el builder
transcribe la representación oficial. No se mantienen mappings fiscales paralelos.
`ISriTaxCategoryCodeResolver` en los builders comerciales resuelve constantes estructurales.

## H. Perfil fiscal del emisor

`Company` es el propietario del perfil fiscal. `ElectronicDocumentIssuerProjection.From(company,
matrixAddress, issueDate)` es la proyección única usada por los providers de 01/04/07.
Incluye identidad, régimen, contabilidad, contribuyente especial y designaciones por resolución.
`SriSettings` aporta ambiente y tipo de emisión. `InfoTributariaXmlBuilder` escribe el bloque común.

Las designaciones se evalúan contra la fecha de emisión. Número y vigencia deben estar ambos o ninguno;
no se deducen de `WithholdsRenta`, `WithholdsVat` o `SpecialTaxpayerNo`. R21/R22/R23, sus formatos,
Readiness y asuntos externos están en el [cumplimiento SRI](sri-2.34-compliance-closure.md).
La leyenda RIMPE está centralizada en la proyección. RIMPE Negocio Popular se bloquea antes del
secuencial por la incompatibilidad oficial ficha/XSD; no se sustituye la leyenda ni se relaja el esquema.

## I. AdditionalInfo — arquitectura

`ElectronicDocumentAdditionalInfoComposer` combina los contributors aplicables y los campos del provider.
`SystemProviderRucAdditionalInfoContributor` aporta Anexo 26; `LargeTaxpayerAdditionalInfoContributor`
aporta Anexo 24 desde el emisor proyectado. El builder recibe la colección final.

### I.3 Reglas de composición (única implementación)

| # | Regla | Comportamiento |
|---|---|---|
| R1 | Una sola composición | Solo el composer produce la lista final; providers aportan `sourceFields`, builders transcriben |
| R2 | Orden determinístico | Contributors normativos/sectoriales por `Order` ascendente (empate → `Id` ordinal), luego `sourceFields` en el orden del provider |
| R3 | Nombres únicos | Comparación sin distinguir mayúsculas y con `Trim`. Un nombre producido por un contributor es **reservado**: si un `sourceField` lo repite → fallo (un campo de usuario nunca suplanta un campo normativo). Duplicados entre contributors → fallo |
| R4 | Longitud | Nombre y valor: 1..300 (XSD `nombre`/`campoAdicional`), sin aceptar valores vacíos o solo espacios. Sin truncado silencioso: fuera de rango → fallo. Si "Observación" debe truncarse, lo decide Ventas en su provider, no el composer |
| R5 | Límite | ≤ 15 campos en total (incluye los normativos). Exceso → fallo. Los builders conservan su chequeo como defensa |
| R6 | Fail-closed | Un contributor que determina que su campo es **obligatorio** y no puede producirlo devuelve `Failure` → no hay XML → ED `Failed` (pre-firma, reintentable) con código propio |
| R7 | Trazabilidad | El composer registra (log estructurado) `Id` del contributor por campo emitido. No se persiste: la evidencia es el XML firmado/autorizado (D11) |
| R8 | Pureza | Mismo contexto → mismo resultado (sin reloj, sin aleatoriedad). Vista previa y pipeline producen el mismo `infoAdicional` |
| R9 | Errores | Códigos estables (p. ej. `ELECTRONIC_DOCUMENT_ADDITIONAL_INFO_INVALID`, `SRI_SYSTEM_PROVIDER_RUC_NOT_CONFIGURED`), mapeados como validación (422) por ADR-027 |

### I.4 Punto de invocación

Los dos orquestadores son `CommercialElectronicDocumentXmlSupplier.BuildXmlAsync` (01/04) y
`RetentionElectronicDocumentXmlService.GenerateXmlAsync` (07, pipeline y vistas previas XML/RIDE).
Ambos ejecutan provider → composer → modelo con `AdditionalInfo` compuesta → builder.
Los providers, builders y RIDE no consultan la configuración del proveedor del sistema.

## J. Integración con SystemProviderSettings

- **Fuente:** `SystemProviderSettings` es la SSOT global del proveedor del sistema (singleton `Id=1`, esquema
  sin `TenantId`/`CompanyId`, editable solo con la policy `PlatformAdmin` desde admin-core). **No se mueve a
  Tenant/Company.** Es configuración de la instancia del ERP Core, no de ZH Platform: funciona sin Platform.
- **Consumo:** solo por `SystemProviderRucAdditionalInfoContributor` (Application/ElectronicDocuments), vía
  `ISystemProviderSettingsRepository.GetAsync`. Ningún provider, builder, módulo de negocio ni RIDE lo lee.
- La frontera emisor ↔ proveedor de `frozen-infrastructure.md` sigue vigente: `ruc`/`razonSocial` de
  `infoTributaria` vienen solo de `Company`.

**Base normativa (DA-1, confirmada 2026-10-02 por el responsable funcional):**

| Dato | Valor |
|---|---|
| Resolución | NAC-DGERCGC26-00000027 |
| Publicación | 28/07/2026, Quinto Suplemento del Registro Oficial No. 335 |
| Obligación | Los emisores que usan sistemas de facturación suministrados por terceros incorporan el `RUC Proveedor` en sus comprobantes |
| Plazo | El SRI indica **60 días hábiles** desde la publicación |
| Formato | Ficha Técnica 2.34, Anexo 26 (p. 135): `<campoAdicional nombre="RUC Proveedor">RUC</campoAdicional>`, alfanumérico ≤ 300 |

La implementación está terminada. Se conservan como obligación administrativa de ZH Technologies
([clasificación](sri-2.34-compliance-closure.md#9-clasificación-de-los-asuntos-externos-2026-12-19)) dos datos que no cambian el diseño:
- la confirmación de que ZH Technologies completó su registro como proveedor y figura en el listado
  correspondiente;
- la fecha legal exacta que se registrará en `EffectiveDate`. **No** se calcula en código ni se hardcodea: los
  60 días hábiles dependen del calendario oficial y la fecha se configura cuando esté confirmada.

**Regla definitiva (DA-2): `EffectiveDate` es la fecha de aplicabilidad fiscal del requisito.**

`EffectiveDate` no es informativa: decide si el requisito aplica a un documento. Antes de esa fecha el campo no
se emite nunca; desde esa fecha es obligatorio y `Enabled` pasa a ser una precondición de emisión, no un
interruptor de omisión. No existe "incorporación anticipada" en la semántica productiva.

| # | `EffectiveDate` | `IssueDate` | `Enabled` | `Ruc` | Resultado |
|---|---|---|---|---|---|
| 1 | `null` (o sin fila) | — | `false` (o sin fila) | — | Sin campo: requisito aún no activado en esta instalación |
| 2 | `null` | — | `true` | — | **Fallo** `SRI_SYSTEM_PROVIDER_RUC_NOT_CONFIGURED`: configuración incompleta |
| 3 | configurada | `IssueDate < EffectiveDate` | cualquiera | — | Sin campo (no se evalúan `Enabled` ni `Ruc`) |
| 4a | configurada | `IssueDate ≥ EffectiveDate` | `true` | válido | Campo `RUC Proveedor = Ruc` |
| 4b | configurada | `IssueDate ≥ EffectiveDate` | `false` | — | **Fallo** `SRI_SYSTEM_PROVIDER_RUC_NOT_CONFIGURED` |
| 4c | configurada | `IssueDate ≥ EffectiveDate` | `true` | ausente o inválido | **Fallo** `SRI_SYSTEM_PROVIDER_RUC_NOT_CONFIGURED` |

Un fallo es fail-closed: el composer devuelve `Failure`, **no se genera XML**, el ED queda `Failed` (pre-firma,
reintentable cuando se corrija la configuración) y el Monitor muestra el código y el motivo. Nunca se emite un
comprobante exigible sin el campo.

Reglas complementarias:
- La comparación usa exclusivamente la `IssueDate` de negocio del documento (ADR-034), nunca `DateTime.Now`,
  `DateTime.UtcNow` ni el reloj de la empresa. El mismo documento produce siempre el mismo resultado: vista
  previa, pipeline y regeneración de un `Draft`/`Failed` coinciden.
- Los documentos `Signed`/`Authorized` (y los ya transmitidos) **nunca se regeneran** para agregar el campo
  (ADR-037 D12 / ADR-038 D11). Solo `Draft`/`Failed` aplican la regla al regenerarse, según su `IssueDate`.
- `EffectiveDate` es configuración de instancia (`SystemProviderSettings`). Se carga con la fecha legal
  confirmada; **nunca** se calcula (p. ej. sumando 60 días hábiles) ni se hardcodea en código.
- `Ruc` válido = no vacío, 13 dígitos numéricos, igual que el invariante de `SystemProviderSettings.Configure`. El
  contributor lo verifica igual, sin confiar en el invariante.
- `Configure` exige además razón social y CIIU para habilitar. Si en la fecha exigible faltan, no se puede
  habilitar y la emisión falla cerrado (4b): es el comportamiento buscado.
- **Pruebas en `celcer`:** se configura en la instancia de pruebas una `EffectiveDate` igual o anterior a la
  `IssueDate` de los comprobantes de prueba, con `Enabled = true` y el RUC de ZH. No se agregan flags, ambientes
  especiales ni lógica de "emisión anticipada".
- **Condición operativa:** una configuración `Enabled = true` sin `EffectiveDate` bloquea la emisión de todas
  las empresas de la instancia. Verificar la configuración de cada instalación antes del despliegue; cualquier
  cambio de datos requiere la autorización correspondiente.
- **Riesgo residual (operativo, no de código):** en la fila 1 el campo se omite, porque el sistema no conoce la
  fecha legal y no puede inventarla. Mitigación: registrar `EffectiveDate` y `Enabled = true` en cuanto se
  confirme la fecha oficial, como condición de producción.
- Nombre exacto: `RUC Proveedor` (Ficha 2.34, Anexo 26, p. 135). Constante estructural citada en Domain
  (`SriCatalogs/Constants`), no un literal en el contributor.

---

## K. XML builders

Se conservan los tres builders específicos y los XSD embebidos. El preflight es obligatorio y
fail-closed. Firma, SOAP, algoritmos de clave y estados pertenecen a la infraestructura protegida:
[ElectronicDocuments](../architecture/frozen-infrastructure.md#electronicdocuments-v10-facturación-electrónica-sri).
Los límites de tamaño y la incertidumbre de la unidad se registran en [cumplimiento §5](sri-2.34-compliance-closure.md#5-limitaciones-externas-y-puntos-blocked).

## L. SRI Gateway

`SriSoapClient` es el único cliente SOAP. `SriReceptionClient` e `SriAuthorizationClient` implementan
`ISriReceptionClient` e `ISriAuthorizationClient`; `SriDocumentStatusQuery` implementa
`ISriDocumentStatusQuery`. Recepción y Autorización se orquestan por servicios de ElectronicDocuments.
ConsultaComprobante separa `SriStatusQueryOutcome` técnico de `SriFiscalStatus` fiscal.
`RetentionAnnulmentService` consume la consulta de estado directamente; la evolución del servicio por empresa
prevista en ADR-038 no está implementada y no autoriza modificar esta infraestructura CLOSED.

## M. Semántica de estado y de errores SRI

Contrato operativo único: [Backend — límites y finalización](../architecture/backend.md#límites-y-finalización).
Trazabilidad de los requisitos R10–R14/R32: [cumplimiento SRI](sri-2.34-compliance-closure.md).
Se conservan las distinciones entre estado fiscal, respuesta técnica y mensajes estructurados `SriMessage`.
Timeout, consulta no exitosa y RECHAZADA 99 no acreditan un rechazo fiscal ni autorizan otra clave.
El código 45 distingue colisión inicial de retransmisión; no se reduce a «siempre consultar».
La interpretación tipada transversal y la clasificación de catálogo de ADR-038 D12 son evolución futura,
sin nueva autorización ni segundo intérprete en los módulos de negocio.

## N. Frontera de recovery

`ElectronicDocumentRetryJob` descubre candidatos cross-tenant por ids y ejecuta un `JobExecutionContext`
por candidato. La política y el issuer mantienen la ventana de 24 h desde evidencia de RECIBIDA;
sin evidencia de recepción no existe plazo calculable ni reenvío automático por incertidumbre.
`SalesElectronicDocumentRecovery` recupera orígenes confirmados sin ED (facturas y NC), con alcance
create-only; `RetentionElectronicRecoveryJob` atiende orígenes de retención y su flujo propio.
El Monitor permite reconsulta y evidencia; no autoriza fiscalmente por declaración.
La retransmisión corregida 01/04/07 está implementada y aceptada dentro del alcance R12.
No se duplica el ciclo fiscal en los jobs de origen.

## O. Frontera de Communications

`ElectronicDocumentAuthorizedEvent` alimenta un handler genérico de Communications y contributors
Sales (01/04) y Retentions (07). Dentro de la transacción se inserta idempotentemente el outbox;
XML autorizado y RIDE se resuelven al enviar. La reconciliación recupera comunicaciones ausentes.
ElectronicDocuments no implementa SMTP ni reintentos de entrega; Communications no genera XML
ni modifica estados fiscales, firma o SOAP. Contrato:
[Communications](../integration/communications.md).

## P. Extensiones sectoriales

El mecanismo aprobado en ADR-038 D15 usa contributors de `infoAdicional`, datos estándar de línea
o cuerpos tipados opcionales, con política explícita de aplicabilidad. Ningún campo sectorial
se hace obligatorio universalmente. Límites sectoriales y tipos 03/05/06:
[cumplimiento](sri-2.34-compliance-closure.md) y [ROADMAP](../roadmap.md).

## Q. Tipos documentales futuros (03, 05, 06)

No son capacidades operativas V1. Sus XSD y valores del enum no acreditan implementación.
Su incorporación exige alcance propio y autorización sobre componentes protegidos; reutiliza
providers, composer, pipeline, firma, gateway, estado y Monitor. Los disparadores y restricciones
de generalización de ADR-038 D3/D8/D16 permanecen aplicables; no se ejecuta un plan de fases antiguo.

## R. Reglas de dependencia

| Capa | Permitido | Prohibido |
|---|---|---|
| Domain | Conceptos fiscales puros: `AccessKey`, `SriFiscalStatus`, `SriStatusQueryOutcome`, `SriMessage`, constantes estructurales (`SriDocumentTypeCodes`, nombre `RUC Proveedor`), entidades | EF, `System.Xml*`, SOAP, HTTP |
| Application | Contratos (gateway, specification, composer, perfil), modelo fiscal, orquestación (`ElectronicDocumentIssuer`, suppliers), builders (`System.Xml.Linq`, hoy en Application/XmlBuilders — **KEEP**), políticas y resolvers | SOAP/HTTP, XAdES, `System.Security.Cryptography.Xml`, EF directo |
| Infrastructure | `SriSoapClient`, `XadesBesSigner`, XSD embebidos, storage, repositorios, resolvers de catálogo | Decisiones de estado o de negocio |
| API | Endpoints finos, permisos, Monitor, jobs Hangfire (descubrimiento + scope) | Lógica fiscal |
| Módulos de negocio (Sales, Retentions, Purchases, Expenses...) | Providers (Fiscal Source Adapters), guards de origen, contributors de recovery/destinatario, `IElectronicDocumentIssuer` | `ISriReceptionClient`, `ISriAuthorizationClient`, `ISriDocumentStatusQuery`, `SriSoapClient`, signer, `IXmlSchemaProvider`, `ISystemProviderSettingsRepository`; invocar builders fuera de un orquestador registrado |

## S. Matriz SSOT

| Materia | Fuente autorizada |
|---|---|
| Arquitectura fiscal transversal y fronteras | Este documento |
| Decisiones, fundamento y restricciones | [ADR-038](../decisions/ADR-038-sri-electronic-compliance-architecture.md) |
| Contrato operativo, recuperación, retransmisión y RIDE | [Backend](../architecture/backend.md) |
| Inmutabilidad y autorización de infraestructura | [Frozen infrastructure](../architecture/frozen-infrastructure.md) |
| Precisión y fecha de negocio | [Data standards](../architecture/data-standards.md) |
| Catálogos fiscales | [GLOBAL](../architecture/architecture.md#global-immutable-schema-global) |
| Cumplimiento, evidencia y excepciones fiscales | [SRI 2.34](sri-2.34-compliance-closure.md) |
| Entregas, aceptaciones y producción | [STATUS](../../STATUS.md) |

## Decisiones abiertas

DA-1 conserva la obligación administrativa de ZH Technologies sobre Anexo 26 (§J); DA-2 está resuelta por la regla vigente.
DA-3: resoluciones y perfil fiscal reales del piloto (configuración empresarial) y aceptación externa de variantes,
condicionada a las designaciones de cada empresa. DA-1 y DA-3 no bloquean el cierre técnico y funcional V1
([decisión 2026-12-19](sri-2.34-compliance-closure.md#9-clasificación-de-los-asuntos-externos-2026-12-19)).
DA-4: evolución de la leyenda RIMPE como catálogo y compatibilidad con XSD oficiales.
DA-5: clasificación de códigos SRI como atributo de catálogo.
DA-6: evolución de retención 1.0.0 a ATS 2.0.0, sin presentar esta última como implementada.
Las decisiones futuras no reabren V1 ni autorizan código. Pendientes fiscales concretos en
[cumplimiento §5](sri-2.34-compliance-closure.md#5-limitaciones-externas-y-puntos-blocked).
