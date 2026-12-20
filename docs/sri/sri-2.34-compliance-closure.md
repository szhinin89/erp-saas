# SRI 2.34 — Cumplimiento vigente

Implementación y aceptación funcional V1 aprobadas; autorización básica real de 01/04/07 acreditada.
Producción **NO-GO**. Este documento concentra requisitos, evidencias y limitaciones fiscales;
no declara conformidad tributaria definitiva. Arquitectura transversal:
[SRI Electronic Compliance Architecture](electronic-compliance-architecture.md).
Contrato operativo: [Backend](../architecture/backend.md#límites-y-finalización).
Infraestructura protegida: [ElectronicDocuments](../architecture/frozen-infrastructure.md#electronicdocuments-v10-facturación-electrónica-sri).
Decisiones y fundamento: [ADR-023](../decisions/ADR-023-electronic-documents-v1-closure.md),
[ADR-037](../decisions/ADR-037-sri-global-catalog-governance.md) y
[ADR-038](../decisions/ADR-038-sri-electronic-compliance-architecture.md).

La referencia documental es la Ficha Técnica de Comprobantes Electrónicos Offline 2.34,
actualizada en julio de 2026 (historial: 27/07/2026). PDF contrastado el 2026-10-02:
SHA-256 `7333aebfbdf2cb3ba83f9fc67a7a7f0346ca59506480a260cc42f96dbdfc13c9`,
3.825.039 bytes, obtenido de sri.gob.ec. El PDF 2.32 del repositorio no acredita Anexo 26
ni el cambio de placa de 2.33. Los Anexos 21/24 se contrastaron además con 2.34;
para las notas de errores, §7.5 y Anexo 22 se conserva la referencia 2.32 sin cambio
registrado en esos puntos. Las fechas de vigencia legal no se deducen de la versión de ficha.

## 1. Matriz de requisitos vigentes

Leyenda: **CONFORME** o **IMPLEMENTADO** identifica soporte vigente; **BLOCKED** identifica
un dato o decisión externa pendiente; **FUERA DE ALCANCE** identifica ampliación futura/sectorial.
La aceptación externa solo se afirma donde existe evidencia expresa.

| ID | Requisito (fuente) | Estado | Evidencia / motivo |
|---|---|---|---|
| R01, R18 | Clave de acceso 49 díg. módulo 11; `infoAdicional` ≤ 15 (§5.2, XSD) | CONFORME | Algoritmo correcto; triplicación P3 sin efecto fiscal. HC: protocolo; secuencial solo del origen (`CaptureNextAsync`) |
| R02–R04 | Código numérico estable, tablas 2–4 y 6 | CONFORME | Sin cambios |
| R05 | XAdES-BES (§6, Anexo 14) | CONFORME | `XadesBesSigner` sin cambios (DO NOT TOUCH) |
| R06 | Clave 2048 bits (§6.8, recomendación) | CONFORME | No es obligación; P3 |
| R07–R09 | WS Recepción/Autorización, sin URLs quemadas, espera parametrizable (§7) | CONFORME | `SriSoapClientTests`. HC: namespaces y nombres de servicio = protocolo; endpoints derivados de `SriSettings.WsdlUrl` (configuración por empresa); los presets celcer/cel del frontend son sugerencias editables. Coherencia ambiente ↔ host oficial (§7.1) validada por `SriWsdlUrl` al guardar y en el gate de emisión; hosts no oficiales (simuladores) no se juzgan ([company-configuration.md](../functional/company-configuration.md#diagnóstico-de-configuración-sri)). Polling interno 5 × 2–16 s y 3 reintentos HTTP = política del ERP; retardo inicial en `SriPolling` |
| R10 | 70/43/45 → consultar, nunca otra clave (nota 2) | CONFORME | Sin cambios |
| R11 | Procesamiento SRI hasta 24 h desde RECIBIDA (§7.5, nota 2) | **IMPLEMENTADO** | §3 |
| R12 | NAT → corregir y reenviar con la misma clave (nota 1) | **IMPLEMENTADO** 01/04/07, códigos 35/36/47/48/52/58/67; demás códigos bloqueados; corrección y retransmisión V1 aprobadas con SRI simulado (2026-11-04, ED-V1-CLOSE-07) | Ver §5.2; Application 71/71, PostgreSQL 15/15, HTTP 3/3. Simulación exclusiva de este alcance, no del módulo completo |
| R13 | DEVUELTA 50 "Error interno general" no es defecto del comprobante | **IMPLEMENTADO** | §3 |
| R14 | Varias `<autorizacion>` por clave; vale la AUTORIZADO (nota 1) | **IMPLEMENTADO** | §3 |
| R15 | ConsultaComprobante (§8) | CONFORME | Usada por Retenciones; 01/04 se concilian por Autorización (Caso #32) |
| R16 | Máx. "320 Kb" por comprobante individual (§7.5, error 26) | **IMPLEMENTADO** con límite provisional (unidad no definida por la ficha) | §3; riesgo residual §5.6 |
| R17 | XSD previo fail-closed | CONFORME | Builders y validadores usan 1.1.0/1.1.0/1.0.0 para 01/04/07; recursos correspondientes en `manifest.json`. `Retention.activeVersion = null` es informativo, no selecciona la versión efectiva ni impide validar (§K) |
| R19 | RUC Proveedor (Anexo 26) | IMPLEMENTADO | Composer + contributor (ADR-023 addendum 2026-10-02); registro y exigibilidad: obligación administrativa de ZH Technologies (§9) |
| R20 | Leyenda RIMPE (Anexo 22) | CONFORME Emprendedor · **BLOCKED** Negocio Popular (incompatibilidad oficial ficha ↔ XSD) · protección del ERP **IMPLEMENTADA** | Ver §5.3. El gate preventivo de emisión rechaza 01/04/07 de empresas RIMPE Negocio Popular antes del secuencial (`electronicEmission.rimpeNegocioPopularLegend`); Emprendedor y demás regímenes sin cambios. HC: leyenda = protocolo, centralizada en `ElectronicDocumentIssuerProjection`; régimen resuelto por catálogo `sri_tax_regime` |
| R21 | `agenteRetencion` (Anexo 21) | **IMPLEMENTADO**; aceptación externa de la variante no acreditada, condicionada a la designación de cada empresa (§9) | §3.1. 01/04/07, solo con resolución vigente a la fecha de emisión; RIDE de los 3 tipos |
| R22 | Gran Contribuyente (Anexo 24) | **IMPLEMENTADO**; aceptación externa de la variante no acreditada, condicionada a la designación de cada empresa (§9) | §3.1. `campoAdicional` "Gran Contribuyente" en 01/04 (05/03 cuando existan), nunca en 07; RIDE sin cambios |
| R23 | `contribuyenteEspecial` en 01/04 ("obligatorio cuando corresponda") | **IMPLEMENTADO**; aceptación externa de la variante 01/04 no acreditada, condicionada a la designación de cada empresa (§9) | §3; RIDE de 01/04/07 y validación preventiva del formato XSD en §3.1 |
| R24 | Códigos IVA de retención Tabla 20 | IMPLEMENTADO | `SriRetentionCodeVersion.XmlCode` (ADR-037); 15 % sin código → no emitible |
| R25 | Retención 1.0.0 vs 2.0.0 (Anexos 1 y 10) | CONFORME (1.0.0) | La ficha publica ambas; no hay evidencia normativa que prohíba 1.0.0 |
| R26 | % Renta según catálogo ATS | Limitación externa | Catálogo gobernado por ADR-037; la ficha remite al ATS. Mantenimiento tributario y comprobación de vigencia (§9) |
| R27, R29 | Tarifas IVA/ICE/IRBPNR; formas de pago | CONFORME | Sin cambios. HC: tarifas, porcentajes y códigos de retención salen de catálogos GLOBAL/snapshots (ADR-037); solo los códigos estructurales (Tablas 3, 16 y 19, ambiente, emisión normal, consumidor final) son constantes de Domain |
| R28 | Fundas ICE 3680 (Anexo 18) | FUERA DE ALCANCE | Depende de ≥ 3 establecimientos o franquicia (dato de negocio) |
| R30 | Envío al receptor (§4.7) | IMPLEMENTADO | ZH-EDOC-COMMUNICATIONS-01 (01/04/07) |
| R31 | Reintento automático operativo | IMPLEMENTADO | Descubrimiento cross-tenant + scope por candidato (`ElectronicDocumentRetryJob`) |
| R32 | Estado incierto / Caso #32 | Consulta segura y conciliación; sin evidencia concluyente permanece pendiente | Ver §5.1 |
| R33–R35 | 03/05/06, lote, anexos sectoriales | FUERA DE ALCANCE | FUTURE |
| §H | Factura/NC autorizadas sin ED tras caída | IMPLEMENTADO | `SalesElectronicDocumentRecovery` (facturas y NC) |
| §K | `manifest.json` `Retention.activeVersion = null` | CONFORME | Valor informativo sin consumidor funcional; no representa la autorización real vigente de 07, confirmada el 2026-11-04 (§8). Builder y validador usan 1.0.0 |
| §N | `RucValidator` vs advertencia 62 | **BLOCKED** | Fuera de la ficha; requiere fuente oficial y decisión bloquear/advertir |

### Servicios SRI (C)

| Respuesta | Estado resultante | Fuente |
|---|---|---|
| RECIBIDA | `Received` → consulta autorización | Recepción |
| DEVUELTA 70/43/45 | `Received` → consulta (nunca otra clave) | nota 2 |
| DEVUELTA solo 50 | **sin transición** (`Signed`/`Dispatching`), requiere conciliación, solo consulta | tabla de errores, nota 1 |
| DEVUELTA otra | `Rejected` (no se guarda en el SRI) | nota 1 |
| AUTORIZADO (aunque haya NAT previos) | `Authorized`, número = clave | §5.9, nota 1 |
| NO AUTORIZADO | `Rejected` | §5.12 |
| Sin `<autorizacion>` / PPR / TIMEOUT | sin transición; reintento solo consulta hasta 24 h desde el `Received` del timeline, luego DeadLetter con conciliación pendiente; sin evidencia de recepción, consulta sin DeadLetter por plazo | §7.4, §7.5 |
| Transporte, SOAP Fault, respuesta no XML | sin transición | — |
| ConsultaComprobante AUTORIZADO / NO AUTORIZADO / PENDIENTE DE ANULAR / ANULADO; RECHAZADA 99 | Retenciones (ADR-036); 99 nunca es estado fiscal | §8 |

**HC** = revisión de hardcoding (2026-10-31) sobre las rutas de producción de 01/04/07, SOAP, catálogos,
recuperación y configuración SRI: sin defectos reales; ver notas HC en las filas.

## 2. Referencias de implementación y aceptación

R19/R24/R30/R31, recuperación de orígenes y conciliación están implementados y recogidos en los addenda de ADR-023
(2026-10-02/2026-10-29). Sus contratos se consultan en las SSOT, sin planes de implementación abiertos.

## 3. Controles fiscales implementados

| Requisito | Comportamiento vigente | Evidencia |
|---|---|---|
| R14 | Entre varias autorizaciones se prioriza AUTORIZADO; sin ella se toma la primera | Teoría NAT-primero: RED esperado sin la corrección; suite PASS de §4 |
| R13 | DEVUELTA con todos los mensajes 50 conserva el estado; no marca envío ni rechazo terminal | RED esperado sin la corrección; suite PASS de §4 |
| R16 | XML firmado mayor que 320 × 1024 bytes falla antes de almacenar Signed o transmitir | Límite exacto transmite; un byte adicional falla |
| R11 | Signed/Received siguen candidatos por encima del máximo de intentos con backoff ≤60 min; DeadLetter por plazo solo tras 24 h desde primer Received del timeline | Unit, job y PostgreSQL de §4 |
| C | SriWsdlUrl.IsValidFor valida ambiente contra host oficial al guardar y antes del secuencial; hosts no oficiales son responsabilidad de configuración | Regla, validador, gate y diagnóstico |
| R23 | SpecialTaxpayerNumber proviene del emisor común para 01/04/07; las cabeceras RIDE lo leen del XML | XSD oficial 1.1.0/1.1.0/1.0.0, formulario, dominio, Readiness y RIDE |

### 3.1 Perfil fiscal del emisor

| Requisito | Implementación | Evidencia |
|---|---|---|
| R21 | Company.RetentionAgentResolutionNo (1–8 dígitos sin ceros iniciales) + RetentionAgentEffectiveFrom; infoTributaria común lo emite en 01/04/07 entre dirMatriz y contribuyenteRimpe si rige a la emisión; RIDE «Agente de Retención Resolución No.» | XSD oficial y RIDE de los tres tipos |
| R22 | Company.LargeTaxpayerResolutionNo (≤300, sin reescritura) + LargeTaxpayerEffectiveFrom; contributor sri.anexo24.large-taxpayer del composer; campo reservado «Gran Contribuyente», nunca en 07 | XSD, composer y RIDE; tipos futuros 03/05 no se presentan como emitibles |
| R23 | Formato de contribuyenteEspecial de 3–13 alfanuméricos validado en dominio, FluentValidation, Zod y Readiness | Cabeceras RIDE y validación antes del secuencial |

Cada designación exige número y vigencia, ambos o ninguno, en dominio, validación y CHECK de PostgreSQL.
Se evalúa contra la fecha de emisión de negocio (ADR-034), sin derivarla de WithholdsRenta/WithholdsVat
ni de SpecialTaxpayerNo. Readiness bloquea datos inválidos antes del secuencial y dirige a
Configuración → Empresa → Fiscal. Proyección única y regeneración permitida:
[arquitectura SRI](electronic-compliance-architecture.md#h-perfil-fiscal-del-emisor).
Evidencia de implementación R21/R22: 2026-10-31, cuatro columnas nulas
y dos CHECK en InitialProductionBaseline. No autoriza modificar una base existente.

**R16 — fundamento e incertidumbre.** La ficha 2.32/2.34 §7.5 dice «320 Kb» sin definir la unidad;
error 26: tamaño superior al admitido. Se mide el XML firmado UTF-8, no la envoltura SOAP base64.
El límite provisional 327.680 bytes puede aceptar un tamaño que exceda una lectura de 320.000 bytes.
El secuencial ya fue consumido en la confirmación comercial post-commit; no se captura otro ni se libera.
Regenerar produce el mismo XML: no hay recuperación automática. Decisión pendiente en §5.6.

## 4. Evidencias de pruebas acreditadas

| Suite (filtrada) | Resultado |
|---|---|
| Application: ElectronicDocuments + Retentions + Ride + providers de Ventas | 458/458 PASS |
| Infrastructure: SriSoapClient, SriAuthorizationClient, SriReceptionClient, XadesBesSigner, SriDocumentStatusQuery, RIDE retención | 59/59 PASS |
| Infrastructure PostgreSQL real: `ElectronicDocumentUncertainSriPostgreSqlTests`, `SalesElectronicDocumentRecovery*`, `PurchaseRetentionConfirmIntegrationTests` | 99/99 PASS (entrega R13/R14/R16/R23) |
| R11 — Application (`ElectronicDocumentIssuerRetryTests`, `ElectronicDocumentRetryPolicyTests`) | incluidas en 469/469 (Application focal) |
| R11 — API job (`ElectronicDocumentRetryJobTenantContextTests`, scope por tenant/empresa) | 9/9 PASS |
| R11 — PostgreSQL real (`ElectronicDocumentUncertainSriPostgreSqlTests`, `ElectronicDocumentRepositoryDashboardPostgreSqlTests`) | 185/185 PASS (incluye SOAP/firma/RIDE, Caso #32 + R11, repositorio, recuperación Ventas/NC, retenciones) |
| Architecture.Tests | 143/143 PASS |
| `check-architecture-guardrails.ps1`, `npm run architecture:check` | PASS (0 nuevas) |
| RED controlado (fix revertido temporalmente) R14 y R13 | 1 FAIL cada uno, restaurado |
| Ajustes finales (R11 desde `Received`, C ambiente ↔ host): Application focal + ElectronicInvoicing | 528/528 PASS |
| Ajustes finales: PostgreSQL real R11 (`ElectronicDocumentUncertainSriPostgreSqlTests`, `ElectronicDocumentRepositoryDashboardPostgreSqlTests`) | 28/28 PASS |

Cobertura nueva: R13 (solo 50 / 50 + 35), R14 (orden AUT-NAT y NAT-AUT; solo NAT), R16 (límite y límite + 1),
R23 (builders 01/04/07 con XSD oficial, providers de Factura y NC), R11 (ventana abierta y cerrada, sin
registro de firma, AUTORIZADO y NO AUTORIZADO sobre el máximo, sin llamadas a Recepción, clave intacta, backoff
≤ 60 min traducido a SQL, contador del Monitor, job por tenant/empresa, dos consultas concurrentes, reinicio del
worker con nuevo contenedor de servicios, inicio de ventana aislado por tenant). No se ejecutaron suites completas ni se
contactó al SRI.

## 5. Limitaciones externas y puntos BLOCKED

Conformidad por contrato (XSD embebidos, respuestas SOAP representativas, PostgreSQL real) **no equivale** a
aceptación real del SRI. La aceptación básica real de 01/04/07 está acreditada (§8): dos NC 04
verificadas el 2026-12-07 sobre `erp_zh_dev` con XML almacenados, y Retención 07 confirmada por el
propietario el 2026-11-04. Asuntos externos no acreditados: aceptación de variantes aplicables de 01/04 con
`contribuyenteEspecial`; registro de ZH Technologies como proveedor y fecha legal de `EffectiveDate` (Anexo 26);
porcentajes de Renta frente al catálogo ATS vigente. Su clasificación y condiciones están en
[§9](#9-clasificación-de-los-asuntos-externos-2026-12-19): no bloquean el cierre técnico y funcional V1.

1. **R32 — transmisión incierta pendiente de conciliación.** Decisión aprobada del propietario:
   sin evidencia fiscal concluyente, el comprobante permanece en «Requiere conciliación» y no se retransmite.
   DEVUELTA 50 o consultas sin registro, incluso tras 24 h, no prueban que no exista una transmisión anterior.
   El plazo R11 solo corre desde evidencia de RECIBIDA; sin ella no hay plazo calculable. El Monitor permite
   reconsultar y registrar evidencia en la auditoría existente. Si el resultado sigue inconcluso, se escala
   al responsable fiscal o soporte, registrando referencia y gestiones, sin cierre fiscal manual, otra clave
   ni secuencial. Contrato: [backend.md § Límites y finalización](../architecture/backend.md#límites-y-finalización).
2. **R12 — corrección de NO AUTORIZADO.** La ficha permite reenviar con la misma clave tras corregir; la venta
   ya está comprometida fiscalmente, así que la corrección nunca edita la operación confirmada.
   Concurrencia fiscal de 01/04 implementada: guard `Sales` (reclamo de
   envío revalidado bajo el lock de la factura/devolución, sin `Dispatching`) y anulación de la factura según el
   estado del comprobante (`Authorized` e incierto bloquean). Addendum R12 Fase A de ADR-023.
   Retransmisión corregida implementada para 01/04/07 y los errores del archivo 35/36/47/48/52/58/67 (decisión
   R12 del propietario), con el contrato de [backend.md § Límites y finalización](../architecture/backend.md#límites-y-finalización)
   y el addendum R12 Fase B de ADR-023: la corrección solo puede venir de datos fuera de la operación (emisor,
   catálogos, generador); la clave, la fecha de emisión, la contraparte y los valores comerciales se exigen
   idénticos. Límites: (a) los demás códigos siguen bloqueados preventivamente; (b) una corrección que cambie el
   formato de un campo protegido (p. ej. `fechaEmisionDocSustento` ante el código 67) se bloquea por diseño; (c) la
   distinción NO AUTORIZADO histórico/vigente usa la `fechaAutorizacion` del SRI (sin fecha interpretable no se
   retransmite ni se cierra el intento); (d) sin aceptación real en `celcer` de un reenvío corregido: el
   propietario aprobó exclusivamente corrección y retransmisión V1 con SRI simulado (2026-11-04, incluida la NC 04) sin provocar un rechazo artificial;
   la aceptación real queda como evidencia futura oportunista ([STATUS](../../STATUS.md)).
3. **R20 Negocio Popular.** El Anexo 22 exige `CONTRIBUYENTE NEGOCIO POPULAR - RÉGIMEN RIMPE` (45 caracteres),
   pero el tipo `contribuyenteRimpe` de los XSD oficiales solo admite `CONTRIBUYENTE RÉGIMEN RIMPE`. Verificado el
   2026-10-31 con los paquetes descargados de sri.gob.ec/facturacion-electronica (fechados 2022-02-07):
   Factura 1.1.0 y Retención 1.0.0 son idénticos byte a byte a los embebidos en `Resources/SRI` (SHA-256
   `62db9bf0…eb8b`, `79547cec…d162`). Causa: la leyenda entró en la ficha con la versión 2.22 (01/09/2022), después
   de esos XSD; es una contradicción oficial, no una copia desactualizada, y no hay interpretación oficial
   verificable. No se relaja el XSD ni se sustituye la leyenda por la de Emprendedor. Protección implementada:
   `ElectronicEmissionRequirementsValidator` bloquea 01/04/07 de empresas con régimen `RIMPE_NP` antes de
   capturar secuencial o generar efectos, con un mensaje que explica la suspensión temporal. Se levanta cuando el
   SRI publique un XSD que admita la leyenda (`EmbeddedXmlSchemaProviderTests` lo detecta). RIMPE Emprendedor: conforme.
   El `NotaCredito_V1.1.0.xsd` embebido difiere del oficial solo en la declaración XML (oficial
   `<?xml version="1.1"?>`, embebido `1.0`, desde el commit inicial); esquema y patrón idénticos. No se modifica.
4. **R21/R22 — asuntos externos (§9).** Implementación terminada (§3.1). No acreditado: (a) las resoluciones reales del piloto y su
   vigencia, configuración empresarial que el administrador carga en Configuración → Empresa → Fiscal (el ERP no puede detectar una
   designación que nadie registró ni inventa números); (b) aceptación real en `celcer` de 01/04/07 con
   `agenteRetencion` y de 01/04 con "Gran Contribuyente". Limitación: no se modela fecha de fin; retirar una
   designación afecta a los `Draft`/`Failed` que se regeneren después, aunque su fecha de emisión sea anterior.
5. **§N — RucValidator.** La ficha no define el algoritmo y trata la identificación incorrecta como
   advertencia 62; requiere fuente oficial y decisión de política. Observación de referencia (2026-10-02):
   RucValidator distingue el tercer dígito 6 como entidad pública, mientras EcuadorIdValidator admite
   cédulas con ese dígito; el RUC cédula+001 podría quedar rechazado. No se presenta como defecto reproducido
   ni se autoriza modificar validadores. La validación dura se usa en TaxIdentification y CompanyIdentityRules
   sin override; se requiere confirmar la política bloquear/advertir y la fuente oficial del algoritmo.
6. **R16 — comprobante que excede el tamaño.** Medido sobre el formato del builder: ≈ 450–730 bytes por línea
   de detalle, unos 420 ítems en el peor caso. Ventas no limita líneas; una venta mayor queda autorizada
   comercialmente con su comprobante `Failed` sin recuperación. Acción mínima: decisión del propietario sobre un
   límite preventivo de líneas antes de autorizar la venta; la unidad exacta solo se cierra con el SRI.
7. **R11 — `Signed` sin evidencia de recepción.** El plazo de §7.5 corre desde RECIBIDA; si el ERP nunca obtuvo
   respuesta de Recepción (fallo de transporte, DEVUELTA 50) no hay fecha de inicio persistida. Fail-closed: no
   hay DeadLetter por plazo y la consulta sigue cada 60 min hasta AUTORIZADO, NO AUTORIZADO o conciliación; no
   se reenvía (Caso #32). Decisión R32: permanece pendiente y se escala sin retransmitir hasta obtener evidencia fiscal concluyente.
8. **C — host no oficial.** La coherencia ambiente ↔ endpoint solo se garantiza con los hosts oficiales de la
   ficha; una URL de otro host (proxy, simulador, cambio del SRI) es responsabilidad de la configuración.

## 6. Evidencia de referencia preservada

La auditoría de cumplimiento del 2026-10-02 (Application ElectronicDocuments 148/148,
Infrastructure SOAP/firma/autorización/recepción 43/43 y consultas de solo lectura, §U y §X) es la referencia de los
resultados de partida. Acredita solo el diagnóstico de esa fecha; el soporte
vigente es la matriz de §1 y estos resultados no son nuevas ejecuciones.

## 7. Fuentes únicas

Arquitectura y propiedad de datos en [SRI Architecture](electronic-compliance-architecture.md).
Un pipeline, un cliente SOAP, una firma y un validador XSD por tipo. Los resultados de §4/§6
acreditan sus respectivos alcances; no sustituyen aceptación externa ni conformidad tributaria.

## 8. Estado final

| Documento | Estado |
|---|---|
| Factura 01 | Conforme por contrato (XSD 1.1.0, R13/R14/R16/R21/R22/R23); validada antes en `celcer`; salidas con `contribuyenteEspecial`, `agenteRetencion` y "Gran Contribuyente" sin aceptación real acreditada (§9) |
| Nota de crédito 04 | Conforme por contrato; aceptación básica real: dos NC autorizadas verificadas el 2026-12-07 en `erp_zh_dev`, XML almacenados. Variantes R21/R22 sin aceptación real acreditada (§5.4, §9) |
| Retención 07 | Conforme por contrato (1.0.0, Tabla 20, RUC Proveedor, R21; sin Anexo 24 por norma); aceptación real en Pruebas confirmada por el propietario el 2026-11-04; Retentions-02 aprobada |
| Caso #32 | Consulta segura durante las 24 h del SRI y conciliación con evidencia: conforme; sin evidencia concluyente permanece pendiente y se escala, sin retransmitir (§5.1) |

**Evidencia real 01/04 (2026-12-07):** [OV-10/OV-11](../../STATUS.md#adr-053--ov-10-y-ov-11-ejecutados-conciliación-integral-pass-2026-12-07)
registra seis facturas y dos NC autorizadas en Pruebas, verificadas en solo lectura sobre `erp_zh_dev`
con XML almacenados. No acredita las variantes fiscales pendientes ni regulariza NC-003.

**Evidencia de aceptación 07 (2026-11-04, aportada y comprobada por el propietario):**
retención **001-001-000000001**, compra origen **001-001-000006222**; respuesta SOAP
**AUTORIZADO**, ambiente **Pruebas**, fecha **2026-11-04T13:56:35-05:00**, número de
autorización igual a la clave de acceso y sin mensajes de error. El `comprobante`
contiene la firma XAdES; XML firmado descargado y comprobado y RIDE con fecha
**04/11/2026 13:56:35**. No se incorpora al repositorio XML operativo, claves de acceso
ni certificados. El agente no volvió a consultar ni transmitir al SRI ni modificó la
retención real. Corrección de lecturas XML/RIDE: Application **25/25 PASS** y controlador
**17/17 PASS**, con respuesta SOAP sanitizada y sin red; no sustituyen la aceptación real.
La aprobación y el porcentaje global viven en
[STATUS — cierre funcional V1](../../STATUS.md#retentions-02--autorización-real-en-pruebas-2026-11-04).
Esta evidencia no acredita una anulación real nueva, ni aprueba producción o resuelve
otros incidentes y pendientes externos.

RIDE está CLOSED técnico y funcional desde el 2026-12-09; COR-02 no es requisito de
producción por [decisión del propietario del 2026-12-19](../evidence/RIDE-V1-RECONCILIATION-01.md#decisión-posterior-del-propietario-sobre-cor-02-2026-12-19),
que no constituye certificación tributaria del SRI; sus escenarios excepcionales son limitaciones técnicas conocidas.
La excepción NC-003 (DEV-1cef7f35e2, NC 001-001-000000003, 6.70 USD, SRI 1 de Pruebas) conserva sus
efectos internos y no tiene regularización ejecutada. Por decisión del propietario del 2026-12-19,
el rechazo fiscal insubsanable es contingencia operativa no bloqueante para producción del ERP independiente, sin
acreditar conformidad tributaria; F2 permanece FUTURE sin autorización y F1 CLOSED.
Decisión y evidencia: [STATUS](../../STATUS.md#decisiones-de-cierre-vigentes).
Producción ERP V1 permanece **NO-GO**; las condiciones de §9 y la cola de producción siguen vigentes.

## 9. Clasificación de los asuntos externos (2026-12-19)

Decisión expresa del propietario: estos asuntos **no bloquean el cierre técnico y funcional de ERP ZH V1** ni son
desarrollo pendiente. Se conservan las condiciones legales y operativas aplicables antes de habilitar producción.

| Asunto | Clasificación | Condición conservada | Responsable |
|---|---|---|---|
| R21/R22/R23 | Implementación terminada; aceptación externa **no acreditada** | Validación de la variante solo cuando la empresa tenga la designación tributaria correspondiente | Empresa designada, con ZH Technologies |
| Resoluciones reales del piloto | Configuración empresarial, no desarrollo | Registrar número y vigencia reales en Configuración → Empresa → Fiscal antes de emitir, si existe la designación | Administrador de la empresa |
| R19 / Anexo 26 (RUC Proveedor) | Implementación terminada; obligación administrativa | Completar y acreditar el registro como proveedor, confirmar la fecha legal y configurar `EffectiveDate` y `Enabled` según [§J](electronic-compliance-architecture.md#j-integración-con-systemprovidersettings) | ZH Technologies |
| Catálogo ATS (R26) | Mantenimiento tributario | Comprobar la vigencia de códigos y porcentajes aplicables; no se declara conformidad de los valores no verificados | Responsable tributario de la operación |

**Límites:** no se declara ninguna aceptación externa, registro ni conformidad tributaria que no conste acreditada, ni
se elimina obligación legal alguna. Las limitaciones y los puntos BLOCKED de §5, los incidentes y las decisiones
históricas se conservan sin cambios.
