## ZH-SRI-DOCUMENTATION-RECONCILIATION-01 — Estado vigente de facturación electrónica SRI

**Estado consolidado (2026-12-13):** ERP V1 funcional **75/75 aprobado**; núcleo operativo
**43/43 aprobado**. ElectronicDocuments V1 **implementado, aprobado y FROZEN** conforme a
[infraestructura congelada](docs/architecture/frozen-infrastructure.md#electronicdocuments-v10-facturación-electrónica-sri).
XML 01/04/07, XSD, firma PKCS#12/XAdES-BES, SOAP, RIDE, persistencia PostgreSQL, reintentos,
recuperación y conciliación están implementados.

- **Aceptación real en Pruebas:** facturas 01 con autorizaciones registradas en `celcer`;
  dos NC 04 autorizadas verificadas el 2026-12-07 sobre `erp_zh_dev`, con XML almacenados
  ([OV-10/OV-11](#adr-053--ov-10-y-ov-11-ejecutados-conciliación-integral-pass-2026-12-07)).
  Retención 07: autorización real confirmada el 2026-11-04
  ([evidencia](#retention-authorized-evidence-01--closed-commit-a84a0aeb9-cubierto-por-ci-1094-success-2026-11-04)).
- **Aceptación funcional de retransmisión corregida:** ElectronicDocuments-07 aprobada el 2026-11-04
  por [**ED-V1-CLOSE-07**](#sri-234-r12-fase-b--corrección-y-retransmisión-010407--ready-for-review-2026-10-31), con SRI simulado: Application **71/71**,
  PostgreSQL **15/15**, HTTP **3/3**. La simulación acredita exclusivamente corrección y retransmisión,
  no representa al módulo completo. El reenvío corregido real es evidencia futura oportunista,
  no requisito de aceptación funcional V1.
- **RIDE:** CLOSED técnico y funcional desde el 2026-12-09
  ([cierre documental conjunto](#cierre-documental-conjunto-2026-12-09)); **COR-02 tributario**
  permanece pendiente antes del GO.
- **Pendientes externos:** resoluciones reales del piloto, variantes fiscales específicas aplicables
  no acreditadas (R21/R22/R23) y obligaciones administrativas y tributarias existentes según el
  [cierre SRI §5](docs/sri/SRI-2.34-COMPLIANCE-CLOSURE.md#5-limitaciones-externas-y-puntos-blocked).
  Se conservan incidentes SRI, COR-02 y la excepción fiscal NC-003 sin regularizar.
- **Producción ERP V1: NO-GO.** La implementación, aceptación funcional y autorizaciones reales en
  Pruebas no acreditan conformidad tributaria definitiva ni autorización de producción.

Los registros históricos se conservan íntegros. Las decisiones y evidencias posteriores prevalecen
sobre afirmaciones históricas incompatibles. Esta conciliación documental queda pendiente de revisión
independiente y autorización del propietario; no se declara CLOSED.

## ZH-PLATFORM-F5-C — Cobros integrados con Platform — IMPLEMENTADA / PENDIENTE DE VERIFICACIÓN Y AUDITORÍA (2026-12-13)

**F5-C IMPLEMENTADA / PENDIENTE DE VERIFICACIÓN Y AUDITORÍA.** Sobre F5-A, F5-B1, F5-B2, sus correcciones y
F5-DECISIONS-01/02 locales; sin staging, commit, push ni despliegue. F5 **no** completada: auditoría de F5-B2/F5-C y
**F6** pendientes. Decisión: [ADR-058 § F5-C](docs/decisions/ADR-058-financial-integration-security-boundary.md);
reglas en [Seguridad § F5-C](docs/architecture/security.md#cobros-integrados-zh-platform-f5-c); contrato en
[Contratos](docs/architecture/contracts.md#frontera-financiera--apiintegrationv1finance-zh-platform-f5-a).

- **Implementado:** `POST /api/integration/v1/finance/collections` y `GET …/collections/{externalOperationId}` (solo
  lectura); cobro bancario por `RegisterCollectionCommand` vía `IFinancialOperationExecutor` (lista cerrada ampliada
  solo con ese comando y la lectura del resultado; scopes `integration.finance.collections.{create,read}`, permisos
  `finance.create`/`finance.view`); cliente, empresa, factura, cartera y cuotas resueltos server-side desde la
  obligación facturada por F5-B2; forma de cobro no física (transferencia/tarjeta) y cuenta bancaria activa de la
  empresa con cuenta contable imputable; idempotencia del motor (`ClientRequestId`, `CollectionIntentV1`) como barrera
  definitiva, sin arrendamientos; cobro total, parcial y por cuotas; sin anticipos, efectivo ni cajas.
- **Persistencia nueva:** tabla `financial_collection_correlations` (baseline única, aditiva): única por
  `external_operation_id` y por `client_request_id`; empresa original, obligación facturada (FK), factura, cartera,
  identidad técnica y operativa, huella canónica, intentos y último rechazo. El cobro se lee en vivo por la intención.
- **Códigos nuevos:** `INTEGRATION_FINANCE_COLLECTION_INVALID` (422), `…_CONFLICT` (409), `…_ISSUER_MISMATCH` (409),
  `…_REJECTED` (422). OpenAPI: 580 operaciones (+2).
- **Pruebas creadas (no ejecutadas por el agente, por orden del propietario):** `FinancialCollectionIntegrationHttpTests`
  (PostgreSQL desechable, 12) y `FinancialCollectionIntegrationTests` (Application, 5); ajustes en
  `FinancialInvoiceIntegrationFixture`, `OpenApiContractTests`, `ApiErrorContractTests` e `IntegrationSecurityHttpTests`.
- **Pendientes/limitaciones:** reversas, anticipos, retenciones, conciliación bancaria y lista de cuentas bancarias
  autorizadas por cliente técnico (procedimientos ordinarios del ERP); un contenido corregido exige otro id externo.
  F5-DECISIONS-02 se conserva (facturación manual individual en V1; masiva y automática FUTURE). Cierre automático de
  la caja dedicada sigue sin implementarse.
- **Pendiente:** suites, compilación, Architecture Tests, guardrails y `git diff --check` por el propietario;
  auditoría independiente, commit autorizado y CI. Dashboard no regenerado. V1 **75/75**, núcleo **43/43**,
  producción **NO-GO**, sin cambios.

## ZH-PLATFORM-F5-B2 — Facturación electrónica integrada con Platform — IMPLEMENTADA / PENDIENTE DE AUDITORÍA (2026-12-13)

**F5-B2 IMPLEMENTADA / PENDIENTE DE AUDITORÍA.** Sobre F5-A, F5-DECISIONS-01, F5-B1 y F5B1-01/02 locales; sin
staging, commit, push ni despliegue. F5 **no** completada: **F5-C** (cobros, implementada después: ver arriba) y
**F6** pendientes. Decisión:
[ADR-058 § F5-B2](docs/decisions/ADR-058-financial-integration-security-boundary.md); reglas en
[Seguridad § F5-B2](docs/architecture/security.md#facturación-electrónica-integrada-zh-platform-f5-b2); contrato en
[Contratos](docs/architecture/contracts.md#frontera-financiera--apiintegrationv1finance-zh-platform-f5-a).

- **Implementado:** `POST /api/integration/v1/finance/invoices` y `GET …/invoices/{externalOperationId}`; orquestación
  idempotente por el ejecutor financiero con los casos de uso existentes (`OpenCashSessionCommand` en cero,
  `CalculateSalesInvoiceQuery`, `CreateSalesDraftCommand` a crédito, `AuthorizeSalesInvoiceCommand`); emisor, contexto,
  comprobante 01, IVA, forma de cobro Crédito y forma de pago SRI resueltos por el ERP; cartera por el saldo íntegro;
  contabilización y comprobante electrónico por los motores existentes; estado SRI leído en vivo.
- **Persistencia nueva:** tabla `financial_invoice_correlations` (baseline única, aditiva): única por
  `external_operation_id` y por factura; emisor y contexto originales, identidad técnica y operativa, huella canónica,
  borrador/factura, estado, intentos, fallo, arrendamiento y evidencia temporal.
- **Correcciones F5B2-01/02/03 (2026-12-13):** vínculo persistente e inmutable `sales_invoices.financial_correlation_id`
  (índice único parcial, baseline única) fijado solo por el servidor en el `INSERT` del borrador; la base impide un
  segundo borrador con el arrendamiento vencido; se elimina la recuperación por notas; un rechazo solo cambia de huella
  sin borrador vinculado. Verificación focal: `FinancialInvoiceIntegrationHttpTests` 17/17; regresión API afectada
  122/122; Application Ventas/Integración 630/630; Domain Ventas 233/233; `ERP.Architecture.Tests` 173/173.
- **F5-DECISIONS-02 (2026-12-13):** en V1 la facturación es solo manual, individual y supervisada; masiva y automática
  programada son FUTURE ([F5-D10](docs/future-platform/ZH-ERP-PLATFORM-INTEGRATION-ARCHITECTURE-01.md#decisiones-complementarias-f5-f5-decisions-01)).
- **No implementado:** cobros (F5-C), facturación masiva interna, renovaciones, programación comercial, pantallas de
  Platform; **cierre automático de la caja dedicada** (sin condición segura sin arqueo automatizado: la sesión queda
  abierta e identificable, decisión operativa pendiente). Motores fiscales, contables, de caja, inventario y precisión
  sin cambios. Pendiente la confirmación profesional/vigencia normativa (LRTI art. 61 num. 6; RCV art. 17 lit. e;
  transmisión inmediata desde enero de 2026) antes de producción.
- **Verificación local (agente), PostgreSQL desechable, SRI simulado solo en puertos externos (certificado, firma,
  SOAP de recepción/autorización):** `FinancialInvoiceIntegrationHttpTests` 14/14; regresión API afectada 110/110 (F2,
  F5-A, F5-B1, F5-B2, política comercial, catálogo, reintento de autorización de Ventas, First Run); OpenAPI, matriz de
  errores y snapshot 423/423 (inventario 578 operaciones); Application integración/política comercial/Ventas 640/640 y
  huella canónica 2/2; Infrastructure focal 138/138 (registro, baseline/esquema, `IgnoreQueryFiltersAudit`);
  `ERP.Architecture.Tests` 173/173; `architecture:check` PASS; `check-architecture-guardrails.ps1` e
  `check-identity-guardrails.ps1` OK; `git diff --check` OK.
- **Pendiente:** auditoría independiente, commit autorizado y CI. Dashboard no regenerado. V1 **75/75**, núcleo
  **43/43**, producción **NO-GO**, sin cambios.

## ZH-PLATFORM-F5-B1 — Identidad operativa financiera de servicio — IMPLEMENTADA / PENDIENTE DE AUDITORÍA (2026-12-13)

**F5-B1 IMPLEMENTADA / PENDIENTE DE AUDITORÍA.** Sobre F5-A y F5-DECISIONS-01 locales; sin staging, commit, push ni
despliegue. F5 **no** completada: **F5-B2** (facturación, emisión, idempotencia y consulta), **F5-C** (cobros) y
**F6** pendientes. Decisión: [ADR-058 § F5-B1](docs/decisions/ADR-058-financial-integration-security-boundary.md);
reglas en [Seguridad § F5-B1](docs/architecture/security.md#identidad-operativa-de-servicio-y-contexto-de-ejecución-zh-platform-f5-b1)
e [IDENTITY.md](docs/IDENTITY.md#modelo-backend-identity_users); principio en F5-D13.

- **Implementado:** `identity_users.kind` (`Human`/`Service`, baseline única, aditivo); identidad de servicio sin
  contraseña ni correo, aprovisionada y revocada solo con `financial-service-identity-provision`/`-deactivate`
  (tenant protegido, actor AdminGlobalCore, `--confirm`); exclusión central de login, login global, recuperación, IAM,
  tokens humanos, refresh, `UserSession`, membresías y roles globales; `Finance:OperatorUserId` en la configuración
  protegida; `FinancialContextValidator` compartido (configuración inválida vs indisponibilidad); contexto de ejecución
  `AsyncLocal` con prioridad en los cuatro servicios de contexto, lista cerrada de operaciones con permiso `perm:*` de
  la identidad operativa y guards de empresa/sucursal; caja dedicada (solo la sesión propia en la caja/punto
  configurados; apertura preparada en cero). La consulta F5-A añade `operatorUserId` y `dedicatedCashSession` y sigue
  siendo de solo lectura.
- **No implementado (alcance excluido):** facturas, cobros, facturación masiva, renovaciones, endpoints de apertura o
  cierre remoto, automatización del ciclo de caja y arqueos (F5-B2), pantallas de Platform; motores fiscales,
  contables, de inventario y precisión sin cambios. Scopes de facturas y cobros siguen sin operación.
- **Migración:** columna `identity_users.kind integer NOT NULL DEFAULT 0` en `InitialProductionBaseline` (Up, Designer
  y snapshot; diff aditivo). Una base ya migrada no la recibe: requiere instalación limpia o SQL aditivo con
  autorización expresa ([despliegue](docs/deployment/README.md#integración-zh-platform-zh-platform-f2)).
- **Verificación local (agente), PostgreSQL desechable (Testcontainers), sin suites completas:** API focal
  687 pruebas (F2, F3, F4, F5-A 17, F5-B1 16, IAM, Auth, sesiones, jobs Hangfire, OpenAPI, matriz de errores):
  685/687; los 2 fallos (`CommercialEntitlementsHttpTests`) eran un **defecto de F5-A** no cubierto por su regresión
  (acción `IntegrationFinance.GetContext` sin exención comercial) → corregido en `CommercialEnforcementExemptions` y
  snapshot `companies-openapi.json` regenerado (+ etiqueta `IntegrationFinance`); clases afectadas 22/22; Application
  política comercial 132/132; Domain `Access` 43/43 (4 nuevas); Application integración/IAM/Auth/auditoría/empleados/
  setup/Caja 586/586; Infrastructure focal 203/203 (registro, tokens, sesiones, baseline, readiness, `IgnoreQueryFiltersAudit`);
  `ERP.Architecture.Tests` 173/173; `architecture:check` PASS (0 nuevas); `check-architecture-guardrails.ps1` e
  `check-identity-guardrails.ps1` OK; `git diff --check` OK.
- **Correcciones de revisión (F5B1-01, F5B1-02):** autorización técnica por operación —
  `FinancialAutomationOperation.RequiredScope`, validado con la misma regla de F2/F5-A (token + configuración vigente,
  `IIntegrationCallerContext.HasScope`) además del permiso operativo; la apertura interna de caja exige
  `integration.finance.invoices.create` (un cliente con solo `context.read` no escribe). El validador comprueba que el
  perfil de la membresía exista, esté activo y sea del tenant y la empresa configurados (`finance.operatorProfileInvalid`,
  `finance.operatorProfileInactive`; la FK compuesta empresa+perfil ya impide en PostgreSQL un perfil inexistente o de
  otra empresa). Verificación: F5-A + F5-B1 HTTP 37/37 (4 nuevas), F2 34/34, Application integración 116/116,
  `ERP.Architecture.Tests` 173/173, `architecture:check` PASS, `check-architecture-guardrails.ps1` e
  `check-identity-guardrails.ps1` OK. Sin endpoints nuevos ni migraciones.
- **Pendiente:** auditoría independiente, commit autorizado y CI. Dashboard no regenerado. V1 **75/75**, núcleo
  **43/43**, producción **NO-GO**, sin cambios.

## ZH-PLATFORM-F5-A — Frontera de seguridad financiera — IMPLEMENTADA / PENDIENTE DE AUDITORÍA (2026-12-13)

**F5-A IMPLEMENTADA / PENDIENTE DE AUDITORÍA.** F5 **no** completada: F5-B (facturas) y F5-C (cobros) no iniciadas.
Sin staging, commit, push ni despliegue. Base `main` `ac1394616`. Autorizada por el propietario (orden
ZH-PLATFORM-F5-A) conforme a ERP FIRST, F0-D03, F0-D08, D18, D19, ADR-ERP-001 y ADR-ERP-002. Decisión:
[ADR-058](docs/decisions/ADR-058-financial-integration-security-boundary.md); reglas en
[Seguridad § Frontera financiera](docs/architecture/security.md#frontera-financiera-zh-platform-f5-a); contrato en
[Contratos](docs/architecture/contracts.md#frontera-financiera--apiintegrationv1finance-zh-platform-f5-a); operación en
[Deployment](docs/deployment/README.md#integración-zh-platform-zh-platform-f2).

- **Identidad `Financial`:** un único tenant protegido de ZH, una única empresa facturadora, sin comodines ni
  exclusiones, y `Finance` (sucursal, caja, punto de emisión) explícito; otra forma invalida el cliente. Un cliente
  administrativo con `Finance` es inválido. Ámbito administrativo de F2 y protección de tenants de ZH sin cambios.
- **Scopes:** `integration.finance.context.read` con operación; `integration.finance.{invoices,collections}.
  {create,read}` reservados (sin política ni endpoint). Política financiera = `IntegrationBearer` + identidad
  `Financial` vigente + scope, revalidados por petición.
- **`GET /api/integration/v1/finance/context`:** contexto solo desde la configuración del cliente, validado contra la
  persistencia; incoherencia → 409 `INTEGRATION_FINANCE_CONTEXT_INVALID` uniforme; contexto coherente → 200 con
  `availability` y códigos (estados activos + company-readiness reutilizado dentro de `JobExecutionContext`, abortando
  si el contexto ambiente difiere). `X-Company-Id`/`X-Branch-Id` descartados en la ruta financiera. Sin escrituras,
  sesiones, aperturas de caja ni secuenciales; `Available` no autoriza facturas ni cobros.
- **Sin cambios** en motores fiscales, contables, financieros, ventas, cartera, caja, inventario ni precisión; sin
  migraciones; F3/F4 sin cambios; `ICurrentTenant`/`ICurrentCompany`/`ICurrentUser` no sustituidos globalmente.
- **Identidad operativa:** los motores de caja/ventas persisten un usuario operativo (`CashSession.UserId`
  obligatorio, sesión abierta única por usuario). Principio aprobado en F5-D13; implementación pendiente de F5-B1.
  F5-A no crea usuarios ficticios.
- **Verificación local (agente), PostgreSQL desechable (Testcontainers), sin suites completas:** API focal
  790/790 (F5-A 17/17, F2, matriz de errores, OpenAPI 576 operaciones, catálogo, `IntegrationCompany*`); Application integración
  116/116 (4 nuevas); Infrastructure focal 109/109 (registro, token, ámbito, `IgnoreQueryFiltersAudit`, readiness);
  `ERP.Architecture.Tests` 173/173; `architecture:check` PASS (0 nuevas); `check-architecture-guardrails.ps1` e
  `check-identity-guardrails.ps1` OK; `git diff --check` OK.
- **Pendiente:** auditoría independiente, commit autorizado y CI. Dashboard no regenerado. V1 **75/75**, núcleo
  **43/43**, producción **NO-GO**, sin cambios.

**F5-DECISIONS-01 (2026-12-13, documental):** decisiones complementarias F5-D01–F5-D16, autoridad y persistencia
Platform/ERP y alcance futuro de configuración de Platform consolidados en el
[contrato F0](docs/future-platform/ZH-ERP-PLATFORM-INTEGRATION-ARCHITECTURE-01.md#decisiones-complementarias-f5-f5-decisions-01).
Estado F5: F5-A implementación local con pruebas reportadas (arriba); **F5-B1** identidad operativa y gestión segura
del contexto automatizado (diseño técnico pendiente); **F5-B2** contratos de facturación, emisión, idempotencia y
consulta; **F5-C** cobros integrados; **F6** validación integral. Pendiente la comprobación normativa oficial del
momento tributario de emisión en servicios recurrentes; la facturación no se condiciona indiscriminadamente al pago
y la renovación comercial depende del resultado financiero verificado en ERP y de las condiciones comerciales
aplicables. ERP FIRST, Standalone, V1 funcional congelada y producción NO-GO se mantienen.

## ZH-PLATFORM-F4 — Límites y aprovisionamiento automatizado — PUBLICADO (`ac1394616`, CI #1312 SUCCESS) (2026-12-12)

**Publicación (registrada 2026-12-13):** commit `ac1394616c586e765f3e517c29a54c67665c65eb` en `main`, CI #1312
SUCCESS, verificado en GitHub. Lo que sigue conserva la evidencia local previa a la publicación.

**F4 completo (F4-A + F4-B) IMPLEMENTADO / PENDIENTE DE AUDITORÍA Y CI.** Sin commit; sin cierre ni autorización de
producción. F4-A se detalla en la sección siguiente.

**ZH-PLATFORM-F4-B — Aprovisionamiento automatizado.** Autorizado por el propietario (orden ZH-PLATFORM-F4-B) conforme
a ERP FIRST, D13, F0-D07, ADR-055 y ADR-056. Decisión: [ADR-057](docs/decisions/ADR-057-automated-tenant-provisioning.md);
reglas en [Seguridad § Aprovisionamiento automatizado](docs/architecture/security.md#aprovisionamiento-automatizado-zh-platform-f4-b);
contrato en [Contratos](docs/architecture/contracts.md#aprovisionamiento--apiintegrationv1provisioning-zh-platform-f4-b);
operación en [Deployment](docs/deployment/README.md#aprovisionamiento-automatizado-de-clientes-zh-platform-f4-b).

- **Orquestador persistente** (`tenant_provisionings`): etapas confirmadas por transacción propia bajo bloqueo de fila
  (tenant inactivo → proyección F3 → empresa, bootstrap y administrador → invitación → credenciales → activación);
  idempotencia por `(client_id, idempotency_key)` + hash canónico; recuperación desde la etapa confirmada; nunca
  adopta recursos existentes ni elimina recursos.
- **Bloqueo operativo:** tenant inactivo hasta la activación; `PUT …/tenants/{id}/activate` rechaza un tenant con
  aprovisionamiento pendiente. Activación bajo el bloqueo comercial F4-A con verificación de credenciales,
  membresía, empresa, derechos y límites; repetirla no rehabilita.
- **Invitación** con finalidad propia (hash, un solo uso, 24 h, reemisión revoca, `no-store`) y
  `POST /api/v1/auth/accept-invitation` sin sesión. **Auditoría persistente** `tenant_provisioning_events` que
  sobrevive al rollback, sin secretos.
- **Contrato:** 4 operaciones y 4 scopes `integration.provisioning.*`; 7 códigos `PROVISIONING_*` en catálogo y
  matriz; baseline única ampliada de forma solo aditiva (3 tablas en Up/Down, Designer y snapshot).
- **Evidencia local** (Release, PostgreSQL desechable de Testcontainers; sin suites completas):
  `TenantProvisioningHttpTests` 23/23 (incluye F4B-01/F4B-02 de la auditoría: replay y recuperación tras el
  vencimiento, ámbito excluido o protegido; integral, idempotencia y concurrencia, conflicto de clave, recuperación tras
  las etapas 3 y 4, rollback por límite, SEC-06, bloqueo, invitaciones, activación idempotente, ámbito y secretos);
  API focal 549/549 (F2, F3, F4-A, identidad, matriz de errores, OpenAPI 575 operaciones); Application focal 717/717
  y 200/200 tras los ajustes (incluye `TenantProvisioningStandaloneTests`); Infrastructure focal 117/117 (First Run,
  atomicidad, baseline SQL); `ERP.Architecture.Tests` 173/173; `architecture:check` PASS (0 nuevas);
  `check-architecture-guardrails.ps1` y `check-identity-guardrails.ps1` OK; manifiesto `api-01` 397 PASS;
  `git diff --check` OK.
- **Pendiente:** auditoría independiente, commit autorizado y CI. F5 y F6 sin autorización. V1 **75/75**, núcleo
  **43/43**, producción **NO-GO**, sin cambios.

## ZH-PLATFORM-F4-A — Límites comerciales cuantitativos — IMPLEMENTADO / PENDIENTE DE AUDITORÍA Y CI (2026-12-12)

**IMPLEMENTADO / PENDIENTE DE AUDITORÍA Y CI.** Base `main` `6d097f57b` (F3 publicado, CI #1311 SUCCESS), sin
commit. Autorizado por el propietario (orden ZH-PLATFORM-F4-A; First Run: opción 2) conforme a ERP FIRST,
F0-D06, D08, D12 y ADR-055. Decisión: [ADR-056](docs/decisions/ADR-056-commercial-quantitative-limits.md); reglas en
[Seguridad § Límites comerciales](docs/architecture/security.md#límites-comerciales-por-tenant-zh-platform-f4-a);
contrato en [Contratos](docs/architecture/contracts.md#consumo-comercial--apiintegrationv1tenantstenantidusage-zh-platform-f4-a);
procedimiento en [Deployment](docs/deployment/README.md#instalación-inicial-y-paso-a-managedsaas-zh-platform-f4-a).

- **Proyección (fuente única):** `limits` obligatorio (`companies`, `users`, `branches`, `warehouses`: entero ≥ 0
  o `"unlimited"`; omitido/`null` → `missing_limit`, otro → `invalid_limit`) en validación, hash canónico y
  efectivo, persistencia (`max_*`, `NULL` = ilimitado, `CHECK ≥ 0`), historial, snapshot y estado. Baseline
  única editada de forma solo aditiva (columnas y `CHECK` en Up, Designer y snapshot).
- **Conteo real:** empresas `is_active` (suspensión operativa cuenta), identidades distintas con membresía
  activa sin globales ni técnicas, sucursales y bodegas activas; recursos obligatorios incluidos.
- **Control único** `ICommercialLimitGuard` + `CommercialUsageStore`: bloqueo `pg_advisory_xact_lock` por tenant
  de `AcquireDefaultProvisioningLockAsync`, lectura persistente bajo bloqueo en la transacción de la escritura;
  publicación serializada con el mismo bloqueo (advisory → fila) y rechazo `limit_below_usage` sin aplicar.
  Integrado en aprovisionamiento (empresa administrada/automática, creador, administrador inicial), bootstrap
  (sucursal y bodega principales), reactivación de empresa, membresías (incluida la creación delegada),
  sucursales y bodegas. Standalone y exentos sin cambios (sin bloqueo ni transacción adicional).
- **Contrato:** `GET /api/integration/v1/tenants/{tenantId}/usage` (`integration.usage.read`, ámbito F2; solo
  agregados); códigos `COMMERCIAL_LIMIT_EXCEEDED` (409) y `COMMERCIAL_LIMIT_UNAVAILABLE` (403) en catálogo y
  matriz; OpenAPI +1 operación (570; documentadas 566; 2xx con envelope 562; Integraciones 70).
- **First Run en ManagedSaaS:** rechazo controlado y rollback completo (sin bypass); procedimiento Standalone →
  ManagedSaaS documentado con la advertencia de la marca irreversible.
- **Evidencia local (Release, PostgreSQL desechable de Testcontainers; sin suites completas):**
  `CommercialLimitsHttpTests` 16/16 (conteos y aislamiento, usuario compartido, alta y reactivación al límite de
  sucursales/bodegas/usuarios, último cupo concurrente, reducción concurrente con creación, rollback del
  aprovisionamiento por empresa/sucursal/bodega, validación, estados, contingencia y exención);
  `FirstRunCommercialLimitsPostgreSqlTests` (ManagedSaaS: rechazo y rollback completo). Regresión: Application focal
  285/285 (incluye `CommercialLimitGuardTests` y F3); Infrastructure focal 34/34 (First Run Standalone, atomicidad del
  aprovisionamiento, caché F3); API focal 539/539 (F3 con `HasPendingModelChanges=false`, seguridad de integración,
  identidad de empresa, matriz de errores, OpenAPI, sucursales, bodegas, membresías, usuarios); snapshots OpenAPI 6/6
  sin cambios; `ERP.Architecture.Tests` 173/173; `architecture:check` PASS (0 nuevas);
  `check-architecture-guardrails.ps1` y `check-identity-guardrails.ps1` OK; manifiesto `--verify-only` `api-01` 382 e
  `infrastructure-06` 286 PASS; `git diff --check` OK.
- **Riesgos residuales:** la auto-sanación del login de un tenant ManagedSaaS sin empresa activa queda sujeta al
  cupo (rechazo controlado); los endpoints afectados no declaran en OpenAPI los dos códigos comerciales (mismo
  criterio que F3); bases de desarrollo existentes no reciben las columnas `max_*` (misma baseline).
- **Pendiente:** auditoría independiente, commit autorizado y CI (F4-B en la sección anterior). F5 y F6 sin autorización. V1 **75/75**,
  núcleo **43/43**, producción **NO-GO**, sin cambios.

## ZH-PLATFORM-F3 — Cumplimiento comercial por tenant — PUBLICADO / CERRADO TÉCNICAMENTE (CI #1311 SUCCESS, 2026-12-12)

**Cierre técnico (2026-12-12, F4-A):** publicado en `main` como `b80963745` (`feat(platform): enforce local
commercial entitlements`), `37aabf580` (`fix(platform): remove trailing blank line`) y `6d097f57b`
(`fix(tests): align worker and initial load fixtures with F3`); CI #1311 SUCCESS sobre `6d097f57b`. La
entrega F4-A amplía su proyección sin cambiar su mecanismo de seguridad ([ADR-056](docs/decisions/ADR-056-commercial-quantitative-limits.md)).

**Registro original de la implementación** (base `main` `3ea9c7945`, F1 y F2 publicados).
Autorizado por el propietario con las decisiones A–E
([ADR-055](docs/decisions/ADR-055-commercial-entitlements-local-enforcement.md)); reglas en
[Seguridad § Cumplimiento comercial](docs/architecture/security.md#cumplimiento-comercial-por-tenant-zh-platform-f3),
contrato en [Contratos](docs/architecture/contracts.md#derechos-comerciales--apiintegrationv1tenantstenantidentitlements-zh-platform-f3),
despliegue en [Deployment](docs/deployment/README.md#modalidad-de-despliegue-y-derechos-comerciales-zh-platform-f3).

- **Corrección CI #1308 (incluida en esta entrega, sin commit separado):** única falla
  `ApiErrorContractTests.La_matriz_cubre_todos_los_codigos_de_error`: la matriz canónica no incluía los códigos
  F2 `INTEGRATION_INVALID_CLIENT` (401, categoría Authentication) e `INTEGRATION_HTTPS_REQUIRED` (403,
  Authorization). Añadidos con las constantes oficiales; `ApiErrorStatus` ya los resolvía así; comportamiento
  HTTP de F2 sin cambios. Los seis códigos F3 entran en la matriz desde el inicio.
- **Modalidad:** `Erp:DeploymentMode` (`Standalone` por defecto, `ManagedSaaS`) + marca persistente
  `deployment_mode_state` (API y worker); nunca baja a Standalone por error de configuración; liberación solo
  con `deployment-mode-release --confirm` fuera de línea (fila conservada).
- **Persistencia (baseline única, greenfield):** `tenant_entitlement_projections`, `tenant_entitlement_projection_changes`
  y `deployment_mode_state` trasplantadas a `InitialProductionBaseline` (Up/Down, Designer y snapshot; diff solo
  aditivo, generado en copia desechable). Bases existentes: procedimiento no destructivo en Deployment.
- **Publicación** `PUT/GET /api/integration/v1/tenants/{tenantId}/entitlements` (scopes
  `integration.entitlements.write|read`, identidad, ámbito y auditoría de F2): atómica, monotónica,
  idempotente, conflictos y versiones antiguas rechazadas, historial de cambios efectivos, hash canónico de
  identificación (la autenticidad es del canal).
- **Cumplimiento:** puerto único `IExternalEntitlementService` (sustituye el adaptador permisivo y la referencia
  inexistente `ITenantCapabilities`); política canónica derivada del catálogo F1; middleware antes de RBAC y
  techo en `RuntimePermissionAuthorizer` antes del bypass Admin; menú, sesión, permisos propios, catálogo de
  permisos, asignación (rechazo de concesiones nuevas, conservación y recuperación sin conceder), auditoría
  de perfil, roles del maestro compartido e indicadores del Dashboard. Excepciones declaradas por acción:
  consulta histórica (B), continuidad y correcciones vinculadas (A); suspensión (C); exención explícita de
  tenants de ZH (D); vigencia y contingencia (E). `journal-entries/by-source` acreditada al diario por evidencia
  (catálogo: 154 accredited, 0 ambiguous).
- **Caché:** versión por tenant en el almacén SEC-06 (Redis entre instancias) e invalidación en dos fases; si la
  confirmación falla tras el commit, o la versión no puede leerse, se lee PostgreSQL.
- **Frontend:** estado comercial en sesión y aviso global, refresco de sesión/menú ante 403 comercial, matriz de
  perfiles (acciones no concedibles deshabilitadas, rechazos comerciales), Dashboard sin bloques no contratados.
- **Evidencia local (Release, PostgreSQL desechable de Testcontainers; sin suites completas):**
  `CommercialEntitlementsHttpTests` 12/12 (instalación nueva con la baseline y `HasPendingModelChanges=false`,
  integridad referencial, modalidad y reinicio, publicación atómica/idempotente/monotónica con historial,
  validación y ámbito, 12 publicaciones concurrentes, planes personalizados, Admin bajo el techo, barrido de
  354 combinaciones acción/método por API directa sin derechos → 403 comercial, ausencia, exención ZH,
  suspensión/recuperación, retiro con conservación RBAC, fallo de invalidación tras el commit, cobertura
  total de la política); `CommercialEntitlementPolicyTests` 12/12; `LocalProjectionEntitlementServiceTests` 4/4.
  Regresión directa: Domain Kernel 70/70; Application focal 194/194; Infrastructure navegación + caché 16/16;
  API (F3, `IntegrationSecurityHttpTests`, `InternalCapabilitiesHttpTests`, `CrossCompanyAdminPrivilegeHttpTests`,
  integración de empresas, `ApiErrorContractTests`, snapshot de empresas) 359/359; OpenAPI
  (`OpenApiContractTests` + snapshots de empresas e inventario + matriz de errores) 391/391 tras ajustar los
  inventarios (+2 operaciones: total 567→569, documentadas 563→565, 2xx con envelope 559→561, Integraciones
  67→69); snapshots `companies-openapi.json`/`stock-openapi.json` sin cambios. `ERP.Architecture.Tests` 173/173;
  `architecture:check` PASS (0 nuevas); `check-architecture-guardrails.ps1` y `check-identity-guardrails.ps1` OK;
  manifiesto (`--verify-only`) `api-01` 366 y `infrastructure-05` 206 PASS; `git diff --check` OK. Frontend:
  `tsc -b` OK, ESLint sin errores, vitest focal 150/150 (sesión, API, guardas de ruta, acceso, Dashboard).
- **Riesgos residuales:** la revocación entre instancias depende de Redis (sin Redis solo instancia única,
  igual que SEC-06); una confirmación de invalidación fallida mantiene lecturas a PostgreSQL hasta 15 min
  (correcto, más carga); acciones con acceso limitado muestran botones de creación que el backend rechaza con
  mensaje (no se rediseñaron pantallas); `AppLayout.test.tsx` falla desde `3e19e593b` (guard `useBlocker` con
  `MemoryRouter`, ajeno a F3). Bases de desarrollo existentes no reciben las tablas (mismo id de baseline).
- **Cierre:** publicado y validado por CI #1311 SUCCESS (ver arriba). V1 **75/75**, núcleo **43/43**, producción
  **NO-GO**, sin cambios.

## ZH-PLATFORM-F2 — Seguridad de la integración ERP ↔ Platform — PUBLICADO (2026-12-12)

**Conciliación 2026-12-12 (F3):** auditado y publicado en `main` como `3ea9c7945`; CI #1308 con una única falla (matriz de
códigos de error sin `INTEGRATION_INVALID_CLIENT`/`INTEGRATION_HTTPS_REQUIRED`), corregida dentro de la entrega F3.
Las líneas siguientes conservan el registro de implementación a su fecha.

**IMPLEMENTADO / PENDIENTE DE AUDITORÍA Y CI.** Base `main` `a06fe2e01` (F1-CI-FIX; CI #1307 en
ejecución al iniciar), sin commit. Diseño F2 y decisiones D1 (auditoría por logs estructurados + actor
persistido; auditoría persistente en F4), D2 (reglas del usuario creador) y D3 (manifiesto CI y snapshot
OpenAPI) aprobados por el propietario. Reglas y modelo:
[Seguridad § Identidad técnica de integración](docs/architecture/security.md#identidad-técnica-de-integración-zh-platform-f2--implementado-pendiente-de-auditoría-y-ci);
contrato HTTP: [Contratos](docs/architecture/contracts.md#integration-api--apiintegrationv1); despliegue:
[Deployment](docs/deployment/README.md#integración-zh-platform-zh-platform-f2).

- **Identidad técnica separada:** esquema JWT `IntegrationBearer` (clave exclusiva, emisor/audiencia
  propios, 10 min, HS256 estricto) junto al esquema humano por defecto, sin cambios de autenticación
  humana ni RBAC. Emisión única `POST /api/integration/v1/token` con credenciales de cliente (verificador
  SHA-256, comparación en tiempo constante, 401 uniforme, límites por IP y por identidad técnica), sin
  refresh tokens. Clientes por configuración, sin tablas ni migraciones; revocación por `Enabled`/
  `CredentialVersion` revalidada en cada petición; rotación de secreto y de clave de firma con
  transición acotada. El claim `integration_api` ya no concede acceso.
- **Nueve operaciones, nueve scopes** (`IntegrationScopes`), cada una con `IntegrationApi` + su política
  de scope; ámbito tenant/empresa (`IntegrationAccessScope`) contra la pertenencia real; fuera de ámbito
  = 404; tenant global y tenants protegidos de ZH excluidos siempre; actor técnico en
  `CreatedBy`/`UpdatedBy`. Alta de empresa (D2): rol solo `Admin`, tenant activo, creador activo, no
  global y miembro activo del tenant; rechazo previo al aprovisionamiento, sin efectos.
- **Separación administrativa/financiera:** `Kind` `Administrative`/`Financial`; la financiera solo puede
  apuntar al tenant protegido de ZH y a empresas explícitas y no tiene scopes en F2 (F5).
- **HTTPS y ERP autónomo:** HTTP rechazado (403) antes de autenticar o leer el cuerpo, sin redirección;
  `X-Forwarded-Proto` solo de proxies declarados. Integración deshabilitada por defecto; configuración
  ausente o inválida = integración cerrada sin impedir el arranque.
- **Corrección incidental (F2, propia):** instantes `NotAfterUtc` leídos por el binder como hora local
  se normalizan a UTC; sin zona se rechazan (ADR-034, guardrail `DateTimeCompanyClockGuardrailTests`).
- **Evidencia local (Debug, PostgreSQL desechable):** nuevas — `IntegrationSecurityHttpTests` 27/27,
  `IntegrationClientRegistryTests` + `IntegrationTokenServiceTests` 30/30,
  `IntegrationCompanyCreationSecurityTests` + `IntegrationAccessScopeTests` (Application focal 67/67 con
  `IntegrationBrandingJsonTests`, `IntegrationTaxIdValidationTests` y `MessageCatalog`). Regresión
  directa: `IntegrationCompanyActivationHttpTests`, `IntegrationCompanyBrandingJsonHttpTests`,
  `IntegrationCompanyTaxIdHttpTests`, `InternalCapabilitiesHttpTests` (catálogo F1 con identidad técnica),
  `CompanyIdentityUpdateHttpTests`, `CompanyInitialAdministratorHttpTests` 53/53; Infrastructure
  `IntegrationCompanyActivationIsActiveTests` + `CompanyPauseAutomaticProcessingPostgreSqlTests` 21/21;
  `AppSettingsLoggingConfigurationTests` 1/1. Snapshot `companies-openapi.json` regenerado con
  `ZH_UPDATE_SNAPSHOTS=1` (tag `Integration` y nuevo tag `IntegrationToken`) y `CompaniesApiSurfaceSnapshotTests`
  + `StockApiSurfaceSnapshotTests` 6/6 sin actualización. OpenAPI (`ERP.API.Tests.Swagger`): primera ejecución 119/124 por la superficie nueva (inventario 566→567, 2xx con envelope 558→559, Integraciones 66→67; `IntegrationToken_Issue` en las listas cerradas de operaciones públicas con 401 de caso de uso y 403 HTTPS; prueba de 401 sin token por HTTPS); tras ajustarlas, 125/125 junto con F2 HTTP 27/27 y snapshot 3/3 (155/155).
  `ERP.Architecture.Tests` 173/173; `architecture:check` PASS (0 nuevas); `check-architecture-guardrails.ps1`
  y `check-identity-guardrails.ps1` OK; manifiesto `backend-test-groups.json` (`--verify-only`)
  `api-03` y `infrastructure-08` PASS; `git diff --check` OK. Sin suites completas.
- **Limitaciones y condiciones:** revocación/rotación por variables de entorno exige reiniciar todas las
  instancias (no instantánea global); límite por IP por instancia, por identidad distribuido solo con
  Redis; TLS en proxy exige declararlo en `ForwardedHeaders`; retención de auditoría = logs de la API
  (14 archivos diarios); el creador debe ser miembro previo del tenant, por lo que la primera empresa de
  un tenant nuevo por integración queda para F4.
- **Corrección de auditoría (2026-12-12, sin commit):**
  - **OBS-01:** verificado con el binder y la recarga reales. Con `IOptionsMonitor`, un indicador o
    instante no convertible lanzaba dentro del callback de recarga antes de notificar (quedaban vigentes
    las credenciales anteriores) y al arrancar impedía resolver el registro; un entero no convertible
    descartaba el cliente en silencio. Ahora indicadores, versiones y límites se leen como texto y se
    validan; los instantes siguen siendo `DateTime` UTC (ADR-034); el registro enlaza la sección en cada
    recarga bajo control propio, siempre sustituye la instantánea y detecta los elementos que el binder
    descarta. Inválido = integración o cliente cerrados, registrado sin valores.
  - **OBS-02:** confirmado que contar antes de verificar permitía agotar la cuota de una identidad legítima
    con credenciales incorrectas. Ahora: intentos fallidos por par identidad + IP (reserva previa y
    devolución en éxito, patrón SEC-A01) y emisiones por identidad contadas solo tras credenciales válidas;
    respuestas no enumerables y sin secretos en logs.
  - **OBS-03:** `ProtectedTenantIds` obligatorio para habilitar la integración (también con listas
    explícitas); una lista administrativa que nombra un protegido o permite y excluye el mismo tenant
    invalida el cliente; una empresa de ZH nombrada en `CompanyScope` se rechaza por su tenant real.
    Separación financiera sin cambios.
  - **Evidencia:** `IntegrationClientRegistryTests` + `IntegrationTokenServiceTests` 50/50 (incluye binder y
    recarga reales); `IntegrationSecurityHttpTests` 34/34 (nuevas configuraciones inválidas y casos de
    protección); regresión de las clases de integración migradas y del catálogo F1 28/28;
    `ERP.Architecture.Tests` 173/173; `architecture:check` PASS, guardrails de arquitectura e identidad OK,
    `git diff --check` OK. Sin cambios del contrato HTTP (el controlador de emisión solo pasa la IP de
    transporte): OpenAPI y snapshots no se repiten.
  - **CI #1307** (sobre F1-CI-FIX): API-01–04 PASS (snapshot F1 validado por API-02); Infrastructure-01
    CANCELLED (457 PASS antes de la cancelación), CI Gate FAIL por cancelación; sin relanzar por instrucción
    del propietario.
- **Pendiente:** auditoría independiente, commit autorizado y CI. F3–F6 sin autorización. V1 **75/75**,
  núcleo **43/43**, producción **NO-GO**, sin cambios.

## ZH-PLATFORM-F1 — Catálogo funcional oficial del ERP — PUBLICADO (2026-12-12)

**Conciliación 2026-12-12 (F3):** publicado en `main` (`11d00fe74`, `b5e1de94d`, `a06fe2e01`). F3 acreditó
`journal-entries/by-source` al diario (0 ambiguas). Las líneas siguientes conservan el registro a su fecha.

**IMPLEMENTADO / PENDIENTE DE AUDITORÍA Y CI.** Base `main` `ed4eaea89` (CI #1305 SUCCESS); commit local
`11d00fe74` sin push; perfeccionamiento posterior sin commit.
Implementación autorizada por el propietario con las decisiones D01–D03 de F1, registradas con la
estructura, la convención de claves y las reglas en [Arquitectura § Catálogo funcional y
capacidades](docs/architecture/architecture.md#catálogo-funcional-y-capacidades-zh-platform-f1). Contrato del
endpoint en [Contratos](docs/architecture/contracts.md#catálogo-funcional--get-apiintegrationv1catalog-zh-platform-f1).

- **Catálogo único en el Kernel:** `ErpCapabilities` (`[Capability]`, claves `modulo.area`) y
  `KernelRegistry.Capabilities`; `FeatureKey`/`RequiresExternalEntitlement` asignados a las 65 pantallas.
  Conciliación del inventario F1.1 contra el registro: 13 módulos, 97 entradas = 32 categorías + 65
  pantallas (F1.1 contaba 96/64: omitía `/suppliers/credits`), 45 capacidades (25 comerciales, 12
  dependencias operativas, 8 procesos internos). La configuración contable mínima (modo, reglas,
  períodos y destinos de cobro) es dependencia operativa; plan de cuentas, asientos manuales y reportes
  contables siguen siendo comerciales (la empresa nueva ya recibe plan, reglas y período por
  `AccountingBootstrapStep`).
- **Contrato v1:** `GetIntegrationCatalogQuery` (Application, solo lectura, `IPlatformScopedRequest`,
  sin repositorios) y `GET /api/integration/v1/catalog` con la política `IntegrationApi` existente.
  Versión `1.0`, orden determinista, fingerprint SHA-256 del contenido, permisos compartidos marcados y
  operaciones derivadas de los metadatos de enrutamiento reales (489 endpoints `perm:*`). Sin tablas, migraciones, frontend, cambios de RBAC ni restricciones comerciales:
  `IExternalEntitlementService` sigue NoOp y menú, catálogo de permisos y autorización no usan la metadata.
- **Evidencia local (Release):** Domain Kernel 65/65 (incluye `KernelCapabilityCatalogTests`);
  Application 42/42 (`IntegrationCatalogTests` 11 y regresión de catálogo de permisos, perfiles,
  navegación y pipeline); API HTTP con PostgreSQL desechable 2/2 (401/403, contrato, sin escrituras);
  `OpenApiContractTests`: 120/123 con el inventario previo; las 3 fallidas eran conteos fijados de
  la superficie (Integraciones 65→66, total 565→566, documentadas 561→562, 2xx con envelope 557→558), actualizados para el
  endpoint autorizado, junto con su caso en contratos representativos (200/403);
  `ERP.Architecture.Tests` 173/173; `architecture:check` PASS (0 violaciones nuevas);
  `check-architecture-guardrails.ps1` OK. Sin suites funcionales completas: las valida el CI oficial.
- **Corrección de auditoría (2026-12-12):** OBS-01 — cada operación distingue `functionalCapability`
  acreditada (`exclusivePermission` o `declaredHandler`, con `HandlersCsv` como evidencia F1.1 a nivel de
  controlador o acción), `relatedCapabilities` indirectas por permisos y `resolution`: 445 `resolved`
  (306 por permiso exclusivo, 139 por acción declarada), 44 `ambiguous` (maestro de socios 28,
  `AccountingController` 14, 2 lecturas con `sales.view`) y 0 `unresolved`; ninguna relación es regla de
  autorización. OBS-02 — pruebas de comportamiento de los consumidores reales: sincronización completa
  del Kernel e idempotencia, filtro real de `NavigationBuilder` (todas las pantallas visibles con sus
  permisos; un permiso comercial muestra solo su pantalla), catálogo de permisos asignables idéntico al
  Kernel y asignación de todas las claves sin rechazos. OBS-03 — el Dashboard no exige regeneración: no es
  autoridad de cierre ([Enforcement](docs/architecture/enforcement.md#sincronización-docs-de-avance)),
  `analyze-api.ps1` está fuera de la orquestación y `FEATURES.md` no cambia. Evidencia de la corrección:
  Domain Kernel 67/67; Application 37/37 (`IntegrationCatalogTests`, `GetPermissionCatalogHandlerTests`,
  `UpsertProfilePermissionsHandlerTests`); Infrastructure Navigation 12/12 (PostgreSQL desechable); API
  HTTP 2/2; Architecture 173/173; `architecture:check`, `check-architecture-guardrails.ps1` y validación
  documental OK. No se repitieron OpenAPI ni suites completas.
- **Perfeccionamiento del catálogo (2026-12-12, autorizado; sobre el commit local `11d00fe74`, sin
  commit nuevo):** semántica de operaciones `accredited`/`inferred`/`shared`/`ambiguous`/`unresolved`
  con `sharedCapabilities` y `SharedHandlersCsv` (evidencia compartida declarada en cada capacidad). De
  las 44 ambiguas: 14 acreditadas (períodos, modo y reglas → configuración contable mínima; asientos →
  `accounting.journal`; configuración de rol cliente/proveedor; contexto de lista de precios y pedido
  de origen → `sales.invoicing`, sin exigir Listas de precios ni Pedidos), 29 compartidas (maestro único
  de socios, 26; consulta de cuentas, 3) y 1 ambigua justificada (`journal-entries/by-source`, sin
  pantalla consumidora). Las 306 por permiso exclusivo pasan a `inferred` (no acreditadas); revisión
  automatizada por controlador sin reasignaciones (excepciones entre módulos documentadas en
  [Arquitectura](docs/architecture/architecture.md#catálogo-funcional-y-capacidades-zh-platform-f1)).
  Totales: 153 `accredited`, 306 `inferred`, 29 `shared`, 1 `ambiguous`, 0 `unresolved`; ninguna
  operación antes resuelta cambió de capacidad. Nuevas reglas de integridad (compartida en ≥ 2
  capacidades, sin contradicción propia/compartida; cada declaración existe y tiene efecto en endpoints
  reales) y escenarios de planes personalizados con las combinaciones no independientes fijadas. La
  prueba de menú conserva la invocación por reflexión de `NavigationBuilder.BuildItemTree` (patrón de
  las pruebas de navegación existentes; el contrato público exige usuario, empresa y permisos
  persistidos, y no se modifica código productivo para facilitarla). Revalidado: Domain Kernel 68/68,
  `IntegrationCatalogTests` 16/16, API HTTP 2/2, guardrails; no afectados y conservados: Infrastructure
  Navigation 12/12, `GetPermissionCatalogHandlerTests`/`UpsertProfilePermissionsHandlerTests`, OpenAPI.
- **Corrección CI #1306 (2026-12-12, ZH-PLATFORM-F1-CI-FIX):** sobre `b5e1de94d`, API-02 526/527; única
  falla `CompaniesApiSurfaceSnapshotTests.Documento_OpenAPI_de_las_rutas_de_empresas_no_cambia`. Causa: el
  resumen XML de `IntegrationController` cambiado en F1 (añade «y catálogo funcional de solo lectura») altera
  la descripción del tag `Integration` en `companies-openapi.json`. Snapshot regenerado con el mecanismo oficial
  (`ZH_UPDATE_SNAPSHOTS=1`): una sola línea cambia (esa descripción); sin cambios de rutas, permisos, esquemas
  ni contratos de empresas. Prueba de la clase sin actualización 3/3 PASS; `git diff --check` OK.
- **Pendiente:** auditoría independiente, commit autorizado y CI. Seguridad productiva del endpoint
  (identidades técnicas, credenciales, alcances) en F2; cumplimiento comercial en F3; F2–F6 sin
  autorización. Hallazgo previo no corregido (fuera de alcance, RBAC): `KernelRegistry.Permissions`
  incluye los nombres de perfil `Contador`/`Facturador` de `InitialProfileBundles`; el contrato publica
  solo permisos en uso y no los expone. V1 **75/75**, núcleo **43/43**, producción **NO-GO**, sin cambios.

## CI-BACKEND-API-OPTIMIZATION-01 — Agrupación de la suite API — CLOSED (2026-12-11)

**CLOSED (2026-12-11).** Commit `161128d3f` publicado en `main`;
[CI #1303](https://github.com/szhinin89/erp-saas/actions/runs/48891771680) **SUCCESS** (verificado de forma
independiente en GitHub). Solo CI: `tools/ci/backend_tests.py`, `backend-test-groups.json`,
`test_backend_tests.py` y `backend-ci.yml`; sin cambios de código ERP, fixtures, aislamiento, golden files,
selector, CI Gate ni publicación. Reglas en [Enforcement](docs/architecture/enforcement.md#suite-backend-agrupada).

Causa. **Comprobado** en CI #1302 (job API `150317967802`, logs revisados en GitHub): un único job API
cancelado a los 25 min 12 s con 2253 PASS y ningún FAIL, que seguía creando contenedores PostgreSQL;
intervalos entre resultados de clases de 866 s (`OpenApiContractTests`), 348 s
(`PurchaseReturnEndToEndTests`) y 210 s (`StockEndpointsHttpContractTests`), entre otros, que pueden
solaparse. **Estimado** por análisis estático del código de pruebas, sin recuento en ejecución: unas
336 instalaciones completas de ERP sobre PostgreSQL, unas 283 de ellas una por caso. Cambios:

- **Agrupación:** `ERP.API.Tests` se reparte en `api-01`…`api-04` por clases explícitas, equilibradas por
  coste observado en CI #1302 (OpenApi y PurchaseReturn en grupos distintos), con el mismo mecanismo que
  Infrastructure: descubrimiento real, contraste del filtro VSTest y TRX sin pruebas omitidas, fallidas ni
  incompletas. Inventario de referencia: 134/134 clases y 2213 casos, sin solapes. 16 grupos; los seis
  golden siguen solo en Windows.
- **Paralelismo:** `max-parallel` de 6 a 8; los jobs adicionales repiten la preparación (más minutos de runner acumulados).
- **Precarga Docker:** imágenes de los builders de Testcontainers del proyecto más `testcontainers/ryuk:0.9.0`
  (Testcontainers 4.3.0; Ryuk activo), 5 intentos de 120 s como máximo y presupuesto total de 300 s;
  agotarlo falla el job como error externo antes de las pruebas.
- **Bloqueos:** `--blame-hang` con 5 min por prueba, solo en los grupos API; timeout del job: 25 min.

| Grupo | PASS | Duración |
|---|---:|---:|
| api-01 | 350 | 9 min 07 s |
| api-02 | 527 | 6 min 14 s |
| api-03 | 793 | 6 min 46 s |
| api-04 | 595 | 5 min 09 s |

Total API: 2265 PASS, 0 fallidas u omitidas (más que los 2213 descubiertos por las teorías expandidas en
ejecución; el TRX exige cada método y caso del inventario). Infrastructure 8/8, RIDE Golden, frontend, Stack
Audit, Architecture e Identity guardrails, precarga Docker y CI Gate en verde; publicación SKIPPED. Del
selector al CI Gate: 20 min 28 s. El grupo API más lento (9 min 07 s) dura un 63,8 % menos que el job API
único de CI #1302, cancelado a los 25 min 12 s: es una comparación observada entre dos ejecuciones, no
una garantía de rendimiento futuro. La estimación previa de 18-19 min para ese grupo resultó conservadora.
Detalle por grupo y conteos de referencia: [Backend CI](docs/ci/BACKEND_TESTS.md).

Siguiente actividad indicada por el propietario: retomar ZH-PLATFORM-F1.1 dentro de
[ZH-PLATFORM-F1](docs/agent/WORK_QUEUE.md#d-ampliaciones-futuras-no-autorizadas); este cierre no autoriza su implementación.

## CI-SELECTIVE-OPTIMIZATION-02 — Activaciones completas innecesarias del CI — CLOSED (2026-12-11)

**CLOSED (2026-12-11).** Publicado en `main` con el commit `4b4e620f5`; el selector y sus pruebas forman
parte del CI #1303 SUCCESS (perfil completo, por modificar herramientas de CI). Perfil documental ampliado
validado con [CI #1304](https://github.com/szhinin89/erp-saas/actions/runs/48899286202) **SUCCESS** sobre
`bdabfa68e` (solo documentación; verificado de forma independiente en GitHub): perfil `documentation`,
backend y frontend omitidos según el plan, seguridad, Stack Audit, Platform hard-gate y validación
documental aprobados, CI Gate SUCCESS y publicación deshabilitada. Del selector al CI Gate: 1 min 46 s,
un 91,4 % menos que el CI completo #1303 (comparación observada entre dos ejecuciones, no garantía).
Siguen fuera de este cierre CI-SELECTIVE-ARCHITECTURE-01 y el falso positivo de CI #1114
([cola](docs/agent/WORK_QUEUE.md)). Siguiente actividad: ZH-PLATFORM-F1.1, sin autorización de implementación.

Causa confirmada de CI #1301 (`3164e56a4`, diez documentos, perfil completo): los tres Markdown de
`docs/future-platform/` estaban fuera de la lista documental de
[`ci_changes.mjs`](tools/ci/ci_changes.mjs). Correcciones (solo selector, pruebas y esta documentación;
reglas en [Enforcement](docs/architecture/enforcement.md#plan-de-ci-y-activación-selectiva)):

- **Documentación:** inventario con `git ls-files`; se admiten el Markdown de 17 carpetas informativas
  de `docs/` y de `RELEASES/`, ocho Markdown explícitos de `docs/` y la evidencia `.txt`/`.log`/`.png`
  de `docs/evidence/`. Siguen en completo las instrucciones de agentes, `docs/ARCHITECTURE-RULES.md`,
  `docs/prompts/`, los datos consumidos por herramientas y lo no listado.
- **Falsos positivos de seguridad (auditoría independiente, OBS-02):** se retiraron las tres
  excepciones por ruta exacta propuestas (`reportScope.tsx`, `expenseSupplierScopeModel(.test).ts`).
  `reportScope.tsx` depende de `sessionStore` y ninguna regla de arquitectura existente impide que
  `utils/` importe auth, sesión o API; una prueba por expresiones regulares no basta. Siguen en completo;
  el falso positivo de CI #1114 queda diagnosticado, no corregido. El patrón `SENSITIVE` no cambia.
- **CI-SELECTIVE-ARCHITECTURE-01 (OBS-01):** se retiró la clasificación por reducción verificada. El
  gate no puede volver a verificar los blobs del rango (checkout sin historial) sin modificar el
  workflow; todo cambio de `architecture-grandfather.json` sigue en completo. Una prueba rechaza un
  plan internamente coherente que declare la reducción. Pendiente en la [cola](docs/agent/WORK_QUEUE.md).

Reproducción con el detector real (push `820285c79..3164e56a4`): antes `full` (backend, frontend y
arquitectura completa); después `documentation`, backend/frontend `false`, seguridad `true`,
publicación `false`, arquitectura `documentation`. Los rangos de CI #1114 y de `e0f1d338c` (CI #1201)
siguen en `full`, como antes. `node --test tools/ci/ci_changes.test.mjs`: 44/44.
Perfiles backend y mixto de CI-SELECTIVE-01: siguen pendientes de evidencia propia ([CI-SELECTIVE-01](#ci-selective-01--ci-selectivo--perfiles-documental-y-frontend-validados-backend-y-mixto-pendientes-de-evidencia-2026-11-07)).

## ZH-PLATFORM-F0 — Formalización arquitectónica ERP–Platform (2026-12-11)

**CLOSED / APROBADO (2026-12-11).** Revisión arquitectónica independiente del diff
(paquete `ZH-PLATFORM-F0-REVIEW.patch`) y comprobación SHA-256 de los dos documentos
aprobados satisfactorias; ambos se conservan intactos. Normalización de formato autorizada
(2026-12-11): eliminados solo los espacios finales de las líneas 3–6 de cada documento
(ocho líneas), sin cambio de contenido ni de las 29 decisiones; diff limitado a esos espacios.
Huellas SHA-256 — integración F0: `aead97afc35b54f0650cce052ba2ee338a471604b904ae2c38807d83bd82a790`
→ `94a9106518b33ebbe29b981fe50dbca045b9a1bd285a8139256f228103d53185`; registro D01–D20:
`e3db2103390c83888d58054439471221df11e641cdc98cccd1781fad5a25d45c`
→ `7dc7b626a7a973f3a9ba2b1674311c0ae03659ee87adaae7b146db66376a27fa`. Entrega exclusivamente documental. Se incorporan al repositorio, sin
alterar su texto, el [registro D01–D20](docs/future-platform/ZH-PLATFORM-V1-APPROVED-DECISIONS.md)
y el [contrato F0-D01–F0-D09 con ERP FIRST](docs/future-platform/ZH-ERP-PLATFORM-INTEGRATION-ARCHITECTURE-01.md).
Conciliación respaldada por esas decisiones: addenda de
[ADR-ERP-001](docs/decisions/ADR-ERP-001-core-independence.md) (límites aplicados por proyección
técnica local solo en SaaS; override de DI por Platform descartado) y
[ADR-ERP-002](docs/decisions/ADR-ERP-002-platform-separation.md), addendum del
[acta de freeze](ERP_CORE_FREEZE.md), enlace en
[Arquitectura](docs/architecture/architecture.md) e índices de decisiones y `docs/future-platform/`.

Sin resolver (corresponde a F3 con autorización): mecanismo canónico único de restricciones —
`ITenantCapabilities` no existe en `backend/src`; `IExternalEntitlementService` prevé consulta
externa sin almacenamiento local, contrario a F0-D02 si se implementara literalmente.

Sin cambios de código, contratos API, base de datos ni pruebas funcionales; sin commit. ZH Platform V1
no implementada. **F1 registrada en la [cola](docs/agent/WORK_QUEUE.md#d-ampliaciones-futuras-no-autorizadas)
sin autorización de implementación.** V1 congelado **75/75**; núcleo **43/43**; producción **NO-GO**,
sin requisitos nuevos derivados de Platform.

## Publicación conjunta — CI #1299 SUCCESS (2026-12-10)

**CLOSED (2026-12-10):** ZH-NAV-COMMERCIAL-TERMS-01, ZH-CREDIT-TERM-REMOVAL-01
(fases 1 y 2) y ZH-SALES-ORDER-UI-01. CI #1299 (run 48670216263) **SUCCESS** sobre
`2a4a190a2`, con todos los controles obligatorios aprobados; verificado
directamente en GitHub. Sin despliegue Azure.

| Commit / CI | Resultado |
|---|---|
| `85487c975` | Reubicación de PaymentTerm y eliminación integral de CreditTerm |
| CI #1297 | FAILURE: dos clases nuevas ausentes del inventario obligatorio de pruebas — **resuelta** en `058386cc4` |
| `058386cc4` | Corrección del inventario de pruebas |
| CI #1298 | FAILURE: tres pruebas OpenAPI con contadores fijos desactualizados tras retirar los seis endpoints CreditTerm; 2262/2265 PASS, infraestructura y RIDE Golden aprobados — **resuelta** en `3e8ae4916` |
| `3e8ae4916` | Contadores OpenAPI conciliados (71→65, 571→565, 567→561, 563→557; 8 excepciones sin cambios); focales 3/3 PASS en PostgreSQL aislado |
| `2a4a190a2` | Corrección visual de pedidos; focales 23/23 PASS y aceptación visual del propietario |
| CI #1299 | **SUCCESS**: validación definitiva conjunta |

Las menciones a staging, commit, push o CI pendientes en los registros siguientes
son históricas, anteriores a esta publicación. V1 congelado **75/75**; núcleo
operativo **43/43**; producción **NO-GO**.

## ZH-SALES-ORDER-UI-01 — Desplegables y barra de acciones del pedido (2026-12-10)

**CLOSED (2026-12-10).** PASS y aceptación visual del propietario en el ERP real;
publicado en `2a4a190a2`, **CI #1299 SUCCESS**. Aceptadas las dos desviaciones
reportadas: selector local `so-header-card` (sin nombrar `.card`, gate
F-css-ambiguous) y margen inferior negativo de la barra. Corrección visual
focal de `/sales/orders/new` (y su edición), sin componentes compartidos, lógica
comercial, API ni backend. Causas: `.card` recortaba el selector de clientes
(`overflow`); `.sf-searchbar` (z-index del POS) creaba un contexto de apilamiento que
dejaba el desplegable de ítems bajo la barra sticky; con pocas líneas la barra quedaba
a media pantalla y sin ancho completo. Solución local en `SalesOrderFormPage.tsx`,
`SalesOrderLinesEditor.tsx` y `sales-orders.css`: tarjeta de cabecera sin recorte,
buscador sin contexto de apilamiento propio y barra con la receta de Compras
(`.pf-footer`) al pie del área visible. Sin nuevos valores de z-index.

Validación: fixture visual temporal (página, CSS y `LayoutFrame` reales; API
simulada) a 1440×900 y 390×844 — desplegables completos y por encima de la barra,
«Agregar» accesibles, barra al pie con pedido vacío y durante el desplazamiento, sin
overflow horizontal. `tsc -b`, lint, build, `architecture:check` y guardrails PASS;
pruebas focales 3 archivos/23 PASS; `git diff --check` limpio. Capturas temporales
no conservadas. Sin modificaciones adicionales de código ni repetición de pruebas
durante el cierre. Sin despliegue. V1 permanece congelado en 75/75; producción NO-GO.

## ZH-CREDIT-TERM-REMOVAL-01 — Eliminación física, fase 2 (2026-12-10)

**CLOSED (2026-12-10).** PASS funcional y visual definitivo del propietario;
publicado en `85487c975` con las correcciones de CI `058386cc4` y `3e8ae4916`,
**CI #1299 SUCCESS**. Fase 1 PASS expresamente confirmado por el propietario. Destino único verificado:
Development, `postgreszh`, `localhost:5435/erp_zh_dev`, PostgreSQL 16.14.
Transacción confirmada sin dependencias inesperadas: eliminadas `credit_installments`
y `credit_terms` (un registro cada una) mediante `DROP TABLE ... RESTRICT`, y dos
NavItems inactivos exclusivos (pantalla y agrupador retirados). AppFeatures residuales:
cero antes y después. Descarte definitivo autorizado, sin copia de seguridad.

Comprobación previa al COMMIT: PaymentTerm, resto de NavItems, permisos de perfiles,
AppFeatures e historial EF idénticos a su estado anterior. Comprobación posterior:
ambas tablas ausentes, cero residuos de navegación/AppFeature; dos PaymentTerms
activos y NavItem estable en `/settings/catalogs/payment-terms`. Baseline única e
historial `20261101012214_InitialProductionBaseline` intactos. No se repiten las
pruebas aprobadas de fase 1 ni se modifican funcionalidades comerciales.

La revisión automática de permisos rechazó el arranque estándar del backend porque
ejecuta migraciones, bootstrap y backfills que podrían escribir en otras tablas,
contraviniendo la restricción de preservarlas. No se ejecutó ese arranque ni se
eludió el rechazo. Posteriormente, con autorización expresa del propietario, se realizó
el arranque estándar (perfil `http`). Verificación final: una sola instancia `ERP.API`
activa (sin duplicados); `/health/live` y `/health/ready` (base de datos) **Healthy**;
`GET /api/v1/master/payment-terms` sin token responde 401 (ruta registrada y protegida);
`master_payment_terms` conserva sus dos condiciones activas (`CONTADO`, `10002`);
`credit_terms` y `credit_installments` **no se recrearon** (cero tablas coincidentes).
El propietario confirmó con sesión autenticada las dos condiciones en Configuración →
Catálogos → Condiciones de pago; no se modificó la autenticación ni se crearon usuarios.
Publicado junto con ZH-NAV-COMMERCIAL-TERMS-01; sin reset, migraciones
incrementales ni despliegue. V1 **75/75**; producción **NO-GO**.

## ZH-CREDIT-TERM-REMOVAL-01 — Eliminación integral, fase 1 (2026-12-10)

**CLOSED (2026-12-10).** PASS del propietario; publicado en `85487c975` con las
correcciones de CI `058386cc4` y `3e8ae4916`, **CI #1299 SUCCESS**. Retirada la implementación
no utilizada del catálogo CreditTerm en frontend, API, Application, Domain e
Infrastructure, su campo exclusivo de precisión y sus definiciones en baseline,
Designer y snapshot. SSOT, ADR-033, OpenAPI y fuentes del Dashboard sincronizados.
PaymentTerm y su ubicación en Configuración → Catálogos permanecen íntegros;
sin cambios en CreditTermDays, cronogramas, cartera, pagos, cobros, anticipos,
notas de crédito, permisos Finance compartidos ni otras reglas de precisión.

Validación del agente: compilación completa backend PASS; TypeScript/build PASS;
lint sin errores (37 advertencias); frontend focal 146/146; Domain 61/61;
Application 103/103; PostgreSQL aislado baseline/objetos raw/cronogramas 27/27;
ausencia de endpoints en ApiExplorer/OpenAPI 1/1; snapshots API/AppFeature 3/3;
guardrails focales backend 14/14. Architecture:check PASS (199 pruebas y cero
nuevas violaciones), guardrail PowerShell y documentación PASS; diff sin errores.
No se modifica `erp_zh_dev`: sus tablas, registros y navegación residual quedan
para una autorización física independiente (ejecutada en la fase 2). Sin migraciones
incrementales, reset ni despliegue. V1 **75/75**;
producción **NO-GO**. El registro siguiente conserva el alcance de la reubicación
anterior; la conservación interna de CreditTerm allí descrita queda superada.

## ZH-NAV-COMMERCIAL-TERMS-01 — Reubicación de condiciones de pago (2026-12-10)

**CLOSED (2026-12-10).** Gate PASS y aceptación visual definitivos del propietario;
publicado junto con ZH-CREDIT-TERM-REMOVAL-01 en `85487c975` (inventario de pruebas
corregido en `058386cc4`), **CI #1299 SUCCESS**.
Intervención independiente expresamente autorizada. Contrato de navegación:
[MENU_MAP](docs/navigation/MENU_MAP.md). PaymentTerm conserva ID, LabelKey y permisos.
La conservación interna de CreditTerm prevista aquí quedó superada por
ZH-CREDIT-TERM-REMOVAL-01 (eliminación integral). Sin cambios
operativos, financieros, de esquema ni migraciones de negocio. ADR-033 sin cambios.
V1 permanece congelado en **75/75**; producción **NO-GO**.

Validación focal del agente: KernelRegistry 50/50; RouteAccessGuard 88/88;
NavigationBuilder 2/2 (PaymentTermsView sin BanksView y ausencia de permiso);
sincronización oficial 1/1 en PostgreSQL 16 aislado (mismo ID, destino canónico,
retirados inactivos, unicidad e idempotencia). Chromium 1/1: launcher oficial y
favorito preexistente por ID, fixture derivada de los atributos del Kernel con API
interceptada, sin sesión real ni escrituras operativas. Evidencia:
[Configuración](docs/evidence/ZH-NAV-COMMERCIAL-TERMS-01/settings-catalogs.png) y
[Proveedores y favorito](docs/evidence/ZH-NAV-COMMERCIAL-TERMS-01/suppliers.png).
TypeScript/build y guard Platform PASS; lint sin errores (37 advertencias existentes);
NetArchTest 173/173; architecture:check PASS (0 nuevas violaciones); guardrail PowerShell PASS (chunk 615 KB,
límite 650 KB). La descripción vigente de CreditTerm se corrige en la fuente canónica
del Dashboard y su espejo generado, sin alterar porcentajes ni registros históricos.
No se repitieron suites funcionales globales. Sin despliegue.

## ZH-APP-RUNTIME-BADGE-CLEANUP-01 — Limpieza del indicador runtime (2026-12-10)

**CLOSED (2026-12-10).** PASS y aceptación visual del propietario; publicado en
`1ae9b8f72`, **CI #1295 SUCCESS**. Commit y resultado CI verificados directamente
en GitHub por el propietario. Intervención independiente autorizada: retirado el
indicador técnico de cabecera y Dashboard.
Solo dos consumidores; componente y hook eliminados, junto con estilos exclusivos
y diez traducciones ES/EN sin uso. La mención KEEP del indicador en la entrega
anterior conserva su evidencia histórica y queda superada por esta autorización.
Contrato vigente: [Frontend](docs/architecture/frontend.md#application-shell-obligatorio).
Se preservan identidad, navegación, idioma, usuario, contexto y los indicadores
operativos del Dashboard. Sin cambios de autenticación, permisos, sesiones,
AppLayout, LayoutFrame, AdminCore, backend, API ni datos.

Validación del agente: 7/7 pruebas unitarias de los dos componentes afectados;
2/2 escenarios Chromium nuevos (cabecera y Dashboard a 1440/390 px, fixture local
con shell oficial y API interceptada). Sin indicador ni contenedor residual;
período mensual conservado y sin desbordamiento horizontal. TypeScript/build PASS;
lint PASS (0 errores, 37 advertencias existentes); architecture:check PASS (0 nuevas
violaciones) y guardrail PowerShell PASS. Sin repetir los escenarios anteriores.
Capturas: [escritorio](docs/evidence/ZH-APP-RUNTIME-BADGE-CLEANUP-01/header-dashboard-1440.png)
y [móvil](docs/evidence/ZH-APP-RUNTIME-BADGE-CLEANUP-01/header-dashboard-390.png).
Limitación visual del entorno: Google Fonts inaccesible; capturas con fuente
local y cajas de iconos limitadas en la fixture (sin cambios al producto).
Sin modificaciones adicionales de código ni repetición de pruebas durante el
cierre. Sin despliegue. V1 permanece congelado.

## ZH-APP-HEADER-UX-01 — Refinamiento visual de cabecera (2026-12-10)

**CLOSED (2026-12-10).** Diseño aprobado; PASS y aceptación visual del propietario.
Publicado en `4aac9d0d9`, **CI #1294 SUCCESS**; commit y resultado CI verificados
directamente en GitHub por el propietario.
Refinamiento exclusivamente visual tenant; V1 permanece congelado.
Contrato actualizado en [Frontend](docs/architecture/frontend.md#application-shell-obligatorio).
KEEP: contexto dinamico, logo autenticado/fallback, RuntimeModeBadge, navegacion,
proteccion de cambios pendientes y cambio condicional de empresa. Retiradas acciones
futuras e indicadores decorativos sin consumidores. Sin cambios en AdminCore,
LayoutFrame, AppLayout, formularios, backend o datos.

Validacion del agente: 3/3 pruebas unitarias focales; 6/6 escenarios Chromium
(1440/390/320 px, nombres normales y largos con selector multiempresa; Menu,
Inicio, ES/EN, usuario y logout mediante callback de fixture). Sin desbordamiento
horizontal; escritorio 60 px mas borde. Fixture local con API interceptada, sin
sesion real ni cambio real de empresa. Lint PASS (0 errores, 37 advertencias),
TypeScript/build PASS, architecture:check PASS y guardrails PowerShell PASS.
Evidencias oficiales seleccionadas: [escritorio](docs/evidence/ZH-APP-HEADER-UX-01/header-1440.png),
[móvil](docs/evidence/ZH-APP-HEADER-UX-01/header-390.png) y
[nombres largos/multiempresa a 320 px](docs/evidence/ZH-APP-HEADER-UX-01/header-320-long-multi.png).
Revisión final limitada al alcance autorizado; `ZHHeaderActionButton` eliminado
sin consumidores restantes. Sin nuevas modificaciones de código ni repetición
de pruebas aprobadas durante el cierre. Sin despliegue.

## ZH-APP-NAVIGATION-UX-01 — Corrección de navegación (2026-12-10)

Gate visual final del propietario: **PASS — ambas mejoras ACEPTADAS (2026-12-10)**:
cabecera persistente y navegación controlada del menú/favoritos. La aceptación final
supera el FAIL previo de navegación por excepciones de apertura automática.
**CLOSED (2026-12-10).** Publicado en `3e19e593b`, **CI #1293 SUCCESS**; commit
y resultado CI verificados directamente en GitHub por el propietario.
La cabecera y el CSS de layout aprobados no se modificaron durante esta corrección.
Alcance funcional V1 congelado; producción NO-GO.

**BUG REAL corregido:** el menú dependía de una lista de módulos de origen. Lista y
excepciones retiradas; cobertura del guard oficial ampliada a los formularios editables
del tenant, reutilizando RHF y estados cargados. **KEEP:** permisos, rutas, favoritos,
traducciones, diseño, aperturas operativas y comportamiento automático de seguridad.
Contrato único en [Frontend](docs/architecture/frontend.md#cabecera-y-navegación-controlada-zh-app-navigation-ux-01).
Sin cambios de backend, API, BD ni reglas financieras.

Validación focal: **155/155 PASS en 14 archivos**, incluidos múltiples formularios en
un mismo shell, cancelación, descarte, guardado exitoso, sesión terminada con una
confirmación pendiente, protección de Clientes/Empleados y exclusión de metadatos
de stock del POS. **Chromium 18/18 PASS**, 1440×900 y 390×900: páginas reales de
Productos, Compras, POS y fichas de Cliente/Proveedor. Navegación limpia sin aviso ni
pestañas adicionales; edición protegida, cancelación conserva datos/scroll y la acción
externa mantiene el original. Ctrl/Cmd, Shift/Alt y botón central: eventos sin
interceptación acreditados por la prueba del launcher.

Gates: lint PASS (0 errores, 37 advertencias existentes), TypeScript/build PASS,
`architecture:check` PASS (199 pruebas y runner sin infracciones nuevas), guardrail
PowerShell PASS; documentación y diff verificados. No se ejecutaron suites globales
de negocio ni pruebas de persistencia: esta intervención no cambia persistencia.

Las capturas y artefactos locales de validación quedan fuera del staging por instrucción
del propietario; no se incorporan evidencias temporales ni archivos generados. Las
pruebas aprobadas no se repiten durante el cierre. Sus fixtures reproducibles forman
parte de las pruebas autorizadas. La evidencia automatizada usó API simulada, sin
escrituras reales ni credenciales; no acredita operación financiera ni caja real.

Sin modificaciones adicionales de código ni despliegue durante el cierre.

## ERP-V1-FUNCTIONAL-CLOSURE — Cierre de desarrollo funcional V1 (2026-12-09)

Decisión expresa del propietario: **etapa de desarrollo funcional V1 terminada y alcance
funcional congelado**. Matriz funcional ERP V1: **75/75 capacidades aprobadas (100%)**;
núcleo operativo: **43/43 capacidades aprobadas (100%)**. **Empleados, Anticipos a clientes
y Pedidos de venta están CLOSED en su alcance actual**.

No iniciar nuevas auditorías generales, refactorizaciones ni ampliaciones. Las mejoras y
la deuda técnica no bloqueante quedan pospuestas, conservando su trazabilidad en la
[cola de trabajo](docs/agent/WORK_QUEUE.md). Solo se admiten nuevas correcciones ante
defectos bloqueantes demostrados. Se conservan las aceptaciones residuales y todos los
requisitos obligatorios tributarios, contables, de seguridad y despliegue; este cierre
no los declara satisfechos ni reabre alcances cerrados.

La siguiente etapa será la **preparación para la primera salida a producción**.
**Producción permanece NO-GO** hasta satisfacer sus requisitos obligatorios, registrados
en la [cola de trabajo §C](docs/agent/WORK_QUEUE.md#c-requisitos-previos-a-producción-producción-no-go).

## ACCOUNTING-POSTING-RULE-LOCK-01 - CLOSED (2026-12-09)

Cierre documental conjunto autorizado por el propietario: commit
`b21ff672efbee490a254f5072d0b86255db847cb`, **CI #1290 SUCCESS**, gate propietario
**126/126 PASS**. CI #1288, #1289 y #1290 verificados en GitHub por el propietario.
Se conserva debajo la evidencia previa; el cierre prevalece sobre su estado local.

Autorizada sobre `main@31afd5fb4280c9d87fe1d16241b51056dc1c6790`. Create/Update/Enable/
DisablePostingRuleHandler reutilizan el patrón de ACCOUNTING-CROSS-MODULE-ACCOUNT-LOCK-01:
transacción propia o ambiente, `AcquireChartLockAsync` antes de leer, `GetByIdForValidationAsync`
en la validación centralizada, rollback y limpieza del tracker si el handler abrió la transacción.
Mensajes, conflictos, unicidad, permisos y contratos sin cambios; reglas inactivas siguen sin
bloquear el plan y se revalidan al activarlas. El registro inicial fue local, sin staging, commit,
push, merge ni despliegue; publicación y cierre posteriores constan arriba. Sin despliegue. **Producción ERP V1 permanece NO-GO**.

Evidencia local: aplicación **69/69 PASS** (PostingRuleUseCasesTests, AccountUseCasesTests,
PostingAccountGuard), HTTP/DI **5/5 PASS** (InternalCapabilitiesHttpTests), arquitectura
**173/173 PASS**, runner 0 infracciones nuevas, guardrail PowerShell PASS, `git diff --check` PASS.
Defecto previo detectado en PostgreSQL real y corregido con ampliación puntual autorizada:
`PostingRule.ReplaceLines` crea líneas con `Id = Guid.NewGuid()` y `PostingRuleLineConfiguration`
no declaraba `ValueGeneratedNever()`; EF emitía UPDATE en lugar de INSERT (0 filas,
`DbUpdateConcurrencyException`) y la edición de reglas fallaba. Se declara `ValueGeneratedNever()`
solo en ese mapping. `dotnet ef migrations has-pending-model-changes`: sin cambios de modelo; sin
migración ni cambio físico de esquema.

PostgreSQL real (AccountChartIntegrityPostgreSqlTests + CustomerAdvancePostingPostgreSqlTests)
**57/57 PASS**, sin omitidas (antes de la corrección 54/56; las 2 fallidas pasan tras ella):
crear, editar y activar reglas frente a desactivación y retirada de AllowsPosting en ambos órdenes,
desactivación bajo el lock, reactivación rechazada con cuenta inactiva, rollback ambiente, y
edición verificada con contexto nuevo (líneas nuevas insertadas, anteriores eliminadas, identidad
de la regla intacta, rollback que conserva la configuración original, sin referencias inválidas).
Las suites aplicación, HTTP/DI y arquitectura no se repitieron tras la ampliación (sin dependencia nueva).

Riesgo pendiente de validación previa al despliegue: los backfills de caja y gastos no comparten el
lock del plan ni aseguran exclusión frente a otra instancia operativa. Sin cambios a seeds ni backfills.
Clases de prueba existentes ampliadas; sin clases nuevas para el inventario CI.

## ACCOUNTING-CROSS-MODULE-ACCOUNT-LOCK-01 - CLOSED (2026-12-09)

Cierre documental conjunto autorizado por el propietario: commit
`31afd5fb4280c9d87fe1d16241b51056dc1c6790`, **CI #1289 SUCCESS**, gate propietario
**156/156 PASS**. Se conserva debajo la evidencia local y el gate, ya satisfecho;
no corresponde repetir pruebas funcionales. Backfills: pendiente independiente previo al despliegue
en la [cola de trabajo](docs/agent/WORK_QUEUE.md).

Autorizada sobre `main@23ed31c1dc3894b9136e03a7b164fd0f26b12dea` (CI #1288 SUCCESS
aportado por el propietario). Nueve handlers de las seis familias externas protegidos;
contrato en [Accounting](docs/architecture/accounting.md#core-y-configuración-contable).
El registro inicial quedó pendiente del gate del propietario y sin staging, commit, push, merge
ni despliegue; gate y publicación posteriores acreditados en el cierre de arriba. Sin despliegue.
ACCOUNTING-CHART-INTEGRITY-01 permanece cerrado. **Producción ERP V1 permanece NO-GO**.

Evidencia local: aplicación **84/84 PASS**, HTTP/DI/permisos **31/31 PASS**, arquitectura
**199/199 PASS**, runner sin infracciones nuevas y guardrail PowerShell PASS.
PostgreSQL real **41/41 PASS**, sin omitidas: las nueve rutas validan cuenta activa/postable,
aislamiento tenant/empresa y propietarios inactivos; **36 carreras** (nueve rutas, desactivación o
retirada de AllowsPosting, ambos órdenes), rollback ambiente de las nueve rutas, alta de links,
vinculación/desvinculación opcional de caja y ausencia de cambios pendientes tras rechazo.
Regresión de indicadores fiscales de Gastos incluida. Guardrail documental y `git diff --check` PASS.
Clases de prueba existentes ampliadas, sin clases nuevas que incorporar al inventario CI.
Constructores y consumidores directos actualizados; IUnitOfWork e IAccountRepository registrados scoped.

Revisión focal previa: los nueve handlers no abrían transacciones ni tomaban locks; no se
identificaron consumidores productivos que los invoquen reteniendo otro lock. La implementación
participa en una transacción ambiente sin anidarla ni finalizarla. No cambia motor, asientos,
cálculos, Inventario operativo, frontend, contratos API, esquema ni migraciones.

Brecha adicional informada originalmente: Create/Update/EnablePostingRuleHandler validaba
cuentas sin lock del plan; resuelta posteriormente por ACCOUNTING-POSTING-RULE-LOCK-01, CLOSED
con CI #1290 SUCCESS y gate propietario 126/126 PASS. Resultado anual: código fijo, protegido por la integridad existente.
AccountingBootstrapStep opera en el alta atómica de una empresa nueva. El backfill de caja es
un comando explícito y el de gastos corre al arrancar fuera de Production; preceden el inicio
de su host, pero no excluyen otra instancia ya operativa. Sin cambios a seeds ni evidencia de
carrera de backfills ejecutada sobre datos reales.

Gate focal histórico del propietario, ya satisfecho (comandos conservados como evidencia, no pendientes de ejecutar; Docker requerido):

```powershell
dotnet test backend/src/ERP.Application.Tests/ERP.Application.Tests.csproj --filter "FullyQualifiedName~ExpenseCategoryUseCasesTests|FullyQualifiedName~CompanyBankAccountUseCasesTests|FullyQualifiedName~CreateCashRegisterBranchOwnershipTests|FullyQualifiedName~CashMovementReasonUseCasesTests|FullyQualifiedName~AccountUseCasesTests|FullyQualifiedName~InventoryAdjustmentReasonTests"
dotnet test backend/src/ERP.Infrastructure.Tests/ERP.Infrastructure.Tests.csproj --filter "FullyQualifiedName~AccountChartIntegrityPostgreSqlTests|FullyQualifiedName~ExpenseCategoryTaxFlagsPreservationTests"
dotnet test backend/src/ERP.API.Tests/ERP.API.Tests.csproj --filter "FullyQualifiedName~CashRegisterDefaultsEndToEndTests|FullyQualifiedName~InventoryAdjustmentReasonCompanyIsolationHttpTests|FullyQualifiedName~ExpenseCategoryAccountVisibilityHttpTests|FullyQualifiedName~PaymentMethodsControllerAuthorizationTests"
Push-Location frontend
npm.cmd run architecture:check
Pop-Location
powershell -NoProfile -ExecutionPolicy Bypass -File tools/architecture/check-architecture-guardrails.ps1 -SkipFrontendChunk
git diff --check
```

## Cierre documental conjunto (2026-12-09)

**RIDE-V1-RECONCILIATION-01: CLOSED técnico y funcional** del alcance aprobado, por orden
expresa del propietario. Implementación `73888a57296a7a8842ae919a6b6bfe99160433cb`;
correcciones de inventario CI `0b7a7247dfd02d6053474621fe86c3aaa3238634`, aserciones visuales
`5636dee4539a9ba17fac76db5fe0dde8cb69e7b6` y DI `641df8f1532d566f9a3fad62c1c6f09eb74b1163`.
**CI #1287 SUCCESS**, [run 48389927664](https://github.com/szhinin89/erp-saas/actions/runs/48389927664),
verificado directamente por ChatGPT en GitHub según la evidencia confirmada en la orden:
21 jobs aprobados, cero fallidos y despliegue Azure omitido. Gate previo del propietario
**29/29 PASS**, correcciones focalizadas posteriores **4/4 y 2/2 PASS**, staged guardrails **PASS**
y aprobación visual del propietario acreditada. Identidad `commercial-layout-5`; retenciones e
históricos protegidos. Se retira la implementación de la cola activa; **COR-02 tributario sigue
siendo requisito obligatorio previo al GO de producción**. [Evidencia](docs/evidence/RIDE-V1-RECONCILIATION-01.md#cierre-del-alcance-aprobado).

**SALES-RETURN-CONSUMER-FINAL-NC-01:** F1 de prevención permanece **CLOSED**. Por decisión del
propietario del 2026-12-09, la implementación general de **F2 queda DIFERIDA**, por ausencia de
necesidad operativa demostrada, sin autorización de desarrollo; no está implementada ni resuelta.
Permanece **pendiente obligatorio previo a producción** definir un procedimiento de regularización
de devoluciones con rechazo fiscal definitivo.

Evidencia aportada: consulta PostgreSQL de solo lectura ejecutada por el propietario sobre
`erp_zh_dev`: una única devolución internamente `Authorized` con documento electrónico `Rejected`,
`DEV-1cef7f35e2`, NC `001-001-000000003`, **6.70 USD**, fecha **2026-12-07**, ambiente SRI **1 (pruebas)**,
error **69**: no se puede emitir nota de crédito para Consumidor Final. La causa original cuenta con
prevención F1 implementada. La consulta no demuestra ausencia de posibles rechazos futuros ni acredita
conformidad tributaria. Se preserva íntegra la **excepción fiscal histórica NC-003**, incluidos sus efectos
internos (devoluciones 5.98, IVA 0.74, ICE 0.20, IRBPNR 0.02, Caja −6.70, Inventario +4.07);
**no se ha ejecutado regularización** ni se ajustan datos.

Esta decisión posterior prevalece sobre las menciones anteriores a RIDE pendiente de commit, CI,
gate o cierre y a F2 como implementación obligatoria antes de producción, incluidas las referencias
fechadas de las SSOT y ADR-053. Los registros siguientes conservan su evidencia histórica y no se
reabren. Condiciones abiertas en [WORK_QUEUE](docs/agent/WORK_QUEUE.md#c-requisitos-previos-a-producción-producción-no-go).
Este cierre es exclusivamente documental. **Producción ERP V1 permanece NO-GO**.

## RIDE-V1-RECONCILIATION-01 — READY FOR COMMIT (2026-12-09)

Revisión independiente **aprobada**. Gate final del propietario: **29/29 PASS**, 0 fallos,
0 omitidas. Staging preparado con los 57 archivos revisados (44 modificados, 13 nuevos) sobre
`main@263bcc49e`; sin commit, push, merge ni despliegue hasta la autorización final.
COR-02 tributario sigue siendo requisito previo al GO de producción.

Consolidación previa (2026-12-09):

Factura y NC de COR-03 **aprobadas visualmente** por el propietario, incluidos los tres ajustes
finales (logo mayor, encabezado sin logo compacto, información adicional vacía omitida).
Plantilla consolidada sin cambios estéticos adicionales ni de código productivo. Golden
`GoldenFiles/commercial-layout-5` (6) regenerados desde el render aprobado: **6/6 PASS** en dos
ejecuciones (render determinista); golden históricos `declared-totals-4` intactos frente a HEAD.
Variantes comerciales (presentaciones, contado, crédito en cuotas, mixto, descripciones largas,
sin logo, logo vertical, NC parcial y 70 líneas en 7 páginas): **7/7 PASS** e inspección visual.
Retenciones: `RenderRetentionAsync` y secciones `Retention*` idénticos a HEAD.
No se repitieron las 53 pruebas focales ni las 8 lecturas Code128/QR (código no modificado desde
su ejecución). COR-02 tributario sigue siendo requisito previo al GO de producción.
Identidad vigente `commercial-layout-5`.

La revisión visual anterior no fue aceptada. Candidato QuestPDF recompuesto según las dos
páginas de `RIDE_referencia_visual_aprobada.pdf`: factura y NC completas, con comparativas
anterior/propuesta inicial/resultado preliminar usando el mismo XML y branding en cada caso.
PDFs locales: `output/pdf/ride-cor03/resultado/` y comparativa en su directorio padre.
Validación focal del render: **53/53 PASS**; valores decimales anteriores/resultantes iguales.
Estos resultados, por sí solos, no satisfacían RIDE-OBS-03; la aprobación visual llegó después.
COR-01/COR-02, XML, proyecciones, cálculos y cronogramas intactos en esta intervención.
Sin cambio de fingerprint, staging, commit, push, merge ni despliegue. Los PDFs se generan directamente para revisión, fuera de la
caché y almacenamiento histórico. No CLOSED. [Evidencia y gate](docs/evidence/RIDE-V1-RECONCILIATION-01.md#cor-03--gate-visual-del-propietario).

## RIDE-V1-RECONCILIATION-01 — implementación pendiente de revisión independiente (2026-12-09)

Intervención expresamente autorizada sobre RIDE-OBS-01..04 y protección de PDFs históricos,
base `main@263bcc49e14aa1f83feccc62c8ce1e78f8a12cb2`. Cambios sin staging, commit ni push.
Estado: **CORRECTED / PENDING INDEPENDENT REVIEW**, sin CLOSED ni GO de producción.
COR-01 admite plazo cero original y rechaza negativos. COR-02 elimina las barreras nuevas
de enriquecimiento; por autorización expresa del propietario conserva la salida previa
cuando no existe asignación inequívoca, sin inventar plazos ni modificar efectos financieros.
Contrato vigente y límites en [Backend — RIDE](docs/architecture/backend.md#ride);
excepción limitada en [infraestructura FROZEN](docs/architecture/frozen-infrastructure.md#ride-v1-reconciliation-01).
Pruebas, evidencia visual, comandos del gate del propietario y limitaciones:
[informe de entrega](docs/evidence/RIDE-V1-RECONCILIATION-01.md).
Pendientes: revisión independiente y gate final PASS/FAIL del propietario (visual aprobada);
la limitación tributaria de pagos sin plazo conservados por compatibilidad debe resolverse
antes del GO de producción; XSD no acredita conformidad tributaria. Evidencia local anterior preservada.

## PURCHASES-EXPENSES-SCOPE-V1-01 — CLOSED documental (2026-12-09)

Conciliación arquitectónica y documental **CLOSED** por autorización expresa del propietario.
Commit `57fbd169918f4591e2de3341444adfdf7fdb294d`; **CI #1282 SUCCESS**, gate documental y
staged guardrails **PASS**, según evidencia comunicada por el propietario. Revisión independiente
aportada por el propietario; quedan superadas las menciones anteriores a revisión, gate y cierre pendientes.
Alcance funcional: [Compras §1](docs/architecture/purchases.md#1-alcance-y-estados).
Trazabilidad: [ADR-054 §6](docs/decisions/ADR-054-purchase-non-recoverable-taxes-inventory-cost.md#6-decisión-posterior--purchases-expenses-scope-v1-01-2026-12-09), sin alterar retrospectivamente la decisión original.

| Pendiente o entrega | Clasificación vigente |
|---|---|
| PURCHASES-INVENTORY-POSTING-GUARD-01 | **CLOSED**, exclusivamente prevención del descuadre Inventario/Kardex; protección existente |
| PURCHASES-SERVICE-LINES-POSTING-DEBT — ampliación contable para facturas mixtas con gastos no capitalizables y adquisición de servicios para reventa | **FUTURE**, fuera del alcance operativo V1, no implementada ni autorizada |
| Diferencia semántica del preview backend del transporte distribuido | **DEBT independiente no bloqueante para V1**, pendiente y no resuelta |
| PURCHASES-DISTRIBUTED-TRANSPORT-PREVIEW-01 — presentación del margen en Draft | **CLOSED técnico**, sin resolver el preview backend |

Esta clasificación posterior supera las menciones anteriores a la ampliación contable como deuda obligatoria
antes de producción y a su agrupación con el preview backend; los registros fechados conservan su evidencia.
La cola separa la ampliación FUTURE de la DEBT vigente. Se mantienen íntegros todos los requisitos profesionales,
tributarios y contables obligatorios previos a producción de ADR-053 y ADR-054, incluida la confirmación tributaria
definitiva de D3 y los supuestos de ADR-054 §3. **Producción NO-GO**; no se acredita confirmación profesional.

Fundamento de la clasificación residual, según revisión independiente estática:
`GetPurchaseItemContextQueryHandler.cs:71–84` excluye servicios de las consultas de stock y costos de referencia;
el contexto oficial devuelve `AverageCost` y `LastPurchaseCost` en cero para Service. El aviso de desviación
requiere referencia positiva, y los controles de rentabilidad bloqueantes y comerciales excluyen servicios.
No se ha demostrado afectación operativa adicional en los flujos soportados. La diferencia semántica permanece
sin corregir; esta clasificación no acredita nueva ejecución de pruebas ni validación visual.

La conciliación publicada comprendió ADR-054, WORK_QUEUE, SSOT Compras, FEATURES y STATUS. Este registro de cierre
y clasificación residual modifica exclusivamente STATUS, WORK_QUEUE, ADR-054 y SSOT Compras; sin cambios de código,
contratos API, formularios, reglas contables, seeds, base de datos, migraciones ni validaciones. Sin pruebas,
PostgreSQL, build, staging, commit ni push en esta actuación; no acredita GO de producción.

## ICE-CAPITALIZADO-TRAZABILIDAD-01 — CLOSED técnico (2026-12-08)

Cierre documental expresamente autorizado por el propietario. Implementación:
`7e8ac00b86987e31f29b0ae1bc025af1e9f5b9ce`; corrección UTF-8:
`c2459cfa0612a0f0a0ad423ec5ea16cc56b2a33d`.
Evidencia comunicada por el propietario: gate local **299/299 PASS**, revalidación PostgreSQL
**1/1 PASS**, staged guardrails **PASS** y revisión independiente **conforme**.
CI #1277 falló exclusivamente por DOC-anchor, corregido; **CI #1278 SUCCESS**:
20 jobs aprobados, cero fallidos y publish omitido.
`erp_zh_dev` actualizada mediante SQL autorizado: `amount_kind integer NULL` sin default,
110 líneas históricas conservadas, cero reclasificadas e historial de migraciones intacto.
Baseline inicial consolidada validada; SQL temporal exclusivo del propietario, excluido del commit;
prueba SQL autocontenida. Los bloqueos y gates técnicos pendientes anteriores quedan conciliados
por esta evidencia. KEEP: cuentas, reglas, importes, orden/cardinalidad, precisión, partida doble,
valoración, conciliación, idempotencia, reproceso, aislamiento e historia.
**Validación visual manual no acreditada**; el CLOSED es exclusivamente técnico y no acredita publish.
[Detalle de evidencia](docs/evidence/ICE-CAPITALIZADO-TRAZABILIDAD-01.md).
Este cierre solo modifica documentación, sin ejecutar pruebas, guardrails, staging, commit ni push.

# Project Status

## PURCHASES-DISTRIBUTED-TRANSPORT-PREVIEW-01 — CLOSED técnico (2026-12-09)

Corrección de presentación expresamente autorizada del BUG REAL reproducido: el transporte
XML distribuido mostraba en Draft una rentabilidad calculada con el costo previo al reparto
(caso Product 100 + Service 10; PVP del Service 20: margen visible 50 %, costo final del origen 0).
Alcance funcional en [SSOT Compras](docs/architecture/purchases.md#rentabilidad-de-línea).
Cambio limitado a `PurchaseLineCard`, traducciones es/en y regresiones del componente existente.
Se reutilizan `sourceLineId` de la distribución canónica y `ZHDataValue`, sin cálculos nuevos.

KEEP: campo editable, precio original, impuestos, totales, históricos, dominio, preview backend,
`RegisteredUnitCost`, contratos API, persistencia, distribución, Contabilidad, Inventario y Gastos.
`PURCHASES-SERVICE-LINES-POSTING-DEBT` permanece abierta e intacta en WORK_QUEUE; este registro
supera únicamente las menciones anteriores a falta de autorización de la presentación del margen,
sin resolver la diferencia de cálculo del preview backend ni ampliar la regla contable.

Cierre documental expresamente autorizado por el propietario. Commit:
`e94e205c24f5be0d8c94d7a880efb8457cb527ad`.
Evidencia comunicada por el propietario: gate focal **32/32 PASS**, guardrail documental
y staged guardrails **PASS**, y revisión independiente **conforme**.
**CI #1280 SUCCESS**: 6 jobs aprobados, 0 fallidos, Backend y Publish omitidos.
Esta evidencia supera el gate del propietario y el cierre pendientes registrados anteriormente.
**Validación visual manual no acreditada**; el CLOSED es exclusivamente técnico y no acredita publish.
Este cierre actualiza exclusivamente STATUS.md, sin ejecutar pruebas, staging, commit ni push.

## SALES-COST-SNAPSHOT-CLARITY-01 — CLOSED; publicado y validado por CI #1275 (2026-12-08)

Cierre definitivo expresamente autorizado por el propietario. Commit publicado:
[`d70a849b52c810eaa2c2b797629175c5493c150c`](https://github.com/szhinin89/erp-saas/commit/d70a849b52c810eaa2c2b797629175c5493c150c).
Gate del propietario **213/213 PASS**, revisión independiente del diff publicado **CONFORME**
y staged guardrails **PASS**. El propietario confirma la verificación directa en GitHub:
**CI #1275 SUCCESS**, 21 jobs aprobados, cero fallidos y Azure omitido; no acredita despliegue Azure.
Se retira la actuación de la cola activa. Este cierre supera las menciones anteriores a commit,
CI o cierre pendientes de este alcance; no modifica otros pendientes.
Actualización exclusiva de STATUS y WORK_QUEUE, sin repetir pruebas ni build ni realizar nuevas
conciliaciones financieras o pruebas PostgreSQL locales. Controles limitados a `git diff --check`
y guardrail documental. Sin staging, commit, push ni merge en esta actuación; pendiente únicamente
el commit documental del propietario.

Mejora de claridad informativa expresamente autorizada; no se ha demostrado defecto financiero.
Supera la observación pendiente del snapshot registrada el 2026-12-07, sin reclasificarla como
descuadre. Semántica vigente: [SSOT Inventario](docs/architecture/inventory.md#snapshot-comercial-de-costo-en-ventas).
Cambio focal de etiqueta es/en, prueba existente ampliada y comentarios técnicos de Ventas.
KEEP: propiedades, contratos API, persistencia, escalas, política de precisión, promedios,
Kardex, obligaciones, Contabilidad y devoluciones. Sin Dashboard ni otros módulos.

Validación del agente: 14/14 pruebas focalizadas PASS (tres archivos); comprobación de traducción
con proveedor real es/en, conservación del snapshot y cambio de precisión visual 6 → 4.
Arquitectura: 199/199 pruebas PASS y runner completo PASS, cero infracciones nuevas;
score informativo 25/100 y advertencias existentes. Guardrail PowerShell y documental PASS.
Lint PASS (0 errores, 37 advertencias fuera de los archivos modificados); `tsc -b` PASS.
Sin suites financieras, PostgreSQL ni build completo: no existe necesidad técnica para este cambio
de presentación y comentarios. La implementación se entregó sin staging, commit, push ni merge
por el agente; el cierre y la publicación posteriores constan arriba.

Gate del propietario **PASS** y revisión independiente conforme, confirmados por el propietario:
pruebas focalizadas **14/14 PASS**, arquitectura **199/199 PASS**, total **213/213 PASS**.
Lint: **0 errores, 37 advertencias**. TypeScript, guardrails PowerShell, documentación y
`git diff --check`: **PASS**. Diff completo de los nueve archivos revisado por ChatGPT,
sin defectos ni ampliaciones de alcance. Backend modificado exclusivamente en comentarios
técnicos. Sin build completo ni PostgreSQL, conforme al alcance autorizado.
Esta actualización registra la confirmación sin repetir pruebas ni realizar cambios funcionales.
La posterior publicación, CI y autorización de cierre constan arriba.

Comandos del gate PASS del propietario desde la raíz (evidencia; no repetidos en este registro):

```powershell
Push-Location frontend
npm.cmd run test:unit -- src/modules/sales/components/SalesUnitCostAtSalePrecision.test.tsx src/modules/sales/components/SalesInvoiceLinesGrid.parity.test.tsx src/modules/sales/utils/salesInvoiceHydration.test.tsx
npm.cmd run lint
npx.cmd tsc -b
npm.cmd run architecture:check
Pop-Location
powershell -NoProfile -ExecutionPolicy Bypass -File tools/architecture/check-architecture-guardrails.ps1 -SkipFrontendChunk
node tools/architecture/run-all.mjs --only documentation
git diff --check
git status --short
git diff --stat
git diff
```

## Cierre documental autorizado — OV-OBS-11-CXC y SALES-RETURN-REFUND-DEFAULT-01 (2026-12-08)

Ambos alcances **CLOSED** por autorización expresa del propietario, con gates PASS, revisiones
finales conformes y commits publicados. El propietario confirma la verificación directa en GitHub
de ambos CI; esta actuación documental registra su evidencia, sin repetir pruebas ni build.

| Alcance | Commit publicado | Gate del propietario | CI confirmado |
|---|---|---|---|
| OV-OBS-11-CXC — **CLOSED** | [`c9d7e4f96fe56b4cb1dd583342199367538cf6e0`](https://github.com/szhinin89/erp-saas/commit/c9d7e4f96fe56b4cb1dd583342199367538cf6e0) | **259/259 PASS** | **#1272 SUCCESS** |
| SALES-RETURN-REFUND-DEFAULT-01 — **CLOSED** | [`62fb19ac99d04d5a856af0bfbee1118fd216c9a4`](https://github.com/szhinin89/erp-saas/commit/62fb19ac99d04d5a856af0bfbee1118fd216c9a4) | **258/258 PASS** | **#1273 SUCCESS**, 21 jobs aprobados, cero fallidos, Azure omitido |

Se retiran de WORK_QUEUE ambas actuaciones y la observación original del reembolso por defecto
en efectivo, resuelta por SALES-RETURN-REFUND-DEFAULT-01. Este cierre supera las menciones previas
a gate, revisión, commit o CI pendientes de estos dos alcances; los registros siguientes conservan
la evidencia histórica a su fecha. No cierra ni modifica otros pendientes y no acredita despliegue Azure.

Se conservan las limitaciones del reembolso: **sin prueba manual del ERP ni nueva prueba de carrera
concurrente cobro-vs-crédito**; no se presentan como realizadas. La evidencia sigue siendo la lectura
HTTP/PostgreSQL efímera, la interacción del modal en jsdom y la cobertura concurrente existente.

Actualización exclusiva de `STATUS.md` y `docs/agent/WORK_QUEUE.md`; controles limitados a
`git diff --check` y guardrail documental. Sin código funcional, SSOT, FEATURES, Dashboard,
pruebas funcionales, build, staging, commit, push ni merge en esta actuación. Pendiente únicamente
el commit de este cierre documental por el propietario.

## SALES-RETURN-REFUND-DEFAULT-01 — CLOSED; publicado y validado por CI #1273 (2026-12-08)

Mejora funcional de UX y prevención de errores operativos expresamente autorizada; cierre confirmado arriba.
Contrato funcional único: [CxC — Propuesta de reembolso de venta](docs/architecture/receivables.md#propuesta-de-reembolso-de-venta).
KEEP: backend financiero, locks, reglas CxC/Caja, impuestos, notas de crédito, contabilidad e inventario.

- **Gate independiente confirmado por el propietario:** API con HTTP/PostgreSQL **4/4 PASS**,
  Application **2/2 PASS**, frontend **53/53 PASS**, arquitectura **199/199 PASS**;
  total **258/258 PASS**, cero fallos y cero omitidas. Lint: 0 errores y 37 advertencias.
  TypeScript, build, guardrails PowerShell, documentación y `git diff --check`: PASS.
  Esta confirmación supera las menciones anteriores al gate pendiente, incluidas FEATURES y WORK_QUEUE.
- **Revisión final autorizada, conforme:** verificados los siete puntos del propietario contra el diff,
  los dos archivos nuevos y los contratos vigentes; sin defectos ni incompatibilidades directas detectadas.
  Cada apertura ejecuta la lectura por factura; el service solo admite ausencia ante 404 `NOT_FOUND`,
  valida identidad, estado y saldo finito no negativo, y propaga otros errores. `ready` exige modal abierto,
  clave del documento actual y consulta resuelta; carga/error/anulada bloquean la autorización.
  El cleanup invalida las respuestas al cerrar, reabrir o cambiar documento; `proposalInitialized`
  impide que actualizar el saldo sobrescriba las asignaciones ya editadas. Decimal.js calcula mínimo,
  remanente y suma sin redondeos nuevos; el schema existente valida escala y suma exacta. Se requiere
  pulsar Autorizar y se envían exclusivamente los valores confirmados; tras rechazo se conserva la edición
  y se exige actualizar, sin conversión automática. Ventas consume la nueva facade pública de Finance,
  que delega al service existente sin duplicar HTTP ni DTOs. Backend productivo intacto: transacción,
  locks con recarga, validación de saldo vigente y rollback conservados. Solo cambia un test backend.
  No se repitieron pruebas ni build, ni se modificó código funcional durante esta revisión.
- **Exclusiones del futuro commit:** `docs/ci/PLATFORM_GUARD_REPORT.md` y
  `docs/future-platform/API_USAGE_GRAPH.json`, regenerados por el gate, restaurados al contenido de HEAD;
  quedan sin diff. Sin staging, commit, push ni merge. Pendiente exclusivamente autorización de commit
  y posterior proceso del propietario; no CLOSED.

- **Reproducción inicial:** modal y sus 5/5 pruebas existentes PASS antes del cambio; `useEffect`
  reiniciaba siempre a una fila Cash por el total, sin consulta del saldo. Esa propuesta era también
  la esperada por las pruebas existentes. Mejora independiente autorizada, sin reabrir P0-01.
- **Implementación:** se extiende el service existente de Finance con `byInvoice`, expuesto mediante
  facade pública; el modal consulta cada apertura, bloquea carga/error/anulada, ofrece reintento y
  descarta lecturas obsoletas. Propuesta editable con Decimal.js, sin ceros; confirmación explícita.
  Una actualización conserva las asignaciones editadas; tras rechazo exige consultar y confirmar
  nuevamente, sin convertir crédito en efectivo. Acciones en el footer oficial de ZHModal.
- **Consulta real acreditada:** `ReceivableCustomerFilterApiTests.Consulta_por_factura*`, HTTP y
  PostgreSQL real del fixture Testcontainers existente, **4/4 PASS**, cero omitidas: original 100,
  cobrado 0/75/100 → saldo 100/25/0; ausencia → 404 `NOT_FOUND`. Se verifica el contrato del
  controller, handler y `ToOkOrNotFound`; permisos/red/servidor/404 inválido nunca equivalen a cero.
  Primer intento: cuatro fallos de inicialización del fixture por Docker inaccesible en sandbox,
  sin ejecutar cuerpos; repetición con acceso ampliado al Docker local 4/4 PASS. Sin bases de negocio.
- **Frontend focal:** **53/53 PASS**, cuatro archivos: pruebas existentes del modal ampliadas,
  formulario `SalesReturnFormPage.creditNote`, schema existente y contrato del service. Casos de
  contado sin CxC, crédito sin cobros, parcial/pagada, menor/igual/mayor al saldo, sin filas cero,
  error/carga/reintento, cierre/reapertura de igual factura, cambio de factura abierta y respuestas
  tardías, anulada, edición y confirmación exacta, rechazo sin conversión y conservación tras actualizar;
  precisión 0.30 = 0.10 + 0.20 y validaciones de suma/escala del schema existente.
- **Protección backend:** **2/2 PASS** en rechazos existentes `SalesReturnRefundHandlerTests`
  (`BalanceDue_insuficiente_falla`, `BalanceDue_cero_rechaza_credito`). Revisión focal confirma
  transacción de Authorize, `GetByInvoiceIdForUpdateAsync` → `GetByIdsForUpdateAsync`, `FOR UPDATE`
  con tenant/empresa y recarga antes de `ApplyReturnCredit`, rechazo antes de mutar y rollback.
  Cobertura concurrente vigente: `ReceivableCollectionConcurrencyTests` (competencia por saldo),
  `SalesCancelCollectionConcurrencyTests` (devolución/crédito contra anulación) y
  `SalesReturnRefundHandlerTests` (insuficiencia y rollback). No se repiten esas suites acreditadas;
  no se añade una carrera nueva cobro-vs-crédito ni se declara haberla ejecutado en esta intervención.
  No se demuestra carencia de protección financiera ni se amplía el backend productivo.
- **Guardrails:** arquitectura **199/199 PASS**, runner completo PASS con cero infracciones nuevas;
  score informativo 25/100. PowerShell `-SkipFrontendChunk` PASS; lint PASS (0 errores, 37 warnings
  en otros archivos), `tsc -b` PASS y build PASS. Build conserva advertencias de chunk >500 kB e
  import estático/dinámico de logout; sin incompatibilidad directa detectada. Los reportes generados
  por build se devuelven a su contenido original para no incluir cambios ajenos.
- **Límite de evidencia:** no se realizó una sesión manual en el ERP abierto ni se usaron datos
  históricos. La evidencia real del saldo es HTTP/PostgreSQL efímero; interacción del modal en jsdom.
  Gate independiente PASS y revisión final conforme; pendiente autorización de commit del propietario.
  Sin staging, commit, push, merge, esquema, migraciones, datos históricos ni Dashboard.

Inventario exacto de los **11 archivos autorizados** (nueve modificados y dos nuevos):

| Archivo | Cambio |
|---|---|
| `FEATURES.md` | Referencia a la propuesta editable |
| `STATUS.md` | Evidencia, gate del propietario y revisión final |
| `docs/agent/WORK_QUEUE.md` | Actuación independiente; estado vigente en esta entrada |
| `docs/architecture/receivables.md` | SSOT de la propuesta y sus bloqueos |
| `docs/archive/plans/P0-01_SALES_RETURN_IMPLEMENTATION_PLAN.md` | Decisión previa actualizada con autorización expresa |
| `backend/src/ERP.API.Tests/Integration/ReceivableCustomerFilterApiTests.cs` | Cuatro casos HTTP/PostgreSQL de lectura real |
| `frontend/src/modules/finance/api/receivableService.ts` | Lectura y validación del contrato existente |
| `frontend/src/modules/finance/api/receivableService.test.ts` | **Nuevo**, pruebas del contrato de consulta |
| `frontend/src/modules/finance/facades/receivableLookupFacade.ts` | **Nuevo**, contrato público de Finance para Ventas |
| `frontend/src/modules/sales/components/AuthorizeSalesReturnModal.tsx` | Propuesta editable, consulta y bloqueos |
| `frontend/src/modules/sales/components/AuthorizeSalesReturnModal.test.tsx` | Cobertura focal ampliada del modal |

Diff revisable con `git diff` y los dos archivos nuevos visibles con `Get-Content`
(Git no incluye archivos sin seguimiento en `git diff`).

Comandos del gate PASS del propietario (evidencia; no repetir en esta revisión), desde la raíz:

```powershell
dotnet test backend/src/ERP.API.Tests/ERP.API.Tests.csproj --no-restore --filter "FullyQualifiedName~ReceivableCustomerFilterApiTests.Consulta_por_factura"
dotnet test backend/src/ERP.Application.Tests/ERP.Application.Tests.csproj --no-restore --filter "FullyQualifiedName~SalesReturnRefundHandlerTests.BalanceDue_insuficiente_falla|FullyQualifiedName~SalesReturnRefundHandlerTests.BalanceDue_cero_rechaza_credito"
Push-Location frontend
npm.cmd run test:unit -- src/modules/sales/components/AuthorizeSalesReturnModal.test.tsx src/modules/sales/pages/SalesReturnFormPage.creditNote.test.tsx src/modules/sales/schemas/salesReturnSchema.test.ts src/modules/finance/api/receivableService.test.ts
npm.cmd run lint
npx.cmd tsc -b
npm.cmd run build
npm.cmd run architecture:check
Pop-Location
powershell -NoProfile -ExecutionPolicy Bypass -File tools/architecture/check-architecture-guardrails.ps1 -SkipFrontendChunk
node tools/architecture/run-all.mjs --only documentation
git diff --check
git status --short
git diff --stat
git diff
Get-Content frontend/src/modules/finance/api/receivableService.test.ts
Get-Content frontend/src/modules/finance/facades/receivableLookupFacade.ts
```

Gate del propietario PASS registrado y revisión final conforme. Detenido para autorización de commit;
sin staging, commit, push ni merge. No CLOSED.

## OV-OBS-11-CXC — CLOSED; publicado y validado por CI #1272 (2026-12-08)

BUG REAL de semántica del saldo, corrección expresamente autorizada. Contrato actualizado en
[CxC — Saldo, cuotas y estado](docs/architecture/receivables.md#saldo-cuotas-y-estado).
Gate PASS, revisión final y publicación acreditados; cierre confirmado arriba.

- **Gate independiente confirmado por el propietario:** Domain **49/49 PASS**, Application
  **9/9 PASS**, API con PostgreSQL real y HTTP **2/2 PASS**, arquitectura **199/199 PASS**;
  total **259/259 PASS**, cero fallos y cero omitidas. Guardrails PowerShell y
  `git diff --check` PASS. Diff validado en ese gate: **7 archivos, +156/−9 líneas**.
- **Revisión final autorizada, conforme:** el único cambio funcional productivo es
  `SalesReceivable.BalanceDue`; retorna cero para `cancelled` y conserva la resta original para
  los demás estados. No asigna ni modifica `OriginalAmount` o `PaidAmount`; `Cancel` y sus
  protecciones permanecen intactos. Sin cambios productivos en mapper, API, frontend ni filtros.
  Las pruebas añadidas/reforzadas acreditan importes intactos, cuotas vacías, saldo cero y
  etiqueta `Anulada` en mapper y HTTP listado/detalle tras persistencia PostgreSQL; la anulada
  queda excluida de paid/pending. La cobertura existente conserva pendiente/parcial/pagada y
  rechazos de cobro/crédito sobre anulada; la nueva prueba conserva el rechazo de anulación con
  cobros sin mutar. No se retiraron ni debilitaron aserciones existentes. Sin desviaciones
  funcionales ni incompatibilidades directas detectadas; un comentario nuevo de prueba contiene
  `materializaci?n`, detalle tipográfico sin efecto funcional que se deja intacto en esta revisión.
  En esta actuación solo se actualiza `STATUS.md`; sin repetir pruebas, build ni ampliar alcance.
  Esta confirmación supera las menciones anteriores al gate y revisión pendientes, incluida la
  entrada de WORK_QUEUE; resta exclusivamente la autorización de commit y el proceso del propietario.

- Causa: `Cancel` conserva los importes históricos y elimina cuotas, pero la propiedad calculada
  seguía restando `OriginalAmount - PaidAmount` aun con estado `cancelled`; Application exponía
  ese valor sin alterarlo. Corrección mínima en la propiedad existente de `SalesReceivable`:
  condición aprobada `Status == "cancelled" ? 0m : OriginalAmount - PaidAmount`.
- Reproducción anterior al fix: test nuevo en `SalesReceivableTests`, **1 FAIL esperado**:
  `Expected receivable.BalanceDue to be 0M, but found 100M`. Las aserciones previas comprobaron
  original 100, cobrado 0, estado cancelled y cuotas vacías. Repetición diagnóstica confirmó lo mismo.
- Dominio focal **49/49 PASS**, cero fallos y omitidas: clases existentes `SalesReceivableTests`
  y `SalesReceivableInitialBalanceTests`. Incluye saldo pendiente/parcial/pagado, reversas,
  crédito de devolución y rechazo de cobro/crédito sobre anulada; nueva protección comprobada
  de anulación con cobros sin mutar estado, importes ni cuotas; carga inicial conservada.
- Application focal **9/9 PASS**, cero fallos y omitidas, en `SalesReceivableUseCasesTests`:
  mapper transmite saldo cero, original intacto y estado `cancelled` / `Anulada`; conserva
  pendiente, parcial y pagada. Sin cambios productivos en Application ni frontend.
- Integración focal **2/2 PASS**, cero fallos y omitidas, en `ReceivableCustomerFilterApiTests`:
  PostgreSQL real Testcontainers, base efímera `erp_test`; cancelación persistida y lectura con
  otro DbContext sin tracking, original 100, cobrado 0, saldo 0 y sin cuotas. HTTP real de listado
  y detalle conserva importes y etiqueta `Anulada`; filtros pending/paid excluyen anuladas.
  Se reutiliza además el caso existente de combinación de filtros. Total funcional: **60/60 PASS**.
- Limitaciones de ejecución resueltas: compilación paralela inicial chocó con un DLL compartido
  (CS2012); ejecución secuencial posterior compiló. Docker no accesible desde sandbox hizo fallar
  el constructor del fixture en los dos casos, sin ejecutar sus cuerpos; repetición con permiso
  ampliado al Docker local completó 2/2 PASS. No acceso a bases de negocio ni datos históricos.
- Guardrails: `npm.cmd run architecture:check` **PASS**, 199/199 tests, cero nuevas infracciones;
  score informativo preexistente 25/100. PowerShell `-SkipFrontendChunk` **PASS**.
  Se usó `npm.cmd` y `powershell -ExecutionPolicy Bypass` por la política local de scripts.
  Check documental focal **1/1 PASS**, referencias modificadas vigentes y `git diff --check` PASS.
- Alcance: cuatro archivos de código/pruebas (entidad y las tres clases citadas), esta entrada,
  SSOT y WORK_QUEUE. KEEP: contratos API, frontend, filtros, contabilidad, anticipos, anulaciones
  de facturas, devoluciones, carga inicial y precisión. Sin incompatibilidad directa detectada;
  no se repitieron suites de intervenciones cerradas ni se ampliaron pruebas a otros módulos.
  Sin migraciones, cambios de esquema o datos existentes, CxP, Compras, Caja, Dashboard,
  refactors, staging, commit, push ni merge.

Comandos del gate aprobado por el propietario (evidencia; no repetir):

```powershell
dotnet test backend/src/ERP.Domain.Tests/ERP.Domain.Tests.csproj --no-restore --filter "FullyQualifiedName~SalesReceivableTests|FullyQualifiedName~SalesReceivableInitialBalanceTests"
dotnet test backend/src/ERP.Application.Tests/ERP.Application.Tests.csproj --no-restore --filter "FullyQualifiedName~SalesReceivableUseCasesTests"
dotnet test backend/src/ERP.API.Tests/ERP.API.Tests.csproj --no-restore --filter "FullyQualifiedName~ReceivableCustomerFilterApiTests.Anulada_persistida|FullyQualifiedName~ReceivableCustomerFilterApiTests.Se_combina_con_el_filtro_de_estado"
Push-Location frontend
npm.cmd run architecture:check
Pop-Location
powershell -NoProfile -ExecutionPolicy Bypass -File tools/architecture/check-architecture-guardrails.ps1 -SkipFrontendChunk
git diff --check
git status --short
git diff --stat
```

Gate independiente PASS confirmado y revisión final conforme. Se detiene aquí para autorización
de commit; sin staging, commit, push ni merge. No CLOSED.

## Cierre documental autorizado — Compras, condición de pago y devoluciones F1; CI #1270 SUCCESS (2026-12-08)

El propietario autoriza el cierre de los cuatro alcances siguientes y confirma su verificación
directa en GitHub: **CI #1270 SUCCESS**, commit publicado
[`196c10de5094636d84a061da9e370cd9744b9803`](https://github.com/szhinin89/erp-saas/commit/196c10de5094636d84a061da9e370cd9744b9803),
**21 jobs aprobados, 0 fallidos y despliegue Azure omitido**. Valida el código acumulado,
incluida la corrección de los dos fixtures que fallaron en CI #1269. No acredita un despliegue.

| Alcance autorizado | Estado conciliado | Evidencia conservada |
|---|---|---|
| PURCHASES-INVENTORY-POSTING-GUARD-01 | **CLOSED**, solo prevención del descuadre | Gate del propietario, revisión final y código publicado integrado en el acumulado validado por CI #1270; deuda contable de servicios fuera de este cierre |
| SALES-PAYMENT-CONDITION-01 | **CLOSED**, corrección de condición efectiva de venta directa | Gate 476/476 PASS, revisión final, publicación `a9cee8449d85991fad0e1d437ada7571b736a325` y validación acumulada CI #1270 |
| SALES-PAYMENT-CONDITION-01-CI-FIX | **CLOSED**, exclusivamente los dos fixtures | Gate 22/22 PASS, revisión final y publicación `196c10de5094636d84a061da9e370cd9744b9803`; CI #1270 SUCCESS |
| SALES-RETURN-CONSUMER-FINAL-NC-01 — F1 | **CLOSED exclusivamente F1**, prevención | Integrada anteriormente y validada por CI #1267 SUCCESS, confirmado por el propietario; F2 no implementada ni autorizada |

Conciliación de CI: **#1268 cancelado**, sin acreditarlo como PASS; **#1269 FAILURE** por
los dos mocks incompletos de `ISalesCreditRequirementPolicy` (Application e Infrastructure-07);
**#1270 SUCCESS** valida el código acumulado tras el fix. El fallo de #1269 se conserva como
evidencia histórica, no como fallo vigente del acumulado aprobado.

Permanecen íntegros los límites y pendientes: F2 de devoluciones y la excepción fiscal NC-003
sin regularización; condición de crédito congelada de facturas de Pedidos; deuda contable
`PURCHASES-SERVICE-LINES-POSTING-DEBT`, incluida su vista previa pendiente; y los demás
pendientes tributarios, operativos y de producción ya documentados. No se cierra ningún otro
alcance ni se autoriza implementación adicional o producción.

Las referencias previas a staging, commit, push o CI pendientes de estos cuatro alcances quedan
superadas por esta conciliación; los registros fechados anteriores conservan la evidencia a su
fecha. Este cierre solo modifica `STATUS.md` y `WORK_QUEUE.md`; sin pruebas funcionales, build,
Dashboard, cambios de código, staging, commit, push ni merge. Pendientes exclusivamente staging
y commit de esta actualización documental por el propietario.

## SALES-PAYMENT-CONDITION-01-CI-FIX — CLOSED; publicado y validado por CI #1270 (2026-12-08)

Corrección focal autorizada por el propietario. Base `main` /
`a9cee8449d85991fad0e1d437ada7571b736a325`, commit publicado. Según la evidencia del
propietario, [CI #1269](https://github.com/szhinin89/erp-saas/actions/runs/47959465549)
terminó FAILURE: Application 3950 PASS / 1 FAIL e Infrastructure-07 417 PASS / 1 FAIL;
los demás jobs de pruebas y arquitectura PASS. **CLOSED por autorización del propietario**:
gate PASS, revisión final y publicación del fix en `196c10de5094636d84a061da9e370cd9744b9803`,
validado con el acumulado por CI #1270 SUCCESS. Se conserva abajo la evidencia del fallo previo.

- Causa: fixtures con `Mock.Of<ISalesCreditRequirementPolicy>()` sin configurar
  `GetCashFallbackAsync`; la liquidación completa recibía un resultado nulo del mock y
  producía `NullReferenceException` en Create (`SalesDraftUseCases.cs:429`) y Update
  (`SalesDraftUseCases.cs:933`). El resolver real devuelve un `Result` explícito.
- `SalesDiscountAndDraftBranchScopeTests.cs`: el fixture de Update configura el mock para
  devolver `Result<PaymentTerm>.Success` con Contado activo, código canónico y los datos del
  snapshot existente. Se conserva el resto del fixture y todas las aserciones originales.
- `SalesWarehouseScopeA6Tests.cs`: helper de mock con `Result<PaymentTerm>.Success(Term)`,
  reutilizado tanto por Create como por Update; `Term` es la condición Contado ya persistida
  del fixture. Sin cambios en aserciones de seguridad, sucursales, bodegas, persistencia
  o autorización. Clasificación: BUG REAL en fixtures; KEEP del código funcional.
- Validación exclusiva autorizada: Application **16 PASS / 0 FAIL / 0 omitidas**;
  Infrastructure **6 PASS / 0 FAIL / 0 omitidas**, con PostgreSQL real mediante Testcontainers
  existente y acceso al Docker local fuera del sandbox. Total focal **22/22 PASS**.
  Sin fallos adicionales; sin repetir las 476 pruebas aprobadas ni ejecutar build completo,
  frontend, cambios de arquitectura/CI, esquema o datos existentes.
- Archivos de esta corrección: los dos archivos de pruebas anteriores y `STATUS.md`.
  Los informes automáticos `docs/ci/PLATFORM_GUARD_REPORT.md` y
  `docs/future-platform/API_USAGE_GRAPH.json` no se editan en esta corrección y quedan excluidos.
  `git diff --check` PASS; en el gate del fix había solo estos tres archivos modificados, sin archivos nuevos.
- **Gate confirmado por el propietario:** Application **16/16 PASS**, Infrastructure con
  PostgreSQL real **6/6 PASS**, total **22/22 PASS**, cero fallos y cero omitidas;
  `git diff --check` PASS. Diff aprobado en ese gate: 3 archivos, **+60/−3** líneas.
- **Revisión final autorizada y completada:** ambos mocks devuelven un `Result` exitoso
  y no nulo con condición Contado activa, una cuota y cero días. Application reutiliza los
  datos del snapshot y el código canónico; Infrastructure devuelve el mismo `Term` persistido
  tanto en Create como en Update. El diff solo añade/configura esos mocks y sustituye su
  inyección: todas las aserciones originales de seguridad, sucursal, bodega, persistencia y
  autorización permanecen sin modificaciones. Sin cambios de producción, fallbacks nuevos,
  archivos adicionales ni desviaciones del alcance. En aquella revisión final solo se modificó
  `STATUS.md`; no se ejecutaron pruebas ni build.
- La limitación de Pedidos con condición de crédito congelada permanece vigente. El código
  del fix ya está publicado y su CI posterior aprobado; no quedan pendientes de publicación
  ni validación remota de esta corrección. Este cierre documental no amplía su alcance.

Comandos del gate aprobado por el propietario (evidencia; no repetir):

```powershell
dotnet test backend/src/ERP.Application.Tests/ERP.Application.Tests.csproj --no-restore --filter "FullyQualifiedName~SalesDiscountAndDraftBranchScopeTests"
dotnet test backend/src/ERP.Infrastructure.Tests/ERP.Infrastructure.Tests.csproj --no-restore --filter "FullyQualifiedName~SalesWarehouseScopeA6Tests"
git diff --check
git status --short
git diff --stat
```

## SALES-PAYMENT-CONDITION-01 — CLOSED; publicado y validado por CI #1270 (2026-12-08)

Autorizado el 2026-12-07. Base `main` / `0fc58b63526046a83eaac5c23d3b1235fef802ad`,
árbol limpio al iniciar. **BUG REAL; CLOSED por autorización del propietario**, tras el gate
PASS, revisión final y publicación en `a9cee8449d85991fad0e1d437ada7571b736a325`.
CI #1270 SUCCESS sobre `196c10de5094636d84a061da9e370cd9744b9803` valida el acumulado con el fix de fixtures.
Contrato vigente y excepción de Pedidos:
[SSOT Facturación](docs/architecture/backend.md#condiciones-de-pago-y-cronogramas).

- Reproducción antes del fix: **2/2 FAIL esperados**, cliente Crédito 30 con pago completo,
  condición habitual o explícita; conservaba 30 días en vez de Contado. La autorización
  rechazaba correctamente ese snapshot inconsistente: su protección se conserva.
- Causa: Create daba prioridad al plazo explícito/default sobre la liquidación completa;
  Update limpiaba cuotas, pero conservaba el plazo de crédito; el aviso UI lo exigía siempre.
- Reutilizados `SalesSettlementPolicy`, `SalesPaymentModality`, `PaymentTermSnapshot`,
  `ISalesCreditRequirementPolicy`, resolver oficial de Contado y catálogos activos. Sin nueva
  fórmula ni cambios de precisión. KEEP: guards de Pedidos/Consumidor Final, destinos de cobro,
  motor fiscal/contable e históricos autorizados. Sin migraciones ni cambios de datos existentes.
- UI: composición local de `ZHField`, `ZhSelect` y `ZHPageNotice`, como el formulario de
  Pedidos; sin CSS, componente genérico ni sistema visual paralelos. El selector de plazo permite
  volver a crédito y el aviso refleja el pago completo. Textos es/en. Se retira la excepción
  PR-7 obsoleta de PaymentMethodsSection, ahora por debajo de 500 líneas, como exige el guard.
- Application: **218/218 PASS**, incluye Consumidor Final, consistencia crédito/CxC, edición,
  validez explícita, snapshot congelado, impuestos, XML, parser/composición RIDE y tirilla.
- PostgreSQL real Testcontainers: persistencia/rollback **3 casos distintos PASS** (el existente
  1/1; los 2 nuevos 2/2 tras corregir una aserción que contaba la apertura de caja ajena a la
  factura). API: **8 casos distintos PASS**; ejecución final 5 PASS / 3 FAIL de preparación
  del fixture (sin líneas cargadas, el cronograma debía recibir el total ya calculado), y
  repetición de solo esos tres casos **3/3 PASS**. La autorización elimina las cuotas antiguas
  persistidas también con efectivo/transferencia/combinados. CxC, caja física, asientos y
  reintentos comprobados; ningún fallo u omitida pendiente.
  Docker requirió acceso fuera del sandbox; solo bases efímeras, sin acceder a erp_zh_dev.
- Frontend: **48/48 PASS** en tres archivos; repetición focal final **22/22 PASS**;
  `tsc -b` y build PASS; lint PASS (0 errores, 37 avisos existentes).
  `architecture:check` PASS (199/199; 0 nuevas infracciones), guardrail PowerShell PASS.
  Runner completo repetido sobre el código final: 0 nuevas infracciones; check documental
  y `git diff --check` PASS.
- Limitación deliberada: las facturas de Pedidos a Crédito conservan la incompatibilidad con
  pago inmediato completo; admitirlo requiere decisión del propietario sobre ADR-049. Borradores
  antiguos con plazo de crédito inconsistente requieren guardarse antes de autorizar (la UI lo
  hace). Sin nueva emisión externa SRI ni inspección visual del RIDE en esta intervención.
- **Gate ejecutado y confirmado por el propietario:** Application **218/218 PASS**,
  Infrastructure PostgreSQL **3/3 PASS**, API PostgreSQL **8/8 PASS**, frontend **48/48 PASS**
  y guardrails **199/199 PASS**: **476/476 PASS**, cero fallos y cero omitidas. TypeScript,
  build, lint, guardrail PowerShell, documentación y `git diff --check` PASS;
  cero nuevas infracciones de arquitectura. Esta evidencia sustituye el gate pendiente.
- **Revisión final autorizada y completada:** sin desviaciones del alcance en el diff revisado.
  (1) La venta directa totalmente cubierta usa el Contado activo oficial; el explícito inválido
  sigue rechazándose. (2) Cronograma y CxC usan exclusivamente el saldo pendiente; se limpian
  cuotas y vencimiento de borradores saldados. (3) No hay escrituras de configuración comercial
  del cliente en producción; la prueba HTTP verifica su conservación. (4) Se mantienen destinos
  reales de cobro y efectivo físico separado, importes declarados, posting y consumidores XML/RIDE;
  estos últimos conservan sus pagos, códigos y contrato vigente, sin nueva emisión externa.
  (5) `SalesPaymentModality`, política fiscal de Consumidor Final y guards de Pedidos permanecen
  intactos; el snapshot comercial vinculado no se normaliza. (6) Se reutilizan políticas,
  catálogos y componentes oficiales; sin fórmula adicional, esquema, motor fiscal/contable,
  datos históricos, refactors ni funcionalidades ajenas. Se revisaron también los dos archivos
  nuevos y los ajustes de fixtures y la retirada de la excepción PR-7 obsoleta.
- La revisión final previa solo modificó `STATUS.md` y `WORK_QUEUE.md`, sin cambios funcionales
  ni repetición de pruebas aprobadas. Publicación y CI ya acreditados; se cierra exclusivamente
  la corrección implementada. La limitación de Pedidos a Crédito congelado permanece vigente.

Inventario de los 24 archivos de la intervención ya publicada (evidencia de la entrega original).
Fueron nuevos `SalesOrderInvoicingApiTests.PaymentCondition.cs` y `PaymentConditionSection.tsx`;
los otros 22 ya existían. Esta lista no autoriza operaciones Git en el cierre documental.

```text
FEATURES.md
STATUS.md
backend/src/ERP.API.Tests/Integration/SalesOrderInvoicingApiTests.cs
backend/src/ERP.API.Tests/Integration/SalesOrderInvoicingApiTests.PaymentCondition.cs
backend/src/ERP.API.Tests/Integration/SalesReturnEndToEndTests.cs
backend/src/ERP.Application.Tests/Sales/AuthorizeSalesInvoiceHandlerTests.cs
backend/src/ERP.Application.Tests/Sales/CreateSalesDraftHandlerTests.cs
backend/src/ERP.Application.Tests/Sales/SalesCreditRequirementPolicyTests.cs
backend/src/ERP.Application.Tests/Sales/UpdateSalesDraftScheduleTests.cs
backend/src/ERP.Application/Modules/Sales/Services/SalesCreditRequirementPolicy.cs
backend/src/ERP.Application/Modules/Sales/UseCases/AuthorizeSalesUseCases.cs
backend/src/ERP.Application/Modules/Sales/UseCases/SalesDraftUseCases.cs
backend/src/ERP.Domain/MasterData/Constants/PaymentTermCodes.cs
backend/src/ERP.Domain/Modules/Sales/Entities/SalesInvoice.cs
backend/src/ERP.Infrastructure.Tests/Persistence/Sales/UpdateSalesDraftAtomicityPostgreSqlTests.cs
docs/agent/WORK_QUEUE.md
docs/architecture/backend.md
frontend/src/i18n/locales/en.json
frontend/src/i18n/locales/es.json
frontend/src/modules/sales/components/PaymentConditionSection.tsx
frontend/src/modules/sales/components/PaymentMethodsSection.collection.test.tsx
frontend/src/modules/sales/components/PaymentMethodsSection.tsx
frontend/src/modules/sales/pages/SalesPage.tsx
tools/architecture/architecture-grandfather.json
```

Excluidos expresamente de la intervención y de este cierre: `docs/ci/PLATFORM_GUARD_REPORT.md`
y `docs/future-platform/API_USAGE_GRAPH.json`; no forman parte de los archivos autorizados.

Comandos PowerShell del gate aprobado por el propietario (evidencia; no repetir):

```powershell
Set-Location C:\ProyectCursor\erp-saas
$appFilter = 'FullyQualifiedName~CreateSalesDraftHandlerTests|FullyQualifiedName~UpdateSalesDraftScheduleTests|FullyQualifiedName~SalesCreditRequirementPolicyTests|FullyQualifiedName~AuthorizeSalesInvoiceHandlerTests|FullyQualifiedName~SalesOrderInvoiceGuard|FullyQualifiedName~SalesFiscalXmlDeclarationTests|FullyQualifiedName~InvoiceRideXmlParserTests|FullyQualifiedName~DefaultInvoiceRideTemplateTests|FullyQualifiedName~GetSalesReceiptPrintPayloadHandlerTests'
dotnet test backend/src/ERP.Application.Tests/ERP.Application.Tests.csproj --no-restore --filter $appFilter
dotnet test backend/src/ERP.Infrastructure.Tests/ERP.Infrastructure.Tests.csproj --no-restore --filter 'FullyQualifiedName~UpdateSalesDraftAtomicityPostgreSqlTests'
$apiFilter = 'FullyQualifiedName~PaymentCondition01|FullyQualifiedName~SalesOrderInvoicingApiTests.Los_datos_comerciales_quedan_protegidos_y_el_cobro_se_completa|FullyQualifiedName~SalesOrderInvoicingApiTests.Un_borrador_liberado_no_se_autoriza'
dotnet test backend/src/ERP.API.Tests/ERP.API.Tests.csproj --no-restore --filter $apiFilter
Push-Location frontend
npx.cmd vitest run src/modules/sales/components/PaymentMethodsSection.collection.test.tsx src/modules/sales/hooks/useSalesPage.posHardening.test.ts src/modules/sales/pages/SalesPage.orderOrigin.test.tsx
npm.cmd run lint
npx.cmd tsc -b
npm.cmd run build
npm.cmd run architecture:check
Pop-Location
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools/architecture/check-architecture-guardrails.ps1 -SkipFrontendChunk
node tools/architecture/run-all.mjs --only documentation
git diff --check
git status --short
```

El build genera los informes habituales de Platform; no forman parte de este fix.
Gate PASS, publicación y validación acumulada CI #1270 confirmados; alcance CLOSED.


## PURCHASES-INVENTORY-POSTING-GUARD-01 — CLOSED; prevención publicada y validada por CI #1270 (2026-12-08)

Autorizado el 2026-12-07; base `main` / `d91d88eee`, limpia y coincidente con el SHA remoto al
iniciar. **BUG REAL; CLOSED por autorización del propietario**, con gate PASS, revisión final,
código publicado y validación acumulada de CI #1270 SUCCESS sobre
`196c10de5094636d84a061da9e370cd9744b9803`. El cierre solo abarca la prevención implementada.
Comportamiento y limitación de facturas mixtas: [Compras §4](docs/architecture/purchases.md#4-confirmación).
Relación con `PURCHASES-SERVICE-LINES-POSTING-DEBT`: solo prevención del descuadre; la ampliación
contable y la vista previa del origen distribuido siguen pendientes y sin autorización.

- Reproducción previa: 3/3 casos nuevos esperaban rechazo, pero confirmaban (servicio 20.00,
  línea manual sin ítem 20.00, servicio con costo externo 23.00; ninguna entrada de inventario).
- Application: **49/49 PASS**, handler y traductor contable. PostgreSQL real efímero: 16 casos
  distintos finalmente verificados; ejecución inicial focal **13 PASS / 3 FAIL** por fixtures,
  repetición de atomicidad **5/5 PASS** tras corregir claves compuestas del snapshot y seguimiento
  de filas fiscales nuevas (dos casos ya pasaban). Sin fallos pendientes ni pruebas omitidas.
- `npm.cmd run architecture:check` **PASS** (199 pruebas; 0 infracciones nuevas), guardrails
  PowerShell `-SkipFrontendChunk` **PASS**, check documental y `git diff --check` **PASS**.
- **Gate ejecutado y confirmado por el propietario:** Application **49/49 PASS**, PostgreSQL real
  **16/16 PASS**, guardrails **199/199 PASS**, Architecture gate **0 nuevas violaciones**,
  guardrail PowerShell **PASS** y `git diff --check` **PASS**; 8 archivos modificados y 1 nuevo.
- Revisión final autorizada y completada sobre ese diff: sin desviaciones del alcance. Comparación
  exacta entre los componentes del evento contable y los mismos tramos acumulados enviados al Kardex;
  rechazo anterior a efectos económicos, rollback y limpieza del tracker existentes, conservación
  persistida del borrador/cuotas y ausencia de Kardex, CxP, asientos, obligaciones y retenciones.
  Costos distribuidos, transporte con/sin IVA recuperable y residuos vigentes conservados.
  No se repitieron pruebas aprobadas ni se modificó código funcional durante esta revisión.
- Un handler, cinco archivos de pruebas y documentación de Compras/cola/estado. Sin cambios de
  motor fiscal/contable, ADR-053/054, Gastos, esquema, datos existentes ni Dashboard.
  Publicación y CI acreditados; sin pendientes de commit o CI del guard. La ampliación contable
  y la vista previa pendiente conservan su deuda separada, sin implementación autorizada.

## SALES-RETURN-CONSUMER-FINAL-NC-01 — F1 CLOSED e integrada con CI #1267 SUCCESS; F2 pendiente (2026-12-08)

Base `main` / `12bb2e002`, rama `fix/sales-return-consumer-final`. Implementación autorizada solo para
F1. **CLOSED exclusivamente F1 por autorización del propietario**: gate aprobado, integrada
anteriormente y validada con CI #1267 SUCCESS, confirmado directamente por el propietario.
F2 permanece sin implementación ni autorización; no se cierra la recuperación ni NC-003.
Gate confirmado por el propietario: Application **75/75 PASS (34,3 s)** y API PostgreSQL
**2/2 PASS (40,7 s)**, cero fallos y cero omitidas. Clasificación focal: BUG REAL documentado por NC-003; KEEP de snapshot fiscal,
autoridad electrónica, locks, permisos, scope multiempresa y cancelación de borradores.
Comportamiento y fundamento normativo verificados en fuentes oficiales del SRI: [SSOT](docs/architecture/backend.md#revertir-una-venta-un-solo-camino-por-factura-zh-sales-cancel-authorized-return-rule-01).

- Ampliada la autoridad existente `SalesReturnInvoiceEligibility`: consumida por Create, Update y
  Authorize; este último revalida bajo el lock transaccional existente antes de cualquier efecto.
  Mensajes distintos para estado interno no autorizado y restricción normativa.
- Frontend: aviso de restricción en Devoluciones y advertencia antes de emitir a Consumidor Final
  electrónico, mediante los componentes oficiales existentes.
- Pruebas afectadas: Application **75/75** (50 existentes sin PostgreSQL, 2 existentes con PostgreSQL
  real y 23 casos nuevos de estado electrónico, vigencia, snapshot y cancelación); API **2/2** HTTP
  con PostgreSQL real: borrador preexistente rechazado, efectivo/crédito CxC, sin cambios en Kardex,
  Caja, CxC, asientos, outbox, secuencial ni documento electrónico; cancelación permitida.
  Frontend **18/18**, `tsc -b` PASS y eslint focal 0 errores (aviso histórico max-lines de SalesPage).
- Guardrails: `npm.cmd run architecture:check` PASS (0 nuevas violaciones),
  `check-architecture-guardrails.ps1 -SkipFrontendChunk` PASS; `git diff --check` PASS.
  Docker requirió acceso fuera del sandbox al pipe local; solo bases efímeras de Testcontainers.
  Se corrigió una colisión de clave del fixture y se repitió únicamente el caso fallido de crédito.
- Archivos: dos use cases de devolución, cinco suites Application afectadas por la dependencia
  electrónica, la suite HTTP de concurrencia, SalesIssueModal y su prueba, SalesPage,
  SalesReturnFormPage, SSOT backend, STATUS y WORK_QUEUE.
- La implementación original no incluyó F2, regularización de NC-003, migraciones, datos
  históricos, precisión fiscal ni Dashboard. F1 ya está integrada; NC-003 conserva su excepción
  fiscal y F2 sigue sin implementación ni autorización.

Comandos del gate aprobado por el propietario (evidencia; no se repiten):

```powershell
dotnet test backend/src/ERP.Application.Tests/ERP.Application.Tests.csproj --no-restore --filter "FullyQualifiedName~SalesReturnDraftHandlerTests|FullyQualifiedName~SalesReturnDraftSpecialTaxTests|FullyQualifiedName~AuthorizeSalesReturnHandlerTests|FullyQualifiedName~AuthorizeSalesReturnCreditNoteWiringTests|FullyQualifiedName~SalesReturnRefundHandlerTests"
dotnet test backend/src/ERP.API.Tests/ERP.API.Tests.csproj --no-restore --filter "FullyQualifiedName~SalesReturnInvoiceStateConcurrencyTests.ConsumerFinal_"
```

El propietario confirmó PASS para ambos comandos e integración con CI #1267 SUCCESS;
F1 CLOSED. Se conserva el alcance abierto de F2 y la excepción fiscal NC-003
([flujo obligatorio](docs/architecture/enforcement.md#flujo-obligatorio-del-agente-por-fase)).

## PR #16 — CI #1263 FAILURE: corrección focal de pruebas desalineadas, sin commit (2026-12-07)

CI #1263 (`pull_request`, `758a02c23`): FAILURE, 11 pruebas en `infrastructure-02`, `infrastructure-03` y `api`.
Causa: expectativas de prueba no actualizadas tras ADR-053; sin defecto de lógica ni de esquema. Sin cambios de
motor fiscal, migraciones ni datos.

- `NegativeSaleCostA2Tests.Accounting12B_…`: `PendingQuantity` es `ExactDecimal` (contrato de `cb9cb7a56`); la
  expectativa usaba `decimal`.
- `PrecisionCapacityAlignmentMigrationTests` (3): cantidades en unidad base `numeric(28,16)` (ADR-053 §21,
  data-standards) en el mapa y en el round-trip (16 decimales); siembra del CHECK dentro de
  `ck_company_precision_policy_sales_exact_capacity` (≤ 14), cada límite verificado por su constraint y caso
  explícito 6+6+2 válido / 6+6+3 rechazado.
- `CompaniesApiSurfaceSnapshotTests` (2): GET/PUT `profile/special-tax-responsibilities` (ADR-053, `69c8a8ef3`;
  `companies.view`/`companies.update`) incorporados al conteo (18) y a los snapshots; diff limitado a esas dos rutas.
- `OpenApiContractTests` (5): ejemplo de Kardex con `quantity`/`previousQuantity`/`resultQuantity` como texto
  `ExactDecimal`; inventario + 2 operaciones de ADR-053 §21 (vistas previas de Compras y Ajustes: lote C 66, D1 44,
  2B-5 235, total 571, documentadas 567, envelope 563); descripción XML de `sourceUnitPrice` y
  `sourcePackagingLevelId` en `SalesOrders_GetItemPricing`.

Validación local: Infrastructure `NegativeSaleCostA2Tests` + `PrecisionCapacityAlignmentMigrationTests` 27/27
(PostgreSQL); API `CompaniesApiSurfaceSnapshotTests` 3/3, `OpenApiContractTests` 54/54 y los 5 casos fallidos 5/5.
CI remoto: pendiente de nueva ejecución.

## ADR-053 — CIERRE TÉCNICO CONDICIONADO autorizado por el propietario (2026-12-07)

**ADR-053: ACCEPTED — cierre técnico condicionado** ([§23](docs/decisions/ADR-053-sales-fiscal-calculation-engine.md#23-cierre-técnico-condicionado-2026-12-07)).
No es autorización tributaria definitiva ni autorización de producción: la autorización del SRI en el
ambiente de Pruebas es evidencia técnica. Actualización solo documental (ADR-053, ADR-054, STATUS,
WORK_QUEUE); sin cambios de código, contratos, migraciones ni datos; NC-003 sin regularizar.

**Decisiones del propietario:** D1 cobertura automatizada de 80 líneas aceptada con riesgo residual (caso
extremo no emitido); D2 ICE específico excluido del alcance operativo (pendiente funcional); D3 estrategia de
importes declarados aprobada técnicamente (confirmación tributaria previa a producción); D4 se conservan precios
originales, importes históricos y reparto de devoluciones (§7, §8); D5 etapas 8 y 9 aprobadas técnicamente con
las excepciones documentadas.

| Evidencia de cierre | Resultado | Fuente |
|---|---|---|
| Motor de precisión: implementación y pruebas | E1–E5 PASS | «cobertura y continuación de OV-05 a OV-12» |
| Validación operativa integral | OV-00–OV-12 aprobados | entradas OV fechadas 2026-12-06/07 |
| Conciliación contable interna | PASS: Kardex = mayor, 38 asientos Posted cuadrados, 0 obligaciones Pending/Failed, mayor 133.89 = 133.89 | «validación fiscal complementaria final» |
| Validación fiscal complementaria N1–N6 | Acreditada en Pruebas del SRI; limitaciones D1–D3 resueltas por decisión arriba | «Cobertura definitiva de criterios fiscales» |
| Gate del propietario | 131/131 PASS | «entrega final acumulada» |
| Presentación fiscal de resúmenes; historial de Ventas (HTTP 500) y listado de Devoluciones | Aprobados (técnica y visualmente) | «entrega final acumulada» |
| Validación aritmética RIDE | 9/9 documentos (7 facturas y 2 NC), revisión del propietario | esta entrada |
| Commit | `892da328d90c3bc9e98089800d63074e0b5ca35a`, publicado en `origin/review/adr-053-fiscal-calculation` | Git |
| Guardrail oficial de staging | PASS | «entrega final acumulada» |
| **CI remoto de `892da328d`** | **PENDIENTE — sin ejecución**: `ci.yml` solo se dispara en push a main/development/release/hotfix o en PR hacia esas ramas; la API de Actions no registra ejecuciones para ese SHA ni para la rama (consulta 2026-12-07). No se declara PASS | GitHub Actions |

**Pendientes obligatorios antes de producción V1 (no bloquean el cierre técnico):** confirmación tributaria
definitiva de D3; confirmaciones profesionales de [ADR-054 §3](docs/decisions/ADR-054-purchase-non-recoverable-taxes-inventory-cost.md#3-alcance-tributario-de-v1-y-limitaciones)
(marco contable por empresa, ICE de fabricantes e importadores, base de retención de renta con ICE), no
obtenidas; SALES-RETURN-CONSUMER-FINAL-NC-01 con la **excepción fiscal NC-003** (DEV-1cef7f35e2, NC
001-001-000000003, 6.70: Authorized en el ERP con efectos internos y NC rechazada por el SRI; el mayor difiere
de la posición respaldada por comprobantes autorizados en esos efectos hasta su regularización autorizada);
CI remoto; y los demás pendientes de [WORK_QUEUE](docs/agent/WORK_QUEUE.md), incluidas las observaciones
RIDE-OBS-01 a 04 y D2 (ICE específico).

## ADR-053 — entrega final acumulada de correcciones pendientes (2026-12-07)

**Gate del propietario 131/131 PASS y revisión visual aprobada; commit `892da328d` (guardrail oficial de
staging PASS, 35 archivos, +1688/−87), publicado. Cierre técnico condicionado en la entrada superior.** Base `f18069277` (rama `review/adr-053-fiscal-calculation`); diff único contra HEAD en
`C:\tmp\ADR-053-final-review.diff` (excluye `CollectionSection.test.tsx` y reportes generados
`docs/ci/PLATFORM_GUARD_REPORT.md` y `docs/future-platform/API_USAGE_GRAPH.json`). Sin cambios de
datos en `erp_zh_dev`, motor de precisión, fórmulas, importes históricos ni estados fiscales/contables.

| Corrección | Evidencia técnica | Revisión visual del propietario |
|---|---|---|
| Presentación fiscal de resúmenes (Compras base IVA, IRBPNR en Facturación y Devoluciones; `TotalIrbpnr` aditivo) | frontend 111/111; backend 17/17 + 24/24; Architecture .NET 173/173 | Compra 102 PASS; NC-004 PASS (IRBPNR 0.02) |
| Historial de Ventas HTTP 500 (`Lines.Taxes` en listado y reporte diario; error de consulta ≠ historial vacío) | regresión PostgreSQL roja→verde, clase 6/6; vitest 19/19 | Historial PASS (9 facturas) |
| Resumen fiscal del panel de Facturación sin desbordamiento | vitest 24/24 | Factura 012 PASS (010 comparte componente; sin revisión posterior explícita) |
| Listado de Devoluciones con NC, factura origen, cliente y estado SRI (contrato aditivo aprobado) | handler 1/1; PostgreSQL 7/7; API 24/24; Architecture .NET 173/173; vitest 5/5 | PASS (NC-003 «Rechazada por SRI» / NC-004 «Autorizada por SRI») |

**Gate del propietario: 131/131 PASS** (2026-12-07). Gates de la entrega: `tsc -b` PASS; eslint 0 errores; `architecture:check` 0 nuevas; guardrail
PowerShell PASS (SalesPage 764 ≤ 773, ADR-047); `git diff --check` PASS. Detalle por corrección
en las secciones siguientes.

**Pendientes vigentes al momento de esta entrega** (D1–D5 y RIDE resueltos después por el cierre
técnico condicionado; ADR-054 §3 se mantiene como requisito previo a producción). V1 — SALES-RETURN-CONSUMER-FINAL-NC-01 (bloqueante antes de producción), con la
**excepción fiscal NC-003** (`DEV-1cef7f35e2`, NC 001-001-000000003, 6.70): Authorized en el ERP con
efectos internos aplicados y NC rechazada por el SRI (error 69); no se regulariza sin decisión del
propietario. Además SALES-PAYMENT-CONDITION-01, OV-OBS-11-CXC, RECEIVABLES-MULTI-COLLECTION-01,
reembolso por defecto en efectivo, snapshot de costo de línea, ICE-CAPITALIZADO-TRAZABILIDAD y demás
entradas de [WORK_QUEUE](docs/agent/WORK_QUEUE.md).

## ADR-053 — ajustes finales de presentación (2026-12-07)

**Validación visual del propietario:** compra 102 PASS; historial de ventas PASS (9 facturas);
NC-004 PASS (IRBPNR 0.02); facturas 010/012 FAIL por desbordamiento del resumen tributario →
corregido; factura 012 y listado de Devoluciones **PASS** tras la corrección.
ADR-053 permanece abierto; sin cambios de importes, fórmulas, datos ni estados fiscales.

- **Tarea 1 — resumen fiscal del panel izquierdo de Facturación (implementado, sin commit):**
  causa: `.sales-tax-summary` era un flex de una sola línea con `white-space: nowrap`; con ICE e
  IRBPNR los cuatro importes excedían el ancho del panel. Ahora envuelve por pares completos
  (`.sales-tax-summary__item` indivisible), sin separadores «·» que quedarían al inicio de línea;
  Base e IVA siempre, ICE/IRBPNR solo si > 0 (mismos importes del servidor). Validación: vitest
  `SalesPage.viewportLayout.css` + `moneyValues` + `discountConsistency` 24/24; `tsc -b` PASS;
  eslint 0 errores; `architecture:check` PASS; guardrail PowerShell PASS (SalesPage 764 ≤ 773).
  Revisión visual: factura 012 PASS.
- **Tarea 2 — listado de Devoluciones de Venta (implementado, sin commit):** causa:
  `SalesReturnListDto` no publicaba número de NC, factura de origen, cliente (la columna
  «Cliente» mostraba el GUID) ni estado SRI; la búsqueda solo cubría `ReturnNumber`. Datos (solo
  lectura): NC-003 (`DEV-1cef7f35e2`, factura 011) documento electrónico Rejected; NC-004
  (`DEV-b57d9432b3`, factura 012) Authorized.
  **Contrato ampliado (aprobado por el propietario, aditivo):** `CreditNoteDocumentNumber`,
  `InvoiceNumber`, `CustomerName`, `CustomerTaxId` y `ElectronicStatus` ("None" sin documento).
  `GetSalesReturnListHandler` los resuelve con dos lecturas en lote por página
  (`GetReceivableSummariesByIdsAsync` y `GetCurrentStatesBySourcesAsync("Sales")`, mismo criterio
  que el historial de Facturación), sin N+1. `SalesReturnRepository.GetPagedAsync` busca por
  devolución, NC SRI, factura de origen y nombre/identificación del cliente. Frontend: columnas
  Nota de crédito (N.º interno como referencia secundaria; «Sin emitir» en borrador), Factura
  origen, Cliente (identificación secundaria), Fecha de creación, Total, Estado devolución, Estado SRI
  (`SalesElectronicStatusBadge`: «Rechazada por SRI» / «Autorizada por SRI») y acciones; se retira
  «Líneas». La fecha sigue siendo `CreatedAt` (la NC no persiste otra).
  Autoridad del cliente (control previo al staging): nombre e identificación salen del snapshot
  histórico de la factura (`sales_invoices.customer_name`/`customer_tax_id`, `CustomerSnapshot`), no
  del maestro; la búsqueda del repositorio usa las mismas columnas. Cabecera «Fecha de creación».
  Validación: `GetSalesReturnListHandlerTests` 1/1 (nuevo); PostgreSQL
  `SalesReturnRepositoryTests.GetPagedAsync*` 7/7 (6 búsquedas nuevas); `SalesReturnControllerTests`
  24/24; Architecture .NET 173/173; vitest `SalesReturnListPage` 5/5 (2 nuevos); `tsc -b` PASS;
  eslint 0; `architecture:check` PASS; guardrail PowerShell PASS; `git diff --check` PASS.
  Revisión visual: PASS.

## ADR-053 — bloqueante: historial de Ventas HTTP 500 corregido, sin commit (2026-12-07)

**Implementado y validado localmente; pendiente del gate del propietario. ADR-053 permanece
abierto.** Sin cambios de datos, invariante, motor fiscal ni importes históricos.

- **Causa raíz (demostrada):** `SalesInvoiceRepository.GetPagedAsync` (listado) y
  `GetForDailyReportAsync` (reporte diario) cargaban `Lines` sin `Lines.Taxes`. Desde
  `69c8a8ef3` (ADR-053 §8) `SalesInvoiceDetail.TaxableBase` se lee de la fila de IVA persistida;
  un borrador (sin `Authorized*`) proyecta `GrandTotal` vía `FiscalDocument()` y, con la colección
  sin cargar, disparaba la invariante. `GetByIdAsync` ya incluía `Taxes` (detalle 010/012 sin fallo).
- **Datos (consulta de solo lectura, `erp_zh_dev`):** 9 facturas, todas sus líneas con fila de IVA;
  las 8 autorizadas (005–012) usan su total congelado; el disparador es `DRAFT-0e53b947`
  (borrador, 2 líneas, totales proyectados). No faltan datos persistidos.
- **Corrección:** `.ThenInclude(l => l.Taxes)` en ambas consultas (mismo patrón que `GetByIdAsync`
  y `SalesReturnRepository`). Frontend: `useSalesPage.fetchList` dejaba el error en silencio y la
  tabla mostraba «Sin facturas registradas»; ahora expone `listError` y `SalesPage` muestra un
  `ZHPageNotice` de error en lugar de la tabla vacía.
- **Validación:** regresión PostgreSQL real `Listado_y_reporte_diario_cargan_impuestos_de_linea_…`
  roja antes del fix con la traza exacta (183/200/148–149/140) y verde después; clase
  `SalesInvoiceDetailTaxDuplicationIntegrationTests` 6/6; vitest `SalesPage.electronicStatus` +
  `SalesPage.tabs` 19/19; `tsc -b` PASS; `architecture:check` 0 nuevas; guardrail PowerShell PASS
  (SalesPage 769 ≤ 773). Revisión visual del propietario: historial PASS (9 facturas).

## ADR-053 — presentación fiscal de resúmenes: corrección focal implementada, sin commit (2026-12-07)

**Implementado y validado localmente; pendiente del gate del propietario. ADR-053 permanece
abierto.** Sin cambios en persistencia, motor de precisión, redondeo, XML, RIDE, Kardex,
Contabilidad, CxC ni CxP; sin recálculo de históricos ni cambios de datos en `erp_zh_dev`.

| Punto | Causa raíz | Solución |
|---|---|---|
| Compras: «Base imponible» 71.09 en lugar de 72.59 | `calcVatBreakdown` sumaba el neto comercial (`lineNet`), mientras el IVA se resuelve sobre base + ICE (ADR-054) | `resolveLineTaxes` se apoya en `resolveLineFiscal`, que además devuelve el operando ya usado para el IVA: base de la fila de IVA del XML (asignada o documental) o base + ICE; el desglose la presenta como «Base imponible IVA». Subtotal comercial, ICE, IVA y total sin cambios |
| Facturación: IRBPNR ausente del resumen y de la confirmación de emisión | `SalesInvoiceSummary` no tenía IRBPNR; el modal tampoco recibía ICE | `irbpnr` del código SRI «5»: cálculo del servidor en edición y `taxSummary` declarado en consulta (sin diferencia de totales). Barra de impuestos y modal muestran ICE/IRBPNR solo si > 0 |
| Devoluciones: IRBPNR ausente del resumen | `SalesReturnDto` no publicaba `SalesReturn.TotalIrbpnr` | **Contrato ampliado (aprobado por el propietario):** campo aditivo `TotalIrbpnr` (= `AuthorizedTotalIrbpnr` congelado o proyección declarada en borrador, igual que ICE/IVA); `SalesReturnSummary` lo muestra si > 0 |

Criterios de aceptación cubiertos por pruebas focales: compra 102 (71.09 / base IVA 72.59 / ICE
1.50 / IVA 10.89 / total 83.48), factura 010 (6.00 / ICE 0.60 / IRBPNR 0.06 / IVA 0.99 / 7.65),
factura 012 (6.41 / 0.24 / 0.80 / 0.20 / 0.02 / 7.19), NC-004 (5.98 / 0.24 / 0.74 / 0.20 / 0.02 /
6.70), documentos sin impuestos especiales (sin filas ICE/IRBPNR; base IVA = neto) y borrador de
devolución. Una expectativa previa de `calcVatBreakdown` (base 450 sin ICE en línea con ICE 2 %)
codificaba el defecto y se corrigió a 459.

Validación: frontend focal 9 archivos 111/111; `tsc -b` PASS; eslint focal 0 errores (aviso
`max-lines` preexistente en SalesPage); `architecture:check` 0 nuevas; guardrail PowerShell PASS
(SalesPage 773 = techo ADR-047); `git diff --check` PASS; backend `AuthorizeSalesReturnHandlerTests`
17/17, `SalesReturnControllerTests` 24/24, Architecture .NET 173/173. Revisión visual: compra 102
y NC-004 PASS; facturas 010/012 corregidas en «ajustes finales de presentación» (012 PASS).

## ADR-053 — validación fiscal complementaria final: FX-2 y NC-FX2 autorizadas (2026-12-07)

**Verificación única en solo lectura (`erp_zh_dev`, `default_transaction_read_only=on`, XML
autorizados almacenados). Sin repetir operaciones, regularizar NC-FX, cambiar código/datos ni
ejecutar pruebas. ADR-053 permanece abierto.**

| Control | Resultado | Evidencia |
|---|---|---|
| FX-2 = 001-001-000000012, FERNANDO ZHININ, CREDITO 2X15, autorizada | PASS | XML idéntico a FX-1: subtotal 6.17, desc. 0.24, IVA 0 % 1.00/0.00, 15 % 5.26/0.79, 5 % 0.11/0.01, ICE 0.20, IRBPNR 0.02 (1 u), total 7.19; persistido bruto 6.41, impuestos 1.00, desc. 0.24 |
| NC-FX2 = DEV-b57d9432b3, NC 001-001-000000004, sustento 012, autorizada | PASS | Persistido = XML: subtotal 5.74, desc. 0.24, IVA 0 % 1.00/0.00, 15 % 4.83/0.73, 5 % 0.11/0.01, ICE 0.20, IRBPNR 0.02, **total 6.70** |
| Líneas NC frente a la factura original | PASS | L1 A 2.19/desc. 0.24/0.33; L2 C 2.00/ICE 0.20/IVA 0.33 (base 2.20)/IRBPNR 0.02; L3 1.00/0 %; L4 0.11/5 % 0.01: completas = saldo exacto; precio heredado |
| N5 NC parcial TROPICAL (B, 1 de 2) | PASS | Base **0.44**, IVA **0.07**, total **0.51** frente a r2(1 × 0.4348) = 0.43 |
| N6 en NC | PASS | Cabecera 15 %: r2(4.83 × 0.15) = 0.72, declarado 0.73 (Σ exactos) |
| CxC 012 remanente | PASS | ReceivableCredit 6.70 (método 2); saldo **0.49** en cuotas **0.25 + 0.24** pendientes; `original_amount` persistido 0.49 (el crédito reduce el importe de la CxC y sus cuotas) |
| Sin efectivo en NC-FX2 | PASS | Último movimiento de caja: reembolso de NC-FX (14:52); ninguno posterior; sin cobros nuevos |
| Existencias A / B / C | PASS | 7.5 / **2.000001** / 7 |
| Kardex = mayor Inventario | PASS | 15.92 + 0.60 + 11.55 = **28.07** |
| Costo de ventas | PASS | **44.52** (FX-2 4.37, restitución 4.07) |
| Caja / Banco | PASS | **16.94** / **0.54** |
| CxC / CxP | PASS | **17.98** (005 3.90, 007 13.59, 012 0.49) / **58.45** |
| Asientos | PASS | 38 Posted, 38 orígenes distintos, 0 descuadrados; FX-2 #33 (7.43) y #34 (4.37); NC-FX2 #35–#37 (1.65/2.12/0.30) y #38 (6.94: Debe devoluciones 5.98, IVA 0.74, ICE 0.20, IRBPNR 0.02 / Haber descuentos 0.24, CxC 6.70) |
| Obligaciones contables | PASS | 0 Pending/Failed |

Mayor final (deudor / acreedor): Caja 16.94, Bancos 0.54, CxC 17.98, Inventario 28.07, IVA crédito
10.89, Descuentos 0.13, Devoluciones 14.82, Costo de ventas 44.52 = **133.89**; CxP 58.45, IVA cobrado
7.87, ICE 0.60, IRBPNR 0.06, Ventas 66.91 = **133.89**.

**Efectos fiscales autorizados frente a efectos internos de NC-FX (rechazada):** el mayor incluye
NC-FX (DEV-1cef7f35e2), Authorized en el ERP sin NC autorizada. Sus efectos internos: Devoluciones
5.98, descuentos −0.24, IVA −0.74, ICE −0.20, IRBPNR −0.02, Caja −6.70, Inventario +4.07 y costo de
ventas −4.07 (Kardex A +1, B +1, C +1). Posición respaldada por comprobantes autorizados (8 facturas
y 3 NC: 001, 002, 004): base neta **57.70** (66.30 − 8.60), IVA **8.61** (9.79 − 1.18), ICE **0.80**
(1.00 − 0.20), IRBPNR **0.08** (0.10 − 0.02). Mayor actual = posición autorizada − efectos de NC-FX:
base 51.96, IVA 7.87, ICE 0.60, IRBPNR 0.06. La diferencia se mantiene hasta la regularización de
SALES-RETURN-CONSUMER-FINAL-NC-01; no se ajusta por datos.

Observación de forma: el XML de NC-FX2 lista los detalles en orden distinto al de la factura (FX-IVA0,
C, A, FX-IVA5, B); importes por línea correctos; no afecta la autorización.

### Cobertura definitiva de criterios fiscales (ambiente de pruebas del SRI)

| Criterio | Evidencia autorizada | Estado |
|---|---|---|
| Línea de 6 decimales, canasta | 005–010 | Acreditado |
| Tres tarifas de IVA | FX-1, FX-2, NC-004 | Acreditado |
| Descuento en factura y NC | 006, FX-1/2, NC-004 | Acreditado |
| ICE ad valorem + IRBPNR en factura y NC | 010, FX-1/2, NC-004 | Acreditado |
| NC parcial y liquidación de línea | NC-001/002 (parcial), NC-004 (L1–L4 completas + parcial) | Acreditado |
| N1 AwayFromZero | 006 L2 0.195 → 0.20 | Acreditado |
| N2 IVA por línea | 005 L2, 009 | Acreditado |
| N3 / N4 NC y precio | NC-001, 002, 004 | Acreditado |
| N5 factura y NC parcial | 006 L1; NC-004 L5 | Acreditado |
| N6 cabecera factura y NC | 006, NC-001, NC-004 | Acreditado |
| §20 (1) total declarado ≠ r2(exacto) | FX-1, FX-2 (7.19 frente a 7.18) | Evidencia aceptada; **decisión tributaria D3 pendiente** |
| Extremo de 80 líneas / líneas idénticas | — | **Pendiente D1** |
| ICE específico | — | **Pendiente D2** (no operable) |

Autorización en ambiente de pruebas: evidencia técnica, no aceptación tributaria definitiva.

### Requisitos pendientes para cerrar ADR-053

> **Resueltos el 2026-12-07 por el cierre técnico condicionado** (entrada superior): RIDE 9/9, presentación
> fiscal publicada en `892da328d`, D1–D5 decididas; el punto 4 pasa a requisito previo a producción V1.

1. Revisión visual de RIDE: 005, 006, 007, 009, 010, NC-001, FX-2 y NC-004 (FX-1 se omite: misma
   estructura que FX-2; NC-FX no tiene RIDE autorizado).
2. Presentación fiscal: IRBPNR ausente en los resúmenes de **Facturación y Devoluciones**, y «Base
   imponible» del resumen tributario de **Compras** (pendiente único en WORK_QUEUE). **Implementado
   y aprobado el 2026-12-07 (revisión visual y gate del propietario 131/131 PASS; entrega final
   acumulada); pendiente solo del commit.**
3. Decisiones D1 (80 líneas), D2 (ICE específico), D3 (§20 (1)), D4 (§7 y §8) y D5 (autorización
   formal de etapas 8–9 y actualización de la cabecera del ADR, que aún indica «sin publicar»).
4. Confirmación normativa de los supuestos de ADR-054 §3 (vinculada a OV-OBS-07/08).

No bloquean ADR-053, sí V1: SALES-RETURN-CONSUMER-FINAL-NC-01 (bloqueante antes de producción,
incluye regularizar NC-FX), SALES-PAYMENT-CONDITION-01 y los demás pendientes de WORK_QUEUE.

## ADR-053 — FX-1 autorizada; NC-FX rechazada por receptor Consumidor Final (2026-12-07)

**Verificación única en solo lectura (`erp_zh_dev`, `default_transaction_read_only=on`, XML
almacenados). Sin reenvío, cambios de código/datos ni pruebas. ADR-053 permanece abierto.**

**FX-1 = factura 001-001-000000011, Consumidor Final, autorizada: evidencia válida y conservada.**
XML autorizado idéntico a la previsión: subtotal 6.17, descuento 0.24, IVA 0 % base 1.00 / 0.00,
IVA 15 % base 5.26 / 0.79, IVA 5 % base 0.11 / 0.01, ICE 0.20, IRBPNR 0.02 (base 1 u), **total 7.19**
frente a r2(total exacto 7.180308) = 7.18. Acredita ante el SRI (ambiente de pruebas): **tres tarifas
de IVA**, **§20 (1) total declarado ≠ redondeo del exacto**, descuento por línea e ICE + IRBPNR.

**NC-FX = devolución DEV-1cef7f35e2, NC 001-001-000000003, total 6.70: rechazada.** Documento
electrónico tipo 04 en estado **Rejected (7)**, sin reintentos: «[69] ERROR EN LA IDENTIFICACION DEL
RECEPTOR: No se puede emitir el documento electronico Nota de Crédito para CONSUMIDOR FINAL». Sin
XML autorizado almacenado.

**Estado interno y efectos reales:** la devolución quedó **Authorized (2)** con todos sus efectos
aplicados al autorizar, antes del resultado del SRI: reembolso Cash 6.70 (egreso `SaleRefund` del
turno); reingresos Kardex A +1 (2.12), B +1 (0.30), C +1 (1.65); asientos Posted #29–#31 (reversión
de costo 1.65/0.30/2.12) y #32 (devolución 6.94 = 6.70 + descuento 0.24). FX-1: asientos #27 (7.43)
y #28 (costo 4.37). Todos Posted y cuadrados; 0 obligaciones Pending/Failed. Saldos reales: Caja
**16.94**, Banco 0.54, CxC 17.49, CxP 58.45, Inventario = Kardex **28.37** (A 7.5, B **3.000001**, C 7),
costo de ventas **44.22**, ventas 60.50, devoluciones 8.84, descuentos 0.13, IVA cobrado 7.81, ICE
0.60 e IRBPNR 0.06 (FX-1 y su devolución se compensan). Contablemente cuadra, pero la devolución,
el reembolso y sus efectos **carecen de NC autorizada** que los respalde fiscalmente.

**Hallazgo normativo (registrado con la referencia aportada por el propietario, resolución
NAC-DGERCGC25-00000014; confirmación del texto normativo pendiente):** el SRI no admite NC con
receptor Consumidor Final (error 69 observado). El ERP **no tiene validación previa**:
`SalesReturnInvoiceEligibility` solo exige factura autorizada; ninguna regla de Devoluciones evalúa
el receptor (las políticas de Consumidor Final existentes son de Facturación).

**Mecanismo oficial para resolver la devolución rechazada: no existe.** `Rejected` es terminal para
la NC (ADR-023); la única salida, `ClaimCorrectedRetransmission` (R12 Fase B), admite solo los
códigos 35/36/47/48/52/58/67 y la misma operación; el 69 no es elegible y cambiar el receptor sería
otro documento. Una devolución solo se cancela en borrador (§15). DEV-1cef7f35e2 permanece Authorized,
sin regularización posible por el flujo actual: requiere decisión del propietario y diseño autorizado
(SALES-RETURN-CONSUMER-FINAL-NC-01, WORK_QUEUE). No se modifica ni reenvía.

**Cliente de contado con identificación válida: no existe en `erp_zh_dev`.** Socios: Consumidor
Final (07), FERNANDO ZHININ (cédula 0350016432, dígito verificador válido, CREDITO 2X15) y el
proveedor OV-P1. SALES-PAYMENT-CONDITION-01 impide facturar a FERNANDO totalmente al contado.

**Decisión del propietario (2026-12-07):** FX-1 se conserva como evidencia fiscal válida. **NC-FX
queda registrada como rechazada fiscalmente, con efectos operativos y contables aplicados, pendiente
de regularización** (SALES-RETURN-CONSUMER-FINAL-NC-01, bloqueante obligatorio antes de producción
V1; sin implementación autorizada). **Aprobada la opción (B):** el propietario registrará FX-2 a
crédito a FERNANDO ZHININ y NC-FX2 aplicada a CxC.

### Procedimiento mínimo para completar NC-FX

FX-1 no se repite como evidencia de tres tarifas y §20 (1); solo falta una NC autorizada sobre una
factura con receptor identificado. Se necesita una factura FX-2 con las mismas cinco líneas de FX-1
(mismo orden, precios, descuento 10 % en A y B cantidad 2): total **7.19**, mismos importes declarados.

- **Opción recomendada (B), sin nuevos datos maestros:** FX-2 a **FERNANDO ZHININ**, condición
  CREDITO 2X15, crédito total 7.19. NC-FX2 con las mismas cantidades de NC-FX (L1–L4 completas,
  L5 1 de 2): total **6.70**, L5 0.44 / 0.07 / 0.51 (N5), y reembolso **«Crédito a Cuenta por Cobrar»
  elegido explícitamente** (no el efectivo propuesto): CxC FX-2 7.19 → **0.49**. Además ejercita
  ReceivableCredit, no ejecutado en la cadena.
- **Opción (A):** el propietario crea un cliente con cédula/RUC válidos y condición Contado; FX-2 al
  contado en efectivo 7.19 y NC-FX2 con reembolso Efectivo 6.70.

Expectativas con (B): costos de FX-2 A 2.12, C 1.65, B 0.60 y restitución 2.12 / 1.65 / 0.30;
existencias finales A 7.5, B **2.000001**, C 7; Inventario **28.07**; Caja sin cambio 16.94; CxC
**17.98**. Si la vista previa oficial difiere, detener y conservar el resultado. RIDE a revisar: FX-1
y NC-FX2 (sustituye a NC-FX en la lista de la sección siguiente).

## ADR-053 — preparación del cierre fiscal (2026-12-07)

**OV-00 a OV-11 aprobados por el propietario respecto de los criterios evaluados; se conservan
resultados y observaciones.** Esta sección contrasta §11, §20 y N1–N6 con las evidencias existentes
y fija el mínimo de documentos restantes. Revisión documental: sin pruebas, operaciones ni cambios
de código/datos. ADR-053 permanece abierto.

### Requisito → evidencia

| Requisito (ADR-053) | Pruebas automatizadas (E1–E5, §19/§20) | XML autorizados OV-05–09 (8) | Falta autorización SRI |
|---|---|---|---|
| Línea de 6 decimales 2.43/0.37/2.80 (§11) | Sí | 008/NC-001 (2.4348) | No |
| Canasta de varias líneas (§11) | Sí, barrido 12.320 | 005–010 | No |
| Tres tarifas de IVA (§11) | Sí | **No** (solo 15 %) | **Sí** |
| Descuento (§11) | Sí | 006 (0.13, N5) | No en factura |
| Extremo de 80 líneas (§11, L5/N6 ≤ 0.06) | Sí, cota L5 | **No** | **Sí** (ver decisión D1) |
| ICE ad valorem + IRBPNR (§11) | Sí | 010 | No en factura |
| ICE específico (§11) | Sí, motor | **No** | **Bloqueado**: base física por producto pendiente; la configuración lo rechaza (D2) |
| NC parcial (§11, N3/N4) | Sí | NC-001, NC-002 | No |
| NC de liquidación (§11) | Sí | **No** | **Sí** |
| NC con descuento / ICE / IRBPNR / varias tarifas (§15–16) | Sí | **No** | **Sí** |
| N1 AwayFromZero | Sí | 006 L2 0.195 → 0.20 | No |
| N2 IVA por línea ≠ r2(base × tarifa) | Sí | 005 L2, 009 | No |
| N5 factura (cantidad × precio − descuento) | Sí | 006 L1 3.5222 → 3.53 | No |
| N5 NC parcial con base asignada ≠ r2(cantidad × precio) (§15) | Sí | **No** (NC-001/002 coinciden) | **Sí** |
| N6 valor ≠ r2(base × tarifa) en cabecera | Sí | 006, NC-001 | No |
| §20 (1) total declarado ≠ r2(total exacto) | Sí, 2.900/12.320 | **No** (los 8 coinciden) | **Sí** + decisión tributaria (D3) |
| Líneas idénticas no consolidadas (OV-12) | Sí | **No** (adaptación OV-07) | Cubierto por D1 si se registra |

Las pruebas acreditan fórmula, persistencia, XML/XSD y RIDE; solo la autorización efectiva del SRI
acredita aceptación. Ambiente de pruebas ≠ aceptación tributaria definitiva.

### Documentos adicionales mínimos: 1 factura + 1 NC (más D1 si el propietario lo decide)

**Configuración previa (propietario, no son documentos fiscales):** crear dos ítems de naturaleza
**Service** (sin bodega, stock, Kardex ni costo; items.md): `FX-IVA0` IVA código **0** (0 %),
precio neto **1.000000**; `FX-IVA5` IVA código **5** (5 %), precio neto **0.105000**. Sin ICE/IRBPNR
ni descuento predefinido. Si un dato no se admite, detener y registrar; no forzar valores.

**FX-1 — factura, Consumidor Final, Contado, efectivo exacto 7.19.** Líneas en este orden:

| L | Ítem | Cantidad × precio neto | Desc. | Declarado esperado (base / desc. / impuestos / total) |
|---|---|---|---|---|
| 1 | A Unidad | 1 × 2.434800 | **10 %** | 2.19 / 0.24 / IVA 0.33 / 2.52 |
| 2 | C Unidad | 1 × 2.000000 | 0 | 2.00 / 0 / ICE 0.20, IVA 0.33, IRBPNR 0.02 / 2.55 |
| 3 | FX-IVA0 | 1 × 1.000000 | 0 | 1.00 / 0 / IVA 0 % 0.00 / 1.00 |
| 4 | FX-IVA5 | 1 × 0.105000 | 0 | 0.11 / 0 / IVA 5 % 0.01 / 0.12 |
| 5 | B Unidad | **2** × 0.434800 | 0 | 0.87 / 0 / IVA 0.13 / 1.00 |

Cabecera esperada: subtotal 6.17 (15 % 5.06; 0 % 1.00; 5 % 0.11), descuento 0.24, ICE 0.20, IVA 15 %
0.79 (base IVA 5.26), IVA 5 % 0.01, IRBPNR 0.02, **total 7.19**; total exacto 7.180308 → r2 7.18:
**caso §20 (1)**. Cubre tres tarifas, descuento, ICE + IRBPNR y total declarado ≠ exacto.

**NC-FX — devolución de FX-1, reembolso Efectivo (Caja) 6.70, elegido de forma explícita.**
Devolver L1, L2, L3 y L4 **completas** (liquidación: saldo exacto) y **1 de 2** unidades de L5:

| L | Devolver | Esperado (base / desc. / impuestos / total) |
|---|---|---|
| 1 | 1 (completa) | 2.19 / 0.24 / IVA 0.33 / 2.52 |
| 2 | 1 (completa) | 2.00 / 0 / ICE 0.20, IVA 0.33, IRBPNR 0.02 / 2.55 |
| 3 | 1 (completa) | 1.00 / 0 / 0.00 / 1.00 |
| 4 | 1 (completa) | 0.11 / 0 / IVA 5 % 0.01 / 0.12 |
| 5 | 1 de 2 | r2(0.87/2) = **0.44** / 0 / r2(0.13/2) = **0.07** / 0.51 |

Total NC **6.70** (subtotal 5.74, descuento 0.24, ICE 0.20, IVA 15 % 0.73, IVA 5 % 0.01, IRBPNR 0.02).
L5 declara 0.44 frente a r2(1 × 0.4348) = 0.43: **N5 de NC parcial**. Cubre NC de liquidación, con
descuento, ICE/IRBPNR y tres tarifas. Costos esperados (obligación): salida A 2.12, C 1.65, B 0.60;
restitución A 2.12, C 1.65, B 0.30; Caja +7.19 − 6.70 = **+0.49**. Si la vista previa oficial difiere,
detener y conservar el resultado; no ajustar importes.

### Decisiones del propietario que bloquean el cierre

- **D1 — extremo de 80 líneas.** Facturación fusiona un producto repetido en la misma línea
  (`findMergeableLineIndex`), por lo que la interfaz no produce 80 líneas idénticas. Opciones:
  (a) aceptar la cota L5 acreditada por pruebas y las desviaciones de 0.01 ya autorizadas,
  documentando el riesgo residual; (b) autorizar un registro por otra vía oficial que conserve
  líneas separadas (sin verificar en esta revisión). Recomendación: (a).
- **D2 — ICE específico.** No operable en venta hasta la base física por producto; decidir excluirlo
  del alcance de cierre de ADR-053 (documentado como no operable) o autorizar su implementación.
- **D3 — §20 (1)** total declarado ≠ r2(total exacto): decisión tributaria tras la evidencia de FX-1.
- **D4 — §7** liquidación con precio derivado y **§8** columnas de foto: aceptar o descartar
  formalmente (no autorizadas).
- **D5 — etapas 8 y 9:** autorizar formalmente la validación fiscal en curso y la documentación final;
  la cabecera del ADR aún dice «integración sin publicar», ya superado por `f18069277`.

### RIDE a revisar (sin duplicados)

005 (pago mixto), 006 (descuento), 007 (CAJA ×12), 009 (fracción), 010 (ICE/IRBPNR: verificar que
IRBPNR aparezca), NC-001 (NC parcial), FX-1 y NC-FX. Se omiten 008 (estructura de 005) y NC-002
(estructura de NC-001).

### Clasificación de pendientes

**Bloquean el cierre de ADR-053:** autorización SRI de FX-1 y NC-FX; D1–D5; revisión de los RIDE
anteriores; IRBPNR fuera del resumen de Facturación (presentación fiscal del alcance §18); «Base
imponible» del resumen tributario de Compras (registrado antes del cierre, vinculado a OV-OBS-07/08).
Limitaciones documentadas que se conservan sin bloquear: retransmisión corregida de históricos
rechazados (bloqueada por el comparador) y NC que liquide descuento histórico de 6 decimales.

**Independientes de ADR-053, pendientes de V1:** SALES-PAYMENT-CONDITION-01 (obligatorio antes
del cierre V1), RECEIVABLES-MULTI-COLLECTION-01, reembolso de devolución por defecto en efectivo,
snapshot de costo de la línea de factura, ICE-CAPITALIZADO-TRAZABILIDAD, OV-OBS-11-CXC (WORK_QUEUE).

## ADR-053 — OV-10 y OV-11 ejecutados; conciliación integral PASS (2026-12-07)

**Operaciones del propietario por la interfaz oficial; verificación única en solo lectura
(`erp_zh_dev`, `default_transaction_read_only=on`, XML autorizados almacenados). Se reutilizan
OV-00–OV-09 aprobados; sin pruebas, operaciones ni cambios de código/datos. ADR-053 permanece
abierto.** Estos resultados sustituyen las expectativas previas de OV-10/OV-11 (cobro 20.01
repartido 5.56/14.45, pago 30.00, CxC 23.05, CxP 53.48, banco −9.99) y las de las secciones
anteriores: el propietario ejecutó cobros separados por factura y un pago de 25.03.

**Cuenta bancaria:** OV-BANCO-PRUEBA (0000000001), activa, cuenta contable 1.1.02.001; sin saldo
inicial (B0 = 0, sin ASI ni depósito).

**OV-10 cobros** (`payments`, dirección cobro, cuenta OV-BANCO-PRUEBA, sin caja):

| Cobro | Factura | Importe | Estado | Aplicación / cuotas | Asiento |
|---|---|---|---|---|---|
| OV-COBRO-001 | 007 | 20.01 | Reversed («pruebas») | Sin cuota específica; conserva su línea histórica | #20 Debe Banco / Haber CxC; reverso #22 vinculado a #20, espejo exacto |
| 000002 | 006 | 5.56 | Vigente | Cuotas 2.78 + 2.78 pagadas | #21 Debe Banco / Haber CxC 5.56 |
| OV-COBRO-003 | 007 | 20.01 | Vigente | Distribución automática: cuota 1 16.80 pagada, cuota 2 3.21 de 16.80 (parcial) | #23 Debe Banco / Haber CxC 20.01 |

Reversión: la CxC 007 volvió a 33.60 antes del nuevo cobro (paid actual 20.01 = solo el vigente;
sin doble aplicación). Cobros vigentes **25.57**. CxC: 005 **3.90** (1.95 + 1.95), 006 **0.00**,
007 **13.59**; total **17.49** = mayor. La cabecera `sales_receivables.status` sigue «pending» en
006 liquidada: por diseño solo distingue vigente/anulada (`SalesReceivable`); el estado de pago
se deriva de saldo y cuotas. No es defecto.

**OV-10 pagos** (compra 102, cuota 1, cuenta OV-BANCO-PRUEBA, transferencia, sin caja):

| Pago | Recibo / referencia | Importe | Estado | Asiento |
|---|---|---|---|---|
| 00000001 | OV-PAGO-001 | 25.03 | Reversed (motivo «pruenas», motivo bancario 1) | #24 Debe CxP / Haber Banco; reverso #25 vinculado a #24, espejo exacto |
| 00000002 | 12312321 / OV-PAGO-002 | 25.03 | Confirmado | #26 Debe CxP / Haber Banco 25.03 |

Aplicación definitiva única: cuota de 102 con `paid_amount` **25.03** (no 50.06); saldo **58.45**.
Sin `supplier_credits` (ningún anticipo); cada pago conserva su asignación medio↔aplicación.
101 anulada: cuota 0.00 pagada, estado anulado.

**OV-11 — matriz de conciliación**

| Control | Esperado | Real | Resultado |
|---|---|---|---|
| Existencias A / B / C | 7.5 / 4.000001 / 7 | 7.5 / 4.000001 / 7 | PASS |
| Kardex (valor corrido) | 28.67 | A 15.92 + B 1.20 + C 11.55 = 28.67 | PASS |
| Mayor Inventario 1.1.04.001 | 28.67 | 28.67 | PASS |
| Costo de ventas neto | 43.92 | 46.34 − 2.42 = 43.92 | PASS |
| Caja: turno = mayor 1.1.01.001 | 16.45 | 16.45 (ingresos 19.75 − reembolsos NC 3.30) | PASS |
| Banco contable 1.1.02.001 | 0.54 | 25.57 − 25.03 = 0.54 | PASS |
| CxC: submayor = mayor | 17.49 | 3.90 + 0.00 + 13.59 = 17.49 | PASS |
| CxP: submayor = mayor | 58.45 | 83.48 − 25.03 = 58.45 | PASS |
| IVA ventas | 8.19 − 0.44 = 7.75 | 7.75 (= Σ IVA declarado de 6 facturas − 2 NC) | PASS |
| ICE / IRBPNR | 0.60 / 0.06 | 0.60 / 0.06 | PASS |
| IVA crédito (compra 102) | 10.89 | 10.89; posición neta deudora 3.14 sin compensación artificial | PASS |
| Asientos | Posted y cuadrados | 26 Posted, 0 con diferencia, 26 orígenes distintos (sin duplicados) | PASS |
| Reversos | Exactos y vinculados | #2→#1 (compra 101), #22→#20, #25→#24; líneas espejo | PASS |
| Obligaciones contables | Sin Pending/Failed | 26 Posted, 0 Pending/Failed | PASS |
| Comprobantes | Autorizados | 6 facturas + 2 NC autorizadas (ambiente de pruebas) | PASS |

Saldos finales del mayor (Debe neto / Haber neto): Caja 16.45, Bancos 0.54, CxC 17.49, Inventario
28.67, IVA crédito 10.89, Descuentos 0.13, Devoluciones 2.86, Costo de ventas 43.92 = **120.95**;
CxP 58.45, IVA cobrado 7.75, ICE 0.60, IRBPNR 0.06, Ventas 54.09 = **120.95**. Ventas netas 51.10;
resultado comercial bruto 51.10 − 43.92 = **7.18**. **Sin diferencias.** Las variaciones respecto
de expectativas previas (inventario 28.67 y no 28.68; Caja 16.45; CxC 17.49; CxP 58.45; banco
+0.54) provienen de las decisiones operativas aprobadas (líneas consolidadas, NC en efectivo,
cobros por factura, pago 25.03), no de descuadres.

**Banco contable frente a movimientos bancarios operativos:** 0.54 es el saldo del mayor 1.1.02.001
derivado de los asientos de cobro/pago. `CompanyBankAccount` no tiene saldo, movimientos ni
conciliación bancaria (TREASURY-BANK-ACCOUNTS-01); el detalle operativo son los cobros (`payments`)
y las líneas de pago (`supplier_payment_methods`) con referencia y fecha de transacción. No existe
extracto conciliado en el ERP: 0.54 no acredita disponibilidad real en el banco.

### OV-12 y criterios N1–N6 — estado de cobertura (reutilizando XML autorizados)

Correspondencia documento persistido ↔ XML autorizado verificada para las 6 facturas (registro
OV-05–08) y las 2 NC (registro OV-09): bases, descuentos, impuestos por línea/cabecera y totales.
Casos cubiertos: pago mixto, descuento, CAJA ×12, líneas consolidadas, fracción 0.999999, C con
ICE porcentual + IRBPNR, NC parciales de A y B. Pendiente de OV-12: **revisión visual del RIDE**
por el propietario (el RIDE se genera del XML autorizado, §17) y el caso de líneas idénticas no
consolidadas (reparto por ordinal), no ejercido por la adaptación de OV-07.

| Criterio | Evidencia en XML autorizados (ambiente de pruebas) | Estado |
|---|---|---|
| N1 redondeo | 006 L2: 1.30 × 15 % = 0.195 declarado 0.20 (AwayFromZero) | Evidencia parcial aceptada |
| N2 IVA por línea | 005 L2 B: base 0.44, IVA 0.06 (r2 sería 0.07); 009: 0.43 → 0.07 (r2 0.06) | Aceptado en pruebas |
| N3 Tabla 21 en NC | 2 NC parciales con sustento 005/006 | Aceptado; sin NC de liquidación total ni con ICE/IRBPNR |
| N4 precio NC = factura | Precio heredado 2.4348 / 0.4348 | Aceptado en pruebas |
| N5 cantidad × precio − descuento | 006 L1: 3.5222 frente a 3.53 declarado | Aceptado en pruebas |
| N6 valor = r2(base × tarifa) | 006 cabecera 4.83 → 0.73 (r2 0.72); NC-1 2.43 → 0.37 (r2 0.36) | Aceptado en pruebas |

Sin cubrir de §11: tres tarifas de IVA, extremo de 80 líneas, ICE específico (sujeto a base
física por producto), NC de liquidación y NC con ICE/IRBPNR o descuento. Autorización en ambiente
de pruebas es evidencia técnica, no aceptación tributaria definitiva; validación oficial (§11,
etapa 8) sigue sin autorización de ejecución en esta tarea.

Pendientes conservados sin implementación: SALES-PAYMENT-CONDITION-01, IRBPNR en resumen de
Facturación, «Base imponible» del resumen tributario de Compras, snapshot de costo de la línea de
factura, reembolso de devolución por defecto en efectivo, ICE-CAPITALIZADO-TRAZABILIDAD,
OV-OBS-11-CXC y RECEIVABLES-MULTI-COLLECTION-01 (WORK_QUEUE). La distribución automática entre
cuotas mediante «Sin cuota específica» funciona (OV-COBRO-003) y no se registra como defecto.

## ADR-053 — OV-09 ejecutado y verificado en solo lectura (2026-12-07)

**Dos NC autorizadas por el SRI (ambiente de pruebas); verificación única en solo lectura
(`erp_zh_dev`, `default_transaction_read_only=on`, más XML autorizados almacenados). Sin
anulaciones, repeticiones, pruebas ni cambios de código/datos. ADR-053 permanece abierto.**

| NC | Devolución / factura origen | Línea | Base / IVA / total | Costo restituido | Reembolso real |
|---|---|---|---|---|---|
| 001-001-000000001 | DEV-9f21649dfd / 005 L1 A | 1 Unidad (base 1) | 2.43 / 0.37 / **2.80** | **2.12** | **Cash 2.80** |
| 001-001-000000002 | DEV-e614050559 / 006 L2 B | 1 Unidad (base 1) | 0.43 / 0.07 / **0.50** | **0.30** | **Cash 0.50** |

**Importes fiscales, costos, existencias e inventario: PASS.** XML autorizado de ambas NC
(documento sustento 005/006, cantidad 1, precio heredado 2.4348/0.4348, sin descuento, IVA 15 %)
coincide con lo persistido. Obligaciones de costo: `ReturnedQuantity` 1 en 005 A y 006 B; cada
asignación `Return` con `CogsAdjustment` −2.12/−0.30; Kardex con entradas `SalesReturn` A +1
(2.12) y B +1 (0.30). Existencias A **7.5**, B **4.000001**, C **7**; Kardex A 15.92 + B 1.20 +
C 11.55 = **28.67** = mayor de Inventario. Costo de ventas neto **43.92**. Cuatro asientos nuevos
Posted y cuadrados, uno por hecho, sin duplicados: costo revertido (Debe Inventario / Haber
Costo de ventas) 2.12 y 0.30; devolución (Debe Devoluciones en ventas 2.43/0.43, IVA cobrado
0.37/0.07 / Haber **Caja general** 2.80/0.50). Total: 19 asientos Posted.

**Desviación respecto de la instrucción (ReceivableCredit): ambas devoluciones se reembolsaron
en efectivo, no solo la segunda.** `sales_return_refund_allocations.method = 1` (Cash) por el
total en las dos; el turno abierto registra dos egresos `SaleRefund` (2.80 y 0.50). Efecto real:
**Caja 19.75 → 16.45** (turno = mayor); **CxC sin cambios, 43.06** (005 3.90, 006 5.56, 007 33.60;
sin aplicaciones de crédito); contabilidad con Haber Caja en lugar de Haber CxC. Es un resultado
válido del flujo oficial, no un descuadre; no se anula ni se repite. Causa operativa:
`AuthorizeSalesReturnModal` propone por defecto «Efectivo (Caja)» por el total, también sobre
facturas con CxC pendiente. Observación de UX sin implementación autorizada (ver WORK_QUEUE).

Saldos reales tras OV-09: Caja **16.45**, CxC **43.06**, CxP **83.48**, Inventario **28.67**;
ventas 54.09, descuentos 0.13, devoluciones 2.86 (ventas netas **51.10**); IVA ventas neto
**7.75**, ICE 0.60, IRBPNR 0.06, IVA crédito 10.89; costo de ventas **43.92**. Mayor: 145.98 de
saldos deudores = 145.98 de acreedores.

### OV-10 — expectativas actualizadas según las aplicaciones efectivas

La decisión anterior (5.06 a 006 y 14.95 a 007) suponía 006 con saldo 5.06 tras la NC a crédito.
Con el reembolso en efectivo, 006 conserva **5.56**: aplicar 5.06 la dejaría en 0.50 y **no**
liquidaría 006, contra la intención declarada. **OV-09 aprobado y nueva distribución autorizada
por el propietario (2026-12-07), sustituye la decisión 5.06/14.95:** cobro **20.01** = **5.56 a
006** (liquidación completa) + **14.45 a 007** (parcial), **sin aplicación a 005**; misma
distribución en el nuevo registro tras la reversión. CxC total 43.06 → **23.05**.

| Paso de OV-10 (misma cuenta bancaria) | CxC 005 / 006 / 007 | CxC total | CxP 102 | Banco vs B0 |
|---|---|---|---|---|
| Inicio (tras OV-09) | 3.90 / 5.56 / 33.60 | 43.06 | 83.48 | B0 |
| 1. Cobro 20.01 (5.56 + 14.45) | 3.90 / 0.00 / 19.15 | 23.05 | 83.48 | B0 + 20.01 |
| 2. Reversión del cobro | 3.90 / 5.56 / 33.60 | 43.06 | 83.48 | B0 |
| 3. Nuevo cobro 20.01, misma distribución | 3.90 / 0.00 / 19.15 | **23.05** | 83.48 | B0 + 20.01 |
| 4. Pago 30.00 a la cuota de 102 | igual | 23.05 | 53.48 | B0 − 9.99 |
| 5. Reversión del pago | igual | 23.05 | 83.48 | B0 + 20.01 |
| 6. Nuevo pago 30.00 | 3.90 / 0.00 / 19.15 | **23.05** | **53.48** | **B0 − 9.99** |

Sin cambios por OV-10: Caja **16.45**, Inventario = mayor **28.67**, costo de ventas **43.92**.

Conciliación neta esperada de la cadena tras OV-10 (compra 102 + OV-05–10, B0 excluido): Debe
Caja 16.45, CxC 23.05, Inventario 28.67, IVA neto 3.14 (10.89 − 7.75), Devoluciones 2.86,
Descuentos 0.13, Costo de ventas 43.92 = **118.22**; Haber Ventas 54.09, CxP 53.48, Banco 9.99,
ICE 0.60, IRBPNR 0.06 = **118.22**. Estos valores sustituyen, para OV-10/OV-11, las expectativas
de las secciones siguientes que suponían NC a crédito (Caja 19.75, CxC 19.75, inventario 28.68).

## ADR-053 — OV-05 a OV-08 ejecutados y verificados en solo lectura (2026-12-07)

**Emisión completada por el propietario; verificación técnica única, sin pruebas automatizadas
ni cambios de código/datos. ADR-053 permanece abierto.** Consulta PostgreSQL sobre `erp_zh_dev`
con `default_transaction_read_only=on`, más lectura de los XML autorizados almacenados.
Adaptaciones operativas aceptadas: productos iguales consolidados en una línea, OV-06 dividida
en 006 (Unidad) y 007 (CAJA ×12), Consumidor Final en las ventas al contado.

| Factura | Caso | Cliente / condición | Líneas (cantidad base) | Base / desc. / impuestos / total | Costo (obligación = Kardex) |
|---|---|---|---|---|---|
| 005 | OV-05 | FERNANDO ZHININ, CREDITO 2X15; efectivo 5.00 + crédito 3.90 | A 3; B 1 | 7.74 / 0.00 / IVA 1.16 / **8.90** | 6.37 + 0.30 = 6.67 |
| 006 | OV-06a | ídem, crédito | A 1.5 desc. 3.3333 %; B 3 | 4.83 / **0.13** / IVA 0.73 / **5.56** | 3.19 + 0.90 = 4.09 |
| 007 | OV-06b | ídem, crédito | A CAJA ×12 cantidad 1 (base **12**) | 29.22 / 0.00 / IVA 4.38 / **33.60** | 25.48 |
| 008 | OV-07 | Consumidor Final, Contado, efectivo | A 2; B 2 | 5.74 / 0.00 / IVA 0.86 / **6.60** | 4.25 + 0.60 = 4.85 |
| 009 | OV-07B | ídem | B FRACCION 3 × 0.333333 (base **0.999999**) | 0.43 / 0.00 / IVA 0.07 / **0.50** | 0.30 |
| 010 | OV-08 | ídem | C 3 | 6.00 / 0.00 / ICE 0.60, IVA 0.99 (base 6.60), IRBPNR 0.06 (base 3 u) / **7.65** | 4.95 |

**Resultado: PASS de las comprobaciones solicitadas.** Total facturado **62.81**. Caja: turno
abierto, apertura 0.00 + cuatro ingresos (5.00, 6.60, 0.50, 7.65) = **19.75**, igual al mayor.
CxC **43.06** (3.90 + 5.56 + 33.60, cuotas abiertas iguales). CxP **83.48** (102 vigente; 101
anulada, estado 3). Existencias A **6.5**, B **3.000001**, C **7**. Factura 009: cantidad base
persistida y salida Kardex **0.999999** exactas. Factura 010: ICE 0.60, IRBPNR 0.06, IVA 0.99,
costo 4.95. Kardex A 13.80 + B 0.90 + C 11.55 = **26.25** = mayor de Inventario, diferencia 0.00.
Costo de ventas 46.34 = Σ obligaciones `ResolvedCost` = Σ salidas Kardex; promedio corrido sin
cambio (A 2.1236, B 0.30, C 1.65). 15 asientos Posted (2 de compras 101/102, reverso de la 101 y
12 de ventas: emisión + costo por factura, uno por hecho, sin duplicados), cada uno Debe = Haber;
mayor total 146.42 = 146.42. Saldos: ventas 54.09, descuentos 0.13, IVA ventas 8.19, ICE 0.60,
IRBPNR 0.06, IVA crédito 10.89. Seis comprobantes 01 autorizados (ambiente de pruebas); los
totales, bases, descuentos e impuestos por línea y cabecera del XML autorizado coinciden con la
proyección declarada persistida (`Authorized*`). El RIDE se genera desde ese XML autorizado
(ADR-053 §17), sin regeneración en esta verificación; su revisión visual corresponde al propietario.

Diferencias respecto de la previsión anterior, explicadas por las adaptaciones y conformes a la
regla vigente (no son defectos): (1) costo de 008 4.85 en lugar de 4.84: la línea A consolidada
redondea 2 × 2.1236 = 4.2472 → 4.25, frente a 2.12 + 2.12; inventario 26.25 en lugar de 26.26.
(2) Descuento de 006 **0.13**: con OV-06 dividida, el descuento declarado es bruto declarado 4.96 −
base declarada 4.83 (ADR-053 §19); en la línea, 1.5 × 2.4348 − 0.13 = 3.5222 frente a 3.53
declarado: caso N5 ya pendiente de validación fiscal oficial, aceptado por el ambiente de pruebas.
(3) Filas de impuesto de 010: `taxable_base` persiste la base comercial 6.00 en IVA e IRBPNR; el
XML declara 6.60 y 3 unidades, compuestas según ADR-053 §15. Semántica documentada, no defecto.

Observaciones registradas (sin implementación autorizada):

- **SALES-PAYMENT-CONDITION-01** (pendiente obligatorio antes del cierre V1): un cliente con
  condición Crédito no puede facturarse totalmente al contado; se recurrió a Consumidor Final.
  Revisar la restricción. Registrada en [WORK_QUEUE](docs/agent/WORK_QUEUE.md).
- **IRBPNR fuera del resumen de Facturación** (pendiente de presentación): 010 persiste
  `authorized_total_tax` 1.59 (ICE + IVA) y total 7.65, que incluye IRBPNR 0.06 no visible en el
  resumen. Vinculada con el pendiente de «Base imponible» del resumen tributario.
- **Costo en el snapshot de la línea de factura**: `sales_invoice_details.total_cost_at_sale`
  difiere en centésimas de la obligación de costo y del Kardex (005 A 6.3708 frente a 6.37;
  006 A 3.185454 / 3.19; 007 25.48098 / 25.48; 008 A 4.247058 / 4.25; suma 46.334292 frente a
  46.34). 006–008 usan 2.123636… = valor/cantidad en lugar del promedio corrido 2.1236. La
  contabilidad, el Kardex y las devoluciones usan la obligación; revisar qué consumidores
  (márgenes/reportes) leen el snapshot. Registrada en WORK_QUEUE.
- Borrador `DRAFT-0e53b947` (FERNANDO ZHININ, efectivo 6.60) sin número, Kardex ni asiento;
  no forma parte de la cadena. Decisión del propietario: descartarlo por el flujo oficial o conservarlo.

### OV-09 — valores exactos de las dos devoluciones

Regla oficial: saldo pendiente = importes **declarados** de la línea original
(`SalesInvoice.DeclaredBalance`) y componente = r2(saldo × cantidad devuelta / cantidad pendiente),
AwayFromZero (ADR-053 §15). Costo = `SaleCostObligation.Return`: costo resuelto × proporción,
redondeado a 2 decimales. Sin devoluciones previas sobre estas líneas (`ReturnedQuantity` 0).

| NC | Origen | Devolver | Base | IVA | Total | Costo | Aplicación |
|---|---|---|---|---|---|---|---|
| NC-1 | 005 L1 A (3 u; declarado 7.30 / 1.10 / 8.40) | **1 Unidad** | 7.30 × 1/3 = **2.43** | 1.10 × 1/3 = **0.37** | **2.80** | 6.37 × 1/3 = **2.12** | ReceivableCredit sobre 005: 3.90 → **1.10** |
| NC-2 | 006 L2 B (3 u; declarado 1.30 / 0.20 / 1.50) | **1 Unidad** | **0.43** | **0.07** | **0.50** | 0.90 × 1/3 = **0.30** | ReceivableCredit sobre 006: 5.56 → **5.06** |

Sin descuento ni ICE/IRBPNR en ambas líneas. No devolver desde 009 (fracción) ni desde 007.
Asientos esperados de las dos NC: Debe devoluciones de ventas 2.86 e IVA 0.44 / Haber CxC 3.30;
costo: Debe Inventario 2.42 / Haber costo de ventas 2.42.

Saldos esperados tras OV-09: existencias A **7.5**, B **4.000001**, C **7**; Inventario = mayor
**28.67** (A 15.92, B 1.20, C 11.55); costo de ventas neto **43.92**; Caja **19.75**; CxC **39.76**
(005 1.10, 006 5.06, 007 33.60); CxP **83.48**. Ventas netas: base 53.96 − 2.86 = **51.10**,
IVA 8.19 − 0.44 = **7.75**. Estos valores sustituyen, para OV-09 a OV-11, las referencias de la
sección de continuación siguiente basadas en líneas no consolidadas (inventario 28.68, costo
43.91, NC sobre «L2 A de OV-05»). La previsión de OV-10 conserva el cobro 20.01 y el pago 30.00,
pero «aplicar íntegro a OV-06» ya no tiene un único documento. **Decisión del propietario
(2026-12-07):** el cobro 20.01 (y su nuevo registro tras la reversión) se aplica **5.06 a 006**
(liquidación completa) y **14.95 a 007** (liquidación parcial), **sin aplicación a 005**. CxC
esperada tras OV-10: 005 **1.10**, 006 **0.00**, 007 **18.65**; total **19.75**.

## ADR-053 — OV-04 aprobado y observaciones validadas operativamente (2026-12-07)

**Gate del propietario: PASS. ADR-053 permanece abierto.** Versión evaluada:
`f180692771ff36b91fc9f4dc0605510a4ea4cdd2`, publicada y verificada en GitHub según
confirmación del propietario. Se reutilizan la validación visual y la verificación PostgreSQL
de solo lectura ya ejecutadas; este registro no implica nuevas operaciones ni pruebas.

Compra `001-001-000000102` Confirmed por **83.48**. Existencias A **25**, B **10**, C **10**;
Kardex A **53.09**, B **3.00**, C **16.50**. Valoración y mayor de Inventario **72.59**,
diferencia **0.00**; IVA crédito tributario **10.89**, CxP pendiente **83.48**, Caja **0.00**.
Base fiscal IVA persistida de C **16.50**, acumulada **72.59**. Un único asiento de la compra
Posted, Debe = Haber = **83.48**, diferencia **0.00**, sin duplicados. Se conserva la evidencia
aprobada de la anulación de la compra 101 y su reversión exacta; no se repite su comprobación.

**OV-OBS-07, OV-OBS-08, OV-OBS-09, OV-OBS-10 y OV-OBS-11: validados operativamente** por el
propietario. Incluye la conciliación fiscal/inventario de la compra 102 y la revalidación de la
101 anulada: CxP cero en cabecera, cuotas y API, importe histórico **83.48** conservado;
producto C con costo de compra **1.50**, costo inventariable histórico **1.50**, PVP actual
**2.00** y margen **25%**. Las validaciones focales técnicas y del DTO permanecen referenciadas
en los registros siguientes; no se vuelven a ejecutar. El promedio conservado con stock cero
corresponde al diseño vigente de [Inventario](docs/architecture/inventory.md#4-valoración-promedio-ponderado).

**Pendiente antes del cierre de ADR-053**, vinculado con OV-OBS-07/08: inconsistencia de
presentación de «Base imponible» en el resumen tributario. Muestra **71.09**, base comercial
sin ICE, mientras las filas fiscales persistidas de IVA conservan **72.59** y su IVA **10.89**.
`PurchaseSummaryPanel`/`calcVatBreakdown` presentan el neto comercial; el resumen persistido
también separa esa base del ICE. No confundirlo con la base fiscal de las filas de impuestos
ni sustituirla sin revisar la semántica del resumen (su total agrega ICE por separado).
No afecta los datos fiscales comprobados ni revoca el PASS de OV-04; requiere resolver la
presentación antes del cierre, sin implementación autorizada por este registro.

### ADR-053 — cobertura y continuación de OV-05 a OV-12 (2026-12-07)

El propietario proporcionó la secuencia operativa de referencia; se registra aquí su continuación,
sin otro plan ni cambio de criterios. **Revisión documental, no ejecución ni autorización de operaciones.**
Compras/OV-04 no se reabren. No se dispone de evidencia de ejecución de estas ventas y sus movimientos
en la empresa de OV-04: las pruebas desechables acreditan reglas, no sustituyen esa cadena acumulada.

Evidencias de ejecución reutilizadas (resultados registrados en las entradas fechadas de este STATUS):

| Ref. | Ejecución acreditada y versión evaluada | Alcance y vigencia |
|---|---|---|
| E1 | 2026-12-04, precisión exacta §20: Domain 396/396, Application 586/586, PostgreSQL 115/115 + 28/28; trabajo integrado en `590b9b6bf` | Proyección monetaria desde exactos persistidos, ida/vuelta y consumidores. No prueba los documentos concretos OV-05–12; conserva el pendiente 2.900/12.320 sobre total declarado frente a redondeo del exacto. |
| E2 | 2026-12-04/05, §21: Domain 262/262, Application 598/598, PostgreSQL 234/234, API 100/100, frontend 158/158; pricing/repricing 22/22, POS/repricing/Compras 60/60 y carga de presentaciones PostgreSQL 1/1; integrado en `cb9cb7a56` | Conversión exacta, presentación y transporte. La prueba PostgreSQL inicialmente pendiente sí terminó PASS el 05/12. El correctivo de identidades/presentaciones `eab94e3e0` es posterior: no atribuirle esas ejecuciones; OV-02 aprobado aporta la configuración operativa, no una venta en caja. |
| E3 | 2026-12-01, §15–17: XML `SalesFiscalXmlDeclarationTests` 14/14; RIDE Application 87/87 e Infrastructure 101/101; asientos PostgreSQL 12/12; ejecución conjunta Infrastructure 346/346 y API 424/424 | Prueba efectiva de XML/RIDE, NC y asientos, no mera presencia de tests. Versión de trabajo anterior a §20/21, sin SHA individual de ejecución registrado: no certifica por sí sola la proyección final actual. Se complementa con E1/E2 y la ejecución §19 del 04/12 (Application 1250/1250, API 74/74, PostgreSQL 126/126); falta correspondencia de los documentos operativos actuales. |
| E4 | 2026-12-06, H1 §22: Domain 143/143, Application 102/102, PostgreSQL 10/10, frontend 56/56; gate del propietario 31/31; integrado en `0d40086f5` | Incluye cobro/pago 20.0100 con aplicaciones 10.0000 + 10.0100, relectura, reversas, saldos y asientos. Autorizar devoluciones y validar asientos cambió después de E1/E3: usar esta evidencia adicional, no asumir validez de aquellas sin ella. No acredita el pago operativo de 30.00 ni sus documentos enlazados. |
| E5 | 2026-12-06, ADR-054: Domain Compras 149/149, Application 890/890 y PostgreSQL nuevo 8/8; `0300f1617`. Corrección CxP/históricos: Domain 40/40, Application 70/70 + 18/18, PostgreSQL 3/3, frontend 121/121, visual 9/9; DTO Application 13/13 y frontend 10/10; `f18069277` | No repetir. Costo inicial de C actualizado a 1.65; saldos activos y bloqueos CxP cubiertos. No equivale a vender/devolver C en la cadena actual. OV-04 operativo en `f18069277` acredita la partida inicial 72.59. |

Los SHA identifican la integración del trabajo, no una nueva ejecución de todas las suites sobre
ese SHA. E1–E4 siguen siendo evidencia de sus invariantes; la revisión del diff posterior a
`cb9cb7a56` muestra cambios financieros H1, presentaciones y Compras/CxP, no una sustitución del
motor fiscal de ventas. E4/E5 cubren los cambios focales posteriores; ninguna combinación de esos
conteos demuestra que se haya ejecutado íntegramente esta secuencia en `f18069277`.

| Caso de la secuencia vigente | Requisito de precisión y evidencia suficiente de reglas | Validación operativa adicional y dependencias |
|---|---|---|
| OV-05 | A 2 + A 1 + B 1; exactos sin redondeo prematuro, declaración conjunta 8.90, efectivo 5.00 + CxC 3.90 exactos, costo de referencia 6.67. E1/E2 y asientos mixtos E3, liquidación H1 E4. | Sí: conservar identidades de ambas líneas A, venta mixta y costo real congelado. Necesaria como origen de NC OV-09 y obligación de OV-10/11; no hay evidencia equivalente de esos documentos. |
| OV-06 | A 1.5 con 3.3333%, B 3 y A caja ×12; precio oficial por presentación, descuento exacto, cantidad base 12 para caja, crédito 39.16 y costo de referencia 29.57. E1/E2. | Sí: verifica captura/resolución actual de presentación y crédito; origina la segunda NC y CxC de OV-10/11. La prueba de carga de presentaciones no acredita emitir esta factura. |
| OV-07 | A,A,B,B, una unidad por línea; mantener cuatro líneas y reparto determinista, total 6.60; costo de referencia 4.84 sujeto al Kardex por movimiento. E1/E2. | Sí: el reparto fiscal y los costos por línea no se sustituyen por agrupar productos. Aporta salidas y efectivo a OV-11; verificar ausencia de duplicados por identidad. |
| OV-07B | B 3 × FRACCION 1/3, factor 0.333333: base 0.999999 exacta, precio sugerido 0.144933; base fiscal exacta 0.434799, IVA 0.06521985; declaración 0.43 + 0.07 = 0.50, costo de referencia 0.30. E1/E2 y ajuste operativo aprobado del 06/12. | Sí: integración de presentación, precio y Kardex actual; no redondear unidades a 1. No fusionar con OV-07: cambiaría el documento/reparto. Necesario para el residuo de B en OV-11. |
| OV-08 | C 1 + C 2: base 6.00, ICE 0.60, IVA 0.99, IRBPNR 0.06, total 7.65; costo actualizado 4.95. E1/E3 y partida capitalizada E5. | Sí: venta con impuestos especiales y consumo del costo 1.65 efectivamente recibido; evidencia anterior a ADR-054 no acredita el costo actualizado. Aporta efectivo, impuestos y salida de C a OV-11/12. |
| OV-09 | NC de A 1 de OV-05 y B 1 de OV-06: asignación oficial del saldo declarado, sin exceder original, unidades base exactas y reversión del costo histórico de la salida. E1/E2/E3, autorización monetaria E4. | Sí, dos devoluciones enlazadas: devolver completa la segunda línea A (cantidad original 1) de OV-05 y una unidad de la línea B de OV-06. Aplicar cada total por ReceivableCredit a su factura origen, sin efectivo. Costos 2.12 y 0.30; precede al cobro. |
| OV-10 | Cobro 20.01, reversión y nuevo registro; pago 30.00, reversión y nuevo registro: importes de dos decimales, aplicaciones exactas, preservación histórica y espejo contable. E4/E5 acreditan invariantes. | Sí, tres acciones por flujo, sin duplicar efecto neto. Medio bancario común autorizado el 07/12: cobro aplicado solo a OV-06; pago aplicado solo a la cuota de compra 102. Precondición actualmente incumplida: no existe cuenta bancaria en erp_zh_dev; no ejecutar ni crear/fondear una por este registro. |
| OV-11 | Conciliar cantidades/importes de Kardex y valoración con mayor, COGS, Caja, CxC/CxP, cuotas y aplicaciones, impuestos y asientos Posted cuadrados, sin duplicados. E3/E4/E5 cubren reglas; OV-04 acredita solo partida inicial. | Sí, una conciliación integral de solo lectura tras completar o identificar evidencia equivalente de todos los documentos anteriores. No reemplazable por sumas de suites de bases desechables diferentes. Expectativas acumuladas observadas abajo, no aprobadas como resultado. |
| OV-12 | Documento exacto → proyección declarada → XML → parser/RIDE, con igualdad de líneas, bases, descuentos, IVA/ICE/IRBPNR y totales de facturas y NC. E1/E3 aportan cobertura ejecutada. | Sí, revisar XML/RIDE disponibles de la misma cadena; al menos mixto, descuento/caja, repetidas, fracción, C y ambas NC. Puede revisarse cada documento al crearlo, sin otra venta. XML existente y RIDE deben conservar la fuente oficial; no regenerar autorizados. Ausencia de artefacto deja ese alcance pendiente, no PASS por XSD. Autorización efectiva SRI es validación distinta y requiere su alcance/autorización propios. |

Fundamentos vigentes: [ADR-053 §15–22](docs/decisions/ADR-053-sales-fiscal-calculation-engine.md#15-devoluciones-corrección-estructural-y-regla-única-de-asignación-2026-12-01),
`SriTaxCalculator.CalculateDocument`/`DeclareDocument`/`AllocatePending`, `BaseUnitQuantity`,
`StockRepository.AppendMovementAsync` (valoración monetaria por movimiento y promedio corrido),
`InventoryCostLedger.GetCurrentInvoiceCostAsync` y `SalesReturnRefundHandler` (Cash/ReceivableCredit).
No se introduce una fórmula alternativa ni se ejecuta el motor durante esta revisión.

**Referencias numéricas resueltas e instrucciones de registro (2026-12-07):**

Cobertura aceptada por el propietario; no se repite investigación ni suites. Los valores siguientes
son expectativas derivadas de las autoridades vigentes, no evidencia de nuevas ventas ejecutadas
ni de una llamada de cálculo al servidor. Se contrastaron las operaciones aritméticas decimales;
no se compiló ni agregó código o pruebas. Partida inicial: compra 102/OV-04 aprobada, política y
precios de OV-01/02 conservados, misma empresa/bodega, sin operaciones intercaladas ni costos
pendientes. Si la vista previa oficial difiere, detener el registro y conservar el resultado;
no sobrescribir importes calculados para forzar estas expectativas.

**Precondición bancaria — NO CUMPLIDA.** El propietario autorizó la misma cuenta bancaria
existente y activa para cobro y pago, conservando ambos ciclos. Consulta PostgreSQL del 07/12
sobre `erp_zh_dev`, `default_transaction_read_only=on`, transacción REPEATABLE READ READ ONLY:
`company_bank_accounts` devuelve **0 filas** (sin filtrar empresa). No hay cuenta seleccionable
ni saldo verificable. `CompanyBankAccount` no persiste un saldo disponible: el mayor Posted de
su cuenta permite comprobar saldo contable, distinto de disponibilidad bancaria real.
Para OV-10 se requiere una cuenta bancaria activa de la empresa de OV-04 con cuenta contable
activa/imputable de la misma empresa. Revisión de código del 07/12, sin ejecución: el pago a
proveedor solo valida saldo en líneas de efectivo (`SupplierPaymentRegistrar`, saldo del turno);
para una cuenta bancaria valida existencia, empresa y estado activo, no saldo, y el medio no
físico exige cuenta bancaria, fecha de transacción y referencia si el medio la requiere
(`PaymentMethodDestinationPolicy`). Por ello **B0 ≥ 9.99 no es precondición del sistema** y se
sustituye la exigencia anterior: es un hecho bancario real, no verificable en el ERP
(`CompanyBankAccount` no tiene saldo, movimientos ni conciliación). La inexistencia de cuenta
no se presenta como saldo cero aprobado.

**Procedimiento oficial de configuración (lo ejecuta el propietario; no autorizado a agentes):**

1. Contabilidad → Plan de cuentas: confirmar en la empresa de OV-04 una cuenta activa e
   imputable bajo 1.1.02 «Bancos» (sembradas 1.1.02.001 «Bancos cuenta corriente» y
   1.1.02.002 «Bancos cuenta ahorros»); no crear otra si existe.
2. Configuración → Catálogos → Bancos (`/settings/catalogs/banks`): confirmar el banco activo
   en el catálogo maestro (seed Ecuador); no escribir el banco como texto libre.
3. Caja y Bancos → Bancos → Cuentas bancarias (`/treasury/banks/accounts`), permiso
   `treasury.banks.accounts.create`: Nueva cuenta con banco del catálogo, tipo (Corriente/Ahorros/
   Otra), número (≤ 50), alias (≤ 200) y la cuenta contable del paso 1; queda activa. Única por
   empresa + banco + tipo + número.
4. Confirmar medio de pago bancario activo (p. ej. Transferencia, no físico) y las reglas
   contables Enabled de `Finance/CollectionApplied` y `Payables/SupplierPaymentConfirmed`
   con destino bancario sustituible; no editar reglas para esta prueba.

**Saldo inicial: no es necesario para OV-10.** Con B0 = 0 el mayor de la cuenta bancaria
termina con saldo acreedor **9.99**, que es exactamente la variación conciliada abajo. Si el
propietario decide reflejar un saldo bancario real previo, el único canal oficial es el
**ASI de apertura** de Carga inicial ([Contabilidad](docs/architecture/accounting.md#importes-de-pagos-costos-y-apertura)):
Debe banco / Haber cuenta puente de apertura (3.1.04.001, reclasificable en el mismo ASI), con
fecha de apertura sujeta, carga no cerrada y todos los períodos desde la apertura abiertos; si la
carga está cerrada no se publica. No usar asiento manual (ACCOUNTING-08) contra ingreso, Capital
o Resultados, ni depósito Caja → Banco (`bank-deposits`): cambiaría Caja 19.75 y no es saldo inicial.
En cualquier caso B0 queda fuera de la conciliación de la secuencia, que mide solo variación −9.99.

El cobro oficial de CxC no crea `CashMovement` ni mueve el turno, aunque se seleccione una caja
como destino contable ([CxC](docs/architecture/receivables.md#reversa-de-un-cobro)); el pago efectivo
sí exige turno y saldo (`SupplierPaymentRegistrar`). Por ello se descarta la referencia condicional
anterior de Caja 9.76 como instrucción ejecutable: el turno solo recibe 19.75 de las ventas y no
puede pagar 30.00. Ambos flujos bancarios evitan confundir saldo del turno y mayor de Caja.

**Captura exacta de ventas:** mismo cliente con crédito habilitado en OV-05/06, misma bodega
de compra 102; sin descuento global, retenciones, anticipos ni otros medios. Mantener este orden
de líneas; el ordinal interviene en el reparto. A/B con IVA 15%, sin impuestos especiales;
C con ICE 3054 al 10%, IVA 15% e IRBPNR 5001 específico 0.02. Los precios son netos sin impuestos,
resueltos por el servidor, no PVP finales digitados como precios netos.

| Registro, en orden | Líneas a capturar (cantidad × precio neto de presentación; descuento) | Liquidación exacta | Costo por línea y total |
|---|---|---|---|
| OV-05 | L1 A Unidad 2 × 2.434800; L2 A Unidad 1 × 2.434800; L3 B Unidad 1 × 0.434800; descuentos 0 | Total 8.90: efectivo exacto 5.00, crédito 3.90, sin vuelto | 4.25 + 2.12 + 0.30 = **6.67** |
| OV-06 | L1 A Unidad 1.5 × 2.434800, descuento **3.3333%**; L2 B Unidad 3 × 0.434800, 0%; L3 A CAJA ×12, cantidad **1**, precio neto oficial **29.217600**, 0% | Total **39.16**, crédito completo; la caja consume **12** unidades base, no 1 ni 144 | 3.19 + 0.90 + 25.48 = **29.57** |
| OV-07 | L1 A Unidad 1; L2 A Unidad 1; L3 B Unidad 1; L4 B Unidad 1; precios A 2.434800 y B 0.434800, descuentos 0; no agrupar | Total **6.60**, efectivo exacto, sin vuelto | 2.12 + 2.12 + 0.30 + 0.30 = **4.84** |
| OV-07B | L1 B FRACCION 1/3, cantidad **3**, factor **0.333333**, precio oficial **0.144933**, descuento 0; cantidad base **0.999999** | Total **0.50**, efectivo exacto | **0.30** |
| OV-08 | L1 C Unidad 1 × 2.000000; L2 C Unidad 2 × 2.000000; descuento 0; conservar ambas líneas | Total **7.65**, efectivo exacto | 1.65 + 3.30 = **4.95** (costo capitalizado de ADR-054) |

**Resultados fiscales declarados por línea** (`base comercial / IVA / total`; el descuento de
OV-06 L1 es 0.12 declarado). Las líneas exactas permanecen exactas; estos importes monetarios
proceden de `DeclareDocument`, no de redondear cada base e IVA de forma independiente:

| Documento | Desglose declarado en orden de línea | Totales fiscales |
|---|---|---|
| OV-05 | L1 4.87 / 0.73 / 5.60; L2 2.43 / 0.37 / 2.80; L3 0.44 / 0.06 / 0.50 | Base 7.74; IVA 1.16; total 8.90 |
| OV-06 | L1 3.53 / 0.53 / 4.06; L2 1.30 / 0.20 / 1.50; L3 29.22 / 4.38 / 33.60 | Bruto declarado 34.17; descuento 0.12; base 34.05; IVA 5.11; total 39.16 |
| OV-07 | L1 2.43 / 0.37 / 2.80; L2 2.43 / 0.37 / 2.80; L3 0.44 / 0.06 / 0.50; L4 0.44 / 0.06 / 0.50 | Base 5.74; IVA 0.86; total 6.60 |
| OV-07B | L1 0.43 / 0.07 / 0.50 | Base exacta 0.434799, IVA exacto 0.06521985; base declarada 0.43 e IVA 0.07 |
| OV-08 | L1: base 2.00, ICE 0.20, base IVA 2.20, IVA 0.33, IRBPNR 0.02, total 2.55; L2: base 4.00, ICE 0.40, base IVA 4.40, IVA 0.66, IRBPNR 0.04, total 5.10 | Base comercial 6.00; ICE 0.60; base IVA 6.60; IVA 0.99; IRBPNR 0.06 (base específica 3 unidades); total 7.65 |

Conservar, por ejemplo, B declarado 0.44/0.06 tras el reparto conjunto: no corregirlo a 0.43/0.07
con otra fórmula. La compatibilidad fiscal N5/N6 sigue siendo un pendiente independiente del ADR;
esta previsión no afirma autorización SRI ni cambia la regla oficial.

**OV-09, dos devoluciones por el flujo oficial:**

1. Desde OV-05 seleccionar **L2 A, cuya cantidad original es 1**, y devolverla completa: base
   2.43, IVA 0.37, total **2.80**, costo histórico **2.12**, entrada A +1. Asignar el total 2.80
   a **ReceivableCredit** de la factura OV-05, sin efectivo. CxC OV-05: 3.90 → **1.10**.
   No seleccionar media L1 A: su costo original 4.25 repartido por mitad devolvería **2.13**
   (`AwayFromZero`), y cambiaría un centavo la conciliación. Se fija L2 para evitar ambigüedad.
2. Desde OV-06 seleccionar **L2 B, cantidad original 3**, devolver **1 Unidad**: asignación
   del saldo declarado, base 0.43, IVA 0.07, total **0.50**, costo histórico **0.30**, entrada B +1.
   Asignar 0.50 a **ReceivableCredit** de OV-06, sin efectivo. CxC OV-06: 39.16 → **38.66**.
   No devolver la presentación fraccionaria de OV-07B ni recalcular desde el precio actual.

No se fabrica un cobro para esas NC: cada aplicación corresponde a su obligación original.
CxC total tras NC **39.76**; Caja permanece **19.75**. En las dos NC: Debe devolución de ventas
2.86 e IVA 0.44 / Haber CxC 3.30; costo: Debe Inventario 2.42 / Haber costo de ventas 2.42.

**OV-10, instrucciones condicionadas a la precondición bancaria anterior:** misma cuenta bancaria
en las seis acciones, medio bancario oficial habilitado, referencia propia de cada registro y
motivo de reversión; fechas dentro del período abierto. No seleccionar Caja como destino/origen.

| Orden | Acción oficial y aplicación | CxC total (OV-05 / OV-06) | CxP compra 102 | Banco respecto de B0 |
|---|---|---|---|---|
| 1 | CxC → registrar cobro **20.01**, cliente de OV-06, aplicado íntegro a OV-06 (FIFO si no se elige cuota; no aplicar a OV-05) | **19.75** (1.10 / 18.65) | 83.48 | B0 + 20.01 |
| 2 | Consultar/anular ese cobro completo, motivo «OV-10: validación de reversión documental» | **39.76** (1.10 / 38.66) | 83.48 | B0 |
| 3 | Nuevo cobro **20.01**, nueva intención/identificador, misma aplicación y cuenta; no reenviar la intención original | **19.75** (1.10 / 18.65) | 83.48 | B0 + 20.01 |
| 4 | CxP → pago proveedor **30.00**, una línea bancaria, aplicado íntegro a la cuota de **83.48 de compra 102**, sin anticipo ni crédito remanente | 19.75 | **53.48** | B0 − 9.99 |
| 5 | Revertir ese pago completo por el flujo oficial, sin otra aplicación posterior | 19.75 | **83.48** | B0 + 20.01 |
| 6 | Nuevo pago **30.00**, nueva intención, misma cuenta y cuota de 102 | 19.75 | **53.48** | B0 − 9.99 |

Los registros originales Reversed conservan sus aplicaciones e importes; reversos contables son
espejos y los nuevos registros dejan un único efecto neto. Cobro: Debe Banco 20.01 / Haber CxC
20.01; pago: Debe CxP 30.00 / Haber Banco 30.00. Caja no cambia en ninguna de estas seis acciones.

**OV-11, saldos acumulados esperados, sin operaciones intercaladas:**

| Después de | Cantidades A / B / C | Inventario = mayor | Caja | CxC | CxP |
|---|---|---|---|---|---|
| Compra 102 (aprobado) | 25 / 10 / 10 | 72.59 | 0.00 | 0.00 | 83.48 |
| OV-05 | 22 / 9 / 10 | 65.92 | 5.00 | 3.90 | 83.48 |
| OV-06 | 8.5 / 6 / 10 | 36.35 | 5.00 | 43.06 | 83.48 |
| OV-07 | 6.5 / 4 / 10 | 31.51 | 11.60 | 43.06 | 83.48 |
| OV-07B | 6.5 / 3.000001 / 10 | 31.21 | 12.10 | 43.06 | 83.48 |
| OV-08 | 6.5 / 3.000001 / 7 | 26.26 | 19.75 | 43.06 | 83.48 |
| OV-09 A | 7.5 / 3.000001 / 7 | 28.38 | 19.75 | 40.26 | 83.48 |
| OV-09 B | **7.5 / 4.000001 / 7** | **28.68** | **19.75** | 39.76 | 83.48 |
| OV-10 completo, si se habilita la precondición | **7.5 / 4.000001 / 7** | **28.68** | **19.75** | **19.75** | **53.48** |

Valor final por producto: A **15.93**, B **1.20**, C **11.55**, total **28.68**. Costos de salida
6.67 + 29.57 + 4.84 + 0.30 + 4.95 = **46.33**; devoluciones **2.42**; costo de ventas neto
**43.91**. Kardex y contabilidad: 72.59 − 46.33 + 2.42 = 28.68, diferencia **0.00**. La salida
al promedio no cambia ese promedio por redividir el valor monetario redondeado; el costo de NC
se obtiene de su obligación original (`StockRepository`/`SaleCostObligation.Return`), no del
promedio vigente después de otras ventas. No reconstruir valoración final como cantidad ×
promedio de presentación: el importe canónico es la suma de movimientos.

Ventas declaradas brutas **62.81**, NC **3.30**, neto **59.51**: base comercial neta **51.10**,
IVA ventas neto **7.75**, ICE **0.60**, IRBPNR **0.06**. Base IVA neta **51.70** (incluye ICE);
IVA de compras **10.89**, posición IVA neta deudora **3.14**, sin asiento artificial de compensación.
Ventas antes de NC: base 53.96, IVA 8.19; descuento declarado 0.12 conservado; base devuelta 2.86,
IVA devuelto 0.44. Resultado comercial antes de otros gastos: 51.10 − 43.91 = **7.19**.
Banco: variación neta **−9.99**, saldo final **B0 − 9.99**, no un saldo absoluto inventado.
Conciliación contable neta de la compra 102 y esta secuencia (excluye el saldo bancario inicial
y otros hechos ajenos; rubros agregados, no cuentas nuevas):

| Rubro | Debe neto | Haber neto |
|---|---|---|
| Inventario | 28.68 | — |
| Caja | 19.75 | — |
| CxC | 19.75 | — |
| IVA, posición neta sin compensación nueva | 3.14 | — |
| Costo de ventas neto | 43.91 | — |
| Banco, solo variación de OV-10 | — | 9.99 |
| CxP | — | 53.48 |
| ICE ventas | — | 0.60 |
| IRBPNR ventas | — | 0.06 |
| Ventas netas de descuento y devoluciones (agregado de sus cuentas) | — | 51.10 |
| **Total de efectos netos** | **115.23** | **115.23** |

Cada asiento debe quedar Posted y cuadrado, sin obligaciones fallidas ni duplicados; los reversos
compensan sus originales y no se excluyen al sumar el mayor. Conciliar CxC 1.10 + 18.65 = 19.75
y CxP de 102 83.48 − 30.00 = 53.48; la 101 anulada permanece cero.

Se sustituyen las referencias incorrectas A 9.5, B 5.000001, inventario 33.23, costo neto 39.36,
Caja 4.76 y CxC total 18.65. Esta última cifra solo corresponde al saldo individual de OV-06.
Para esta secuencia bancaria Caja es 19.75; Banco se concilia aparte, no se suma como efectivo
del turno. Identificar cuenta/IDs y saldos reales sigue siendo precondición, no prueba aprobada.

**Secuencia mínima restante, preservando los mismos casos:**

1. Al autorizarse la operación, identificar primero en solo lectura si ya existen documentos
   equivalentes de OV-05–10 en la empresa/versión y registrar IDs, líneas, aplicaciones, artefactos
   y movimientos. Reutilizar lo acreditado; no repetir por falta de un nombre OV en la factura.
   Aplicar las instrucciones numéricas anteriores; OV-10 permanece condicionado a una cuenta
   bancaria activa creada por el propietario según el procedimiento oficial anterior (consulta
   actual: no existe); el fondeo no es requisito. La compra 102 y OV-04 son la partida inicial
   aprobada; ningún agente crea ni fondea cuentas dentro de esta tarea.
2. Solo si no existen, efectuar una vez OV-05 → OV-06 → OV-07 → OV-07B → OV-08, manteniendo
   documentos/líneas/presentaciones. Cada uno tiene un requisito distinto y aporta al saldo integral;
   no hay evidencia equivalente identificada que permita suprimirlo. Obtener sus valores oficiales.
3. OV-09: dos devoluciones desde sus facturas/líneas; comprobar costo de origen y aplicar a las
   obligaciones correspondientes antes del cobro. OV-10: cobro → reversión → nuevo cobro;
   después pago → reversión → nuevo pago. Sin evidencia equivalente faltan como máximo cinco
   ventas, dos NC y seis acciones financieras; no son una orden de ejecutarlas ahora.
4. OV-12 se incorpora a la lectura de esos mismos documentos/artefactos, sin operaciones comerciales
   adicionales; OV-11 cierra con una única conciliación integral de sus efectos netos, incluyendo
   originales/reversas, y evidencia del propietario. No autoriza envío al SRI ni otra suite.
5. Para cierre completo de ADR-053, además del PASS operativo, conservar y resolver sus pendientes
   fiscales expresos (§11/16/20: N3–N6, NC y diferencia declarado/exacto), la presentación tributaria
   ya registrada y los gates restantes del ADR. OV-12 local no equivale a aceptación efectiva SRI.

Pendiente independiente de trazabilidad descriptiva y estructurada del ICE capitalizado registrado
en [WORK_QUEUE](docs/agent/WORK_QUEUE.md); no implica descuadre del asiento aprobado ni autoriza
modificar Contabilidad o reabrir Compras. ADR-053 continúa abierto; sin nuevas pruebas u operaciones.

## OV-OBS-10 — costo de compra diferenciado en DTO, revisión focal (2026-12-06)

OV-OBS-09 y OV-OBS-11 aprobados por revisión independiente del propietario. OV-OBS-10:
corregida la confusión entre costo de compra e inventariable en históricos capitalizados.
`PurchaseUnitCost` en el detalle se deriva en servidor con la autoridad de adquisición existente,
los componentes persistidos y `UnitCostDecimals` efectivo; no es un snapshot exacto del costo
unitario original. El bloqueo de CompanyPrecisionPolicy no aporta una versión por documento;
fundamento y semántica en [Compras](docs/architecture/purchases.md#rentabilidad-de-línea).
`LandedUnitCost`/`TotalLineCost` y margen sobre costo inventariable histórico + PVP actual intactos.
Frontend no calcula el costo de compra ni lo sustituye por el inventariable si falta el dato.
Validación directamente afectada: Application 13/13 (DTO, lectura y recuperación de borrador),
frontend focal 10/10 (VM, carga Confirmed/Cancelled y presentación del campo). No se repitieron
las 261 validaciones anteriores. TypeScript, ESLint focal (sin errores, advertencia Fast Refresh
preexistente), `architecture:check` (0 violaciones nuevas), guardrail PowerShell, check documental
y `git diff --check`: PASS. **Gate reducido del propietario: PASS (2026-12-06).**
OV-OBS-09, OV-OBS-10 y OV-OBS-11 aprobados para preparar staging, incluida esta ampliación del DTO
y su documentación; informes generados y `CollectionSection.test.tsx` ajeno excluidos.
Sin autorización de commit, push o merge; ADR-053 permanece abierto.
Sin cambios de esquema, persistencia, datos, política de precisión o fórmulas de ADR-054;
sin commit, push, merge, Dashboard ni cierre de ADR-053.

## OV-OBS-09/10/11 — corrección focal aprobada por gate del propietario (2026-12-06)

Base `0300f16175cb193adab0287a43fea9bc8e81ea25`. OV-OBS-11: pendiente vigente cero en cuotas
anuladas, cabecera derivada y proyección SQL coherente; importes históricos y bloqueos conservados
([SSOT CxP](docs/architecture/backend.md#cuentas-por-pagar--saldo-pendiente-vigente)). OV-OBS-10:
Confirmed/Cancelled usan costos congelados y PVP actual, sin preview; Draft conserva el cálculo
oficial. OV-OBS-09: rótulo completo distribuido dentro de la columna compacta existente
([SSOT Compras](docs/architecture/purchases.md#rentabilidad-de-línea)). El promedio conservado con
stock cero corresponde al diseño, sin corrección ([Inventario](docs/architecture/inventory.md#4-valoración-promedio-ponderado)).
CxC no modificada; revisión independiente antes del cierre V1 en [WORK_QUEUE](docs/agent/WORK_QUEUE.md).

Validación focal del agente: Domain 40/40; Application CxP/pagos 70/70 y anulación de compra 18/18;
PostgreSQL 16 desechable 3/3 (persistencia/consulta con una y varias cuotas y exclusión en cartera);
frontend 121/121; visual 9/9 (1440/1024/390 px × Draft/Confirmed/Cancelled, API simulada, sin
overflow de rótulos y sin preview en históricos); TypeScript PASS; ESLint focal sin errores
(advertencia preexistente de Fast Refresh); `architecture:check` PASS, 0 nuevas violaciones;
guardrail PowerShell, check documental y `git diff --check` PASS. Capturas inspeccionadas: fuentes externas de iconos no disponibles en
la fixture, sin afectar la comprobación de los rótulos. Sin migraciones, cambios en `erp_zh_dev`,
CxC, asientos Posted ni fórmulas/ADR-054; sin compra 102, regeneración de Dashboard, commit,
push o merge. **Gate del propietario: PASS (2026-12-06)**, incluidas las correcciones y la ampliación
focal del DTO documentada arriba. Preparación de staging autorizada; commit, push y merge no
autorizados. Sin cierre de ADR-053 ni de OV-04 por esta intervención.

## ADR-054 — OV-OBS-07/08: ICE/IRBPNR no recuperables en el costo inventariable, implementado sin commit (2026-12-06)

**Defectos preexistentes** (no introducidos por ADR-053): la regla oficial `InvoiceReceived` carga Subtotal + ICE + IRBPNR
a Inventario mientras el Kardex excluía esos impuestos (mayor ≠ Kardex; OV-04 FAIL: 72.59 frente a 71.09), y la fila de
IVA calculada guardaba la base comercial con un importe calculado sobre base + ICE. Decisión y alcance:
[ADR-054](docs/decisions/ADR-054-purchase-non-recoverable-taxes-inventory-cost.md). Implementado: las líneas que generan
entrada de inventario congelan su costo con ICE/IRBPNR (`InventoriableCostsOf`, mismo criterio del Kardex pasado a
`Confirm`); `CostSubtotal` conserva su significado y la regla vigente lleva ICE/IRBPNR a Inventario (Kardex = mayor sin
duplicar); la fila de IVA guarda base + ICE; la devolución conserva los importes fiscales, publica
`CapitalizedIceTotal`/`CapitalizedIrbpnrTotal` y, solo para `PurchaseReturn`, el hecho contabiliza la parte no
capitalizada; la diferencia de costo se mide contra subtotal + capitalizados. Compatibilidad: la capitalización de una
línea congelada se deriva de forma exacta de su `TotalLineCost` (compras anteriores = costo de adquisición; otro valor
falla cerrado), sin esquema nuevo ni recálculo de históricos; la anulación sigue con espejo exacto y costo original del
Kardex. Vista previa: `InventoriableUnitCost` (servidor, misma función del dominio); el campo editable pasa a «Costo
unitario de compra» (D-A opción i, FASE 5 intacta); margen, desviación y avisos sobre el costo inventariable.
Validación focal: Domain Compras 149/149 (incluye 11 nuevas); Application Compras + Contabilidad + emparejamiento 890/890
(vista previa 4 y constructor del hecho 3 nuevas; una expectativa de desglose XML actualizada a 70.21 = 59.74 + ICE 8.97 +
IRBPNR 1.50); PostgreSQL 16 desechable nuevas 8/8 (compra con ICE: costo 16.50 / 1.65, IVA 2.48 sobre 16.50, Kardex =
Debe de Inventario = 16.50, CxP 18.98; anulación nueva e histórica con espejo; devoluciones total/parciales con diferencia
0, +0.09 y −0.21 sin doble crédito; devolución histórica como antes); regresión PostgreSQL de Compras/Contabilidad afectadas 166/166; frontend Compras afectadas PASS (4 nuevas; compacta 18/18), `tsc -b`, eslint focal;
`architecture:check` 0 violaciones nuevas, guardrail PowerShell OK, Architecture .NET 173/173. **DEBT pendiente
obligatoria antes de producción:** servicios no distribuidos contabilizados en Inventario
([WORK_QUEUE](docs/agent/WORK_QUEUE.md)). Pendientes: gate del propietario, commit, anulación y re-registro de la compra
OV-03 (autorización separada), confirmación normativa de los supuestos del ADR §3. OV-04 sigue FAIL hasta revalidar.

**Revisión independiente H1-H4 (2026-12-06, sin commit):** H1 `PurchaseInvoice.Confirm` exige el criterio de
inventario (`inventoryItemIds`, sin valor por omisión); las pruebas que confirman directamente lo declaran
(`PurchaseConfirmationTestScope`). H2 la vista previa usa la función estática única
`PurchaseInvoiceDetail.InventoriableCostsOf` y la regla `TaxableBaseOf`, con la base, el descuento y los impuestos
que guardará la línea resueltos en el servidor (línea del XML de Recepción, desglose asignado o ICE manual); el
cliente ya no envía importes fiscales del XML. H3 un ICE inexistente, inactivo, específico sin XML o sin tarifa, o un
impuesto XML fuera del catálogo, rechaza la línea con el mensaje del guardado (validaciones oficiales compartidas).
H4 prueba PostgreSQL con los casos de uso oficiales: compra con ICE + IRBPNR (16.70), devolución parcial (4) y del
remanente (6) con salida real del Kardex = crédito de Inventario, diferencia 0, CxP y SupplierCredit, asientos
Posted y cuadrados. Evidencia focal: Domain Compras 321/321; Application afectadas 271/271 (incluye vista previa
y validación ICE); PostgreSQL afectadas 74/74; API `PurchaseReturnEndToEndTests` 41/41; frontend Compras utils +
compacta 347/347, `tsc -b`, eslint; `architecture:check` 0 nuevas, guardrail PowerShell OK, Architecture .NET
173/173.

**Gate del propietario ADR-054 + H1-H4 (2026-12-06): PASS.** Compilación PASS; Domain 29/29; Application 79/79;
PostgreSQL 9/9; frontend 5/5 (total 122/122, 0 fallos, 0 omitidas); TypeScript PASS; `git diff --check` PASS. Patch
definitivo de 89 archivos contra `eab94e3e0` (excluidos los artefactos generados `PLATFORM_GUARD_REPORT.md` y
`API_USAGE_GRAPH.json`). Pendientes: commit autorizado, anulación y re-registro de la compra OV-03 y revalidación de
OV-04 (sigue FAIL); ADR-053 sigue abierto.

## ADR-053 validación operativa — OV-OBS-03 corregido localmente, sin commit (2026-12-06)

**BUG REAL** (OV-02): agregar una presentación a un ítem con varias devolvía HTTP 500. El detalle cargaba las
presentaciones sin orden, el frontend renumeraba `level = posición` y el intercambio de niveles bajo
`uq_item_packaging_level` no era guardable. Corrección: el detalle las ordena por nivel (`ItemMappingService`); el
frontend conserva id y nivel persistidos y asigna a la nueva el siguiente nivel libre (`buildPackagingPayload`); el
backend rechaza con validación (sin escritura) cambiar el nivel de una existente, un nivel nuevo ya ocupado y niveles
repetidos o no positivos. **Decisión definitiva del propietario (2026-12-06):** unicidad por producto + UOM + factor,
también para presentaciones inactivas: `uq_item_packaging_uom` (item, UOM; daba 23505 → 500 con Unidad x1 + Fracción)
se sustituye en la baseline única (EF, baseline, Designer y snapshot; sin migración incremental) por
`uq_item_packaging_uom_base_quantity` (item, UOM, cantidad base, sin filtro). Se retiraron las reglas de «una unidad por
presentación» de Ítems y del alta de productos desde la recepción de Compras (backend y formulario); la recepción
reutiliza la unidad base creada por `CreateItem` (id y nivel) en lugar de borrarla y recrearla, y traduce el conflicto
del índice nuevo como presentación duplicada. Contrato vigente en [items.md §5](docs/architecture/items.md).
Validación focal: Application packaging/recepción 57/57, Ítems + ItemMatching 161/161; PostgreSQL 16 desechable
`ItemPackagingLevelsPostgreSqlTests` + `ResolvePurchaseReceptionLinesIntegrationTests` 30/30 (Unidad x1 + Caja x6/x12/x24
aceptadas; Caja x12 repetida y 12/12.000/12.0000000000 rechazadas por validación e índice; inactiva conserva su
combinación; identidades, niveles y marcas; rechazos sin efectos; `HasPendingModelChanges` falso y definición del
índice) e `ItemCompanyScopeA1Tests` 16/16; frontend 93/93, `tsc -b` y eslint focal; `architecture:check` 0 violaciones
nuevas, guardrail PowerShell OK y `git diff --check`. **Gate del propietario (2026-12-06): PASS** — Application
(`ReplaceItemPackagingLevelsTests` + `ResolvePurchaseReceptionLinesHandlerTests`) 51/51, PostgreSQL desechable
(`ItemPackagingLevelsPostgreSqlTests` + 3 casos de `ResolvePurchaseReceptionLinesIntegrationTests`) 14/14 y frontend
(`CollectionSection.levels` + `pendingProductsResolution`) 69/69: 134/134, 0 fallos, 0 omitidas. Commit local
autorizado (sin push ni merge): `eab94e3e03d2667ded327b7457045ae8d8a5c9de`. **Alineación de `erp_zh_dev` (2026-12-06,
autorizada por el propietario, sin nuevo respaldo por decisión expresa; respaldo OV-00 vigente): PASS.** Destino
`localhost:5435/erp_zh_dev` (Development), API detenida y sin sesiones; 0 duplicados de ítem + UOM + factor; en una
transacción `CREATE UNIQUE INDEX uq_item_packaging_uom_base_quantity (item_id, uom_code, base_quantity)` y
`DROP INDEX uq_item_packaging_uom`. Índice válido e idéntico al de la baseline; las 4 presentaciones y el historial EF
sin cambios.
Observaciones registradas sin corregir: **OV-OBS-04**, `ZhDecimalInput` trunca sin aviso al pegar más decimales que la
escala (`sanitizeDecimal`); **OV-OBS-05**, `ItemRepository.ReplacePackagingLevelsAsync` elimina físicamente las
presentaciones no enviadas. OV-02 y ADR-053 siguen abiertos; `erp_zh_dev` sin cambios (CAJA x12 se conserva en C).

## ADR-053 — `erp_zh_dev` alineada con la baseline vigente; no requiere reconstrucción (2026-12-06)

**Decisión definitiva del propietario:** se conserva la base actual; no se reconstruye, elimina, restaura ni migra.
Reconstrucción previa realizada por el propietario el **2026-12-04** (creación 19:04 local, posterior a `ca54409c9` y con
los cambios de §21 ya presentes). Verificación de solo lectura del **2026-12-06** contra la baseline única
`20261101012214_InitialProductionBaseline` del HEAD `0d40086f5ba535883bf7e245fa9271f127f1cd86`
(sesión `default_transaction_read_only`): historial EF con un único registro; **236** tablas esperadas presentes
(más `__EFMigrationsHistory`, `background_job_progress` e `install_data_scripts`); **742** índices esperados presentes;
**0** diferencias reales de columnas, tipos y nulabilidad (las 39 de `xmin` son columnas de sistema); restricciones
PK/FK/UNIQUE/CHECK, exclusiones y objetos SQL crudos esperados presentes; checksum del script de instalación igual al
del repositorio. Limitación: los **75** CHECK coinciden por nombre; su definición no se comparó textualmente de forma
concluyente (PostgreSQL normaliza la expresión). Importes fiscales `numeric(28,20)`, cantidades base `numeric(28,16)` y
`ck_company_precision_policy_sales_exact_capacity` con la precisión vigente; el único cambio de baseline posterior a la
creación (`cb9cb7a56`, cantidades) ya está aplicado y H1 no modifica esquema. Configuración existente conservada
(tenant, empresa, usuario, política de precisión, SRI con certificado, secuencias, ítems, caja); sin documentos
transaccionales. ADR-053 sigue abierto.

## ADR-053 H1 — integridad monetaria financiera implementada y validada localmente (2026-12-06)

Intervención autorizada sobre `review/adr-053-fiscal-calculation`, base
`cb9cb7a56118c92ae91b77907ed173cbaa3eead9`, sin staging ni commit. Cobros, pagos a proveedores,
remanentes/anticipos, asignaciones de reembolso y componentes contables rechazan fracciones no representables;
devoluciones comparan importes válidos exactos antes de congelar. Autoridad y contrato:
[data-standards.md](docs/architecture/data-standards.md#backend). Alcance y evidencia:
[ADR-053 §22](docs/decisions/ADR-053-sales-fiscal-calculation-engine.md#22-h1-integridad-monetaria-financiera-2026-12-06).

Validación focalizada: Domain **143/143**, Application **102/102** (incluye 2 regresiones PostgreSQL),
Infrastructure PostgreSQL 16 desechable **10/10**, frontend **56/56**, arquitectura .NET **12/12**;
0 fallos finales y 0 omitidas. `tsc -b`, build y lint (0 errores, 37 advertencias),
`architecture:check` (199/199, 0 violaciones nuevas), guardrail PowerShell `-SkipFrontendChunk` y
`git diff --check`: PASS. Sin suites completas.

**Gate del propietario (2026-12-06): PASS.** Ejecución manual: Domain `FinancialMonetaryIntegrityTests`
**20/20**, Application `FinancialMonetaryIntegrityTests` **3/3**, Infrastructure `H1_` **8/8** sobre PostgreSQL
(Testcontainers); total **31/31**, 0 fallos, 0 omitidas. Commit local autorizado (sin push ni merge);
**ADR-053 sigue abierto**. Se conserva la decisión de Compras del 2026-12-06.

## CI-1261 — B-PREC-round-helper en `SriTaxCalculator`: CLOSED, CI #1262 SUCCESS (2026-11-30)

**Cierre:** [CI #1262 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/46504333511) sobre
`b446edd7f565ccd97098192682ae234bf5174f9f`, verificado por el propietario en GitHub; cierre del correctivo y de la
etapa 1 de ADR-053 aprobado. Evidencia original debajo.

**CI #1261 FAILURE** ([ejecución](https://github.com/szhinin89/erp-saas/actions/runs/46271733712)) sobre
`2150c35960b389740a2c689270da4b105e640302` (etapa 1 de ADR-053), confirmado por el propietario en GitHub:
`[FAIL] backend-precision (0 historical, 1 new)`, `backend/src/ERP.Domain/Common/SriTaxCalculator.cs:134`.
**Causa raíz:** `B-PREC-round-helper` — el helper privado `RoundFiscal` contradecía
[data-standards.md](docs/architecture/data-standards.md#backend) (redondeo funcional con `Math.Round` directo, sin
helpers). No se detectó localmente porque solo se ejecutaron `check-architecture-guardrails.ps1` y
`check-staged-guardrails.ps1`, que no ejecutan `run-all.mjs`; [enforcement](docs/architecture/enforcement.md#tests-pre-merge)
precisa ahora que ambos controles son obligatorios y complementarios.
**Corrección:** helper eliminado; sus 6 usos redondean con
`Math.Round(…, FiscalPrecision.TaxAmount, MidpointRounding.AwayFromZero)` en los mismos puntos; criterio Eh y
`Compute` sin cambios. Guardrails y regla sin cambios ni excepciones.
**Validación local:** `run-all.mjs --only backend-precision` PASS; `npm run architecture:check` (paso del CI) 199/199 y
0 violaciones nuevas; build `ERP.slnx` 0 errores; `ERP.Domain.Tests` Common/Purchases/Sales 611/611;
`ERP.Application.Tests` Purchases 521/521; `ERP.Architecture.Tests` relacionadas 18/18; `git diff --check` OK.
Commit local sin push; **pendiente de nuevo CI**.

## SALES-PRICE-TAX-ROUNDING-CONSISTENCY-01 — ADR-053 APROBADO (arquitectura); etapa 1 CLOSED (CI #1262 SUCCESS); etapas 2, 4, 5 y 6 implementadas y validadas localmente; etapa 7 (Productos, Pricing, buscador y frontend) con corrección final y cierre técnico local, pendiente de aprobación (2026-12-03)

**Arquitectura de precisión corregida (2026-12-04, rama `review/adr-053-fiscal-calculation`, sin commit):** las
líneas de factura y pedido persisten los importes exactos de la fórmula oficial (`numeric(28,20)`, capacidad
`FiscalPrecision.ExactAmount`); lo declarado (cabecera, XML, RIDE, recibo, contabilidad, CxC, totales del pedido) es la proyección
`SriTaxCalculator.DeclareDocument` de esas líneas; las devoluciones siguen asignándose del saldo declarado (Σ NC ≤
factura); la política rechaza precio + cantidad + porcentaje > 14 decimales. Detalle y pendientes en
[ADR-053 §20](docs/decisions/ADR-053-sales-fiscal-calculation-engine.md#20-arquitectura-de-precisión-corregida-importes-exactos-persistidos-2026-12-04).
Validación focalizada: `ERP.Domain.Tests` 396/396 (oráculo `BigInteger` de 20.000 líneas y barrido de 12.320
escenarios con ida y vuelta por persistencia); `ERP.Application.Tests` Ventas/Comprobantes/RIDE/política 586/586;
`ERP.Infrastructure.Tests` Ventas/contabilidad/política sobre PostgreSQL 115/115 + 28/28 tras ajustes;
`architecture:check` 0 violaciones nuevas; guardrail PowerShell completo pendiente (falta `frontend/dist`).
Pendiente: conciliación total declarado ↔ redondeo del total exacto (2.900/12.320). La aplicación de la baseline a
`erp_zh_dev` quedó resuelta: reconstruida por el propietario el 2026-12-04 y verificada alineada el 2026-12-06 (ver
registro superior).

**Unidades base exactas (2026-12-04, sin commit):** autoridad única `BaseUnitQuantity` (producto exacto cantidad ×
factor, escala derivada 16, `numeric(28,16)` en documentos, existencias, Kardex y costo de venta), factor validado al
configurar la presentación sin redondeos en documentos, devoluciones que restituyen exactamente las unidades base y
transporte `ExactDecimal` en Ventas/Pedidos/Devoluciones. Detalle, capacidad con ICE específico + IVA y pendientes en
[ADR-053 §21](docs/decisions/ADR-053-sales-fiscal-calculation-engine.md#21-unidades-base-exactas-autoridad-única-de-conversión-2026-12-04).
Validación focalizada: `ERP.Domain.Tests` 262/262; `ERP.Application.Tests` 598/598; `ERP.Infrastructure.Tests` sobre
PostgreSQL 234/234 (un corte de conexión del contenedor en `InitializeAsync`, repetido aislado: correcto);
`ERP.API.Tests` pedidos, facturación desde pedido, ajustes y devolución de compra 100/100 (dos lecturas JSON adaptadas al contrato `ExactDecimal`, `SalesOrderApiTests` repetida 24/24); frontend 158/158 focalizadas + `tsc -b` + build; `architecture:check` y guardrail PowerShell OK.
**Vistas previas por el servidor (2026-12-05, sin commit):** Compras (`POST /purchases/lines/preview`) y Ajustes
(`POST /inventory/stock/adjustments/lines/preview`) calculan en el servidor la cantidad base, el costo a registrar y la
forma de guardado; el cliente ya no convierte (Ventas usa la cantidad base de su cálculo existente) y Compras, Ajustes,
existencias y Kardex transportan cantidades base como `ExactDecimal`. El costo en pantalla de Compras es ahora el que
registra el dominio. Validación focalizada: Application afectada 867/867 (incl. calculador 15/15 y vista previa de ajustes 2/2), Domain
Compras/autoridad 357/357, Infrastructure PostgreSQL 51/51, API 127/127 (incl. `LinePreviewApiTests` e instantánea
de Stock regenerada: +1 ruta), frontend 2453/2456 en los módulos afectados (3 fallos previos de
`PurchaseReceptionFilters.visual`: su mock no exporta `usePrecisionMinimumDecimals`), `tsc -b`, lint, build,
`architecture:check` y guardrail PowerShell OK. Esos resultados corresponden a la intervención anterior;
los tres fallos del mock visual están corregidos en el árbol, sin acreditar aquí otra suite completa.

**Continuación de §21 (2026-12-05, implementación local sin commit):** completadas las sugerencias de precio por
presentación de Ventas/Pedidos en backend y su documentación en las SSOT. Corregidos: repositorio de pricing que no
cargaba presentaciones (consulta dedicada con split query); conversión de Pedidos que sustituía el precio acordado
por catálogo; falta de presentación en el request de repricing por cliente; respuestas de operaciones de línea
obsoletas y guardado/emisión durante resoluciones pendientes. Conservadas las altas concurrentes de Ventas.
Conclusión del análisis de costos de Compras en [ADR-053 §21](docs/decisions/ADR-053-sales-fiscal-calculation-engine.md#21-unidades-base-exactas-autoridad-única-de-conversión-2026-12-04):
la vista previa reproduce el redondeo vigente del dominio; fórmula sin modificar.

**Decisión definitiva de Compras (2026-12-06, propietario): análisis de costos resuelto.** Se conservan el
redondeo de `OperationalCostBase`, la fórmula de `LandedUnitCost`, la base fiscal conciliada del proveedor XML,
la valoración por importes de adquisición definitivos y cantidades base exactas (sin reconstruir importes desde
costos unitarios redondeados), la asignación de costos adicionales y la contabilización vigente.
Fundamento y ejemplo de tres líneas con diferencia de 0.01 ante la eliminación aislada del redondeo:
[ADR-053 §21](docs/decisions/ADR-053-sales-fiscal-calculation-engine.md#21-unidades-base-exactas-autoridad-única-de-conversión-2026-12-04).
No reabrir sin evidencia nueva de un defecto real. Registro documental, sin nueva ejecución de pruebas ni
implementación; ADR-053 permanece abierto.

Evidencia de esta continuación: Application pricing/repricing **22/22 PASS**; formulario de Pedidos **14/14 PASS**
(ejecución agrupada con Ventas: 31/31); última ejecución de Ventas POS, repricing y Compras **60/60 PASS**;
`tsc -b` y eslint focal sin errores; build de API sin errores; `architecture:check` **199/199 y 0 violaciones nuevas**;
guardrail PowerShell `-SkipFrontendChunk` **PASS**. No se repitieron suites completas.
Prueba nueva `BaseUnitQuantityPostgreSqlTests.Pricing_carga_presentaciones_persistidas_en_contexto_nuevo`:
**1/1 PASS** (2026-12-05), PostgreSQL 16 desechable mediante Testcontainers (`postgres:16-alpine`);
0 fallos, 0 omitidas, duración del caso 377 ms, código de salida 0. Ejecutado exclusivamente este caso,
sin repetir pruebas aprobadas. El primer intento quedó bloqueado por acceso del sandbox a `NuGet.Config`;
el mismo comando fuera del sandbox completó correctamente. Sin cambios de código ni de la fórmula de costos
de Compras, sin reconstruir `erp_zh_dev` ni regenerar Dashboard.
Pendientes: gate del propietario, revisión manual ya prevista y publicación por el propietario. No CLOSED.
Comando focal ejecutado desde la raíz:
`dotnet test backend/src/ERP.Infrastructure.Tests --filter "FullyQualifiedName~Pricing_carga_presentaciones_persistidas_en_contexto_nuevo"`.
El propietario conserva el gate PASS/FAIL, staging y commit según el flujo obligatorio; esta continuación no los ejecuta.

**Integración secuencial sin publicar:** etapas 2, 4, 5, 6 y 7 permanecen en el árbol de trabajo, sin staging ni
commit; pendientes de publicación y de validación fiscal integral; ADR-053 abierto. **Etapa 7** (detalle en
[ADR-053 §18](docs/decisions/ADR-053-sales-fiscal-calculation-engine.md#18-etapa-7-productos-pricing-buscador-y-frontend-2026-12-01)):
cotización oficial de una unidad para Productos y buscador (`SalesUnitPriceQuoter`) y cálculo de la factura en
edición en el servidor (`POST /sales/calculate`); eliminadas las fórmulas fiscales del frontend de Productos y
Facturación y `Compute` del buscador; precio final no representable informado explícitamente.
**Validación local etapa 7 (2026-12-03):** `ERP.Domain.Tests` Sales/Common/Purchases/Items 676/676 (nueva
`SriTaxCalculatorUnitPriceQuoteTests`: 2.80 → 2.4348 a 4 decimales; 2.43/2.79 no representable a 2);
`ERP.Application.Tests` Sales/Items/Pricing/ElectronicDocuments/Ride 1082/1082; `ERP.Infrastructure.Tests` sobre
PostgreSQL (Ventas, Ítems) 91/91; `ERP.API.Tests` Ventas/Ítems/Caja/contrato 717/721 — las 4 fallas eran el
inventario OpenAPI (dos operaciones nuevas), ya actualizado; **su repetición queda pendiente** porque Docker no estaba
disponible; nueva prueba API Productos → buscador → cálculo → pedido → factura (0.12; dos líneas 0.23) superada;
`ERP.Architecture.Tests` 173/173 (alcance de empresa de la cotización); frontend `tsc -b`, eslint, build y vitest
Ventas/Productos/hooks 973/973; `npm run architecture:check` 199/199; `check-architecture-guardrails.ps1` OK (techos
PR-7 respetados sin elevarlos); `git diff --check` y validación documental OK.
**Corrección final etapa 7 (2026-12-03):** alta de productos desde la recepción de Compras cotizada por el servidor
(una solicitud por lote; sin cotización vigente «Aplicar» queda bloqueado); `netFromGross`/`grossFromNet`/
`salePriceFromGross` eliminadas; contrato de cotización multilínea con `totalTax` del motor (el cliente ya no suma
impuestos); inverso con búsqueda de precios vecinos por el motor. Validación: `ERP.Domain.Tests` Common 118/118
(vecinos IVA/ICE %/ICE específico; no alcanzables IRBPNR/ICE 75 %); `ERP.Application.Tests` Sales/Items 484/484;
`ERP.Architecture.Tests` 173/173; `ERP.API.Tests` OpenAPI + cálculo 116/116 sobre PostgreSQL desechable (566
operaciones; nueva prueba: 403 sin permiso, validaciones, ítem de otra empresa → 404 y huella sin efectos); frontend
`tsc -b`, eslint, build y vitest Compras/Productos/lib/hooks 1185/1185 (incluye bloqueo con cotización calculando o en
error); `npm run architecture:check` PASS y `check-architecture-guardrails.ps1` OK; `git diff --check` OK.
**Configuración tributaria de productos (2026-12-03, autorizada sobre Items/ADR-032):** ICE e IRBPNR se configuran
desde Productos, el editor rápido y el alta desde Compras en la fuente única `ItemSpecialTaxConfiguration` (antes se
escribía el espejo `ExciseTaxCode`, que nadie leía); validación contra el catálogo SRI y su cálculo operativo; nuevo
`GET /catalog/sri-irbpnr-rates`; cotización con la configuración en edición. Validación: `ERP.Domain.Tests` Items/Common
149/149; `ERP.Application.Tests` Items/Sales/Purchases/InitialLoad/Catalog 1320/1320; `ERP.Infrastructure.Tests` Compras,
Carga inicial e Ítems sobre PostgreSQL 95/95; `ERP.API.Tests` OpenAPI 114/114 (567 operaciones), Pedidos 24/24 y
cálculo/Productos→Factura 3/3 sobre PostgreSQL (ICE 150 % + IRBPNR → 2.90; edición a ICE específico → 1.18; rechazo de
configuraciones no operables); `ERP.Architecture.Tests` 173/173; frontend `tsc -b`, eslint, build y vitest
Productos/Ítems/Compras/lib/i18n 1175/1175 + editor rápido 38/38; ambos gates OK (retirada la excepción PR-7 de
`ItemEditorForm.tsx`, 422 líneas).
**Deuda estructural y responsabilidad de empresa (2026-12-04, autorizado):** eliminada `excise_tax_code` de la baseline,
Designer, snapshot, mapeo EF y dominio (sin valores en ninguna base local; `has-pending-model-changes` limpio);
responsabilidad ICE/IRBPNR administrada desde Datos de la empresa → Fiscal/Tributario
(`GET/PUT /companies/profile/special-tax-responsibilities`, `erp.companies.view`/`update`, auditada en
`ConfigurationChangeLog`, sin habilitación por defecto); catálogo SRI revisado sin defectos demostrados (ICE
específicas seleccionables requieren base física por producto: pendiente estructural; IRBPNR 0,02 verificado en
fuente oficial). Validación: `ERP.Domain.Tests` Items 32/32; `ERP.Application.Tests` Items/Compras 585/585;
`ERP.Infrastructure.Tests` sobre PostgreSQL (instalación inicial con baseline, catálogos, Ítems, Compras) 48/48;
`ERP.API.Tests` OpenAPI 114/114 (569 operaciones), responsabilidad/Productos→Factura/cálculos/Pedidos 28/28;
`ERP.Architecture.Tests` 173/173; frontend `tsc -b`, eslint, build y vitest Configuración/i18n 165/165; ambos gates OK.
**Criterio matemático definitivo (2026-12-04, opción B autorizada):** `CalculateDocument` conserva la precisión
exacta (sin redondear base, bruto ni descuento por línea); cada importe del documento es un único redondeo de su
suma exacta y el detalle es el reparto conjunto determinista ([ADR-053 §19](docs/decisions/ADR-053-sales-fiscal-calculation-engine.md#19-criterio-definitivo-precisión-exacta-y-reparto-conjunto-2026-12-04)).
2.4348 × IVA 15 %: 1 + 1 → 2.80 y 2.80, total 5.60; 2 + 1 + 1 y 1 + 3 → 11.20; 10 → 28.00. Validación:
`ERP.Domain.Tests` 1740/1740 (barrido de 12.320 escenarios sobre el motor real); `ERP.Application.Tests`
Ventas/Comprobantes/RIDE/Contabilidad/Ítems 1250/1250; `ERP.API.Tests` Pedidos/Facturación/Devoluciones 74/74 y
`ERP.Infrastructure.Tests` persistencia de Ventas, XML, comunicación y contabilidad 126/126 sobre PostgreSQL;
`ERP.Architecture.Tests` 173/173; ambos gates OK. Pendiente: validación manual del propietario; N5/N6 en la etapa 8.
**Cierre técnico previo a validación manual (2026-12-04):** los catálogos ICE/IRBPNR informan la operabilidad en venta
con la regla oficial (`saleOperationalError`); los selectores la muestran, impiden elegir tarifas no operables en
configuraciones nuevas y conservan la configuración guardada o histórica; Compras crea el producto sin el ICE del XML
no operable en venta y conserva su importe en la compra; desmarcar ambas responsabilidades guarda una empresa no
responsable. Alcance futuro en ROADMAP. Nota: el «ICE específico sin valor calcula 0.00» del registro de Pedidos
(más abajo) queda superado por el rechazo obligatorio ([ADR-053 §18](docs/decisions/ADR-053-sales-fiscal-calculation-engine.md#18-etapa-7-productos-pricing-buscador-y-frontend-2026-12-01)).
Validación: `ERP.Application.Tests` Items/Catálogo 66/66; `ERP.API.Tests` responsabilidad/Productos→Factura/Pedidos
26/26; `ERP.Infrastructure.Tests` catálogo ICE y alta desde Compras 4/4; frontend `tsc -b` y vitest
Compras/Productos/Ítems/Configuración/i18n 1041/1041 + selector 2/2 + responsabilidades 3/3.
**Pendiente:** validación manual en navegador (reconstrucción de `erp_zh_dev` realizada el 2026-12-04 y verificada
el 2026-12-06; ver registro superior). **Etapa 6** (detalle en
[ADR-053 §17](docs/decisions/ADR-053-sales-fiscal-calculation-engine.md#17-etapa-6-ride-y-contabilidad-2026-12-01)):
RIDE de NC con el descuento declarado (antes 0.00 fijo) y totales por tarifa desde el `totalConImpuestos` declarado;
Contabilidad sin cambios de código (los traductores ya registran los importes oficiales; RC-08 corregido en la etapa
4), demostrado con asientos reales sobre PostgreSQL y las reglas oficiales.
**Validación local etapa 6 (2026-12-01):** RIDE Application 87/87 e Infrastructure (incluye golden) 101/101;
`SalesFiscalXmlDeclarationTests` 14/14 con cuadre factura/NC = XML = RIDE; asientos ADR-053 sobre PostgreSQL con el
bootstrap oficial 12/12 (contado, crédito, mixto con descuentos de línea y global, ICE porcentual y específico,
IRBPNR, tarifas 15/5/0, devoluciones totales y sucesivas 0.333333/0.335; Debe = Haber); conjunta Infrastructure
(Contabilidad de ventas, Ventas, Inventario/costo, anticipos, RIDE) 346/346 y API (anticipos, Caja, devoluciones,
anulaciones, RIDE, Contabilidad) 424/424; `ERP.Architecture.Tests` 173/173; build `ERP.slnx` 0 errores;
`npm run architecture:check` 199/199; `check-architecture-guardrails.ps1 -SkipFrontendChunk` OK; `git diff --check`
y validación documental OK. **Etapa 5 XML (Factura 01 y NC 04):** corregidos RC-06,
RC-07, RC-13 y RC-14 desde el origen: el XML declara importes persistidos (`SriTaxCalculator.DeclareLine` y
`Summarize`, proyección única `SalesElectronicDocumentProjection` con cuadre exacto); sin fórmulas en builders ni
proveedores; XML ya emitidos sin regenerar. Detalle en
[ADR-053 §16](docs/decisions/ADR-053-sales-fiscal-calculation-engine.md#16-etapa-5-xml-de-factura-y-nota-de-crédito-2026-12-01).
**Devoluciones validada localmente (2026-12-01):** `erp_zh_dev` reconstruida por el propietario y verificada en solo
lectura (baseline aplicada, `taxable_base` numeric(18,2), sin migraciones pendientes, catálogos sembrados, API sana);
pruebas PostgreSQL de descuento histórico de 6 decimales (liquidación exacta) y de rechazo por saldo cambiado sin
efectos de Kardex, Caja, comprobantes ni outbox.
**Validación local etapa 5 (2026-12-01):** nueva `SalesFiscalXmlDeclarationTests` 14/14 (dominio → proveedor →
builder → XSD oficial embebido: 2.4348, dos líneas de 0.10, descuentos de línea y global, fracciones, tarifas, ICE
porcentual y específico, IRBPNR, NC totales y sucesivas 0.333333/0.335, históricos) y
`SriTaxCalculatorDeclarationTests`; `ERP.Domain.Tests` Sales/Common/Purchases 640/640; `ERP.Application.Tests`
Sales/ElectronicDocuments/Ride/Purchases/Communications 1530/1530; `ERP.Infrastructure.Tests` ElectronicDocuments/
SRI/Communications sobre PostgreSQL 284/284; `ERP.API.Tests` RIDE/ElectronicDocuments/Devoluciones 65/65;
`ERP.Architecture.Tests` 173/173; build `ERP.slnx` 0 errores; sin cambios de modelo EF; `npm run architecture:check`
199/199; `check-architecture-guardrails.ps1 -SkipFrontendChunk` OK; `git diff --check` y validación documental OK. **Devoluciones (corrección estructural autorizada
2026-11-30):** nueva columna `sales_return_details.taxable_base` numeric(18,2) en la baseline única (sin migración
incremental); regla única `SriTaxCalculator.AllocatePending` (componente = r2(saldo × cantidad devuelta / cantidad
pendiente); la cantidad pendiente completa liquida el saldo exacto) sobre los importes persistidos de la factura
menos las devoluciones autorizadas; revalidación componente a componente bajo el lock al autorizar. Eliminadas la
fórmula propia de la línea devuelta y el prorrateo de ICE/IRBPNR con su `Round2`; corregida la carga de la
devolución sin sus filas de impuesto. 0.333333 × 3 → 0.33/0.34/0.33 = 1.00; 0.335 × 3 → 1.01; dos líneas de 0.10 →
IVA 0.03; 2.4348 → 2.80. Detalle y diferencia N5 documentada en
[ADR-053 §15](docs/decisions/ADR-053-sales-fiscal-calculation-engine.md#15-devoluciones-corrección-estructural-y-regla-única-de-asignación-2026-12-01).
Sin XML, RIDE, Contabilidad ni frontend; `erp_zh_dev` no reconstruida (pendiente de decisión del propietario).
**Validación local Devoluciones (2026-12-01):** `ERP.Domain.Tests` Sales/Common/Purchases 631/631 (nuevas
`SriTaxCalculatorAllocatePendingTests` y `SalesReturnDetailTests` reescrita: contraejemplos, descuento, fracciones,
tarifas, ICE porcentual y específico, IRBPNR); `ERP.Application.Tests` Sales/Purchases/Communications 1016/1016
(saldo pendiente, línea repetida, cambio de saldo bajo lock, concurrencia real); `ERP.Infrastructure.Tests` sobre
PostgreSQL 16 efímero 272/272 + `SalesReturnRepositoryTests` 10/10 (base persistida, liquidación exacta, fixture
histórico controlado); `ERP.API.Tests` devoluciones 47/47 (nuevo escenario 1.5 × 0.67 → 0.34/0.34/0.33, total
1.16) y Ventas + anticipos + idempotencia + Caja 217/217; `ERP.Architecture.Tests` 173/173; `dotnet ef migrations
has-pending-model-changes` sin cambios; `npm run architecture:check` 199/199 y 0 violaciones;
`check-architecture-guardrails.ps1 -SkipFrontendChunk` OK. Sin suite completa, sin Dashboard, sin staging ni commit.

**Etapa 1 CLOSED (2026-11-30):** CI #1262 SUCCESS sobre `b446edd7f` (incluye el correctivo CI-1261).
**Etapa 2 reorganizada por el propietario** como unidad secuencial (incompatibilidad con la conciliación DT-2 de
PEDIDOS-VENTA-V1): **2A Facturación** — `SalesInvoiceDetail.CalculateDocument` (único punto de importes, motor
`SriTaxCalculator.CalculateDocument`) en crear, editar, descuento global y emisión; eliminadas las fórmulas de
línea, las del resolutor tributario y su respaldo `?? 0m`; corregido el IRBPNR porcentual desactualizado tras el
descuento global; **2B Pedidos** — el pedido completo se calcula con el mismo motor y orden de líneas que su
borrador de factura; vista previa y DT-2 sin cambios de regla; **2C** validación conjunta. Decisiones en
[ADR-053 §14](docs/decisions/ADR-053-sales-fiscal-calculation-engine.md#14-etapa-2-decisiones-de-implementación).
Sin cambios de esquema, baseline ni datos; PEDIDOS-VENTA-V1 no se reabre funcionalmente.

**Validación local (2026-11-30):** `ERP.Domain.Tests` Sales/Common/Purchases 621/621 (nueva
`SalesInvoiceDocumentCalculationTests`: 2.4348 → 2.43 / 0.37 / 2.80; dos líneas de 0.10 → IVA 0.03, total 0.23);
`ERP.Application.Tests` Sales/Purchases/Communications 1011/1011; `ERP.Infrastructure.Tests` sobre PostgreSQL 16 efímero
269/269 (persistencia y recuperación del borrador calculado por documento; factura histórica con importes del
cálculo anterior leída sin recalcular); `ERP.API.Tests` sobre PostgreSQL Sales + idempotencia financiera 181/181
(nueva prueba pedido → vista previa → factura consolidada); `ERP.Architecture.Tests` 173/173; build `ERP.slnx`
0 errores; `npm run architecture:check` 199/199 y 0 violaciones nuevas; `check-architecture-guardrails.ps1
-SkipFrontendChunk` OK. Sin suite completa, sin Dashboard, sin staging ni commit.

**Abierto:** ADR-053 y este trabajo siguen abiertos hasta completar las etapas 2–9 y la validación fiscal; la
funcionalidad integral no está completada. Etapa 1 aprobada por el propietario y publicada en `2150c3596`;
**CI #1261 FAILURE** por `B-PREC-round-helper`, corregido en un commit posterior pendiente de CI (entrada CI-1261).
Dashboard regenerado una sola vez en cada commit con la metodología `git-tracked-v1`.

[ADR-053](docs/decisions/ADR-053-sales-fiscal-calculation-engine.md) aprobado por el propietario: criterio Eh
(precisión interna exacta, IVA consolidado por código y tarifa sobre bases exactas, un redondeo fiscal por importe
definitivo, reparto determinista). **Validación fiscal pendiente** con el flujo oficial del ERP en Pruebas.
Autorizada solo la etapa 1; etapas 2–9 y las decisiones de devoluciones, esquema de BD e históricos sin autorizar.

**Etapa 1:** `SriTaxCalculator.CalculateDocument` con `FiscalLineInput` / `FiscalDocumentResult` /
`FiscalOperationalScale` en `ERP.Domain/Common`; `Compute` reexpresado con las mismas primitivas, sin cambio de
contrato. Sin consumidores todavía: Facturación, Pedidos, Devoluciones, Application, Infrastructure, API, XML, RIDE,
Contabilidad, frontend, base de datos y baseline sin cambios.
**Consolidación autorizada:** predicado único de escala `DecimalScale.Fits` (`ERP.Domain/Common`) en los 26 puntos
del backend que lo implementaban en línea (motor, Ventas, Finanzas/anticipos, CxP, CxC, política de precisión,
plazos de crédito, carga inicial, bodegas, empaques, Compras, retenciones, asientos); mensajes, excepciones y dígitos
sin cambios. `SalesInvoicePayment.AmountDecimals` eliminado: era la escala de dinero `numeric(18,2)` que define
`FiscalPrecision.TaxAmount`. Gate nuevo `DecimalScalePredicateGuardrailTests`
([data-standards](docs/architecture/data-standards.md#backend)).

**Validación local:** `ERP.Domain.Tests` de los módulos afectados 1084/1084 (nuevas
`SriTaxCalculatorComputeCharacterizationTests`, `SriTaxCalculatorDocumentTests` en perfiles Estándar, Alta precisión
y máximo, y `DecimalScaleTests`); `ERP.Application.Tests` de los módulos afectados 2125/2125;
`ERP.API.Tests` sobre PostgreSQL efímero `SalesOperationalPrecisionHttpTests` 3/3 y `SalesOrderApiTests` /
`SalesOrderInvoicingApiTests` 41/41; `ERP.Architecture.Tests` 173/173 (nuevas `SriTaxCalculatorPurchasesBoundaryTests`
y `DecimalScalePredicateGuardrailTests`);
build `ERP.slnx` 0 errores; guardrail PowerShell `-SkipFrontendChunk` OK. Sin suite completa. Sin commit ni push.

## PEDIDOS-VENTA-V1 — versión actual (F1 + F1-B): CLOSED, CI #1259 SUCCESS (2026-11-28)

**CI #1259 SUCCESS** sobre `793039dd460b30ce3247777aa0f37be6f057c9cb` (`origin/main`: F1-B `2bdac0ab6` y la corrección de pruebas CI-1258),
confirmado por el propietario, quien autoriza expresamente el cierre (gate funcional y documental aprobado).
F1 (CI #1257) y F1-B quedan CLOSED.
SSOT funcional creada con lo implementado y validado: [sales-orders.md](docs/architecture/sales-orders.md)
(índice en [docs/architecture/README.md](docs/architecture/README.md)); conciliados FEATURES, WORK_QUEUE, ADR-049
(encabezado y §17), el plan y el índice de decisiones. Reservas, preparación, entregas, facturación parcial,
conciliación avanzada y regularización permanecen en [ROADMAP](docs/ROADMAP.md) para la siguiente versión, sin
autorización. El resultado electrónico del SRI observado en pruebas se gestiona aparte. Sin cambios de código en
este cierre. Las entradas F1-B, F1 y sus correctivos siguientes conservan la evidencia fechada.

## SALES-OPERATIONAL-PRECISION-01 — Escala operativa de cantidad y descuento en Facturación: CLOSED, CI #1260 SUCCESS (2026-11-29)

**Cierre (2026-11-29):** CI #1260 SUCCESS sobre `c191b5dd3898dd4213f55e07f0bb85e38fa48c16`, confirmado por el
propietario directamente en GitHub; cierre formal autorizado. La regeneración del Dashboard que esta entrada dejaba
pendiente se ejecutó una sola vez con el commit local de la etapa 1 de ADR-053 (entrada siguiente). Su predicado de
escala quedó consolidado después en `DecimalScale.Fits` sin cambio de contrato. Evidencia original debajo.

Correctivo independiente de Órdenes de Venta (F1-B) y de CI #1258, autorizado por el propietario. Defecto
confirmado: la factura (crear/editar borrador y descuento global) aceptaba cantidades y porcentajes con más
decimales que `CompanyPrecisionPolicy`; PostgreSQL los redondeaba en silencio a su escala técnica y
`QuantityInBaseUom` quedaba desalineada de `Quantity`. Regla vigente:
[data-standards.md § Precisión numérica](docs/architecture/data-standards.md#estándar-de-precisión-numérica)
(cálculo, comparación y validación con la misma precisión de la política).

**Implementación:** `SalesLineCommercialRules.QuantityScaleError` / `PercentageScaleError` (única regla, decimales
solo desde `QuantityDecimals` / `PercentageDecimals` de la política; se rechaza, no se redondea), usadas por
`SalesLineBuilder` (crear y editar borrador), `ApplySalesDiscountHandler` (descuento global) y
`SalesOrderLineBuilder` (reemplaza su comprobación inline; mismos mensajes). Rechazo con `VALIDATION_ERROR`
(HTTP 422). Sin cambios en precio unitario, frontend, base de datos/baseline, precisión fiscal, IVA, Pricing,
costeo, Kardex, Contabilidad, SRI ni documentos existentes (no se recalculan). Las facturas con origen en pedido
conservan el bloqueo comercial de sus guards (`CommercialDataLocked`) antes de la validación de escala.

**Cambio de contrato en pruebas:** `Cantidad_base_de_la_linea_*` (CreateSalesDraftHandlerTests) enviaban
1.1234567 y esperaban aceptación; ahora usan cantidades dentro de escala y el rechazo queda cubierto por pruebas
nuevas. Un borrador ya guardado con decimales de más se rechazará al volver a guardarse hasta corregirlo.

**Validación local:** Application focalizadas 156/156 (perfiles Estándar, Alta precisión y Personalizado; crear,
editar, descuento global, guard de pedido); API sobre PostgreSQL 16 efímero (Testcontainers) 29/29
(`SalesOperationalPrecisionHttpTests` nueva, `SalesOrderInvoicingApiTests`, `SalesOrderApiTests` precisión,
`SalesPreferencesIntegrityHttpTests`); `ERP.Architecture.Tests` 158/158; guardrail PowerShell
`-SkipFrontendChunk` PASS. Sin suite completa.

**Gate final del propietario (2026-11-28; evidencia histórica):** implementación aprobada con dos condiciones, completadas:
(1) prueba `Cantidad_base_con_factor_fraccionario_se_redondea_a_quantityDecimals` (Estándar 1.2345 × 1.333333 →
`QuantityInBaseUom` 1.6460; Alta precisión 1.234567 × 1.33333333 → 1.646089; `Quantity` y `ConversionFactor`
exactos), sin cambiar el código de conversión; (2) documentación OpenAPI del 422 de `apply-discount` en
`SalesController.cs` con el rechazo por precisión (sin cambios de rutas, firmas, permisos ni comportamiento).
Correctivo independiente de PEDIDOS-VENTA-V1: pendiente staging, commit y **su propio CI**; no CLOSED.
Gate final local: Application 118/118 (incluida la prueba nueva), API `OpenApiContractTests` +
`ApiErrorContractTests` + `SalesOperationalPrecisionHttpTests` 369/369 sobre PostgreSQL 16 efímero; documentación
(`run-all.mjs --only documentation`) PASS; `git diff --check` limpio. Dashboard: el pipeline consume `backend/src`
(`*.cs` versionados) y el conteo de `docs/**/*.md`; ambos cambian, por lo que requiere regeneración tras el commit
(no ejecutada, fuera de autorización); `source-population` 8/8 y `validate-dashboard` 6/6 PASS.

## CI-1258 — carrera en prueba de anulación/devolución: CLOSED, CI #1259 SUCCESS (2026-11-28)

Diagnóstico independiente sobre `2bdac0ab612f33bd295e6fefbddf6337d6aa2496`, autorizado por el propietario;
sin cambios de producto ni reapertura de Facturación, anulación, devoluciones o CxC.
Relacionado con la misma prueba fallida en CI #1201/#1163; esos runs conservan su resultado histórico.
La expectativa incondicional de 201 al crear el Draft era incorrecta: la prueba iniciaba primero la anulación
y esta podía confirmar antes de la lectura del estado de factura por la creación. Contrato vigente sin cambios:
[backend.md](docs/architecture/backend.md#revertir-una-venta-un-solo-camino-por-factura-zh-sales-cancel-authorized-return-rule-01).

**Evidencia local PostgreSQL 16 efímero (`postgres:16-alpine`, Testcontainers, base `erp_test`):**
la clase original pasó 11/11 sin forzar orden; al esperar la anulación antes de invocar el helper original,
la prueba falló determinísticamente en la aserción de la línea 242 con HTTP 422 `VALIDATION_ERROR`,
«Solo se pueden devolver facturas autorizadas.» (mismo fallo reportado en CI #1258: 2235/2236).
TRX locales en `.local/ci1258/ci1258-before.trx` y `ci1258-repro.trx`.

**Inventario de código:** solo `backend/src/ERP.API.Tests/Integration/SalesCancelCollectionConcurrencyTests.cs`.
El Draft se prepara antes de la carrera entre autorización y anulación; se exigen códigos y efectos exactos
del ganador/perdedor. Cobertura adicional: creación tras anulación sin Draft residual y ambos órdenes de lock
de factura para crédito CxC (tres rondas por orden, esperas observadas en PostgreSQL, timeout y replay del perdedor).
Se comprueban factura, devolución, cuotas/saldo CxC, cantidad/valor de inventario, NC, asignaciones, ausencia de
reembolso de caja, asientos balanceados, obligaciones contabilizadas y estabilidad del outbox ante rechazos.

**Validación final local:** 33/33 PASS, sin omitidas: `SalesCancelCollectionConcurrencyTests` 14/14,
`SalesReturnInvoiceStateConcurrencyTests` 8/8 y `SalesCancelAuthorizedReturnRuleTests` 11/11
(`.local/ci1258/ci1258-final.trx`). Ambos órdenes forzados pasan sus tres rondas y el replay del perdedor,
sin deadlocks ni efectos parciales observados. `architecture:check` 199/199, ratchet 0 violaciones nuevas;
guardrail PowerShell `-SkipFrontendChunk` PASS. Sin ejecutar las 2236 pruebas de API.
**Gate del propietario confirmado PASS: 33/33, sin omitidas.** Correctivo aprobado y commit local
autorizado exclusivamente para la prueba y estos documentos, condicionado a los controles de staging.
Pendiente CI SUCCESS; no CLOSED. F1-B permanece pendiente de CI SUCCESS. Sin autorización de push.
**Actualización 2026-11-28:** publicada en `793039dd460b30ce3247777aa0f37be6f057c9cb`; **CI #1259 SUCCESS**, confirmado por el propietario.
**CLOSED** por autorización expresa del propietario.
Trabajos `SALES-OPERATIONAL-PRECISION-01` y `SALES-PRICE-TAX-ROUNDING-CONSISTENCY-01` separados y sin tocar.
Árbol limpio al inicio; sin operaciones sobre la base de desarrollo ni regeneración de Dashboard.

## PEDIDOS-VENTA-V1 F1-B — Pedido → Factura: CLOSED, CI #1259 SUCCESS (2026-11-28)

Alcance simplificado por decisión del propietario: reservas, preparación, entregas y conciliación avanzada pasan a la
siguiente versión con su diseño conservado
([ADR-049 §17](docs/decisions/ADR-049-sales-order-v1-architecture.md#17-alcance-simplificado-de-la-versión-actual-28112026)).
Autorizada con las rutas del [plan §0.1](docs/agent/PEDIDOS-VENTA-V1-IMPLEMENTATION-PLAN-01.md#01-alcance-vigente-de-la-versión-actual-28112026)
sobre `a5c27a3dd`. **Aceptación operativa del propietario registrada (evidencia abajo); pendiente de commit, push y CI.**
No se declara el cierre formal antes de CI SUCCESS.

**Alcance completado:** pedido comercial (F1); stock informativo por bodega y presentación; facturación completa
mediante el proceso oficial; protección comercial; prevención de duplicados; liberación documental; trazabilidad;
confirmación explícita; paridad informativa de líneas; estado operativo único; filtros en servidor; historial de
facturación; SALES-POS-RESPONSIVE-01. El diseño de reservas se conserva para la siguiente versión.

- **Stock:** existencia disponible (existencia menos reservado) por línea en su bodega y presentación, redondeada hacia
  abajo, con la equivalencia en unidad base; se actualiza al cambiar bodega o presentación. Informativa: no bloquea el
  guardado. Un servicio no la muestra; un fallo se informa como «no disponible», nunca como cero.
- **Factura desde el pedido:** «Facturar pedido» (permisos `sales.orders.invoice` y `sales.create`) crea con el
  borrador oficial de Facturación el pedido completo (cliente, ítems, presentaciones, cantidades, precios, descuentos,
  bodegas, condición de pago y observaciones) y lo abre en `/sales?invoiceId=`. Facturación calcula impuestos, valida y
  emite como siempre; el pedido no genera inventario, caja, cartera, contabilidad ni comprobantes. Si los valores
  vigentes difieren de los del pedido se muestran y se exige confirmar (DT-2); el pedido no se reescribe.
- **Experiencia operativa (decisión del propietario, 28/11/2026):** sin diferencias, el borrador se crea solo tras
  confirmar en el diálogo oficial «Facturar pedido» (número y total; «Cancelar»/«Continuar»); con diferencias, su
  diálogo es la única confirmación. Cancelar, cerrar o Escape no generan documentos. Indicadores derivados del estado
  real, sin estados nuevos: «Sin facturar» → «Facturar pedido»; «Facturación en proceso» → «Continuar facturación»
  (abre solo el borrador vinculado) y «Liberar factura»; «Facturado» con el número oficial → «Ver factura». En
  Facturación el origen es compacto: «Origen: PED-… · Ver pedido». Motivo: el propietario no reconoció como intencional
  el borrador DRAFT-a13fc2c7, creado por un solo clic sin confirmación (registro HTTP y auditoría: comparación y
  creación desde la pestaña del pedido; abrir, guardar y consultar no generan facturas, acreditado con pruebas). Sin
  cambios en backend, base ni baseline.
- **Paridad informativa de líneas (28/11/2026):** la factura desde pedido se dibujaba en modo «factura emitida»
  («Stock actual no consultado»); además, todo borrador reabierto —también el directo, defecto previo— perdía
  existencias y tipo de precio, presentes solo en líneas recién agregadas (los snapshots en base son idénticos entre
  ambos orígenes). Ahora un borrador reabierto, de cualquier origen, consulta existencias con la consulta oficial por
  ítem ya usada al cambiar de bodega (helper único en `useSalesPage.ts`, una consulta por línea) y muestra el precio de
  lista guardado con su tipo (PVP/lista); la factura desde pedido solo difiere en sus controles comerciales
  deshabilitados. No cambian precios pactados, impuestos ni reglas: el bloqueo preventivo por existencias se aplica al
  reabrir solo cuando la consulta prueba la política (sin disponible y sin venta permitida); en otro caso decide la
  autorización del backend, como antes. Rutas protegidas autorizadas por el propietario: `useSalesPage.ts` y
  `SalesInvoiceLineGridRow.tsx` (además de `SalesInvoiceLinesGrid.tsx`, ruta F1-B).
- **Aceptación operativa observada por el propietario (28/11/2026, API real de desarrollo):** PED-00000001 facturado
  en 001-001-000000001, total $2.79, cobro en efectivo; existencias 10 → 9. Es la **confirmación interna de la venta en
  el ERP** («Confirmada»). El resultado electrónico del SRI es independiente: el rechazo observado en el ambiente de
  pruebas del SRI se gestiona aparte y no forma parte de F1-B ni de esta aceptación.
- **Consolidación visual (28/11/2026):** un único estado operativo derivado y no persistido —Sin facturar,
  Facturación en proceso, Facturado, Cancelado— en listado, filtro y detalle (factura anulada = Sin facturar; un
  borrador nunca es Facturado). Fuente única: `SalesOrderOperationalStates` (dominio), devuelto por el
  servidor como `billing.operationalState`; la interfaz solo lo presenta. El filtro se aplica en servidor sobre todo el conjunto: el parámetro `status` de
  `GET /sales/orders` se reemplazó por `state` (ampliación de contrato autorizada; sin cambios de base). El detalle
  prioriza la factura vigente (número, estado interno «Borrador»/«Confirmada» con la presentación oficial de
  Facturación, «Continuar facturación» o «Ver factura») y separa el historial de borradores liberados y facturas
  anuladas, con sus motivos y referencias.
- **Protección:** con origen en un pedido, Facturación rechaza por API cambios de cliente, ítems, descripciones,
  cantidades, presentaciones, precios, descuentos, bodegas, código de IVA y condición de pago, y el descuento global
  (`SALES_INVOICE_COMMERCIAL_DATA_LOCKED`); se completan pagos, cronograma y fecha de emisión. La pantalla muestra el
  origen, el acceso al pedido y las líneas sin edición. Las ventas directas no cambian. Ningún handler de Facturación se
  modificó: tres controles previos registrados en `Application/DependencyInjection.cs`.
- **Trazabilidad:** `sales_order_invoice_links` con historial de vínculos (vigente, liberado, anulado), actor, fecha y
  motivo; el pedido muestra la factura, su estado real y su referencia, y el historial registra creación y liberación.
  Un borrador nunca figura como facturado.
- **Duplicados:** bloqueo del pedido, índice único de vínculo vigente y transacción única; un rechazo no deja factura
  ni vínculo.
- **Liberación y anulación:** liberar (permiso `sales.orders.selection.release`, motivo) solo con la factura en
  borrador; es irreversible y ese borrador ya no se modifica ni se autoriza. Anulada la factura, el pedido puede
  volver a facturarse manualmente. Con factura vigente el pedido no se edita ni se cancela; con una factura autorizada
  en su historial no se cancela.
- **Concurrencia liberación–autorización:** exclusión por factura (candado de PostgreSQL) mantenida durante toda la
  autorización. Acreditado en PostgreSQL real: con la liberación primero la autorización se rechaza sin efectos ni
  consumo de secuencial; con la autorización primero la liberación se rechaza; la liberación espera mientras la
  autorización está en curso; en carreras alternadas gana exactamente una (ambos desenlaces observados). Al quitar la
  exclusión, cuatro de esas pruebas fallan. El rechazo ocurre antes del secuencial: no hay consumo por esta carrera.
- **Esquema:** una tabla en la baseline única; en PostgreSQL 16 desechable: aplicación, reversión, reaplicación,
  catálogo idéntico, una migración y modelo sin cambios; 208 → 209 tablas sin cambios en objetos previos.
- **Límites:** la carga es completa (sin facturación parcial); facturar exige turno de caja abierto, como cualquier
  factura, y el borrador queda en el turno de quien lo genera; si las reglas comerciales vigentes rechazan el pedido,
  se corrige en el pedido; el resultado electrónico del SRI es independiente y se gestiona aparte; sin reservas,
  preparación ni entregas (siguiente versión).

## SALES-POS-RESPONSIVE-01 — Recorte de Facturación en móvil: CORREGIDO, incluido en la entrega F1-B (2026-11-28)

Defecto preexistente de Facturación (presente en `f37013d6`, regla responsive de 5990ee502), funcionalmente
independiente de F1-B; corrección autorizada por el propietario solo en `frontend/src/modules/sales/styles/sales-invoice.css`
(bloque `@media (max-width: 768px)`). A 390/320 px la columna única `1fr` no bajaba de 396 px y `.sf-layout`
(`overflow: hidden`) recortaba cabecera, cliente, buscador, bodega y «Emitir»; las filas comprimibles recortaban
además el cobro y montaban la barra inferior sobre el contenido. Ahora: columna `minmax(0, 1fr)`, regiones con alto
natural y `.sf-layout` como contenedor de desplazamiento vertical, barra inferior fija abajo con acciones que se
reparten en filas, contexto de la cabecera en su propia fila y detalle de líneas con desplazamiento interno.
Verificado con API simulada, factura directa y factura desde pedido (incluida una de 12 líneas), a 320×568, 320×800,
390×667, 390×844, 768×1024, 1024×768 y 1440×900: sin desborde de página ni de regiones, todos los controles visibles y sin
cubrir, barra inferior fija. A 1024 y 1440 la geometría es idéntica a `f37013d6`. Pendiente de CI con F1-B.

## Correctivo F1 — CI #1256: colisión de nombres del correlativo de Pedidos (2026-11-28)

BUG REAL reproducido sobre `a5c27a3dd8aefa753718bd7d029d6c7822764d60`: SEQ-GATE-01 y SEQ-GATE-02
detectaban los nombres de la secuencia comercial independiente como si fueran numeración documental protegida.
Correctivo aislado de F1-B: `NextOrderNumber` y `CaptureNextOrderNumber`, con mapeo a `current_seq`;
sin cambios funcionales, fiscales, de lock, transacción ni esquema. Baseline única conservada.
Pruebas del agente: gates documentales y persistencia PostgreSQL de Pedidos 29/29; formato PED 1/1;
API focal de numeración, concurrencia e idempotencia 5/5; guardrails de capas, dependencias, aislamiento
y documentación PASS. Correctivo aprobado por el propietario y publicado en
`f37013d6f9cc782a6f6c48634163ad1317db12d3`; **CI #1257 SUCCESS**, confirmado por el propietario.
F1 CLOSED por autorización expresa del propietario; F1-B aceptada operativamente, pendiente de CI.

## PEDIDOS-VENTA-V1 F1 — Orden de Pedido en borrador: CLOSED, CI #1257 SUCCESS (2026-11-28)

Autorizada por el propietario el 2026-11-27 sobre `694cd75dc88baa1ebe2969652f61fb86f27bc1c6`
([inventario](docs/agent/PEDIDOS-VENTA-V1-IMPLEMENTATION-PLAN-01.md#71-f1-autorizada-alcance-inventario-y-límites),
[decisiones](docs/decisions/ADR-049-sales-order-v1-architecture.md#16-registro-de-f0-y-f1-27112026)). **Aceptada por el
propietario (técnica, visual y operativa, con la ampliación tributaria) en el gate definitivo del 2026-11-28, con commit
local autorizado. Publicada con el correctivo `f37013d6f9cc782a6f6c48634163ad1317db12d3` y CI #1257 SUCCESS,
confirmado por el propietario, quien autoriza el cierre formal de F1. F1 CLOSED; F1-B sigue implementada localmente,
pendiente de aceptación operativa; PEDIDOS-VENTA-V1 no está completo.**
F2–F9 no autorizadas. La SSOT funcional en `docs/architecture/` corresponde a F9. F0 cuenta solo como verificación
estática.

- **Prueba operativa del propietario (2026-11-28)**, con las pantallas del ERP y la API real de desarrollo, PED-00000001:

  | Paso | Subtotal | Descuento | Base imponible | IVA | Total |
  |---|---:|---:|---:|---:|---:|
  | Creación con dos líneas | $24.00 | $0.60 | — | $3.51 | $26.91 |
  | Edición: se incorpora una tercera línea | $36.00 | $0.60 | $35.40 | $5.31 | $40.71 |

  Cancelación satisfactoria: se conservan las tres líneas y sus valores; el historial muestra creación, edición y
  cancelación con actor, fecha y motivo; cancelado, desaparecen las acciones de edición y cancelación.
- **No acreditado por la prueba manual:** ICE, IRBPNR y demás escenarios tributarios especiales, concurrencia y
  aislamiento cuentan solo con evidencia automatizada.

- **Ampliación tributaria (2026-11-27, DT-1 a DT-5):** «Total con impuestos (referencial)» en alta, edición, listado,
  detalle e historial, con subtotal, descuento, base por tarifa, IVA, ICE porcentual y específico e IRBPNR. Calcula solo
  el backend (`POST /api/v1/sales/orders/calculate`, sin guardar ni numerar) con el resolutor extraído del borrador de
  factura, compartido sin cambiar su comportamiento; impuestos guardados por línea y sin recálculo al consultar o
  cancelar. La pantalla descarta respuestas atrasadas y no permite guardar un cálculo en curso o rechazado
  ([decisiones](docs/decisions/ADR-049-sales-order-v1-architecture.md#164-ampliación-tributaria-de-f1-27112026)).
- **Entregado:** crear, editar, cancelar con motivo, listar, ver e historial de pedidos en Borrador de la sucursal activa;
  número `PED-00000001` por tenant y empresa; idempotencia del alta por `clientRequestId`; versión de fila en edición y
  cancelación; precio y descuento validados al guardar con las reglas de Ventas; búsqueda de ítems propia sin costos;
  permisos `sales.orders.view/create/update` sin concesiones automáticas; menú «Gestión de Ventas» y pantallas es/en.
  Sin reservas, Kardex, factura, CxC, Caja ni contabilidad.
- **Esquema:** tablas del pedido en la baseline única, incluida `sales_order_line_taxes` y las columnas de importes de
  línea (reemplazan `ice_code`). En PostgreSQL 16 desechable: aplicación, reversión, reaplicación, esquema idéntico, una
  sola migración y modelo sin cambios pendientes; 207 → 208 tablas, sin diferencias fuera del pedido ni en datos semilla.
- **Verificación sobre el código final (agente), focalizada y sin suite completa:** API (Pedidos, contratos OpenAPI,
  errores y regresiones HTTP de devoluciones, anulaciones, autorización, preferencias y bodegas) 490/490, con paridad
  línea a línea pedido–borrador de factura; Domain (Ventas, Kernel, impuestos) 434/434; Application (Ventas e impuestos
  especiales) 435/435; Architecture 158/158; Infrastructure focalizada 276/277, con un fallo por conexión anulada por
  Docker en Empleados cuya clase, junto con Pedidos y SQL crudo, pasó al repetirse (72/72); frontend afectado 121/121;
  `tsc -b`, lint (0 errores), build, `architecture:check`, guardrail PowerShell, Stack Audit y `git diff --check`.
- **Alineación funcional previa al gate (2026-11-27):** el propietario aceptó técnicamente dominio, persistencia,
  numeración, baseline y reglas compartidas, sin autorizar todavía el commit. Ajustes: buscar ítems y consultar precios
  con `sales.orders.create` **o** `sales.orders.update`; el formulario muestra cliente, condición de pago y bodegas ya
  registrados aunque falten permisos de esos catálogos; la presentación de una línea guardada en Borrador se cambia sin
  cambiar su identidad; una consulta fallida de precios o de ICE rechaza el guardado; el total en pantalla usa la misma
  base y redondeo de la factura. Sin cambio de esquema.
- **Contratos confirmados:** total = suma de líneas (base `cantidad × precio − descuento` más impuestos), precios sin
  impuestos; condición de pago por ADR-033; cancelar es terminal sin idempotencia propia: repetir con la versión anterior
  responde 409 y una nueva intención con la versión vigente, 422 `SALES_ORDER_INVALID_STATE`.
- **Base de desarrollo:** el agente no la modificó ni la recreó. Su lectura del 2026-11-27 encontró el esquema anterior a
  la ampliación; es anterior a la prueba operativa del 2026-11-28 y el agente no la repitió. Una base creada antes de la
  ampliación exige recreación autorizada por el propietario (DT-5).
- **Revisión visual (API simulada; capturas tributarias con importes ilustrativos):** listado, alta, selección de cliente y de ítems, edición de cantidades y
  presentaciones, detalle, historial y cancelación en escritorio, laptop y móvil, sin desborde horizontal del documento.
  En móvil las tablas y el buscador de ítems compartido con Ventas se desplazan dentro de su contenedor. Esa revisión
  del agente no acredita API ni datos reales; la prueba real es la del propietario.
- **Límites:** buscar o cambiar el cliente, elegir otra condición de pago u otra bodega exige los permisos propios de
  esas API, que Pedidos no concede; sin ellos no se puede completar un alta; la condición de pago es obligatoria en
  pantalla; la idempotencia cubre el alta; el detalle y la edición requieren además `sales.orders.view` para acceder desde
  el menú.
- **Verificación operativa previa del propietario (2026-11-27, anterior a la ampliación tributaria):** PED-00000001 creado en Borrador; líneas $19.00 (con 5 % de
  descuento) y $20.00, total referencial sin impuestos $39.00, consistente en formulario, listado y detalle.
- **Consolidación visual (2026-11-27; aceptada el 2026-11-28; cifras de verificación de esa entrega):** cabecera compacta; líneas en
  grilla editable desde 961 px y en tarjeta en pantallas menores, con un solo estado de formulario; observación de línea
  bajo demanda; barra de acciones oficial fija (`.pg-actions-bar` con `.shell-sticky-context`); resumen del detalle como
  en Anticipos; anchos y filtros del listado; la presentación muestra el nombre configurado. Sin cambios de backend,
  contratos, cálculos ni permisos. Verificado: frontend afectado 119/119, `tsc -b`, lint (0 errores), build,
  `architecture:check`, guardrail PowerShell, Stack Audit y `git diff --check`; revisión con API simulada en 1440, 1024,
  768, 390 y 320 px, con 1, 5 y 30 líneas. Backend y baseline no se repitieron.
- **Límite visual:** sin presentación configurada, o en un pedido cancelado, se muestra el código de unidad registrado
  (p. ej. `19`, «Unidad» en el catálogo SRI): su nombre exige ampliar el contrato o un permiso de catálogo.
- **Límite tributario:** los códigos de ICE específico sin valor unitario en el catálogo calculan 0.00, igual que la
  factura; la base de IVA mostrada es la de la línea (el IVA se calcula sobre base más ICE, como en la factura). El
  catálogo solo distingue activo o inactivo (sin vigencia por fechas). La comparación y confirmación de diferencias al
  facturar (DT-2) corresponde a F5/F6 y no está implementada.
- **Dashboard:** regenerado en el gate con la metodología `git-tracked-v1`; la matriz V1 se mantiene en Global 75/75,
  Core 43/43 y Employees 5/5. Pedidos figura en el
  [registro funcional](docs/ProgressDashboard/data/functional-v1-source.json) como ampliación fuera de V1 (`future`).
- **Contexto:** el cierre formal de Anticipos (CI #1255 SUCCESS) se integra documentalmente en el mismo gate, sin commit
  propio.

## CUSTOMER-ADVANCES-V1 CA-F6 — Pantallas, navegación y permisos — CLOSED; CUSTOMER-ADVANCES-V1 CLOSED (CI #1255 SUCCESS, 2026-11-27)

Alcance ERP V1.1 ([ADR-052](docs/decisions/ADR-052-customer-advances-v1-architecture.md) ACCEPTED). Autorizada por el
propietario el 2026-11-27, con sus ajustes tras CI #1254 SUCCESS, sobre
`21ad867f63e632f0d437af84f9078b7f3ca1cc4e`. **Implementación aceptada técnicamente por el propietario en el gate
definitivo del 2026-11-27**. Publicada en `694cd75dc88baa1ebe2969652f61fb86f27bc1c6`;
[CI #1255 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/46076434736), verificado por el propietario
directamente en GitHub. **El propietario declaró el cierre formal de CA-F6 y de CUSTOMER-ADVANCES-V1 el 2026-11-27**
(CA-F1 a CA-F5 ya CLOSED). No cuenta en la matriz funcional V1. Contrato vigente:
[customer-advances.md](docs/architecture/customer-advances.md#11-pantallas). La evidencia siguiente es la del gate.

- **Entregado:** listado, registro, detalle e historial, aplicación (desde el anticipo y desde CxC), devolución, reversas,
  anulación, menú y permisos asignables desde perfiles; textos es/en. Sin cambio de esquema.
- **Consulta de CxC:** filtro opcional `customerId` ([contrato](docs/architecture/receivables.md#consulta-de-cxc)), única
  ampliación de contrato; CxC paginadas bajo demanda y aviso explícito cuando falta el permiso de un selector
  ([matriz](docs/architecture/customer-advances.md#permisos-por-operación)).
- **Navegación:** la categoría «Cuentas por cobrar» se ve también con `finance.view`; pantalla de Anticipos con cuatro
  acciones asignables y dos etiquetas en el catálogo de permisos. Sin concesiones automáticas ni cambios en la
  autorización de las API.
- **Presentación:** ajustes de formularios, detalle, listado e historial; listado de CxC en 7 columnas con menú de
  acciones y disposición para pantallas reducidas
  ([contrato](docs/architecture/frontend.md#listado-de-cuentas-por-cobrar)); textos del listado y estado de cobros por
  i18n; retorno de foco con el hook compartido `hooks/useReturnFocusAfterDialog` (trasladado desde MasterData sin cambios).
- **Terminología monetaria (todo el ERP):** «Importe» pasa a «Monto» en los textos visibles de frontend y backend, con
  etiquetas según el contexto en Anticipos ([regla](docs/architecture/frontend.md#i18n)). Solo texto: sin cambios de
  identificadores, contratos, códigos de error, reglas ni formatos del SRI.
- **Prueba operativa del propietario (2026-11-27)**, mediante las pantallas del ERP y la API real de desarrollo, ciclo
  bancario con evidencia declarativa de prueba (no hubo transferencias bancarias reales):

  | Operación | Monto | Saldo del anticipo |
  |---|---:|---:|
  | Recepción | $100.00 | $100.00 |
  | Aplicación a cuota de CxC | $8.63 | $91.37 |
  | Devolución | $20.00 | $71.37 |
  | Reversión de la devolución | $20.00 | $91.37 |
  | Reversión de la aplicación | $8.63 | $100.00 |
  | Reversión del ingreso | $100.00 | $0.00 |

  Resultado: anticipo anulado; saldo disponible, pasivo por anticipos y saldo bancario contable $0.00; CxC restaurada
  $17.25; ingresos por ventas $15.00; IVA $2.25; Debe y Haber $274.51 cada uno; Balance General $17.25; diferencia
  contable $0.00. Siete asientos contabilizados verificados, incluidos el de la venta y las tres compensaciones.
- **No ejecutado manualmente:** efectivo, anulación administrativa y perfiles restringidos; cuentan solo con pruebas
  automatizadas o de integración.
- **Verificación local (agente), sin omitidas:** frontend de Finance, rutas, accesos e i18n 338/338 (API simulada); lint
  (0 errores), `tsc -b`, build y `architecture:check`; API de anticipos, CxC, permisos, navegación y snapshots 384/384
  (HTTP y PostgreSQL); contrato OpenAPI 122/122 en la repetición completa; carga inicial de CxC 28/28; Application
  accesos y CxC 305/305; Domain Kernel 54/54; Architecture 158/158; guardrail PowerShell, Stack Audit, ratchet y
  documentación.
- **Verificación posterior (agente), focalizada:** tras la terminología, frontend de los módulos afectados 2079/2079,
  Domain 417/417 y Application 732/732 (filtro Compras y Contabilidad) y Architecture 158/158; tras la alineación final,
  Finance, rutas, i18n y listado de Clientes 191/191, `tsc -b`, lint, build y guardrails. La validación integral
  corresponde al CI.
- **Fallos sin causa determinada:** la primera ejecución completa de OpenAPI dio 121/122 (un caso de
  `expenses/documents/{id}/cancel`, sin mensaje capturado; su grupo 57/57 y la repetición completa 122/122). En una
  ejecución de la selección de CxC falló 1 de 338 sin quedar identificado; 11 repeticiones y la final pasaron completas.
  Sin cambios para corregirlos.
- **Dashboard:** regenerado en el gate con la metodología `git-tracked-v1`; la matriz V1 se mantiene en Global 75/75,
  Core 43/43 y Employees 5/5. Anticipos figura en el
  [registro funcional](docs/ProgressDashboard/data/functional-v1-source.json) como ampliación fuera de V1 (`future`).
- **Límites:** los selectores exigen los permisos de sus propias API (cliente, bancos, cajas y CxC); el contrato no entrega
  nombres de usuario ni de documento en los movimientos (el número se resuelve con las CxC cargadas); el parámetro
  `search` de la consulta de CxC no filtra (preexistente); tras una operación que recarga el listado de CxC el foco no
  vuelve a la fila; el resto del modal de anulación de cobros sigue en español fijo y las insignias de estado del listado
  llegan en español desde el backend; las capturas de la revisión visual usan API simulada.

## CUSTOMER-ADVANCES-V1 CA-F5 — Devolución, reversas y anulación — CLOSED (CI #1254 SUCCESS, 2026-11-27)

Autorizada y aprobada técnicamente por el propietario el 2026-11-27. Publicada en
`21ad867f63e632f0d437af84f9078b7f3ca1cc4e`; CI #1254 SUCCESS confirmado por el propietario. Entregó las
operaciones sin pantallas ni permisos asignables (CA-F6). Contrato vigente:
[customer-advances.md](docs/architecture/customer-advances.md).

- **Entregado:** devolución parcial o total (efectivo o transferencia), reversa de una devolución no ejecutada, reversa
  íntegra del ingreso y anulación administrativa; el detalle expone `refundTransactions`. Sin cambio de esquema, Caja,
  Contabilidad ni Kernel.
- **Cambios sobre lo anterior:** registro y devolución comparten las reglas de medio, destino y turno.
- **Defecto de prueba corregido (de CA-F4):** las pruebas de API del registro usaban la fecha UTC como fecha del anticipo y
  habrían fallado entre las 00:00 y las 05:00 UTC; ahora usan el día de la empresa.
- **Límites:** la transferencia se registra, no se ejecuta; la recuperación y la no recepción del dinero se acreditan con la
  referencia declarada; cancelar una obligación sin asiento no la bloquea un período cerrado (gate contable vigente).
- **Verificación local (agente), sin omitidas:** HTTP con PostgreSQL 16 desechable de registro y compensaciones 150/150 (95 de CA-F5),
  dentro de la selección de API de anticipos, snapshots, idempotencia financiera y permisos 306/306; contrato OpenAPI
  122/122 (inventario 545 → 549); Domain Kernel, anticipos y Caja 97/97; Application Finance, Caja, Accounting y anticipos
  523/523; Infrastructure anticipos, Caja y aislamiento 101/101; Architecture 158/158; guardrail PowerShell, Stack Audit,
  ratchet (0 violaciones nuevas) y documentación.
- **Comprobaciones finales:** fecha de evidencia entre la operación original y el día de negocio, aislamiento entre
  tenants y destinos históricos. API de registro y compensaciones 158/158; aplicación, saldo inicial y snapshots 67/67; contrato
  OpenAPI 122/122; Architecture 158/158; guardrail PowerShell, Stack Audit, ratchet y documentación.

## CUSTOMER-ADVANCES-V1 CA-F4 — Aplicación a CxC y reversa — CLOSED (CI #1253 SUCCESS, 2026-11-27)

Autorizada y aprobada por el propietario el 2026-11-27. Commit `23c899297b0371ef9cc688d1671eb478fa56aa9e`; CI #1253
SUCCESS confirmado por el propietario. Entregó aplicación y reversa, sin devolución, reversa de ingreso ni anulación
(CA-F5). Contrato vigente: [customer-advances.md](docs/architecture/customer-advances.md).

- **Entregado:** aplicación parcial o total a una o varias CxC, reversa completa de la operación, aplicaciones por CxC,
  regla compartida con cobros (TA-12) y control TA-06. Sin cambio de esquema.
- **Cambios sobre lo anterior:** el registro (CA-F3) usa el mismo camino de idempotencia que las operaciones nuevas; el
  detalle del anticipo expone `operationId` por movimiento.
- **Límites:** una CxC sin cuotas o desalineada no admite anticipos; tras una devolución de venta posterior, la aplicación
  de esa CxC no puede revertirse mientras siga desalineada (limitación existente de CxC, sin corrección autorizada). Los
  mensajes de saldo provienen de `SalesReceivable` y mencionan «cobro».
- **Cronología ([ADR-052 §17](docs/decisions/ADR-052-customer-advances-v1-architecture.md#17-precisión-posterior-cronología-de-las-aplicaciones-aprobado-2026-11-27)):**
  fecha efectiva no anterior al anticipo ni al origen contable de cada CxC (factura: emisión; saldo inicial:
  `Company.OpeningBalanceDate`) ni posterior al día de negocio. El registro tampoco admite una fecha de anticipo futura.
- **Verificación local previa al gate (agente), sin omitidas:** HTTP con PostgreSQL 16 desechable de aplicación y reversa 52/52 (prueba
  mixta de dos cuotas incluida), dentro de la selección de API de anticipos, cobros, anulación y devolución 273/273;
  contrato OpenAPI 122/122 (inventario 542 → 545); Application Finance, Payables, Sales y Accounting 803/803; Domain Kernel,
  anticipos y CxC 131/131; Infrastructure anticipos, cobros y CxC 98/98; Architecture 158/158; guardrail PowerShell, Stack
  Audit, documentación y ratchet (0 violaciones nuevas).
- **Gate (2026-11-27):** CxC de saldo inicial por el proceso oficial y reglas cronológicas. Verificación local, sin omitidas: aplicación y reversa 60/60 y saldo inicial 1/1
  dentro de la selección de API de anticipos, cobros, anulación, devolución y snapshots 288/288; contrato OpenAPI 122/122;
  Architecture 158/158; guardrail PowerShell, Stack Audit, ratchet (0 violaciones nuevas) y documentación.

- **Registro con fecha futura (gate definitivo):** API de anticipos (registro, aplicación, saldo inicial) y snapshots
  122/122; contrato OpenAPI repetido tras el último ajuste 122/122; Architecture 158/158; guardrail PowerShell, Stack Audit,
  ratchet y documentación.

## CUSTOMER-ADVANCES-V1 CA-F3 — Registro, consultas, Caja y permisos — CLOSED (CI #1252 SUCCESS, 2026-11-27)

Autorizada por el propietario el 2026-11-26 y aprobada técnicamente el 2026-11-27. Commit
`c174596d46afbc2deeb9ecc337f10402791f6818`: CI #1251 **FAILURE** por un único fallo, el snapshot OpenAPI de Companies
(tag global nuevo `CustomerAdvance`), corregido solo en el snapshot por
`0ae1cce5eef46289c675cef1eb1e7cd9166aacd5`; CI #1252 SUCCESS confirmado por el propietario. Entregó registro y consultas,
sin aplicación, devolución, reversas, anulación, pantallas ni menú. Contrato vigente:
[customer-advances.md](docs/architecture/customer-advances.md).

- **Entregado:** registro idempotente y atómico (efectivo con ingreso en el turno; transferencia contra banco), listado,
  detalle con historial, saldo por cliente y empresa, cuatro permisos en el catálogo y `CashReferenceType.CustomerAdvance = 6`.
  Sin cambio de esquema.
- **Decisiones aprobadas por el propietario (2026-11-27):** el socio de negocio es del tenant (compartido por sus empresas)
  y se exige activo con rol Cliente, con anticipo, movimientos y saldo aislados por empresa; la pertenencia de la cuenta
  contable se valida y su vigencia o imputabilidad queda en Contabilidad (obligación `Failed` reprocesable, Accounting §19);
  `GET /by-receivable/{id}` se implementa en CA-F4; la moneda es la de la empresa; sin restricciones de fecha propias: rigen
  el modo operativo y el período contable vigentes (Accounting §21).
- **Permisos:** su asignación a perfiles y la navegación son de CA-F6. Las pruebas conceden el permiso directamente en una
  base desechable: acreditan la autorización, no el flujo de administración de perfiles.
- **Base de desarrollo:** el diagnóstico del 2026-11-26 acreditó que `erp_zh_dev` usa la baseline vigente, con las cuatro
  tablas, las tres reglas y sus cuentas: es compatible y **no requiere recreación**. Su modo operativo contable está sin
  elegir (se resuelve por el flujo oficial). Ninguna base de trabajo se modificó.
- **Verificación local (agente), sin omitidas:** HTTP con PostgreSQL 16 desechable de anticipos 53/53, dentro de la
  selección financiera de API 184/184; contrato OpenAPI 122/122 (inventario 538 → 542); Domain Kernel, anticipos y Caja
  138/138; Application Finance, Payables, Caja, Accounting y Access 834/834; Infrastructure anticipos, Caja, reembolsos,
  pagos a proveedor y aislamiento 209/209; Architecture 158/158; guardrail PowerShell, Stack Audit, documentación y ratchet
  (0 violaciones nuevas).

## CUSTOMER-ADVANCES-V1 CA-F2 — Hechos contables y completitud — CLOSED (CI #1250 SUCCESS, 2026-11-27)

Autorizada y aprobada técnicamente por el propietario el 2026-11-26. Commit `97b3eccdbbd3a472e51e094279cd7befa5975964`; CI
#1250 SUCCESS confirmado por el propietario. Entregó la traducción contable sin casos de uso ni operación expuesta.
Contrato vigente: [Accounting §28](docs/architecture/accounting.md#28-anticipos-de-clientes-customer-advances-v1-ca-f2).

- **Entregado:** hechos `Finance/CustomerAdvanceReceived|Applied|Refunded`, tres reglas en el bootstrap, traductores y
  reversas por el reverso común, completitud y vigencia de sus orígenes y etiquetas es/en. Sin cambio de esquema.
- **Anulación administrativa:** su traductor solo cancela la obligación sin asiento y rechaza toda la operación si ya existe
  uno publicado (ADR-052 §6).
- **Verificación local (agente), sin omitidas:** `CustomerAdvance` Domain 30/30 y PostgreSQL 16 desechable 77/77 (24 nuevas);
  Application Accounting y anticipos 263/263; regresión PostgreSQL de Accounting, bootstrap y apertura 679/680, con el único
  fallo (conteo de reglas sembradas en una prueba de apertura) corregido y su selección repetida 105/105; contrato de permiso
  de reglas 7/7; Architecture 158/158; pantalla de reglas (Vitest), `tsc -b`, lint y `architecture:check`.
- **Pruebas anteriores ajustadas:** la clase PostgreSQL de CA-F1 ahora declara Accounting deshabilitado para su empresa y
  persiste la transacción de devolución en la prueba de bloqueo; los conteos de reglas sembradas suben en 3.
- **Empresas existentes:** configurar las tres reglas en la pantalla oficial antes de habilitar operaciones; sin backfill ni
  cambios de datos.
- **Incompatibilidad esperada de esquema:** una base que aplicó la baseline antes de CA-F1 no tiene
  `customer_advance_movements`; la completitud la consulta cuando el rango intersecta una ventana Enabled (reportes
  contables, pre-cierre y cierre) y al validar una vigencia Enabled pasada, y esas operaciones fallan. Se mantiene TA-11
  (baseline única, sin migraciones incrementales ni compatibilidad temporal). Ninguna base de trabajo se modificó; recrearla
  usa el procedimiento oficial y requiere autorización expresa posterior. No reproducido contra una base de trabajo. La base
  activa `erp_zh_dev` no está en este caso (ver CA-F3).
- **Límites:** CA-F3 a F5 deben persistir la transacción de devolución en la misma operación que su movimiento y exigir la
  fecha efectiva de la reversa igual al día del acto (TA-07). La pantalla de reglas muestra la cuenta fija de la línea que la
  caja o el banco del movimiento sustituyen, igual que en el cobro. El asiento no resuelve documento de origen.

## CUSTOMER-ADVANCES-V1 CA-F1 — Dominio, persistencia y auditoría — CLOSED (CI #1249 SUCCESS, 2026-11-26)

[ADR-052](docs/decisions/ADR-052-customer-advances-v1-architecture.md) **ACCEPTED** (TA-01 a TA-13) y CA-F1 autorizada por el
propietario el 2026-11-26 con el inventario del
[plan](docs/agent/CUSTOMER-ADVANCES-V1-IMPLEMENTATION-PLAN-01.md#ca-f1--dominio-persistencia-y-auditoría). TA-11 **RESUELTA**
(sin producción; baseline única; no autoriza eliminar bases de datos). Commit `1b37c5d72`; CI #1249 SUCCESS confirmado y
fase aceptada definitivamente por el propietario.

- **Entregado:** agregado, libro de movimientos, transacción de devolución, eventos, Entity Audit, repositorios y cuatro
  tablas `customer_advance*` en la baseline única (cambio solo aditivo; ninguna base de trabajo modificada).
- **Idempotencia (garantía de CA-F1):** el agregado rechaza reutilizar una clave y numera las líneas; la base impone único
  `(tenant, clave, línea)` y una sola línea inicial por `(tenant, clave)`, de modo que dos operaciones o dos anticipos no
  comparten clave y una operación multilínea se confirma entera o nada. El reintento (huella, respuesta original o 409) es de
  los casos de uso futuros.
- **Historial (corregido en el gate):** una sonda en PostgreSQL mostró que el contexto EF permitía borrar movimientos,
  quitarlos de la colección, borrar transacciones y auditoría, reescribir el vínculo de caja y editar la auditoría.
  `ErpDbContext.SaveChangesAsync` lo rechaza ahora solo para las entidades de anticipos.
- **Verificación local (agente):** `CustomerAdvance` Domain 30/30, Application 5/5, Infrastructure 53/53 con PostgreSQL 16
  desechable, sin omitidas; baseline y tracking de hijos 30/30; Architecture 158/158; migración arriba, abajo y arriba;
  guardrail PowerShell, Stack Audit, ratchet (0 violaciones nuevas) e inventario de `infrastructure-02`.
- **Límites:** SQL directo, `ExecuteDelete`/`ExecuteUpdate` y el `Down` de la migración no pasan por esa comprobación; un
  `INSERT` manual de una línea 2 o superior podría reutilizar una clave. La base no comprueba que el disponible sea la suma
  del libro ni que CxC, cuota, banco, caja, sucursal, turno o cliente correspondan a la empresa y operación: las validaciones
  están asignadas a CA-F3, F4 y F5 en el plan.
- **Dashboard:** regenerado antes del commit con la metodología `git-tracked-v1`; Global 75/75, Core 43/43 y Employees 5/5
  sin cambio.
- **Bases de desarrollo ya migradas:** no reciben las tablas al conservar el identificador de la baseline; recrearlas exige
  autorización expresa.

Hallazgo observado por lectura de código, no reproducido y sin acción autorizada: tras el crédito por devolución de venta,
las cuotas de CxC se reconstruyen con cobrado 0 y una reversa de cobro posterior no les devuelve saldo
([ADR-052 §8](docs/decisions/ADR-052-customer-advances-v1-architecture.md#8-aislamiento-multiempresa-e-integración-con-cxc)).

## PROJECT-CLARITY-AND-CONSISTENCY-01 — Claridad documental y Dashboard reproducible — CLOSED (gate del propietario aprobado 2026-11-26)

Autorización expresa del propietario (2026-11-26). Sin cambios de código funcional, datos del ERP, permisos,
contratos, fórmulas, umbrales, baseline, excepciones (ADR-046, ADR-047) ni guardrails. CI #1247 SUCCESS sobre `d4771bbe8`.

- **Documentos:** estados vigentes de Empleados V1 (implementado y CLOSED) y ADR-051 (ACCEPTED; Spa planificado y no
  implementado, sin condiciones declaradas cumplidas); [vocabulario de estado](docs/architecture/enforcement.md#vocabulario-de-estado);
  la cola declara actuaciones abiertas, no autorizaciones.
- **DH-006 y DH-007:** población única de fuentes versionadas, enumeración completa y detección de importaciones
  reales ([contrato](docs/ProgressDashboard/DASHBOARD-CONTRACT.md#población-de-fuentes--dh-006--dh-007-2026-11-26)).
- **DH-002:** 13 JSON legado trasladados a `tools/dashboard/archive/data/`; `roadmap.json` sigue activo.
- **Observaciones del gate (2026-11-26):** DH-002, DH-006 y DH-007 **Resueltos** con sus
  [limitaciones aceptadas](docs/ProgressDashboard/DASHBOARD-CONTRACT.md#población-de-fuentes--dh-006--dh-007-2026-11-26).
  Se conserva un solo snapshot nuevo (los de corridas intermedias, sin versionar, se apartaron fuera del
  repositorio; los 55 versionados, intactos) y el panel de tendencia advierte el cambio de método.
- **[DH-008](docs/ProgressDashboard/DASHBOARD_HEALTH.md) Resuelto:** con autorización del propietario se retiraron
  las 2 aristas técnicas obsoletas `Security → Access` y `Security → Common` (89 → 87); `Security` sigue como
  capacidad transversal en los demás datasets. `validate-dashboard.ps1` finaliza sin errores críticos (107/109);
  conserva los 2 avisos no críticos preexistentes.
- **Cierre:** gate del propietario aprobado el 2026-11-26, condicionado a DH-008. Por autorización expresa, el agente
  realiza staging y commit local, sin push, junto con OWNER-ACCEPTANCE-01. No acredita producción (**NO-GO**) ni
  reabre funcionalidades cerradas o aceptadas.

### Cómo leer los indicadores

Cada valor corresponde a su ejecución del 2026-11-26; ninguno es constante ni acredita producción (**NO-GO**).

| Indicador | Valor | Qué mide |
|---|---|---|
| Avance funcional V1 | Global 75/75, Core 43/43, Employees 5/5 | Capacidades aprobadas del registro funcional |
| Gate arquitectónico (ratchet) | PASS, 0 violaciones | Hallazgos nuevos frente al baseline |
| Architecture score, corrida completa | 33/100 | 100 − 18 advertencias de tamaño × 2 − 31 excepciones históricas |
| Architecture score, solo documentación | 69/100 | Control parcial: 100 − 31 excepciones; no es una auditoría arquitectónica |

El indicador `Architecture` del Dashboard es otro cálculo.

### Dashboard: efecto del cambio de población

Comparación entre la regeneración anterior (`disk-scan-legacy`) y la metodología `git-tracked-v1`. **Es un cambio de
qué se mide, no una mejora del ERP**; las series no son comparables entre sí.

| Indicador | Antes | Después | Causa |
|---|---|---|---|
| Seguridad: archivos / coincidencias de «secretos» | 12.540 / 196 | 5.034 / 80 | Sin `node_modules`, `dist`, `bin`, `obj` |
| Seguridad (score) | 0,8 | 30 | Misma fórmula |
| Deuda: TODO / FIXME / archivos grandes | 733 / 30 / 762 | 52 / 0 / 276 | Población |
| Calidad (score) | 6,9 | 46,2 | Misma fórmula |
| Overall | 55,49 | 69,19 | Misma fórmula; Quality Gate sigue **RED** |
| Archivos de prueba backend / frontend | 992 / 605 | 980 / 452 | Población |
| Commands / EntityConfigurations | 0 / 0 | 2.276 / 221 líneas | Enumeración completa (DH-007) |
| Dependencias prohibidas | 0 | 0 | Cobertura completa, solo directivas `using` |

## OWNER-ACCEPTANCE-01 — Aceptaciones funcionales del propietario — ACEPTADO (2026-11-26)

El propietario confirma el 2026-11-26 que las funcionalidades existentes de Ítems, Compras, Gastos XML, Clientes y
Proveedores ya fueron probadas, y que no corresponde repetir las comprobaciones históricas solo por falta de registro.

| Entrega | Estado | Evidencia técnica registrada (independiente de la aceptación) |
|---|---|---|
| Imágenes de Ítems, etapa 2 (FUNC-ITEM-IMAGE-REACTIVATION-01) | **ACEPTADA** | `bfc69e5d6`, CI #1105 SUCCESS (intento 2) |
| PURCHASES-NEW-TAB-REDESIGN-01 | **ACEPTADA** | `04619c611`, CI #1209 SUCCESS; verificación registrada con API simulada |
| EXPENSE-UI-02 | **ACEPTADA** | `00bdef910`, CI #1193 SUCCESS |
| Clientes y Proveedores (BP-CONSOLIDATION-01) | **ACEPTADA**; sigue CLOSED | `65c207e42`, CI #1205 SUCCESS; pruebas con mocks y navegador con API simulada |

La aceptación cubre las validaciones funcionales residuales de estas entregas, incluida la validación con API real que
figuraba pendiente. Es una confirmación del propietario: **no acredita pruebas automatizadas ni E2E adicionales**, y no
consta fecha, entorno ni resultado detallado de las ejecuciones. No resuelve incidencias técnicas (`Test8_D`, CI-1201
y las demás de la [cola](docs/agent/WORK_QUEUE.md)), limitaciones ni deuda registradas, ni acredita producción
(**NO-GO**). El indicador funcional V1 no cambia. Gate de este registro y de la regla de trabajo asociada
([no reapertura](docs/architecture/enforcement.md#no-reapertura-de-funcionalidades-cerradas-o-aceptadas)) **aprobado
por el propietario** (2026-11-26), con regeneración del Dashboard para actualizar las huellas de las fuentes.

## ERP-V1-DOC-CONSOLIDATION-01 — Conciliación documental V1 — CLOSED (documental; gate aprobado 2026-11-26)

Solo documentación (este archivo, [WORK_QUEUE](docs/agent/WORK_QUEUE.md),
[DASHBOARD_HEALTH](docs/ProgressDashboard/DASHBOARD_HEALTH.md), [ROADMAP](docs/ROADMAP.md), el
[diseño de subcategorías](docs/decisions/EXPENSE-SUPPLIER-SUBCATEGORIES-DESIGN-01.md) y la
[auditoría de acciones](docs/agent/UIUX-GLOBAL-ACTIONS-AUDIT-01.md)). Concilia API-DOC (F-01, F-02, F-09, F-10, F-14,
F-17, F-18, F-33, F-35), UIUX/FUNC del 05–06/11, Compras, ElectronicDocuments-04 a -07, política de precisión y el
registro del hallazgo DH-006. La conciliación no cierra pendientes ni incidencias; los únicos cierres son las
aprobaciones expresas registradas abajo. Spa V1.1 ya reflejaba la entrega de
`IEmployeeDirectory` sin integración: sin cambios; ninguna condición se declara satisfecha.

**[CI #1246 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/45873196714)** sobre `9a570829d` (publicación del Dashboard; consultado por API: 20 jobs `success`,
`publish` omitido): se retira de EMPLOYEES-V1 la regeneración pendiente.

**Cierre (2026-11-26):** gate documental aprobado por el propietario, con una única regeneración oficial del Dashboard
(`frontend/dist` apartado temporalmente y restaurado; DH-006 sigue vigente) y un commit local, sin push. Cierra solo
esta intervención documental: las aceptaciones, validaciones, incidencias y requisitos de la
[cola](docs/agent/WORK_QUEUE.md) siguen abiertos y **no acredita preparación para producción (NO-GO)**.

### Aprobaciones del propietario — 2026-11-26

Decisiones expresas sobre evidencia ya registrada: sin cambios de código, permisos, datos, contratos ni guardrails y
sin repetir pruebas.

| Entrega | Decisión | Evidencia | Límites y residuos |
|---|---|---|---|
| BP-NAV-GUARD-01 | **CLOSED**, aceptado con las limitaciones documentadas | `9761470e8`, CI #1202 SUCCESS | Excepciones: «Salir» del overlay de inactividad, shell AdminCore y finalización automática de sesión (incluida la confirmación que quede abierta). Sin E2E con API real. Siguen BP-CONSOLIDATION-01-DEBT y -E2E |
| API-DOC F-01 | **CLOSED**; aprobada la respuesta 422 ante `brandingJson` no vacío | `cba7e44d4`, CI #1181 SUCCESS | Pendiente la revisión de posibles datos históricos en `website`. **API-DOC-V1 no está CLOSED** |
| CI-1169 | **CLOSED**, corrección técnica aceptada | `7be7d3a5d`, CI #1170 SUCCESS; 30 pruebas focales; mismos conteos en LF y CRLF | Sin cambios de guardrails |
| EXPENSE-SUPPLIER-SUBCATEGORIES-01 | **CLOSED**, aprobado el cierre técnico y documental (fase 4) | `72a9afc3d`, `f99332051`, `f4a0bc483`, `e8c067146`; CI #1197 SUCCESS | No acredita E2E ni validación con API real; se conservan las limitaciones de su sección |
| SECURITY-PRECISION-POLICY-01 | **CLOSED solo el gate de la protección técnica** (PUT con `erp.companies.update`) | `03c627514`; CI #1092 SUCCESS sobre `83da017b3` | Pruebas sin HTTP ni BD; API-DOC-F-31 sigue pendiente; no cierra NAV-COVERAGE-H2 |
| UIUX-GLOBAL-ACTIONS-CLIENTS-01 | **SUPERADO POR BP-CONSOLIDATION-01** | `4ab84b0ba` (CI #1106), sustituido hasta `65c207e42` (CI #1205) | No registra aceptación visual de la interfaz original. Sigue pendiente BP-CONSOLIDATION-01-E2E |

**Perfil `DataEntry`:** el propietario confirma el 2026-11-26 que fue eliminado; la decisión pendiente sobre ese
perfil queda superada. Confirmación del propietario: no se consultó ni modificó ninguna base. Las menciones
anteriores de este archivo se conservan como historia.

### Depuración final — aprobada por el propietario (2026-11-26)

Registros históricos marcados en sus secciones como SUPERADO, RESUELTO, PUBLICADO o FUTURO según su evidencia, sin
acreditar aceptaciones visuales o funcionales no ocurridas. Trabajo restante, sin duplicados, en la
[cola](docs/agent/WORK_QUEUE.md): aceptaciones y validaciones, incidencias y deuda, requisitos previos a producción y
ampliaciones futuras no autorizadas. Avance funcional sin cambios: Global 75/75, Core 43/43, Employees 5/5.
**Producción NO-GO.**

## DASHBOARD-ANALYZER-REPRODUCIBILITY-01 — Analizadores del Dashboard no reproducibles — PENDING / DIAGNÓSTICO ACREDITADO / IMPLEMENTACIÓN NO AUTORIZADA (2026-11-26)

> **Marca 2026-11-26 — SUPERADO:** la implementación se autorizó y aplicó en
> [PROJECT-CLARITY-AND-CONSISTENCY-01](#project-clarity-and-consistency-01--claridad-documental-y-dashboard-reproducible--closed-gate-del-propietario-aprobado-2026-11-26). Lo siguiente es el diagnóstico original.

Detectado al regenerar el Dashboard con Empleados V1 sobre `e257aa32d` (CI #1245 SUCCESS, verificado
en GitHub por el propietario). Se compararon dos corridas de `run-dashboard-final.ps1`, con y sin
`frontend/dist`.

Diagnóstico acreditado:

- Los analizadores dependen de archivos locales no versionados.
- En la segunda corrida, 7.504 de los 12.538 archivos analizados por seguridad no están versionados.
- 116 de las 196 coincidencias de patrones de secretos proceden de `node_modules`.
- `frontend/dist` añadió 267 archivos analizados y 19 coincidencias (215 frente a 196); también
  elevó en 267 los archivos analizados por deuda técnica.

Límites:

- Las coincidencias son patrones de texto y no acreditan secretos reales.
- Los puntajes heurísticos no constituyen una auditoría de seguridad.
- Las tendencias históricas pueden comparar poblaciones de archivos diferentes.
- La segunda regeneración, aprobada por el propietario para publicarse, excluyó temporalmente
  `frontend/dist`, pero no resuelve la falta general de reproducibilidad: sigue contando
  `node_modules`, `bin` y `obj`.
- `frontend/dist` se restauró íntegramente (mismas rutas, tamaños y SHA256).

Propuesta pendiente de autorización, no implementada:

- Definir una población reproducible de archivos versionados.
- Revisar todos los analizadores afectados.
- Registrar procedencia, commit y población analizada.
- Establecer una nueva línea base sin reescribir resultados históricos.
- Acreditar invariancia ante artefactos locales no versionados.

**Conciliación de DASHBOARD-REGEN-DH-001:** la entrada se retira de la
[cola de trabajo](docs/agent/WORK_QUEUE.md). DH-001 ya consta como Resuelto desde el 2026-09-26 en
[DASHBOARD_HEALTH](docs/ProgressDashboard/DASHBOARD_HEALTH.md), y esta entrega regenera el Dashboard
con el procedimiento oficial. La mención en PURCHASES-RECEPTION-SECURITY-01 es histórica. DH-002
sigue Abierto.

## SPA-V1.1-DOC — PLANIFICACIÓN DOCUMENTAL COMPLETA / ARQUITECTURA APROBADA / CI #1227 SUCCESS; sin implementación autorizada (2026-11-24)

> SPA V1.1 tiene planificación funcional completa: **13 áreas funcionales y 19 pantallas especificadas**. **ADR-051 ACCEPTED / APROBADO** por el propietario el 2026-11-19; **SPA-SEL-01..12 y DP-01..03 aprobadas**. **SPA no está implementado y ninguna fase F0–F8 está autorizada**, incluida la preparación de solo lectura. La aprobación arquitectónica no acredita implementación, pruebas con API real ni cierre funcional.

- **Documentos oficiales:** [contrato central](docs/decisions/SPA-V1.1-CONTRACT-SPEC-01.md), [registro de decisiones y aprobación §25](docs/decisions/SPA-V1.1-APPROVED-DECISIONS-01.md#25-aprobación-arquitectónica-de-adr-051-spa-sel-0112-y-dp-0103), [ADR-051](docs/decisions/ADR-051-spa-v1.1-architecture.md) ACCEPTED / APROBADO y [plan F0–F8 documentado](docs/decisions/SPA-V1.1-IMPLEMENTATION-PLAN-01.md). La planificación general y la aceptación de ADR-051 ya no son tareas pendientes; las selecciones aprobadas no se reabren.
- **Publicación y CI verificados en GitHub Actions (2026-11-24):** aprobación arquitectónica publicada en `8e04e3a6d` (`docs(spa): accept v1.1 architecture and finalize decisions`), **[CI #1227 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/44629184698)** sobre `8e04e3a6d9c0ea9508f0465a22a794d35cb7caaf`. HEAD, `origin/main` y la rama `main` publicada coinciden con ese SHA. Los **26 CI #1202–#1227 finalizaron SUCCESS**, incluidos #1223 (`4c7a8f364`), #1224 (`eaba7dfd7`), #1225 (`32cd3816f`), #1226 (`1eb5f79e4`) y #1227. **#1201 permanece FAILURE histórico**; CI-1201 sigue abierto, sin causa raíz determinada. Un CI posterior exitoso no cierra esa incidencia.
- **Dependencias y condiciones pendientes:** la dependencia de Empleados (registrada el 2026-11-24 como pendiente) cuenta con Empleados V1 COMPLETADO / CLOSED (2026-11-26) e `IEmployeeDirectory` (EMP-E6b) entregado y probado, ver la sección EMPLOYEES-V1; SPA sigue sin integrarlo y este registro no declara satisfecha ninguna condición. **COND-01..13 identificadas, pendientes según corresponda**: la aprobación de ADR-051 satisface solo la parte arquitectónica de COND-13; las autorizaciones expresas por fase y sus listas exactas de archivos siguen pendientes. Se conservan las autorizaciones especiales para componentes protegidos (C-01, Identity/Access/Kernel y ámbitos FROZEN/CLOSED/LOCKED), las validaciones técnicas, jurídicas y fiscales aplicables, precisión V-04, firma/menores, conservación, claves/restauración, lecturas oficiales y fiscal/SRI. O-14 y O-24/V-01 siguen abiertos en su alcance; O-13 conserva sus aspectos parciales conforme a los documentos oficiales. Ninguna condición se declara cumplida por el CI ni por la aceptación arquitectónica.
- **Antecedentes históricos (2026-11-18, superados en estado arquitectónico):** SPA-DEC-115/116 recuperadas como aprobadas antes de planificar Empleados; O-23 cerrada en inclusión funcional general. Normalización en cuatro documentos oficiales, con seis antecedentes consolidados y retirados (historial Git); diez exclusiones HX-01..10, textos O-15/O-25 y DIR-SSOT-01 conservados. La verificación de aquella corrección registró guardrail documental, 585 enlaces/anclas y `git diff --check` PASS, 19 fichas, 102 escenarios y 13 casos anteriores; su autorización separada de staging/commit para 13 archivos fue exclusiva de ese trabajo. ADR-051 estaba entonces PROPOSED / NO APROBADO; la aprobación del 2026-11-19 sustituye ese estado y la revisión arquitectónica pendiente de aquel momento. Los detalles históricos SPA-DEC-001..114 no recuperados no reabren decisiones aprobadas.

## EMPLOYEES-V1 — Empleados V1 COMPLETADO / CLOSED (2026-11-26; CI #1244 SUCCESS); ADR-050 ACCEPTED / APROBADO; EMP-E1 a EMP-E7 cerradas

> **Registro histórico (EMP-E0-DOC, 2026-11-24):** la documentación contractual se autorizó exclusivamente como trabajo
> documental y el propietario aceptó **ADR-050 como arquitectura de referencia**; en ese momento no había código ni fases de
> programación autorizadas. **Estado actual:** EMP-E1 a EMP-E7 cerradas; **Empleados V1 COMPLETADO / CLOSED** (2026-11-26). Comportamiento vigente: [employees.md](docs/architecture/employees.md).

- **Alcance aprobado:** módulo técnico `Employees` independiente y general (ficha por BusinessPartner y empresa, períodos
  laborales, sucursales laborales, catálogos de cargo, profesión y especialidad, vínculo opcional con usuario ERP, auditoría,
  protección de BusinessPartner y contrato mínimo `IEmployeeDirectory` para Gali Spa). Módulo visual propio en el launcher; sin
  «Datos Maestros». Excluye nómina, salarios, contratos laborales, comisiones y reportes de productividad.
- **Decisiones aprobadas:** DEC-E1 a DEC-E6, EMP-T-01 a EMP-T-10 (T-10 corregida), E-D1 a E-D4 y P-01 a P-07.
- **Integración oficial:** `IEmployeeDirectory` implementado y verificado (EMP-E6b); sin consumidores. La integración
  Empleados–SPA mantiene su definición y no está implementada ni autorizada.
- **Fases:** EMP-E1 cerrada como verificación técnica; EMP-E2 COMPLETADO / CLOSED (abajo); EMP-E3 COMPLETADO / CLOSED (abajo); EMP-E4 COMPLETADO / CLOSED (abajo); EMP-E5 COMPLETADO / CLOSED (abajo); EMP-E6 COMPLETADO / CLOSED (abajo); EMP-E6b COMPLETADO / CLOSED (abajo); EMP-E7 COMPLETADO / CLOSED (abajo), con autorización expresa y lista exacta de rutas por fase.
- **EMP-E2 (2026-11-24) — COMPLETADO / CLOSED** (implementación `2974c7cbd4af5f8f259a5062ebd136283392d4b8`; gate técnico aprobado; CI posterior al push satisfactorio, confirmado por el propietario — `gh` sin autenticación en este entorno y número de run no registrado; pruebas focalizadas, guardrails y evidencia abajo): base técnica **no operativa**, sin endpoints, sin casos de uso, sin altas reales y sin `EmployeesModule`. Domain/Application/Infrastructure bajo `Modules/Employees` (Domain, Application) y `Persistence/Configurations/Employees`: `Employee`, `EmployeeEmploymentPeriod`, `EmployeeBranchAssignment`, `JobPosition`, `Profession`, `Specialty`, `EmployeeSpecialty`, `EmployeeAudit`, `EmployeeCatalogAudit`, normalizador único de nombres, eventos y `*AuditHandler` sobre la auditoría oficial, `EmployeesPermissions` (ocho permisos, sin asignar a perfiles). Esquema editado en sitio en la única `InitialProductionBaseline` (+ Designer y snapshot, sin `migrations add` ni migraciones incrementales): UX-EMP-01/02, UX-PER-01, UX-CAT-01, UX-SPL-01, IX-EMP-01, CK-PER-01/CK-ASG-01, `xmin`, y SQL crudo EX-PER-01 y EX-ASG-01 registrado en `RawSqlDatabaseObjectsSurviveMigrationSquashTests`. Verificado: `EmployeesSchemaPostgreSqlTests` 13/13 (PostgreSQL 16 desechable por Testcontainers, incluida la coherencia modelo↔snapshot y los bordes inclusivos T-02), definición física de las dos exclusiones en `RawSqlDatabaseObjectsBaselineIntegrationTests`, Domain/Kernel 73/73, `ERP.Architecture.Tests` 145/145, guardrail oficial `check-architecture-guardrails.ps1 -SkipFrontendChunk` OK. Sin tocar MasterData, Access, auditoría compartida ni `IgnoreQueryFiltersAuditTests`. Las bases existentes no se actualizan solas: una BD ya migrada requiere recrearse (decisión 1 de E1; no se recreó ninguna). Gate técnico de revisión APROBADO; pruebas focalizadas satisfactorias: PostgreSQL real 13/13, Domain y Kernel 73/73, Arquitectura 145/145, FirstRun e IgnoreQueryFilters 4/4; guardrails de arquitectura, documental y de staging PASS. NO VERIFICADO: suite completa (no ejecutada por regla) y el `Down` de la baseline (sin operaciones destructivas para resolverlo). Observaciones de la revisión, resueltas por el propietario: **A** (inmutabilidad de `CompanyId` solo de dominio): EMP-E4 evaluará una protección adicional a nivel EF, respetando la arquitectura y el contrato. **B** (las FK no impiden referencias a otra empresa o tenant): requisito obligatorio de aceptación de EMP-E4 y EMP-E5 — validación y pruebas negativas de referencias cruzadas entre empresas y tenants; ninguna operación real se habilita sin acreditarlo. **C** (UX-PER-01): se acepta la evidencia existente.
- **EMP-E3 (2026-11-24) — COMPLETADO / CLOSED (CI #1238 SUCCESS):** implementación `5d5b47dba`; corrección contractual `5ab1580fb` (matriz de `ApiErrorContractTests`); [CI #1238 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/45506871136), verificado directamente en GitHub por el propietario sobre `5ab1580fb927334b2182c490b85107c649220809`; PostgreSQL de EMP-E3 31/31 PASS; M1 resuelto, L1/L2 verificados y L3 aceptado y reutilizado en EMP-E4; T-05 completo pendiente de la reincorporación real de EMP-E5. El CI #1237 FAILURE se conserva como registro histórico (abajo). protección de BusinessPartner (EMP-T-03, E-D3, EMP-BR-17, INV-10). Un BP con ficha de empleado activa en cualquier empresa del tenant no se desactiva (`DeactivateBusinessPartnerHandler`) ni pierde el rol Employee (`RevokeBusinessPartnerRoleHandler`, solo ese rol) y responde `BP_HAS_ACTIVE_EMPLOYMENT` (`BusinessRule`, entrada en `MessageCatalog`); sin ficha, con ficha inactiva o con otro rol el comportamiento anterior se conserva. Puerto `IBusinessPartnerEmploymentGuard` (propiedad de MasterData; `AcquireBpEmploymentLockAsync` + `HasActiveEmploymentAsync`, aprobada la segunda operación como extensión de la firma propuesta) con implementación en `Persistence/Repositories/Employees/` (`AsPlatformQuery()` + filtro explícito de tenant, solo booleano, fail-closed sin tenant) y helper `EmployeesAdvisoryLocks`: `pg_advisory_xact_lock(int4,int4)` con clave (hash del namespace `BpEmployment`, hash estable de los bytes tenant+BP; algoritmo del precedente, sin `GetHashCode`), exige transacción activa, READ COMMITTED, orden MasterData: BpEmployment; Employees→BpEmployment en fases posteriores. Los handlers toman transacción propia o la ambiente, lock → guardia → escritura; el tenant sale del contexto autenticado. Sin cambios en la baseline, Kernel, Access, auditoría compartida, `IgnoreQueryFiltersAuditTests` ni su allowlist; sin endpoints ni operaciones públicas de Employees. Verificado (PostgreSQL 16 desechable por Testcontainers): `BusinessPartnerEmploymentGuardPostgreSqlTests` 16/16 — protección funcional, T-06 (empresa distinta del mismo tenant bloquea; otro tenant no; sin filtración), lock (sin transacción rechazado, clave real en `pg_locks`, serialización, liberación al confirmar y revertir, READ COMMITTED) y T-05 **parcial** en ambos órdenes para desactivar y revocar; pruebas existentes de MasterData adaptadas y en verde (Application 34, Infrastructure 9, API 37), `ERP.Architecture.Tests` 145/145, guardrails de arquitectura y documental PASS. **T-05 solo parcialmente acreditado:** el lado «crear ficha» se simuló con el protocolo aprobado dentro de la prueba; la acreditación completa corresponde a los casos de uso reales de EMP-E4 y EMP-E5. Hasta el cierre de EMP-E3 no se habilitan altas reales. **Gate técnico final (revisión APTO PARA COMMIT) y correcciones:** M1 resuelto — `EmployeesAdvisoryLocks.AcquireBpEmploymentAsync` valida con `current_setting('transaction_isolation')`, sobre la conexión y transacción actuales y antes de adquirir el lock, que la transacción sea READ COMMITTED y lanza `InvalidOperationException` en otro caso (sin cambiar el aislamiento de una transacción ajena); la garantía queda centralizada para EMP-E4/E5. Pruebas nuevas (PostgreSQL real, `BusinessPartnerEmploymentGuardPostgreSqlTests` ahora 31/31): READ COMMITTED permite el lock; REPEATABLE READ y SERIALIZABLE se rechazan antes de adquirirlo; los handlers con transacción ajena incompatible no modifican datos ni la confirman, revierten o disponen; con transacción ajena READ COMMITTED no confirman ni revierten (la propietaria decide). L1 — una excepción de negocio posterior al lock (BP ya inactivo / rol ya revocado) revierte la transacción propia, libera el lock y no persiste. L2 — la cancelación con el lock tomado y mientras se espera el lock lanza `OperationCanceledException`, no persiste nada, retira la espera y libera el lock a más tardar al disponer el contexto (el rollback explícito con token cancelado no se asume: lo acredita el ciclo de vida del contexto y la conexión). L3 aceptado: `EmployeesNamespace` se conserva para EMP-E4; el lock por ficha no se anticipa. Arquitectura 145/145, guardrails de arquitectura y documental PASS; T-05 parcial y T-06 siguen en PASS; T-05 completo continúa NO VERIFICADO hasta EMP-E4/E5. Se mantienen las observaciones A–C de EMP-E2 y los requisitos de aceptación de EMP-E4/E5.
- **EMP-E1 (2026-11-24) — VERIFICACIÓN TÉCNICA COMPLETADA / CIERRE APROBADO POR EL PROPIETARIO:** solo lectura de código, sin código ni suites; resultado en el [plan](docs/agent/EMPLOYEES-V1-IMPLEMENTATION-PLAN-01.md#resultado-de-la-ejecución-de-emp-e1-2026-11-24-solo-lectura-de-código-verificación-técnica-no-implementación). Decisiones del propietario: baseline única sin migraciones incrementales; `CONCURRENCY_CONFLICT`; fechas inválidas como `Validation` (422); paginación `skip/take`; clave `BpEmployment` determinista (tenant + BP); vincular usuarios exige permisos de Empleados y de membresías, sin cuentas globales; filtro `specialtyId` en `IEmployeeDirectory.ListAsync`; allowlist de `IgnoreQueryFiltersAuditTests` sin cambios si `AsPlatformQuery()` cumple los controles; bloqueo preventivo de baja con asignaciones futuras. Bloqueos que condicionan fases posteriores: edición manual de la baseline y del SQL crudo (E2), handlers de BP sin transacción (E3), wizard de BP sin Employee (E7), permisos `employees.*` asignables solo con módulo de Kernel (E7).
- **Corrección focal CI #1237 (2026-11-24; sin cierre):** [ejecución FAILURE](https://github.com/szhinin89/erp-saas/actions/runs/45477056340) sobre `5d5b47dba3f484002522f16535fab454440fb8c3`. BUG REAL de cobertura contractual reproducido: faltaba `BP_HAS_ACTIVE_EMPLOYMENT` en la matriz de `ApiErrorContractTests`; incorporado con HTTP 400, conservando BusinessRule, catálogo y comparación exhaustiva. Validación local focal: ApiErrorContractTests + ResponseFactoryConsistencyTests + ApiResponseContractSnapshotTests 409/409. Diagnóstico de Compras, sin modificaciones: Test8_D falló en CI por OriginFinalized=0; seis procesos independientes con PostgreSQL 16 desechable pasaron 6/6 (21, 23, 23, 21, 27 y 31 s). La misma prueba pasó en CI #1236 (945 ms). No se reprodujo localmente ni se confirmó causa raíz, defecto funcional, fallo de sincronización de prueba o incidencia ambiental; los pases no acreditan intermitencia ni descartan una carrera. Sin relación funcional directa identificada con EMP-E3; este añadió otra clase PostgreSQL al mismo grupo CI. Pendientes el gate del propietario, nueva validación CI y resolución del fallo de Compras; no CLOSED y sin iniciar EMP-E4. **Resultado posterior:** [CI #1238 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/45506871136) sobre `5ab1580fb`; EMP-E3 queda CLOSED. La incidencia de Compras (Test8_D) permanece con causa raíz NO CONFIRMADA: el CI #1238 satisfactorio no demuestra su resolución; Compras y sus pruebas no se modificaron.
- **EMP-E4 (2026-11-25) — COMPLETADO / CLOSED (CI #1239 SUCCESS):** implementación `acec540691902f0ef4ecd182a922147219bb8a65`; gate técnico aprobado por el propietario; [CI #1239 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/45616251609) verificado directamente en GitHub sobre ese commit. PostgreSQL 56/56, autorización HTTP real 36/36, familia contractual 649/649 y arquitectura 145/145 (resultados locales previos al CI); concurrencia de ficha y catálogos verificada; observaciones A y B de EMP-E2 resueltas dentro de su alcance. El CI satisfactorio no demuestra la causa raíz de la intermitencia contractual registrada abajo (sigue NO CONFIRMADA) ni resuelve la incidencia histórica de Compras. Detalle original: gestión de la ficha y de los catálogos laborales, autorizada con las decisiones **D-1 a D-8**: D-1 `startDate` obligatoria y válida, sin cotas adicionales (default → `EMPLOYEE_INVALID_DATE`, 422); D-2 se conserva un cargo, profesión o especialidad inactivo ya asignado y se prohíbe asignar uno inactivo (`EMPLOYEE_CATALOG_INACTIVE`, 400); D-3 `PATCH` distingue campo omitido de `null` explícito; D-4 filtro por sucursal diferido a E5; D-5 búsqueda y proyección mínima del BP con join en Infrastructure; D-6 el alta exige solo `employees.create`; D-7 administración de los tres catálogos incluida; D-8 BP inexistente o de otro tenant → `NOT_FOUND` 404, catálogo inexistente o fuera de empresa/tenant → `VALIDATION_ERROR` 422, ficha inexistente o ajena → `EMPLOYEE_NOT_FOUND` 404, indistinguibles. **Endpoints** (`api/v1/employees`, sin `[AppFeature]`, sin módulo de Kernel ni menú — E7): `GET /` y `GET /{id}` (`employees.view`; lista paginada `skip/take`, filtros estado, texto, cargo, profesión, especialidad), `POST /` (`employees.create`), `PATCH /{id}` y `PUT /{id}/specialties` (`employees.update`, con `rowVersion`), y por catálogo (`job-positions`, `professions`, `specialties`) `GET`, `GET /{id}` (`employees.catalogs.view`), `POST`, `PATCH /{id}`, `POST /{id}/activate` y `/deactivate` (`employees.catalogs.manage`); sin `DELETE`. Los permisos no se asignan a ningún perfil existente. **Observación A:** `SetAfterSaveBehavior(Throw)` sobre `TenantId` y `CompanyId` en el mapeo común de Employees (protección de EF, no restricción física de PostgreSQL frente a SQL directo; sin cambio de esquema, baseline, Designer ni snapshot). **Observación B:** cada consulta de repositorio y de lectura aplica tenant y empresa como predicado propio (no solo filtro global ni FK), con pruebas negativas en PostgreSQL real. **Concurrencia:** alta con transacción propia o ambiental, lock `BpEmployment` → lecturas frescas posteriores (BP, rol, identificación, duplicado, catálogos) → escritura; edición con lock `Employees` por ficha (`EmployeesAdvisoryLocks.AcquireEmployeeAsync`, mismo helper, READ COMMITTED validado), `rowVersion` = `xmin` aplicado como valor original por el repositorio y comprobación forzada en `PUT` de especialidades; las referencias de catálogo se bloquean `FOR SHARE` hasta el fin de la transacción, de modo que una inactivación concurrente espera o se ve ya confirmada. Orden global Employees → BpEmployment. **Códigos nuevos** (`ApiResponseCodes.Employees`, `MessageCatalog` y matriz de `ApiErrorContractTests`): `EMPLOYEE_NOT_FOUND`, `EMPLOYEE_ALREADY_EXISTS`, `EMPLOYEE_BP_INACTIVE`, `EMPLOYEE_BP_ROLE_MISSING`, `EMPLOYEE_IDENTIFICATION_NOT_ALLOWED`, `EMPLOYEE_PERIOD_OVERLAP`, `EMPLOYEE_INVALID_DATE`, `EMPLOYEE_CATALOG_INACTIVE`, `EMPLOYEE_CATALOG_DUPLICATE`. **Validación local (PostgreSQL 16 desechable, suites focalizadas):** `EmployeeManagementPostgreSqlTests` 56/56 (alta, duplicado, BP/rol/identificación, fecha, catálogos, observaciones A y B, PATCH omitido/null, D-2, especialidades, consultas, catálogos con `rowVersion`, T-04, T-05 real con los handlers reales en los dos órdenes para desactivar y revocar con espera efectiva en `pg_locks`, `rowVersion` obsoleta y concurrente, asignación vs inactivación de catálogo, T-11); la combinación inicial con las suites de E2 y E3 y `IgnoreQueryFiltersAuditTests` sumó 89/89 (E2, E3 y la configuración de modelo no cambiaron en la corrección posterior); Domain `Employee*` 30/30; Application 3/3; API permisos T-10 por atributos y policies 25/25; autorización efectiva por HTTP real `EmployeesHttpAuthorizationTests` 36/36 (401 sin credenciales, 403 sin permiso y sin efectos, cada permiso habilita solo sus operaciones, Admin oficial, ningún perfil existente recibe permisos de Empleados, flujo real de catálogos y ficha con PATCH `null`/omitido y aislamiento por empresa); Architecture 145/145; familia de contrato API (errores, OpenAPI/Swagger, snapshots de superficie, `ResponseFactory`, permisos y autorización de Empleados) **649/649**; dos ejecuciones previas de esa misma familia fallaron de forma intermitente 1 y 3 casos distintos de `Contratos_representativos_declaran_exito_y_errores_especificos` (sin relación con Empleados; cada caso pasa aislado y la tercera ejecución completa fue 649/649): causa raíz NO CONFIRMADA y logs de esos fallos no conservados; seguimiento en el próximo CI (aceptada por el propietario como no bloqueante para el commit local); una fallida anterior (contador de respuestas 2xx con sobre) era real y se corrigió; matriz `ApiErrorContractTests` 228/228. Por las 11 operaciones nuevas (lote «Employees» documentado: summary, parámetros, cuerpos y respuestas) se actualizaron el inventario de `OpenApiContractTests` (520→531 operaciones; 2xx con sobre 512→523) y se regeneró `companies-openapi.json` (solo las dos etiquetas globales nuevas `Employees` y `EmployeeCatalogs`); guardrail oficial `check-architecture-guardrails.ps1 -SkipFrontendChunk` OK; `git diff --check` sin hallazgos. **Corrección contractual de catálogos (orden del propietario, 2026-11-24):** `JobPosition`, `Profession` y `Specialty` exponen `rowVersion` (xmin) en consulta, lista, alta y escritura, y lo exigen en renombre, activación e inactivación; el repositorio aplica la versión original y la comparación previa da `CONCURRENCY_CONFLICT` antes que cualquier otra regla; ante conflicto no hay cambios parciales ni auditoría de éxito; normalización, unicidad, aislamiento tenant/empresa y la coordinación `FOR SHARE` se conservan; sin cambios de esquema ni de infraestructura compartida. **Limitaciones:** T-05 completo sigue pendiente de la reincorporación real (E5); la protección de `CompanyId`/`TenantId` es de EF; sin baja, reincorporación, asignaciones, vínculo de usuario, `IEmployeeDirectory` ni frontend.
- **EMP-E5 (2026-11-25) — COMPLETADO / CLOSED (CI #1240 SUCCESS):** implementación `6d87fe1087e354a0a99ba2848ef87b8cf9f18575`; [CI #1240 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/45637843595) verificado directamente en GitHub sobre ese commit; T-05 completo acreditado (ocho escenarios de concurrencia con handlers reales); integridad temporal verificada; PostgreSQL ciclo laboral 29/29, integración E2–E5 136/136, familia contractual API 700/700 y arquitectura 145/145 (resultados locales previos al CI); semántica de excepción de dominio corregida. El CI satisfactorio no resuelve las causas raíz históricas de la intermitencia contractual ni de Compras. Detalle original: ciclo laboral y asignaciones a sucursales, con las decisiones **D-E5-1 a D-E5-5**: D-E5-1 `rowVersion` (xmin) exigido en baja y reincorporación (versión de la ficha) y en el cierre de asignación (versión de la asignación), con el orden existencia/pertenencia → versión → reglas de negocio y sin escritura ni auditoría ante conflicto; D-E5-2 `EMPLOYEE_BRANCH_INVALID` (Validation, 422) indistinguible para sucursal inexistente, de otra empresa, de otro tenant o inactiva; D-E5-3 `warnings[]` presente y vacío (`ACTIVE_MEMBERSHIP` se completa obligatoriamente en EMP-E6; la baja no revoca el acceso ERP); D-E5-4 filtro `branchId` + `asOf` (por defecto hoy de la empresa con `ICompanyClock`, bordes inclusivos); D-E5-5 asignación ajena o inexistente → `NOT_FOUND` 404, versión obsoleta → `CONCURRENCY_CONFLICT` 409, ya cerrada con versión vigente → `DOMAIN_RULE_VIOLATION` 422, fecha inválida → `EMPLOYEE_INVALID_DATE` 422. **Endpoints** (`api/v1/employees`; sin `[AppFeature]`, menú ni módulo de Kernel — E7): `POST /{id}/terminate` y `POST /{id}/rehire` (`employees.disable`), `GET /{id}/branch-assignments` (`employees.view`), `POST /{id}/branch-assignments` y `POST /{id}/branch-assignments/{assignmentId}/close` (`employees.assignments.manage`) y filtro `branchId`/`asOf` en `GET /` (`employees.view`); sin `DELETE` ni edición de períodos. Sin permisos nuevos ni asignados a perfiles. **Baja (EMP-BR-08, EMP-BR-23):** cierra el período abierto (fin ≥ inicio; un día es válido; motivo ≤ 500), acorta las asignaciones vigentes a la fecha de baja y deja la ficha inactiva en una sola transacción; las ya terminadas no se modifican; una asignación con inicio posterior bloquea toda la operación con `EMPLOYEE_TERMINATION_BLOCKED_BY_FUTURE_ASSIGNMENTS` (la regularización de asignaciones futuras sigue pendiente del propietario y no se implementó). **Reincorporación (EMP-BR-09, INV-12/13):** período nuevo con inicio estrictamente posterior al último fin (mismo día → `EMPLOYEE_PERIOD_OVERLAP`), BP y rol Employee revalidados tras el lock, ficha existente sin reabrir períodos ni asignaciones, sin asignar sucursales y conservando cargo, profesión y especialidades. **Asignaciones (EMP-BR-11, INV-07/08):** ficha activa, sucursal activa del ámbito leída con tenant y empresa explícitos y bloqueada `FOR SHARE` (`IEmployeeBranchReader`; sin modificar Branches: una sucursal desactivada después conserva el historial y rechaza nuevas asignaciones), contención completa en un período (abierta ⇒ período abierto), sin solapamiento por sucursal y varias sucursales simultáneas; sin `IsPrimary`, `CompanyUserBranch` ni permisos. **Locks:** baja y asignaciones Employees; reincorporación Employees → BpEmployment, READ COMMITTED validado, lecturas frescas tras el lock, mismo helper y claves de E3/E4. **Códigos nuevos** (`ApiResponseCodes`, `MessageCatalog` y `ApiErrorContractTests`): `EMPLOYEE_ALREADY_TERMINATED`, `EMPLOYEE_ALREADY_ACTIVE`, `EMPLOYEE_TERMINATION_BLOCKED_BY_FUTURE_ASSIGNMENTS`, `EMPLOYEE_ASSIGNMENT_OVERLAP`, `EMPLOYEE_ASSIGNMENT_OUTSIDE_PERIOD` (BusinessRule 400) y `EMPLOYEE_BRANCH_INVALID` (Validation 422). Auditoría con `EmployeeAudit` y eventos `Terminated`, `Rehired`, `BranchAssigned`, `BranchAssignmentClosed` (sin infraestructura compartida nueva). **Hallazgo B del gate (corregido):** `EmployeeEmploymentPeriod.Close` lanzaba `DomainRuleViolationException` para «período ya cerrado», una condición inalcanzable por la API pública (solo `Employee.Terminate` la invoca sobre el período abierto) y por tanto un invariante interno, no una regla de negocio; se reclasificó según `DomainRuleErrorSemanticsTests` como `InvalidOperationException("Invariante violada: …")` sin cambiar ninguna ruta alcanzable ni respuesta contractual (Architecture 145/145, Domain 38/38 y ciclo laboral 29/29 repetidos tras la corrección). La prueba de dominio de E2 solo excluye los tipos con `CompilerGeneratedAttribute` (artefacto de las lambdas), sin reducir su alcance. **Hallazgo corregido:** una entidad hija con `Guid` asignado por el cliente, agregada a la colección de un padre ya rastreado, no se clasificaba como nueva (UPDATE → falso conflicto); el período de la reincorporación se registra ahora como `Added` explícito (`AddPeriodAsync`). **Validación local (PostgreSQL 16 desechable, suites focalizadas):** `EmployeeLifecyclePostgreSqlTests` 29/29 (baja y reincorporación con bordes y atomicidad, asignaciones, filtro por sucursal, orden de validación, dos bajas, dos reincorporaciones y dos asignaciones simultáneas, baja contra asignación con espera efectiva en `pg_locks`, asignación contra desactivación de sucursal en ambos órdenes, **T-05 de la reincorporación real contra desactivar y revocar en ambos órdenes (4/4)**, defensa física `UX-PER-01`/`EX-PER-01`/`EX-ASG-01`/CHECK, T-08, T-11, ausencia de auditoría de éxito ante conflictos); `EmployeeManagementPostgreSqlTests` (alta real contra desactivar/revocar en ambos órdenes, T-04) 56/56; conjunto Employees E2–E5 con `IgnoreQueryFiltersAuditTests` y coherencia modelo/snapshot 136/136; Domain `Employee*` 38/38; Application 3/3; API Employees (atributos y policies, y HTTP real 401/403/permiso por operación, flujo de ciclo laboral con aislamiento y sin cambios en membresías ni `CompanyUserBranch`) 88/88; familia de contrato API (errores, OpenAPI/Swagger, snapshots, `ResponseFactory`, permisos y Empleados) 700/700; Architecture 145/145. OpenAPI: +5 operaciones (536; 2xx con sobre 528) y `companies-openapi.json` solo con la etiqueta global `EmployeeBranchAssignments`. **T-05 completo acreditado localmente:** ocho escenarios con PostgreSQL real, handlers operativos y espera efectiva en `pg_locks` — alta contra desactivar y contra revocar el rol Employee, y reincorporación contra desactivar y contra revocar, cada uno en ambos órdenes de adquisición; es una acreditación local, no la validación definitiva por CI. **Limitaciones:** `ACTIVE_MEMBERSHIP` obligatorio y las validaciones de usuarios llegan con E6; la protección EF de `CompanyId`/`TenantId` no es física frente a SQL directo; la elegibilidad por sucursal (`IEmployeeDirectory`) con E6b; no se impide desactivar una sucursal con asignaciones (Branches no se modificó); regularización de asignaciones futuras pendiente del propietario.
- **EMP-E6 (2026-11-25) — COMPLETADO / CLOSED (CI #1241 SUCCESS):** implementación `877d99d04f93a7bb43a008622b2b9f21b61a8adc`; CI #1241 SUCCESS verificado directamente en GitHub por el propietario sobre ese commit; vinculación y desvinculación verificadas, doble permiso acreditado, `ACTIVE_MEMBERSHIP` implementado, T-08 acreditado y protección de cuentas globales; integración 152/152, familia contractual 748/748 y arquitectura 145/145 (resultados locales previos al CI). Limitaciones aprobadas conservadas. Detalle original: vinculación y desvinculación de usuarios ERP, con las decisiones **D-E6-1 a D-E6-5**: D-E6-1 se vincula y desvincula en fichas activas y en baja; D-E6-2 una ficha ya vinculada no se reemplaza ni con el mismo usuario (`EMPLOYEE_USER_ALREADY_LINKED`, 409); D-E6-3 `rowVersion` (xmin) exigido en vincular **y en desvincular**, con existencia → versión → reglas: **complementa y resuelve la contradicción del contrato original**, que fijaba `unlink-user` sin cuerpo; D-E6-4 un `IdentityUser` inactivo con membresía activa y no global se puede vincular (no concede acceso ni cambia la autenticación); D-E6-5 una cuenta que después adquiere rol global se oculta (`identityUser: null`), no genera `ACTIVE_MEMBERSHIP` y se puede desvincular sin revelar su identidad ni modificar IAM. **Endpoints:** `POST api/v1/employees/{id}/link-user` `{ identityUserId, rowVersion }` (exige a la vez `employees.link-user` y `access.company_user_memberships.view`) y `POST …/{id}/unlink-user` `{ rowVersion }` (solo `employees.link-user`); ambos devuelven `EmployeeDto` con `identityUser { id, username, membershipActive }`. Sin endpoint de búsqueda, `IEmployeeDirectory`, permisos nuevos, `[AppFeature]`, menú ni módulo de Kernel. **Principio:** el vínculo es administrativo: no crea cuentas ni membresías, no asigna perfiles, permisos ni sucursales; estado laboral y acceso ERP son independientes. **Reglas y aislamiento:** la elegibilidad usa la regla única de IAM (`IamIdentityScope`: membresía en la empresa y no global) y exige membresía activa; inexistente, sin membresía, de otra empresa o tenant, membresía inactiva y cuenta global responden igual `EMPLOYEE_USER_NO_MEMBERSHIP` (400); `IdentityUser.TenantId` obsoleto no es autoridad; la unicidad por empresa se comprueba solo tras acreditar la elegibilidad y la defiende `uq_employees_company_identity_user` (traducida únicamente por ese nombre de restricción). **Locks:** `Employees` por ficha; al vincular, además `FOR SHARE` sobre la membresía (`IEmployeeUserReader`, solo lectura autorizada de Access, tenant y empresa explícitos, sin `IgnoreQueryFilters`); sin `BpEmployment` ni algoritmos nuevos. **ACTIVE_MEMBERSHIP (pendiente de E5):** la respuesta de la baja satisfactoria lo incluye en `warnings` solo si el usuario vinculado tiene membresía activa en la empresa de la ficha; no bloquea, no se persiste, no aparece en `GET` y no modifica el acceso (`ApiResponseCodes`, `MessageCatalog` con severidad de advertencia y lista de códigos no erróneos). **Códigos de error:** `EMPLOYEE_USER_ALREADY_LINKED` (Duplicate 409), `EMPLOYEE_USER_NO_MEMBERSHIP` y `EMPLOYEE_USER_NOT_LINKED` (BusinessRule 400). Auditoría `UserLinked`/`UserUnlinked` (`ChangedField = IdentityUser`, solo identificadores) con `EmployeeAudit`; no existe lectura de esa auditoría por API. Sin cambios de baseline, Designer ni ModelSnapshot, ni de Identity, Access, Kernel, MasterData, Branches, Compras o auditoría compartida. **Validación local (PostgreSQL 16 desechable, suites focalizadas):** `EmployeeUserLinkPostgreSqlTests` 16/16 (flujos, D-E6-1/2/4, casos fuera de alcance indistinguibles, predicados propios, unicidad entre empresas y defensa física UX-EMP-02, vinculaciones simultáneas sobre la misma ficha y del mismo usuario, contra desvinculación, baja y reincorporación, versiones obsoletas, **ambos órdenes contra la revocación real de membresía de Access con espera efectiva**, cuenta posteriormente global, `ACTIVE_MEMBERSHIP`, T-08 comparando el contenido de usuarios, membresías, perfiles, permisos, roles globales y `CompanyUserBranch`, T-11); conjunto Employees E2–E6 con `IgnoreQueryFiltersAuditTests` y coherencia modelo/snapshot 152/152; Domain `Employee*` 42/42; Application `Employee*` 3/3 y Access/membresías 273/273; API Employees (atributos y HTTP real: doble permiso, 401/403, aislamiento, advertencia y acceso del usuario vinculado conservado antes y después) 100/100; familia contractual con `IamIdentity*` 748/748; Architecture 145/145. OpenAPI: +2 operaciones (538; 2xx con sobre 530), sin cambios de snapshot. **Rutas adicionales autorizadas expresamente por el propietario en el gate:** `IEmployeeRepository`, `EmployeeRepository` (`IsUserLinkedToOtherEmployeeAsync`: predicados de tenant y empresa, excluye la propia ficha, se ejecuta tras acreditar la elegibilidad, lectura sin seguimiento ni escritura, devuelve solo un booleano) e `IEmployeeQueries` (puerto de proyección). **`identityUser` (revisión contractual):** la especificación §8 atribuye la proyección del usuario a `GET /employees/{id}` («Ficha con … especialidades y usuario») y no a `GET /employees` («Lista paginada» con filtros), y §9 define `identityUser` en `EmployeeDto`, que devuelven el detalle y las escrituras de la ficha; la lista conserva su proyección propia (`EmployeeListItemDto`, aprobada en E4) sin `identityUser`. **Exposición de auditoría (revisión):** el identificador de la cuenta queda solo como dato interno (`employee_audit` y carga del outbox): no existe endpoint ni consulta que lea `EmployeeAudit` ni el outbox, `IAuditReader<>` no se usa para Employees, la actividad por entidad (`/admin/activity`) solo lee `UserActivity` (que Employees no escribe) y es fail-closed para otros tipos, y el procesador del outbox registra nombre, id y tenant, no la carga. Sin incompatibilidad con IAM-V1-F1; no se alteró auditoría ni infraestructura. Observación: en una ficha con cuenta oculta puede inferirse que existe un vínculo (409 al vincular, desvinculación posible), nunca de quién. **Limitaciones:** el cambio concurrente de una cuenta a global (único origen identificado: first-run) no puede bloquearse sin modificar Identity; una membresía revocada después de vincular conserva el vínculo (`membershipActive = false`); los permisos de Employees no son asignables a perfiles hasta E7; elegibilidad operativa e `IEmployeeDirectory` son de E6b; la regularización de asignaciones futuras sigue pendiente del propietario; una sucursal puede desactivarse conservando asignaciones; la protección EF de `CompanyId`/`TenantId` no es física frente a SQL directo.
- **EMP-E6b (2026-11-25) — COMPLETADO / CLOSED (CI #1242 SUCCESS):** commit `b78edc11a9350f3a148a03c649ccd69e621b4609`; [CI #1242 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/45663558911) en su **segundo intento**, verificado directamente en GitHub sobre ese commit; directorio PostgreSQL 13/13 PASS, resolución real mediante DI y T-15 acreditados, Architecture 158/158 PASS y SSOT de Employees creada e indexada. El **primer intento del CI falló** en `Backend (infrastructure-01)` (verificado en GitHub) por la misma incidencia histórica de Compras, según el reporte del propietario: `Test8_D_polling_y_verificacion_en_linea_simultaneos_con_ANULADO_anulan_la_compra_una_sola_vez` (`AuditCountAsync` de `OriginFinalized`: esperado 1, obtenido 0). La reejecución fue satisfactoria, pero la **causa raíz permanece NO CONFIRMADA**; no se modificaron Compras ni sus pruebas. Alcance entregado: directorio de empleados y elegibilidad (`IEmployeeDirectory`, EMP-BR-21), con **D-E6b-1** (seis firmas definitivas; modelos `EmployeeSummary`, `EmployeeAssignmentSummary`, período mínimo y `EmployeeDirectoryFilter` solo con `specialtyId`; lista sin paginación en V1), **D-E6b-2** (EMP-BR-12 literal: período y asignación a la sucursal que cubran la fecha, sin condicionar a sucursal, usuario, membresías, permisos, acceso ERP ni BP) y **D-E6b-3** (sin comprobación de permisos; aislamiento tenant y empresa obligatorio). Comportamiento vigente en la SSOT [employees.md](docs/architecture/employees.md). Sin endpoints, OpenAPI, permisos, Kernel, consumidores ni cambios de esquema; Identity y Access solo se leen. **Validación local (PostgreSQL 16 desechable, suites focalizadas):** `EmployeeDirectoryPostgreSqlTests` 12/12 (T-15, T-09, T-06, T-12 en su alcance, fechas inclusivas, historial, huecos, baja y reincorporación sin reabrir asignaciones, sucursal desactivada, lista con `includeInactive`/`specialtyId`, contexto ausente, `GetLinkedUserAsync` y cuentas globales, número fijo de consultas, solo lectura e independencia de Access); conjunto Employees E2–E6b con `IgnoreQueryFiltersAuditTests` y coherencia modelo/snapshot 164/164 (incluye el filtro por sucursal de E5 con el predicado temporal compartido); Domain `Employee*` 42/42; Application Employees y Access 276/276; API Employees 100/100; Architecture 158/158 con `EmployeesBoundaryTests`. **Resolución por DI (gate):** `IEmployeeDirectory` se resuelve desde el contenedor con el registro oficial (`AddInfrastructure` + `AddApplication`), `Scoped`, con todas sus dependencias y consulta satisfactoria usando el contexto operacional de trabajos en segundo plano; `EmployeeDirectoryPostgreSqlTests` 13/13 y Architecture 158/158 repetidas. SSOT creada e indexada en [docs/architecture](docs/architecture/README.md). **Limitaciones aceptadas:** lista sin paginación (toda la empresa); sin instantánea común entre las consultas de un resumen; las lecturas de Access (`IAccessRepository`) van con seguimiento, sin escrituras; `EmployeesBoundaryTests` analiza el código por patrones y un acceso con otro nombre de variable podría escapar; el directorio no tiene consumidores; la edición de ficha y especialidades (EMP-E4) valida las referencias antes de comprobar `rowVersion`, a diferencia del resto de escrituras (sin persistencia parcial).
- **EMP-E7 (2026-11-26) — COMPLETADO / CLOSED (CI #1244 SUCCESS):** implementación `dfe6c69360a66761ffc92e714e659089f8fd48c8` y corrección contractual `c0e175b1e766b40062bc53b93990ce46359bf014`; [CI #1244 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/45820503898) verificado directamente en GitHub sobre ese commit; gate técnico y aceptación del propietario aprobados (2026-11-25). Alcance entregado: módulo `employees` en el Kernel (`EmployeesModule`, orden 25, ocho permisos asignables, sin concesiones automáticas a perfiles), menú, launcher y rutas `/employees`, `/employees/:id` y `/employees/catalogs`; listado, modal de alta, ficha con General, Sucursales y Acceso ERP, y catálogos laborales, integrados con la API existente. Decisiones aprobadas: **D-1** wizard oficial de MasterData extendido con el rol Employee, **D-2** `[AppFeature]` en los controllers de Empleados y de catálogos, **D-3** etiquetas de `employees.link-user` y `employees.assignments.manage`. Autorizaciones adicionales: `MasterDataBpFormFields.tsx`, `MasterDataPartnerSearchResults.tsx` y la línea `/api/employees` en `tools/ci/platform-guard-config.json`. Sin cambios de reglas de negocio, contratos API, Identity, autorización, baseline ni migraciones. Detalle vigente en [employees.md](docs/architecture/employees.md) y [MENU_MAP](docs/navigation/MENU_MAP.md).
  - **Aceptación del propietario (2026-11-25): APROBADA** (visual y funcional) para listado, modal de alta, wizard de BusinessPartner, ficha General, asignaciones a sucursales, Acceso ERP, catálogos laborales y organización visual y funcional. Incluye las correcciones del wizard en contexto Employee: identificación solo cédula o pasaporte, buscador adaptado, «Nombres y apellidos» en lugar de «Razón social», «Nombre comercial» oculto y bloqueo en interfaz de la asignación del rol a un socio con RUC.
  - **Verificado con API y base reales por el agente:** únicamente el entorno local (`erp_zh_dev`): tablas de Empleados, grupo de menú con sus tres ítems y 401 sin autenticación en los endpoints. Las operaciones autenticadas quedan amparadas por la aceptación del propietario y por las pruebas automatizadas; no se registra evidencia por operación contra la API real.
  - **Pruebas, revisión inicial:** Domain 96/96, Application 25/25, Architecture 158/158, API 100/100, navegación de Infrastructure 8/8; frontend afectado 123 archivos y 1411/1411; lint sin errores, `tsc -b`, build, `architecture:check` 199/199, guardrail oficial y documental PASS.
  - **Pruebas, tras la corrección del wizard:** frontend focalizado 49 archivos y 511/511 (incluye Clientes y Proveedores sin cambios en sus pruebas), PostgreSQL de gestión de empleados 56/56, `tsc -b`, lint (0 errores), `architecture:check` 199/199 y guardrail oficial sin chunk PASS. El filtro equivalente en Application no coincidió con ninguna prueba. Los conjuntos se superponen y no se suman.
  - **Gate final:** repetido tras todas las correcciones (2026-11-25): build de producción frontend PASS; guardrail oficial completo PASS con chunk `index` 589.8KB de 650KB; guardrail documental PASS; prueba focal del avance V1 6/6; `git diff --check` PASS. Confirmados: EMP-E1 a EMP-E6b cerradas, ocho permisos asignables sin concesiones automáticas, aislamiento multiempresa y multitenant, independencia entre estado laboral y acceso ERP, sin cambios de reglas de negocio y regresión de Clientes y Proveedores satisfactoria.
  - **Cobertura acumulada T-01 a T-15:** T-01 a T-09, T-11, T-12 y T-15 acreditadas en EMP-E2 a EMP-E6b (viñetas de cada fase) y cubiertas por la suite backend de CI #1242 sobre `b78edc11a`; T-07 repetida en PostgreSQL (56/56) y reforzada en la interfaz; T-10 con contrato de permisos, autorización HTTP real (E4–E6, CI #1242) y asignabilidad en el Kernel (E7); T-13 con Architecture 158/158 y módulo en el Kernel; T-14 con pruebas de listado, ficha, catálogos, alta, rutas y navegación. **Parcial en T-14:** el responsive no tiene prueba automatizada; se revisó a 1366 y 390 px con API simulada y lo cubre la aceptación del propietario. La familia OpenAPI no se ejecutó localmente en EMP-E7; queda a cargo del CI.
  - **Limitaciones:** la búsqueda de socios no informa el rol Employee (si ya está activo, responde el rechazo del servidor); los tipos de identificación del wizard exigen `catalog.manage` (igual que en Clientes y Proveedores); asignar sucursales exige además `settings.branches.view`; el aviso `ACTIVE_MEMBERSHIP` no persiste al recargar; el pasaporte solo valida longitud conforme al contrato vigente. Incidencias históricas de Compras y OpenAPI sin causa raíz confirmada. Un comentario en `EmployeesController.cs` aún dice que no lleva `[AppFeature]` (desactualizado; no afecta el comportamiento).
  - **CI #1243 — FAILURE (corrección focal 2026-11-26; sin cierre):** [ejecución](https://github.com/szhinin89/erp-saas/actions/runs/45703470406) sobre `dfe6c69360a66761ffc92e714e659089f8fd48c8`, verificada directamente en GitHub por el propietario: único trabajo de validación fallido Backend API, **1902/1903** (1 FAIL, `CompaniesApiSurfaceSnapshotTests.Filas_de_AppFeature_descubiertas_no_cambian`). Causa: el snapshot `app-features.txt` no reflejaba los `[AppFeature]` aprobados en D-2; el gate local de EMP-E7 no ejecutó esa prueba. Reproducido localmente (2/3, línea 14, columna 7) y corregido con el mecanismo oficial (`ZH_UPDATE_SNAPSHOTS=1`, filtrado a esa única prueba): solo dos filas añadidas, `perm:employees.catalogs.view` (`/employees/catalogs`, orden 26) y `perm:employees.view` (`/employees`, orden 25), sin filas eliminadas ni modificadas. Sin cambios de código productivo, permisos ni prueba. Resultado local en PostgreSQL desechable: `CompaniesApiSurfaceSnapshotTests` 3/3 y `EmployeesPermissionContractTests` 40/40 PASS. Resultado posterior: [CI #1244 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/45820503898) sobre `c0e175b1e766b40062bc53b93990ce46359bf014`.
  - **Dashboard — requiere regeneración: SÍ** (módulo nuevo). Pendiente del procedimiento oficial del [contrato del Dashboard](docs/ProgressDashboard/DASHBOARD-CONTRACT.md); no se modificó ni se regeneró en esta entrega.
- **Cierre de Empleados V1 (2026-11-26) — COMPLETADO / CLOSED**, por orden expresa del propietario tras [CI #1244 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/45820503898) sobre `c0e175b1e766b40062bc53b93990ce46359bf014`: fases EMP-E1 a EMP-E7 cerradas, documentación sincronizada, sin componentes FROZEN modificados fuera de las autorizaciones registradas y sin duplicar datos del BusinessPartner. Antecedente: [CI #1243 FAILURE](https://github.com/szhinin89/erp-saas/actions/runs/45703470406) sobre `dfe6c6936` y su corrección contractual (viñeta de EMP-E7). Comportamiento vigente en [employees.md](docs/architecture/employees.md).
  - **Capacidades V1 aprobadas por el propietario (2026-11-26)** en el [registro funcional](docs/ProgressDashboard/data/functional-v1-source.json). Las pruebas citadas son las registradas en cada fase y no se repitieron en este cierre.
  - Ficha laboral, BusinessPartner y catálogos laborales [V1-APPROVED:Employees-01]: EMP-E2 a EMP-E4 y EMP-E7. Automatizadas: esquema PostgreSQL 13/13, protección del BusinessPartner 31/31, gestión 56/56 y autorización HTTP 36/36. Aceptación visual y funcional del propietario: listado, alta, wizard, ficha General y catálogos.
  - Ciclo laboral, baja, reincorporación e historial [V1-APPROVED:Employees-02]: EMP-E5 y EMP-E7. Automatizadas: ciclo laboral PostgreSQL 29/29 y T-05 completo (ocho escenarios). Aceptación del propietario: ficha General.
  - Asignaciones a sucursales y vigencia temporal [V1-APPROVED:Employees-03]: EMP-E5 y EMP-E7. Automatizadas: ciclo y asignaciones PostgreSQL 29/29 y exclusiones físicas de períodos y asignaciones. Aceptación del propietario: asignaciones.
  - Vinculación de usuarios y protección IAM [V1-APPROVED:Employees-04]: EMP-E6 y EMP-E7. Automatizadas: vínculo PostgreSQL 16/16, API de Empleados 100/100 y T-08. Aceptación del propietario: Acceso ERP.
  - Directorio transversal y elegibilidad operativa [V1-APPROVED:Employees-05]: EMP-E6b. Automatizadas: directorio PostgreSQL 13/13, resolución por DI y T-15. Contrato interno sin endpoints, interfaz ni consumidores: sin aceptación visual ni verificación con API real.
  - **Verificación con API real:** solo la registrada en EMP-E7 (tablas, menú y 401 sin autenticación en `erp_zh_dev`); no hay evidencia por operación autenticada contra la API real.
  - **No verificado o parcial:** el responsive (T-14) no tiene prueba automatizada; el CI no ejecuta las pruebas Vitest del frontend (sus resultados son locales); el `Down` de la baseline sigue sin verificar (EMP-E2). Se conservan las limitaciones aceptadas registradas en cada fase.
  - La incidencia histórica de Compras (`Test8_D`) y la intermitencia contractual OpenAPI siguen con causa raíz NO CONFIRMADA; este cierre no las resuelve.
- **Pendiente fuera del cierre:** definición del propietario del procedimiento de regularización de asignaciones futuras al dar de baja (limitación aceptada: hoy bloquea la baja). La integración con SPA requiere autorización separada. La regeneración del
  Dashboard pendiente al cierre quedó publicada en `9a570829d` con [CI #1246 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/45873196714).
- **Documentos:** [ADR-050](docs/decisions/ADR-050-employees-v1-architecture.md),
  [especificación contractual](docs/decisions/EMPLOYEES-V1-CONTRACT-SPEC-01.md) (diseño, no SSOT) y
  [plan de implementación](docs/agent/EMPLOYEES-V1-IMPLEMENTATION-PLAN-01.md). Cola: [WORK_QUEUE](docs/agent/WORK_QUEUE.md).
- **Verificación documental:** guardrail documental, enlaces entre los tres documentos y `git diff --check`; no acredita
  implementación. `employees.md`, `MENU_MAP.md` y `FEATURES.md` se sincronizaron con el código comprobado en EMP-E7.

## PEDIDOS-VENTA-V1 — ADR-049 ACCEPTED: diseño de Órdenes de Pedido V1 aprobado, NO implementado; F0 PENDING / NO AUTORIZADA (2026-11-17)

> El propietario aprobó formalmente el ADR-049 el 17/11/2026. **Solo es una aprobación de diseño y documentación:** no hay
> código, endpoints, permisos, migraciones ni cambios de base de datos, y **ninguna fase de implementación está
> autorizada** (cada una requiere autorización expresa y lista exacta de rutas). No se ejecutó CI ni suites.
>
> Registro histórico del 17/11/2026; el estado vigente está en la entrada PEDIDOS-VENTA-V1 F1 al inicio de este documento.

- **Alcance aprobado:** Ventas → Gestión de Ventas → Orden de Pedido V1 (único documento de V1; sin Cotizaciones ni CRM).
- **Decisiones aprobadas:** DEC-01 a DEC-06 y OPS-01. DEC-01: extensiones mínimas de Ventas e Inventario, fase por
  fase, **sin reapertura ilimitada** (siguen FROZEN/CLOSED). DEC-02: se protege la existencia física comprometida
  (`Quantity_after ≥ ReservedQuantity`), ADR-041 intacto. DEC-03: vigencia de reservas por empresa en días. DEC-04:
  liberación manual de selecciones. DEC-05: A1 + B1 + C1. **DEC-06: una sola baseline inicial consolidada**, sin
  migraciones incrementales por fase. OPS-01: sin vigencia configurada, Confirmar se rechaza.
- **Pendiente:** verificaciones técnicas VER-01 a VER-14 (Fase 0, no iniciada); F5 y F6 siguen NO AUTORIZABLES hasta cerrar
  verificaciones y listas de rutas.
- **Documentos:** [ADR-049](docs/decisions/ADR-049-sales-order-v1-architecture.md),
  [especificación funcional](docs/decisions/PEDIDOS-VENTA-V1-FUNCTIONAL-SPEC-01.md) (diseño, no SSOT) y
  [plan por fases](docs/agent/PEDIDOS-VENTA-V1-IMPLEMENTATION-PLAN-01.md). Cola: [WORK_QUEUE](docs/agent/WORK_QUEUE.md).
- **Verificación documental:** enlaces y anclas de los tres documentos con la función oficial (sin escribir el reporte
  rastreado), formato y `git diff --check`; no acredita implementación.

## PURCHASES-NEW-TAB-REDESIGN-01 — Compras V1: rediseño visual aprobado de «Nueva compra» y extracción de componentes — PUBLICADO en `04619c611`, CI #1209 SUCCESS; validación con API real y XML real PENDIENTE (2026-11-15)

> **Marca 2026-11-26 — ACEPTADO:** [aceptación del propietario](#owner-acceptance-01--aceptaciones-funcionales-del-propietario--aceptado-2026-11-26). Supera la validación pendiente descrita abajo; la
> limitación de i18n sigue registrada como deuda.

> Reapertura visual autorizada por el propietario sobre la imagen de referencia aprobada; el diseño quedó aprobado.
> Sin cambios de hooks de negocio, cálculos, contratos, backend, API, BD ni migraciones. La barra de acciones fija
> al pie (la «Fase B» de PURCHASES-NEW-TAB-PHASE-A-01, entonces no autorizada) se implementó a petición expresa del
> propietario como `position: sticky` del pie existente, sin duplicar acciones. Esto supera la nota de la Fase A.
>
> **Publicación y CI:** commit `04619c6114` (`refactor(purchases): redesign purchase form with reusable components`)
> en `origin/main`; **CI #1209 — SUCCESS** (GitHub Actions, 2026-11-15): 20 jobs `success`, incluido `CI gate`; `publish`
> omitido. El CI no sustituye la validación con API real ni la aceptación del propietario.

- **Código:** `PurchasesPage.tsx` 2992 -> 121 líneas físicas (composición). Extraídos a `modules/purchases/components/`:
  `PurchaseListTab`, `PurchaseHeaderCards`, `PurchaseExtrasPanel`, `PurchaseProductsSection`, `PurchaseLineCard`
  (+ `PurchaseLineActions`, `PurchaseLineDetailBlocks`), `PaymentScheduleSection`, `RetentionSection`,
  `PurchaseFooterActions`, `PurchaseDialogs`; utilidades `purchaseLineHandlers.ts` y `purchaseLineCardLabels.ts`.
  Ningún archivo nuevo supera 500 líneas no vacías (máximo 464). Retirada la excepción PR-7 obsoleta de
  `PurchasesPage.tsx` en `architecture-grandfather.json`. El estado y la lógica siguen en `usePurchasesPage`; los
  componentes extraídos no añaden estado de negocio (comparación línea a línea contra HEAD sin diferencias salvo las
  intencionales).
- **Visual:** estilos nuevos acotados a `.pf-purchase-form` en `purchases-invoice.css` (no tocan Kardex/Ventas).
  Cabecera en un panel; barra de productos con «Agregar producto o servicio» y «Expandir todo»; líneas compactas
  (rail horizontal y métricas en rejilla en móvil); Plazos | Resumen; pie fijo. La pestaña «Listado» solo se muestra
  en el listado; en «Nueva compra» el botón de volver ejecuta el mismo `requestLeave`/`resetForm`/`setTab`, y el
  título pasa a «Nueva compra»/«Editar compra»/«Ver compra».
- **Accesibilidad:** el orden de Tab de la barra de productos sigue el orden visual con el orden natural del DOM
  (Ver motivo, Distribuir, búsqueda, filtro, Expandir todo, Agregar), sin `tabindex` positivo y con foco visible. Como
  consecuencia, en móvil la fila «Ver motivo» + «Distribuir» queda sobre la búsqueda.
- **Verificación:** Vitest de Compras 60 archivos / 689 pruebas (tras la extracción; el TSX posterior solo reordena la
  barra y se cubrió con las 3 pruebas focalizadas afectadas, 38 pruebas); `tsc -b`; ESLint; guardrail oficial
  (`check-architecture-guardrails.ps1 -SkipFrontendChunk`) y checks i18n/css/css-deps/design-system/precisión/fechas/
  imports/módulos. Playwright `e2e/purchases-form-visual.spec.ts` (arnés con API simulada: 1440/1024/768/412/390/360 px,
  estados vacío, con incidencias, borrador con productos vinculados y modo lectura, sin overflow; teclado en
  escritorio y móvil): 23 pruebas.
- **i18n (es/en):** auditadas las claves de los componentes de «Nueva compra»; añadidas las claves faltantes y
  sustituido el texto fijo en español de plazos, listado y retenciones; 9 ayudas contextuales de Compras pasaron a
  `i18nPrefix` en `help/helpRegistry.ts` con sus claves `help.purchases.*` (solo entradas de Compras). Verificado en
  navegador con API simulada, en español e inglés, de 1440 a 360 px y con cambio de idioma sin recargar (Playwright).
- **Limitación conocida (no corregida):** al cambiar el idioma, los mensajes de validación del formulario que ya
  estaban visibles conservan el idioma anterior hasta que se vuelve a validar; el resto de la pantalla cambia al
  instante. Corregirlo requiere tocar `usePurchasesPage.ts` (revalidar al cambiar de idioma), fuera de este alcance;
  no existe un patrón oficial en el proyecto.
- **Pendiente:** validación con API real, sesión autenticada y una compra desde XML real (productos pendientes);
  validar visualmente la tarjeta de retención en borrador (no simulada en el arnés); decisión del propietario sobre la
  limitación de idioma.

## PURCHASES-NEW-TAB-PHASE-A-01 — Compras V1: mejora visual de «Nueva compra» (Fase A) — PUBLICADO en `130d23267`, CI #1208 SUCCESS; validación con API real PENDIENTE (2026-11-15)

> **Marca 2026-11-26 — SUPERADO:** sustituida por PURCHASES-NEW-TAB-REDESIGN-01; la validación con API real
> se sigue solo en esa entrega.

> Conciliación 2026-11-26: superada como diseño por PURCHASES-NEW-TAB-REDESIGN-01. Su validación con API real
> no es un pendiente separado: se atiende con la del rediseño.

> **Reapertura puntual y solo visual de Compras V1**, autorizada por el propietario para la pantalla `/purchases`,
> pestaña «Nueva compra». **No modifica el estado CLOSED de la funcionalidad de negocio de Compras**: sin cambios
> de hooks, cálculos, impuestos, retenciones, validaciones, permisos, backend, API, BD ni migraciones. La Fase B
> (barra de acciones sticky, total visible mientras se editan líneas, mover Guardar/Confirmar) **no** estaba
> implementada ni autorizada en esta fase; la barra fija se implementó después en PURCHASES-NEW-TAB-REDESIGN-01.
>
> **Publicación y CI:** commit `130d232679` (`style(purchases): improve new purchase form layout`) en
> `origin/main`; **CI #1208 — SUCCESS** (2026-11-15): 20 jobs `success`, incluido `CI gate`; `publish` omitido.

- **Alcance (frontend, `modules/purchases`):**
  - Cabecera: se elimina la tarjeta «Logística y totales» (un solo campo en una fila 2fr/1fr con una columna
    vacía). «Bodega destino» pasa a «Datos del documento» con el mismo valor, `applyGlobalWarehouse`,
    `disabled` y ayuda contextual. Las tres tarjetas quedan balanceadas; a ≤ 1100 px «Datos del proveedor»
    ocupa la fila completa y las otras dos se reparten la siguiente (sin tarjeta huérfana); ≤ 640 px, una
    columna.
  - «Información electrónica» y «Observaciones»: un solo par de disclosures con el patrón oficial `ZHBtn expanded`
    (`aria-expanded`/`aria-controls`, paneles con id `purchase-electronic-panel` y `purchase-notes-panel`),
    reemplazando el `<button>` local `pf-collapsible__toggle`. Se conservan campos e indicadores «Con datos» /
    «Con notas».
  - Detalle de productos: título y contadores en una línea y barra propia (buscador, filtro de tipo, acciones);
    «Ver motivo» de «Distribuir flete/gasto» bajo la barra. Handlers, `disabled` y condiciones intactos.
  - Estilos solo locales en `purchases-invoice.css` (modificadores `--purchase`, `.pf-extras*`, `.pdl-toolbar*`,
    `.pdl-topbar--split`); `erp-form-core.css`, `ZH*` y otros módulos no se tocaron.
- **Corrección de la barra de productos (hallazgos de la validación visual):** (1) la barra medía 84 px con
  controles de 36 px: `.pdl-toolbar` (flex-wrap) es ítem de una columna flex y su alto se reservaba antes del
  estiramiento al ancho final, produciendo dos líneas; se corrige con `width: 100%` (barra: 84 → 36 px a ≥ 650 px;
  a ≤ 640 px conserva 3 filas / 132 px). (2) «Ver motivo» ocupaba todo el ancho (1368 px a 1440): la raíz
  `.zh-stack` de `PurchaseActionReason` se estiraba; con `align-items: flex-start` mide 104 px. Detalle y medidas en
  la evidencia.
- **Componentes oficiales reutilizados:** `ZHBtn` (disclosure), `ZHField density="compact"`, `ZhSelect`,
  `ZhTextInput`, `Badge`, `ZHFieldHelp`, `PurchaseActionReason`. Sin componentes nuevos ni librerías.
- **Verificado:** Vitest focalizado 6 archivos / 51 pruebas (incluye `PurchasesPage.newTab.test.tsx`, 10 pruebas
  nuevas de estructura, handlers, `disabled`, ids de foco y atributos de accesibilidad); `npx tsc -b` sin errores;
  `npm run architecture:check` PASS (0 violaciones nuevas); `check-architecture-guardrails.ps1 -SkipFrontendChunk`
  OK (`PurchasesPage.tsx` 2934 líneas ≤ techo ADR-047 de 3616); ESLint sin errores (1 aviso `max-lines`
  preexistente). No se corrió la suite completa.
- **Evidencia visual:** [`docs/evidence/purchases-new-tab-phase-a-fix-01/`](docs/evidence/purchases-new-tab-phase-a-fix-01/measurements.md)
  (capturas antes/después y tabla de medidas; 1440 / 1024 / 768 / 390 px).
- **Limitaciones — SIN VERIFICAR:** la validación visual se hizo con la página real y **API simulada con datos
  ficticios** (Edge/Playwright), sin sesión ni credenciales. **No** se comprobó contra la API real, con sesión
  autenticada ni con una compra desde XML real (ni «Resolver productos pendientes» visible). Los 4 anchos y los
  estados vacío, proveedor con incidencias, borrador con productos, solo lectura y proveedor inactivo se
  revisaron solo en ese entorno. Pendiente la revisión visual del propietario en la aplicación real.
  Fuera de alcance, no corregido: las tarjetas de línea llegan al borde derecho a 1440 px (no se verificó si ya
  ocurría antes).

## SRI-ID-TYPE-SHORT-NAME-01 — `short_name` en `global.sri_id_type` — PUBLICADO en `origin/main` (`f4f04c272`); CI #1206 SUCCESS (2026-11-15)

- **Alcance:** columna `short_name` (`varchar(20)`, NOT NULL) añadida al baseline inicial
  `20261101012214_InitialProductionBaseline` (CreateTable, InsertData, Designer y snapshot); sin migraciones
  nuevas ni otras tablas. Valores: 04 RUC · 05 Cédula · 06 Pasaporte · 07 CF · 08 ID exterior · 09 Placa.
  `Code`, `Name`, `Digits` y validaciones sin cambios.
- **API:** `SriIdTypeDto` añade `shortName` (campo nuevo, propiedades existentes intactas); aplica a
  `/catalog/sri-id-types` y `/catalog/sri-id-types/by-usage/{usage}`.
- **Frontend:** `shortName` en cabecera de la ficha y en la identificación compacta de los listados de
  Clientes y Proveedores; `name` se conserva donde corresponde la descripción completa.
- **Verificado:** `has-pending-model-changes` sin cambios; prueba de seed (12/12 en la clase),
  Architecture.Tests 145/145, 74 pruebas Vitest focalizadas, `tsc -b` y guardrails PR-7 OK;
  `erp_zh_dev` contiene los seis `short_name` aprobados (el propietario aplicó la columna aditivamente).
- **CI:** **#1206 — SUCCESS** sobre `f4f04c2727` (2026-11-15): 21 jobs `success`, incluido `CI gate`; `publish`
  omitido.
- **SIN VERIFICAR:** respuesta real de la API con `shortName` (sin sesión autorizada).
  Instalaciones que ya aplicaron el baseline anterior requieren añadir la columna de forma aditiva;
  una instalación nueva la recibe del baseline.

## BP-CONSOLIDATION-01 — Business Partners — Clientes y Proveedores — COMPLETADA / CLOSED (2026-11-15)

> **Marca 2026-11-26 — ACEPTADO:** [aceptación del propietario](#owner-acceptance-01--aceptaciones-funcionales-del-propietario--aceptado-2026-11-26). Supera BP-CONSOLIDATION-01-E2E como pendiente; no acredita un
> E2E automatizado. La deuda técnica se conserva.

> **Cierre autorizado por el propietario (2026-11-15):** la implementación de Clientes y Proveedores
> (fichas separadas `/suppliers/:id` y `/customers/:id`, listados, códigos con descripción y abreviatura)
> queda **COMPLETADA / CLOSED**. Commit final `65c207e42` (`fix(masterdata): separate customer supplier
> views and correct display`), **CI #1205: SUCCESS**. Etapas previas: `e0f1d338c`, `9761470e8`,
> `ad6154970`, `8d0298a8a` (CI #1202, #1203 y #1204 SUCCESS; #1201 es CI-1201, ajeno). Cierre documental de la
> consolidación: `f529e72dd` (`docs(masterdata): close customer and supplier consolidation`), **CI #1207: SUCCESS**.
>
> **Pendiente independiente (no bloquea el cierre):** validación E2E con API real. Todo se comprobó con
> mocks y con navegador con API simulada; falta una sesión autorizada contra el backend real.
>
> **Deuda técnica:** se conserva como BP-CONSOLIDATION-01-DEBT (ver WORK_QUEUE); sin autorización de
> implementación ni tareas nuevas. Este cierre es solo documental: sin cambios de código, backend, API,
> BD, migraciones ni Dashboard. Los textos históricos de abajo («en revisión», «no CLOSED», «sin commit»)
> describen el estado en su fecha y quedan superados por este bloque.

> **Corrección de interpretación (sin commit; pendiente de revisión del propietario):** la ficha única mezclaba
> Proveedor y Cliente. Ahora `MasterDataBusinessPartnerDetailPage` se parametriza por `context` y se monta en
> `/suppliers/:id` («Administrar proveedor»: Resumen, Datos generales, Configuración SRI, Compras,
> Retenciones, Subcategorías de gasto, Ubicaciones, Contactos) y `/customers/:id` («Administrar cliente»:
> Resumen, Datos generales, Clasificación, Condiciones de ventas, Ubicaciones, Contactos). Sin pestañas del
> otro rol ni «Roles»; la revocación del rol del módulo pasó al menú «Más acciones» del listado
> («Revocar rol de proveedor/cliente»). Sin cambios de backend/permisos/API/BD. Las referencias a
> `/masterdata/business-partners/:id` más abajo son históricas (ruta eliminada).
>
> **Correcciones posteriores (mismo commit local):** (1) códigos mostrados con su descripción oficial del
> catálogo (`04` = Registro Único de Contribuyentes; sin abreviatura oficial reutilizable, se conserva el
> nombre completo); (2) «Datos generales» sigue el contexto y no los roles del socio; (3) «Ver proveedor» en
> Recepción de Compras abre `/suppliers/:id`; (4) columna de acciones compartida de los listados
> (`--md-partner-actions-width`) para que «Administrar …» no se superponga a Estado a 1366/768/390/320 px.
> **Verificación:** pruebas focalizadas (mocks), `tsc`, build, arquitectura/i18n y guardrails en verde;
> navegador con API **simulada**. **Integración con backend real SIN VERIFICAR**: la API de desarrollo responde
> (`/health/live` 200) pero los endpoints de datos exigen sesión y no se dispuso de una autorizada; quedan sin
> comprobar apertura de fichas, rol doble, guardados/relecturas, permisos/errores reales, nombres del catálogo
> real y facturación/POS reales. Contrato vigente:
> [frontend.md](docs/architecture/frontend.md#ficha-de-business-partner-por-contexto-proveedor--cliente).

## (Histórico) Etapas 1–4 publicadas — ficha unificada (reemplazada por la ficha por contexto)

### Cierre de la consolidación (Etapa 5, documental; sin código funcional)

**Estado:** las cuatro etapas están implementadas, publicadas en `origin/main` y con CI en verde; el gate del
propietario sigue pendiente (no se declara CLOSED sin él). La deuda técnica de abajo es independiente y **no
bloquea** la ficha. CI-1201 (Ventas) es una incidencia ajena, con causa raíz pendiente.

| Etapa | SHA | Contenido | CI (API pública de GitHub) |
|---|---|---|---|
| 1 | `e0f1d338c` | extracción de componentes + corrección de la carrera de subcategorías | #1201 **FAILURE** (prueba de Ventas; CI-1201) |
| 2 | `9761470e8` | ficha unificada por pestañas + router de datos + protección de cambios sin guardar | #1202 SUCCESS |
| 3 | `ad6154970` | listados con «Gestionar»; retiro de modales/acciones redundantes | #1203 SUCCESS |
| 4 | `8d0298a8a` | accesibilidad, navegación, responsive e i18n (+ `ZHToggle`, `ZHConfirmModal`) | #1204 SUCCESS |

**Matriz de cierre** (una sola implementación por función; ubicación = pestaña de `/masterdata/business-partners/:id`)

| Funcionalidad | Implementación definitiva | Ubicación | Pruebas ejecutadas | Estado |
|---|---|---|---|---|
| Edición de identidad | `MasterDataPartnerWizard` embebido vía `BpGeneralSection` (único `updateBusinessPartner` en MasterData) | Datos generales | `…config` (3), wizard, `…tabs` (solo lectura) | Consolidado |
| Configuración SRI del proveedor | `SupplierSriConfigForm` | Proveedor | `…supplierSri` (6), `…config` | Consolidado |
| Condición de compras, retenciones y subcategorías de gasto | `SupplierPurchaseDefaultSection`, `SupplierRetentionDefaultsSection`, `SupplierExpenseSubcategoriesSection` | Proveedor | `…supplierSri`, `…config`, `SupplierExpenseSubcategoriesSection` (15) | Consolidado |
| Clasificación del cliente | `CustomerClassificationForm` | Cliente | `…customerClassification` (8) | Consolidado |
| Condición de ventas del cliente | `CustomerSalesSettingsForm` | Cliente | `…customerSales` (4) | Consolidado |
| Ubicaciones y contactos (CRUD, principal, activar) | `BpLocationsSection`, `BpContactsSection` | Ubicaciones / Contactos | `…test`, `…tabs`, `…i18n` | Consolidado |
| Roles: revocar | `BpRolesSection` | Roles | `…test` (3), `…navGuard` | Consolidado |
| Roles: asignar | única llamada `assignRole` (`businessPartnerFacade`); puntos de entrada: «Agregar como …» del menú de fila, búsqueda del alta (wizard) y altas rápidas | listados / «Nuevo» | pruebas de acciones de fila y del wizard | Sin copia de UI en la ficha (la ficha solo revoca; asignar queda en el listado, fuera de alcance) |
| Listados (Gestionar, activar/desactivar, otro rol) | `MasterDataCustomerListActions`, `MasterDataSupplierListActions` | `/customers`, `/suppliers` | acciones de fila, lista y páginas | Consolidado |
| Navegación, permisos y cambios sin guardar | `useUnsavedChangesGuard`, `AppRoutes`, `CompanySwitcher`, `AppLayout` | transversal | `…navGuard` (17), hook (9), `CompanySwitcher` (4), `AppLayout` (6), `App.router` (4) | Consolidado, con limitaciones |
| Accesibilidad, responsive e i18n | secciones `Bp*`, `ZHToggle`, `ZHConfirmModal`, `masterdata.bp.detail.*` | transversal | `…i18n`, `…tabs`, `ZHConfirmModal` (6); Chromium real sobre arnés temporal | Consolidado, con limitaciones |

**Implementaciones paralelas:** verificado por búsqueda en todo `frontend/src`: cada mutación de edición,
SRI, clasificación, condición de ventas, ubicaciones, contactos y revocación de roles tiene un único
consumidor en MasterData. **Excepción informada, no tocada y fuera de alcance:** las altas/ediciones rápidas
de Ventas (POS: cliente, ubicación, contacto, rol en `useSalesPage`) y de Compras (`CreateSupplierModal`) usan
`businessPartnerRegistrationFacade`, la superficie pública diseñada para esos flujos; son otra UI sobre el
mismo servicio y pertenecen a módulos CLOSED.

**Componentes retirados (Etapa 3, sin consumidores):** `MasterDataCustomerConfigModal`,
`MasterDataSalesSettingsModal`, el `SupplierConfigModal` interno de `MasterDataSuppliersPage`, el estado de
modales/edición/configuración de los hooks de listado, `editingPartner`/`startEdit` del store
(`cancelEdit` → `showList`), selectores CSS `md-supplier-config-*`, 4 claves i18n y las suites
`MasterDataCustomersPage.classification` y `MasterDataSuppliersPage.sriConfig` (cobertura migrada a la ficha).

**Deuda técnica independiente (identificada, sin implementar; no bloquea la ficha):**
1. Navegación con flechas / *roving tabindex* en `ZHTabBar` (componente de toda la app).
2. Auditoría automatizada de contraste y axe-core (no ejecutada; el entorno no permitió código remoto).
3. Accesibilidad de `ZHPromptModal` (foco inicial, Escape, trampa de Tab, nombre ARIA).
4. Rama `MasterDataBpFormFields section="review"` (sin consumidores, aún con texto fijo) y rama de edición no
   embebida de `MasterDataPartnerWizard` (sin consumidores desde la Etapa 3); mensajes de validación del esquema
   de identidad compartido con el alta.
5. Protección de navegación (BP-NAV-GUARD-01): «Salir» del overlay de bloqueo por inactividad, cierres de
   sesión del shell AdminCore y la confirmación abierta que queda al terminar la sesión (detalle en la Etapa 2).

**Verificaciones efectivamente ejecutadas en el proyecto:** pruebas focalizadas por etapa (sin suite completa)
—`src/modules/masterData` 281/281 y bloque focal 1115/1115 al cierre de la Etapa 4, y 204 archivos/2063 pruebas
de los módulos que consumen `ZHToggle`/`ZHConfirmModal`—, `tsc -b`, `npm run build`, `architecture:check`
(incluye i18n), guardrail oficial `-SkipFrontendChunk` y guardrails de staging en cada commit; CI #1202–#1204 en
verde. En Chromium real (arnés temporal con API simulada, 1366/768/375/320 px): responsive, teclado, ARIA,
enlaces profundos y confirmación al salir. **No se ejecutó E2E con backend real ni auditoría axe-core.**

### Etapa 4 — accesibilidad, navegación, responsive e i18n de la ficha (commit `8d0298a8a`, CI #1204 SUCCESS)

Solo frontend: sin backend, API, permisos, rutas, base de datos ni Dashboard. Se distingue entre lo
**verificado en Chromium real** (Playwright sobre un arnés temporal que monta la ficha real con API
simulada, router de datos con hash, anchos 1366/768/375/320 px; el arnés y su servidor se eliminaron) y lo
**automatizado en jsdom** (que no calcula layout). Las comprobaciones en navegador **no son E2E** (sin
backend real ni `AppLayout`/menú lateral).

**Problemas encontrados y corregidos**

| # | Problema demostrado | Evidencia | Corrección |
|---|---|---|---|
| 1 | «Volver» usaba `navigate(-1)`: tras recorrer pestañas retrocedía pestaña a pestaña, no al listado | automatizado + navegador | `state.from` (mecanismo de `UserConfigPage`): «Gestionar» pasa el listado de origen, se conserva al cambiar de pestaña y al normalizar `?tab=`; sin origen, listado del rol |
| 2 | Cada pestaña declaraba `aria-controls` hacia un panel inexistente hasta visitarla (5 referencias ARIA colgantes) | navegador + automatizado | el contenedor del panel existe siempre; el contenido se monta al visitarla |
| 3 | 5 interruptores `ZHToggle` (DS) sin nombre accesible (SRI ×2, retenciones ×3) | navegador + automatizado | `aria-labelledby`/`aria-describedby` en `ZHToggle` (aditivo; lo usan 32 pantallas) |
| 4 | Iconos «add» de «Nueva ubicación»/«Nuevo contacto» formaban parte del nombre accesible | navegador + automatizado | `aria-hidden` |
| 5 | Filtro de ubicaciones sin nombre accesible | navegador + automatizado | `aria-label` |
| 6 | `ZHConfirmModal` (DS, `message.confirm`): el foco no entraba al diálogo, Tab recorría el fondo, Escape no cerraba y el `alertdialog` no tenía nombre | navegador + 6 pruebas | foco inicial en «Cancelar», Escape cancela, trampa de Tab, retorno del foco, `aria-labelledby`/`describedby` e icono `aria-hidden` (el clic en confirmar/cancelar/fondo no cambia) |
| 7 | Ubicaciones en móvil: el correo largo se cortaba en el borde de la tarjeta, iconos apilados sobre el texto y a 320 px «Nueva ubicación» quedaba recortado | **solo navegador** (capturas) | `flex-wrap` y `overflow-wrap` en la tarjeta y en la cabecera de sección |
| 8 | Textos fijos en español en el alcance de la ficha (~230) | automatizado (es/en, sin claves ni `{{x}}` visibles) | claves `masterdata.bp.detail.*` (217, paridad es/en) con fábrica de esquema `t` para los mensajes de Zod de ubicación/contacto |
| 9 | Latente: las primeras claves con parámetros usaban `{x}` en vez de `{{x}}` (se habría mostrado la llave literal) | automatizado | corregido y cubierto por la suite i18n |

**Verificado sin cambios (navegador real):** teclado (Tab alcanza las 7 pestañas, Enter/Espacio activan, el
foco permanece en la pestaña y el contorno es visible); sin desbordes ni errores de consola en las 7 pestañas
a 1366/768/375/320 px (la barra de pestañas se desplaza y mantiene visible la activa); enlaces profundos y
normalización de `?tab=` inválido; Atrás del navegador entre pestañas; confirmación única al salir con
cambios (cancelar conserva ruta y valor, cambiar de pestaña no pregunta, descartar navega).

**Limitaciones y casos no cubiertos (informados):** las flechas no mueven entre pestañas (el `ZHTabBar` oficial
usa botones sin *roving tabindex*; no se modifica un componente de toda la app sin decisión); **no se midió el
contraste ni se ejecutó axe-core** (el entorno no permitió descargar/ejecutar código remoto; sin copia local ni
dependencia), solo se comprobó por script el nombre accesible de controles; `ZHPromptModal` tiene las mismas
carencias de foco/Escape que tenía la confirmación y no pertenece a la ficha; rama muerta
`MasterDataBpFormFields section="review"` (sin consumidores, aún con texto fijo) y mensajes de validación del
esquema de identidad compartido con el alta (siguen en español) quedan como deuda; los rótulos que entrega el
backend (tipo/propósitos de ubicación, rol) son datos del servidor, no textos de interfaz.

**Gate del Design System (`ZHToggle`, `ZHConfirmModal`):** cambios revisados línea a línea (aditivos: ids
`useId`, `aria-labelledby/describedby`, `aria-hidden` del icono, foco inicial en «Cancelar», Escape, trampa de
Tab y retorno del foco; confirmar/cancelar/clic en el fondo sin cambios). Compatibilidad verificada con las
pruebas de **todos los módulos que los consumen** (access, accounting, admin-core, admin/access-sessions,
branches, caja, configuracion, emissionPoints, establishments, expenses, initialLoad, inventory, items,
masterData, pricing, purchases/components, Ventas emisión y forma de pago, DS): 204 archivos, 2063 pruebas
verdes; `ZHConfirmModal.test.tsx` (6) cubre foco inicial/retorno, Escape, Tab/Shift+Tab, nombre/descripción
ARIA y el comportamiento por clic. Foco, Escape y Tab también comprobados en Chromium real (arnés temporal
con API simulada). **No se ejecutó E2E con backend real ni auditoría axe-core.**

**CI:** **#1203 — SUCCESS** sobre `ad6154970` (Etapa 3): 8 jobs (perfil selectivo; backend y publish omitidos),
todos los ejecutados en verde. **CI-1201** se mantiene como incidencia independiente de **Ventas**
(`SalesCancelCollectionConcurrencyTests…`, HTTP 422 en lugar de 201; causa raíz pendiente); no se tocó Ventas.

**Pruebas (focalizadas, sin suite completa):** `src/modules/masterData` 281/281; bloque focal (masterData +
`components` + `hooks` + rutas + `App` real + `CreateSupplierModal`) 1115/1115 ×2; pantallas con interruptores o
confirmaciones (access, accounting, items, purchases, sales emisión/forma de pago, caja, inventario, carga
inicial, DS) verdes; `tsc -b`, `npm run build`, `architecture:check` (incluye i18n) y guardrail oficial
`-SkipFrontendChunk` PASS (wizard 622/647).

### Etapa 3 — los listados dejan de administrar; la ficha es el único punto (commit `ad6154970`, CI #1203 SUCCESS)

En Proveedores y Clientes, «Ver» pasa a **«Gestionar»** (abre `/masterdata/business-partners/:id`, con
`aria-label` «Gestionar: razón social (identificación)») y se retiran del listado **Editar**, **Config SRI**,
**Empresa** y **Clasificación**; quedan **Más acciones → Asignar/Agregar el otro rol, Activar y Desactivar**,
con las mismas condiciones de permiso/estado, confirmaciones en los handlers de la página, foco de retorno y
navegación por teclado. El menú aparece solo si tiene ítems. Solo frontend: sin backend, API, permisos,
rutas, base de datos ni Dashboard.

- **Dónde está ahora cada función retirada** (componentes de las etapas 1–2, sin duplicados): Editar →
  *Datos generales* (wizard embebido); Config SRI, condición de compras, retenciones y subcategorías →
  *Proveedor*; Empresa (condición de ventas) y Clasificación → *Cliente*; ubicaciones y contactos →
  *Ubicaciones*/*Contactos*; revocar rol → *Roles*. Los permisos reales (`update`, `configure-company`,
  `disable`) y los guardados independientes de la Etapa 2 no cambian.
- **Código retirado (verificadas las referencias en todo `frontend/src`, E2E y docs; sin otros
  consumidores):** `MasterDataCustomerConfigModal`, `MasterDataSalesSettingsModal` y el `SupplierConfigModal`
  interno de `MasterDataSuppliersPage`; en los hooks de listado todo el estado de modales/edición/config
  (`openSupplierConfig`, `openCustomerConfig`, `openSettings`, `save*`, `update*`, `editBp`, `modal*`,
  `canConfigure`); en el store `editingPartner` y `startEdit` (`cancelEdit` pasa a `showList`); las props
  `onClose`/`error` ya sin uso de los formularios; los selectores CSS `md-supplier-config-*`; y las claves
  i18n `masterdata.customers.action.company/classification` y `masterdata.suppliers.listAction.edit/sri`
  (se añade `…listAction.manage`). `MasterDataPartnerWizard.onSubmitUpdate` pasa a opcional (solo lo usa la
  edición embebida). **No se retira** la rama de edición no embebida del wizard (sigue cubierta por sus
  pruebas y por `CreateSupplierModal`/ficha); queda como deuda menor candidata a una limpieza propia.
- **Pruebas:** las suites de acciones de fila se reescriben (Gestionar, menú reducido, permisos, `saving`,
  teclado y foco) y la cobertura de los modales se **migra** a la ficha en lugar de perderse: clasificación
  del cliente (8, BUG-CUSTOMERS-CLASSIFICATION-01), condición de ventas (4, CUSTOMER-SALES-SETTINGS-UX-FIX-01),
  Config SRI y retenciones (6). `src/modules/masterData` 271/271 en 6 corridas; bloque focal
  (masterData + hooks + `AppLayout`/`CompanySwitcher` + rutas + `App` real + `CreateSupplierModal`) 340/340
  ×2; `tsc -b`, `npm run build`, `architecture:check` (incluye i18n) y guardrail oficial
  `-SkipFrontendChunk` PASS; el wizard queda en 622 líneas (techo ADR-047 647, sin cambios en el JSON).

**CI de las etapas 1–2** (API pública de GitHub, solo lectura; sin credenciales no hay logs):
- **#1202 — SUCCESS** sobre `9761470e8` (Etapa 2 + BP-NAV-GUARD-01): 8 jobs (perfil selectivo; backend y
  publish omitidos), todos los ejecutados en verde. El gate del propietario sigue pendiente.
- **#1201 — FAILURE** sobre `e0f1d338c` (Etapa 1): incidencia **CI-1201**. Falló
  `backend / Backend (api)` (y por tanto `CI gate`); los 18 jobs restantes pasaron, incluidos los de
  frontend. Fallo localizado en una prueba de integración de **Ventas**:
  `SalesCancelCollectionConcurrencyTests.Cancel_y_devolucion_con_credito_a_CxC_simultaneas_no_se_bloquean_y_quedan_consistentes`
  — respondió HTTP 422 en lugar de HTTP 201; 1724 de 1725 pruebas correctas. **Causa raíz pendiente de
  determinar** (sin investigar ni modificar Ventas en esta entrega). El run fue de perfil completo (21 jobs)
  porque el commit tocó `architecture-grandfather.json` (CI-SELECTIVE-ARCHITECTURE-01); el commit no cambió
  backend, y #1200 y #1202 pasaron. No se atribuye a Business Partners.

### Etapa 2 — ficha unificada (`/masterdata/business-partners/:id`) — commit `9761470e8`, CI #1202 SUCCESS

La ficha existente pasa a ser el centro único de administración de Proveedores y Clientes, **reutilizando**
los componentes de la Etapa 1 (sin pantallas, formularios ni servicios paralelos). Solo frontend: sin
backend, API, permisos, rutas, base de datos ni Dashboard. **Los listados de Clientes y Proveedores y sus
modales no se tocaron en esta etapa**; sus accesos se retiraron en la Etapa 3.

- **Pestañas** (`ZHTabBar`, `bpDetailTabs.ts` como fuente única): Resumen, Datos generales, Proveedor
  (solo con rol Supplier activo), Cliente (solo con rol Customer activo), Ubicaciones, Contactos y Roles.
  `?tab=` permite enlaces profundos; una pestaña inexistente o de un rol no activo cae en Resumen y la URL
  se normaliza (sin normalizar mientras la ficha carga). Al revocar un rol su pestaña desaparece.
  Accesibilidad: `tablist` con nombre, `aria-controls`/`aria-labelledby` entre pestaña y `tabpanel`; las
  pestañas visitadas permanecen montadas (ocultas) para conservar sus formularios. i18n es/en
  (`masterdata.bp.detail.*`); los estilos reutilizan el diseño responsive del modal (`md-bp-config-*`).
- **Datos generales:** con `businesspartners.update` reutiliza `MasterDataPartnerWizard` en modo `embedded`
  para editar la identidad (mismo formulario, esquema y PUT que la edición del listado); sin permiso, los
  mismos datos en solo lectura. En esta combinación nueva (`embedded` + edición) la identificación queda
  bloqueada (el PUT no la modifica) y no se exige ni muestra «Tipo de Proveedor» (es de alta y se edita en
  la pestaña Proveedor); los demás flujos del wizard no cambian.
- **Proveedor:** `SupplierSriConfigForm`, `SupplierPurchaseDefaultSection`,
  `SupplierRetentionDefaultsSection` y `SupplierExpenseSubcategoriesSection`, cada uno con su guardado
  independiente. **Cliente:** `CustomerClassificationForm` y `CustomerSalesSettingsForm`.
- **Permisos reales** (los de los controladores): `update` → identidad, configuración SRI, clasificación,
  ubicaciones y contactos; `configure-company` → condición de compras, retenciones predeterminadas y
  condición de ventas; `disable` → revocar rol y desactivar. Lo que el usuario puede consultar pero no
  modificar se muestra en solo lectura (aviso, campos deshabilitados y sin acciones). Los componentes
  reciben `readOnly` opcional (por defecto igual que antes), así que los modales no cambian.
- **Empresa activa:** las secciones por empresa se remontan y la ficha se relee al cambiar de empresa.
- **Cambios sin guardar (BP-NAV-GUARD-01, publicado en `9761470e8`):** `onDirtyChange` en los formularios de
  cada sección y un único hook, `useUnsavedChangesGuard` (`hooks/`), con los mecanismos oficiales de React
  Router: `useBlocker` + `message.confirm` + `beforeunload`. Para habilitar `useBlocker`, `App.tsx` migra de
  `BrowserRouter` a `createBrowserRouter` + `RouterProvider` con una ruta comodín (`path="*"`) que renderiza
  el árbol declarativo existente, movido sin cambios a `AppRoutes.tsx` (rutas, `ProtectedRoute`/guards,
  layouts, `GlobalNavigatorRegistrar` y permisos intactos; sin rediseño de rutas). Cubre menú lateral,
  Atrás/Adelante, enlaces internos, «Volver» y cualquier cambio sin guardar en las secciones de la ficha
  (identidad, SRI, compras, clasificación y ventas); una sola confirmación por navegación bloqueada;
  `?tab=` (misma ruta) nunca bloquea. «Volver» ya no confirma por su cuenta (lo hace el bloqueador).
  Corrección asociada: cada guardado exitoso remonta el formulario con lo persistido (antes, si la relectura
  devolvía los mismos valores, el formulario quedaba «sucio» y pedía confirmar sin motivo).
  **Cierre de la protección (acciones voluntarias y eventos automáticos):** el mismo hook es la fuente
  única de cambios pendientes (registro del módulo que leen el bloqueador, `beforeunload` y las acciones
  voluntarias) y expone `useDiscardConfirmation()` / `releaseDiscardApproval()`. Antes de ejecutar se
  consulta y, con cambios pendientes, se muestra la confirmación oficial una sola vez (clics repetidos,
  router y acción comparten la misma): **cambio de empresa** (`CompanySwitcher`, antes de `switchCompany`),
  **cerrar sesión** (`AppLayout`, antes de `logoutSession()`) y **volver al Admin Core** (`AppLayout`, antes
  de `returnToGlobal()`). Cancelar no ejecuta nada y conserva empresa, sesión y formulario; confirmar deja una
  aprobación que evita la segunda confirmación del router en la navegación siguiente y se libera al
  terminar (éxito o fallo). Sin cambios pendientes el comportamiento no cambia.
  **Eventos automáticos nunca se bloquean:** 401 tras refresh fallido (`fullLogout()` + `location.href`),
  expiración, revocación y logout remoto dejan primero la sesión sin autenticar; con la sesión inactiva
  ni `useBlocker` ni `beforeunload` intervienen (incluida la navegación a `/login` del `ProtectedRoute`),
  no se restaura ninguna sesión y una confirmación que estuviera abierta queda sin efecto. La inactividad
  solo muestra el overlay de bloqueo (no navega ni cierra la sesión).
  **Casos no protegidos (deliberado, informados):** (1) «Salir» del overlay de bloqueo por inactividad
  (`SessionLockOverlay`): es una pantalla de seguridad con el formulario oculto, no se apila una
  confirmación sobre ella (ambos usan `z-index: 1000`; el usuario conserva «desbloquear» con su contraseña);
  (2) cierres de sesión del shell AdminCore (`AdminCoreLayout`, `AdminCoreCompanyCreatePage`): ninguna
  pantalla de ese shell registra cambios pendientes; (3) la confirmación que quedara abierta cuando termina
  la sesión no se cierra sola (el servicio de mensajes no ofrece cierre programático): responderla no tiene
  efecto. Las subcategorías de gasto solo guardan con su propio botón (no registran cambios pendientes).
  **BP-NAV-GUARD-01 — CLOSED** por [aprobación del propietario](#aprobaciones-del-propietario--2026-11-26)
  (2026-11-26) con estas limitaciones; sin E2E con API real.
- **Subcategorías de gasto (permisos):** `SupplierExpenseSubcategoriesSection` conserva
  `masterdata.businesspartners.configure-company` para modificar: solo es editable con
  `canEdit && catalog !== null`; casillas, búsqueda, «Guardar subcategorías» y «Quitar restricción» (única
  vía a `apply`/PUT) existen únicamente en ese caso; con solo `view` se muestra la lista de solo lectura. El
  backend (sin cambios) exige el mismo permiso en el PUT y solo entrega `catalog` con él. La ficha no
  evalúa otro permiso para esta sección. Regresiones añadidas (con `update` y sin `configure-company`, o
  con catálogo presente pero sin el permiso: sin controles ni PUT; con el permiso: edita y guarda con su
  PUT); verificadas con mutación (quitar `canEdit` las hace fallar).
- **ADR-047:** `MasterDataBusinessPartnerDetailPage.tsx` 274 líneas; archivos nuevos ≤ 442; el wizard pasa
  de 611 a 621 (techo vigente 647, sin cambios en `architecture-grandfather.json`).

Validación (focalizada, sin suite completa): `src/modules/masterData` 278/278 en 3 corridas (incluye
49 pruebas nuevas de la ficha, 17 de ellas de BP-NAV-GUARD-01; además 4 del `App` real con el router de datos en `src/App.router.test.tsx`: pestañas por rol, enlaces profundos, accesibilidad, solo lectura, cambio de empresa,
cambios sin guardar, edición de identidad, configuración de Proveedor/Cliente y permisos), consumidor
del wizard `CreateSupplierModal` 4/4, `tsc -b` PASS, ESLint 0 errores, `architecture:check` PASS
(incluye i18n), `npm run build` OK y guardrail oficial `-SkipFrontendChunk` OK. Limitaciones: sin E2E
ni verificación visual en navegador real (responsive comprobado por estructura: `ZHTabBar`
desplazable y rejilla `auto-fit`); un RUC/cédula histórico inválido bloquea guardar la identidad,
igual que en la edición del listado.
Cierre de BP-NAV-GUARD-01: 19 pruebas más (hook 9, `CompanySwitcher` 4, `AppLayout` 6); bloque focal de
guard + sesión + rutas + `App` real 119/119, `masterData` 278/278 ×3, `tsc -b`, `npm run build`,
`architecture:check` y guardrail oficial `-SkipFrontendChunk` PASS.

### Etapa 1 — extracción de componentes (commit `e0f1d338c`; CI #1201 FAILURE: prueba de integración de Ventas, causa raíz pendiente; ver CI-1201)

Preparación de la consolidación de Proveedores y Clientes: **solo extracciones sin cambio funcional**
(`frontend/src/modules/masterData/`). Sin backend, API, permisos, base de datos, rutas, contratos ni
Dashboard; los modales actuales se conservan.

- **Proveedores:** `SupplierSriConfigForm` (formulario SRI) y `SupplierRetentionDefaultsSection`
  (retenciones predeterminadas); se reutilizan `SupplierPurchaseDefaultSection` (sin cambios) y
  `SupplierExpenseSubcategoriesSection` (solo la corrección de carrera indicada abajo). `MasterDataSuppliersPage.tsx`: 811 → 313 líneas.
- **Clientes:** `CustomerClassificationForm` (clasificación) y `CustomerSalesSettingsForm` (condición
  de ventas); `MasterDataCustomerConfigModal` y `MasterDataSalesSettingsModal` quedan como marco
  `ZHModal` + formulario.
- **Ficha compartida:** `BpLocationsSection` (+ `BpLocationCard`, `BpLocationFormFields`,
  `bpLocationForm.ts`) y `BpContactsSection`. `MasterDataBusinessPartnerDetailPage.tsx`: 1221 → 292.
  `saving`, `actionError` y la recarga siguen en la página (sin estado duplicado); las secciones
  permanecen montadas al cambiar de pestaña. Único cambio visible: los emojis de teléfono/celular de las
  tarjetas se mostraban corruptos (`ðŸ“ž`) y se escriben correctamente.
- **ADR-047:** se retiran de `architecture-grandfather.json` las excepciones de ambas páginas (≤ 500
  líneas, obsoletas por regla del ADR); el inventario vigente queda en 29 entradas. Todo archivo nuevo
  cumple 500 (máximo `BpLocationsSection` 369).

Validación (focalizada, sin suite completa): `tsc -b` PASS; ESLint de `masterData` 0 errores;
Vitest `src/modules/masterData` 229/229 ×5; `architecture:check`
PASS (0 nuevas) y guardrail oficial `-SkipFrontendChunk` OK. Durante la extracción una prueba existente
detectó y se corrigió una regresión (cierre del modal de ventas tras guardar).

**EXPENSE-SUPPLIER-SUBCATEGORIES-EDITS-RACE-01 — CORREGIDO** (autorizado por el propietario; sin backend,
API, permisos, rutas ni contratos). Causa: en `SupplierExpenseSubcategoriesSection`, el efecto
`useEffect(() => { setOverride(null); setEdits(null); }, [bpId, config.data])` corría tras el commit del
GET; un clic hecho entre ese commit y el vaciado de efectos pasivos se encolaba y el efecto lo borraba
(`edits = null`). Era también la causa de la intermitencia de su prueba (un test distinto fallaba por
corrida bajo carga). Corrección mínima: se elimina el efecto; la respuesta del PUT (`override`) y las
ediciones (`edits`) quedan ligadas al proveedor y a la respuesta del GET (`source`) sobre la que se
hicieron y solo aplican mientras ambos coincidan, por derivación en el render. Cambiar de proveedor o
refetch por cambio de empresa/contexto las descarta como antes; guardar y «Quitar restricción» no cambian.
Efecto lateral correcto: una respuesta de PUT tardía de otro proveedor ya no se muestra en el actual.
Regresión: `conserva la edición hecha en cuanto aparece la lista` (MutationObserver, microtarea tras el
commit y antes de los efectos pasivos) **falló 5/5 contra el código anterior (20 ms, sin timeout)** y pasa
con la corrección; además, cambio de proveedor descarta ediciones y tras guardar se muestra lo devuelto
por el PUT. Sin subir timeouts ni debilitar aserciones. La intermitencia no se reprodujo: componente
15/15 en 8 corridas y `src/modules/masterData` 229/229 en 5 corridas completas (antes ~1 de cada 2
fallaba).

## Conciliación GitHub Actions — 2026-11-14

API de GitHub consultada directamente: workflow `ci.yml`, `head_sha`, estado
`completed` y conclusión. Al iniciar: árbol limpio; `main`, `origin/main` y HEAD
remoto consultado por API coinciden en `00bdef9109aa4e1e14bbe245821208ba24eb6e3e`.
Cada fila acredita su SHA específico; no convierte fallos anteriores en éxitos.

| Entrega | CI confirmado | SHA específico |
|---|---|---|
| CI-1169, fix UTF-16 | [#1170 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/43315648217) | `7be7d3a5df02bdee221dca692355b993b602de2d` |
| OpenAPI Fase 2D | [#1176 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/43432125954) | `a7dc4e05e1ced0c3fe7ee4c84583d73b2285df4f` |
| Conciliación OpenAPI | [#1177 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/43459349094) | `1f1897b0832cd16f249f791cdde6088f0c37bc1f` |
| API-DOC-F35-L1 | [#1178 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/43468865592) | `25578cf0202eb41ab9e9a8d3868571ff5be2777c` |
| API-DOC-F14-L2 | [#1179 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/43472868076) | `01fd562bc8d986d73e87bbb31a58e937674611c8` |
| API-DOC-F09-L3C1 | [#1180 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/43484239523) | `9b2c02f75dca6bc9d447165c618a4a5dca47b0b3` |
| API-DOC-F01-L3C2 | [#1181 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/43498273732) | `cba7e44d47ce16651db062cdf023d6e3a1575f80` |
| API-DOC-F02-L3C3 | [#1182 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/43506570164) | `93f422ecbacf1e4631be34156463aabd900fa335` |
| SEC-SUSP-01 | [#1183 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/43521709858) | `36a3a174e50d3aa08fe26b035d028ccaaa6d7d60` |
| SEC-SUSP-02b | [#1184 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/43524490439) | `690c1feb58668419d5d3f134b389b091c0c493d4` |
| API-DOC-B-MSG | [#1185 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/43534240255) | `5018af172232e3cc7e08beb32544fdeb6bc06bc8` |
| API-DOC-B-SALES | [#1186 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/43536949530) | `3619fc990afbd42b326fbb865a91fa5fea9fee12` |
| API-DOC-B-BP | [#1187 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/43540169760) | `76df485dfc9695d108e365a8ce8d921eb393079d` |
| PURCHASES-MANUAL-SUPPLIER-ROLE-ACTIVE-01 | [#1188 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/43541996738) | `b00fca45d28b2e1c6c4524398034d27e990cbf2e` |
| SEC-A01-INFRA-01 | [#1189 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/43544821520) | `eb997328cea538cdec3d8d7de324cc699ab9ff6f` |
| Listados compartidos/i18n Gastos | [#1190 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/43549112680) | `1d1099036c7553a1acf2ee8c1e615185589484d5` |
| EXPENSE-UX-01 | [#1191 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/43552516292) | `dafdd7bdcacac8c7486e46b0f293eda8b3aec61c` |
| EXPENSE-BACKEND-01 | [#1192 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/43555901050) | `66b271f0d7b0cd6c5a984db9d9c877a110e30ddb` |
| EXPENSE-UI-02 Gastos/XML | [#1193 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/43597020621) | `00bdef9109aa4e1e14bbe245821208ba24eb6e3e` |

CI aprobado, aceptación del propietario, cierre funcional y preparación productiva
son estados distintos. Las entregas con aceptación ya registrada y CI aprobado salen
de WORK_QUEUE; F-01 y CI-1169 conservan su gate del propietario pendiente. B2 backend
sigue no autorizado, fuera de la cola activa y visible en EXPENSE-UX-01. Ninguna fila
acredita despliegue ni preparación para producción.

Incidencias históricas conservadas: #1166 (`4f0db58f9`), #1168 (`775ff09b1`),
#1169 (`c198fd3dc`), #1173 (`802b1f671`) y #1174 (`a8c8ee184`) concluyeron `failure`.
#1170 solo acredita el fix UTF-16. La API confirma #1171
(`494fc895338f2df6a2aa08596b8c742dc6614dc9`, run `43324454747`): intento 1
`failure` en `backend / Backend (infrastructure-06)` (job `131554614942`) y `CI gate`;
intento 2 `success`. Se concilian ambos resultados sin borrar el fallo original.
La causa Redis sigue pendiente de investigación independiente.

Los registros antiguos «sin commit» o «pendiente Git/CI» fuera de estas entregas
(imágenes de Ítems, UIUX, RESP-01 y evidencias históricas) requieren aún trazar su
commit específico y aceptación; no se cierran con un CI posterior ni se reabren por
esta conciliación. Se conserva explícitamente esa limitación de verificación.

Actualización 2026-11-26: imágenes de Ítems y los registros UIUX/FUNC del 05–06/11 quedan trazados a su commit y CI
en sus propias secciones; RESP-01 y las demás evidencias históricas conservan la limitación. F-01 y CI-1169 quedan
después CLOSED por [aprobación del propietario](#aprobaciones-del-propietario--2026-11-26).

## CI-1196 — Refresh concurrente — CORREGIDO (`e8c067146`); CI #1197 SUCCESS

BUG REAL reproducido con la prueba HTTP focalizada y PostgreSQL efímero: dos respuestas 200 para el mismo token. Causa: la lectura
previa de SEC-SUSP-02b deja el token seguido por el contexto EF y la consulta de rotación reutilizaba esa instancia obsoleta; además
la transacción no bloqueaba el predecesor entre procesos. `RefreshTokenRepository.TryRotateAsync` aplica `FOR UPDATE` parametrizado y
`ReloadAsync` dentro de la transacción antes de validar y persistir revocación + sucesor (patrón de Caja). Sin dependencias,
esquema, relajación de aserciones ni cambios al handler de auth. Contrato vigente: [Seguridad](docs/architecture/security.md#refresh-rotation).

Evidencia: control negativo con el repositorio original — las dos regresiones fallan (HTTP: dos 200; repositorio con contextos
precargados: dos éxitos) y pasan con el arreglo; `RefreshTokenNoOrphanSuccessorTests` 12/12 en 5 corridas consecutivas; refresh/auth
(`RefreshTokenNoOrphanSuccessorTests`, `RefreshTokenServiceTests`, `AuthRefreshCookieContractTests`, `AuthControllerTests`) 79/79;
Application (`RefreshTokenHandlerTests`, Logout, OperateCompany, Reauthenticate) 30/30; `ERP.Architecture.Tests` 145/145; guardrail
oficial OK. Reuso tardío, ventana de gracia y revocación de familia no cambian.

CI: #1196 (`f99332051`) FAILURE en `backend / Backend (api)`; el log del job no es accesible sin autenticación, de modo que la
aserción exacta no se confirmó y el defecto anterior es la causa atribuida por reproducción local. CI #1197 (`e8c067146`, incluye este
arreglo y la Fase 3 de subcategorías) **SUCCESS** (confirmado en Actions por API sobre ese SHA).

## EXPENSE-SUPPLIER-SUBCATEGORIES-01 — Proveedor ↔ subcategorías de Gastos — CLOSED (2026-11-26); fases 1–3 publicadas (2026-11-14)

[Diseño](docs/decisions/EXPENSE-SUPPLIER-SUBCATEGORIES-DESIGN-01.md) (D1–D10 aprobadas; D4 completada, ver abajo).
Comportamiento vigente en la SSOT [Gastos](docs/architecture/expenses.md); este registro solo lleva estado, gates y evidencia.

**Cierre:** el propietario aprobó el cierre técnico y documental de la fase 4 el 2026-11-26
([aprobaciones](#aprobaciones-del-propietario--2026-11-26)). No acredita E2E ni validación con API real; las
limitaciones de abajo se conservan.

| Fase | Commit (en `origin/main`) | CI | Alcance |
|---|---|---|---|
| 1 — esquema, backend y validación en Gastos | `72a9afc3d` | #1195 SUCCESS | Dos tablas en `InitialProductionBaseline` (+ Designer + ModelSnapshot, solo adiciones, sin migraciones incrementales; `has-pending-model-changes` limpio); `GET`/`PUT` `…/{bpId}/expense-subcategories`; política única de modos; auditoría ADR-022; `ExpenseDraftRules`. |
| 2 — ficha del proveedor | `f99332051` | #1196 FAILURE (ver CI-1196) | `SupplierExpenseSubcategoriesSection`; ampliación aditiva del `GET` con `catalog` (solo `configure-company`, sin cuentas). |
| 3 — formulario de Gastos | `f4a0bc483` | #1197 SUCCESS (sobre `e8c067146`) | `useExpenseSupplierScope` + `expenseSupplierScopeModel` (manual y XML); autorización del `GET` por `masterdata.businesspartners.view` o `expenses.documents.create`/`update` (autorizador runtime en el caso de uso; sin permisos nuevos). |
| CI-1196 | `e8c067146` | #1197 SUCCESS | Rotación atómica de refresh (sección anterior). |

Decisiones adicionales aprobadas: lectura del `GET` por Proveedores o por captura de Gastos con `catalog` exclusivo de configuración;
confirmar un borrador ya guardado no depende de la lectura de la restricción (D7); lectura fallida ⇒ aviso y guardar bloqueado, nunca el
catálogo completo. Una lectura fallida tras cambiar de empresa ya no reutiliza el alcance anterior (BUG REAL de la revisión de Fase 3,
reproducido por prueba y corregido).

Validación (focalizada, sin suite completa ni Dashboard):
- Backend: `ERP.Domain.Tests` 4/4; Application de subcategorías 20/20 y Gastos (`SupplierExpenseSubcategories*` + `ExpenseDocument*`) 127/127;
  PostgreSQL real 11/11 (reemplazo, reactivación sin duplicar, modos, aislamiento A/B, otra empresa → 404, índice único, dos `PUT`
  concurrentes, auditoría, catálogo solo con permiso); HTTP real con autorizador runtime y contrato del controlador 16/16 (lectura
  por Proveedores o captura de Gastos, solo configurar recibe `catalog`, demás perfiles 403, escritura de Gastos denegada, sesión
  obligatoria, empresa ajena rechazada); `ERP.Architecture.Tests` 145/145; `tools/ci/test_backend_tests.py` 17/17 (clase registrada en `infrastructure-03`).
- OpenAPI: el intento amplio de la revisión de Fase 3 se interrumpió por un timeout Npgsql en el arranque del fixture
  (`FirstRunOwnershipCoordinator`), antes de evaluar el contrato, y el focalizado también falló en el arranque (timeout del daemon
  Docker y luego Npgsql): sin PASS acreditado en ese momento y sin modificar timeouts ni First Run. En la ejecución posterior
  `ERP.API.Tests` OpenAPI + contrato **118/118 PASS** (19 min 12 s; inventario 520 operaciones, sin endpoints nuevos); ambos resultados se conservan.
- Frontend: `masterData` + `expenses` + `i18n` 43 archivos / 436 pruebas unitarias y 6 visuales Chromium PASS (sección del proveedor 9/9;
  `ExpenseDocumentFormPage.supplierScope` 12/12; modelo 6/6); `tsc -b` y `tsc --noEmit`, build, ESLint (0 errores), `architecture:check`
  199/199 y guardrail oficial PASS (techos ADR-047 sin aumentar). Sin E2E de aplicación.
- Una corrida amplia previa de la clase de contratos mostró 7 `Contratos_representativos…` ajenos que pasan aislados.

**D4 — COMPLETADA (2026-11-14):** `erp_zh_dev` (PostgreSQL 16.14, contenedor `postgreszh`, puerto 5435) fue recreada por el propietario y
auditada en solo lectura. Historial de migraciones: única `20261101012214_InitialProductionBaseline`, sin incrementales. Resultado:
**esquema correcto, sin diferencias críticas ni importantes**.
- Modelo: `has-pending-model-changes` limpio. Comparación estática del script SQL de EF contra `pg_dump -s`: 219 tablas esperadas presentes
  (más `install_data_scripts`, creada en ejecución por `InstallDataBootstrapService`, y las 12 de Hangfire, ajenas al modelo EF); columnas
  (tipo, nulabilidad, defaults) sin diferencias; 276 FK, 47 CHECK, índices y el `EXCLUDE` coinciden (solo difiere el formato del texto).
- Objetos SQL raw: los 11 de [DATABASE](docs/DATABASE.md#objetos-raw-sql-fuera-del-modelo-ef) existen (3 funciones con cuerpo igual al de la
  baseline, 6 triggers, `pg_trgm`/`btree_gist`, índices, `ck_items_nature`, `ex_accounting_periods_company_no_overlap`, `background_job_progress`).
- Tablas nuevas: `master_supplier_expense_subcategories` (3 FK `RESTRICT`, único sin filtro por `is_active`: baja lógica y reactivación) y
  `supplier_expense_subcategory_audit` (sin FK, como las demás `*_audit`) coinciden con su configuración EF; vacías.
- Pruebas focalizadas **34/34 PASS** (`RawSqlDatabaseObjectsSurviveMigrationSquashTests` 2/2; `RawSqlDatabaseObjectsBaselineIntegrationTests` +
  `SupplierExpenseSubcategoriesPostgreSqlTests` 32/32, con su propia base de prueba).
- Observación menor, sin impacto funcional: los cuerpos de las 3 funciones plpgsql contienen `\r` porque el working tree Windows
  (`core.autocrlf=true`) tiene las migraciones en CRLF, aunque el índice git está en LF; la lógica es idéntica.
- Limitaciones: la comparación fue estática (no se pudo crear una base de referencia recién migrada; el sistema denegó el `CREATE DATABASE`).
  Los CHECK se compararon por nombre y conteo (equivalencia de texto revisada solo en los impresos); los datos sembrados `HasData` se
  comprobaron por presencia, no fila a fila; el aislamiento tenant/empresa no se verificó a nivel de datos. Sin suite completa, sin E2E.
  `erp_zh_test` está desactualizada (otro historial) y no se usó como referencia.

`FEATURES.md` no se actualiza: la capacidad extiende Gastos/Proveedores sin
añadir fila de catálogo (un cambio del catálogo exige conciliar el registro del Dashboard, que no se regenera aquí).

## EXPENSE-UI-02 — Gastos/XML — CIERRE TÉCNICO, CI #1193 SUCCESS

> **Marca 2026-11-26 — ACEPTADO:** [aceptación del propietario](#owner-acceptance-01--aceptaciones-funcionales-del-propietario--aceptado-2026-11-26). Supera la aceptación visual pendiente descrita abajo.

Publicado en `00bdef9109aa4e1e14bbe245821208ba24eb6e3e`: aviso compacto persistente
de diferencias con el XML y advertencia tras ingresar importes, sin repetirla por
cada render; origen XML visible, ayudas contextuales, traducciones y disposición
responsive del formulario. Alcance comprobado en el diff publicado; se conserva el
bloqueo de guardado por diferencias y las reglas fiscales y contables existentes.

CI #1193: 20 jobs `success`, incluido `CI gate`; `publish` omitido. Cierre técnico
acreditado. La aceptación visual del propietario no consta en STATUS; confirmarla
antes de declarar cierre funcional. El CI no acredita ejecución del E2E responsive
(no aparece como job), despliegue ni preparación productiva. No se repiten suites
para esta conciliación.

## EXPENSE-BACKEND-01 — Gastos: tipo de documento (U4) y dependencia de `accounting.view` — PUBLICADO, CI #1192 SUCCESS (aprobado por el propietario 2026-11-14)

Bloque focalizado aprobado por el propietario (U4 + EXPENSE-ACCOUNTING-VIEW-01). Sin tocar contabilidad, retenciones, SRI, cuentas por pagar ni la autorización de `GET /accounting/accounts`.

| Ítem | Causa confirmada | Solución |
|---|---|---|
| U4 | `ExpenseDraftHeaderRules` solo validaba la longitud de `DocumentType` (máx. 5): cualquier texto corto quedaba guardado sin comprobar el catálogo SRI (Compras ya lo valida con CLEAN-01C, pero con la variante electrónica). | `CreateExpenseDraftHandler`, `UpdateExpenseDraftHandler` y `CreateConfirmedExpenseHandler` validan con `ISriDocTypeCatalogResolver.IsActiveDocTypeAsync` (existe y activo; **no** exige modalidad electrónica, así que un comprobante físico activo, p. ej. 02, sigue permitido). Rechazo 422 «El tipo de documento 'X' no existe o está inactivo en el catálogo SRI.» antes de persistir. Compatibilidad: la edición de un borrador solo valida si el tipo **cambia** (un borrador histórico con un código ya no vigente sigue editable); confirmar un borrador existente no revalida; la factura recibida conserva su tipo (se compara contra la recepción) y también pasa por el catálogo. |
| EXPENSE-ACCOUNTING-VIEW-01 | El formulario cargaba `GET /accounting/accounts` (`accounting.view`) solo para validar y mostrar la cuenta destino de cada subcategoría; un perfil con permisos de Gastos y sin `accounting.view` recibía 403 y la pantalla no abría (`Promise.all`). Ningún perfil inicial concede los permisos de Gastos junto con `accounting.view` salvo Contador. | Solución mínima y aditiva: `GET /expenses/categories` (`expenses.catalog.view`) devuelve en cada nodo `accountingAccountCode` y `accountingAccountName` de la cuenta **vinculada** a la subcategoría y **de la empresa activa** (null si no hay cuenta o no es de la empresa; no se consulta el plan si ningún nodo tiene cuenta). El formulario arma `accountsById` desde el árbol y **ya no llama** a `accountLookupFacade.listAccounts`. `GET /accounting/accounts` y sus permisos no cambian; no se expone ninguna otra cuenta. La pantalla de configuración de categorías sigue usando el plan de cuentas (es de configuración). |

Contratos afectados: `ExpenseCategoryTreeNodeDto` (+2 campos opcionales, aditivo) en `GET /api/v1/expenses/categories`; 422 nuevo y documentado por regla para `POST/PUT /expenses/documents` y `POST /expenses/documents/confirmed`. Sin cambios de rutas, permisos ni de otros DTO.

Evidencia de seguridad (HTTP real con PostgreSQL desechable, `ExpenseCategoryAccountVisibilityHttpTests` 5/5): un perfil con `expenses.catalog.view`, `documents.view` y `documents.create` y **sin** `accounting.view` carga las categorías con código y nombre de la cuenta vinculada; la respuesta no contiene otra cuenta del plan; el mismo perfil recibe **403** en `GET /accounting/accounts` y en `GET /accounting/accounts/{id}`; un perfil solo con `accounting.view` sigue obteniendo 200 en cuentas y 403 en categorías; un perfil sin permisos recibe 403 en ambos.

Validación (focalizada, sin suite completa): `ERP.Application.Tests` Expenses 109/109 (nuevas: 6 de U4 en borrador/edición, 2 en crear confirmado, 5 del árbol con cuenta), `ERP.Infrastructure.Tests` Expenses (PostgreSQL) 65/65, `ERP.API.Tests` (Expense, OpenApi, Swagger, incluye los 5 HTTP de permisos) 174/174; frontend `expenses` 148/148, `tsc -b`, ESLint (0 errores), `architecture:check` PASS (0 violaciones nuevas), guardrail oficial (`-SkipFrontendChunk`) OK. Techo de `ExpenseDocumentFormPage.tsx` en ADR-047/grandfather: 683 → 678 (regla 6). Sin regenerar Dashboard.

## EXPENSE-UX-01 — Captura de gastos: correcciones UX del formulario — PUBLICADO (`dafdd7bdc`), CI #1191 SUCCESS (2026-11-14)

Solo frontend (más las claves i18n y la gobernanza ADR-047). Sin cambios de backend, permisos, rutas, contratos, cuentas por pagar, contabilidad ni emisión SRI; se mantiene **Guardar borrador → Confirmar**.

| Ítem | Estado | Evidencia |
|---|---|---|
| B1 | Corregido | «Descripción» ya no se marca obligatoria (el backend usa el nombre de la subcategoría si llega vacía); ayuda visible. |
| B2 | Corregido (alcance frontend) | `lines[i].Campo` y los campos de cabecera del 422 se muestran en su campo (`expenseBackendErrors.ts`). Los errores de negocio del handler no traen línea: **se conserva el manejo general** (mensaje del servidor; reglas de línea sin propiedad como «Línea N: …»). **Ampliar el contrato de errores de línea del backend: no autorizado.** |
| U3 | Corregido | Cambiar Tipo/Categoría conserva la subcategoría solo si sigue siendo válida; si no, queda vacía y se elige de forma explícita. |
| U5 | Corregido | Formulario, cabecera, líneas, totales, estado y retención por `useI18n`: 161 claves `expenses.form.*` con paridad es/en (`architecture:i18n` PASS). |
| U6 | Corregido | Origen visible de la condición de pago (proveedor, manual, registrada, la que usará el servidor); la resolución del backend no cambia. |
| U7 | Corregido | El cálculo usa `decimal.js` half-up, equivalente a `ExpenseLine`. Antes divergían empates binarios (1 × 1.005 → 1.15 vs 1.16 en servidor; 1 × 1.015 → 1.01 vs 1.02). |
| Mensaje de confirmación | Corregido | «Gasto confirmado correctamente. El registro contable se procesa automáticamente.» (es/en). No afirma que el asiento exista: la contabilización se despacha después del commit y puede quedar pendiente. Proceso contable sin cambios. |

Gobernanza: `ExpenseRetentionSection.tsx` se reduce a 430 líneas extrayendo `ExpenseRetentionSummary.tsx`; se **retira su excepción** de `architecture-grandfather.json` y de [ADR-047](docs/decisions/ADR-047-historical-tsx-size-debt.md), y el techo de `ExpenseDocumentFormPage.tsx` baja de 692 a 683 (regla 6 del ADR). Aprobado por el propietario.

Publicado en `dafdd7bdcacac8c7486e46b0f293eda8b3aec61c`; CI #1191 (`dafdd7bdc`) terminó `success` (verificado en la API pública de GitHub Actions 2026-11-14). U4 y la dependencia de `accounting.view` se resolvieron aparte en EXPENSE-BACKEND-01 (sección anterior). B2 backend (identificar la línea en errores de negocio del handler): ampliación **no autorizada**; se conserva el manejo general. Sin cambios a la política Guardar borrador → Confirmar.

Validación (focalizada, sin suite completa): módulo `expenses` 143/143 antes del ajuste de mensaje; tras él, `expenses/pages` 59/59 (incluye 3 pruebas nuevas del mensaje); `tsc -b`, `npm run build`, ESLint (0 errores), guardrail oficial (`-SkipFrontendChunk`), integridad grandfather y `architecture:i18n/precision/design-system/css` PASS. Sin regenerar Dashboard. Las pruebas `FinanceCollectionsReadPermissionReproTests` y `CompanyStateBypassAuditReproTests` siguen sin seguimiento.

## API-DOC-B-MSG — F-10 y F-33 (códigos de Contabilidad y Carga Inicial fuera de MessageCatalog) — PUBLICADO, CI #1185 SUCCESS (aprobado por el propietario 2026-11-13)

Autorización del propietario: catalogar los códigos de validación de Accounting, ManualJournal e InitialLoad de F-10/F-33 más el preflight de apertura; sin reglas globales ni cambios en otros módulos. Cierre de Contabilidad e Initial Load sin reapertura funcional: solo clasificación y mensajes.

| Hallazgo | Clasificación | Estado | Evidencia |
|---|---|---|---|
| F-10, F-33 | BUG REAL (misma causa) | Corregido y publicado (revisión del propietario aprobada 2026-11-13); **CI #1185 SUCCESS** | El status HTTP sale solo de la categoría de `MessageCatalog`; un código no catalogado cae en el fallback BusinessRule (400, «Ocurrió un error inesperado.» / «Unmapped response code.») aunque se cree con `Result.ValidationFailure` (documentado 422). Se declaran `ApiResponseCodes.Accounting` y `ApiResponseCodes.InitialLoad` (38 códigos, **mismos valores de `code`**): 37 se catalogan como Validation → 422 con mensaje propio y `MANUAL_POST_INTERNAL` como InternalError → 500 (ver abajo); los códigos del dominio apuntan a esas constantes. Sin cambio de `Result`, `ApiErrorStatus`, `ResponseFactory`, handlers ni rutas. Antes: `AccountingInitialLoadValidationCodesTests` 76 de 78 casos fallaban (400 y mensaje genérico); después 78/78. |

Códigos (Contabilidad): `PERIOD_NOT_OPEN`, `MANUAL_FUTURE_DATE`, `ACCOUNTING_NOT_ENABLED`, `OPENING_REVERSAL_REQUIRES_CORRECTION_FLOW`, `FISCAL_YEAR_*` (6) y `YEAR_END_*` (7). Carga Inicial: `INITIAL_LOAD_CLOSED`, `INITIAL_LOAD_CLOSE_BLOCKED`, `OPENING_*` (11) y preflight (`BATCH_NOT_ACCOUNTABLE`, `BATCH_NOT_COMPLETED`, `ALREADY_POSTED`, `SOURCE_EMPTY`, `SOURCE_COST_MISSING`, `AMOUNT_NOT_POSITIVE`).

`MANUAL_POST_INTERNAL` (revisión del gate): nace del `catch (Exception)` técnico de `PostManualJournalCommand` (fallo de flush/commit), no de una regla de negocio; el intento queda registrado y los reintentos con la misma clave lo reproducen. Se cataloga con la categoría InternalError ya existente (500, detalle oculto, mensaje propio; sin contrato general nuevo), `Result.Failure` en lugar de `ValidationFailure`; el valor del código se conserva (persistido y fijado por `AccountingManual08Tests`, 5/5). Antes respondía 400.

Impacto HTTP/OpenAPI: los 37 rechazos de negocio pasan de 400 a **422** (mismo envelope y `code`; el detalle específico sigue en `data.errors`; `message.user` ya no es el genérico). El 400 solo queda para fallos sin código catalogado (id de ruta distinto, error inesperado, política contable como `ACCOUNTING_MODE_NOT_CONFIGURED` y fallas del motor). Se actualizaron remarks y se añadió el 422 a `POST initial-load/batches/{id}/opening-posting` y `POST initial-load/close`; ManualJournal y cierre anual ya declaraban 422. Frontend: solo lee `code` (`CorrectOpeningModal` → `PERIOD_NOT_OPEN`), ningún flujo depende del 400. `ResultStatusMappingTests` usaba `PERIOD_NOT_OPEN` como ejemplo de código no catalogado: ahora usa `SKU_DUPLICATE`; `ApiErrorContractTests` registra los 38 con 422; `error-handling.md` actualizado.

Validación (focalizada, sin suite completa): `ERP.API.Tests` OpenAPI/contrato/Manual Journal/InitialLoad/mapeo 709/709; `ERP.Architecture.Tests` ApiResponseContract 6/6; `ERP.Application.Tests` InitialLoad/Posting/Reverse/ManualJournal/FiscalYear 322/322; `ERP.Infrastructure.Tests` (PostgreSQL) cierre anual, Manual08, preflight/post/publicación/reverso de apertura 90/90; guardrail oficial (`-SkipFrontendChunk`) y `architecture:check` PASS (0 violaciones nuevas). Sin regenerar Dashboard.

Residuo, fuera de alcance y sin tocar: `ACCOUNTING_MODE_NOT_CONFIGURED`, `POSTING_FAILED` y los demás códigos del motor/continuidad contable (compartidos con otros módulos) y los códigos literales de otros módulos siguen en 400. El resto de F-01 a F-52 conserva su estado.

## SEC-SUSP — Empresa suspendida o deshabilitada — SEC-SUSP-01 PUBLICADO, CI #1183 SUCCESS (2026-11-13)

Auditoría posterior a F-02. Decisiones del propietario y excepción FROZEN limitada en
[ADR-048](docs/decisions/ADR-048-company-suspension-automatic-processes.md) (Accepted) y
[frozen-infrastructure.md](docs/architecture/frozen-infrastructure.md). **Publicado; SEC-SUSP-01 CI #1183 SUCCESS; SEC-SUSP-02b CI #1184 SUCCESS.**

| ID | Estado | Evidencia |
|---|---|---|
| SEC-SUSP-01 | Corregido y publicado (revisión del propietario aprobada 2026-11-13); **CI #1183 SUCCESS** | Antes (reproducido con PostgreSQL desechable y dobles): el job de reintentos procesaba 3/3 comprobantes (Failed, Signed, Received) de empresas suspendida y deshabilitada y el claim reclamaba sus correos. Ahora: la transmisión nueva (Draft, Failed, DeadLetter desde ellos, retransmisión corregida) se bloquea sin escrituras ni DeadLetter con `ELECTRONIC_DOCUMENT_EMISSION_DISABLED`; Signed/Received se siguen consultando; el correo de empresas pausadas queda Pending sin intento ni `retry_count`; System, PendingSetup y operativas sin cambios; la suspensión concurrente espera al reclamo abierto (FOR SHARE). Pruebas: `ElectronicDocumentIssuerCompanyPauseTests` 15/15 (sin el gate fallan 8), `CompanyPauseAutomaticProcessingPostgreSqlTests` 15/15, `CompanyPauseBackgroundJobsTests` 3/3, descubrimiento de retenciones y reclamo guardado real (`PurchaseRetentionConfirmIntegrationTests.SEC_SUSP_01_*`) 7/7, retransmisión corregida R12 (`ElectronicDocumentCorrectedRetransmissionPostgreSqlTests.SEC_SUSP_01_*`) 3/3; sin el gate fallan 6 de estas 10. |
| SEC-SUSP-02 | KEEP la emisión de sesión para empresas suspendidas | SwitchCompany, Refresh, Reauthenticate y OperateCompany emiten sesión (200) para una suspendida; con ese token el guard responde 403 a `companies/profile`. Deshabilitada: 400/401. La interfaz espera ese flujo. |
| SEC-SUSP-02b | Corregido y publicado (revisión del propietario aprobada 2026-11-13); **CI #1184 SUCCESS** | Antes (PostgreSQL desechable): `RefreshTokenHandler` rotaba el token y recién después validaba usuario, tenant, empresa y membresía; un rechazo legítimo (empresa deshabilitada, usuario o membresía inactivos → 401) dejaba el anterior revocado y un sucesor activo que el cliente nunca recibía (tokens 1→2, activos 1→1), y el reintento con el token viejo podía revocar la familia como "reutilización". Ahora: el handler lee el token sin rotar (`ValidateWithoutRotatingAsync`), resuelve y valida el estado (`ResolveSessionAsync`, sin escrituras) y solo entonces rota; si rechaza, el token queda intacto. Un token inexistente, revocado o vencido sigue por `ValidateAndRotateAsync` (detección de reutilización, auditoría, rate limit y concurrencia sin cambios). El rechazo previo por estado ya no consume cuota de rate limit (el límite se aplica solo al rotar); las demás políticas de autenticación no cambian. Sin cambios de contrato, permisos ni `RefreshTokenService`/repositorio; suspendida y PendingSetup siguen refrescando (200). Pruebas: 11 de integración PostgreSQL (`RefreshTokenNoOrphanSuccessorTests`; antes 4 fallaban, ahora 11/11), +6 unitarias de handler; Auth Application 319/319 y refresh/cookie API 63/63; architecture:check y guardrail OK. Retirada la excepción C-03 de `RefreshTokenHandler` (`Handle`=47; ver [ADR-046](docs/decisions/ADR-046-historical-handler-size-debt.md)). |

Deuda y límites conocidos: la recuperación de ventas sigue create-only (crea Draft que quedan pausados); el único camino sin
lock de fila en la comprobación es un origen sin guard registrado (API genérica de ElectronicDocuments), documentado en
ADR-048 D5; una pausa mayor a 90 días expone los pendientes al error SRI [65] (visible en el log/gauge de antigüedad).
Las pruebas `CompanyStateBypassAuditReproTests` y la L0 de F-03 siguen sin seguimiento y no forman parte de ningún gate.

## CI-1169 — Conteo de controllers Windows/Linux — CLOSED (2026-11-26; CI #1170 SUCCESS)

BUG REAL reproducido sobre `AccountingController.cs` versionado en `c198fd3dc`: LF reconocía 118 líneas XML
y 483 efectivas; CRLF, 307 XML y 294 efectivas (917 totales y 316 de `ProducesResponseType` en ambos).
El buffer de `stripCSharpComments` iteraba puntos Unicode, pero el scanner indexaba unidades UTF-16;
el carácter `📒` desplazaba el enmascarado y eliminaba saltos de línea. Corrección mínima: `split('')`.
Las tres regresiones nuevas fallaron antes del fix; después pasan las 30 pruebas focales, con
917 totales, 307 XML, 316 de atributos y 294 efectivas tanto en LF como en CRLF. Guardrail PowerShell
completo y `npm.cmd run architecture:check` PASS (0 violaciones nuevas). Sin cambios de controllers,
límites, baseline, grandfather ni funcionalidad por esta corrección.
Publicado en `7be7d3a5df02bdee221dca692355b993b602de2d`, CI #1170 SUCCESS. **CLOSED:** corrección técnica aceptada por
el propietario el 2026-11-26 ([aprobaciones](#aprobaciones-del-propietario--2026-11-26)).

## API-DOC-V1 — Documentación Swagger/OpenAPI — PUBLICADO, CI #1176/#1177 SUCCESS; hallazgos independientes abiertos

**Gate CI satisfecho:** Fase 2D #1176 SUCCESS y cierre documental #1177 SUCCESS, cada uno sobre su SHA (tabla de conciliación). Aprobación técnica de Fase 2D ya registrada; no cierra hallazgos funcionales ni incidencias independientes. Solo metadatos y pruebas: sin cambios de rutas, métodos, permisos, DTO, validadores ni lógica.

- **Fase 2A — infraestructura central** (`4f0db58f9`, CI #1166 FAILURE; no acreditado por otro SHA): filtros en `ERP.API/Swagger/`
  (seguridad por operación con `security: [{}]` en las 11 operaciones públicas, sección «Autorización» y
  `x-required-permissions` derivados de las políticas, 401/403/422/429/500 comunes solo donde el pipeline los
  garantiza, `ProblemDetails` inferido sustituido por el envelope, `operationId` `{Controller}_{Action}`, ids de
  esquema portables, `required` en esquemas solo de respuesta, `writeOnly` en secretos de entrada). Pruebas en
  `ERP.API.Tests/Swagger/OpenApiContractTests.cs`.
- **Fase 2B-1 — Integraciones (8), Caja (29) y Finanzas/Tesorería (34), 71 operaciones** (`5c9bd8b91`; CI #1167
  SUCCESS confirmado por el propietario): `summary`, `remarks`
  verificados contra el handler, `[ProducesResponseType]` tipado, errores 400/404/409/422 solo con evidencia,
  descripción de parámetros. 13 POST pasan a documentar 201 (el código ya respondía 201). Dos correcciones a la
  Fase 2A: los filtros de operación se registran **después** de los comentarios XML (el filtro XML sobrescribía la
  descripción de las operaciones con `<remarks>` y borraba la sección «Autorización») y todo error 4xx/5xx
  declarado solo con `<response>` XML, salvo 401/403, recibe el envelope. Efecto: el 404 de tres operaciones de
  Compras (`GET purchases/returns/{id}`, `GET purchases/invoices/{invoiceId}/returnable-lines`,
  `DELETE purchases/{id}`) ya documentado en XML gana el cuerpo envelope, comprobado contra
  `ToOkOrNotFound`/`ToOkOrBadRequest` y `Result<T>.NotFound`; sus controladores no se tocaron.
- **Fase 2B-2 — Contabilidad (42) y Ventas (23), 65 operaciones** (`AccountingController`,
  `AccountingReportsController`, `ManualJournalController`, `SalesController`, `SalesReceivablesController`,
  `SalesReturnController`): mismo procedimiento que 2B-1, solo XML, `[ProducesResponseType]` y `using`
  (código idéntico a HEAD comprobado). 5 POST pasan a documentar 201 (el código ya respondía 201): `accounts`,
  `accounting-periods`, `posting-rules`, `manual-journal-entries` y `sales`. Contabilidad y Ventas figuran como
  CLOSED en entregas previas; se documentaron solo con metadatos por autorización del propietario.
- **Fase 2B-3 — Configuración, Administración e Importación inicial, 107 operaciones** en 27 controladores
  (Administración/IAM 30, Configuración 61, `InitialLoadController` 16): mismo procedimiento que 2B-1/2B-2,
  solo XML, `[ProducesResponseType]` y `using` (código idéntico a HEAD comprobado; dos controladores añaden o
  convierten comentarios `//` no funcionales). `OrgConfigController` (4 operaciones) **no se tocó**: figura en
  «API pública congelada» y ya traía `summary` y 2xx tipado. 2 POST pasan a documentar 201 (el código ya
  respondía 201): `settings/catalogs/banks` y `settings/physical-document-authorizations`. Cuatro operaciones
  responden sin envelope por diseño del controller (lista cerrada en `OpenApiContractTests`): `Banks.List`
  (`Ok(arreglo)`), los dos logos y la plantilla de importación (`File(...)`). El tipo de medio de esos tres
  archivos se publica como `application/json` porque el `[Produces("application/json")]` de clase prevalece sobre
  los tipos de medio declarados en el atributo; no se altera ese atributo (cambiaría la negociación de los errores
  JSON de la misma acción). El snapshot de Companies se actualiza por la documentación de `CompaniesController` y
  `CompanyProfileController` (solo metadatos).
- **CI #1171 (Fase 2B-3, `494fc8953`) — intento 1 FAILURE, intento 2 SUCCESS; causa pendiente de diagnóstico independiente:** ambos intentos confirmados por API sobre el mismo SHA. En el primero falló una prueba de
  conexión y reinicio de Redis en `infrastructure-06`. El paquete 2B-3 solo cambia metadatos Swagger, pruebas de
  contrato OpenAPI y el snapshot de Companies; no toca Redis ni sus pruebas. No se clasifica todavía como defecto
  funcional confirmado ni se modifica Redis dentro de API-DOC-V1.
- **Fase 2B-4 — Gastos, Precios y Retenciones, 42 operaciones** (`ExpensesController` 9,
  `ExpenseCategoriesController` 9, `PricingController` 17, `RetentionsController` 7; sin solapamiento con las 243
  anteriores): mismo procedimiento, solo XML, `[ProducesResponseType]` y `using` (código idéntico a HEAD
  comprobado; tres notas internas de `ExpensesController` pasan de XML a comentarios `//` para no publicarse en
  Swagger). 5 POST pasan a documentar 201 (el código ya respondía 201): `expenses/categories`,
  `expenses/documents`, `expenses/documents/confirmed`, `pricing/price-lists` y `pricing/pricing-rules`. Dos
  operaciones responden un archivo sin envelope (XML y PDF del RIDE de retenciones), con su tipo de medio real
  (`application/xml`, `application/pdf`): `RetentionsController` no tiene `[Produces]` de clase. Los dos `DELETE`
  de Precios son baja lógica (desactivan la asignación o deshabilitan la regla). Los 403 con envelope de
  `Register` y de las cuatro operaciones de anulación de retenciones están verificados en los handlers.
- **Fase 2B-5 — Auth, Sesión, Público, Maestros, Catálogo, Ítems, Business Partners, Inventario, Compras y
  Facturación electrónica, 229 operaciones** (209 en lotes A–D1 sobre 39 controladores, más 20 en D2; lote A: `Auth` 10, `GlobalAuth` 2, `Session` 3, `Me` 1, `Public` 1, `Setup` 2,
  `PaymentTerms` 6 = 25; lote B: Catálogo 44 e Ítems 34 = 78; lote C: Business Partners 35 e Inventario 28 = 63;
  lote D1: Compras 43). Mismo procedimiento que 2B-1 a 2B-4: solo XML, `[ProducesResponseType]` y `using`.
  Los módulos FROZEN/CLOSED (Catálogo, Ítems, Business Partners, Inventario, Compras) se documentaron solo con
  metadatos por autorización expresa del propietario; la comparación contra `HEAD` (sin `///`, sin
  `[ProducesResponseType]`, sin `using`) deja el código de los 39 controladores idéntico. 8 POST (catálogo: marcas, nodos, grupos y definiciones de atributo; ítems; tipos de ítem; variantes; códigos de barras) pasan de documentar 200 a 201 (el código ya respondía 201). Validación:
  `OpenApiContractTests` + `OpenApiSchemaIds`: 93/93 PASS (2 fallos iniciales por corte de conexión a
  PostgreSQL, repetidos en verde); `architecture:check` y guardrail oficial PASS. `PaymentTerms.List` responde el arreglo sin envelope (se añade a
  la lista cerrada de la prueba). Las operaciones públicas de `Auth` y `Setup` responden 401 por credenciales o
  token inválidos, pero el contrato central de la Fase 2A solo documenta 401 en operaciones que exigen token: el 401
  se describe en las `remarks`, no como respuesta del contrato (API-DOC-F-46). Los contratos ambiguos (cookies de
  refresh, carga multipart de Recepción, filtros leídos de la cadena de consulta de Bodegas, `Public` sin DTO) se
  investigaron contra el código y se documentan tal cual. No se ejecutó ningún flujo de autenticación ni se leyó
  ninguna credencial.
- **Fase 2B-5, lote D2 — Facturación electrónica, 20 operaciones** (`ElectronicDocumentsController` 10,
  `ElectronicInvoicingController` 6, `SriServiceHealthController` 1, `RideController` 3). Inicialmente retenido porque
  [frozen-infrastructure.md](docs/architecture/frozen-infrastructure.md#electronicdocuments-v10-facturación-electrónica-sri)
  y ADR-023 exigen una de cuatro causas para «cualquier cambio al núcleo» y la documentación Swagger no es ninguna.
  **Excepción documental registrada (decisión del propietario, 2026-11-12):** se autoriza, solo para API-DOC-V1,
  comentarios XML, `[ProducesResponseType]` y `using` en esos cuatro controladores. Registro formal previo a la
  modificación: [ADR-023 § Addendum 2026-11-12](docs/decisions/ADR-023-electronic-documents-v1-closure.md) y la extensión
  del mismo día en frozen-infrastructure.md (mismo mecanismo que SRI-TOGGLE-02: decisión del propietario fuera de las
  cuatro causas). No modifica las causas ordinarias, no autoriza cambios de comportamiento del SRI ni de otros componentes
  congelados y no crea precedente. Código idéntico a `HEAD` retirados los metadatos (comprobado). Dos operaciones
  responden un archivo sin envelope: el PDF de `Ride.GetContent` (`application/pdf`; el `[Produces]` de clase hace que
  el contrato publique `application/json`, como en 2B-3) y la carga multipart del certificado (`.p12`/`.pfx`, 5 MB). Los
  409 de `Register`, `Retry` y `RetransmitCorrected` se verificaron contra el emisor.
- **Fase 2D — cierre documental mínimo (aprobada técnicamente por el propietario):**
  - **Ejemplos** (`ERP.API/Swagger/OpenApiExamples.cs`, `OpenApiExamplesOperationFilter`, registrado al final en
    `SwaggerExtensions.cs`): 12 ejemplos sintéticos, sin tocar DTO, handlers, validadores ni controladores. Request de
    `Auth_Login`, `Sales_CreateDraft`, `Purchases_CreateDraft`, `ManualJournal_Create`,
    `StockAdjustments_CreateAdjustment` y `ElectronicDocuments_Register`; respuesta de `Auth_Login` (200),
    `ManualJournal_Create` (201), `Kardex_GetKardexByProduct` (200) y `Public_GetDeploymentInfo` (200, comparada con el
    endpoint real); envelope 422 `VALIDATION_ERROR` en `Auth_Login` (solo donde el 422 es el común). Las pruebas
    validan cada ejemplo contra el esquema generado (tipos, formatos, enums, propiedades no inventadas) y rechazan
    valores con forma de JWT, clave, correo ajeno a `example.com`, RUC o identificador no sintético.
  - **Cuerpos multipart:** `requestBody.description` (y la del campo `file`) de las cinco cargas de archivo, por
    `OpenApiMultipartBodyDescriptionFilter`; solo metadato del documento.
  - **Excepciones conocidas, no cobertura perfecta (OrgConfig, API pública congelada, intacta):** dos parámetros
    `branchId` y dos cuerpos sin descripción; la lista cerrada está fijada en `OpenApiContractTests.Phase2D.cs`.
  - **Cinco respuestas `ApiResponse<object>` (sin cambio de tipo):** `Public.GetDeploymentInfo` (objeto anónimo, F-52),
    `CompanyUserMemberships.Upsert/Revoke` (`Result<object>`, `{}` de respaldo) y `Auth.ForgotPassword/ResetPasswordWithToken`
    (el handler devuelve `Result<bool>` aunque el controlador declare `object`). Corregirlo exige tocar controladores.
  - **Conciliación de cifras:** 518 respuestas 2xx (una por operación) = 510 con envelope + 8 sin envelope (2 arreglos,
    6 archivos: dos logos, plantilla, XML y PDF de retenciones y PDF del RIDE). La cifra «535/530» contaba pares respuesta × tipo de medio (las
    respuestas tipadas repiten el esquema en `application/json`, `text/plain` y `text/json`: 538 pares); era un error de
    conteo del informe 2C, no del contrato.
  - **Deuda contractual prioritaria (fuera de API-DOC-V1):** los esquemas de entrada casi no declaran `required`
    (1 de 188) ni describen propiedades (26 de 869); la obligatoriedad vive en los validadores FluentValidation.
    F-35 resuelto posteriormente en L1 (#1178 SUCCESS); los demás hallazgos conservan su estado individual.
  - **Snapshots:** solo `companies-openapi.json` (descripción de los dos logos) y `stock-openapi.json` (ejemplo del ajuste)
    cambian, y únicamente con metadato documental.
  - **Evidencia puntual, no restricción permanente:** al implementar la fase se comparó el documento contra el de
    `49fffc6f3` (518 operaciones: método, ruta, `operationId`, permisos y modo de seguridad idénticos; SHA-256
    `02585e81…d736` de esas líneas ordenadas). La comparación se retiró de las pruebas: las verificaciones permanentes son
    inventario, unicidad, seguridad, permisos por política, contratos y cobertura.
  - **`vatCode: "0"` del ejemplo de ventas verificado:** `SriVatRateConfiguration` lo siembra («0% IVA», 0.00, activo,
    sin fin de vigencia; migración base) y `SriTaxResolver.GetVatRateWithNameAsync`, usado por Ventas y Compras, resuelve
    por `Code` activo; el validador solo exige que no esté vacío.
  - **Gate CI final satisfecho:** #1176/#1177 SUCCESS; ver alcance y pendientes en la conciliación.

### Hallazgos de la Fase 2B-1 — pendientes de clasificación por el propietario

Detectados al documentar; **no** autorizan desarrollo. Clasificación pendiente (`KEEP` / `BUG REAL` / `DEBT` /
`FALTA`); el comportamiento actual queda documentado tal cual.

| ID | Ubicación | Hallazgo |
|---|---|---|
| API-DOC-F-01 | `IntegrationCompanyCreateRequest.BrandingJson` → `CreateIntegrationCompanyHandler` | Se entrega al parámetro `website` de `CreateManagedCompanyAsync`; posible cableado de posición incorrecto. **BUG REAL corregido y publicado en L3/C2, CI #1181 SUCCESS; CLOSED por el propietario (2026-11-26).** |
| API-DOC-F-02 | `SuspendIntegrationCompany` / `ActivateIntegrationCompany` | Suspender solo cambia `OperationalStatus` y no `IsActive`; activar sí pone `IsActive=true`. Una empresa suspendida puede devolver `isActive=true`. **BUG REAL corregido y publicado en L3/C3 (`Activate` ya no toca `IsActive`), CI #1182 SUCCESS.** |
| API-DOC-F-03 | `GET /api/v1/finance/collections/receivable/{id}` | Exige el permiso `ReverseCollection`, no uno de lectura. |
| API-DOC-F-04 | `SupplierCredit` frente a `FinancePayments.RegisterCollection` | Un conflicto de idempotencia sale como 422 (`ValidationFailure`) en SupplierCredit y como 409 (`Conflict`) en cobros; criterio no uniforme. |
| API-DOC-F-05 | `PaymentMethods` | Código duplicado responde 422 (no 409); `SetAccount` tiene un 404 inalcanzable (el validador rechaza antes con 422); `Update` exige el id en ruta y cuerpo (400 si difieren). |
| API-DOC-F-06 | `SupplierPayments.Register` | El reintento idempotente responde 201 en lugar de 200. |
| API-DOC-F-07 | `CashMovementReasons.Update` | Con id de ruta distinto al del cuerpo devuelve `BadRequest()` sin envelope; `CashRegister.Update` usa `ApiBadRequest` con envelope. No verificado en ejecución. |
| API-DOC-F-08 | `CashSession.Close/RecordMovement/RecordBankDeposit` | Sesión ajena o cerrada responde 422, no 403. Contrato vigente documentado; confirmar si es intencional. |
| API-DOC-F-09 | `IntegrationController.CreateCompany` | `NormalizeOfficial` rellena con ceros o trunca el RUC a 13 caracteres; un tercero puede no esperarlo. **BUG REAL corregido y publicado en L3/C1, CI #1180 SUCCESS.** |
| API-DOC-F-10 | Cierre anual (`GenerateFiscalYearClosingEntry`) y asientos manuales (`PERIOD_NOT_OPEN`, `MANUAL_FUTURE_DATE`, `ACCOUNTING_NOT_ENABLED`, `YEAR_END_CLOSING_*`, `FISCAL_YEAR_*`, `MANUAL_POST_INTERNAL`) | Códigos construidos con `ValidationFailure` pero ausentes de `MessageCatalog`: caen en el fallback BusinessRule y responden 400 (mensaje genérico «Unmapped response code» en cierre anual) en vez de 422; los demás fallos de negocio salen 422. Criterio de status no uniforme dentro del módulo. **BUG REAL corregido y publicado en B-MSG, CI #1185 SUCCESS** (residuo fuera de alcance en su sección). |
| API-DOC-F-11 | `AccountingController.ReprocessPosting` | Un fallo contable de la obligación responde 200 (queda `Failed` en el cuerpo); solo «no pudo registrarse el resultado» responde 400 (`Failure` sin código). |
| API-DOC-F-12 | Reglas de contabilización y períodos | `Enable`/`Disable` de reglas con estado repetido responde 409 (`Conflict`); las transiciones inválidas de períodos responden 422. Criterio no uniforme. |
| API-DOC-F-13 | `AccountingController.GenerateAccountingFiscalYear` | Responde 200 aunque crea períodos (`ToOkOrBadRequest`, no `ToCreatedOrBadRequest`). |
| API-DOC-F-14 | `ManualJournalController.Create` (reintento idempotente) | Devuelve siempre `Draft`, versión 1 y sin número, aunque el asiento ya se haya editado o publicado. **BUG REAL corregido y publicado en L2, CI #1179 SUCCESS.** |
| API-DOC-F-15 | `ManualJournalController.Reverse` | La respuesta describe el asiento de reverso, no el original. |
| API-DOC-F-16 | `ManualJournalController` | No declara `[Produces("application/json")]`, a diferencia del resto de controladores. |
| API-DOC-F-17 | Listados de `SalesReceivables` y `SalesReturn` | `pageNumber`/`pageSize` no se validan (el Libro Diario sí: `pageSize` 1–200); en `SalesReturn` un `status` desconocido se ignora sin filtrar. **Resuelto y publicado en B-SALES (paginación BUG REAL corregida; `status` KEEP), CI #1186 SUCCESS.** |
| API-DOC-F-18 | `SalesController.AuthorizeInvoice` | Con una factura anulada responde 422 con el mensaje «Esta factura ya fue autorizada.», que no corresponde al estado. **BUG REAL corregido y publicado en B-SALES, CI #1186 SUCCESS.** |
| API-DOC-F-19 | `SalesController.ApplyGlobalDiscount` / `CancelInvoice` | Sus 400 salen de `ArgumentException` mapeada por `ExceptionMiddleware`, no de una validación explícita. |
| API-DOC-F-20 | `SalesController.AuthorizeInvoice` | Tiene lector de reintentos ante conflictos de concurrencia; el código HTTP final de un conflicto no resuelto no está verificado (no se declaró 409). |
| API-DOC-F-21 | `AccessProfiles` (`UpdateProfile`, `UpsertProfilePermissions`, `GetProfilePermissions`, `CreateProfile`) | «Perfil no encontrado» responde 400 (`Failure` sin código) en tres endpoints, mientras `GetProfilePermissionAudit` responde 404; «nombre vacío» en `CreateProfile` responde 400 sin validador, el resto de entradas inválidas responde 422. |
| API-DOC-F-22 | `IdentityUsers.Create` y `CompanyUserMemberships.Upsert` | Crean recursos pero responden 200 (`ToOkOrBadRequest`), no 201 (mismo patrón que F-13). |
| API-DOC-F-23 | `AdminUserSession.GetPaged` / `GetStatistics` | Reciben `companyId` pero el alcance es siempre la empresa activa; el parámetro se ignora. |
| API-DOC-F-24 | `AccessProfiles.CreateProfile` / `UpdateProfile` | El 409 por nombre duplicado se infiere del índice único `ux_access_profiles_tenant_company_name` y del mapeo de `ExceptionMiddleware`; no hay comprobación explícita en el handler ni prueba que lo confirme. |
| API-DOC-F-25 | `Branches`, `Establishments`, `EmissionPoints` (`Update`/`Disable`/`Enable`), `Companies.GetCurrent`, `CompanyProfile` | «No encontrado» responde 400 (`Failure` sin código), mientras `Branches.GetById` responde 404 con el mismo mensaje. |
| API-DOC-F-26 | `Establishments.Create`, `EmissionPoints.Create`, `Establishments.Disable` | Código duplicado y «tiene puntos de emisión activos» responden 400 (fallo sin código); `Companies.Create` usa 409 para el usuario duplicado. |
| API-DOC-F-27 | `Banks.List` | Responde `Ok(arreglo)` sin envelope, a diferencia de las demás operaciones (regla E-B4). |
| API-DOC-F-28 | `Banks.Create`, `Enable`, `Disable` | Pasan códigos de éxito no catalogados (`"bank"`, `"Activado."`, `"Desactivado."`) a los helpers; el `code` de la respuesta no sale de `ApiResponseCodes`. |
| API-DOC-F-29 | `Banks.Enable`/`Disable` frente a `PhysicalDocumentAuthorizations.Disable` | Estado repetido responde 422 en bancos y 409 en autorizaciones físicas (relacionado con F-12). |
| API-DOC-F-30 | `ConfigurationChangeLog.GetChangeLog` | El repositorio limita `pageSize` a 1–200 pero la respuesta devuelve `page` y `pageSize` tal como se enviaron. |
| API-DOC-F-31 | `CompanyPrecisionPolicy.Update` | Si la empresa ya tiene operaciones reales, el intento rechazado con 409 persiste el bloqueo de la política (efecto lateral en un rechazo). |
| API-DOC-F-32 | `CommunicationsEmailSettings.SendTest` | Solo `SmtpException` y `TimeoutException` están mapeadas a 422; otros fallos de transporte no verificados podrían salir como 500. |
| API-DOC-F-33 | `InitialLoad` (`INITIAL_LOAD_CLOSED`, `OPENING_*`, `INITIAL_LOAD_CLOSE_BLOCKED`, `OPENING_SOURCE_CHANGED`) | Códigos construidos con `ValidationFailure` pero ausentes de `MessageCatalog`: responden 400 y no 422 (misma causa que F-10). **BUG REAL corregido y publicado en B-MSG, CI #1185 SUCCESS.** |
| API-DOC-F-34 | `InitialLoad.Confirm`/`Validate`/`Upload` | «Lote no encontrado» dentro del bloqueo responde 422 (solo la primera comprobación da 404); los fallos inesperados usan `Failure` sin código (400); `Upload` sin archivo responde 400 `BAD_REQUEST` en vez de 422. |
| API-DOC-F-35 | `ExpenseCategories.Update` | `UpdateExpenseCategoryNodeRequest` no incluye `isDeductible` ni `requiresInvoice`; el controller los deja en el valor por defecto `true` y `UpdateSubcategoryTaxRules` los fija en `true` en cada actualización de una subcategoría: un `PUT` revierte esos dos indicadores. **BUG REAL corregido y publicado en L1, CI #1178 SUCCESS** (fijar los indicadores por API sigue fuera de alcance). |
| API-DOC-F-36 | `Expenses.CreateDraft`, `CreateConfirmed`, `UpdateDraft` | `CreateExpenseDraftRequest.Retention` se ignora en `CreateDraft` (solo se usa en `CreateConfirmed`); `receptionDocumentId` y `accessKey` se ignoran en `CreateConfirmed` aunque el cuerpo es el mismo tipo; `UpdateExpenseDraftRequest` no admite `accessKey`. |
| API-DOC-F-37 | `Expenses.Cancel` | Con una retención ya autorizada por el SRI, el 200 puede significar «solicitud de anulación SRI registrada y el gasto sigue confirmado»; solo se distingue por el `code` del envelope (`AnnulmentRequested`). |
| API-DOC-F-38 | `Expenses.Confirm`, `CreateConfirmed`, `Cancel` (retención) | Los fallos de emisión o anulación de la retención conservan su código (`ValidationFailure(error, code)`), así que el status real puede ser 400, 409 o 422 según esté catalogado el código. |
| API-DOC-F-39 | `Pricing.SetPricingRule` | Responde siempre 201, también para `AlreadyActive` (actualiza una regla existente) y `ExistsInactive` (no escribe nada); el estado real va en `data.status`. |
| API-DOC-F-40 | `Pricing.AssignCustomerToPriceList` | Crea la asignación pero responde 200 (`ToOkOrBadRequest`, mismo patrón que F-13 y F-22); el conflicto de lista (`Conflict`) también responde 200, sin error HTTP. |
| API-DOC-F-41 | `Pricing.UpdatePriceList` | Cuando rechaza la marca de predeterminada de una lista deshabilitada, descarta toda la edición (no aplica los demás cambios). |
| API-DOC-F-42 | `Retentions.SubmitAnnulment`, `VerifyAnnulmentWithSri` | El 200 puede llevar un `code` de error de catálogo (`RETENTION_ANNULMENT_SRI_*`) dentro de una respuesta exitosa; un cliente que solo mire el HTTP no distingue una verificación fallida de una exitosa. |
| API-DOC-F-43 | `Retentions.VerifyAnnulmentWithSri` | Una solicitud ya cerrada responde 422, pero una ya aceptada responde 200 con `FINALIZED`: criterio de estado repetido no uniforme (relacionado con F-12 y F-29). |
| API-DOC-F-44 | `Retentions.GetRidePdf` frente a `GetElectronicXml` | `RetentionRidePdfService` usa `Failure` sin código para fallos de branding y de render (400), mientras los errores de XML usan `ValidationFailure` (422). |
| API-DOC-F-45 | `AuthController` (`GlobalLogin`, `CompletePasswordReset`), `PurchaseReceptionController.RefreshStatus` | Había comentarios XML desplazados: el de «Fase H» (restablecimiento obligatorio) estaba sobre `global-login`, y `refresh-status` tenía dos `<summary>` (el primero describe la descarga en lote). Se publicaba una descripción equivocada; corregido en 2B-5 (solo comentarios). |
| API-DOC-F-46 | `Auth` (`login`, `global-login`, `complete-password-reset`, `refresh`, `reauthenticate`) y `Setup.CreateInitialAdmin` | Responden 401 (credenciales o token inválidos), pero la regla de la Fase 2A («401 solo si exige token») impide declararlo en operaciones públicas; el 401 queda solo en las `remarks`. |
| API-DOC-F-47 | `PaymentTerms.List` | Responde `Ok(arreglo)` sin envelope (mismo patrón que F-27); `PaymentTerms.Update` responde `BadRequest("ID mismatch.")` en texto plano. |
| API-DOC-F-48 | `StockAdjustments.UpdateAdjustment`, `InventoryAdjustmentReasons.Update` | Con id de ruta distinto al del cuerpo devuelven `BadRequest()` sin cuerpo ni envelope (mismo patrón que F-07); el resto de los `Update` revisados usa `ApiBadRequest`. |
| API-DOC-F-49 | `Items.ResolveItem` | Usa `ToOkOrNotFound`, pero si ningún ítem coincide el handler responde 200 con `data` nulo (no 404). |
| API-DOC-F-50 | `Warehouses.GetAll` | Lee `activeStatus`, `onlyActive`, `search` y `sucursalId` directamente de la cadena de consulta: no figuran como parámetros del contrato; `sucursalId` es el único nombre de parámetro en español de la API revisada. |
| API-DOC-F-51 | `BusinessPartners.Deactivate` frente a `BusinessPartnerRoles.RevokeRole` | Un comentario afirmaba que no se puede desactivar un tercero con roles activos y documentos en curso (ADR-BP-14) y otro decía que esa verificación llegará en «futuras versiones»; no se documentó la verificación por no estar comprobada. **Resuelto en B-BP como KEEP por decisión explícita del propietario (2026-11-13): sin verificación ni bloqueo nuevo; publicado, CI #1187 SUCCESS para la prueba de caracterización.** |
| API-DOC-F-52 | `Public.GetDeploymentInfo` | Devuelve un objeto anónimo sin DTO: el esquema 2xx es `ApiResponse<object>` y los campos se describen solo en `remarks`. |

### Revisión de F-01 a F-52 contra el contrato publicado (pendiente de revisión del propietario; API-DOC-V1 no está CLOSED)

Cada hallazgo se contrastó con el documento OpenAPI generado (518 operaciones) y, donde era decisivo, con el
comportamiento HTTP real. Se registran dos atributos independientes: **clasificación** (defecto Swagger, problema
funcional, deuda técnica, evidencia insuficiente) y **estado** (corregido, pendiente, aceptado, requiere
investigación). Que el documento represente fielmente un comportamiento cuestionable **no** lo resuelve: esos
hallazgos quedan «pendiente» hasta decisión del propietario. Únicamente **F-52** figura «aceptado», por la excepción
documental aprobada en la Fase 2D (cinco respuestas `ApiResponse<object>`, sin cambio de tipo).

| Clasificación | Estado | Hallazgos |
|---|---|---|
| Defecto Swagger | Corregido | F-07, F-16, F-45, F-46, F-47, F-48, F-50 |
| Problema funcional | Corregido y publicado, CI #1178–#1182, #1185 y #1186 SUCCESS (ver bloques de resolución) | F-01, F-02, F-09, F-10, F-14, F-17, F-18, F-33, F-35 |
| Problema funcional | Pendiente | F-03, F-30, F-31, F-34, F-41, F-49 |
| Deuda técnica | Pendiente | F-04, F-05, F-06, F-08, F-11, F-12, F-13, F-15, F-19, F-21, F-22, F-23, F-25, F-26, F-27, F-28, F-29, F-36, F-37, F-38, F-39, F-40, F-42, F-43, F-44 |
| Deuda técnica | Aceptado | F-52 |
| Evidencia insuficiente | Requiere investigación | F-20, F-24, F-32 |
| KEEP (decisión del propietario) | Documentado y publicado, CI #1187 SUCCESS (B-BP) | F-51 |

Los 52 identificadores aparecen exactamente una vez (7 + 9 + 6 + 25 + 1 + 3 + 1; estado de los problemas
funcionales conciliado el 2026-11-26 con los bloques de resolución, sin cerrar API-DOC-V1). Residuos que **no** se cierran con la
corrección documental: F-07 y F-48 conservan el `BadRequest()` sin envelope y F-47 el `BadRequest("ID mismatch.")` y el
listado sin envelope (todos pendientes como deuda técnica); F-27 sigue sin envelope. Limitación registrada: bajo el
mismo 400 de esas cuatro operaciones conviven el envelope (regla de dominio) y otro cuerpo (`ProblemDetails` en `application/json`
o cadena JSON); el documento publica el envelope como esquema y describe el otro cuerpo en texto, porque declararlo
como segundo esquema exigiría publicar `ProblemDetails` en el contrato.

### Resolución de hallazgos F-01 a F-52 — bloque L1 (F-35, Gastos)

Autorización del propietario 2026-11-13: corregir **solo F-35** como BUG REAL directamente relacionado; Gastos
permanece CLOSED (sin reapertura general). L0 reprodujo el defecto con el handler real sobre PostgreSQL desechable:
10 de 14 casos fallaban antes de la corrección (flags conservados al cambiar nombre, código o cuenta).

| Hallazgo | Clasificación | Estado | Evidencia |
|---|---|---|---|
| F-35 | BUG REAL | Corregido y publicado (gate del propietario aprobado 2026-11-13); **CI #1178 SUCCESS** | `UpdateExpenseCategoryNodeCommand.IsDeductible`/`RequiresInvoice` pasan a `bool?` (`null` por omisión); el handler usa `cmd.X ?? node.X`. Sin cambio de request, controlador, DTO, endpoints, validadores, esquema ni snapshots. `ExpenseCategoryTaxFlagsPreservationTests` (14 casos, PostgreSQL real, grupo `infrastructure-03`): 14/14 después. Focales: `ExpenseCategoryUseCasesTests` 11/11, `ExpenseCategoriesControllerTests` 12/12, `ExpenseCategoryNodeTests` 4/4. |

Fuera de alcance, sin cambio: la API no permite fijar los indicadores (`Create` y `Update` no los reciben; los `false`
solo vienen del seed), lo que sería `FALTA` y requiere decisión propia. Los nodos que un PUT anterior ya haya
revertido a `true` no se recuperan automáticamente. Los demás hallazgos de F-01 a F-52 conservan su estado; L2 (F-14)
está autorizado como bloque independiente y no forma parte de este.

### Resolución de hallazgos F-01 a F-52 — bloque L2 (F-14, Contabilidad)

Autorización del propietario 2026-11-13: corregir **solo F-14** (reintento idempotente de
`ManualJournalController.Create`) como BUG REAL; Contabilidad conserva sus restricciones de cierre y no se reabren
funcionalidades ni reglas de contabilización. Antes de la corrección, 2 de 6 casos fallaban (versión 1 tras editar;
`Draft` sin número tras publicar).

| Hallazgo | Clasificación | Estado | Evidencia |
|---|---|---|---|
| F-14 | BUG REAL | Corregido y publicado (revisión del propietario aprobada 2026-11-13); **CI #1179 SUCCESS** | `ManualJournalHandler.Handle(CreateManualJournalCommand)` devuelve `Ok(existing)` (estado, versión y número reales del asiento hallado por `FindByKeyAsync`, ya acotado por tenant y empresa) en lugar de `Draft`/1/`null` fijos. Sin cambio de DTO, controlador ni contrato HTTP; el reintento no crea, contabiliza ni modifica. `ManualJournalIdempotentCreateReplayTests` (6 casos, PostgreSQL real, grupo `infrastructure-03`): 6/6 después; `AccountingManual08Tests` 5/5 y `AccountingManual08PermissionTests` 1/1 siguen en verde. |

Casos cubiertos: reintento sin cambios, tras editar, tras publicar (número real, sin recontabilizar), sin duplicados ni
auditoría/intentos/secuencias adicionales, aislamiento entre empresas del mismo tenant y creaciones concurrentes con la
misma clave (un único asiento). Los demás hallazgos de F-01 a F-52 conservan su estado.

### Resolución de hallazgos F-01 a F-52 — bloque L3/C1 (F-09, Integración)

Autorización del propietario 2026-11-13: **excepción específica** al congelamiento de
[ADR-ERP-002](docs/decisions/ADR-ERP-002-platform-separation.md#excepciones-aprobadas-al-congelamiento) para corregir
solo F-09. C2 (F-01) y C3 (F-02) están aprobados conceptualmente y se ejecutan después como bloques independientes.

| Hallazgo | Clasificación | Estado | Evidencia |
|---|---|---|---|
| F-09 | BUG REAL | Corregido y publicado (revisión del propietario aprobada 2026-11-13); **CI #1180 SUCCESS** | `POST /api/integration/v1/companies` aceptaba cualquier `taxId` y `NormalizeOfficial` lo rellenaba con ceros o lo truncaba (vacío → `0000000000000`; `1790012345` → `1790012345000`). Ahora `CreateIntegrationCompanyCommandValidator` exige `RucValidator.EsRucValido` o `TMP-EC-` + 8 hexadecimales, sin espacios iniciales ni finales (lo validado es lo persistido; no se recorta); otro valor responde **422** antes de aprovisionar. Sin cambio de `RucValidator`, DTO, rutas ni dominio (el relleno de `Company.CreateManaged` queda como defensa). Antes: 7 de 10 casos HTTP fallaban (RUC inválido devolvía 201 y creaba la empresa). Después: `IntegrationTaxIdValidationTests` 30/30 y `IntegrationCompanyTaxIdHttpTests` 12/12 (HTTP + PostgreSQL real; 422 sin empresa creada, 201 válido y provisional, 409 duplicado conservado). |

Contrato: nuevo `422` documentado en `POST /companies` (remarks y `ProducesResponseType`); `OpenApiContractTests` declara
ahora `201` + `409`/`422`. Riesgo de datos históricos: pueden existir empresas creadas por esta ruta con un RUC ya
rellenado o truncado; no se tocan datos (consulta de solo lectura sugerida:
`SELECT id, tax_identification_number FROM companies WHERE tax_identification_number LIKE '%000'`, a confirmar contra el
esquema). Impacto sobre consumidores v1: ninguno conocido en el repositorio; un cliente externo que enviara RUC
inválidos recibirá 422. Los demás hallazgos de F-01 a F-52 conservan su estado.

### Resolución de hallazgos F-01 a F-52 — bloque L3/C2 (F-01, Integración)

Autorización del propietario 2026-11-13: excepción específica al congelamiento de
[ADR-ERP-002](docs/decisions/ADR-ERP-002-platform-separation.md#excepciones-aprobadas-al-congelamiento) para corregir
solo F-01; sin nuevas funciones de branding ni cambio estructural de v1.

| Hallazgo | Clasificación | Estado | Evidencia |
|---|---|---|---|
| F-01 | BUG REAL | **CLOSED** (2026-11-26, [aprobaciones](#aprobaciones-del-propietario--2026-11-26)); CI #1181 SUCCESS | `CreateIntegrationCompanyHandler` pasaba `request.BrandingJson` en la posición de `website` de `CreateManagedCompanyAsync`. Se elimina ese argumento (sin otro destino de persistencia) y `CreateIntegrationCompanyCommandValidator` rechaza un `brandingJson` no vacío ni solo espacios con **422** (`request.BrandingJson`), independiente de la validación del RUC (F-09). `brandingJson` se conserva en v1 pero no se admite su uso hasta definir su contrato. Antes: 9 de 15 casos de Application y 5 de 11 HTTP fallaban (el branding se guardaba o se rechazaba mal). Después: `IntegrationBrandingJsonTests` 15/15 y `IntegrationCompanyBrandingJsonHttpTests` 11/11 (HTTP + PostgreSQL real; 422 sin empresa creada, `Company.Website` nulo, 201 y 409 conservados); F-09 sigue en 30/30 y 12/12. |

Contrato: el `422` de `POST /companies` (ya declarado por C1) añade `brandingJson` no vacío; remarks del endpoint y
comentario de `Platform.Contracts.CompanyProvisionRequest` actualizados. Riesgo de datos históricos: pueden existir
empresas con JSON en `website`; no se tocan datos y su revisión sigue pendiente. El branding real vive en `CompanyBranding`; incorporarlo al
aprovisionamiento es `FALTA` y requiere un contrato nuevo. C3 (F-02) se resuelve como bloque independiente (abajo).

### Resolución de hallazgos F-01 a F-52 — bloque L3/C3 (F-02, Integración)

Autorización del propietario 2026-11-13: excepción específica al congelamiento de
[ADR-ERP-002](docs/decisions/ADR-ERP-002-platform-separation.md#excepciones-aprobadas-al-congelamiento) para corregir
solo F-02; sin reabrir Integración ni modificar `Suspend`, DTO, rutas, permisos, tokens ni otros handlers.

| Hallazgo | Clasificación | Estado | Evidencia |
|---|---|---|---|
| F-02 | BUG REAL | Corregido y publicado (revisión del propietario aprobada 2026-11-13); **CI #1182 SUCCESS** | `ActivateIntegrationCompanyHandler` ejecutaba `company.IsActive = true` tras `MarkOperational()`, de modo que `PUT /api/integration/v1/companies/{id}/activate` habilitaba administrativamente una empresa deshabilitada por otra vía. Se elimina solo esa asignación: `Activate` transiciona `OperationalStatus` a `Operational` y conserva el `IsActive` previo. Antes: 3 de 6 casos de Infrastructure (PostgreSQL real) y 1 de 3 HTTP fallaban (empresa deshabilitada devolvía `isActive=true`). Después: `IntegrationCompanyActivationIsActiveTests` 6/6 (Testcontainers) e `IntegrationCompanyActivationHttpTests` 3/3 (HTTP + PostgreSQL real). |

Cobertura: `Suspend` conserva `IsActive` y el guard bloquea por `OperationalStatus`; `Activate` conserva `true` y `false`;
una empresa deshabilitada sigue sin acceso operativo tras activar; una suspendida sigue bloqueada hasta activarse;
tenant y membresías no cambian; las transiciones repetidas son idempotentes. Contrato: sin cambio de DTO, rutas, permisos
ni esquema OpenAPI; solo se corrigieron los comentarios XML de `Activate` y `Suspend`. Riesgo de datos históricos:
empresas deshabilitadas que ya fueron reactivadas por este endpoint pueden haber quedado con `IsActive=true`; no se
modifican datos ni se crean migraciones. Impacto sobre consumidores v1: ninguno conocido en el repositorio; un cliente
que dependiera de que `activate` habilitara la empresa deberá habilitarla por la vía administrativa correspondiente.

### Resolución de hallazgos F-01 a F-52 — bloque B-SALES (F-17, F-18, Ventas)

Autorización del propietario 2026-11-13 para diagnosticar, corregir y probar F-17 y F-18 en un único bloque, sin ampliar
el alcance. Ventas conserva sus restricciones CLOSED: no cambian estados, reglas fiscales, permisos ni lógica de
autorización. Estado: **publicado (revisión del propietario aprobada 2026-11-13), CI #1186 SUCCESS.**

| Hallazgo | Clasificación | Estado | Evidencia |
|---|---|---|---|
| F-18 | BUG REAL | Corregido y publicado (CI #1186 SUCCESS) | `AuthorizeSalesInvoiceHandler` devolvía «Esta factura ya fue autorizada.» para cualquier estado distinto de `Draft`; como `Authorized` retorna antes (idempotente), el único estado alcanzable era `Cancelled`. Ahora responde «Esta factura está anulada y no puede autorizarse.» (y «Solo se pueden autorizar facturas en borrador.» como fallback). La operación sigue rechazada con 422 `VALIDATION_ERROR`. Antes: `Autorizar_factura_anulada_se_rechaza_con_mensaje_de_anulada` fallaba con el mensaje antiguo. Después: `AuthorizeSalesInvoiceCancelledMessageTests` 2/2 y `AuthorizeSalesInvoiceHandlerTests` sin regresiones (61/61 en total con ambas clases). |
| F-17 | BUG REAL (paginación); KEEP (`status`) | Corregido y publicado (CI #1186 SUCCESS) | Reproducido en PostgreSQL real (Testcontainers) sobre `SalesReceivableRepository` y `SalesReturnRepository`: `pageNumber ≤ 0` → `OFFSET must not be negative` y `pageSize < 0` → `LIMIT must not be negative`, ambos como error de servidor; `pageSize = 0` devuelve página vacía sin error. Corrección mínima: `GetReceivablesListQueryValidator` y `GetSalesReturnListQueryValidator` (`pageNumber ≥ 1`, `pageSize` 1–100, mismo criterio que el listado de asientos); fuera de rango responde 422 `VALIDATION_ERROR` mediante `ValidationBehavior`. Después: `SalesListPaginationValidatorTests` (límites 1/25/50/100 válidos; 0, -1, -5 y 101 rechazados; el pipeline corta antes del handler). **`status` desconocido: comportamiento intencional vigente, sin cambio de código.** En `SalesReceivables` se compara literalmente con el estado persistido y devuelve la página vacía; en `SalesReturn` se ignora y no filtra. Cambiarlo alteraría el contrato público (200 → 4xx) y el frontend solo envía valores válidos. |

Impacto API: los rangos fuera de 1–100 / ≥ 1 pasan de error de servidor a 422; los valores válidos no cambian. Los
remarks y la respuesta 422 se documentaron en `SalesReceivablesController.GetList` y `SalesReturnController.GetList`
(XML docs); no existe snapshot OpenAPI de Ventas (solo `companies` y `stock`), por lo que no se regenera ninguno.
Impacto frontend: ninguno; `receivableService.list` envía `pageSize` 50 y `salesReturnService.list` 25, siempre con
página ≥ 1. Nota: el techo 1–100 reutiliza el del Libro Diario; la fila API-DOC-F-17 original citaba 1–200 para el Libro
Diario, discrepancia documental previa que no se modifica aquí. Validación: pruebas focalizadas (222 de Application),
`architecture:check` PASS (0 nuevas violaciones) y `check-architecture-guardrails.ps1 -SkipFrontendChunk` OK. No se
ejecutaron suites globales ni se regeneró el Dashboard.

### Resolución de hallazgos F-01 a F-52 — bloque B-BP (F-51, Terceros)

Autorización del propietario 2026-11-13 para diagnosticar F-51. El diagnóstico no encontró BUG REAL: ninguna SSOT vigente
define un bloqueo para desactivar un tercero. El propietario decidió la **opción 1** (2026-11-13): **F-51 queda `KEEP`
por decisión explícita, sin cambios funcionales para V1.** No se registra como BUG REAL corregido.

| Hallazgo | Clasificación | Estado | Evidencia |
|---|---|---|---|
| F-51 | KEEP (decisión explícita del propietario) | **Documentado y publicado**; CI #1187 SUCCESS | `DeactivateBusinessPartnerHandler` → `BusinessPartner.Deactivate` solo rechaza un tercero de sistema (`EnsureEditable`) o ya inactivo; no consulta roles ni documentos. Comprobado en PostgreSQL real (Testcontainers) con un tercero con roles `Customer` y `Supplier` activos, una factura en borrador y una cuenta por cobrar pendiente: la desactivación tiene éxito, `IsActive=false`, los dos roles siguen activos y factura y cuenta por cobrar quedan intactas (`BusinessPartnerDeactivationPostgreSqlTests`, caracterización del comportamiento vigente, asignada a `infrastructure-03`). ADR-BP-14 (`docs/archive/BUSINESS_PARTNER_REWRITE_EXECUTION_PLAN.md`) trata solo la revocación de un rol con documentos activos y la difiere como TODO; no define bloqueo para desactivar un tercero. |

Comportamiento V1 vigente y decidido:

- La desactivación impide nuevas operaciones según las reglas vigentes: `CreateSalesDraft`/`UpdateSalesDraft` y
  `CreatePurchaseDraft`/`UpdatePurchaseDraft` rechazan clientes y proveedores inactivos («se encuentra inactivo»).
- Los documentos existentes (borradores, autorizados, históricos) se conservan sin alteración.
- Las obligaciones de cobro y pago pendientes pueden continuar por los flujos actualmente permitidos: `AuthorizeSalesInvoice`
  y el registro de cobros y pagos no consultan el estado del tercero.
- Los roles existentes no se revocan automáticamente al desactivar.
- No se introduce bloqueo por documentos ni saldos pendientes. Cualquier cambio futuro de esta política requiere nueva
  decisión y autorización del propietario; la prueba de caracterización debe cambiar junto con ella.

Validación: prueba focalizada de PostgreSQL 1/1, `tools/ci/test_backend_tests.py` 17/17 (clase registrada en
`infrastructure-03` de `tools/ci/backend-test-groups.json`), `architecture:check` PASS (0 nuevas violaciones) y
`check-architecture-guardrails.ps1 -SkipFrontendChunk` OK. No se ejecutaron suites globales ni se regeneró el Dashboard.
**Pendiente:** CI verde del commit publicado.

Detalle de las correcciones: F-46 (faltaba el 401 con envelope en `login`, `global-login`, `complete-password-reset`,
  `refresh`, `reauthenticate` y `Setup.CreateInitialAdmin`; la seguridad sigue sin exigir Bearer), F-50
  (`Warehouses.GetAll` ahora publica `activeStatus`, `onlyActive`, `search` y `sucursalId` sin añadir 422), F-07
  (`CashMovementReasons.Update` no declaraba ningún 400), F-16 (`text/plain` y `text/json` publicados en 49 respuestas de
  `ManualJournal` y `Retentions`, que la API no emite). Hallazgos nuevos de la misma revisión: cuatro respuestas de
  archivo (`Ride.GetContent`, `InitialLoad.DownloadTemplate`, dos logos de `CompanyProfile`) publicaban
  `application/json` en lugar de su tipo real, y la descripción «cuerpo vacío» de F-07/F-48 era incorrecta: el
  `BadRequest()` sin valor de un `[ApiController]` devuelve un `ProblemDetails` (`type`, `title`, `status`, `traceId`), y el
  «texto plano» de `PaymentTerms.Update` (F-47) es una cadena JSON en `application/json`.
- Evidencia insuficiente: F-20 (código HTTP final de un conflicto de concurrencia no resuelto), F-24 (409 de nombre
  duplicado inferido del índice único, sin prueba), F-32 (otros fallos de transporte de correo no verificados) y F-51
  (verificación de roles activos no comprobada).
- Limitación registrada, fuera de API-DOC-V1 y sin tocar (sin identificador F propio; no duplica ningún hallazgo):
  `Branches`, `Establishments` y `EmissionPoints` (OrgConfig, API pública congelada) leen `activeStatus`/`onlyActive`/
  `search` (y `branchId` en Establishments) de la cadena de consulta con el mismo patrón que F-50, de modo que esos
  parámetros siguen omitidos del contrato; publicarlos requiere autorización expresa. Se suma a las cuatro excepciones
  de cobertura de OrgConfig ya fijadas en la Fase 2D (dos parámetros `branchId` y dos cuerpos sin descripción).

## UIUX-DS-CONSOLIDATION-V1 — Consolidación arquitectónica del Design System UI/UX — CLOSED (2026-11-12)

El propietario confirma GitHub Actions CI #1164 SUCCESS sobre `main`, commit
`ef104002f53af476e38a73d321808a4bd4068a20`. CI #1163 falló en la prueba de concurrencia de Backend API
`SalesCancelCollectionConcurrencyTests.Cancel_y_devolucion_con_credito_a_CxC_simultaneas_no_se_bloquean_y_quedan_consistentes`;
el grupo Backend API pasó en #1164. Sin cambios de backend, permisos, cálculos ni contratos.

Alcance del cierre: la **consolidación arquitectónica del Design System UI/UX de V1** (componentes globales,
dependencias CSS, guardrails y excepciones). **No** certifica la validación funcional completa del ERP ni la
accesibilidad con tecnología asistiva (ver limitaciones).

- **Paquete A — dependencias CSS entre rutas:** `0e5aec1b9`, `664db91e3`. Guardrail nuevo
  `check-css-reachability` (`F-04-css-reach`, `npm run architecture:css-deps`): cada pantalla carga por sí sola
  las hojas de las clases que usan sus componentes (acceso directo/recarga). Línea base **vacía**
  (`tools/architecture/config/css-reachability.json`).
- **Paquete B — resto de dependencias CSS:** `0d0787507`.
- **Paquete C — componentes globales y accesibilidad:** `2ee2545a0`. `ZhCheckbox`; `ZhTextInput` con `type`
  email/password/search; contrato `aria-invalid`/`aria-describedby` de `ZHField` hacia los diez inputs oficiales;
  `ZHTabBar` (pestañas deshabilitadas, `aria-controls`, conservación de foco). Guardrails `F-04-native-*` y
  `F-04-tabs-manual` con `nativeControlAllowances` (conteo exacto y motivo por archivo; solo pueden bajar).
- **Paquete D — validación final y corrección responsive:** `ef104002f`. Las dos tablas del cronograma de pagos
  de Compras (borrador y persistido) van dentro de `.table-scroll`; cabecera y pie del cronograma con `flex-wrap`
  (solución local, sin tocar estilos globales). Prueba `frontend/e2e/payment-schedule-responsive.spec.ts`
  (Chromium, 375 y 1280 px): falló contra el defecto original (overflow de documento de 312 px y superposición del
  pie) y pasa con la corrección; cubre además edición, foco e importes.
- **Antecedentes (2026-11-12):** `c5ad82c89`, `df36d137d`, `39c06cb1b`, `bdf9f14d3`, `ae30fd21c`, `910147698`
  (violaciones visuales, tablas editables alineadas y retiro de `.pf-table` con guardrail `F-04-pf-table`).
- **Verificado en la validación final (Paquete D):** `architecture:design-system`, `architecture:css-deps`,
  `architecture:css` y `check-architecture-guardrails.ps1` (PR-7) en PASS; 57 pruebas de los guardrails
  (diseño, alcanzabilidad, grandfather) en PASS; 183 pruebas focalizadas de `ZHField`, `ZHTabBar` y de los
  inputs oficiales en PASS; auditoría estática de los módulos Ventas, Compras, Caja, Inventario, Configuración y
  Maestros: sin `style={{}}` fuera de pruebas ni selectores retirados en uso.
- **Excepciones vigentes (justificadas, no son deuda nueva):** controles nativos de Ítems FROZEN y de Compras
  CLOSED; formularios de Auth y AdminCore con estilo propio; buscadores y selectores especializados
  (`prd-search-*`, `CustomerPicker`, etc.); pestañas manuales de `ConfigTabsLayout` (FROZEN) y de Kardex; deuda
  de tamaño de archivo de [ADR-047](docs/decisions/ADR-047-historical-tsx-size-debt.md). Su detalle y motivo
  están en `design-system.json#nativeControlAllowances`.
- **Limitaciones de validación (no corregidas; no se declaran como verificadas):**
  - Sin prueba con lector de pantalla real ni herramienta automática de accesibilidad (axe no está instalado):
    el contrato ARIA se validó con pruebas jsdom.
  - La prueba responsive monta el `PaymentScheduleSection` real con CSS real, pero con el estado del
    contexto simulado: **no** se ejecutó el flujo completo de Compras contra un backend real.
  - La apertura directa de cada ruta en navegador está cubierta por el guardrail de alcanzabilidad; no hubo
    recorrido visual pantalla por pantalla de los seis módulos. La tabla de retenciones de Compras
    (`RetentionSection`) no se revisó en móvil.
  - `ZHTabBar` usa `role="tab"` navegable con Tab, sin flechas ni tabindex itinerante.
- **Relacionado, fuera de este alcance:** la prueba de concurrencia de #1163 pertenece a Ventas/Backend; no
  se modificó ni se analizó su causa en esta entrega.

## COMPANY-ADMIN-CONSOLIDATION-01 — Administración empresarial en una sola fuente — CLOSED (2026-11-11)

El propietario confirma en GitHub Actions CI #1151 SUCCESS sobre `main`, commit
`81ca23af0e03cfce56c1704a96b7423e4c4c4cd1`. Sin migraciones ni datos reales modificados (las pruebas HTTP usan
PostgreSQL desechable de Testcontainers, nunca `postgreszh`).

- **Pantalla única de empresa activa**: `/settings/company` es la única pantalla de configuración de la empresa
  activa. El administrador de la empresa edita razón social y nombre comercial junto con contacto,
  representante legal y datos regionales (`PUT /companies/profile`, reutiliza `CompanyNamesRules` y
  `Company.UpdateAdminIdentity`); RUC y estado activo/inactivo son de solo lectura.
- **Admin Core** conserva en exclusiva alta de empresas y administradores iniciales, edición de RUC, razón
  social y nombre comercial, y activación/desactivación (el modal ya editaba todos los campos).
- **Superficie vigente**: no hay pantalla ni endpoint de listado, detalle o identidad por id para el operador
  del tenant; la empresa activa se consulta con `GET /companies/current`. `erp.companies.view` y
  `erp.companies.update` siguen asignables desde «Datos de la empresa». Se conservan `POST /companies`, el
  selector de empresas y First Run.
- **Seguridad**: el comando empresarial no lleva id, RUC ni estado; un cuerpo manipulado no los modifica y
  una empresa sin membership/permiso es rechazada (`CompanySettingsIsolationHttpTests`,
  `CrossCompanyAdminPrivilegeHttpTests`, `CompanyIdentityUpdateHttpTests`); las comprobaciones e2e de empresa
  ajena usan `GET /companies/current` con `X-Company-Id` ajeno. El módulo Companies del ProgressDashboard
  apunta a `/settings/company` y el dashboard se regeneró con el procedimiento oficial.
- **Commits (`main`):**
  - `a351faa55c4493750c3cb691cff5f5da034bda7e` `refactor(companies): consolidate company management into company settings`.
  - `81ca23af0e03cfce56c1704a96b7423e4c4c4cd1` `test(api): update company HTTP tests to current profile endpoints`.
- **CI:** #1150 **FAILURE** (`a351faa55`): dos pruebas HTTP seguían usando los endpoints retirados
  (`PUT /companies/{id}`, `GET /companies/{id}`), y RIDE Golden falló al descargar `dotnet-install.ps1`, antes de
  ejecutar pruebas (fallo de infraestructura). #1151 **SUCCESS** (`81ca23af0`): las pruebas se actualizaron a
  `PUT /companies/profile` y `GET /companies/current`; el fallo de descarga del SDK no se reprodujo. CI gate,
  Backend API, RIDE Golden, Frontend, Seguridad, Arquitectura y publicación en éxito.

## ADMIN-SESSIONS-ACTIVITY-01 — Sesiones y Actividad: rediseño UI/UX y limpieza de administración — CLOSED (2026-11-11)

El propietario acepta el cierre (2026-11-11) tras confirmar directamente en GitHub Actions
[CI #1149](https://github.com/szhinin89/erp-saas/actions/runs/43062944874) SUCCESS sobre `main`, commit
`e4337458214661d769ce3bd875bfa087b878eeaf`. El esquema se verificó solo en un PostgreSQL vacío desechable
(nunca contra `postgreszh` ni bases del propietario).

- **Commits (`main`):**
  - `1399ada166645d70d8ed07e61e0a6c2344f037be` `refactor(admin): remove unused security scopes and improve sessions activity UI` (contenido de la entrega).
  - `e4337458214661d769ce3bd875bfa087b878eeaf` `fix(ci): allow company sessions admin endpoint in platform guard` (corrección del Platform Control Plane guard).
- **CI (2026-11-11, `main`):** #1140–#1146 figuran en F1, F2 y F3.

  | CI | Resultado | Commit | Detalle |
  |---|---|---|---|
  | [#1147](https://github.com/szhinin89/erp-saas/actions/runs/43045687381) | SUCCESS | `602ee37bfddc5ea195c1304f00e5dc9f74594ffb` `docs(iam): close IAM V1 phase 3` | 5 jobs en éxito y 3 omitidos; cierre documental de F3. |
  | [#1148](https://github.com/szhinin89/erp-saas/actions/runs/43061911403) | **FAILURE** | `1399ada166645d70d8ed07e61e0a6c2344f037be` `refactor(admin): remove unused security scopes and improve sessions activity UI` | Falló el paso `Platform Control Plane guard (hard-gate)` del job `architecture / Architecture guardrails` y, por dependencia, `CI gate`. La estadística de sesiones pasó a ser un literal de cadena y el guard (`api-endpoints/api-not-in-allowlist`) empezó a evaluarla: es un endpoint ERP de alcance empresa (`perm:access.sessions.view`, filtrado por la empresa activa), no del plano global. |
  | [#1149](https://github.com/szhinin89/erp-saas/actions/runs/43062944874) | SUCCESS | `e4337458214661d769ce3bd875bfa087b878eeaf` `fix(ci): allow company sessions admin endpoint in platform guard` | 20 jobs en éxito y 1 omitido; la corrección agrega solo el prefijo `/api/admin/access/sessions` a `tools/ci/platform-guard-config.json` y valida la entrega completa. |

- **Limpieza**: se retiró del producto un control administrativo que nunca autorizó operaciones (pantalla,
  ruta, API, permisos propios y tabla). La autorización real sigue siendo `perm:` (IAM Fase 2/3). La baseline
  `InitialProductionBaseline` ya no crea la tabla correspondiente y no existe migración de borrado
  (preproducción). Esquema verificado desde PostgreSQL vacío: 0 tablas/índices obsoletos y
  `has-pending-model-changes` sin cambios. Las instalaciones que ya aplicaron la baseline anterior (p. ej.
  `postgreszh`) conservan la tabla huérfana hasta reconstruirse; filas heredadas de permisos retirados en
  perfiles quedan inertes. Perfiles, membresías y permisos vigentes no se modifican.
- **Sesiones** (`/admin/access/sessions`): `UserSessionAdminDto` suma `UserFullName`, `Username` y
  `BranchName` (solo lectura, resueltos dentro de la empresa operativa; `null` si no se resuelven). Se
  retiran filtro y columna de empresa (el endpoint ya estaba restringido a la empresa activa). Indicadores
  compactos que actúan como filtro por estado, `Badge` de estado, selector de usuario (con
  `access.company_user_memberships.view`), `ZHFilterBar`, paginación de `ZHDataTable` y reinicio a la página 1
  al cambiar filtros. El cierre de sesión conserva `access.sessions.close`.
- **Actividad** (`/admin/activity`): se mantiene el endpoint y el alcance `my`; aviso explícito de que es la
  actividad del usuario autenticado, etiquetas de acción y módulo legibles, selector cerrado de módulo,
  `Badge`, detalle en dos líneas y paginación de `ZHDataTable`. Sin cambios en escritura, conservación ni
  aislamiento de auditoría; sin feed global ni permisos nuevos.
- **Límite conocido**: la paginación de Actividad sigue sin total del servidor (el endpoint devuelve una lista
  plana); una página exactamente llena habilita «siguiente» aunque no haya más filas.

## IAM-V1-F3 — Perfiles iniciales y administrador inicial de empresa — CLOSED (2026-11-11)

El propietario aprueba el cierre (2026-11-11) tras confirmar
[CI #1146](https://github.com/szhinin89/erp-saas/actions/runs/43027936628) SUCCESS sobre `main`,
commit `1d1679fcdb3702c8d1b013fe0b42af3cdce8d937` (21 jobs en éxito y 1 omitido). Regla vigente:
[Seguridad § identidades globales y alcance IAM](docs/architecture/security.md#aislamiento-entre-empresas-del-mismo-tenant)
(viñeta «Administrador inicial de empresa y credenciales temporales»). Sin migraciones ni datos
reales modificados: `DataEntry` conserva sus 126 permisos y los perfiles existentes no se tocan.

- Perfiles iniciales **Facturador** y **Contador** solo en empresas nuevas (alta de empresa y First
  Run; nunca en la auto-sanación del login). Un perfil existente con el mismo nombre se conserva
  íntegro y el bootstrap nunca restaura permisos retirados ni quita los agregados. Se retira el
  seeder automático de `DataEntry`; `Admin` sigue sin perfil. Formulario de Usuarios: aviso de
  respaldo cuando no hay perfiles.
- Alta de empresa desde Admin Core con administrador inicial (usuario, nombres, apellidos, correo;
  sin contraseña): empresa, bootstrap, cuenta, membresía `Admin` sin perfil y acceso a la sucursal
  principal en una sola transacción. Contraseña temporal generada por el backend, mostrada una sola
  vez, sin persistirla ni auditarla; cambio obligatorio en el primer ingreso con el flujo existente.
  Duplicados: 409 genérico, también ante concurrencia. Sin administrador inicial el contrato de
  integración/E2E no cambia; First Run sin cambios.
- Admin Core: «Administradores» por empresa y «Generar nueva contraseña temporal» con
  confirmación (invalida la anterior, exige cambio, revoca sesiones, auditoría sin secretos).
- Concurrencia: las altas de empresa de un mismo tenant se serializan con el lock de
  aprovisionamiento por tenant (corrige el interbloqueo `40P01` reproducido en el seeder de
  bancos); el seed de bancos ya no reinserta el catálogo de un tenant existente con token global.
- **Evidencia local (2026-11-11):** Dominio `Kernel` 53/53; Application (Access, First Run, login,
  empresas, auth) 437/437; Infraestructura (gobernanza, filtros, orquestador, aprovisionamiento
  PostgreSQL, First Run, bancos, sesiones) 51/51; API + PostgreSQL (administrador inicial, primer
  ingreso con cambio obligatorio, identidad de empresa, aislamiento y privilegios) 75/75; frontend
  `admin-core`, `company-management` y `access/users` 98/98, `tsc -b` y ESLint (0 errores);
  `check-architecture-guardrails.ps1 -SkipFrontendChunk`, `git diff --cached --check` y
  `check-staged-guardrails.ps1` OK. Suite completa no ejecutada (la corre el propietario).
- **Commits de la fase (`main`):**
  - `e873f0c2977e179fd3dbcbbb591a633319100f1c` `feat(iam): provision company administrators and initial profiles` (fase F3).
  - `b4b46a18fe185e311df7820c7c58789995b55525` `fix(scripts): detect API port listener reliably in dev launcher` (launcher de desarrollo).
  - `1d1679fcdb3702c8d1b013fe0b42af3cdce8d937` `test(api): update companies OpenAPI snapshot for company creation response` (corrección del snapshot: `POST /api/v1/companies` responde `CompanyCreatedDto` en lugar de `CompanyDetailDto`; único cambio, atribuible a F3).
- **CI de F3 (2026-11-11):** historial #1140–#1146 conservado; #1140–#1144 figuran en F1 y en la tabla
  de F2 (más abajo).

  | CI | Resultado | Commit | Detalle |
  |---|---|---|---|
  | [#1145](https://github.com/szhinin89/erp-saas/actions/runs/43022974697) | **FAILURE** | `b4b46a18fe185e311df7820c7c58789995b55525` `fix(scripts): detect API port listener reliably in dev launcher` (primer CI con el contenido de F3) | Falló solo `CompaniesApiSurfaceSnapshotTests.Documento_OpenAPI_de_las_rutas_de_empresas_no_cambia`: snapshot OpenAPI desactualizado (esperaba `CompanyDetailDto`, la API devuelve `CompanyCreatedDto`). |
  | [#1146](https://github.com/szhinin89/erp-saas/actions/runs/43027936628) | SUCCESS | `1d1679fcdb3702c8d1b013fe0b42af3cdce8d937` `test(api): update companies OpenAPI snapshot for company creation response` | 21 jobs en éxito y 1 omitido; valida F3, el launcher y la corrección. |

- Pendiente conocido (no bloquea el cierre): `E2ESeedService` no siembra perfiles iniciales (usa la ruta de
  auto-sanación).

## IAM-V1-F2 — Administración de perfiles, permisos y usuarios; visibilidad por permisos efectivos — IMPLEMENTADO, pendiente gate del propietario (2026-11-11)

> **Marca 2026-11-26 — vigencia:** solo queda pendiente la aceptación del propietario; sin trabajo técnico. El uso de
> `access.profiles.view` en escrituras es conforme al contrato vigente
> ([contratos](docs/architecture/contracts.md)). La observación sobre reactivar un perfil sin la regla
> anti-escalamiento queda **NO ACREDITADA** (no reproducida y fuera de las operaciones donde el contrato exige la
> regla). IAM-V1-F3 sigue CLOSED. `DataEntry`: ELIMINADO.

Autorizado por el propietario con ajustes (2026-11-10). Regla vigente:
[Seguridad § administración de usuarios y perfiles](docs/architecture/security.md#aislamiento-entre-empresas-del-mismo-tenant)
y [Security & Access Contract](docs/architecture/security.md#security--access-contract-v1--locked).
Sin migraciones ni cambios en First Run, creación de empresas, modelo de roles, autorización,
perfiles, permisos, usuarios ni datos: `DataEntry` conserva sus 126 permisos (verificado en
`erp_zh_dev`, solo lectura). Fase 1 intacta.
(Referencia histórica: superada por la eliminación del perfil `DataEntry`, confirmada por el propietario el
2026-11-26.)

- «Administrador de empresa» (`Role = Admin`) y «Usuario operativo» (`Role = User`) en Perfiles
  (tarjeta fija de la función, sin perfil representativo), lista y ficha de usuario; el perfil no
  se ofrece al Administrador de empresa.
- Perfil obligatorio en toda asignación operativa nueva (backend y formulario); los operativos
  existentes sin perfil se conservan y se señalan «sin acceso».
- Permisos: etiquetas en español para los 8 verbos que se mostraban crudos (solo catálogo), conteo
  «X de Y» por pantalla, resumen «Este perfil concede», confirmación de «Marcar todo» y aviso de
  asignación masiva (> 50 %) con diferencias al guardar. Usuarios: pestaña «Accesos» con función,
  perfil y lo que concede; Seguridad queda solo con la contraseña temporal.
- Visibilidad: `canShow` fail-closed; `RouteAccessGuard` no monta páginas antes de resolver sesión
  y menú (ligado a la sesión actual) y deja de autorizar por primer segmento: las hijas con permiso
  propio no heredan.
- Contraseña temporal: exige solo `access.identity_users.assign_temporary_password` (antes también
  `access.identity_users.create` por la policy de clase).
- **Evidencia local (2026-11-11):** Application `Access|Audit|Security` 252/252; API + PostgreSQL
  `IamIdentityIsolationHttpTests` 23/23 (2 nuevas: contraseña temporal sin permiso de crear; alta y
  vinculación sin perfil) y suites relacionadas 220/220; `ERP.Architecture.Tests` 145/145; frontend
  115 archivos focalizados (consumidores de `canShow`, guard, layout y `modules/access`) 1149/1149,
  `tsc -b`, ESLint (0 errores), `npm run build`, `architecture:check` PASS y
  `check-architecture-guardrails.ps1 -SkipFrontendChunk` OK. Suite completa no ejecutada (la corre
  el propietario).
- **CI de la cadena IAM (2026-11-11, `main`):** #1140 ya figura en F1. Las correcciones de #1142 y
  #1143 quedan validadas por #1144 SUCCESS; el gate del propietario de F2 sigue pendiente (F3 cerró después con CI #1146; ver su sección).

  | CI | Resultado | Commit | Detalle |
  |---|---|---|---|
  | [#1141](https://github.com/szhinin89/erp-saas/actions/runs/42945057896) | SUCCESS | `26cadc4a7f87dc06d94fd30cc7591f1eb8381a4e` `docs: close IAM V1 phase 1` | Cierre documental de F1. |
  | [#1142](https://github.com/szhinin89/erp-saas/actions/runs/43000066364) | **FAILURE** | `baebc48bb98220ac920d25b15a7b9f639b0ccfe5` `feat(iam): improve company user profiles and permissions UX` (F2) | Fallaron `Backend (api)` (verificación de inventario y grupo de pruebas) y `CI gate`. |
  | [#1143](https://github.com/szhinin89/erp-saas/actions/runs/43003091394) | **FAILURE** | `dcb47520d9f0a9c23f79dfefb94812a2ef66ae56` `fix(ci): preserve OpenAPI snapshot and pin WebUtilities` | Falló `Stack Audit (allowlist)` (Verify allowed stack) y, con ella, `CI gate`; el resto se omitió. |
  | [#1144](https://github.com/szhinin89/erp-saas/actions/runs/43006258440) | SUCCESS | `edf33a97e799e8c37b3b31bd6ec67285f0d3a1a9` `fix(ci): allow security-pinned WebUtilities dependency` | 21 jobs en éxito y 1 omitido; valida el contenido de F2 y las dos correcciones. |

## IAM-V1-F1 — Protección de identidades globales y aislamiento IAM multiempresa — CLOSED (2026-11-10)

El propietario confirma [CI #1140](https://github.com/szhinin89/erp-saas/actions/runs/42931737111)
SUCCESS (ejecución `42931737111`) sobre `main`, commit
`cb50e224d8cf09b304f1bcf9a44f3324a76c5de2` (`fix(iam): isolate global identities and company
administration`), tras el gate final de aislamiento del propietario (2026-11-10). Siguiente
trabajo: IAM Fase 2, sin cambios autorizados (ver [WORK_QUEUE](docs/agent/WORK_QUEUE.md)).

Alcance y decisiones D1–D5 aprobados por el propietario (con condiciones). Regla vigente:
[Seguridad § identidades globales y alcance IAM](docs/architecture/security.md#aislamiento-entre-empresas-del-mismo-tenant).
Sin migraciones, sin cambios en First Run, perfiles, `DataEntry`, permisos, credenciales ni datos.

- Decisiones del propietario: D1 cuentas globales invisibles y no administrables desde cualquier
  sesión de empresa, incluido el modo operador (se administran desde Admin Core); D2 solo se
  vinculan identidades existentes del mismo tenant; D3 el invariante de administradores excluye al
  global, con primer Admin permitido en una empresa administrada solo por el global; D4 respuesta
  404 uniforme para inexistente, global u otra empresa/tenant; D5 conflicto genérico único al crear
  usuario con username o email ocupados (único indicio residual de existencia).

- Hallazgos corregidos (verificados en código y `erp_zh_dev`, solo lectura): un Admin de empresa
  podía asignar contraseña temporal al administrador global (membership Admin en la primera
  empresa); vincular, cambiar rol o revocar por username alcanzaba identidades de cualquier tenant
  o al global; el lookup revelaba existencia y nombre completo de cualquier username del sistema;
  el listado y las sesiones mostraban al global; las
  sesiones cruzaban empresas del mismo tenant; 404 frente a 403 y mensajes distintos revelaban
  existencia.
- Diagnóstico previo de `facturador1` (sin cambios): su acceso a Usuarios es real y autorizado por
  los permisos actuales del perfil `DataEntry` de la base (126, ampliados por un Admin el
  2026-11-04); decisión de datos pendiente del propietario en esa fecha, **superada** por la eliminación del perfil
  (confirmación del propietario del 2026-11-26).
- Gate final de aislamiento (aprobado funcionalmente por el propietario): la actividad por entidad
  quedaba acotada solo por tenant; ahora exige empresa operativa validada y que la entidad
  pertenezca a ella (sin cambios de esquema ni de escritura de auditoría). Las nuevas pruebas de
  empresa fallan si se retira la verificación (comprobado retirándola temporalmente).
- **Evidencia local (2026-11-10):** Application `Access|Security|Activity|Audit` 247/247; API +
  PostgreSQL `IamIdentityIsolationHttpTests` 21/21 nuevas (4 de actividad: dos empresas del mismo
  tenant, otro tenant, dato TENANT, tipo desconocido, empresa sin membership) y `ERP.API.Tests.Access`,
  `CompanyAccessProfilesIsolationHttpTests` (destinos de asignación con membership en B del mismo
  tenant), `CrossCompanyAdminPrivilege`, `Security`, `Activity`, `TenantIsolation` 97/97; Infrastructure
  `AdminUserSessionIntegrationTests` 4/4 (PostgreSQL); `ERP.Architecture.Tests` 145/145;
  `check-architecture-guardrails.ps1 -SkipFrontendChunk` OK; `architecture:check` PASS; ESLint del
  archivo frontend tocado (solo comentarios); `git diff --check` OK. Manifiesto CI sin cambios.
  Antes del commit: `git diff --cached --check` OK y `check-staged-guardrails.ps1` PASS (Stack Audit
  y Architecture guardrails) sobre los 43 archivos en staging.
- **Gate final del propietario PASS (2026-11-10).** CLOSED con CI #1140 SUCCESS.

## BRANCH-CONFIG-CROSS-BRANCH-ACCESS-01 y BRANCH-CONFIG-READ-PERMISSION-01 — Acceso a la configuración de sucursal — CLOSED (2026-11-10)

El propietario confirma [CI #1136](https://github.com/szhinin89/erp-saas/actions/runs/42860595578)
SUCCESS (ejecución `42860595578`, `completed / success`) sobre `main`, commit
`a4b1670f9dd311ed2b693f75a3f6e625830ad1e5` (`fix(branches): validate default warehouse and enforce
branch access`), tras el gate final del propietario PASS (2026-11-10).

Autorizado por el propietario (opción a). Sin cambios en rutas, permisos de los endpoints, reglas
fiscales ni políticas de acceso; se reutiliza `IBranchAccessGuard`. Regla vigente:
[Valores por Defecto de Facturación](docs/architecture/frozen-infrastructure.md#valores-por-defecto-de-facturación).

- Reproducido antes de corregir (PostgreSQL, copia de `HEAD` fuera del repo): un usuario con
  `CompanyUserBranch` solo en A, con sucursal activa A, leía (200 con la bodega) y modificaba (200,
  valor cambiado en BD) la configuración de B de la misma empresa.
- GET y PUT `/org-config/branch/{branchId}/invoice-defaults` autorizan la sucursal de la ruta con
  `IBranchAccessGuard.RequireBranchAsync`: sin `CompanyUserBranch` o sucursal deshabilitada → 403;
  de otra empresa o inexistente → 404 (antes el GET devolvía 200 vacío); el administrador global
  en modo operador conserva el acceso. Un administrador de empresa necesita la sucursal asignada.
- Frontend: la pestaña Configuraciones solo se muestra con `settings.company.view`; Editar exige
  `erp.companies.update` e `inventory.warehouses.view`; un error al cargar la configuración o las
  bodegas se muestra como error, nunca como «sin configurar» ni «sin bodegas activas».
- **Evidencia local (2026-11-10):** Application `OrgConfig` 32/32; API + PostgreSQL 15/15
  (`BranchDefaultWarehouseHttpTests` 6, incluidas 3 nuevas de aislamiento/operador;
  `CompanySettingsIsolationHttpTests` con la aserción de sucursal ajena ajustada a 404);
  `ERP.Architecture.Tests` 145/145; frontend `src/modules/branches` 28/28; `tsc -b`, ESLint,
  `npm run build`, `architecture:check` y `check-architecture-guardrails.ps1 -SkipFrontendChunk`.
  Manifiesto CI sin cambios.
- **Gate final del propietario PASS (2026-11-10).** CLOSED con CI #1136 SUCCESS.

## BRANCH-ADMIN-CATALOG-ACCESS-REVIEW-01 y WAREHOUSE-BRANCH-REASSIGNMENT-INTEGRITY-01 — Administración de sucursales y bodegas — CLOSED (2026-11-10)

El propietario confirma [CI #1138](https://github.com/szhinin89/erp-saas/actions/runs/42879344054)
SUCCESS (ejecución `42879344054`, `completed / success`) sobre `main`, commit
`66133217051bcdd3aee3556452f5918b3d4fd089` (`fix(inventory): protect warehouse branch reassignment
integrity`), tras el gate del propietario. Cierre documental definitivo de sucursales y bodegas.

- **BRANCH-ADMIN-CATALOG-ACCESS-REVIEW-01 (opción A; sin cambios de autorización) — CLOSED
  (2026-11-10, CI #1138 SUCCESS).** Auditoría de solo lectura
  (2026-11-10) sin vulnerabilidad: el catálogo de sucursales y el alta/edición de bodegas son
  administración company-wide autorizada por `settings.branches.*` / `inventory.warehouses.*`
  (Admin de la empresa, operador global o perfiles que configure un Admin; el perfil semilla
  `DataEntry` solo tiene `view`); habilitar/deshabilitar bodega es branch-scoped. Regla en
  [Seguridad § aislamiento entre empresas](docs/architecture/security.md#aislamiento-entre-empresas-del-mismo-tenant).
  Evidencia local (2026-11-10): `BranchWarehouseCatalogAccessHttpTests` 4/4 nuevas (API +
  PostgreSQL) junto con `BranchDefaultWarehouseHttpTests` 6/6. Observación menor sin ticket:
  `PUT /settings/branches/{id}` de otra empresa responde 400 «Sucursal no encontrada.» (no 404),
  sin fuga ni cambios.
- **WAREHOUSE-BRANCH-REASSIGNMENT-INTEGRITY-01 — opción B aprobada e implementada — CLOSED
  (2026-11-10, CI #1138 SUCCESS).** Regla en
  [Inventario § Bodegas](docs/architecture/inventory.md#1-bodegas): el cambio de sucursal solo se
  permite sin existencias (≠ 0), Kardex, lotes/series, documentos u obligaciones de costo, ni uso
  como bodega principal o predeterminada (configuración o caja); si no, 422 con el motivo y sin
  escrituras; los demás campos siguen editables. Sin migraciones ni cambios de permisos o
  contratos. Concurrencia (gate del propietario): el cambio de sucursal bloquea la bodega con
  `FOR UPDATE` y reevalúa en la misma transacción (`IUnitOfWork.ExecuteInTransactionAsync`); el
  Kardex (`StockRepository`, único punto que crea movimientos) lee su sucursal con `FOR SHARE`.
  Evidencia local (2026-11-10): `WarehouseBranchReassignmentHttpTests` 11/11 (API + PostgreSQL;
  2 de concurrencia, una por orden, estables en 3 ejecuciones; cada una falla si se retira su
  bloqueo), Application `Warehouse|Inventory` 163/163, Infrastructure `Stock|Inventory|Warehouse`
  91/91, API `InventoryAdjustmentsEndToEndTests`, `SalesReturnEndToEndTests`,
  `PurchaseReturnEndToEndTests` e `ItemLookupStockFilterHttpTests` 88/88,
  `ERP.Architecture.Tests` 145/145, guardrails OK. Hallazgo
  original: `UpdateWarehouse` aceptaba cualquier `BranchId` de la empresa sin comparar con el
  actual: `CurrentStock` y los detalles solo guardan `WarehouseId` y el Kardex guarda `BranchId`,
  por lo que el saldo pasaba a otra sucursal sin movimiento, y podían quedar sucursales sin bodega
  principal o predeterminadas (sucursal o caja) apuntando a otra sucursal.

## BRANCH-CONFIG-WAREHOUSE-UNSET-01 — Bodega por defecto de sucursal — CLOSED (2026-11-10)

El propietario confirma [CI #1136](https://github.com/szhinin89/erp-saas/actions/runs/42860595578)
SUCCESS sobre `main`, commit `a4b1670f9dd311ed2b693f75a3f6e625830ad1e5`, tras el gate final del
propietario PASS (2026-11-10).

Autorizado por el propietario (D1 opción A, D2, D3). Sin cambios en contratos congelados,
permisos, reglas fiscales, inventario ni otras configuraciones. Regla vigente:
[Valores por Defecto de Facturación](docs/architecture/frozen-infrastructure.md#valores-por-defecto-de-facturación).

- `BranchConfigSection.tsx`: «Sin configurar» envía `null` (`setValueAs`); Editar exige
  `erp.companies.update`, el mismo permiso del PUT (y `inventory.warehouses.view`, ver abajo); una bodega guardada que ya no está activa en la
  sucursal se advierte («Bodega no válida») y `null` explica el uso de la bodega principal.
- `UpsertBranchInvoiceOrgSettingsCommandHandler` valida la bodega al guardar (empresa activa,
  activa, misma sucursal) → 422 sin escritura. Fallback y fail-closed de lectura sin cambios.
- **Evidencia local (2026-11-10):** Application `OrgConfig` 25/25 (5 nuevas en
  `UpsertBranchInvoiceOrgSettingsWarehouseValidationTests`); API + PostgreSQL 12/12
  (`BranchDefaultWarehouseHttpTests` 3 nuevas + `CompanySettingsIsolationHttpTests`);
  `ERP.Architecture.Tests` 145/145; frontend `src/modules/branches` 24/24 (6 nuevas en
  `BranchConfigSection.test.tsx`); `tsc -b`, ESLint, `architecture:check` y
  `check-architecture-guardrails.ps1 -SkipFrontendChunk`. Sin clases nuevas en
  `ERP.Infrastructure.Tests` (manifiesto CI sin cambios).
- **Gate final del propietario PASS (2026-11-10).** CLOSED con CI #1136 SUCCESS.
- Permisos y acceso por sucursal: ver BRANCH-CONFIG-CROSS-BRANCH-ACCESS-01 /
  BRANCH-CONFIG-READ-PERMISSION-01 (Editar exige además `inventory.warehouses.view`).

## SALES-PREFERENCES-INTEGRITY-01 — Integridad de preferencias de ventas — CLOSED (2026-11-10)

El propietario confirma CI #1135 SUCCESS sobre `main`, commit
`89e5d92f1d93ed6a19a9575aded57bab4e98e39e` (`fix(sales): enforce atomic sales preferences and
price list defaults`), tras el gate final del propietario PASS (2026-11-10).

Autorizado por el propietario (D1–D4, opción B). Sin cambios en reglas fiscales, motor de precios,
migraciones ni datos. Regla vigente: [Valores por Defecto de Facturación](docs/architecture/frozen-infrastructure.md#valores-por-defecto-de-facturación).

- Configuración → Ventas guarda tipo de documento, forma de pago SRI, condición de pago y lista
  predeterminada en un único PUT transaccional; «No configurado» se guarda como `null` y permite
  quitar la lista (PVP). El selector de tipo de documento solo ofrece los tipos que publica el
  backend (`allowedDocTypeCodes`).
- `IPriceListDefaultAssigner` es la única lógica de `PriceList.IsDefault`: la usan el PUT de
  Ventas, el PATCH `set-default` (conservado) y el alta/edición de listas cuando cambia la bandera
  (mismo contrato y regla de 422; ahora auditado). Se retiró `priceListDefaultFacade` (sin uso).
- Corregido bug preexistente detectado con PostgreSQL real: reasignar o crear la lista
  predeterminada violaba `uq_price_lists_tenant_company_default` (409) cuando ya existía otra con
  la bandera, incluida una deshabilitada.
- **Evidencia local (2026-11-10):** Application Pricing/OrgConfig/Sales; Infrastructure
  (resolver y regresiones); API + PostgreSQL (`SalesPreferencesIntegrityHttpTests` con alta/edición,
  lista deshabilitada y rollback forzado por trigger que deja OrgSettings, PriceList y auditoría sin
  cambios; `CompanySettingsIsolationHttpTests`; `OrganizationalConfigurationV1HttpTests`);
  `ERP.Architecture.Tests`; frontend focal; `tsc -b`, ESLint, `architecture:check` y
  `check-architecture-guardrails.ps1 -SkipFrontendChunk`. Conteos en el reporte de entrega.
- BRANCH-CONFIG-WAREHOUSE-UNSET-01: CLOSED con CI #1136 SUCCESS; ver su sección.

## COMPANY-DEFAULT-PROVISIONING-ATOMICITY-01 — Empresa por defecto atómica — CLOSED (2026-11-10)

El propietario confirma CI #1134 SUCCESS sobre `main`, commit
`682c457c5e470e9943e6a8f4ef699ae2e5dafda6` (`fix(companies): make default company provisioning
atomic per tenant`), tras el gate final del propietario PASS (2026-11-10).

Autorizado por el propietario (D1–D3). Sin cambios en H-16/H-25, `LoginHandler`, First Run, steps,
configuración SRI, migraciones ni datos.

- `CompanyProvisioningService.EnsureDefaultCompanyAsync`: con transacción ambiente (First Run)
  participa en ella sin abrir otra ni limpiar el tracker; sin ella, camino rápido si hay empresa
  activa y, si no, `IUnitOfWork.ExecuteInTransactionAsync` + `ClearChangeTracker` ante fallo.
- `ICompanyRepository.AcquireDefaultProvisioningLockAsync`: `pg_advisory_xact_lock` por tenant
  antes de volver a consultar empresas activas; sin efecto en InMemory; exige transacción activa.
- **Evidencia local (2026-11-10):** 4 pruebas nuevas en `CompanyProvisioningAtomicityPostgreSqlTests`
  (fallo en el step 41 → 0 filas y tracker limpio; reintento en el mismo scope → 1 empresa
  bootstrapeada; idempotencia; dos scopes concurrentes → uno espera el lock y reutiliza la única
  empresa; tenant con empresa gestionada → sin alta; transacción ambiente sin anidar ni limpiar
  tracker). Con `FirstRunSetupConcurrencyTests` y `CompanyBootstrapOrchestratorTests`: 22/22 PASS;
  `CreateInitialAdminHandlerTests` + `LoginHandlerTests` 23/23 PASS; `ERP.Architecture.Tests`
  145/145 PASS; build de la solución 0 errores; `check-architecture-guardrails.ps1
  -SkipFrontendChunk` OK.
- **Gate final del propietario PASS (2026-11-10):** `CompanyProvisioningAtomicityPostgreSqlTests`
  (5), `FirstRunFullInstallationTests` (handler real de First Run con el lock dentro de su
  transacción) y `BootstrapStepGovernanceTests`: 11/11 PASS. CLOSED con CI #1134 SUCCESS.
- **Riesgo residual:** una empresa por defecto parcial ya existente en algún entorno no se repara
  (requeriría intervención de datos autorizada).

## H-16 / H-25 — Alta atómica de empresa y acceso a la sucursal principal — CLOSED (2026-11-10)

El propietario confirma CI #1133 SUCCESS sobre `main`, commit
`9c0c0b14de95ba5e45dc669a0051ff11bd5f9888` (`fix(companies): make managed company provisioning
atomic and grant main branch`), tras el gate final del propietario PASS (2026-11-10).

- **H-16:** `CompanyProvisioningService.CreateManagedCompanyAsync` (usado por `CreateCompanyHandler`,
  `CreateIntegrationCompanyHandler` y el seed E2E) confirma empresa, membresía del creador, los 13
  steps del bootstrap y el acceso a sucursal en una única transacción PostgreSQL
  (`IUnitOfWork.ExecuteInTransactionAsync`; participa en la transacción ambiente si existe). Ante
  cualquier fallo, rollback completo y limpieza del change tracker; el RUC queda libre para reintentar.
- **H-25:** el creador recibe `CompanyUserBranch` en la sucursal principal activa (mismo patrón que
  First Run, `IBranchRepository` + `ICompanyUserBranchRepository`). Sin sucursal principal, la
  creación se revierte.
- Sin migraciones ni cambios en First Run, `EnsureDefaultCompanyAsync`, steps o configuración
  tributaria. Inventario de los 13 steps: [Seeding/README.md](backend/src/ERP.Infrastructure/Seeding/README.md).
- **Evidencia local (2026-11-10):** `CompanyProvisioningAtomicityPostgreSqlTests` (Testcontainer
  PostgreSQL 16 + migraciones + bootstrap global: fallo intermedio en el step 41 → 0 filas; reintento
  con el mismo RUC → 1 empresa/membresía/sucursal principal/`CompanyUserBranch`; RUC duplicado sin
  rastros; aislamiento entre dos empresas) junto con `CompanyBootstrapOrchestratorTests`,
  `BootstrapStepGovernanceTests` y `FirstRunFullInstallationTests`: 11/11 PASS.
  `ERP.Architecture.Tests` 145/145 PASS; `check-architecture-guardrails.ps1 -SkipFrontendChunk` OK.
  Clase registrada en `tools/ci/backend-test-groups.json`.
- **Riesgo derivado:** COMPANY-DEFAULT-PROVISIONING-ATOMICITY-01, con gate PASS y **CI #1134 SUCCESS**
  sobre `682c457c5` (registro propio anterior; resultado verificado en GitHub Actions).

## CI-1131 — Conciliación documental del estado V1 — CLOSED (2026-11-09)

El propietario confirma [CI #1131](https://github.com/szhinin89/erp-saas/actions/runs/42611968088)
SUCCESS (2026-11-09, 18 min 7 s) sobre `main`, commit `11112639ec7e99971ccf223b0282bc8c778f865e`
(`docs: reconcile historical V1 production no-go records`), que concilia los registros históricos
de producción NO-GO. Ejecución `42611968088`: 21 jobs, 20 exitosos, 0 fallidos y 1 omitido
(`publish`). Valida la entrega documental; no acredita instalación, despliegue ni puesta en producción.

- **V1 funcional:** 70/70 capacidades aprobadas — CLOSED.
- **SEC-A01:** implementación CLOSED; verificaciones del servidor productivo pendientes
  ([registro](#sec-a01--límites-de-intentos-de-login--implementación-v1-closed--despliegue-verificaciones-pendientes-2026-11-03)).
- **Producción: NO-GO** hasta completar los controles de instalación, seguridad y operación.
- Los módulos funcionales cerrados no se reabren; los pendientes independientes de
  [WORK_QUEUE](docs/agent/WORK_QUEUE.md) conservan sus estados actuales.

## PURCHASES-RECEPTION-SRI-REAL-EVIDENCE-01 — Pruebas con documentos SRI auténticos — CLOSED (2026-11-08)

Registro de evidencia histórica; no abre trabajo ni cambia los estados CLOSED de Recepción, Compras e
Inventario. Cierra PURCHASES-RECEPTION-SRI-TXT-VALIDATION-01 y PURCHASES-RECEPTION-SRI-QUERY-ENV-01:
la validación real del TXT y la consulta real del XML no se repiten ni se proponen como pendientes.

- **Confirmación del propietario (2026-11-08):** realizó múltiples pruebas funcionales con archivos TXT
  auténticos del SRI, usados como origen para validar Recepción, Compras, ingreso de mercadería,
  movimientos de ítems e Inventario.
- **Registros verificables en PostgreSQL** (`localhost:5435/erp_zh_dev`, consulta de solo lectura con
  `BEGIN READ ONLY`/`ROLLBACK`, 2026-11-08):
  - `purchase_reception_documents`: 160 comprobantes importados el 2026-11-01 (140 facturas, 20 NC),
    todos con clave de acceso de ambiente Producción.
  - 56 XML autorizados descargados entre 02:30 y 02:35 UTC, con número y fecha de autorización; el
    `identificacionComprador` de los 56 pertenece a la empresa (48 RUC idéntico, 8 cédula + `001`).
  - `configuration_change_log`: `SriSettings` en ambiente 2 (`cel.sri.gob.ec`) de 02:28:42 a 02:36:01
    UTC y devuelto después a ambiente 1 (`celcer`).
  - `electronic_documents`: ningún comprobante emitido en Producción; los 11 existentes son de
    ambiente 1 y posteriores a ese intervalo.
- **Alcance:** las pruebas son anteriores a H1–H4 (PURCHASES-RECEPTION-SECURITY-01, CI #1128) y al
  interruptor de emisión por empresa; esas protecciones conservan su propia evidencia automatizada.
  La base no conserva los TXT importados.

## PURCHASES-RECEPTION-SECURITY-01 — Seguridad de recepción — CLOSED (2026-11-08)

Reapertura controlada de Compras autorizada por el propietario (2026-11-08) exclusivamente para H1–H4.
Sin migraciones ni cambios de índices; sin cambios en emisión, firma, SOAP, transiciones fiscales ni
en `DownloadPurchaseReceptionXmlHandler` (ADR-028/ADR-046: solo cambia el permiso de su endpoint).
Reglas vigentes: [purchases.md § 3](docs/architecture/purchases.md#3-recepción-electrónica-y-conciliación-de-ítems).
Evidencia real con documentos SRI auténticos:
[PURCHASES-RECEPTION-SRI-REAL-EVIDENCE-01](#purchases-reception-sri-real-evidence-01--pruebas-con-documentos-sri-auténticos--closed-2026-11-08).

Cierre (2026-11-08): publicado en `5032fd41fd9f53895ba425335a85c24ab3da65a3`; CI #1128 SUCCESS,
verificado directamente en GitHub Actions por el propietario. H1–H4 y la protección de compras
confirmadas en la conciliación quedan resueltos dentro de esta entrega. Se conservan los riesgos
residuales siguientes y los pendientes independientes: persistencia de
intentos XML (PURCHASES-RECEPTION-XML-ATTEMPT-01), rol Proveedor en compras manuales
(PURCHASES-MANUAL-SUPPLIER-ROLE-ACTIVE-01), validación ampliada de ProductPicker, concurrencia contable
entre módulos (ACCOUNTING-CROSS-MODULE-ACCOUNT-LOCK-01, posteriormente CLOSED el 2026-12-09
con CI #1289 SUCCESS y gate propietario 156/156 PASS), CI selectivo
(CI-SELECTIVE-ARCHITECTURE-01) y Dashboard DH-001 ([cola de trabajo](docs/agent/WORK_QUEUE.md)).

- **PURCHASES-RECEPTION-RECEIVER-RUC-01 (H1):** `PurchaseReceptionReceiverRule` (reutiliza `RucValidator`
  y `EcuadorIdValidator`) valida `IDENTIFICACION_RECEPTOR` de todas las filas en
  `ImportPurchaseReceptionHandler` antes del verificador y de toda escritura: RUC exacto o cédula de
  persona natural + `001`. Ajena, ausente o inválida → 422 del archivo completo con números de línea,
  sin la identificación ajena. RUC temporal o inválido de la empresa → rechazo.
- **PURCHASES-RECEPTION-CROSS-COMPANY-KEY-01 (H2):** se captura solo
  `uq_purchase_reception_documents_tenant_access_key` (vía `IDatabaseExceptionTranslator`) → 409
  genérico; el único `SaveChanges` revierte el archivo. Sin consulta previa entre empresas para no
  ampliar la lista permitida de `IgnoreQueryFilters`: el índice es la comprobación del tenant.
- **PURCHASES-RECEPTION-WRITE-PERMISSIONS-01 (H3):** lecturas `purchases.view`; importar, XML
  individual y en lote y `create-draft` `purchases.create`; `create-expense-draft`
  `expenses.documents.create` (403 por atributo). Las cinco operaciones de conciliación (vincular,
  desvincular, corregir, conciliar en lote, resolver) escriben solo líneas de recepción y
  equivalencias de código de proveedor —nunca la compra— pero sirven a dos contextos; el atributo
  declara `purchases.view` y `IReceptionMatchingAccess` (patrón de `RetentionSourceAccess`, ADR-036
  D-9) exige en el handler, antes de toda escritura: sin `create` ni `update` → 403 sin leer el
  documento; con compra activa (Draft/Confirmed) del comprobante en la empresa → `purchases.update`;
  sin ella → `purchases.create`; con la compra ya Confirmed → 409 sin escrituras en las cinco
  operaciones (antes solo «Corregir relación» lo aplicaba: vincular, desvincular, conciliar en lote y
  resolver podían reescribir la trazabilidad de las líneas XML de una compra confirmada); el lote
  valida todos sus documentos antes de la primera escritura.
  `update` nunca autoriza importar, XML ni `create-draft`, y `create` nunca concilia líneas de una
  compra existente. NavItem Recepción expone `purchases.create` y `purchases.update`. UI de
  recepción: sin `purchases.create` se reemplaza la carga del TXT por un aviso y se ocultan
  Consultar XML, Descargar XML pendientes, Crear compra y Procesar NC; sin
  `expenses.documents.create`, Crear gasto.
- **PURCHASES-RECEPTION-SUPPLIER-RULE-01 (H4):** el verificador identifica al proveedor con socio y rol
  del tenant, activos o no, para factura y NC (el documento histórico registrado ya no aparece como
  «Pendiente de proveedor»); `SupplierIsActive` = socio y rol activos. `ReceptionSupplierResolver`
  exige además el rol activo antes de escribir (borrador de compra y de gasto). La NC vinculada a una
  compra existente se ofrece aunque el proveedor esté inactivo (el backend ya la vinculaba siempre a
  la factura afectada del mismo proveedor, resuelta por `PurchaseInvoiceRepository` acotado a tenant
  y empresa). La respuesta de Consultar XML (handler congelado, evalúa solo el socio) ya no reactiva
  en pantalla una fila con rol revocado: solo puede marcarla inactiva.

Revisión final (2026-11-08): matriz H3 contextual aplicada; H2 confirmado contra PostgreSQL —solo
esa restricción se traduce (otra UNIQUE, FK 23503, longitud 22001 y fallos no SQL se propagan sin
filas); H4 confirmado —la factura afectada de otra empresa o tenant nunca se resuelve— y sin
acciones nuevas habilitadas para proveedor inactivo. Gate final: compra confirmada protegida en las
cinco operaciones; ninguna otra ruta despacha los comandos de conciliación ni usa el servicio de
equivalencias (create-draft solo autoconcilia sin compra activa).

Evidencia del agente (2026-11-08, gate final): Application `ItemMatching` + `PurchaseReception` +
`ExpenseDocumentDraftUseCasesTests` 270/270 PASS (incluye `ReceptionMatchingPermissionTests` con el
servicio real, los cinco handlers y compra confirmada → 409 sin escrituras); integraciones PostgreSQL de
conciliación, descarte y retención al confirmar 127/127; API `PurchaseReceptionWritePermissionHttpTests`
+ `PurchaseReturnEndToEndTests` 69/69. Revisión previa: Infrastructure focal
45/45 (H2 PostgreSQL: dos empresas, carrera, rollback y reintento, FK 23503 y longitud 22001 no
traducidos; resolución de líneas e integración de corrección) y `PurchaseInvoiceAffectedInvoiceResolutionTests`
5/5 (aislamiento de la factura afectada por empresa y tenant); manifiesto `infrastructure-07` con
cobertura de descubrimiento PASS; API `PurchaseReceptionWritePermissionHttpTests` 28/28 (incluye
create vs update por comprobante con y sin compra borrador) y `ApiErrorContractHttpTests` 40/40;
Domain `KernelRegistryTests` 48/48; Architecture.Tests 145/145; Vitest focal 142/142 e i18n 34/34;
`tsc -b`, ESLint de los archivos tocados, `npm run build`, `architecture:check` (0 nuevas), guardrail
oficial `-SkipFrontendChunk`, check documental y `git diff --check` PASS. Suite completa: no
ejecutada (la ejecuta el propietario).

Riesgos residuales:
- Perfiles con `purchases.view` sin `purchases.create` pierden importar, XML, compra, NC y la
  conciliación de comprobantes sin compra; sin `purchases.update` no concilian líneas de una compra
  ya registrada. Revisar perfiles antes de desplegar (consulta de solo lectura sobre
  `access_profile_permissions`).
  Vigencia (2026-11-26): el único requisito es revisar los permisos **productivos** antes de habilitar producción. La
  aceptación histórica local se retira como requisito independiente; no se acredita ninguna revisión local.
- La pantalla de Compras (formulario de compra, fuera del alcance) no oculta las acciones de
  conciliación según el permiso; el servidor responde 403.
- Contrato fail-closed de H1: un TXT sin la columna `IDENTIFICACION_RECEPTOR` se rechaza completo.
- Guardar una compra (también manual) no exige rol Proveedor activo: registrado aparte como
  PURCHASES-MANUAL-SUPPLIER-ROLE-ACTIVE-01, sin cambios en esta entrega.
- Facturas con proveedor inactivo pasan de «Pendientes de proveedor» a «Por procesar» (siguen en
  «Solo requieren atención»).

### PURCHASES-MANUAL-SUPPLIER-ROLE-ACTIVE-01 — Rol Proveedor inactivo al guardar una compra — PUBLICADO (2026-11-13), CI #1188 SUCCESS

Hallazgo de la revisión de H4. BUG REAL reproducido: `CreatePurchaseDraftHandler` y
`UpdatePurchaseDraftHandler` rechazaban un socio inactivo, pero ninguno comprobaba
`BusinessPartnerRole.IsActive`; un proveedor con el rol Proveedor revocado (o de otro tenant) podía
recibir una compra nueva o modificar su borrador. Desde recepción ya lo bloqueaba
`ReceptionSupplierResolver`.

Excepción de reapertura (Compras CLOSED): solo el punto de guardado del borrador manual. Alta y
actualización aplican la política vigente de `ReceptionSupplierResolver`: rol Proveedor existente,
activo y del tenant, con el mismo mensaje («El tercero no tiene un rol de proveedor activo.»); el alta
conserva además el error de configuración SRI. Decisión sobre borradores existentes con rol revocado:
no se pueden guardar (se pueden descartar); no son documentos históricos. Sin cambios en
confirmación, cuentas por pagar, retenciones, compras confirmadas, documentos históricos ni F-51; sin
cambios de rutas, permisos ni contratos.

Validación agente: antes (validación neutralizada) 4 fallos de las 14 pruebas de borrador (rol revocado y
de otro tenant, en alta y actualización); después `PurchaseDraftRecoveryTests` y pruebas vecinas de
Compras/recepción 125/125 PASS, 21/21 en PostgreSQL real (`UpdatePurchaseDraftAtomicity`,
`PurchaseXmlBreakdown`, `PurchaseCostDistribution`), guardrail `-SkipFrontendChunk` y
`architecture:check` (199/199, 0 violaciones nuevas) PASS.

### PURCHASES-RECEPTION-SRI-QUERY-ENV-01 — Entorno para la consulta real del XML — CLOSED (2026-11-08)

Cerrado sin implementar la opción A (base aislada en Producción sin certificado): la consulta real del
XML ya está acreditada en
[PURCHASES-RECEPTION-SRI-REAL-EVIDENCE-01](#purchases-reception-sri-real-evidence-01--pruebas-con-documentos-sri-auténticos--closed-2026-11-08).
Contrato vigente sin cambios: la consulta usa `SriSettings.WsdlUrl` de la empresa (mismo ambiente que
la emisión) y la pausa de emisión la bloquea (SRI-TOGGLE-07, ADR-023 congelado).

## CI-1125-DB-ERROR-ASSERTION-01 — Falso positivo de confidencialidad — CLOSED (2026-11-08)

BUG REAL de prueba: buscar `5432` en todo el JSON confundía el identificador opaco de
correlación con un puerto expuesto. Reproducción determinista con identificador fijo:
14/14 casos de BD fallan con la aserción anterior. La prueba ahora valida estructura,
mensajes del catálogo, ausencia de detalle en `data` y metadatos por sus tipos/valores;
no cambia el contrato de [errores](docs/architecture/error-handling.md).

Validación agente: `ExceptionClassificationTests` 29/29 PASS, incluidos controles
negativos de filtraciones en mensajes, `data.errors` y campos adicionales en Production
y Development, e identificador/timestamp que contienen `5432`. Guardrail PowerShell
`-SkipFrontendChunk`, `architecture:check` (147/147, sin violaciones nuevas), check
documental y `git diff --check` PASS. Sin cambios productivos, ProductPicker ni reglas contables.
Gate independiente del propietario: filtro `ExceptionClassificationTests`, exit code 0
confirmado (2026-11-08). Cierre (2026-11-08): publicado en
`76432638ca888f8e7971288b12a0bf2ff8440045`; CI #1127 SUCCESS, verificado directamente en
GitHub Actions por el propietario.

## PURCHASES-PRODUCT-PICKER-RACE-01 — Carrera de foco en ProductPicker — CLOSED (2026-11-08)

Compras sigue CLOSED; reabierto solo para este defecto (hallazgo registrado en
PURCHASES-RECEPTION-FILTERS-01). Solo frontend: sin cambios de API, contratos, props ni otros módulos.

- Causa: `useEffect(() => setFocusIdx(-1), [query, status])` es un efecto pasivo; cuando los
  resultados llegan fuera de un evento, React lo difiere. Una tecla pulsada entre la aparición de
  las opciones y ese efecto quedaba anulada (`+1` seguido de `-1`): se perdía el primer `ArrowDown`.
- Corrección: el mismo reinicio con `useLayoutEffect` en `ProductPicker.tsx`; se aplica en la misma
  confirmación que muestra los resultados, antes de procesar cualquier evento. Navegación,
  `aria-activedescendant`, `aria-selected`, Enter, Escape, ratón y desplazamiento sin cambios.
- Pruebas nuevas en `ProductPicker.test.tsx` (las originales sin modificar): búsqueda con respuesta
  controlada y `ArrowDown` en la primera microtarea tras insertarse las opciones, repetida 5 veces;
  búsquedas sucesivas sin selección arrastrada a los resultados nuevos.

Validación agente: `ProductPicker.test.tsx` 14/14 en tres ejecuciones; control negativo con copia
temporal del componente anterior (eliminada): las 6 pruebas nuevas fallan 6/6; consumidores
(`PurchaseLineBreakdownModal`, `CorrectSupplierMatchModal`, `ResolvePendingProductsModal*`) 40/40;
`tsc -b`, ESLint de los archivos tocados, `npm run build`, guardrail oficial `-SkipFrontendChunk`,
`architecture:check` (0 violaciones nuevas) y `git diff --check` PASS. Suite completa no ejecutada.
Cierre autorizado por el propietario (2026-11-08): corrección publicada en
`218a33b9f9497fb9f85650811d2fe8d6d945c307`; CI #1126 SUCCESS, verificado directamente
en GitHub Actions por el propietario.

Pendiente separado de aceptación: ejecución ampliada (63 archivos) del propietario sin la
intermitencia previa; no acreditada por este cierre. Seguimiento en la [cola de trabajo](docs/agent/WORK_QUEUE.md).

Hallazgo independiente **ITEMS-LOOKUP-PICKER-FOCUS-RACE-01** (PENDING; Items FROZEN, no reabierto):
`ItemLookupPicker.tsx` reinicia `focusIdx` con `useEffect(..., [results])`, mismo patrón de
carrera. No reproducido con prueba; sin cambios. Registrado en la [cola de trabajo](docs/agent/WORK_QUEUE.md).

## ACCOUNTING-CHART-INTEGRITY-01 — Integridad del Plan de cuentas — CLOSED (2026-11-08)

Protecciones de servidor para crear, editar, activar y desactivar cuentas; reglas en
[accounting.md § Core y configuración contable](docs/architecture/accounting.md#core-y-configuración-contable).
Sin cambios de rutas, DTO, códigos de respuesta, migraciones, frontend ni motor de contabilización.

- I1: cuenta con subcuentas (activas o inactivas) no admite movimiento (422). Subcuentas: rechazo
  bajo cuenta que admite movimiento (422) o con asientos publicados, incluidos reversos (409).
- I2: desactivar o quitar movimiento se bloquea (409) por Reglas de Contabilización activas, por
  toda vinculación existente de formas de pago, cajas, motivos de caja, categorías de gasto,
  cuentas bancarias y motivos de ajuste de inventario (activos o inactivos) y por la cuenta de
  resultado del ejercicio; el mensaje nombra hasta tres referencias. Asientos y borradores no bloquean.
- I3: desactivar con algún descendiente activo de cualquier nivel (409). I4: activar, o crear una
  cuenta (nace activa), con el padre o algún ancestro inactivo (409), sin reactivar el padre;
  reutiliza la misma validación de ancestros (`AccountHierarchyRules.HasInactiveAncestor`).
- Serialización: transacción + `pg_advisory_xact_lock` exclusivo por Company (clave propia
  `Accounting.ChartOfAccounts`) adquirido antes de leer cuentas y referencias, en las cuatro
  operaciones. Lector `AccountUsageReader` (Infrastructure) tras el puerto `IAccountUsageReader`;
  reglas de árbol en `AccountHierarchyRules`; `Handle` dentro del límite de 150 líneas.
- Datos de `erp_zh_dev` (consulta de solo lectura previa): 0 violaciones de I1–I4 y 117
  referencias válidas; las reglas no bloquean operaciones válidas existentes. PENDING antes de
  desplegar en otras bases (QA, cliente): repetir el mismo diagnóstico de solo lectura; una cuenta
  con subcuentas que aún admita movimiento no podrá editarse sin desmarcar «Permite movimiento».

Validación agente: Domain `AccountHierarchyRulesTests` 24/24; Application `AccountUseCasesTests`
45/45 (12 de regresión y 33 nuevas: I1–I4, I4 al crear con padre o abuelo inactivo, siete
familias, cuenta de resultado, orden transacción → lock → lecturas, ámbito tenant/empresa); PostgreSQL real
`AccountChartIntegrityPostgreSqlTests` 7/7 (familias activas e inactivas, regla inactiva y caja
sin cuenta excluidas, aislamiento por empresa y por tenant, publicados/reversos frente a
borradores/descartes, lock por empresa y serialización de crear subcuenta frente a marcar
movimiento en el padre); HTTP `InternalCapabilitiesHttpTests` del Plan de cuentas 1/1;
`ERP.Architecture.Tests` 145/145; clase nueva asignada a `infrastructure-01` y cobertura de
descubrimiento PASS; `dotnet build` de la solución sin errores; guardrail oficial
`-SkipFrontendChunk` y `architecture:check` (0 violaciones nuevas) PASS. Perfil CI previsto:
completo (`tools/ci/backend-test-groups.json` no pertenece a ninguna lista selectiva).

Cierre autorizado por el propietario (2026-11-08): CI #1127 SUCCESS sobre
`76432638ca888f8e7971288b12a0bf2ff8440045`, verificado directamente en GitHub Actions
por el propietario. Antecedente: CI #1125 falló por el falso positivo de la prueba API
de confidencialidad (búsqueda de `5432` en el JSON completo, incluido `correlationId`);
la corrección de esa prueba quedó publicada en el commit de CI #1127, sin cambios productivos.
Se conservan los riesgos residuales y el diagnóstico previo al despliegue descritos aquí.

Limitación histórica (ACCOUNTING-CROSS-MODULE-ACCOUNT-LOCK-01, posteriormente CLOSED el
2026-12-09 con CI #1289 SUCCESS y gate propietario 156/156 PASS; no reabre esta entrega):
las configuraciones de otros módulos no tomaban el lock del Plan de cuentas; una asignación de cuenta concurrente con su desactivación o con
quitarle movimiento puede confirmarse. `PostingAccountGuard` rechaza después la contabilización
contra esa cuenta, pero no impide ni corrige la configuración inconsistente.

Reasignación con la configuración inactiva (revisión de código, sin cambios en esos módulos): las
seis familias reasignan su cuenta a otra activa y con movimiento aunque el propietario esté inactivo
(ninguno de estos handlers exige `IsActive` del propietario): formas de pago `PUT
/api/v1/payment-methods/{id}/account`, cajas `PUT /api/v1/cash-registers/{id}`, motivos de caja `PUT
/api/v1/cash-movement-reasons/{id}/account`, subcategorías de gasto `PUT
/api/v1/expenses/categories/{id}`, cuentas bancarias `PUT /api/v1/treasury/bank-accounts/{id}` y
motivos de ajuste `PUT /api/v1/inventory/adjustment-reasons/{id}/account`. Caso registrado: un
vínculo de forma de pago que dejó de ser Tarjeta/Cheque (o pasó a crédito) conserva su fila y sigue
bloqueando la cuenta, pero `SetPaymentMethodAccount` rechaza reasignarlo mientras el tipo no lo
admita. Impacto: esa cuenta no puede desactivarse ni perder movimiento. Recuperación sin cambios de
código: volver temporalmente la forma de pago a Tarjeta/Cheque, reasignar el vínculo a otra cuenta
válida y restablecer el tipo (`UpdatePaymentMethodHandler` no restringe el cambio; como la forma de
pago es común al tenant, el cambio temporal afecta a todas sus empresas y debe hacerse sin
operaciones en curso); una baja del vínculo requeriría reabrir Ventas (no autorizado).

## PURCHASES-RECEPTION-FILTERS-01 — Seguimiento de recepción electrónica — CLOSED (2026-11-08)

Mejora de seguimiento de `/purchases/reception`, solo frontend: sin cambios de backend, API, DTO,
permisos ni reglas SRI. Los filtros y conteos trabajan sobre el lote del TXT ya importado (en
memoria); no hay listado ni filtrado de servidor. Reglas: [purchases.md § 3](docs/architecture/purchases.md#3-recepción-electrónica-y-conciliación-de-ítems).

- **Filtros operativos combinables** (Y lógico): búsqueda por RUC, proveedor, número y clave de
  acceso; selector de proveedores existente; orden por emisión; Situación ERP; estado del proveedor;
  XML; Recepción y Lectura (solo estados que el backend emite); tipo; emisión desde/hasta; total
  mínimo/máximo; «Solo requieren atención» (sin registro ERP activo y con proveedor pendiente o
  inactivo, XML no almacenado o lectura `FAILED`/`PROCESSED_WITH_WARNINGS`), distinto de «Sin
  registrar». Todo cambio de criterio vuelve a la página 1.
- **KPI clicables y clasificación compartida:** las tres tarjetas filtran exactamente su partición
  exclusiva; tarjetas y «Situación ERP» comparten un único estado, sin situaciones incompatibles
  activas a la vez. Clasificación única `receptionErpRecordView` / `receptionSummaryBucket`.
- **Barra compacta** (`ZHFilterBar plain`): búsqueda, proveedor y orden; segunda línea con
  «Solo requieren atención» (checkbox del DS + ayuda contextual `ZHFieldHelp`), «Más filtros (n)»,
  contador y «Limpiar filtros»; criterios avanzados en cuadrícula plegable, cerrada al inicio.
- **Contadores de documentos únicos:** tarjetas y «Mostrando N de M comprobantes» cuentan cada
  `documentId` una vez; los repetidos idénticos del lote se unifican.
- **Repetidos contradictorios «En revisión»:** mismo `documentId` con datos distintos: todas sus
  filas visibles, sin elegir una como correcta, etiqueta «En revisión» en Registro ERP, fuera de las
  tres tarjetas, contado una vez en el total, aviso con el número de documentos únicos y opción
  «En revisión» en Situación ERP. No modifica datos persistidos.
- **Descarga de XML pendientes en lotes de máximo 50** (límite existente del backend), secuenciales,
  con agregación de resultados por documento. Corrige el rechazo total del lote con más de 50
  pendientes.
- **Concurrencia y errores parciales:** mientras corre el lote se bloquean otra descarga en lote y
  las consultas individuales; se excluyen las filas que ya se consultan. Un lote fallido deja sus
  filas en error de sesión y ningún documento se da por descargado sin confirmación del backend.
- **XML:** «Almacenado» solo cuando el documento salió de `IMPORTED`; «Consultando» y «Error en esta
  sesión» son estados de la sesión, no persistidos (no existe historial de intentos ni estado
  «XML validado»).

Validación agente: Vitest focal 549/549 PASS (recepción: utils, hooks, filtros y página; ayuda;
i18n), visual en Chromium real `PurchaseReceptionFilters.visual.test.tsx` 6/6 PASS a 390, 768 y
1440 px con filtros cerrados y abiertos, sin desborde de página; `tsc -b`; ESLint de los archivos
tocados; `npm run build`; `architecture:check` (0 violaciones nuevas); guardrail oficial
`-SkipFrontendChunk`; check documental y `git diff --check` PASS. Perfil CI previsto: frontend.
Revisión visual y funcional del propietario: APROBADA (2026-11-08).

Cierre (2026-11-08): commit `e9adecc71` publicado en `main`; CI #1123 SUCCESS (confirmado por el
propietario). Evidencia local conservada: Vitest focal 549/549 y visuales 6/6 PASS; revisión visual
y funcional aprobada por el propietario.

Aceptación con TXT auténticos del SRI: acreditada después en
[PURCHASES-RECEPTION-SRI-REAL-EVIDENCE-01](#purchases-reception-sri-real-evidence-01--pruebas-con-documentos-sri-auténticos--closed-2026-11-08)
(cierra PURCHASES-RECEPTION-SRI-TXT-VALIDATION-01).

Registrado sin abrir trabajo (requieren backend; separados de esta entrega):
- Persistencia del intento de consulta XML («consulta fallida» que sobreviva a recargar): exige
  campo y migración en `PurchaseReceptionDocument` y reabrir `DownloadPurchaseReceptionXmlHandler`
  (ADR-046); registrado como PURCHASES-RECEPTION-XML-ATTEMPT-01 en la cola de trabajo.
- Bandeja histórica: no existe endpoint de listado de recepciones; la pantalla solo muestra el TXT
  importado en la sesión.
- Backend: el verificador consulta por fila (N+1); `NotFoundInSri` no se emite (SRI caído llega como
  `SriError`); una clave de acceso repetida en el TXT devuelve dos filas con el mismo `documentId`;
  `PurchaseReceptionDocument.Cancel()` no tiene llamador (`CANCELLED` no se produce).

Hallazgo **PURCHASES-PRODUCT-PICKER-RACE-01** (fuera de esta entrega; Compras CLOSED): carrera entre
el efecto que reinicia `focusIdx` en `ProductPicker` (`useEffect(() => setFocusIdx(-1), [query,
status])`) y la navegación por teclado durante la actualización de resultados: si la primera tecla
llega antes de que se aplique el efecto pasivo, se pierde un `ArrowDown`. Reproducido de forma
determinista con una sonda temporal (eliminada). Evidencia en tres ejecuciones ampliadas (63
archivos): 704/705, 704/705 y 705/705; falla `ProductPicker.test.tsx` › «navega con teclado
(activedescendant) y selecciona con Enter» — esas ejecuciones no son PASS. Decisión: resolver
después corrigiendo el componente con pruebas deterministas, no con un parche del test; sin cambios
en esta entrega. Corrección implementada después: ver PURCHASES-PRODUCT-PICKER-RACE-01 (IMPLEMENTED /
PENDING CI) al inicio de este documento.

## ACCOUNTING-CHART-UX-01 — Plan de cuentas UX/UI — CLOSED (2026-11-08)

Mejora UX/UI de `/accounting/chart-of-accounts`, solo frontend: sin cambios de backend, API, DTO ni
reglas contables. Code, AccountType y Nature siguen inmutables; el servidor sigue validando la
jerarquía canónica, ciclos, unicidad y la desactivación con reglas de contabilización activas.

- **Árbol contable expandible sobre `ZHDataTable`** (sin tabla paralela): jerarquía construida con
  `parentAccountId` y orden natural por código en el modelo puro `utils/accountTreeModel.ts`; una
  cuenta con padre ausente, propio o en ciclo se muestra como raíz señalada «(padre no disponible)».
  Inicio con niveles 0 y 1 visibles; disclosure oficial `ZHBtn expanded` con nombre accesible;
  «Expandir todo» y «Contraer todo».
- **Búsqueda y filtros con contexto:** coincidencias más sus ancestros, atenuados y marcados
  «(contexto)»; el filtro por nivel presenta una lista plana. Filtros únicos en `ZHFilterBar plain`
  (Buscar, Tipo, Clase, Estado, Nivel, Limpiar filtros); se retiran los chips duplicados de estado.
- **Contador corregido:** sin filtros, filas visibles según expansión; con filtros, coincidencias y
  cuentas de contexto por separado; siempre el total («6 visibles · 109 cuentas en total»,
  «1 coincidencia · 2 cuentas de contexto · 109 cuentas en total»). Región `aria-live`.
- **Cinco columnas** (Cuenta, Tipo / Naturaleza, Clase, Estado, Acciones; sin N° ni Nivel) con
  `table--compact` y **cuatro indicadores** (Total, Agrupadoras, Movimiento, Inactivas).
- **Crear, crear subcuenta y editar en `ZHModal` oficial** (`AccountFormModal`): mismos esquemas
  Zod, payloads, mensajes y `applyServerErrors`; el padre se deduce del código y se muestra en solo
  lectura (sin selector con opciones inválidas); crear subcuenta precarga prefijo, tipo y
  naturaleza; confirmación de descarte con cambios; foco al primer campo y retorno al control que
  abrió el modal.
- **Permisos visibles** según las autorizaciones reales: `accounting.create` (crear y crear
  subcuenta), `accounting.update` (editar y activar), `accounting.delete` (desactivar). Se
  conservan las confirmaciones de activar/desactivar.
- PR-7: `ChartOfAccountsPage.tsx` baja de 588 a 474 líneas; su excepción ADR-047 se retira de
  `architecture-grandfather.json`.

Validación agente: Vitest focal 55/55 PASS (modelo 11, página 23, modal 9, visual en Chromium real
`ChartOfAccountsPage.visual.test.tsx` 12/12 a 390, 768 y 1440 px: sin desborde de página, controles
y modal dentro del viewport); `tsc -b`; ESLint de los archivos tocados; `npm run build`;
`architecture:check` (0 violaciones nuevas); guardrail oficial `-SkipFrontendChunk`; check
documental y `git diff --check` PASS. Revisión visual del propietario: APROBADA (2026-11-08).

Registrado sin abrir trabajo: avisos informativos del modal al cambiar la clase de una cuenta, que
no bloquean ni sustituyen validaciones del servidor; el riesgo de integridad se resolvió después en
[ACCOUNTING-CHART-INTEGRITY-01](#accounting-chart-integrity-01--integridad-del-plan-de-cuentas--closed-2026-11-08)
(CLOSED, CI #1127 SUCCESS); su limitación de concurrencia entre módulos se resolvió posteriormente mediante
ACCOUNTING-CROSS-MODULE-ACCOUNT-LOCK-01 (CLOSED el 2026-12-09, CI #1289 SUCCESS,
gate propietario 156/156 PASS). DEBT: sin
`role="treegrid"` ni navegación por flechas (requeriría ampliar `ZHDataTable`).

Cierre (2026-11-08): commit `bd816be40` publicado en `main`; CI #1121 SUCCESS en el primer intento
con perfil completo: Frontend, Backend, Architecture guardrails, Identity guardrails y `CI gate`
PASS; Publish omitido (SKIPPED). Evidencia local conservada: Vitest focal 55/55 PASS, incluidas
12/12 visuales en Chromium real; revisión visual aprobada por el propietario.
ACCOUNTING-CHART-INTEGRITY-01 quedó CLOSED después (CI #1127 SUCCESS); pendiente independiente entonces:
ACCOUNTING-CROSS-MODULE-ACCOUNT-LOCK-01, posteriormente CLOSED el 2026-12-09 con CI #1289
SUCCESS y gate propietario 156/156 PASS. Los backfills conservan su pendiente independiente previo al despliegue.

## EXPENSE-CATEGORIES-UX-01 — Catálogo de gastos UX/UI — CLOSED (2026-11-08)

Corrección UX/UI de `/expenses/categories`, solo frontend: sin cambios de backend, API, DTO, permisos,
cuentas contables ni reglas de contabilización. Causa corregida: el editor vivía en una columna
derecha sin fijar (y bajo el árbol en ≤ 1024 px), por lo que al seleccionar un nodo bajo en un árbol
extenso el formulario quedaba fuera de la zona visible.

- **Editor en `ZHModal` oficial** (`md`) en lugar de la columna lateral; reutiliza
  `ExpenseCategoryFormPanel` (sin formulario paralelo). Títulos «Crear tipo de gasto», «Crear
  categoría», «Crear subcategoría» y «Editar …»; subtítulo con la ruta jerárquica («Dentro de: …» /
  «Ubicación: …» / nivel raíz). Guardar es `submit` del formulario en el pie oficial.
- **Protecciones:** `closeOnBackdrop={false}`; sin cierre durante el guardado (Cancelar deshabilitado,
  X y Escape ignorados); con cambios sin guardar, Cancelar/X/Escape piden confirmación con
  `message.confirm`; cierre solo tras guardado exitoso; foco al primer campo al abrir y de vuelta al
  control que abrió el modal al cerrar.
- **Jerarquía compacta y expandible:** una sola zona para el árbol; filas sin altura mínima de 64 px y
  guía vertical por nivel; descripción como línea secundaria solo si existe; expandir/contraer tipos y
  categorías con disclosure oficial `ZHBtn expanded` (`aria-expanded`/`aria-controls`), independiente
  de seleccionar y editar; «Expandir todo» y «Contraer todo» (conserva visible la ruta del nodo
  seleccionado). Tras guardar se recarga el árbol, se conserva/selecciona el nodo y se expanden sus
  ancestros. En ≤ 640 px el nodo ocupa el ancho completo y las acciones pasan a una segunda línea.
- **Sin cambios de lógica:** campos, cuenta destino solo en subcategorías (activa, de gasto y con
  movimientos), validaciones cliente, errores de API por campo, permisos
  `expenses.catalog.{view,create,update,activate,deactivate}` y confirmación de activar/desactivar.
  Textos de la pantalla con tildes corregidas. CSS del módulo reducido (sin diseño de dos columnas,
  detalle lateral ni clases por profundidad); helpers puros en `utils/expenseCategoryModel.ts`.

Validación agente: Vitest del módulo Gastos 100/100 PASS en 12 archivos (página del catálogo 19/19:
creación en los tres niveles, edición, cuenta solo en subcategoría, validación y error 422, guardado
y recarga, Cancelar/Escape, confirmación de descarte, bloqueo durante guardado, foco, permisos,
expansión y selección; regresión de activar/desactivar); visual en Chromium real
`ExpenseCategoriesPage.visual.test.tsx` 6/6 PASS a 1280, 768 y 320 px (sin desborde de página, modal
dentro del viewport, filas compactas, nodos contraídos ocultos); `tsc -b`; ESLint del módulo;
`architecture:check` (0 violaciones nuevas); check documental; guardrail oficial
`-SkipFrontendChunk` y `git diff --check` PASS. Revisión visual y funcional del propietario: APROBADA
(2026-11-08).

Registrado sin abrir trabajo: DEBT — el formulario del catálogo conserva estado controlado manual
(sin React Hook Form + Zod, F-V1/F-V2), no ampliado por esta fase; el árbol usa listas anidadas con
botones nativos y disclosure, sin `role="tree"` ni navegación por flechas.

Cierre (2026-11-08): commit `29e386e60` publicado en `main`; CI #1119 SUCCESS en el primer intento
con perfil frontend selectivo: CI change plan, Stack Audit, Architecture guardrails, Frontend,
Identity guardrails y `CI gate` PASS; Backend y Publish omitidos (SKIPPED) conforme al perfil
frontend. Evidencia local conservada: Vitest del módulo Gastos 100/100 PASS y visual en Chromium
real 6/6 PASS; revisión visual y funcional aprobada por el propietario.

## SRI-MONITOR-UX-01 — Monitor de documentos electrónicos SRI — CLOSED (2026-11-08)

Reorganización UX/UI de `/sri/electronic-documents/monitor` con los componentes oficiales del Design
System, solo frontend: sin cambios de backend, API, DTO, firma XAdES, comunicación SRI, reintentos ni
máquina de estados. Contrato vigente en [Frontend § Monitor SRI](docs/architecture/frontend.md#monitor-de-documentos-electrónicos-sri-sri-monitor-ux-01).

- **Pestañas** `ZHTabBar` Resumen, Documentos y Servicios SRI; fuera de ellas, «Actualizar» (recarga
  la pestaña visible y fuerza la salud SRI), salud compacta y aviso de emisión pausada. Cada pestaña
  consulta solo lo que muestra; solo la última respuesta de cada consulta actualiza el estado.
- **Resumen:** los diez indicadores existentes en Estado actual, Hoy y Seguimiento (`ReportKpiCard` +
  `.pg-kpis`, `ZHFieldHelp`); «Registrados hoy» (antes «Total emitidos hoy») y tiempo promedio
  marcado como histórico; los indicadores con filtro abren Documentos; «Requieren atención» lista los
  cinco más recientes en Rechazado, Reintentos agotados, Falló la generación y Despachando con la
  misma API, y «Ver todos» abre Documentos con ese filtro.
- **Documentos:** filtros siempre editables, búsqueda con `useDebounce`, selector de estado que refleja
  los grupos del Resumen y tabla compacta según `ZH-DS-TABLE-DENSITY-01` (Documento, Estado,
  Cliente / Proveedor · Empresa, Fechas e intentos, SRI / Acceso) con «Ver detalle» por teclado.
  `DeadLetter` se muestra «Reintentos agotados» (única causa en el dominio).
- **Ficha operativa del detalle** (solo Monitor; Ventas y Notas de crédito conservan
  `ElectronicDocumentDiagnosticPanel`): situación ante el SRI con significado o incidencia, recepción
  y autorización SRI separadas del estado documental, número y fecha de autorización, clave de acceso
  completa con copia, última respuesta del SRI, fechas e intentos, XML y RIDE según disponibilidad;
  historial, todos los mensajes y datos de soporte plegados. Reintentar, Conciliar, Corregir y
  retransmitir, Descargar RIDE, permisos, confirmaciones y bloqueos por pausa SRI sin cambios.
- **Servicios SRI:** salud detallada de Recepción y Autorización con ayuda; «Sin verificar» neutro.
- **Panel compartido:** ambiente por nombre (Pruebas/Producción) y unidad de duración traducida;
  claves i18n faltantes completadas. Subtítulo corregido (la pantalla no es de solo lectura).
- **Estándar global** `ZH-DS-TABLE-DENSITY-01` (agrupación semántica y densidad de tablas) en
  [Frontend](docs/architecture/frontend.md#agrupación-semántica-y-densidad-controlada-de-tablas-zh-ds-table-density-01),
  para implementaciones y mejoras futuras, sin migración masiva.
- **Limpieza:** CSS `.edm-dashboard-*`, `.edm-retry-suffix`, `.edm-retry-btn`, `.edm-detail-grid` y
  claves i18n huérfanas del Monitor eliminadas; excepción `.edm-dashboard-primary` retirada de la SSOT.

Validación agente: Vitest focal 216/216 PASS en 21 archivos (Monitor, ficha operativa, recepción y
autorización, panel compartido, `ZHDataTable`, `ZHDataValue`, Ventas/NC, salud SRI, ayudas,
Retenciones, pestañas y disclosure), incluida la paridad i18n es/en; `tsc -b`; ESLint focal;
`architecture:check` 147/147 (0 violaciones nuevas, Design System, i18n-keys y CSS PASS); check
documental PASS; guardrail oficial `-SkipFrontendChunk` y `git diff --check` PASS. Verificación visual
a 1440 y 390 px con API simulada (sin desborde de página, teclado y búsqueda sin pérdida de foco).
Revisión visual y funcional del propietario: APROBADA (2026-11-08).

Registrado sin abrir trabajo: «Estado actual» del Resumen mezcla los ambientes de Pruebas y
Producción y no cuenta Despachando (cálculo del backend, explicado en la ayuda); el detalle entrega
solo los 20 eventos más recientes, por lo que la recepción de documentos con muchos reintentos puede
mostrarse «Sin confirmación de recepción»; los mensajes SRI no informan su etapa; la fecha de emisión
del origen no está en el contrato del detalle; los XML no disponibles se muestran deshabilitados; en
móvil la tabla se desplaza dentro de su contenedor y sus celdas pueden ocupar más de dos líneas; el
listado de Ventas conserva «Con error» para `DeadLetter` (clave propia de Ventas).

Cierre (2026-11-08): commit `14885cddc` publicado en `main`; CI #1117 SUCCESS en el primer intento
(completado el 2026-11-08) con perfil frontend selectivo: CI change plan, Stack Audit, Architecture
guardrails, Identity guardrails, frontend y `CI gate` PASS; backend y publicación API omitidos
(SKIPPED) conforme al plan. Pruebas focales locales 216/216 PASS; revisión visual y funcional
aprobada por el propietario. El cierre comprende todas las mejoras del Monitor SRI (pestañas,
indicadores, filtros, búsqueda, salud SRI, tabla compacta, ficha operativa, ayudas e i18n es/en) y el
estándar global `ZH-DS-TABLE-DENSITY-01` documentado en [Frontend](docs/architecture/frontend.md).

## ACCOUNTING-POSTING-RULES-UX-01 — Reglas contables UX/UI — CLOSED (2026-11-07)

Mejora UX/UI de `/accounting/configuration/posting-rules` con los componentes oficiales del Design
System, sin cambios de backend, DTO, endpoints, motor contable, permisos, validaciones ni reglas de
activación. Reglas vigentes en [Contabilidad § 23](docs/architecture/accounting.md) (pantalla
actualizada) y [Frontend](docs/architecture/frontend.md).

- **Lista → Detalle** con `ConfigTabsLayout`. Lista: `ZHFilterBar` (módulo, hecho contable, estado) y
  una sola `ZHDataTable` con una fila por hecho del catálogo y por regla antigua fuera de él, sin
  duplicados; columnas Operación, Módulo, Tipo de regla, Estado, Diagnóstico (solo con problemas) y
  acción «Ver detalle» o «Configurar» según permiso.
- **Tipos** Fija (sin lado dinámico), Mixta (líneas fijas más un lado del origen) y Habilitadora (sin
  bases de importe); **estados** Activa, Inactiva, Sin regla y No soportada.
- **Detalle:** operación, módulo, estado, tipo, clave técnica, bases de importe y última
  modificación; un único aviso de problemas cuando existen; una sola tabla «Asiento que genera»,
  Debe y Haber, que distingue la cuenta fija configurada (con su base de importe y problemas de la
  cuenta) de la cuenta aportada por el módulo origen, nunca representada como fija. Las habilitadoras
  muestran ambos lados del origen sin advertencias de líneas faltantes. Cada cuenta del origen está
  verificada contra el traductor de su hecho; sin verificación se usa el texto genérico.
- **Etiquetas y ayudas es/en:** módulos Inventario, Caja y Carga inicial; 13 hechos contables
  (incluidos `BankDeposit`, `CashCountShortage`, `CashCountSurplus` y el ASI de apertura); 4 bases de
  importe; textos `dynamic.debit|credit` corregidos; tres ayudas `ZHFieldHelp` (qué es una regla,
  cómo leer el asiento, efecto de activar o desactivar).
- **Sin cambios de comportamiento:** reutiliza `PostingRuleEditorModal` sin modificar, los permisos
  `accounting.view` / `accounting.rules.manage` y la confirmación al desactivar.

Validación agente: Vitest focal 51/51 PASS en 5 archivos (18 nuevas de Reglas contables, incluida la
paridad i18n, más Libro Diario, detalle de asiento y contabilizaciones); `tsc -b`; ESLint focal;
`architecture:check` (0 violaciones nuevas, incluido i18n-keys); guardrail oficial
`-SkipFrontendChunk` y `git diff --check` PASS. Revisión visual del propietario en la aplicación
local.

Registrado sin abrir trabajo: `ConfigTabsLayout` rotula la primera pestaña «Lista» en ambos idiomas
(texto fijo del componente compartido, no modificado); en móvil las tablas se desplazan dentro de su
tarjeta; el importe de las filas del origen se describe de forma genérica porque el DTO no lo
detalla; la redirección `/accounting/posting-rules` se conserva.

Cierre (2026-11-07): commit `55ff049af` publicado en `main`; CI #1115 SUCCESS en el primer intento
(unos 5 min) con perfil frontend selectivo: plan, Stack Audit, Architecture guardrails, Identity
guardrails, frontend y `CI gate` PASS; backend y publicación API omitidos (SKIPPED) conforme al plan.

## ACCOUNTING-REPORTS-PRO-15 — Reportes contables profesionales — CLOSED (2026-11-07)

Formatos profesionales de los cinco reportes de `/accounting/reports`, solo frontend y de solo
lectura: sin cambios de backend, DTO, endpoints, cálculos contables ni permisos. Importes y
verificaciones salen del backend sin recálculo ni cambio de signo. Reglas vigentes en
[Contabilidad](docs/architecture/accounting.md) y [Frontend](docs/architecture/frontend.md).

- **Libro Diario:** cada asiento con encabezado (número, fecha, operación y documento de origen),
  líneas con código, cuenta, Debe y Haber, y total por asiento; pie con los totales de la página
  identificando página y rango de asientos; aviso si los totales de página de la API no cuadran;
  paginación por asientos que conserva los filtros.
- **Libro Mayor:** mayor por cuenta con saldo inicial, movimientos con saldo acumulado, totales y
  saldo final; índice de cuentas con saldo o movimientos, que informa las omitidas; una cuenta
  elegida en el filtro abre su mayor directamente.
- **Balance de Comprobación:** cuentas agrupadas por tipo con seis importes (saldo inicial,
  movimientos y saldo final, en columnas deudora y acreedora) y fila «Comprobación» diferenciada:
  cuadre de movimientos según `isBalanced` del backend; saldos inicial y final como comparación de
  los totales recibidos.
- **Estado de Resultados:** escalonado Ingresos → (−) Costos → (=) Utilidad bruta → (−) Gastos →
  (=) Utilidad o pérdida neta, en columnas Detalle | Total; un resultado negativo se rotula como
  pérdida conservando importe y signo.
- **Balance General:** clasificado con los grupos del Plan de Cuentas, totales por sección,
  Total Pasivo + Patrimonio y comprobación contable según `isBalanced`/`difference` del backend.
- **Ayuda contextual es/en** «¿Qué es?» y «¿Cómo se lee?» en cada reporte (`ZHFieldHelp`, sistema
  oficial de ayuda).
- Cada pestaña consulta solo al pulsar «Consultar», con el rango validado, y nunca muestra datos de
  una consulta anterior tras un error.

Validación: 21 pruebas nuevas en `AccountingReportsPage.test.tsx` y
`AccountingReportsStatements.test.tsx`; Vitest focal 111/111 PASS antes de la publicación.
Revisión funcional del propietario desde la aplicación local autenticada: cinco reportes,
15/15 comprobaciones conformes. No constituye una auditoría integral de PostgreSQL.

Cierre (2026-11-07): commit `3cf49b5d4` publicado en `main` y cubierto por CI #1114 SUCCESS
(arquitectura, frontend, seguridad, backend y `CI gate` PASS; publicación API omitida). El job
frontend de CI ejecuta lint, `platform:guard`, build y guardrails, no Vitest. Detalle del perfil
y de los intentos de esa ejecución en [CI-SELECTIVE-01](#ci-selective-01--ci-selectivo--perfiles-documental-y-frontend-validados-backend-y-mixto-pendientes-de-evidencia-2026-11-07).

Registrado sin abrir trabajo (alcance de esta versión): sin subtotales por grupo o sección en
Balance de Comprobación y Balance General (encabezados de grupo sin importe); totales del Libro
Diario y mayor por cuenta limitados a la página consultada; sin Plan de Cuentas disponible, el
Balance General muestra las cuentas sin agrupar; Total Pasivo + Patrimonio es la única suma de
presentación calculada en frontend (dos totales del backend, con Decimal.js).

## ZH-DS-TABBAR-RESPONSIVE-01 — ZHTabBar responsive en móvil — CLOSED (2026-11-07)

Solución responsive oficial de `ZHTabBar` (Design System), aplicable a todos sus consumidores.
Reglas vigentes en [Frontend](docs/architecture/frontend.md).

- Hasta 768 px, si las pestañas no caben, la barra se desplaza horizontalmente dentro de sí misma
  (`overflow-x: auto`, `overscroll-behavior-x: contain`) en lugar de ensanchar la página: sin
  desbordamiento del contenedor ni pestañas inaccesibles.
- La pestaña activa y la que recibe el foco de teclado se desplazan a la vista moviendo solo el
  scroll de la barra, nunca el de la página; la línea inferior pasa a sombra interior para no
  recortar el indicador activo, y el contorno de foco se dibuja hacia dentro.
- Escritorio sin cambios: los estilos solo aplican en la media query móvil y, sin desbordamiento,
  el desplazamiento no actúa.

Validación: dos pruebas nuevas en `ZHTabBar.test.tsx` (pestaña activa y enfocada a la vista;
sin desbordamiento no se toca el scroll), dentro de las focales 111/111 PASS.

Cierre (2026-11-07): commit `102047c0c` publicado en `main`, cubierto por CI #1114 SUCCESS junto
con `3cf49b5d4`.

## ACCOUNTING-JOURNAL-UX-01 — Asientos contables UX/UI — CLOSED (2026-11-06)

Mejora UX/UI de Asientos contables con los componentes oficiales del Design System, sin cambios de
backend, DTO, endpoints, reglas contables ni permisos. Reglas vigentes en
[Contabilidad § 11](docs/architecture/accounting.md) (API/UI de manuales) y
[Frontend](docs/architecture/frontend.md) (`ZhSearchSelect`).

- **Listado** `/accounting/journal-entries`: filtros de origen, estado y rango de fechas en
  `ZHFilterBar` (parámetros ya admitidos por el GET); siete columnas compuestas en dos líneas con
  badges de módulo y estado, indicador de descuadre y detalle por botón o fila.
- **Detalle** `/:id`: estado destacado, «Datos del asiento» y «Documento de origen» en
  `.zh-summary-grid`, movimientos con totales y un único aviso de cuadre según `isBalanced`;
  reversos, referencias y, en manuales, acciones antes del contenido e intentos después de las líneas.
- **Creación y edición de manuales** `/new` y `/:id/edit`: `ZHGrid` de tres campos, tabla editable
  compacta, Debe/Haber `positiveOnly`, totales y diferencia de presentación con `decimal.js`, aviso de
  cuadre informativo (el Draft puede guardarse desbalanceado), `ZHFormActions`, confirmación antes de
  publicar y mensaje visible si la publicación falla (el borrador y su intento se conservan).
- **Validación previa de cuentas no imputables**: con una cuenta agrupadora o inactiva, «Guardar y
  publicar» marca la línea y muestra un aviso sin llamar al API; «Guardar borrador» no cambia.
  `PostingAccountGuard` sigue siendo la autoridad.
- **`ZhSearchSelect` con `portal`** opt-in (default `false`): lista anclada con
  `useAnchoredOverlayPosition` + `.zh-picker__dropdown--floating`; solo la usa el editor de manuales.
- i18n es/en con paridad de claves `accounting.journal.*`.

Validación agente: Vitest focal 239/239 en 23 archivos (Contabilidad, `ZhSearchSelect` y sus
consumidores, carga inicial, launcher, i18n); `tsc -b`; ESLint de los archivos cambiados;
`architecture:check` (0 violaciones nuevas, incluido i18n-keys); guardrail oficial
`-SkipFrontendChunk`; Stack Audit y `git diff --check` PASS. Verificación visual en navegador real
(componentes reales, API simulada) en escritorio y móvil: sin desbordamientos, desplegable de cuentas
sin recortes y publicación bloqueada sin llamadas de escritura al API.

Cierre (2026-11-06): commit `2534f5646` publicado en `main`; CI #1112 SUCCESS en 4 min 36 s con
perfil frontend (arquitectura, frontend, seguridad y `CI gate` PASS; backend y publicación API
omitidos por el plan), según evidencia de GitHub confirmada por el propietario.

Registrado sin abrir trabajo: códigos de Contabilidad aún sin entrada en `MessageCatalog` (deuda
ADR-027; el usuario ve el mensaje específico de `data.errors`); nombres de usuario en manuales
(requiere ampliar DTO en backend); elementos de la referencia visual que exigirían ampliar el Design
System (columna lateral, icono de cabecera, fecha larga, paginación de `ZHDataTable`).

## CI-SELECTIVE-01 — CI selectivo — PERFILES DOCUMENTAL Y FRONTEND VALIDADOS; BACKEND Y MIXTO PENDIENTES DE EVIDENCIA (2026-11-07)

Reglas, perfiles y `CI gate` en
[Enforcement § Plan de CI y activación selectiva](docs/architecture/enforcement.md#plan-de-ci-y-activación-selectiva).

- Etapa 1 (preparación del detector, plan y `CI gate`): commit `44f3f9709`, CI #1110 SUCCESS.
- Etapa 2 (activación): commit `01f1ff6f3`; CI completo de activación #1111 SUCCESS.
- Perfil frontend: CI #1112 SUCCESS sobre `2534f5646`; backend y publicación API omitidos
  correctamente por el plan.
- **Perfil documental validado** con CI #1113 SUCCESS sobre `ed593b2ce` (push
  `2534f5646..ed593b2ce`, solo `STATUS.md`; plan reproducido: perfil y arquitectura `documentation`):
  Stack Audit, Identity guardrails, Platform Control Plane guard, «Documentation references and
  authority» y `CI gate` PASS; backend, frontend, checks de código de arquitectura y publicación API
  SKIPPED conforme al plan.
- CI #1114 sobre `3cf49b5d4` (push `ed593b2ce..3cf49b5d4`, solo archivos de `frontend/src/`):
  perfil efectivo **completo**, no frontend. Causa confirmada al reproducir el plan con
  `tools/ci/ci_changes.mjs` versionado: `frontend/src/modules/accounting/pages/reports/reportScope.tsx`
  coincide con el término `scope` del patrón de rutas sensibles, que exige perfil completo; los
  otros 19 archivos se clasifican como frontend. Es la regla intencional de «seguridad sensible →
  completo», aplicada por nombre de ruta: el archivo es un componente de presentación, sin efecto
  de seguridad (falso positivo conservador del patrón). Esta ejecución no valida el perfil
  frontend selectivo. Intentos: el 1 falló en `Backend (infrastructure-08)` y, por consiguiente,
  en `CI gate`; el 2 relanzó solo los jobs fallidos y terminó en SUCCESS. La causa del fallo del
  intento 1 no está determinada (los registros requieren acceso autenticado).
- **Perfil frontend selectivo validado** con CI #1115 SUCCESS sobre `55ff049af` (push
  `3cf49b5d4..55ff049af`: archivos de `frontend/src/` más `STATUS.md` y `accounting.md`, sin rutas
  sensibles): plan, Stack Audit, Architecture guardrails, Identity guardrails, frontend y `CI gate`
  PASS; backend y publicación API SKIPPED conforme al plan. El hallazgo de #1114 se conserva.

Estado (2026-11-07): etapas 1 y 2 publicadas; perfiles completo (#1111), frontend (#1112, #1115)
y documental (#1113), y `CI gate` con omisiones según el plan, verificados en GitHub Actions
(evidencia confirmada por el propietario y por los jobs de cada ejecución). **Pendiente para el
cierre:** primera ejecución real independiente de los perfiles backend y mixto, criterio de
[Enforcement](docs/architecture/enforcement.md#plan-de-ci-y-activación-selectiva). Su clasificación
ya está cubierta por `ci_changes.test.mjs` (36/36), pero eso no sustituye la evidencia de Actions.
El falso positivo de #1114 está diagnosticado y documentado, no corregido.

## B-02 — pruebas obsoletas de Compras actualizadas — CLOSED (2026-11-06)

Bloqueante B-02 de la auditoría de lanzamiento. Compras V1 **continúa CLOSED**
([DOC-CLEANUP-COMPRAS-01](#doc-cleanup-compras-01--compras-v1-aprobado-y-closed-2026-11-03)): los seis
fallos deterministas eran expectativas anteriores a decisiones aprobadas, no defectos funcionales.
Reproducción previa en `4ab84b0ba`: 69/75. `purchaseLinePresentation.test.ts` (5) pasa a esperar la regla
vigente de [Compras § 2](docs/architecture/purchases.md#2-borrador) (`a55057a9c`): editar cantidad,
costo o presentación de una línea XML cambia la base operativa y conserva IVA/ICE/IRBPNR fiscales del
XML. `PurchaseFormFeedback.test.tsx` (1) expande «Detalle» antes de buscar el aviso de equivalencia en
unidad base (detalle contraído, 2026-10-29). En `PurchasesPage.tsx` solo se corrige el comentario que
describía el recálculo anterior. Sin cambios de lógica, impuestos, backend, API, contabilidad ni diseño.

Validación agente: Vitest focal 139/139 en 4 archivos (`purchaseLinePresentation`,
`PurchaseFormFeedback`, `purchaseCalc`, `PurchaseLineCard.compact`); `tsc -b`; ESLint focal (solo el
aviso `max-lines` existente de `PurchasesPage.tsx`); `architecture:check` (0 violaciones nuevas),
guardrail oficial `-SkipFrontendChunk` y `git diff --check` PASS. Sin SRI ni datos reales.

Cierre (2026-11-06): commit `db6d33d32` publicado en `main`; CI #1108 SUCCESS; suite frontend
completa de Vitest sobre `db6d33d32` (el CI frontend no ejecuta Vitest) 3.699 PASS, 0 FAIL, 0 SKIP
en 363 archivos; focales 139/139; TypeScript, ESLint, controles de arquitectura y documentación
PASS. Las seis pruebas obsoletas quedaron actualizadas sin cambiar la lógica funcional. Compras
V1 continúa CLOSED y sus reglas no cambian.

## UIUX-GLOBAL-ACTIONS-CLIENTS-01 — SUPERADO POR BP-CONSOLIDATION-01 (2026-11-26); publicado en 4ab84b0ba, CI #1106 SUCCESS (2026-11-06)

> Conciliación 2026-11-26 (GitHub Actions consultado por API): publicado en `4ab84b0ba`,
> [CI #1106 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/42223667591). Esto supera «Sin staging/commit/push». El CI frontend no ejecuta Vitest.
> Decisión del propietario (2026-11-26, [aprobaciones](#aprobaciones-del-propietario--2026-11-26)): **superado por
> [BP-CONSOLIDATION-01](#bp-consolidation-01--business-partners--clientes-y-proveedores--completada--closed-2026-11-15)**;
> la fila y el menú descritos abajo son históricos y no se registra aceptación visual de esa interfaz.

Bloque 2 de [UIUX-GLOBAL-ACTIONS-AUDIT-01](docs/agent/UIUX-GLOBAL-ACTIONS-AUDIT-01.md#11-seguimiento-uiux-global-actions-clients-01-bloque-2--clientes-2026-11-06):
la fila de Clientes muestra Ver y Editar (con permiso) y agrupa Empresa, Clasificación, Agregar
como proveedor y Activar/Desactivar en «Más acciones» (`MasterDataCustomerListActions`, `portal`
solo en este menú). Permisos, `canAssignAsSupplier`, callbacks, confirmaciones y estados de
guardado se conservan; un usuario con solo `configure-company` accede a Empresa; sin ítems no hay
menú. Responsive por clase de columna (320–1440 px sin scroll horizontal), foco devuelto al
disparador tras cerrar menú, modal o confirmación. Resuelve AA-D2 («++ Proveedor») y AA-D3.
Contrato en [Frontend § Listado de Clientes](docs/architecture/frontend.md#listado-de-clientes).
Sin cambios en backend, endpoints, permisos, reglas de negocio, estilos globales, Proveedores ni
Compras; sin `ZHRowActions`.

Validación agente: Vitest focal 107/107 en 8 archivos (acciones de Clientes/Proveedores, lista,
páginas de Clientes y Proveedores, `ZHLineAction`) e i18n 31/31; Compras `PurchaseLineCard` y
`ProductPicker` PASS; `PurchaseFormFeedback` 1 fallo preexistente, reproducido en `HEAD` limpio.
`tsc -b`, ESLint focal, `architecture:check` (0 violaciones nuevas, `i18n-keys` PASS), guardrail
oficial `-SkipFrontendChunk` y `git diff --check` PASS. Capturas con API simulada a 320, 390, 640,
641, 768, 769 y 1440 px. Sin suites generales ni SRI. Sin staging/commit/push.

Revisión visual final (aprobación técnica recibida): en filas inactivas la opacidad compartida
dejaba Ver/Editar/«⋯» en 1.9:1; corrección acotada a Clientes (opacidad 1 y nombre con
`--color-text-secondary`) los deja en 4.34:1, igual que las filas activas, conservando la señal
de inactivo. Regla global y Proveedores sin cambios. Revalidado a 320/390/768/1440 px sin scroll,
recortes ni pérdida de foco. `PurchaseFormFeedback` mantiene su fallo preexistente (no tocado).

## FUNC-ITEM-IMAGE-REACTIVATION-01 — ETAPA 2 FRONTEND PUBLICADA: commit bfc69e5d6, CI #1105 SUCCESS (intento 2); pendiente gate del propietario (2026-11-06)

> **Marca 2026-11-26 — ACEPTADO:** [aceptación del propietario](#owner-acceptance-01--aceptaciones-funcionales-del-propietario--aceptado-2026-11-26). Supera los pendientes de gate descritos abajo.

> Conciliación 2026-11-26: consolidación Git/CI completada en `bfc69e5d6`,
> [CI #1105](https://github.com/szhinin89/erp-saas/actions/runs/42218006484): intento 1 `failure` en `Backend (infrastructure-06)`, causa no determinada;
> intento 2 `success`. Sigue pendiente el gate del propietario; el flujo completo no está CLOSED.

Filtro, estado y activación de imágenes conectados al endpoint existente; contrato en
[Ítems](docs/architecture/items.md#imágenes-estado-y-recuperación-de-registros).
Se extrae únicamente ImagesSection del archivo de colecciones que había alcanzado su techo
PR-7; reutiliza los componentes globales sin cambiar las otras secciones. Sin cambios en
backend, migraciones, permisos ni almacenamiento. No garantiza la existencia física del archivo.
Validación agente: Vitest focal 83/83 en 9 archivos (sección y hook de imágenes, service,
traducciones, regresión de desactivación/empaques, formulario real y página de Ítems);
TypeScript `tsc -b`, ESLint focal, build, `architecture:check` (147 pruebas de guardrails,
0 nuevas violaciones), guardrail PowerShell oficial `-SkipFrontendChunk`, documentación y
`git diff --check` PASS. Build conserva avisos de chunk grande e import estático/dinámico;
el reporte arquitectónico global conserva score 19/100 (critical), con gate PASS.
Sin suites funcionales generales ni SRI; sin nuevas pruebas backend/PostgreSQL en esta etapa.
Flujo completo NO CLOSED: pendiente de gate del propietario, revisión y consolidación Git/CI
del frontend. Sin staging/commit/push.

## FUNC-ITEM-IMAGE-REACTIVATION-01 — ETAPA 1 BACKEND APROBADA TÉCNICAMENTE; PUBLICADA: commits afb0dba12 + a2889eb80, CI #1104 SUCCESS (2026-11-06)

> Conciliación 2026-11-26: consolidación Git/CI completada. `afb0dba12` tuvo
> [CI #1103 FAILURE](https://github.com/szhinin89/erp-saas/actions/runs/42212270113); `a2889eb80` asignó las pruebas a su shard y obtuvo
> [CI #1104 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/42214695221). Se conservan ambos resultados. El flujo completo depende de la Etapa 2.

Endpoint y coordinación transaccional de reactivación/desactivación/reemplazo implementados.
Contrato único en [Ítems](docs/architecture/items.md#imágenes-estado-y-recuperación-de-registros).
Sin migraciones, índice nuevo, cambios históricos ni frontend. Validación agente: dominio 2/2,
Application 5/5, contrato API/ruta/permisos 4/4, arquitectura .NET 145/145. PostgreSQL 16 real
en Testcontainers, esquema creado con EnsureCreated (sin ejecutar migraciones), datos ficticios:
11/11 PASS — activación simultánea, carreras con desactivación/reemplazo, dos reemplazos de
colección vacía, espera del lock observada en pg_stat_activity para los tres handlers,
independencia entre productos, rollback tras guardado y fallo de mapeo, no-op con xmin y
auditoría intactos, principal vigente, pertenencia y scope tenant/company. Compilación API sin
errores. `architecture:check` PASS (147 pruebas de guardrails, 0 nuevas violaciones), guardrail
oficial PowerShell `-SkipFrontendChunk`, documentación y `git diff --check` PASS. El reporte
global conserva score 19/100 (critical); el gate de nuevas violaciones pasa. Sin staging/commit/push.
Gate PostgreSQL real del propietario: 11/11 PASS, cero omitidas, exit code 0; aprobación
técnica recibida el 2026-11-06. No se repitieron las pruebas para preparar la consolidación.
No CLOSED: pendiente de staging selectivo y commit del propietario y consolidación Git/CI.

## FUNC-DEACTIVATION-CONFIRM-01 — CORRECCIÓN TÉCNICA APROBADA; PUBLICADA: commit de835b03e, CI #1102 SUCCESS (2026-11-06)

> Conciliación 2026-11-26: consolidación Git/CI completada en `de835b03e`,
> [CI #1102 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/42170231927). Esto supera el pendiente Git/CI descrito abajo.

Corrige AA-D5 de [UIUX-GLOBAL-ACTIONS-AUDIT-01](docs/agent/UIUX-GLOBAL-ACTIONS-AUDIT-01.md#10-seguimiento-func-deactivation-confirm-01-aa-d5-2026-11-06):
Desactivar en Marcas/Grupos/Definiciones de atributo (`useCatalogCrud`), Tipos de ítem, Cajas y
Variantes/Imágenes de ítem ahora pide `message.confirm` con el registro y la consecuencia;
cancelar no llama al backend, un doble clic produce una sola petición y los botones de estado se
deshabilitan mientras está pendiente. Permisos, endpoints, validaciones y mensajes previos se
conservan. Sin cambios en backend, APIs, permisos, `ZHRowActions` ni estilos. Textos nuevos
internacionalizados (es/en, claves `*.deactivate.confirm.*`). Por decisión del propietario,
**Activar permanece sin confirmación** en estas rutas; Sucursales, Categorías y otros módulos no
se tocan.

Seguimiento independiente: **FUNC-ITEM-IMAGE-REACTIVATION-01**, backend aprobado técnicamente;
frontend de recuperación implementado en Etapa 2, con validación y consolidación pendientes.
La confirmación actual explica que se puede recuperar como secundaria desde Inactivas.

Validación agente: Vitest focal (5 archivos nuevos + catálogos, detalle de ítem, Tipos de ítem,
Cajas, páginas/formulario de Ítems y `ItemEditorModal.update`; 16 archivos) 124/124; `tsc -b`;
ESLint focal; `architecture:check` (0 violaciones nuevas, `i18n-keys` PASS), guardrail oficial
`-SkipFrontendChunk` y `git diff --check` PASS. Datos ficticios.

## FUNC-PARTNER-ROLE-01 — CORRECCIÓN TÉCNICA APROBADA; PUBLICADA: commit caf631239, CI #1101 SUCCESS (2026-11-05)

> Conciliación 2026-11-26: consolidación Git/CI completada en `caf631239`,
> [CI #1101 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/42167493539). Esto supera el pendiente Git/CI descrito abajo.

Corrige AA-D1 de [UIUX-GLOBAL-ACTIONS-AUDIT-01](docs/agent/UIUX-GLOBAL-ACTIONS-AUDIT-01.md):
«+ Proveedor» (Clientes, `MasterDataPartnerListTab`) y «Asignar como cliente» (Proveedores,
`MasterDataSupplierListActions`) se ofrecían solo según `masterdata.businesspartners.update`,
sin leer `canAssignAsSupplier`/`canAssignAsCustomer` que `BusinessPartnerSummaryDto` ya deriva
(activo y sin el rol activo, espejo de `AssignBusinessPartnerRoleHandler`). Ahora ambas acciones
exigen además el flag del backend y se ocultan si no aplica; el POST sigue siendo la protección
definitiva. Sin cambios en backend, APIs, permisos, reglas comerciales, etiquetas ni apariencia;
«++ Proveedor» (AA-D2), `ZHRowActions` y AA-D3..AA-D9 siguen pendientes.

Validación agente: Vitest focal (lista de socios, acciones de proveedor, páginas de Clientes y
Proveedores, clasificación, configuración SRI) 70/70 — socio activo sin el rol contrario, con el
rol, inactivo, con/sin permiso, error del backend sin falso refresco y demás acciones intactas;
`tsc -b`; ESLint focal; `architecture:check` (0 violaciones nuevas), guardrail oficial
`-SkipFrontendChunk` y `git diff --check` PASS. Sin operaciones sobre datos reales.

## UIUX-GLOBAL-KPI-DEFAULT-01 — APROBADO VISUAL Y TÉCNICAMENTE; PUBLICADO: commit bdf8a7694, CI #1100 SUCCESS (2026-11-05)

> Conciliación 2026-11-26: consolidación Git/CI completada en `bdf8a7694`,
> [CI #1100 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/42162187329). Esto supera el pendiente Git/CI descrito abajo. La decisión sobre el manifiesto temporal citado abajo no se concilia aquí.

Aprobación visual del propietario registrada el 2026-11-05: Proveedores a 960 px con tres KPI en
una fila; Clientes a 390 px con KPI horizontales compactos; Stock a 540 px con KPI compactos de
82 px; Dashboard conserva la variante vertical explícita; grilla global adaptativa aprobada.
Pendiente de staging selectivo, commit y CI.

Bloque 3 de [UIUX-GLOBAL-ARCHITECTURE-02](docs/agent/UIUX-GLOBAL-ARCHITECTURE-02.md): el KPI
horizontal compacto pasa a ser el default de `ReportKpiCard` y el grid `.pg-kpis` adapta columnas
a la cantidad (1 → ancho completo; 2 y 3 → columnas iguales sin columna vacía, apilan a 480/640 px;
4 y 5+ sin cambio); contrato en
[Frontend](docs/architecture/frontend.md#kpi-compactos-predeterminados-uiux-global-kpi-default-01).
Excepción vertical explícita: `DashboardPage` (badge, `trend` y `sub` condicionales). Se retiran
los overrides locales de `StockReportPage.css`, `.prd-kpi-grid` (sin otros consumidores),
`.prd-resumen`/`.md-supplier-summary` y el `min-height: 0` redundante del Monitor SRI. El Resumen de
Clientes y Proveedores usa `.pg-kpis` y el KPI compacto; Clientes conserva actividad y acciones
rápidas (su retirada queda fuera). Sin cambios en encabezados, pestañas, lógica, permisos, APIs ni
backend.

Validación agente: Vitest focal (ReportKpiCard, Resumen Clientes/Proveedores, Stock visual,
Dashboard, Plan de cuentas, Monitor SRI, Ítems) 84/84; `tsc -b`; ESLint focal; `architecture:check`,
guardrail oficial `-SkipFrontendChunk` (techo PR-7 de `ReportPageTemplate.tsx` respetado), Stack
Audit y `git diff --check` PASS. Visual en AppLayout real con API simulada (sin backend ni
credenciales), 13 pantallas a 390/540/768/960/1440 px antes/después
(`tmp/uiux-global-kpi-default-01/capturas.html`, evidencia local temporal): sin columnas vacías
(antes 236–356 px libres con 3 KPI), altura de KPI simples 112–122 → 82 px, sin overflow ni
recortes; Dashboard, Plan de cuentas (6), Bodegas (4) y la sección secundaria del Monitor SRI con
geometría idéntica. Proveedores pasa de 3/2/1 columnas (cortes 1024/580 px) a 3/1 (corte
640 px). Stock conserva su distribución (una columna hasta 640 px, ya la aplicaba su override
local); solo cambia la altura de los KPI. Corrige la afirmación previa de un paso de 2+1 a 1.

Manifiesto `tmp/uiux-global-standard-01-preservation.json` (no eliminado): SHA-256 de 17 archivos
del conjunto UIUX-SUPPLIERS/FINAL-REVIEW (incluidos los dos reportes generados excluidos del
commit), tomado como línea base de preservación durante la auditoría UIUX-GLOBAL-STANDARD-01 para
demostrar que no se alteraban. Hoy 9 coinciden y 8 difieren por commits posteriores
(`d7b07f6c8` en adelante); ya no protege trabajo sin commit. Eliminación pendiente de decisión
del propietario.

## UIUX-GLOBAL-TABS-DEFAULT-01 — APROBADO VISUAL Y TÉCNICAMENTE; PUBLICADO: commit a07ea2090, CI #1099 SUCCESS (intento 2) (2026-11-05)

> Conciliación 2026-11-26: consolidación Git/CI completada en `a07ea2090`,
> [CI #1099 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/42156824013). Esto supera el pendiente Git/CI descrito abajo. El intento 1 fue `failure` en `Backend (infrastructure-08)`, causa no determinada.

Aprobación visual final del propietario registrada el 2026-11-05 (pestañas del detalle de
Sucursal Principal a 393 px). Pendiente de staging selectivo, commit y CI.

Bloque 2 de [UIUX-GLOBAL-ARCHITECTURE-02](docs/agent/UIUX-GLOBAL-ARCHITECTURE-02.md): el patrón
responsive de tres pestañas pasa a ser el default de `ZHTabBar` (`variant?: "auto" | "standard"`,
default `auto`); contrato en
[Frontend](docs/architecture/frontend.md#pestañas-responsive-automáticas-uiux-global-tabs-default-01).
Se retira `"responsive-three"`/`"default"` y las props explícitas de Proveedores y Clientes. Ítems
añade `mobileLabel` «Nuevo» (`items.tabs.nuevoShort`, es/en); `BranchDetailPage` migra sus botones
locales `prd-tabs` a `ZHTabBar` («Secciones de la sucursal»). Solicitudes de efectivo (1–3 según
permisos) y Listas de precios (3 ↔ 6 al editar) adoptan el automático sin exclusión: el cambio de
cantidad conserva nodo, foco y selección, y a 320 px la barra de tres dejaba pestañas fuera de
vista. Exclusión `standard` disponible y probada; consumidores: ninguno. Sin cambios en tokens,
breakpoints, KPI, tablas, encabezados, permisos, rutas, APIs ni backend.

Validación agente: Vitest focal (ZHTabBar, Sucursal, Ítems, Solicitudes de efectivo, Clientes,
Proveedores ×2, Listas de precios) 76/76; `tsc -b`; ESLint focal sin errores (aviso `max-lines`
preexistente de Proveedores); `architecture:check`, guardrail oficial `-SkipFrontendChunk`,
Stack Audit (`verify-stack-allowlist.ps1` sobre el árbol de trabajo) y `git diff --check` PASS. Visual en AppLayout real con API simulada (sin backend ni
credenciales) a 320/390/480/481/768/1440 px, antes/después
(`tmp/uiux-global-tabs-default-01/capturas.html`, ya no conservada; se conservan las capturas
PNG en `shots/`): Proveedores y Clientes con geometría idéntica
y píxeles iguales salvo antialiasing; las barras de tres pestañas quedan en una fila, sin overflow,
48 px hasta 480 px. Sin suites generales, staging, commit ni push.

Decisiones del propietario (2026-11-05): `auto` se mantiene como default; `standard` se conserva
como exclusión explícita sin consumidores; Listas de precios sigue en automático. Ajuste final
autorizado: en Detalle de sucursal a 320 px «Establecimientos» y «Configuraciones» se partían a
mitad de palabra; ahora usan `mobileLabel` «Establ.» y «Config.»
(`branches.detail.tabs.establishmentsShort` / `configurationsShort`; inglés «Estab.»/«Config.»),
con nombres accesibles y etiquetas de escritorio completos. Sin cambios en otras pantallas ni
en estilos globales. Vitest focal (ZHTabBar, Sucursal) 21/21, `tsc -b`, ESLint focal,
`architecture:check`, guardrail oficial, Stack Audit y `git diff --check` PASS. Capturas
finales (`tmp/uiux-global-tabs-default-01/capturas-final.html`, ya no conservada): 320, 360, 390 y 480 px con
las tres pestañas completas en una línea, sin recorte ni overflow, 48 px; 481, 768 y 1440 px
con etiquetas completas, píxeles idénticos a la entrega previa. El desborde de Listas de
precios con seis pestañas se registra aparte (UIUX-PRICELISTS-TABS-OVERFLOW).

## UIUX-PRICELISTS-TABS-OVERFLOW — REGISTRADO, SIN CORREGIR (2026-11-05)

> **Marca 2026-11-26 — RESUELTO (técnico):** corregido técnicamente en `102047c0c` (desplazamiento de `ZHTabBar` hasta 768 px,
> ZH-DS-TABBAR-RESPONSIVE-01); **sin validación visual** de esta pantalla.

Hallazgo preexistente detectado en la validación de UIUX-GLOBAL-TABS-DEFAULT-01, fuera de su
alcance: en Listas de precios (`/products/pricing`, `PriceListsPage`) al editar una lista la
barra tiene seis pestañas (Resumen, Listado, Editar Lista, Productos de la lista, Excepciones,
Clientes de la lista) y desborda su contenedor de 320 a 768 px: las últimas quedan fuera de
vista sin scroll visible (la página no desborda). Idéntico antes y después del cambio
(evidencia `tmp/uiux-global-tabs-default-01/shots/{before,after}/pricelists-edit-*.png`); a
1440 px cabe. Con tres pestañas (sin editar) el patrón automático lo resuelve. No afecta datos,
permisos ni navegación por teclado. Pendiente de decisión y alcance propios del propietario.

## UIUX-PERMISSIONS-HEADER-390 — REGISTRADO, SIN CORREGIR (2026-11-05)

> **Marca 2026-11-26 — RESUELTO (técnico):** corregido técnicamente en `baebc48bb` (barra en columna hasta 640 px); **sin validación visual** de esta pantalla.

Hallazgo preexistente detectado en la validación de UIUX-GLOBAL-HEADER-DEFAULT-01, fuera de su
alcance: en Asignación de permisos (`/admin/permissions`, `PermissionsAssignmentPage`) a 390 px la
toolbar de la acción del encabezado (selector «Perfil» y búsqueda, `.access-pa-header-toolbar`)
no baja de línea y comprime la columna del título, que queda recortado («Asignació…»). Se
reproduce igual con el diseño `stacked` original (evidencia local temporal en
`tmp/uiux-global-header-default-01/app/shots/stacked-check/`). No afecta datos ni permisos.
Pendiente de decisión y alcance propios del propietario; no autorizado ni corregido.

## UIUX-GLOBAL-HEADER-DEFAULT-01 — CERRADO: commit e1b34d4d6, CI #1098 SUCCESS (2026-11-05)

Cierre: aprobación visual del propietario y CI #1098 SUCCESS sobre `e1b34d4d6` (HEAD publicado en `origin/main`; resultado informado por el propietario).

Aprobación visual final del propietario registrada el 2026-11-05: compacto predeterminado,
kicker no renderizado, acciones y responsive conservados. Bloque 1 de [UIUX-GLOBAL-ARCHITECTURE-02](docs/agent/UIUX-GLOBAL-ARCHITECTURE-02.md): el
encabezado compacto pasa a ser el default de `ZHScreenHeading` para los 102 sitios
`PageShell`/`ErpPageTemplate` (84 archivos) y `NoAccessPage`; contrato en
[Frontend](docs/architecture/frontend.md#encabezado-compacto-predeterminado-uiux-global-header-default-01).
Variantes `compact` | `stacked`; `"default"` se retira porque ningún consumidor productivo lo
usaba (solo una prueba). Cambian el modificador `.zh-screen-heading--compact` (sin flex en el
`<header>`; separación de 4 px cuando la descripción envuelve desde 769 px), el kicker (no
renderizado; ver corrección final) y la retirada de las props redundantes de Proveedores y Clientes. Excepciones `stacked`: ninguna.
Sin cambios en textos, tokens, breakpoints, KPI, tablas, pestañas, permisos, rutas, APIs ni backend.

Validación agente: Vitest focal (PageShell, AppLayout, Clientes, Proveedores) 37/37; `tsc -b`;
ESLint focal sin errores (aviso `max-lines` preexistente de Proveedores); `architecture:check`,
guardrail oficial `-SkipFrontendChunk`, Stack Audit y `git diff --check` PASS. Visual:
480 capturas antes/después de 30 pantallas (perfiles P1–P9) a 320/360/390/480/768/769/1024/1440 px
(`tmp/uiux-global-header-default-01/capturas.html`, ya no conservada; harness con componentes oficiales, props
copiados de cada pantalla y datos sintéticos, sin AppLayout ni sesión). Proveedores y Clientes:
geometría del encabezado idéntica en los 8 anchos (Δ ≤ 0,1 px, igual al ruido entre corridas) y
píxeles iguales a las capturas aprobadas salvo antialiasing. Sin incidencias nuevas; desborde
horizontal preexistente e idéntico antes/después en `PurchaseCreditNoteListPage` (320 px),
`ExpenseDocumentFormPage` (320–390 px) y `SupplierPaymentDetailPage` (320 px), medido sin el
padding del shell. Sin suites generales/SRI, staging, commit ni push.

Corrección final del propietario: `ZHScreenHeading` no renderiza el kicker (ni elemento ni
texto en el DOM) y se elimina la regla `.zh-screen-heading-kicker` de `zh-ui.css`; la prop
`kicker` se conserva temporalmente en la interfaz pública, sin efecto, para no modificar
consumidores. Sin dependencias funcionales del elemento (solo el componente, su CSS y pruebas).
Revisados los 69 kickers: todos son contexto de módulo o listado padre, sin información
exclusiva; sin excepciones. Validación en AppLayout real
(frontend real con API simulada, sesión Admin sintética, sin backend ni credenciales) de Clientes,
Proveedores, Asignación de permisos y Monitor de Documentos Electrónicos a 390 y 1440 px
(`tmp/uiux-global-header-default-01/app/capturas-app.html`, ya no conservada; quedan el script y
las capturas PNG en `app/`): solo desaparece el kicker; título,
subtítulo, barra azul y acciones conservan su posición relativa (Δ ≤ 0,1 px) y suben 28 px;
Clientes y Proveedores sin cambio (Δ 0,0 px); sin overflow. Hallazgo preexistente fuera de alcance:
en Asignación de permisos a 390 px la toolbar de la acción no baja de línea y recorta el título,
igual con el diseño `stacked` original. Paso de «oculto» a «no renderizado» verificado en las
mismas cuatro pantallas y anchos: geometría Δ 0,0 px y píxeles idénticos (diff 0) frente a la
presentación aprobada. Vitest focal (PageShell, AppLayout, Clientes, Proveedores, Saldos a favor,
Flujos documentales) 56/56, `tsc -b`, ESLint focal, `architecture:check`, guardrail oficial,
Stack Audit y `git diff --check` PASS.

## UIUX-GLOBAL-ARCHITECTURE-02 — PLAN APROBADO; BLOQUES 1–3 PUBLICADOS (CI #1098–#1100); BLOQUES 4–5 PENDIENTES (2026-11-05)

> **Marca 2026-11-26 — FUTURO:** los bloques 4–5 pasan al [ROADMAP](docs/ROADMAP.md#ampliaciones-trasladadas-desde-la-cola-v1);
> sin autorización de implementación.

> Conciliación 2026-11-26: bloque 2 publicado en `a07ea2090` (CI #1099 SUCCESS, intento 2) y bloque 3 en
> `bdf8a7694` (CI #1100 SUCCESS). Esto supera sus pendientes Git/CI descritos abajo. Bloques 4–5 sin cambios.

Planificación para aplicar por defecto las mejoras aprobadas del DS (encabezado compacto,
tres pestañas responsive, KPI simples horizontales, identidad y acciones de Clientes), con
decisiones del propietario y matriz por consumidor en
[UIUX-GLOBAL-ARCHITECTURE-02](docs/agent/UIUX-GLOBAL-ARCHITECTURE-02.md). Encabezado verificado:
102 sitios en 84 archivos, más 23 archivos solo vía `NoAccessPage`. Bloque 1 cerrado en
UIUX-GLOBAL-HEADER-DEFAULT-01 (commit `e1b34d4d6`, CI #1098 SUCCESS); bloque 2 en
UIUX-GLOBAL-TABS-DEFAULT-01 (aprobado visual y técnicamente, pendiente de consolidación Git/CI);
bloque 3 en UIUX-GLOBAL-KPI-DEFAULT-01 (aprobado visual y técnicamente, pendiente de consolidación
Git/CI); bloques 4–5
pendientes. UIUX-CUSTOMERS-02 y los pendientes
de Clasificación y CI se conservan en sus propias entradas.

## UIUX-CUSTOMERS-02 — CERRADO: commit e1b34d4d6, CI #1098 SUCCESS (2026-11-05)

Cierre: aprobación visual del propietario y CI #1098 SUCCESS sobre `e1b34d4d6` (HEAD publicado en `origin/main`; resultado informado por el propietario).

Aprobación visual del propietario registrada el 2026-11-05. Su `headingVariant="compact"`
explícito se retiró en UIUX-GLOBAL-HEADER-DEFAULT-01 (el compacto es ahora el default);
encabezado verificado idéntico. Su `variant="responsive-three"` se retiró en
UIUX-GLOBAL-TABS-DEFAULT-01 (patrón automático con tres pestañas); píxeles idénticos. Registro original:


Clientes adopta `headingVariant="compact"` sin kicker y `ZHTabBar variant="responsive-three"`
con `masterdata.customers.tabs.nuevoShort`; contrato en
[Frontend](docs/architecture/frontend.md#encabezado-y-pestañas-de-clientes). Sin cambios
en componentes/CSS globales, Proveedores, Listado, Resumen, formulario, permisos ni backend.
Pruebas focales Clientes/Proveedores/ZHTabBar 57/57 PASS; `tsc -b`, lint focal,
`architecture:check` y guardrail oficial PASS. Capturas antes/después/Proveedores en
evidencia local temporal (`tmp/uiux-customers-02/capturas.html`, ya no conservada): 320, 360, 390, 480,
768 y 1440 px, tres pestañas visibles, sin overflow, 48 px hasta 480 px; harness con
componentes reales y datos sintéticos, sin sesión autenticada ni backend.

## CI-1096-FIX — CERRADO: commit 7bd7664e2, cubierto por CI #1098 SUCCESS (2026-11-05)

CI #1096 (commit `dd10a0f9b`) falló en Stack Audit: `tools/architecture/check-staged-guardrails.ps1`
no figuraba en `scriptsAllowed`. Registrado en `scripts/stack-allowlist.json` (orden alfabético),
el mapa de [DEVELOPMENT](docs/DEVELOPMENT.md#scripts-powershell-canónicos) y `CONTEXT.md`, sin
excepciones genéricas. El control de staging ahora ejecuta también Stack Audit
(`verify-stack-allowlist.ps1 -RepoRoot <snapshot>`) además de Architecture guardrails; el
snapshot solo contiene archivos versionados, como el checkout de CI. No cubre el chunk Vite ni
otros jobs. Sin cambios en Clientes, límites ni reglas.

Validación agente: ambos controles oficiales PASS sobre el árbol; sobre el índice de `dd10a0f9b`
el control reproduce CI #1096 (Stack Audit FAIL, Architecture PASS) sin alterar índice ni árbol.
En clon temporal: corrección preparada PASS; `.ps1` no autorizado preparado FAIL, también si se
borra del árbol (pwsh 7 y Windows PowerShell 5.1). Cierre: gate del propietario con commit
`7bd7664e2`; CI #1098 SUCCESS sobre `e1b34d4d6`, que lo incluye (informado por el propietario).

## CI-1095-FIX + PRECOMMIT-GUARD — CERRADO: commit dd10a0f9b, cubierto por CI #1098 SUCCESS (2026-11-05)

CI #1095 falló en PR-7: `MasterDataCustomersPage.tsx` del commit `9d4308935` tiene 511 líneas
no vacías (536 físicas; el guardrail cuenta con `Measure-Object -Line`). Reproducido en local
con el mismo comando de CI (exit 1, única violación). Corrección: extracción literal del modal
de Clasificación (con `PersistedValueOption`) a
`modules/masterData/components/MasterDataCustomerConfigModal.tsx`; solo cambia el nombre
exportado y su uso (diff verificado). Página en 288 líneas contadas por PR-7, sin excepción
ni cambio del límite; diseño, permisos y los siete campos intactos.

Causa de la discrepancia: los gates locales anteriores ejecutaron `npm run architecture:check`,
que no corre `check-architecture-guardrails.ps1` sobre el repositorio (solo prueba el script con
fixtures); CI lo ejecuta en un paso aparte. El contenido commiteado era idéntico al probado.
Prevención: `tools/architecture/check-staged-guardrails.ps1` ejecuta el guardrail oficial sobre
el índice materializado en un temporal; documentado en
[enforcement](docs/architecture/enforcement.md#tests-pre-merge). Sin hook instalado.

Validación agente: Vitest focal 38/38, `tsc -b`, ESLint focal, guardrail oficial completo
`-SkipFrontendChunk` PASS, architecture:check y check documental PASS, git diff --check PASS.
Caso controlado en un clon temporal (pwsh 7 y Windows PowerShell 5.1): HEAD de CI #1095 falla,
la corrección preparada pasa, un `.tsx` preparado de 501 líneas falla aunque se borre del árbol,
retirarlo vuelve a pasar y un guardrail ausente del índice falla cerrado (exit 2). Cierre: gate
del propietario con commit `dd10a0f9b`; su Stack Audit (CI #1096) se corrigió en CI-1096-FIX y
CI #1098 SUCCESS sobre `e1b34d4d6` los incluye (informado por el propietario). Sigue abierta,
fuera del cierre, la decisión sobre instalar un hook.

## BUG-CUSTOMERS-CLASSIFICATION-01 — CERRADO: commit 9d4308935, cubierto por CI #1098 SUCCESS (2026-11-05)

BUG REAL (integridad de datos): Listado de Clientes → «Clasificación» abría con los siete
campos vacíos porque `openCustomerConfig` descartaba `customerConfig` leído de GET roles, y
PATCH `customer-config` reemplaza la configuración completa; «Guardar» dejaba en null
categoría, segmento, zona, rating, fidelización, formato y clasificación. Corrección solo
frontend: precarga desde la configuración persistida, error visible y sin ventana si falla la
lectura o no hay rol cliente activo, guardado bloqueado con catálogos cargando o en error y
valor persistido fuera del catálogo activo conservado como opción. Sin cambios de backend,
contrato API, semántica de reemplazo, permisos ni diseño.

Pruebas agente: Vitest 38/38 (11 nuevas; 10 fallaban antes del fix); backend Application
42/42 (3 nuevas que fijan el contrato de reemplazo) y Architecture.Tests 145/145;
`tsc -b`, ESLint focal, architecture:check (0 violaciones nuevas) y git diff --check PASS.
Navegador real (Chromium, página real, servicios HTTP reales, backend simulado en memoria con
datos sintéticos, sin base de datos): 23/23 PASS en carga, guardar sin cambios, cambio de un
campo, limpieza deliberada, errores de lectura/guardado, valores fuera del catálogo y diseño
idéntico a HEAD (1440/390 px). No acredita persistencia PostgreSQL ni sesión backend real.

Pendientes: el validador backend solo exime sin cambios a CustomerClassification; los otros
cinco campos de catálogo con valor desactivado responden 422 al reguardar (sin pérdida; el
usuario debe elegir un valor activo); decisión del propietario. La etiqueta «(fuera del
catálogo activo)» se recorta en el ancho del select. Sin control de concurrencia (último
guardado gana). Cierre: gate del propietario con commit `9d4308935` (el exceso de líneas de
CI #1095 se corrigió en CI-1095-FIX); CI #1098 SUCCESS sobre `e1b34d4d6`, que lo incluye
(informado por el propietario). Los pendientes anteriores quedan fuera del cierre, sin autorizar.

## UIUX-FINAL-REVIEW-01 — CERRADO: commits d7b07f6c8 + 13b8707a2, CI #1094 SUCCESS (2026-11-05)

Revisión final del diff acumulado UIUX-SUPPLIERS-01/02/03, UIUX-GLOBAL-HEADER-01 y
UIUX-GLOBAL-TABS-01, sin cambios de implementación ni nuevas modificaciones visuales.
Inventario selectivo: 23 archivos (14 implementación, 6 pruebas, 3 documentación).
Excluir del commit UI/UX `docs/ci/PLATFORM_GUARD_REPORT.md`,
`docs/future-platform/API_USAGE_GRAPH.json` y todo `tmp/`; diferencias revisadas,
sin restauraciones ni eliminaciones. No se detectan otros cambios productivos ajenos.
El inventario se integró en el commit `d7b07f6c8` (23 archivos; `git show --stat d7b07f6c8`)
y la división de pruebas exigida por el guardrail en `13b8707a2`. El README, la lista de
archivos y las capturas locales de `tmp/uiux-final-review-01/` y de las carpetas `tmp/uiux-*`
citadas abajo ya no existen en el árbol de trabajo (verificado 2026-11-05) y no se conservó
copia; la evidencia persistente son esos commits, las pruebas versionadas, los contratos en
[Frontend](docs/architecture/frontend.md) y CI #1094 SUCCESS (dato del propietario).

Evidencia anterior vigente: menú/permisos y confirmaciones 85/85; resumen de consulta
42/42; encabezado/integración 51/51; tabs/navegación 32/32. Son ejecuciones superpuestas,
no se suman como pruebas únicas. Verificados hashes de los archivos originales de
Proveedores y de las 20 comparaciones de encabezado y 42 de pestañas. TypeScript/build,
lint y arquitectura de la última implementación siguen vigentes (147/147 guardrails,
cero violaciones nuevas); no se repiten pruebas válidas. Gate documental y diff check
verificados en esta revisión; evidencia local, con datos sintéticos, no sesión backend real.

Cierre: gate y aprobación visual del propietario completados; commit autorizado y CI #1094
SUCCESS sobre `13b8707a2`. Quedan fuera del cierre, como pendientes, los recortes internos
del formulario a 320 px, flechas/roving tabindex y asociación tab-panel, y las mejoras de
otros módulos no implementadas.


## UIUX-GLOBAL-TABS-01 — CERRADO con UIUX-FINAL-REVIEW-01 (CI #1094 SUCCESS) (2026-11-05)

Variante opcional responsive-three en ZHTabBar; solo Proveedores la solicita.
Contrato vigente en [Frontend](docs/architecture/frontend.md#pestañas-responsive-automáticas-uiux-global-tabs-default-01):
UIUX-GLOBAL-TABS-DEFAULT-01 convierte la variante en el default de `ZHTabBar` con tres pestañas.
Defaults y cantidades distintas de tres conservan su render anterior. Reglas móviles
trasladadas al DS, sin duplicación local, cambios de tokens o breakpoints globales.
UIUX-SUPPLIERS-01/02/03 y UIUX-GLOBAL-HEADER-01 preservados; formularios, permisos,
traducciones, Listado y Resumen mantienen su comportamiento.

Evidencia local temporal (`tmp/uiux-global-tabs-01/capturas.html`, ya no conservada): 320, 360, 390, 480, 768 y 1440 px,
tres estados activos de Proveedores y comparación de Clientes/Condiciones de pago reales,
además de fixtures ConfigTabsLayout y ZHTabBar de cuatro destinos. 42/42 recortes de
pestañas idénticos en píxeles y geometría antes/después, encabezados preservados y
markup predeterminado sin cambios. Fixtures sintéticos, componentes reales y fuentes
oficiales; no valida una sesión autenticada con backend. La limitación interna del
formulario a 320 px es preexistente y no se modifica.

Pruebas focales 32/32 PASS; teclado real Enter/Espacio en las tres pestañas a seis
anchos, Tab/Shift+Tab y etiquetas largas sin recorte en móvil PASS. TypeScript/build,
lint focal (0 errores, 1 warning previo por tamaño) y arquitectura PASS: 147/147
guardrails, cero violaciones nuevas. Pruebas anteriores ajenas al cambio conservan
su evidencia; no se repiten suites de encabezado, Listado ni Resumen sin cambios.
El README local con detalle y comandos de gate (`tmp/uiux-global-tabs-01/`) ya no se conserva;
limitaciones de accesibilidad vigentes en el contrato de Frontend y en UIUX-FINAL-REVIEW-01.
Cerrado con UIUX-FINAL-REVIEW-01: commit `d7b07f6c8`, CI #1094 SUCCESS.


## UIUX-GLOBAL-HEADER-01 — CERRADO con UIUX-FINAL-REVIEW-01 (CI #1094 SUCCESS) (2026-11-05)

Variante opcional de encabezado implementada en los componentes oficiales; contrato en
[Frontend](docs/architecture/frontend.md#encabezado-compacto-predeterminado-uiux-global-header-default-01).
Solo Proveedores activa compact; las reglas locales del encabezado se trasladaron al DS,
sin duplicación ni cambios de defaults, tokens o breakpoints globales. El resto de
UIUX-SUPPLIERS-01/02/03 se conserva, incluida su evidencia y pruebas previas.

Capturas antes/después en evidencia local temporal (`tmp/uiux-global-header-01/capturas.html`, ya no conservada): tres pestañas de
Proveedores y consumidores predeterminados Clientes/Condiciones de pago a 1440, 768,
390 y 320 px. Los 20 encabezados coinciden exactamente en píxeles, geometría y estilos;
los dos consumidores predeterminados conservan también su markup. Fixtures sintéticos,
componentes reales, LayoutFrame y fuentes oficiales; no es una sesión backend real.
Sin overflow de página en los casos capturados; se conservan limitaciones internas
preexistentes del formulario estrecho, fuera de alcance.

Pruebas focales 51/51 PASS; TypeScript (`tsc --noEmit` y `tsc -b`), build, lint y
arquitectura PASS (147/147 guardrails y cero violaciones nuevas). El README local con
evidencia, inventario y comandos de gate (`tmp/uiux-global-header-01/`) ya no se conserva.
El build actualiza automáticamente los timestamps de los dos reportes Platform ya
modificados antes de esta tarea. Sin suites generales/SRI.
Cerrado con UIUX-FINAL-REVIEW-01: commit `d7b07f6c8`, CI #1094 SUCCESS.


## UIUX-GLOBAL-STANDARD-01 — AUDIT READY FOR OWNER REVIEW (2026-11-05)

Auditoría documental y propuesta por bloques, sin implementación global.
[Matriz de impacto y consumidores](docs/agent/UIUX-GLOBAL-STANDARD-01.md).
UIUX-SUPPLIERS-01/02/03 conservados; su revisión visual y gates mantienen el estado
registrado abajo. Variantes y adopción pendientes de aprobación del propietario.
Sin cambios de código, componentes, estilos, pantallas, negocio, permisos, APIs ni menú.
Validación documental 1/1 PASS y git diff --check PASS; preservación SHA256 de los archivos previos verificada (salvo esta actualización de estado).
Sin suites generales/SRI, staging, commit ni push; no CLOSED.


## UIUX-SUPPLIERS-03 — CERRADO con UIUX-FINAL-REVIEW-01 (CI #1094 SUCCESS) (2026-11-05)

Ajuste local de pestañas autorizado para Proveedores; contrato en
[Frontend](docs/architecture/frontend.md#resumen-de-proveedores). Conserva los cambios
pendientes de UIUX-SUPPLIERS-01/02, encabezado, navegación y formularios.
Capturas antes/después en evidencia local temporal (`tmp/uiux-suppliers-03/capturas.html`, ya no conservada): 320, 360, 390,
480, 768 y 1440 px, componente real con datos sintéticos y fuentes oficiales.
Navegación de las tres pestañas, selección y ausencia de overflow de página/pestañas
verificadas en los seis anchos. El formulario conserva recortes internos preexistentes
a 320 px, fuera del alcance autorizado. Pruebas focales 42/42 PASS; TypeScript
(`tsc --noEmit` y `tsc -b`) PASS; lint focal sin errores y con un warning previo
por tamaño de archivo. `git diff --check` PASS. Arquitectura: 147/147 guardrails
y runner PASS, cero violaciones nuevas; los logs de esa carpeta temporal tampoco se conservan.
Cerrado con UIUX-FINAL-REVIEW-01: commit `d7b07f6c8`, CI #1094 SUCCESS.

## UIUX-SUPPLIERS-02 — CERRADO con UIUX-FINAL-REVIEW-01 (CI #1094 SUCCESS) (2026-11-05)

Resumen compacto autorizado solo para Proveedores. Causas: cuatro columnas para tres
indicadores, variante vertical con altura mínima, panel lateral de 280 px y accesos
duplicados; padding acumulado en el estado vacío. Se reutilizan `ReportKpiCard`
horizontal y `ZHCard`; CSS local, métricas y actividad de sesión conservadas. Contrato:
[Frontend](docs/architecture/frontend.md#resumen-de-proveedores).
Decisión final del propietario: Resumen exclusivamente de consulta, sin «Nuevo
proveedor», «Ver listado» ni panel de acciones rápidas. Se conservan las tres métricas
iguales y Actividad reciente compacta; la navegación se realiza desde las pestañas
Listado y Nuevo proveedor, con los permisos existentes. Clientes, encabezado, Listado,
menú contextual, formulario, backend y datos no se modifican funcionalmente.

Pruebas focales: 42/42 PASS (Resumen sin botones, métricas, permisos, navegación real entre pestañas,
actividad vacía/poblada y regresiones de Clientes y Listado); TypeScript/build y lint focal
PASS (0 errores, 1 warning de tamaño preexistente). Arquitectura: 147/147 guardrails y
runner PASS, cero violaciones nuevas; enlaces documentales y `git diff --check` PASS.
Capturas de la página real a 1440,
768 y 390 px, con fuentes oficiales y datos sintéticos: tres columnas iguales, dos
columnas y una columna respectivamente, sin desbordamiento horizontal ni alturas fijas
de tarjetas. Esas capturas eran evidencia local temporal (`tmp/uiux-suppliers-summary-readonly/`
y la previa `tmp/uiux-suppliers-summary/`), ya no conservada.
Cerrado con UIUX-FINAL-REVIEW-01: commit `d7b07f6c8`, CI #1094 SUCCESS.

## UIUX-SUPPLIERS-01 - CERRADO con UIUX-FINAL-REVIEW-01 (CI #1094 SUCCESS) (2026-11-05)

Listado de Proveedores, incluidos los ajustes visuales 1 y 2 autorizados, aislado de
Clientes mediante el rol supplier y CSS local. Contrato:
[Frontend](docs/architecture/frontend.md#listado-de-proveedores).
KEEP: ZHDataTable, operaciones, permisos, rutas, formularios, otras tabs y API.
BUG REAL: identidad invertida y duplicada, corregida solo en Proveedores. Ajuste 2:
acciones agrupadas con el menú oficial del DS. Corrección final del encabezado:
único y compacto en las tres pestañas, sin categoría y con el texto aprobado;
se elimina la condición exclusiva de Listado.
Pruebas focales: 85/85 PASS (incluye confirmaciones, permisos, teclado, menú y regresiones
de componentes compartidos); TypeScript/build y lint completo PASS (0 errores,
39 warnings). Arquitectura: 147/147 pruebas de guardrails y runner PASS, cero violaciones
nuevas; enlaces documentales y `git diff --check` PASS.
Capturas antes/después en navegador, con componentes reales, LayoutFrame y
datos sintéticos: 1440, 768 y 390 px; menú abierto dentro del viewport en los tres anchos,
sin desbordamiento de página; móvil sin scroll horizontal a 390 px.
Corrección final: 33/33 pruebas focales PASS (incluida navegación por las tres pestañas
con el mismo nodo y markup del encabezado), TypeScript/build, arquitectura
(147/147 guardrails, cero violaciones nuevas), enlaces documentales y `git diff --check`
PASS; lint focal PASS (0 errores, 1 warning de tamaño preexistente).
Seis capturas de la página real, con datos sintéticos
y las fuentes oficiales, a 1440 y 390 px: encabezado estable de 44 y 89 px respectivamente,
sin desbordamiento horizontal y con navegación intacta.
Esa evidencia y la de los ajustes anteriores eran locales y temporales
(`tmp/uiux-suppliers-heading/` y carpetas `tmp/uiux-suppliers-*`), ya no conservadas.
Cerrado con UIUX-FINAL-REVIEW-01: commit `d7b07f6c8`, CI #1094 SUCCESS.


## NAV-COVERAGE-FINAL-REVIEW-01 — READY FOR REVIEW (2026-11-04)

> **Marca 2026-11-26 — PUBLICADO:** publicado en `83da017b3`, cubierto por CI #1094 SUCCESS sobre `d7b07f6c8`. Sin
> aceptación del propietario registrada para esta entrega; no es trabajo abierto en la cola. La discrepancia
> documental sobre `canShow` está RESUELTA: Seguridad describe hoy el contrato fail-closed (IAM-V1-F2).

Revisión documental e integridad del conjunto NAV-CONSOLIDATION-A01, H1–H4, corrección CI y
SECURITY-PRECISION-POLICY-01; sin cambios funcionales. [MENU_MAP](docs/navigation/MENU_MAP.md)
sincronizado con `Kernel/Modules/*.cs` (96 NavItems, 12 módulos, sin huérfanos ni rutas
duplicadas; orden por `SortOrder`, etiquetas visibles en español): siete pantallas ya
implementadas documentadas (Costos pendientes, Solicitudes de efectivo, Motivos de movimientos,
Contabilizaciones, Modo operativo, Períodos contables, Secuencias documentales), Destinos
financieros retirado, una sola entrada `/settings/operations`, política de redirects con
`LEGACY_REDIRECT_ALIASES` (H4) y `CONTEXTUAL_ROUTES` (H1).

Verificación focal: `KernelRegistryTests` **48/48**; `PurchasesMenuVisibilityTests` +
`CompanySettingsMenuVisibilityTests` **8/8**; `CompanyPrecisionPolicyPermissionContractTests` +
`CompaniesApiSurfaceSnapshotTests` **11/11**; `CompanyPrecisionPolicyUseCasesTests` **24/24**;
manifiesto CI `backend_tests.py --group infrastructure-06 --verify-only` **PASS** (209 casos,
inventario completo, sin ejecutar pruebas); frontend (guard H1/H4, `navigationAccess`,
`AppLayout`, `src/routes`, `navLabelTaxonomy`, `configuracion/empresa`,
`configuracion/operaciones`, `caja`, pago con solicitud de efectivo) **322/322**; `tsc -b`,
ESLint (0 errores), `architecture:check` (0 violaciones nuevas), enlaces de MENU_MAP/STATUS y
`git diff --check` **PASS**.

Discrepancia pendiente (sección LOCKED, no editada): `security.md` § Security & Access Contract
V1 describe `canShow`/`has` como shim «siempre `true`» y `SessionContext.authorization.permissions`
como no consumido. El código real (desde el commit inicial 2026-07-24) verifica la clave con
fallback permisivo sin sesión/permisos cargados, y H1 (`RouteAccessGuard`), H2
(`companySettingsTabAccess`) y `AccountsReceivablePage` leen esos permisos fail-closed. Cambiar la
sección exige discusión explícita + actualización con tests de regresión: requiere decisión del
propietario/revisión arquitectónica.
Fuera de alcance: **H5 (Transportistas)**. Hallazgos sin corregir: `LEGACY_REDIRECT_PREFIXES`
abre segmentos completos (`/masterdata` deja montar `/masterdata/business-partners/:id` sin
NavItem); el guard abre todo `/treasury` con cualquier NavItem de Tesorería; los `<Navigate>`
legacy no conservan query/hash; `NavigationBuilder` no poda contenedores anidados vacíos (A01);
integraciones PostgreSQL de solicitudes de efectivo y `NavigationSyncService` no ejecutados aquí.
Sin migraciones, SRI, suites generales, staging, commit ni push. **No CLOSED**: pendiente
aprobación del propietario.

## NAV-COVERAGE-H4 — READY FOR REVIEW (2026-11-04)

> **Marca 2026-11-26 — PUBLICADO:** publicado en `83da017b3`, cubierto por CI #1094 SUCCESS sobre `d7b07f6c8`. Sin
> aceptación del propietario registrada para esta entrega; no es trabajo abierto en la cola.

Causa: `isRouteAllowed` decide por primer segmento; un redirect legacy cuyo segmento difiere del
destino y no está en `LEGACY_REDIRECT_PREFIXES` mostraba `NoAccessPage` antes de montar su
`<Navigate>`, aunque el usuario tuviera el destino (11 bloqueos reproducidos).
Cambio (solo `RouteAccessGuard.tsx`): `LEGACY_REDIRECT_ALIASES` — rutas EXACTAS (`matchPath`,
`end` + case-sensitive, sin prefijos) de redirects registrados: `/admin/users`,
`/sales/payment-methods`, `/cash`, `/cash/registers`, `/finance/credit-terms`,
`/finance/supplier-credits`, `/finance/supplier-credits/:id`, `/inventory/items`,
`/inventory/item-types`, `/settings/electronic-invoicing`, `/electronic-documents/monitor`.
Solo permite montar el redirect; el destino canónico se revalida contra el menú. Rutas,
destinos, NavItems, backend, permisos y H1 sin cambios.

Pruebas focales: `RouteAccessGuard.legacyAliases` (anti-deriva contra las rutas registradas;
por cada redirect: autorizado llega al destino, no autorizado queda bloqueado en el destino,
query/hash no eluden; 12 URLs no registradas bloqueadas) + H1 + `AppLayout` + `src/routes` +
solicitudes de efectivo **98/98**; `tsc -b` y ESLint (0 errores) **PASS**.
Limitaciones: los `<Navigate to="…">` existentes no conservan query/hash (preexistente, no se
alteraron). Hallazgo para el propietario (sin corregir): `LEGACY_REDIRECT_PREFIXES` abre
segmentos completos; `/masterdata` además deja montar la página real
`/masterdata/business-partners/:id` sin NavItem (usada por Compras y Datos maestros).
Sin migraciones, SRI, suites generales, staging, commit ni push. **No CLOSED**.

## NAV-COVERAGE-H1 — APROBACIÓN TÉCNICA (2026-11-04)

Causa: el enlace «Ver solicitud» de Pagos a proveedores abre
`/treasury/cash/funding-requests/:id`, pero `RouteAccessGuard` decide por primer segmento y el
solicitante sin permisos de Caja no tiene `/treasury` en su menú → `NoAccessPage`. Backend ya
correcto (sin cambios): `GET {id}` solo para el solicitante o `caja.funding-requests.view` en la
sucursal activa (otro caso → 404); `mine`/crear/cancelar con `supplier-payments.create`;
entregar/rechazar con `caja.funding-requests.fulfill` + control de la sesión.
Cambio (solo frontend): `CONTEXTUAL_ROUTES` + `isContextualRouteAllowed` en `RouteAccessGuard` —
ruta EXACTA de lista y detalle (`^/treasury/cash/funding-requests(/:id)?/?$`, sin prefijo) con
`supplier-payments.create` efectivo (Admin/`*` también); fail-closed sin sesión cargada.
Ownership, políticas, permisos, NavItems y contratos API sin cambios.

Pruebas focales **42/42**: `RouteAccessGuard.contextual` (solicitante abre detalle y
`?tab=mine`; 6 rutas de Tesorería no relacionadas bloqueadas; sin permiso o sin sesión
bloqueado; cajero conserva acceso por menú), `CashFundingRequestDetailPage` (+404 de solicitud
ajena sin datos ni acciones, «Volver a solicitudes»), `CashFundingRequestsPage`,
`SupplierPaymentFormPage.cashFunding` (enlace), `cashFundingRequestsRoutes`, `AppLayout`;
`tsc -b` y ESLint (0 errores) **PASS**.
Limitaciones: el 404 de solicitud ajena lo cubren las integraciones backend existentes (no
ejecutadas aquí, requieren PostgreSQL); el guard sigue abriendo todo `/treasury` a quien tenga
cualquier NavItem de Tesorería (preexistente, la API sigue siendo la autoridad).
Sin migraciones, SRI, suites generales, staging, commit ni push. **No CLOSED**: aprobación
técnica registrada; cierre pendiente del propietario.

## SECURITY-PRECISION-POLICY-01 — Protección del PUT: gate CLOSED (2026-11-26)

> **Gate de la protección técnica CLOSED** por el propietario el 2026-11-26
> ([aprobaciones](#aprobaciones-del-propietario--2026-11-26)), con las limitaciones de las pruebas. Publicada en
> `03c627514`, incluido en `83da017b3` con
> [CI #1092 SUCCESS](https://github.com/szhinin89/erp-saas/actions/runs/41951474908). Verificado hoy en
> [CompanyPrecisionPolicyController](backend/src/ERP.API/Controllers/CompanyPrecisionPolicyController.cs): el PUT
> exige `perm:erp.companies.update`. No se repitieron pruebas.

Confirmado: `PUT /api/v1/config/precision-policy` solo heredaba el `[Authorize]` de clase
(cualquier sesión con tenant podía escribir); ni handler ni pipeline validaban permiso.
Único consumidor: `PrecisionPolicySettingsSection`, cuya UI ya exigía `erp.companies.update`,
el mismo permiso de las demás escrituras de configuración de la empresa activa.
Cambio: `[Authorize(Policy = "perm:erp.companies.update")]` solo en el PUT. Los GET (política
y metadata) siguen solo autenticados; handler, bloqueo, rangos, redondeos, aislamiento por
empresa, asignaciones y respuesta 403 estándar sin cambios. SSOT:
[data-standards](docs/architecture/data-standards.md).

Pruebas: `CompanyPrecisionPolicyPermissionContractTests` **8/8** (proveedor y handlers reales
de `perm:*`, policies del controller; sin HTTP ni BD): PUT denegado sin permisos, con
`erp.companies.view` y con ambas lecturas, permitido con `erp.companies.update`; GET y metadata
permitidos sin permisos. `CompaniesApiSurfaceSnapshotTests` **3/3**,
`CompanyPrecisionPolicyUseCasesTests` **24/24**, `architecture:check` **PASS**.
Sin migraciones, SRI, suites generales, staging, commit ni push. (Registro del 2026-11-04: «No CLOSED»; superado
por el cierre del 2026-11-26, limitado a la protección del PUT.)

## NAV-COVERAGE-H2 — READY FOR REVIEW (2026-11-04)

> **Marca 2026-11-26 — PUBLICADO:** publicado en `83da017b3`, cubierto por CI #1094 SUCCESS sobre `d7b07f6c8`. Sin
> aceptación del propietario registrada para esta entrega; no es trabajo abierto en la cola. El hallazgo del PUT de
> precisión está RESUELTO (protección CLOSED).

Decisión del propietario: `settings.company.view` y `erp.companies.view` siguen siendo
capacidades independientes. La entrada Datos de la empresa se muestra con cualquiera
(`Permission` CompanyView conservado + `PermissionsAnyCsv` con ambas, OR existente de
`NavigationBuilder`); cada pestaña aplica el permiso de lectura de su API.

| Pestaña | Lectura (API) | Permiso de pestaña | Edición (sin cambios) |
|---|---|---|---|
| General, Marca, Fiscal, Operación, Documentos | `GET /companies/profile*` | `erp.companies.view` | `erp.companies.update` |
| Preparación operativa | `GET /companies/operational-readiness` | `erp.companies.view` | — |
| Precisión operativa | `GET /config/precision-policy` (solo autenticado) | `erp.companies.view` (gate previo) | `erp.companies.update` en UI |
| Ventas | `GET /org-config/company/invoice-defaults` | `settings.company.view` | `erp.companies.update`; lista default `pricing.update` |

| Lectura | Menú | Pestañas |
|---|---|---|
| Solo `settings.company.view` | Visible | Ventas |
| Solo `erp.companies.view` | Visible | Las siete restantes |
| Ambos | Visible | Las ocho |
| Ninguno | Oculta | Sin acceso |

El hub no usa el fallback permisivo de `canShow`: sin sesión resuelta muestra carga,
y una lista vacía no concede pestañas (Admin y `*` ven todo). Una pestaña sin permiso
pedida por URL responde sin acceso; sin `tab` abre la primera visible. Los enlaces
`?tab=` de Readiness/apertura de caja respetan el mismo permiso. Catálogos de Ventas,
APIs, asignaciones y aislamiento por empresa sin cambios.

Pruebas focales: `CompanySettingsMenuVisibilityTests` **5/5** (filtro real del menú,
cuatro combinaciones) + H3 **3/3**; `KernelRegistryTests` **48/48**; frontend
`configuracion/empresa` + `caja/components` **108/108** y apertura de caja **10/10**;
`tsc -b`, ESLint (0 errores) y `architecture:check` **PASS**. Pruebas UI con hook real de
permisos, no autorización HTTP.

Hallazgos para el propietario (sin corregir): `PUT /config/precision-policy` solo exige
autenticación (la UI exige `erp.companies.update`); security.md describe
`canShow` como shim "siempre true", desactualizado frente al código.
Conciliación 2026-11-26: la protección del PUT quedó corregida después en
[SECURITY-PRECISION-POLICY-01](#security-precision-policy-01--protección-del-put-gate-closed-2026-11-26); el hallazgo anterior es
histórico y el gate de esa protección está CLOSED. H2 sigue sin cierre.
Fase A y H3 preservados; sin migraciones, SRI, suites generales, staging, commit ni push.
**H2 no CLOSED**: pendiente revisión final del propietario.

NAV-COVERAGE-H3-CI-FIX: `PurchasesMenuVisibilityTests` registrada en `infrastructure-06`
junto a `CompanySettingsMenuVisibilityTests`; `backend_tests.py --verify-only` **PASS**
(209 casos, sin pruebas sin asignar ni duplicadas). Solo cambia el manifiesto.

## NAV-COVERAGE-H3 — READY FOR REVIEW (2026-11-04)

> **Marca 2026-11-26 — PUBLICADO:** publicado en `83da017b3`, cubierto por CI #1094 SUCCESS sobre `d7b07f6c8`. Sin
> aceptación del propietario registrada para esta entrega; no es trabajo abierto en la cola.

BUG REAL reproducido con el filtro real de `NavigationBuilder`: `finance.view` sin
`purchases.view` mostraba el agrupador operativo de Compras sin hijos. La prueba de
regresión falló en ese caso antes del fix; los otros dos escenarios pasaron.
Corrección productiva de una línea en `PurchasesModule.PurchasesGroup`: se retira
`FinancePermissions.View` del OR. Categoría, ID, jerarquía, tres hijos y permisos
individuales conservados; ningún cambio en `NavigationBuilder` ni otros agrupadores.
Esto resuelve el hallazgo previo de Compras registrado en NAV-CONSOLIDATION-A01.

Pruebas focales: `PurchasesMenuVisibilityTests` **3/3 PASS** (solo Finanzas: sin grupo;
solo Compras y ambos permisos: tres opciones operativas y Reportes conservados);
`KernelRegistryTests` **48/48 PASS**. El filtro se prueba sin BD mediante su método
real de construcción del árbol; no acredita sincronización ni caché de un entorno.
`architecture:check` **PASS**, cero violaciones nuevas; documentación y
`git diff --check` **PASS**.
Cambios de Fase A preservados; sin migraciones, suites funcionales generales, pruebas
SRI, staging, commit ni push. Pendientes gate y aprobación del propietario: **H3 y
Fase A no CLOSED**. Repetición focal desde la raíz:

```powershell
dotnet test backend/src/ERP.Infrastructure.Tests/ERP.Infrastructure.Tests.csproj --no-restore --filter FullyQualifiedName~PurchasesMenuVisibilityTests
dotnet test backend/src/ERP.Domain.Tests/ERP.Domain.Tests.csproj --no-restore --filter FullyQualifiedName~KernelRegistryTests
git diff --check
git status --short
```

## NAV-CONSOLIDATION-A01 — READY FOR REVIEW (2026-11-04)

> **Marca 2026-11-26 — PUBLICADO:** publicado en `83da017b3`, cubierto por CI #1094 SUCCESS sobre `d7b07f6c8`. Sin
> aceptación del propietario registrada para esta entrega; no es trabajo abierto en la cola.

Consolidación solicitada de los cuatro accesos duplicados a Preferencias Operativas;
árbol vigente en [MENU_MAP](docs/navigation/MENU_MAP.md). Se retiran también los
contenedores sin hijos de Ventas y Compras; Inventario y Caja conservan sus catálogos,
con permisos de contenedor alineados con sus hijos. IDs y permisos restantes conservados.
KEEP: pantalla, pestañas, ruta y enlaces contextuales, permisos de lectura/edición,
preferencias y persistencia, APIs y flujos documentales sin cambios.

Evidencia del agente: `KernelRegistryTests` **48/48 PASS** (entrada única, ausencia de
duplicados, jerarquía, contenedores con hijos y permisos de los grupos conservados);
frontend focal **24/24 PASS** (navegación contextual, etiquetas, sección Ventas/POS y
esquemas). `architecture:check` **PASS**, 147 pruebas de guardrails y cero violaciones
nuevas; check documental **PASS**; `git diff --check` **PASS**. Sin suites funcionales
generales ni cambios de frontend productivo.

Dependencia: `NavigationSyncService` existente desactiva los registros retirados y
actualiza permisos durante el arranque normal; no se ejecutó sincronización ni se
modificó base de datos. Sin migraciones, producción, staging, commit ni push.
Hallazgo previo fuera de alcance: `/purchases/operation-group` admite `finance.view`
sin hijos con ese permiso; `NavigationBuilder` no poda contenedores anidados vacíos.
No se modifica este comportamiento compartido. Los grupos afectados quedan sin ese riesgo.

Pendientes gate y aprobación del propietario; **no CLOSED**. Porcentajes y cierre
funcional V1 intactos. Repetición focal desde la raíz (PowerShell):

```powershell
dotnet test backend/src/ERP.Domain.Tests/ERP.Domain.Tests.csproj --no-restore --filter FullyQualifiedName~KernelRegistryTests
Push-Location frontend
npx.cmd vitest run src/components/navigationAccess.test.ts src/i18n/navLabelTaxonomy.test.ts src/modules/configuracion/operaciones/sections/SalesPosPreferencesSection.test.tsx src/modules/configuracion/operaciones/schemas/operationalPreferencesSchemas.test.ts
npm.cmd run architecture:check
Pop-Location
node tools/architecture/run-all.mjs --only documentation
git diff --check
git status --short
```

## RIDE-GOLDEN-DETERMINISM-01 — PUBLICADO: commit b681f5b36, cubierto por CI #1094 SUCCESS; aprobación del propietario no acreditada (2026-11-04)

Conciliación documental (2026-11-09): implementación publicada en `b681f5b36`, ancestro de
`d7b07f6c8`, cuyo CI #1094 SUCCESS (dato del propietario) ejecuta `RideGoldenFileTests` en el
grupo `infrastructure-08`. No consta gate ni aprobación expresa del propietario; no CLOSED.
El texto siguiente se conserva como evidencia del 2026-11-04.

Casos iniciales exactos: `Invoice_with_mixed_vat_rates_matches_the_approved_golden_file`
(`03-invoice-with-vat.pdf`) e `Invoice_with_additional_info_matches_the_approved_golden_file`
(`05-invoice-with-additional-info.pdf`), registrados en un log local temporal
(`tmp/pdfs/infrastructure.log`), ya no conservado en el árbol de trabajo.
Investigación exclusivamente focal: la intermitencia se reprodujo y se capturó en 03
y también en 01 (estándar); el 05 inicial solo conserva el log, no el binario fallido.

**Causa confirmada de la intermitencia:** render concurrente QuestPDF/Skia con estado
de fuentes compartido. En las capturas fallidas solo difieren streams `/ToUnicode`
(03: objetos 16 y 20; 01: objeto 24), con asociaciones Unicode sustituidas por `0000`.
Los demás objetos PDF serializados coinciden; metadata normalizada idéntica y píxeles
idénticos al rasterizar a escala 2. Es un defecto de extracción de texto, no un cambio
visual ni una diferencia de fechas. No se atribuye a un método interno de la biblioteca
sin evidencia: aislar únicamente SVG siguió fallando con PDF concurrente.

Fix mínimo de pruebas: colección xUnit `RideGoldenRendering` sin ejecución paralela
para la clase golden; comparación binaria y golden originales intactos. Ningún cambio
productivo en esta investigación; ajustes de barras y NC preservados.
**PASS: 6 ejecuciones conjuntas consecutivas de 14/14 (84/84)**; los 36 candidatos
golden exportados coinciden byte a byte con los seis originales. Las capturas y logs
locales (`tmp/pdfs/golden-investigation/` y `tmp/pdfs/golden-investigation-*.log`) ya no
se conservan; la evidencia persistente es la colección `RideGoldenRendering` en
`backend/src/ERP.Infrastructure.Tests/Ride/RideGoldenFileTests.cs` (commit `b681f5b36`).
Este aislamiento estabiliza el gate; no acredita corregir la biblioteca ni probar
renderizado productivo concurrente. Sin suites generales, SRI, staging, commit ni push.
Gate/aprobación del propietario pendientes, no CLOSED (sin bloqueo técnico registrado).

Repetición desde la raíz:

```powershell
dotnet test backend/src/ERP.Infrastructure.Tests/ERP.Infrastructure.Tests.csproj --no-restore --filter "FullyQualifiedName~AccessKeyBarcodeRenderingTests|FullyQualifiedName~RideGoldenFileTests|FullyQualifiedName~QuestPdfRideRendererRetentionTests"
node tools/architecture/run-all.mjs --only documentation
git diff --check
```

## RIDE-CREDIT-NOTE-01 — PUBLICADO: commit b681f5b36, cubierto por CI #1094 SUCCESS; aprobación visual del propietario no acreditada (2026-11-04)

Conciliación documental (2026-11-09): corrección publicada en `b681f5b36`, ancestro de
`d7b07f6c8` (CI #1094 SUCCESS, dato del propietario; incluye `AccessKeyBarcodeRenderingTests` y
`RideGoldenFileTests` en `infrastructure-08`). No consta aprobación visual ni gate del propietario;
no CLOSED. El texto siguiente se conserva como evidencia del 2026-11-04.

BUG REAL reproducido: título fijo «FACTURA» y omisión de referencia/motivo en NC.
Corregidos en presentación desde el modelo existente; contrato en
[Backend — RIDE](docs/architecture/backend.md#ride). `AccessKeyBarcodeSection` se conserva.
Revisión de caché `credit-note-layout-3`. Sin cambios de XML, firmas, datos fiscales ni llamadas al SRI.

Validación focal del agente: Application **25/25 PASS**; render y barras 01/04/07 +
retención **8/8 PASS**; golden de factura **6/6 PASS** en ejecución separada.
La ejecución conjunta inicial tuvo dos discrepancias binarias golden (12/14 PASS);
resueltas para el gate en RIDE-GOLDEN-DETERMINISM-01, arriba. No se sustituyeron los golden.
Revisión visual de las tres páginas **PASS**: título, referencia, motivo y barras legibles;
decodificación Code128 exacta de 49 dígitos en los tres tipos.
Muestras sintéticas no versionadas en `output/pdf/ride-credit-note/`.

Pendientes aprobación visual y gate del propietario; no CLOSED (sin bloqueo técnico registrado).
Sin staging, commit ni push. Repetición focal desde la raíz (golden por separado):

```powershell
$env:RIDE_BARCODE_SAMPLES = "$PWD/output/pdf/ride-credit-note"
dotnet test backend/src/ERP.Infrastructure.Tests/ERP.Infrastructure.Tests.csproj --no-restore --filter "FullyQualifiedName~AccessKeyBarcodeRenderingTests|FullyQualifiedName~QuestPdfRideRendererRetentionTests"
dotnet test backend/src/ERP.Infrastructure.Tests/ERP.Infrastructure.Tests.csproj --no-build --no-restore --filter "FullyQualifiedName~RideGoldenFileTests"
dotnet test backend/src/ERP.Application.Tests/ERP.Application.Tests.csproj --no-restore --filter "FullyQualifiedName~RidePipelineTests|FullyQualifiedName~CreditNoteRideXmlParserTests|FullyQualifiedName~CreditNoteRideTemplateTests"
node tools/architecture/run-all.mjs --only documentation
git diff --check
```

## RIDE-BARCODE-LAYOUT-01 — IMPLEMENTADA Y APROBADA TÉCNICAMENTE; commit c2934b149, cubierto por CI #1094 SUCCESS; aprobación del propietario no acreditada (2026-11-04)

Conciliación documental (2026-11-09): publicada en `c2934b149`, ancestro de `d7b07f6c8`
(CI #1094 SUCCESS, dato del propietario; pruebas RIDE en `infrastructure-08`). «Aprobada
técnicamente» refleja los PASS del agente; no consta aprobación visual ni gate del propietario,
por lo que no se declara CLOSED. El texto siguiente se conserva como evidencia del 2026-11-04.

Mejora global del código de barras Code128 de la clave de acceso en los RIDE de
factura, nota de crédito y retención: bloque compartido `AccessKeyBarcodeSection`
(título, barras centradas con márgenes laterales y clave de 49 dígitos centrada),
PNG de 680×120 px con módulos enteros y revisión de renderer `barcode-layout-2`,
que invalida los PDFs anteriores en caché. Contrato en
[backend — RIDE](docs/architecture/backend.md). XML, firmas, autorizaciones SRI,
datos tributarios y lógica fiscal sin cambios; no se llamó al SRI.

Resultados: infraestructura RIDE **58/58 PASS** (incluye los **seis golden PDF PASS**),
`RidePipelineTests` **16/16 PASS**, inventario CI (`infrastructure-08`, descubrimiento)
**PASS** y decodificación Code128 a 300 dpi de los **49 dígitos PASS** en factura, nota
de crédito y retención. `git diff --check` PASS. Muestras para revisión visual en
`output/pdf/ride-barcode/` (no versionadas).

El defecto independiente de presentación de nota de crédito se atiende en
RIDE-CREDIT-NOTE-01, arriba, pendiente de revisión del propietario.

Sin staging, commit ni push en esa sesión (publicado después en `c2934b149`). Repetición focal desde la raíz:

```powershell
dotnet test backend/src/ERP.Infrastructure.Tests/ERP.Infrastructure.Tests.csproj --filter "FullyQualifiedName~ERP.Infrastructure.Tests.Ride.AccessKeyBarcodeRenderingTests|FullyQualifiedName~ERP.Infrastructure.Tests.Ride.QuestPdfRideRenderer|FullyQualifiedName~ERP.Infrastructure.Tests.Ride.RetentionRideRenderingSectionsTests|FullyQualifiedName~ERP.Infrastructure.Tests.Ride.RideGoldenFileTests|FullyQualifiedName~ERP.Infrastructure.Tests.Ride.RideRenderingSectionsTests"
dotnet test backend/src/ERP.Application.Tests/ERP.Application.Tests.csproj --filter "FullyQualifiedName~ERP.Application.Tests.Ride.RidePipelineTests"
python tools/ci/backend_tests.py --group infrastructure-08 --verify-only
git diff --check
```

## V1-FUNCTIONAL-CLOSE-01 — cierre funcional aprobado; commit a84a0aeb9, cubierto por CI #1094 SUCCESS (2026-11-04)

Conciliación documental (2026-11-09): publicado en `a84a0aeb9` y cubierto por CI #1094 SUCCESS
sobre `d7b07f6c8` (dato del propietario), igual que
[RETENTION-AUTHORIZED-EVIDENCE-01](#retention-authorized-evidence-01--closed-commit-a84a0aeb9-cubierto-por-ci-1094-success-2026-11-04).
Matriz funcional V1 vigente: 70/70 aprobada. El «Producción NO-GO» de abajo no señala ninguna
capacidad funcional pendiente; se refiere a los requisitos independientes de despliegue (p. ej.
[SEC-A01](#sec-a01--límites-de-intentos-de-login--implementación-v1-closed--despliegue-verificaciones-pendientes-2026-11-03)).

**Retentions-02 APROBADA [V1-APPROVED:Retentions-02]**, por instrucción expresa del
propietario y con la evidencia real que confirma: retención 07 **001-001-000000001**,
compra origen **001-001-000006222**, ambiente SRI **Pruebas**, estado **AUTORIZADO**,
fecha oficial **2026-11-04T13:56:35-05:00** (`2026-11-04T18:56:35Z`), número de
autorización igual a la clave de acceso, comprobante firmado XAdES descargado y
comprobado y RIDE con **04/11/2026 13:56:35**. La respuesta no contiene errores.
La comprobación operativa fue aportada por el propietario; este cierre no ejecuta
llamadas al SRI ni modifica la retención real. Evidencia de aceptación en el
[registro SRI existente](docs/sri/SRI-2.34-COMPLIANCE-CLOSURE.md#8-estado-final);
corrección y pruebas en [RETENTION-AUTHORIZED-EVIDENCE-01](#retention-authorized-evidence-01--closed-commit-a84a0aeb9-cubierto-por-ci-1094-success-2026-11-04).

Se aprueba la capacidad catalogada completa, conservando la evidencia previa de su
implementación y de anulación asistida; la aceptación real del comprobante 07 resuelve
el último pendiente funcional, sin afirmar una nueva anulación SRI en esta sesión.
El pendiente Retentions-02 de los registros anteriores queda sustituido por esta aceptación.
Matriz única: **Web 70/70 = 100 % funcional V1; Core 43/43 = 100 %; Retentions 2/2 = 100 %**.
No se añaden capacidades ni se cambian denominadores, fórmulas o diseño del dashboard.

**Producción NO-GO.** La aprobación funcional no sustituye los controles independientes
de seguridad, despliegue y operación, ni cierra otros incidentes o pendientes SRI.
Se conservan los cambios locales de banner SRI, XML autorizado/RIDE y extracción PR-7
del CI #1087. No se cambian ADR-047, sus límites ni el gate. Sin staging, commit ni push;
el propietario realizará la revisión final y ambas operaciones. No se declara CLOSED
la entrega Git acumulada.

Validación focal repetida en este cierre: **Application 25/25 PASS**, **controlador
17/17 PASS**, **frontend 36/36 PASS** (cuatro archivos de Ventas y `RetentionSection`),
**matriz funcional 6/6 PASS**, gate `check-architecture-guardrails.ps1 -SkipFrontendChunk`
**PASS** y documentación **PASS**. PR-7: `moneyValues` **545/597** y `ride` **527/533**;
archivos extraídos **316** y **390** líneas, sin pérdida de casos. Los intentos iniciales
backend con `--no-build` no se ejecutaron por ausencia de binarios; la repetición con
compilación focal produjo los PASS indicados. No son fallos funcionales ni se ocultan
como ejecuciones exitosas. Los comandos focales exactos permanecen en las entradas
CI-1087-PR7 y RETENTION-AUTHORIZED-EVIDENCE-01 siguientes.

Regeneración y revisión de la salida por el pipeline oficial:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools/dashboard/render-dashboard.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File tools/dashboard/test-curated-dashboard.ps1
node tools/dashboard/test-functional-v1-ui.mjs
git diff --check
```

## CI-1087-PR7 — READY FOR REVIEW (2026-11-04)

> **Marca 2026-11-26 — RESUELTO:** publicado en `a84a0aeb9`, cubierto por CI #1094 SUCCESS.

Extracción exclusiva de pruebas de Ventas: `SalesPage.moneyValues.test.tsx` queda en
545/597 líneas no vacías y `SalesPage.ride.test.tsx` en 527/533. Los archivos nuevos
`SalesPage.discountConsistency.test.tsx` (316) y `SalesPage.electronicStatus.test.tsx`
(390) conservan los casos extraídos. **34/34 PASS** antes y después;
`check-architecture-guardrails.ps1 -SkipFrontendChunk` **PASS**. No se ejecutó build
ni suites generales. ADR-047, límites y gate sin cambios; cambios locales previos de
retenciones/banner preservados. Sin staging, commit ni push. Gate del propietario
pendiente; no CLOSED. Repetición desde la raíz:

```powershell
Push-Location frontend
npx.cmd vitest run src/modules/sales/pages/SalesPage.moneyValues.test.tsx src/modules/sales/pages/SalesPage.discountConsistency.test.tsx src/modules/sales/pages/SalesPage.ride.test.tsx src/modules/sales/pages/SalesPage.electronicStatus.test.tsx
Pop-Location
powershell -NoProfile -ExecutionPolicy Bypass -File tools/architecture/check-architecture-guardrails.ps1 -SkipFrontendChunk
```

## RETENTION-AUTHORIZED-EVIDENCE-01 — CLOSED: commit a84a0aeb9, cubierto por CI #1094 SUCCESS (2026-11-04)

Cierre: aprobación del propietario en V1-FUNCTIONAL-CLOSE-01 (Retentions-02), commit
`a84a0aeb9` y CI #1094 SUCCESS sobre `d7b07f6c8`, que lo incluye (dato del propietario).

BUG REAL: la descarga XML de Retenciones regeneraba el comprobante sin firma; el RIDE
usaba esa vista previa y el parser dejaba la fecha de autorización en null. Se corrigieron
las lecturas existentes mediante `IElectronicDocumentInternalReader`, sin nuevo pipeline.
Contrato en [Retenciones — XML/RIDE](docs/architecture/backend.md#retenciones-una-capacidad-una-política-de-emisión-zh-retention-emission-ssot-01-zh-purchase-retention-confirm-01).
KEEP: permisos por origen, XML firmado, firma, transmisión, secuenciales, cálculos y
contabilidad. No se llamó al SRI ni se leyó/modificó la retención operativa.

Pruebas focales: Application **25/25 PASS**, controlador API **17/17 PASS**; cero fallos
u omitidas. Se reconstruyó una respuesta SOAP sanitizada a partir de la referencia del
propietario, con identidades sintéticas y marcadores XAdES (sin validar criptografía).
El parser SOAP existente conserva el comprobante y convierte la fecha de referencia a
`2026-11-04T18:56:35Z`; el layout que recibe el renderer muestra **04/11/2026 13:56:35**
en `America/Guayaquil`. Se comprueban igualdad exacta del XML, variantes separadas y
404 sin regeneración cuando falta la evidencia autorizada. Repositorio/almacenamiento
simulados para lectura; no acredita una nueva prueba de persistencia real ni una
descarga del PDF de la retención operativa. Documentación y `git diff --check` PASS.
Sin suites generales. Publicado y cerrado según lo indicado al inicio.
Repetición focal desde la raíz:

```powershell
dotnet test backend/src/ERP.Application.Tests/ERP.Application.Tests.csproj --no-restore --filter "FullyQualifiedName~RetentionAuthorizedEvidenceTests|FullyQualifiedName~GenerateRetentionXmlHandlerTests|FullyQualifiedName~GenerateRetentionRidePdfHandlerTests|FullyQualifiedName~RetentionRidePdfServiceTests|FullyQualifiedName~RetentionSourceAccessTests"
dotnet test backend/src/ERP.API.Tests/ERP.API.Tests.csproj --no-restore --filter "FullyQualifiedName~RetentionsControllerTests"
node tools/architecture/run-all.mjs --only documentation
git diff --check
```

## PURCHASE-RETENTION-ENVIRONMENT-01 — READY FOR REVIEW (2026-11-04)

> **Marca 2026-11-26 — PUBLICADO:** publicado en `a84a0aeb9`, cubierto por CI #1094 SUCCESS sobre `d7b07f6c8`. Sin
> aceptación del propietario registrada para esta entrega; no es trabajo abierto en la cola. Sin validación visual.

FALTA de presentación resuelta: reutilización del banner global en la configuración de
retención del borrador de Compra. Contrato en
[banner electrónico](docs/frontend/ELECTRONIC_ENVIRONMENT_BANNER.md#reutilización).
KEEP: lógica funcional, permisos, cálculos y pipeline fiscal sin cambios.
Una prueba focal nueva de visibilidad **1/1 PASS**, con cambio Pruebas→Producción desde
el store global y ocultación al desactivar la intención o confirmar la compra.
ESLint de los dos archivos TypeScript afectados, documentación y `git diff --check` PASS.
Sin suites generales.
Publicado en `a84a0aeb9`; CI #1094 SUCCESS cubre lint/build, no la prueba Vitest
(el CI frontend no ejecuta Vitest). Gate visual del propietario pendiente; no CLOSED.
Repetición focal desde `frontend/`:

```powershell
npx.cmd vitest run src/modules/purchases/pages/RetentionSection.test.tsx -t 'muestra el ambiente del store'
npx.cmd eslint src/modules/purchases/components/PurchaseRetentionDraft.tsx src/modules/purchases/pages/RetentionSection.test.tsx
git diff --check
```


## COMPANY-FISCAL-HELP-01 — READY FOR REVIEW (2026-11-04)

> **Marca 2026-11-26 — PUBLICADO:** publicado en `19a9c5064`, cubierto por CI #1094 SUCCESS sobre `d7b07f6c8`. Sin
> aceptación del propietario registrada para esta entrega; no es trabajo abierto en la cola. Sin validación visual.

BUG REAL corregido: dependencia visual de retenciones respecto de comercio exterior.
KEEP: bindings, payload y persistencia actuales. Ayuda fiscal bilingüe incorporada
con los componentes existentes; contrato en
[Frontend](docs/architecture/frontend.md#ayuda-fiscal-de-empresa).
Validación del agente: **51/51 PASS** en tres archivos focales; lint de los siete
archivos TypeScript afectados **PASS**, cero errores y una advertencia preexistente
(`toFormValues`, exhaustive-deps); `git diff --check` **PASS**. La prueba de guardado
verifica payload y recarga del formulario con servicio simulado; no acredita una
nueva prueba de persistencia PostgreSQL. Sin cambios de backend, datos operativos,
XML, firma, SRI, migraciones ni configuración de SUMAK ZH. Sin staging, commit o push.
Gate del propietario pendiente; no se declara CLOSED. Repetición desde `frontend/`:

```powershell
npx.cmd vitest run src/modules/configuracion/empresa/sections/FiscalSettingsSection.test.tsx src/components/zh/help/ZHHelpPopover.test.tsx src/modules/configuracion/empresa/pages/CompanySettingsHubPage.i18n.test.tsx
npx.cmd eslint src/modules/configuracion/empresa/sections/FiscalSettingsSection.tsx src/modules/configuracion/empresa/sections/FiscalSettingsSection.test.tsx src/help/helpKeys.ts src/help/helpRegistry.ts src/help/helpResolver.ts src/help/helpTypes.ts src/components/zh/help/ZHFieldHelp.tsx
git diff --check
```

## SALES-ELECTRONIC-STATUS-CLARITY-01 — estado de la venta vs. estado SRI — READY FOR REVIEW (2026-11-04)

> **Marca 2026-11-26 — PUBLICADO:** publicado en `19a9c5064`, cubierto por CI #1094 SUCCESS sobre `d7b07f6c8`. Sin
> aceptación del propietario registrada para esta entrega; no es trabajo abierto en la cola. Sin validación visual.

Solo presentación, más una lectura aditiva: Ventas muestra el estado comercial `Authorized` como
«Confirmada» y, en una columna o etiqueta separada, el estado SRI real (`Draft` = «Sin emitir»;
«Autorizada por SRI» solo si `ElectronicDocument` está `Authorized`). El listado recibe
`SalesListDto.ElectronicStatus` mediante una lectura en lote por página. El Monitor explica
Borrador, Firmado y los estados en trámite. Sin cambios en enums, estados persistidos, contabilidad,
secuenciales, firma, transmisión, reintentos ni reglas SRI; sin migraciones; las facturas 015/016 no
se procesaron. Pruebas focales: Vitest 26 archivos, 213/213; Application 4/4; PostgreSQL 1/1;
Architecture 145/145; `tsc -b`, lint (0 errores) y build en PASS. Regla en
[backend.md](docs/architecture/backend.md#estado-comercial-vs-estado-sri-de-una-venta-sales-electronic-status-clarity-01).
Sin staging, commit ni push.

## ED-V1-CLOSE — ElectronicDocuments-04 y -07 aprobadas; commit 74d4df457, cubierto por CI #1094 SUCCESS (2026-11-04)

Conciliación documental (2026-11-09): publicado en `74d4df457`, ancestro de `d7b07f6c8`
(CI #1094 SUCCESS, dato del propietario). La matriz 69/70 y el pendiente Retentions-02 citados
abajo son históricos: Retentions-02 quedó aprobada en
[V1-FUNCTIONAL-CLOSE-01](#v1-functional-close-01--cierre-funcional-aprobado-commit-a84a0aeb9-cubierto-por-ci-1094-success-2026-11-04)
(Web 70/70, Core 43/43). Sin capacidades funcionales pendientes en este registro.

Aprobación expresa del propietario, condicionada a PASS focal (cumplida): ElectronicDocuments-04
(Caso #32, respuestas inciertas y conciliación) y ElectronicDocuments-07 (R12, corrección y
retransmisión 01/04/07). Detalle y evidencia en
[Caso #32](#caso-32--implementado--v1-aprobado-2026-11-04) y
[R12 Fase B](#sri-234-r12-fase-b--corrección-y-retransmisión-010407--ready-for-review-2026-10-31).
Solo se añadieron pruebas (NC 04 en R12 y 403 HTTP de `/reconciliation` y `/corrected-retransmission`):
Application 71/71, PostgreSQL 15/15 y HTTP 3/3, ejecución focal en contenedores efímeros; **BUG REAL:
ninguno**; sin código productivo, migraciones, bases persistentes ni llamadas al SRI. El caso #30 no
tiene definición oficial: se retiró de los pendientes sin crear requisitos.

Matriz y Dashboard: **Web 69/70 = 98.57 %** (antes 67/70 = 95.71 %); **Core 42/43 = 97.67 %**
(antes 40/43 = 93.02 %). Pendiente V1 exacto: **Retentions-02**, que requiere la aceptación real en
`celcer` de un comprobante 07 en un entorno aislado, después de la resolución de SRI-INCIDENT-01 y con
autorización del propietario (pendiente histórico, resuelto en V1-FUNCTIONAL-CLOSE-01). Sin staging,
commit ni push en esa sesión (publicado después en `74d4df457`).

## V1-CONFIGURATION-INITIALLOAD-01 — capacidades aprobadas; commit 98f7eae11, cubierto por CI #1094 SUCCESS (2026-11-04)

Conciliación documental (2026-11-09): publicado en `98f7eae11`, ancestro de `d7b07f6c8`
(CI #1094 SUCCESS, dato del propietario). Configuration 1/1 e InitialLoad 7/7 aprobadas
(45/45 PASS). Los pendientes Retentions-02, ElectronicDocuments-04/-07 y el «producción NO-GO
por bloqueos SRI» citados abajo son históricos: ED-04/-07 se aprobaron en
[ED-V1-CLOSE](#ed-v1-close--electronicdocuments-04-y--07-aprobadas-commit-74d4df457-cubierto-por-ci-1094-success-2026-11-04)
y Retentions-02 en
[V1-FUNCTIONAL-CLOSE-01](#v1-functional-close-01--cierre-funcional-aprobado-commit-a84a0aeb9-cubierto-por-ci-1094-success-2026-11-04).
Estos módulos no se reabren.

Aceptaciones expresas del propietario en esta sesión, condicionadas a los PASS focales:
Configuration-01 mantiene la API actual sin pantalla de historial; InitialLoad-05
conserva OpeningBalancePosting/ASI sin migración ni cambio de arquitectura. Condiciones
funcionales satisfechas con datos sintéticos en contenedores PostgreSQL 16 desechables.
No se ejecutó el cierre sobre empresas existentes ni se accedió a sus bases operativas.

| Capacidad | Resultado y evidencia |
|---|---|
| Configuración organizacional [V1-APPROVED:Configuration-01] | API y persistencia existentes, catálogo de keys/scopes/tipos, auditoría con actor real, no-op sin log duplicado y rollback ante fallo del log. Historial consultable por HTTP; guardar/reabrir conserva valores, inválido devuelve 422 sin alterar valor ni historial, acceso ajeno 403 y anónimo 401. Pruebas: 20 PostgreSQL de repositorio/auditoría, 2 HTTP, 2 Application de scope y 4 guardrails arquitectónicos PASS. Alcance exclusivamente en [Backend](docs/architecture/backend.md#configuración-organizacional) y [defaults congelados](docs/architecture/frozen-infrastructure.md#valores-por-defecto-de-facturación). |
| Carga inicial [V1-APPROVED:InitialLoad-05] | 9 casos PostgreSQL PASS de cierre: Enabled con ASI/conciliación, Disabled sin asientos, actor/instante persistidos, idempotencia, ASI ausente, cuatro blockers sin rastro, cancelar lote en curso y rechazo posterior de fecha/posting/publicación/reverso sin consumir números ni cambiar historial. 8 casos Application PASS del guard: saldos bloqueados y catálogos disponibles. Se reutiliza R1 únicamente para importaciones ya aprobadas; R1 no se usa como prueba del cierre. [Alcance uniforme aprobado](docs/architecture/backend.md#alcance-v1-de-initialload-05); reglas contables en [Accounting §20](docs/architecture/accounting.md#20-costos-apertura-y-disabled-accounting-continuity-05). |

**45/45 PASS, 0 omitidas**, ejecución focal del agente (no suite general):

- [PostgreSQL: 29/29](TestResults/configuration-initialload-01/configuration-initialload.trx).
- [API aislamiento: 1/1](TestResults/configuration-initialload-01/configuration-http.trx).
- [API guardar/reabrir e historial: 1/1](TestResults/configuration-initialload-01/configuration-workflow-http.trx).
- [Application: 10/10](TestResults/configuration-initialload-01/configuration-initialload-application.trx).
- [Guardrails de configuración: 4/4](TestResults/configuration-initialload-01/configuration-architecture.trx).

Clasificación: **KEEP** implementación y navegación; **BUG REAL: ninguno reproducido**;
**FALTA funcional: ninguna** dentro de estos dos alcances. La expresión ambigua del
catálogo se resolvió mediante la decisión del propietario, sin requisitos nuevos.
Se añadió solo una prueba HTTP focal; no se modificaron implementaciones CLOSED/FROZEN.
El primer intento de esa prueba falló por consultar fuera del contexto de empresa del
test; la verificación final usa HTTP autenticado y pasa. Se conserva ese resultado
como diagnóstico del test, no como defecto productivo ni evidencia PASS.

Matriz y Dashboard consolidados una sola vez al finalizar: **Web 67/70 = 95.71 %**
(antes 65/70 = 92.86 %); **Core 40/43 = 93.02 %**; **InitialLoad 7/7 = 100 %**;
**Configuration 1/1 = 100 %**. Pendientes funcionales V1 exactos: Retentions-02,
ElectronicDocuments-04 y ElectronicDocuments-07; conservan sus gates SRI y decisiones
ya registrados, sin reauditoría. **GO funcional para las dos capacidades; producción
NO-GO** por los bloqueos SRI y de despliegue existentes.

La aprobación por capacidad no declara CLOSED la fase acumulada: revisión/gate del
propietario y staging/commit siguen a su cargo conforme a enforcement. Sin staging,
commit ni push. Comandos focales para el gate del propietario desde la raíz:

```powershell
dotnet test backend/src/ERP.Infrastructure.Tests/ERP.Infrastructure.Tests.csproj --no-build --filter "FullyQualifiedName~ConfigurationChangeLogTransactionalIntegrityTests|FullyQualifiedName~OrgSettingsRepositoryConfigurationGuardrailTests|FullyQualifiedName~PublishOpeningJournalEntryPostgreSqlTests.Cierre_|FullyQualifiedName~PublishOpeningJournalEntryPostgreSqlTests.Cada_blocker|FullyQualifiedName~PublishOpeningJournalEntryPostgreSqlTests.Despues_del_cierre|FullyQualifiedName~PublishOpeningJournalEntryPostgreSqlTests.C05_apertura|FullyQualifiedName~PublishOpeningJournalEntryPostgreSqlTests.ASI_vigente|FullyQualifiedName~PublishOpeningJournalEntryPostgreSqlTests.Lote_en_curso"
dotnet test backend/src/ERP.API.Tests/ERP.API.Tests.csproj --no-build --filter "FullyQualifiedName~OrganizationalConfigurationV1HttpTests|FullyQualifiedName~CompanySettingsIsolationHttpTests.OrgConfig_de_empresa_y_sucursal_no_cruza_a_B"
dotnet test backend/src/ERP.Application.Tests/ERP.Application.Tests.csproj --no-build --filter "FullyQualifiedName~CompanyInvoiceOrgSettingsCompanyScopeTests|FullyQualifiedName~InitialLoadClosedGuardTests"
dotnet test backend/src/ERP.Architecture.Tests/ERP.Architecture.Tests.csproj --no-build --filter "FullyQualifiedName~OrgSettingsAccessGuardrailTests|FullyQualifiedName~ConfigurationChangeLogGuardrailTests"
node tools/architecture/run-all.mjs --only documentation
node --test tools/dashboard/functional-v1.test.mjs
powershell -NoProfile -ExecutionPolicy Bypass -File tools/dashboard/test-curated-dashboard.ps1
git diff --check
```

## V1-LANG-FINANCE-ACCOUNTING-01 — bloque acumulado — READY FOR REVIEW (2026-11-04)

> **Marca 2026-11-26 — RESUELTO:** los pendientes de capacidades V1 de este bloque quedaron cubiertos por las
> aprobaciones registradas (indicador funcional 75/75). No acredita producción.

Alcance autorizado: Navigation-03, Finance-05/06 y Accounting-05/06/07/08. Se conservan
todos los cambios locales y las aprobaciones anteriores. Base CI #1084 SUCCESS aportada
por el propietario; R2/R4 y las pruebas previas se reutilizan exclusivamente para sus
alcances. Sin suites generales, auditorías globales, reapertura de módulos ni cambios
de reglas fiscales/contables. Sin staging, commit o push; cierre de la fase acumulada
y entrega conjunta a cargo del propietario.

**Siete aprobaciones V1 acreditadas individualmente:**

| Capacidad | Evidencia PASS exacta y cobertura |
|---|---|
| Interfaz español/inglés [V1-APPROVED:Navigation-03] | Alcance de interfaz solicitado en este bloque: pantalla Empresa completa (ocho pestañas) y Dashboard del bloque previo. `CompanySettingsHubPage.i18n.test.tsx` **21/21**: es/en, cambios de idioma, modal Ventas, errores de Fiscal/Marca/Documentos/Precisión y formato de imagen. `CompanyProfileSettingsSection.test.tsx` **5/5**: perfil completo es/en, edición y errores conservados al cambiar idioma, guardar/reabrir y correo inválido. Los KPIs es/en **4/4** previos permanecen acreditados. No se afirma una auditoría del resto de pantallas. |
| Anticipo/remanente [V1-APPROVED:Finance-05] | `Excedente_confirmado_aplica_la_CxP_crea_SupplierCredit_por_el_remanente_y_postea_Anticipos_una_sola_vez`: pago **320**, aplicación **300**, anticipo **20**; persistencia de crédito/origen y un asiento balanceado. Caso nuevo `Anticipo_100_aplica_30_reembolsa_40_y_reversa_restaura_70_sin_duplicados`: anticipo real de origen SupplierPayment **100**, aplicación idempotente **30**, saldo **70**, reembolso **40**, saldo **30**, reversa y saldo **70**, CxP restante **30**, tres movimientos/obligaciones/asientos sin duplicación. |
| Reembolso/reversa [V1-APPROVED:Finance-06] | `Reembolso_banco_parcial_Debe_banco_real_Haber_anticipos_de_la_regla` y `Reversa_banco_es_espejo_exacto_con_la_cuenta_congelada_aunque_el_banco_cambie_de_cuenta` PASS; el caso encadenado anterior agrega consistencia tras aplicar parte del mismo anticipo, obligaciones durables Posted y reverso histórico. Nunca se usó anticipo 0.00 como prueba del remanente. |
| Plan y reglas [V1-APPROVED:Accounting-05] | `Plan_y_reglas_CRUD_persistidos_jerarquia_scope_y_cuentas_en_uso_por_HTTP` PASS: alta de raíz/hija, edición y reapertura, unicidad y rechazo de ciclo; crear/editar/desactivar/reactivar regla con líneas; bloqueo de baja de cuenta referenciada, baja/reactivación tras desactivar regla y denegación en otra empresa. `Cada_posting_rule_referencia_solo_cuentas_del_plan_sembrado` PASS. Se reutilizan AccountUseCasesTests/PostingRuleUseCasesTests del CI para negativos y contrato de catálogo. |
| Modo operativo [V1-APPROVED:Accounting-06] | `Empresa_nueva_elige_Enabled_explicitamente_con_vigencia_y_sin_historia` y `C05_Disabled_se_bloquea_por_pendientes_y_retroactividad_y_procede_al_resolverlas` PASS PostgreSQL: decisión explícita, vigencia, rechazo retroactivo/con pendientes, transición válida e historial. Las invariantes fiscales y de primera activación restantes se reutilizan de AccountingContinuityIntegrationTests/05 del CI. |
| Continuidad/lote [V1-APPROVED:Accounting-07] | `Batch_mixed_deduplicates_and_records_actor_reason_correlation`, `Batch_concurrent_same_ids_posts_once` y `Batch_internal_failure_does_not_stop_next_obligation` PASS: lote mixto Failed/Posted, deduplicación, otra empresa/tenant/ID inexistente, ya resueltas, historial/actor/motivo/correlación, concurrencia sin doble asiento y fallo aislado que permite continuar. Continuidad de productores y cancelación se reutilizan del CI; no se atribuye a R4 la prueba del lote. |
| Cierre anual [V1-APPROVED:Accounting-08] | `A12D_06_ejercicio_2025_terminado_publica_cierre_y_cierra_periodo_sin_duplicar_resultado` PASS PostgreSQL: empresa/libro aislados, ejercicio **2025** y fecha Company de prueba **2026-11-04**; ingresos **1000**, gasto **150.25**, resultado **849.75**, generación Draft, publicación, nominales a cero, Estado de Resultados conserva utilidad, Balance la refleja una sola vez, período Closed persistido y reversa tardía rechazada. Casos 12D anteriores de utilidad/pérdida, duplicado/desactualizado, precondiciones y reverso se reutilizan del CI. No se cerró un ejercicio de datos reales ni el 2026 en curso. |

**BUG REAL corregido (solo presentación):** textos fijos de Empresa, incluido «Guardar
Configuración». Etiquetas, opciones, ayudas, placeholders, acciones, avisos y validación
local usan el proveedor/diccionarios existentes; los errores locales cambian con el
idioma sin perder la edición. Límites, regex, tipos y reglas de negocio se conservan.
Contrato en [Frontend — i18n](docs/architecture/frontend.md#i18n). No se creó traductor,
estado de idioma ni mecanismo de mensajes paralelo.

**Finanzas/Contabilidad KEEP:** no se modificó código funcional backend. Se añadieron
solo tres recorridos focales, reutilizando fixtures/repositorios/handlers existentes;
el fixture Manual08 acepta ahora año explícito con su default previo intacto. El
primer FAIL del ciclo financiero era una lectura de saldo derivado sin cargar cuotas
en el arnés; corregida con Include, sin alterar el cálculo. Fallos iniciales de imports
y sincronización de formularios fueron del arnés y quedaron resueltos. Ningún FAIL
funcional permanece en estas siete capacidades.

**Ejecuciones nuevas:** **12 casos PostgreSQL PASS** (nueve focales existentes + cierre
2025 + ciclo del anticipo + configuración HTTP), **26 frontend PASS**, sin omitidas
en los resultados finales. Evidencias locales, no enlaces Markdown a archivos ignorados:
`.local/v1-finance-accounting/finance-accounting-focal.trx` (9/9),
`finance-year2025-gap.trx` (cierre 2025 PASS y FAIL histórico del arnés de saldo),
`advance-lifecycle.trx` (ciclo corregido 1/1), `accounting-configuration-http.trx` (1/1),
y `.local/v1-finance-accounting-ui.json` (26/26). Referencias versionadas:
[cierre 12D](backend/src/ERP.Infrastructure.Tests/Accounting/AccountingFiscalYearClosing12DTests.cs),
[ciclo del anticipo](backend/src/ERP.Infrastructure.Tests/Accounting/SupplierCreditRefundPostingIntegrationTests.AdvanceLifecycle.cs),
[plan/reglas HTTP](backend/src/ERP.API.Tests/Integration/InternalCapabilitiesHttpTests.AccountingConfiguration.cs)
y [pantalla Empresa](frontend/src/modules/configuracion/empresa/pages/CompanySettingsHubPage.i18n.test.tsx).

Persistencia y concurrencia sobre PostgreSQL 16 Testcontainers migrado, datos sintéticos
por empresa y almacenamiento efímero; sin conexiones a bases instaladas, modificación
de información real ni cambios de reloj del sistema. Para dinero/fechas se conservan
la política única y el reloj Company; el cierre no calcula impuestos ni participación.

**Resultado acumulado: 65/70 V1 (92.86 %); Core 40/43 (93.02 %).** Este bloque no deja
ninguna de sus siete capacidades pendiente. Las cinco restantes de la matriz conservan
sus razones y estados, fuera de alcance. Dashboard: una sola regeneración al finalizar,
manteniendo diseño, navegación, once nodos, conexiones y breadcrumbs.

Gates técnicos: TypeScript/build PASS, ESLint PASS (0 errores, 37 advertencias previas),
i18n-keys, frontend-precision y documentación PASS; cálculo focal **6/6 PASS** y
`git diff --check` PASS. Composición curada y navegación del Dashboard se verifican
tras su única regeneración final. Estado exacto Git y resultados en la entrega del bloque.

## V1-INTERNAL-SOLUTIONS-01 — bloque acumulado — READY FOR REVIEW (2026-11-04)

> **Marca 2026-11-26 — RESUELTO:** los pendientes de capacidades V1 de este bloque quedaron cubiertos por las
> aprobaciones registradas (indicador funcional 75/75). No acredita producción.

> Su pendiente Navigation-03 queda resuelto por V1-LANG-FINANCE-ACCOUNTING-01. Evidencia
> del ciclo anterior conservada; no se sustituyen sus cinco aprobaciones.

Conserva íntegros los cambios del ciclo anterior y sus dos aprobaciones. Esta entrada
actualiza exclusivamente las seis pendientes de V1-INTERNAL-CLOSE-01. CI #1084 SUCCESS
se reutiliza como base comunicada por el propietario; no se repitieron sus suites ni
R1–R4. Sin cambios funcionales de seguridad, permisos, persistencia ni diseño del
ProgressDashboard; sin staging, commit o push. No declara CLOSED la fase acumulada.

**BUG REAL corregido:** DashboardPage tenía literales españoles en KPIs, conteos,
avisos, antigüedad, resumen anual y pie. Usa ahora `dashboard.*` en los diccionarios
existentes es/en y el mismo I18nProvider. Regresión RED de inglés antes del fix →
GREEN **4/4**: español, inglés, cambio es→en→es sin remount y precisión monetaria.
Contrato en [Frontend — i18n](docs/architecture/frontend.md#i18n).

**Cinco aprobaciones V1 acreditadas**, sin aceptación duplicada:

| Capacidad | Evidencia PASS y alcance interno cerrado |
|---|---|
| Login, JWT y refresh [V1-APPROVED:Session-01] | `Login_JWT_rotacion_y_reuso_de_familia_persisten_por_HTTP`: alta de usuario de prueba/primer login, JWT aceptado por endpoint protegido, refresh HTTP con cookie, sucesor persistido con familia/padre/profundidad/límite absoluto; reuso inmediato 401 sin revocar sucesor; reuso tardío revoca familia y rechaza sucesor; otra familia sigue operativa. PostgreSQL real; sin fake de repositorio. |
| Administración de acceso [V1-APPROVED:Security-01] | `Alta_membership_sucursales_perfiles_menu_y_autorizacion_por_HTTP`: alta por endpoint administrativo, perfil y permisos, membership, sucursal autorizada, preferencia DirectToDefault y contexto del usuario; comprobación de persistencia mediante nuevo contexto/lectura HTTP. Dos perfiles reales: consulta de perfiles y consulta de sesiones, con 200/403 complementarios. |
| Menú con permisos [V1-APPROVED:Navigation-01] | Mismo recorrido: GET `/me/menu` real contiene `/admin/roles` para el lector de perfiles y `/admin/access/sessions` para el lector de sesiones, excluyendo el destino opuesto. Se reutilizan 58/58 del ciclo anterior para jerarquía/destinos/bootstrap; ningún árbol backend simulado. |
| Design System y tablas compactas [V1-APPROVED:Navigation-02] | Chromium **2/2**, a 390/1440 px: componentes reales y CSS productivo, carga efectiva de Inter y Material Symbols originales de index.html, ligadura del icono, formulario, error, toggle, botones/disabled, aviso y `ZHDataTable` con `table--compact`; sin overflow. Capturas inspeccionadas visualmente, sin defectos reproducibles ni rediseño. ZHDataTable/ZHModal **22/22** (interacción/estados). |
| Perfil, branding y fiscal interno [V1-APPROVED:Companies-01] | HTTP: identidad comercial, contacto, representante, moneda/zona, fiscal/designaciones, idioma, leyenda y branding; guardar y GET con nueva sesión/contexto conserva todos los valores y normaliza resolución. Otro caso sube logos principal/alterno y verifica IDs, MIME y bytes al reabrir/descargar. UI **2/2**: envío de campos, recarga/reapertura y bloqueo por correo inválido. Modal global 15/15 previo reutilizado. |

Pruebas HTTP acreditadas: [InternalCapabilitiesHttpTests](backend/src/ERP.API.Tests/Integration/InternalCapabilitiesHttpTests.cs),
**4/4 PASS, 0 omitidas**, resultado local `.local/internal-v1/internal-final.trx`.
Reutilizan el fixture SEC-04 con PostgreSQL 16 Testcontainers y migraciones; el host
de prueba resuelve usuario/tenant del JWT real. Altas, sesiones, cambio inicial de
contraseña y archivos son exclusivamente sintéticos en el entorno desechable;
no se consumieron credenciales existentes ni se modificaron bases instaladas.
El reloj de reuso se simula envejeciendo solo el timestamp del token del test.

**Separación interna/externa de Companies-01:** los datos fiscales sintéticos validan
formato, normalización y persistencia interna, nunca validez de una resolución ni
aceptación del SRI/celcer. Esa comprobación externa R21/R22 conserva su pendiente y no
bloquea este comportamiento interno. La precondición de Contabilidad se respetó:
el intento de marcar obligación contable con Accounting deshabilitado fue rechazado
422 como exige el contrato; la prueba usa el catálogo fiscal existente y configuración
compatible, sin modificar Accounting. Los fallos iniciales por régimen inexistente y
lectura de sucursales sin contexto fueron del arnés; corregidos sin tocar código ERP.

**Navigation-03 continúa pendiente.** El defecto de KPIs está resuelto, pero la capacidad
registrada es «Interfaz en español e inglés». En la misma validación del perfil se
reprodujo otro defecto con `en` cargado: CompanyProfileSettingsSection conserva
«Identificación», «Información Corporativa», «Descartar Cambios» y «Guardar Configuración»
en español. Prueba focal temporal **1/1 FAIL** al exigir ausencia de este último literal
(`.local/internal-v1-english-company.log`); retirada después de reproducir. No se convirtió
el PASS del Dashboard en aprobación global ni se inició auditoría del resto de pantallas.

Frontend focal: **30 PASS** en cinco archivos (Dashboard 4, perfil 2, tabla/modal 22,
visual 2). Evidencia visual local: `.local/internal-v1/visual/zh-components-390.png` y
`zh-components-1440.png`; se verificó carga real de fuentes, no solo fallback.
La primera ejecución visual restringida no cargó las fuentes; fuera del sandbox,
ambas resoluciones PASS. Se conserva la distinción entre error de entorno y defecto UI.

Resultado acumulado: **58/70 V1 (82.86 %); Core 34/43 (79.07 %)**. Los siete cierres
internos acumulados no cambian el denominador Core. Matriz actualizada solo por los
cinco nuevos cierres; Dashboard regenerado una única vez al finalizar este bloque.
El propietario conserva el cierre del bloque y la autorización de su único commit.

Gates técnicos ejecutados: TypeScript y build frontend PASS; ESLint PASS (0 errores,
37 advertencias existentes, sin ampliación de alcance); checks focales i18n-keys,
design-system y documentation PASS; cálculo funcional **6/6 PASS** y `git diff --check`
PASS. Sin suite general ERP ni nueva auditoría de módulos. Gate final reproducible
del Dashboard: renderer oficial, test-curated-dashboard y test-functional-v1-ui;
se conservan las once tarjetas, CSS, conexiones, rutas y breadcrumbs.

Gate HTTP focal reproducible desde la raíz:
`dotnet test backend/src/ERP.API.Tests/ERP.API.Tests.csproj --no-restore --filter FullyQualifiedName~InternalCapabilitiesHttpTests`.
Frontend desde `frontend/`: `npx.cmd vitest run src/modules/dashboard/pages/DashboardPage.test.tsx
src/modules/configuracion/empresa/sections/CompanyProfileSettingsSection.test.tsx
src/components/zh/ZHDataTable.test.tsx src/components/zh/ZHModal.test.tsx
src/components/zh/InternalCapabilities.visual.test.tsx` (el visual requiere acceso a Google Fonts).

## V1-INTERNAL-CLOSE-01 — bloque interno 1 — READY FOR REVIEW (2026-11-04)

> **Marca 2026-11-26 — RESUELTO:** los pendientes de capacidades V1 de este bloque quedaron cubiertos por las
> aprobaciones registradas (indicador funcional 75/75). No acredita producción.

> Evidencia del ciclo anterior preservada. Estado posterior de sus seis pendientes:
> [bloque acumulado](#v1-internal-solutions-01--bloque-acumulado--ready-for-review-2026-11-04).

Alcance exclusivo: Companies-01, Dashboard-01, Security-01, Session-01, Session-02 y
Navigation-01/02/03. Base: **CI #1084 SUCCESS comunicada por el propietario**, commit
`d42990d95f36df42ac0b81e10ce82d14080bf632`. No se descargaron sus TRX: el conector no
devolvió runs para el commit y gh local carece de autenticación. Se reutiliza esa base
declarada, con correspondencia de clases en el [inventario CI](tools/ci/backend-test-groups.json)
y el [workflow](.github/workflows/backend-ci.yml), cuyo reporte verifica cobertura y
rechaza resultados fallidos/omitidos. No se atribuyen nuevas ejecuciones backend.
R1–R4 conservan sus alcances; no se repitieron ni se usaron para aprobar estas capacidades.

Cierres acreditados conforme a la autorización de esta tarea (implementación completa
+ PASS del alcance, sin aceptación duplicada; no cierre global de módulos):

- **KPIs reales del ERP [V1-APPROVED:Dashboard-01].** KEEP. La brecha era no haber
  conciliado las pruebas existentes: `DashboardKpiReaderTests` (grupo infrastructure-02)
  cubre PostgreSQL real: ceros, ventas del mes/año, exclusión de anuladas, CxC/CxP
  pendientes/vencidas, stock bajo/sin stock sin duplicar bodegas y aislamiento de CxP
  entre empresas. `GetDashboardKpisQueryHandlerTests` (application) cubre fecha operativa
  y AsOf explícito. Focal nueva: `DashboardPage.test.tsx` PASS, presentación de montos,
  conteos y cambio de precisión. No equivale a certificar producción ni todo el Dashboard.
- **Sesión operativa y preferencias [V1-APPROVED:Session-02].** KEEP. Cobertura existente
  CI: `LoginHandlerTests` (DirectToDefault, AskBranch, ausencia de preferencias y sucursal
  no autorizada), `CompanyUserPreferencesTests`, `CreateAuthenticatedSessionTests`,
  handlers de contexto/cambio de sucursal; PostgreSQL real en
  `CreateAuthenticatedSessionIntegrationTests` (enlace refresh/sesión y login concurrente),
  `UserSessionAndCompanyUserBranchRepositoryTests` (empresa/sucursal/terminal, autorización
  y unicidad), `CompanyUserPreferencesRepositoryTests` (persistencia, AskBranch, unicidad
  y aislamiento), más `SessionContextCompanyBranchIsolationHttpTests` (api).
  Brecha UI cubierta focalmente: `SessionBootstrap.test.tsx`, `CompanySelectPage.test.tsx`,
  `BranchSelectorModal.test.tsx` y `useBranchGate.test.ts` PASS; selección, contexto en carga,
  error/reintento y bloqueo hasta resolver contexto/política. No se recrearon datos persistidos.

Pendientes, sin autorización de implementación:

| Capacidad | Clasificación y brecha exacta restante |
|---|---|
| Companies-01 | FALTA de validación: el 15/15 de componentes no verifica guardar/reabrir perfil completo, branding y datos fiscales; R21/R22 conserva la comprobación con resoluciones reales en celcer pendiente. No se usaron datos fiscales inventados ni se cambiaron empresas. |
| Security-01 | FALTA de validación: SEC-03..06 y la focal de SecuritySettings (PASS) no enlazan alta de usuario → membership → sucursales/preferencias → perfil/permisos → acceso efectivo del usuario. No existe en la evidencia revisada un PASS integrado de ese recorrido completo. |
| Session-01 | FALTA de validación integrada: CI cubre login/JWT, contrato cookie y RefreshTokenService con repositorio fake; falta acreditar login HTTP → JWT utilizable → rotación persistida → reutilización/revocación de familia en PostgreSQL real. No se presentó el fake como prueba de persistencia ni se consumieron credenciales. |
| Navigation-01 | FALTA de validación integrada: navigationAccess y launcherHierarchy PASS prueban destinos anidados, rutas ausentes/fail-closed, jerarquía y favoritos; falta el recorrido del menú real generado por permisos para dos perfiles y acceso/denegación correspondientes. El árbol simulado no acredita el filtrado backend. |
| Navigation-02 | FALTA de validación visual: los PASS de componentes no acreditan el conjunto ZH/tablas compactas con fuentes e iconos reales cargados; se conserva la limitación visual registrada. No se ejecutó otra suite general ni se alteró el diseño. |
| Navigation-03 | BUG REAL reproducido: con locale activo `en`, DashboardPage conserva «Ventas del mes», «Cuentas por cobrar/pagar», «vencido», «sin stock» y «Resumen Anual» en español. El check i18n-keys PASS y lazyLocale PASS solo acreditan claves/carga, no traducción de literales JSX. |

Validación nueva: PASS en los archivos Vitest focales de DashboardPage, SessionBootstrap,
CompanySelectPage, navigationAccess, launcherHierarchy y lazyLocale, y de
BranchSelectorModal/useBranchGate.
Navigation-03: **1/1 FAIL esperado** en prueba temporal sobre el mismo fixture de
DashboardPage, `ensureLocaleLoaded("en")` + storageKey=`en`; verificado locale=`en`, falla
`expect(text).not.toContain("Ventas del mes")`. Fixture temporal retirado tras reproducir;
código funcional intacto. Sin E2E contra datos reales, cambios de BD ni suites generales.

Resultado: **53/70 V1 (75.71 %); Core 34/43 (79.07 %)**. Los dos cierres son internos,
fuera del denominador Core. Matriz y derivados actualizados únicamente por ellos;
diagrama y navegación del ProgressDashboard preservados. Sin staging, commit ni push.

Gates focales PASS: cálculo 6/6 (expectativas actualizadas a 53 y fixture sintético de
aprobación independiente del cierre real), regeneración oficial, composición curada,
Chromium (21 rutas de módulos, Web/Core, evidencias, breadcrumbs, once nodos y hashes
de estructura/CSS protegidos), documentation y `git diff --check`. GO para un único
commit documental/de evidencia con sus derivados y ajuste de expectativas del cálculo;
no acredita cierre de las seis pendientes ni GO de producción.

## V1-EVIDENCE-CLOSE-01 — cierre por evidencia PASS + corrección CI #1083 — READY FOR REVIEW (2026-11-04)

> **Marca 2026-11-26 — RESUELTO:** los pendientes de capacidades V1 de este bloque quedaron cubiertos por las
> aprobaciones registradas (indicador funcional 75/75). No acredita producción.

**BUG REAL CI #1083:** `ratchet.test.mjs` (Architecture guardrails) fallaba porque
[Caso #20](#caso-20--closed-integral-por-aprobación-del-propietario-2026-11-03) enlazaba
como Markdown tres `.trx` de `.local/caso20-results/`, no versionados. Ahora son rutas de
evidencia local en texto; contenido y resultados históricos intactos. Guardrail sin cambios.

**Cierres V1 autorizados por el propietario en esta tarea**, con el criterio implementación
completa + PASS que cubre el alcance + sin requisitos ni bloqueos pendientes (sin exigir una
aceptación duplicada; no reabre módulos CLOSED/FROZEN):

- Pausa total de emisión por empresa y reanudación explícita [V1-APPROVED:ElectronicDocuments-05]:
  [SRI-TOGGLE-02](#sri-toggle-02--emisión-electrónica-habilitable-por-empresa--ready-for-review-2026-11-02),
  -04, [-06](#sri-toggle-06--pausa-total-de-la-emisión-electrónica-por-empresa--ready-for-review-2026-11-02)
  y [-07](#sri-toggle-07--pausa-total-sin-excepciones-y-corte-garantizado--ready-for-review-2026-11-02),
  con el gate [SRI-TOGGLE-08](#sri-toggle-08--gate-final-de-sri-toggle-0607--pass-agente-listo-para-gate-del-propietario-2026-11-02):
  PostgreSQL 300/300, Architecture 145/145 (incl. `SriAccessEmissionSwitchBoundaryTests`),
  Application 1242/1242, API 186/186, `architecture:check` 140/140; C-03 publicado en
  [CI #1065](#ci-fix-sri-01--c-03-corregido--closed-2026-11-03) SUCCESS. Los fallos Vitest
  conservados son deuda de Compras, fuera de este alcance.
- Salud técnica SRI centralizada [V1-APPROVED:ElectronicDocuments-06]:
  [entrada](#salud-técnica-sri-centralizada--ready-for-review-2026-11-01) con Application
  36/36, decoradores 17/17, API aislamiento 8/8, Architecture 143/143 y frontend focal
  (Ventas, Configuración, NC, Retenciones, Monitor, store, componente). Sus límites
  declarados (estado por proceso, ConsultaComprobante no observada) son de diseño, no requisitos abiertos.

Las otras 19 siguen pendientes por evidencia parcial o bloqueo; motivo por capacidad en
[functional-v1-source.json](docs/ProgressDashboard/data/functional-v1-source.json).
Resultado: 51/70 capacidades V1 (72.86 %); Core 34/43 (79.07 %). Focales: `ratchet.test.mjs`,
`functional-v1.test.mjs`, regeneración del Dashboard y `git diff --check`. Sin SRI real,
suites generales, staging, commit ni push.

## DASHBOARD-V1-FINAL — READY FOR REVIEW (2026-11-04)

> **Marca 2026-11-26 — SUPERADO:** por las regeneraciones posteriores del Dashboard; el avance funcional vigente es
> 75/75.

BUG REAL: el dibujo no calculaba avance funcional verificable. KEEP: las once tarjetas,
CSS, posiciones, flechas, conexiones, navegación y detalle existentes; sin código ERP.
FALTA cubierta: registro único de capacidades de FEATURES y del inventario existente,
conciliado con aprobaciones por alcance en este documento y evidencias previas.
Futuro y preparación de producción excluidos. La falta de aceptación no se presenta
como código faltante ni se reabren módulos CLOSED. Este bloque supera la solución
provisional de etiquetas de DASHBOARD-FIX-02 sin modificar sus evidencias históricas.

Generador y dataset funcional integrados en ambos orquestadores y en cada render rápido.
Contrato: [DASHBOARD-CONTRACT](docs/ProgressDashboard/DASHBOARD-CONTRACT.md#dashboard-v1-final--contrato-vigente-del-avance-funcional).
Resultado de esta revisión: 49/70 capacidades V1 aprobadas (70 %); Core 32/43 (74.42 %).
21 sin aprobación: 19 implementadas sin aceptación, una bloqueada (#32) y una capacidad
de carga inicial pendiente de implementación/aceptación. No acredita producción,
nuevos cierres funcionales ni ejecución de suites ERP.

Pruebas focales del agente: cálculo 6/6 PASS (duplicados, denominadores, cambio de
aprobación, exclusiones y fallo ante catálogo/evidencia inválidos); navegador Chromium
PASS para 21 módulos, Web/Core, evidencias, hash routes y breadcrumbs; estructura de
once nodos/CSS protegidos y posiciones preservadas; composición curada y documentation
PASS; git diff --check PASS. Sin suites generales, staging, commit ni push.
Gate del propietario pendiente; no CLOSED. Desde la raíz:

~~~powershell
node --test tools/dashboard/functional-v1.test.mjs
powershell -NoProfile -ExecutionPolicy Bypass -File tools/dashboard/render-dashboard.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File tools/dashboard/test-curated-dashboard.ps1
node tools/dashboard/test-functional-v1-ui.mjs
node tools/architecture/run-all.mjs --only documentation
git diff --check
~~~


## DASHBOARD-FIX-02 - READY FOR REVIEW (2026-11-04)

> **Marca 2026-11-26 — SUPERADO:** por las regeneraciones posteriores del Dashboard.

BUG REAL documental: Web ERP, Servicios Core y sus fichas mostraban porcentajes
manuales historicos sin formula verificable. Sustituidos por CLOSED o PENDIENTE
segun el alcance acreditado aqui y en FEATURES.md; sin declarar cierres globales
a partir de R3/R4 focales. Evidencia enlazada desde las fichas; diseno y navegacion
conservados. KEEP: datasets y metricas automaticas, referencias historicas y
cambios previos de la plantilla. Sin cambios de codigo ERP.

Renderer oficial, composicion curada, sintaxis JavaScript, render focal Web/Core,
enlaces de evidencia, check documentation y git diff --check PASS agente.
Sin suites generales, staging, commit ni push. Gate del propietario pendiente;
no CLOSED. Comandos desde raiz:

~~~powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools/dashboard/test-curated-dashboard.ps1
node tools/architecture/run-all.mjs --only documentation
git diff --check
~~~

## DOC-GOVERNANCE-CONSOLIDATION — READY FOR REVIEW (2026-11-04)

BUG REAL documental: entradas Cursor/Copilot y catálogo PR con jerarquías paralelas,
requisitos SaaS/i18n obsoletos, enlaces con mayúsculas incorrectas y procedimientos
alternativos de reset/validación. Consolidación bajo CLAUDE.md; entradas Codex y Claude
separadas, con las mismas lecturas. Detalles únicos de adaptadores y Carga Inicial
trasladados a las SSOT existentes; no cambia el comportamiento del ERP.
KEEP: documentos con consumidores y evidencia histórica; ninguno eliminado.
FALTA cubierta: el runner de arquitectura incorpora enlaces/anclas y referencias
estructurales de autoridad; el analizador del dashboard no ofrecía ese gate.
DEBT: la coherencia semántica de negocio requiere revisión humana; no se automatiza
mediante heurísticas ni se reabren módulos CLOSED/FROZEN.

Validación focal agente: check documentation PASS; pruebas del control, ratchet e
integridad grandfather 31/31 PASS. Sin suites generales, BD ni migraciones.
Revisión final del diff y git diff --check PASS. Gate reproducible del propietario:

```powershell
node tools/architecture/run-all.mjs --only documentation
node --test tools/architecture/ratchet.test.mjs tools/architecture/check-grandfather-integrity.test.mjs
git diff --check
```

Sin staging, commit ni push; gate del propietario pendiente, no CLOSED.

## CUSTOMER-SALES-SETTINGS-UX-FIX-01 — READY FOR REVIEW (2026-11-03)

> **Marca 2026-11-26 — SUPERADO:** el modal fue retirado por BP-CONSOLIDATION-01 (CLOSED); las condiciones de
> ventas se administran en la ficha del cliente. No se registra aceptación de la interfaz original.

BUG REAL: `saveSettings()` iniciaba `openSettings()` sin esperarlo; su respuesta
restablecía el modal después del cierre. Eliminada esa recarga automática;
confirmación de éxito y cierre tras guardar, error visible sin cerrar y bloqueo
de cierre/envíos duplicados durante la solicitud. Reapertura manual conserva el GET.
Sin backend, endpoints, reglas de crédito ni cambios de condiciones de pago.

Vitest focal agente: 12/12 PASS (4 nuevas). Antes del fix, 2 regresiones fallaron
por el GET adicional. APIs simuladas para comprobar el ciclo de vida de la UI;
no acredita persistencia PostgreSQL ni smoke manual. Gate del propietario pendiente;
no CLOSED. Lint PASS (0 errores, 37 warnings ajenos al cambio); TypeScript y build
PASS (advertencias de chunks y fullLogout existentes). Architecture:check PASS
(140/140, 0 violaciones nuevas); git diff --check PASS. Sin staging, commit, push ni despliegue.

## SEC-A01 — límites de intentos de login — IMPLEMENTACIÓN V1 CLOSED / DESPLIEGUE: VERIFICACIONES PENDIENTES (2026-11-03)

Estado (conciliación documental 2026-11-09): **desarrollo de SEC-A01 terminado** (implementación
V1 CLOSED, CI #1071 y #1072 SUCCESS); **pendientes solo las comprobaciones de configuración en el
servidor productivo**, listadas al final. Despliegue: PRODUCCIÓN NO-GO solo hasta completar esas
comprobaciones de entorno. No reabren la implementación ni retiran controles.

`login` y `global-login` con admisión previa al handler: reserva atómica K1 cuenta+IP (5/15 min),
K2 IP (desactivado) y K3 cuenta (30/15 min), concurrencia por instancia configurable, 429
`RATE_LIMITED` y 503 `LOGIN_THROTTLE_UNAVAILABLE` (Redis configurado e inaccesible, o sin Redis
fuera de Development/Testing). `X-Forwarded-For` solo desde proxies declarados (lista vacía).
Handlers, BCrypt, JWT, refresh, sesiones, permisos y frontend sin cambios.
Contrato: [Seguridad — Límites de intentos de login](docs/architecture/security.md#límites-de-intentos-de-login-sec-a01--implementación-v1-closed--verificaciones-de-despliegue-pendientes).

PASS agente (focales): Infrastructure 22/22 (reserva en memoria, throttle de login, regresión
`TryAcquireAsync`) y 9/9 Redis vía Testcontainers; API 233/233 (contrato 429/503, proxies
confiables, AuthController, cookie de refresh, matriz de errores); arquitectura 10/10 (controllers,
contrato de respuestas, superficie de auth); HTTP real de login 1/1. Sin suite completa.
Corrección CI #1070 (guardrail temporal: instante como `DateTime` UTC, no `DateTimeOffset`):
guardrail 1/1, Infrastructure 22/22 y Redis 9/9.
Publicado por el propietario: implementación `dc239ebc3573b8508e878cbd7603af986a37b4ae` y
corrección `db87df627d8de52cdc96248edfd69f157038c477`;
[CI #1071](https://github.com/szhinin89/erp-saas/actions/runs/41737883781) SUCCESS (19 jobs
success, 0 fallidos; despliegue Azure omitido; backend architecture/API/infrastructure, frontend e
identity guardrails PASS). Cierre de la implementación aprobado expresamente por el propietario.
Cierre documental publicado en `9cb872adac3cd82992c52ba76387c69b969cb3e5`;
[CI #1072](https://github.com/szhinin89/erp-saas/actions/runs/41743143238) SUCCESS
(ejecución `41743143238`: 19 jobs exitosos, 0 fallidos y 1 omitido: Deploy — Azure Web App).
No acredita despliegue ni ERP V1 listo para producción.

**SEC-A01-INFRA-01 (2026-11-13) — código y configuración preparados, sin desplegar** (aprobado por el
propietario; publicado, CI #1189 SUCCESS). Hallazgo: solo se procesaba `X-Forwarded-For`; con TLS terminado
en el proxy, `Request.IsHttps` quedaba falso (cookie de refresh sin `Secure`, `UseHttpsRedirection`
sobre HTTP interno). `TrustedProxyForwardedHeaders` ahora procesa `X-Forwarded-For` **y**
`X-Forwarded-Proto` solo desde `KnownProxies`/`KnownNetworks` explícitos (`ForwardLimit=1`, sin
loopback implícito, entradas vacías ignoradas = sin proxies). El middleware ya corre antes de HTTPS,
autenticación y rate limiting (`Program.cs`). `compose.app.yml` y `.env.app.example` parametrizan
`ForwardedHeaders__*`, `LoginThrottle__*` (valores aprobados: K1 5/15 min, K2 0, K3 30/15 min),
`Redis__Required` y `AllowedHosts` (`ALLOWED_HOSTS` obligatorio, sin comodín). BCrypt (costo 12), JWT,
sesiones y reglas de auth sin cambios.
PASS agente (focales): `TrustedProxyForwardedHeadersTests` 16 (IsHttps, cookie `Secure`, sin bucle
de redirección, origen no confiable no falsifica esquema ni IP, un salto, For existente) y, junto a
`AuthLoginThrottleContractTests`/`AuthRefreshCookieContractTests`, 55/55; Architecture.Tests 145/145;
`architecture:check` 0 violaciones nuevas; guardrail oficial OK; `docker compose config` válido y
variables resueltas (falla sin `ALLOWED_HOSTS`). No acredita despliegue ni validación en producción.

**Verificaciones de configuración pendientes del despliegue** (servidor productivo; el despliegue a
producción no procede hasta completarlas; no son desarrollo pendiente):
- Verificar la IP real del cliente detrás del proxy y declarar `FORWARDED_KNOWN_PROXY`/
  `FORWARDED_KNOWN_NETWORK` reales (el código ya está preparado); K2 por IP sigue desactivado hasta
  entonces. Definir `ALLOWED_HOSTS` con el dominio real y TLS público.
- Obligaciones de exposición: HTTPS público, API/BD sin exposición directa innecesaria, Redis sin
  puerto público, `/metrics` inaccesible públicamente (regla del proxy) — ver
  [runbook](docs/deployment/README.md#límites-de-login-sec-a01).
- Verificar Redis disponible en el entorno de despliegue y el número real de instancias API
  (`Redis:Required` acorde).
- Medir `t_bcrypt` en el hardware real y validar los parámetros definitivos de concurrencia, cola
  y límites (los actuales son candidatos).
- Evaluar el riesgo residual de bloqueo temporal dirigido contra cuentas (K3, sin cookie de
  dispositivo).
- Validar en el entorno de despliegue los aspectos sin evidencia (proxy, HTTPS/
  `X-Forwarded-Proto`, mensajes 429/503 en la pantalla de login).

## AUTH-INTERCEPTOR-FIX-01 — corrección focal — CLOSED (2026-11-03)

BUG REAL reproducido antes del fix: 401 de `global-login` y `complete-password-reset`
activaban refresh automático; las dos regresiones nuevas fallaron (15/17 PASS).
Añadidas ambas rutas a la lista pública existente, sin cambiar el interceptor ni backend.
Contrato: [Seguridad — Refresh rotation](docs/architecture/security.md#refresh-rotation).
Sin rate limiting SEC-A01 ni cambios en sesiones/permisos. No declara SEC-A01 CLOSED.

PASS agente: Vitest focal 39/39 (política, interceptor, gestor de refresh, reautenticación
y flujos públicos), TypeScript (`tsc -b`, incluido en build), lint (0 errores, 37 warnings
en archivos no modificados), build y architecture:check (140/140 pruebas, gate con 0
violaciones nuevas), `git diff --check`. Build conserva advertencias de chunk y de import
dinámico de fullLogout; sin cambios para resolverlas. No acredita despliegue.
Publicado por el propietario en `bdd2f8915291901a6ef93369dfee40ba04812dc4`;
[CI #1067](https://github.com/szhinin89/erp-saas/actions/runs/41645351527) SUCCESS
(19 jobs success; despliegue Azure omitido). El CI cubre lint, `tsc -b`/build y
`architecture:check`, no Vitest. Gate focal del propietario: Vitest 39/39 PASS en los cinco
archivos (primer comando); lint, TypeScript, build y arquitectura acreditados por CI #1067.
Cierre aprobado expresamente por el propietario. Gate del propietario desde `frontend/`:

```powershell
node node_modules/vitest/vitest.mjs run src/modules/lib/api.test.ts src/modules/lib/authRefreshPolicy.test.ts src/lib/session/authRefreshManager.test.ts src/lib/session/reauthenticate.test.ts src/modules/auth/api/authPublicFlows.test.ts --no-file-parallelism --maxWorkers=1 --no-cache
npx.cmd tsc -b
npm.cmd run lint
npm.cmd run build
npm.cmd run architecture:check
git diff --check
```

## DOC-CLEANUP-COMPRAS-01 — Compras V1 aprobado y CLOSED (2026-11-03)

El propietario confirma Compras V1 aprobado y **CLOSED** en esta tarea. Este es el
estado vigente del módulo y prevalece sobre los registros anteriores READY FOR REVIEW,
PENDING, pendientes de validación o «no CLOSED» de Compras. Esos registros conservan
el estado y la evidencia de su fecha; no representan trabajo funcional abierto.
No reauditar ni rediseñar salvo BUG REAL directamente relacionado.

Conciliación 2026-11-26: este cierre no cubre entregas posteriores. Siguen pendientes y separados: la validación
de «Nueva compra» con API real, sesión autenticada y XML real
([rediseño](#purchases-new-tab-redesign-01--compras-v1-rediseño-visual-aprobado-de-nueva-compra-y-extracción-de-componentes--publicado-en-04619c611-ci-1209-success-validación-con-api-real-y-xml-real-pendiente-2026-11-15);
la aprobación de su diseño no acredita esa aceptación), el gate visual de
[PURCHASE-RETENTION-ENVIRONMENT-01](#purchase-retention-environment-01--ready-for-review-2026-11-04) y los pendientes
de Compras de la [cola](docs/agent/WORK_QUEUE.md). La incidencia `Test8_D` (`OriginFinalized`) sigue con causa raíz
NO CONFIRMADA.

Conciliación documental:

- **BUG REAL documental:** retirados de WORK_QUEUE los plazos XML/cuotas y las promociones
  DISURGAL al 100 %, incluidos en el módulo aprobado. La aceptación específica ya registrada
  de DISURGAL y ALPINA se conserva; la confirmación global no inventa gates focales,
  aceptación visual específica, CI, commits ni ejecuciones adicionales.
- **KEEP:** evidencia de detalle compacto, XML V1, identidad de líneas repetidas,
  fixtures XML, distribución de costos, NC y cierres R2/CxP. Sus límites y resultados
  históricos permanecen; sus pendientes funcionales de Compras quedan superados por
  el cierre global, sin extenderlo a SRI, otros módulos o ampliaciones FUTURE.
- **DEBT:** los fallos deterministas de Vitest de Compras registrados en plazos XML y
  SRI-TOGGLE-08 (5 en `purchaseLinePresentation.test.ts`, 1 en `PurchaseFormFeedback.test.tsx`)
  son expectativas obsoletas frente a decisiones ya aprobadas (importes fiscales XML
  conservados, `a55057a9c`; detalle contraído, 2026-10-29); no indican defecto funcional ni
  reabren Compras. Su actualización forma parte del gate B-02 de lanzamiento. Se conserva el
  intermitente bajo carga, que pasa aislado. No se corrigieron ni se declaran PASS.
  Resuelto después en [B-02](#b-02--pruebas-obsoletas-de-compras-actualizadas--closed-2026-11-06).
- **FALTA:** procedencia estructurada XML/default/manual y ampliaciones no operativas
  siguen fuera del alcance implementado; no se convierten en obligaciones V1.

Solo documentación y derivados del Dashboard, cuyas métricas no son autoridad de cierre.
Sin nuevas pruebas funcionales, BD ni validación SRI. El cierre confirmado no acredita
un despliegue. Las tareas abiertas de otros ámbitos conservan su estado.
Verificación documental: `run-dashboard-final.ps1` completo, terminado con
`Dashboard completed successfully`; `git diff --check` PASS. Sin staging, commit ni push.

## CI-FIX-SRI-01 — C-03 corregido — CLOSED (2026-11-03)

BUG REAL reproducido en `d81e2adbf`: dos techos excedidos y una excepción obsoleta.
Extracción focal de diagnóstico del certificado, análisis/cotejo de NC y composición de respuesta de descarga.
`Handle`: ValidateSriConfiguration 180 → 103; DownloadPurchaseReceptionXml 192 → 131;
UpdateOperationalPreferences 80 (sin cambiar código). Retiradas las tres excepciones C-03;
sin elevar límites ni cambiar contratos, pausa SRI, XML/XAdES/SOAP, BD o secuenciales.
PASS agente: Application focal 32/32, frontera SRI Architecture 2/2, fixtures C-03/integridad 59/59,
PostgreSQL real 26/26 (interruptor/locks/scope y repositorio de recepción), check-handler-size,
integridad grandfather y `git diff --check`. Sin llamadas reales al SRI.
Publicado por el propietario en `8d4301fb32f73926a4b209014fd62f11e66f3139`;
[CI #1065](https://github.com/szhinin89/erp-saas/actions/runs/41626052962) SUCCESS
(19 jobs success; despliegue Azure omitido), con handler-size, integridad grandfather y
grupos backend. El propietario acepta expresamente CI #1065 como gate técnico y aprueba el
cierre. No acredita despliegue. Gate reproducible desde raíz:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools/quality/check-handler-size.ps1
node tools/architecture/check-grandfather-integrity.mjs
node --test tools/quality/check-handler-size.test.mjs tools/architecture/check-grandfather-integrity.test.mjs
dotnet test backend/src/ERP.Application.Tests/ERP.Application.Tests.csproj --no-restore --filter "FullyQualifiedName~ValidateSriConfigurationQueryHandlerTests|FullyQualifiedName~DownloadPurchaseReceptionXmlHandlerTests|FullyQualifiedName~UpdateOperationalPreferencesCommandHandlerTests"
dotnet test backend/src/ERP.Architecture.Tests/ERP.Architecture.Tests.csproj --no-restore --filter FullyQualifiedName~SriAccessEmissionSwitchBoundaryTests
dotnet test backend/src/ERP.Infrastructure.Tests/ERP.Infrastructure.Tests.csproj --no-restore --filter "FullyQualifiedName~ElectronicEmissionSwitchPostgreSqlTests|FullyQualifiedName~PurchaseReceptionDocumentRepositoryTests"
git diff --check
```

## SRI-TOGGLE-08 — gate final de SRI-TOGGLE-06/07 — PASS agente, listo para gate del propietario (2026-11-02)

> Conciliación 2026-11-26 — registro histórico: la capacidad ElectronicDocuments-05 (pausa de emisión) fue
> aprobada por el propietario el 2026-11-04 en [V1-EVIDENCE-CLOSE-01](#v1-evidence-close-01--cierre-por-evidencia-pass--corrección-ci-1083--ready-for-review-2026-11-04). El gate pendiente descrito abajo queda superado para esa
> capacidad; resultados y límites se conservan, sin acreditar producción ni SRI real.

PostgreSQL afectado 300/300 (interruptor, candidatos, recuperación y anulaciones de retenciones/gastos, reclamos,
SRI incierto, retransmisión corregida, decoradores y XML de proveedores). Architecture 145/145, `architecture:check`
140/140, `tsc -b` y `git diff --check` limpios. Sin cambios en XML, XAdES, firma, SOAP, migraciones, secuenciales ni
históricos (`docs/archive`, snapshots previos del Dashboard).
**Fallos de vitest de Compras — preexistentes, no regresión:** reproducidos en el commit base `fa1890bc4` (código
extraído con `git archive` en un directorio aislado, mismas dependencias) con resultado idéntico al árbol actual.
6 deterministas: 5 en `purchaseLinePresentation.test.ts` (PURCHASE-LINE-HEADER-EDIT-RECALCULATE-TAX-TOTAL-01: IVA/Total
de cabecera quedan en el snapshot XML, p. ej. IVA 6.13 en lugar de 15) y 1 en `PurchaseFormFeedback.test.tsx`
(equivalencia en unidad base). El 7.º es intermitente bajo carga y cambia de archivo entre corridas
(`ResolvePendingProductsModal.flows` en la base, `ProductPicker` en el árbol actual); ambos pasan 3/3 aislados en los
dos árboles. Ningún archivo involucrado difiere de la base. Quedan como deuda del módulo Compras (CLOSED), fuera de
este alcance; no se corrigieron. Los 6 deterministas se resolvieron después en
[B-02](#b-02--pruebas-obsoletas-de-compras-actualizadas--closed-2026-11-06).

## SRI-TOGGLE-07 — pausa total sin excepciones y corte garantizado — READY FOR REVIEW (2026-11-02)

> Conciliación 2026-11-26 — registro histórico: la capacidad ElectronicDocuments-05 (pausa de emisión) fue
> aprobada por el propietario el 2026-11-04 en [V1-EVIDENCE-CLOSE-01](#v1-evidence-close-01--cierre-por-evidencia-pass--corrección-ci-1083--ready-for-review-2026-11-04). El gate pendiente descrito abajo queda superado para esa
> capacidad; resultados y límites se conservan, sin acreditar producción ni SRI real.

Con `electronic_documents.emission_enabled=false` tampoco se descarga XML de proveedores (422
`ELECTRONIC_DOCUMENT_EMISSION_DISABLED`, el comprobante sigue Importado), ni se verifica la vigencia de NC de proveedor
(reprocesamiento bloqueado fail-closed, sin suponer vigencia), ni se hace ping de diagnóstico (conectividad "no
verificada"). Garantía de corte: todo consumidor llama al SRI dentro de `IElectronicEmissionSwitch.EnterSriCallAsync`
(lock consultivo compartido de sesión por empresa, desde el control hasta el fin de la llamada); el cambio del
interruptor espera a las llamadas en curso y, confirmado el apagado, no inicia ninguna nueva. Inventario cerrado
sin excepciones (`SriAccessEmissionSwitchBoundaryTests`). UI: recepción de compras muestra la pausa y deshabilita la
consulta/descarga de XML. Contrato: [backend.md § Límites y finalización](docs/architecture/backend.md#límites-y-finalización),
[ADR-023 addendum SRI-TOGGLE-07](docs/decisions/ADR-023-electronic-documents-v1-closure.md). Sin migraciones,
XML/XAdES/firma/SOAP/secuenciales, SRI real, commit ni push. Pendiente gate del propietario.
PASS agente: Application 1242/1242 (ElectronicDocuments, Retentions, SalesReturn, ElectronicInvoicing, preferencias,
Purchase*), API 186/186 (job de reintentos, contrato de errores incl. download-xml pausado, ElectronicInvoicing,
OpenAPI, PurchaseReturnEndToEnd incl. reprocesamiento con interruptor real, recepción), Architecture 145/145,
Infrastructure PostgreSQL 299/300 + rerun 6/6 del test de 04 adaptado al nuevo contrato; frontend `tsc -b`, lint
(0 errores), build, `architecture:check` 140/140, vitest focal 722/729 (fallos preexistentes, ver SRI-TOGGLE-08).
Dashboard regenerado.

## SRI-TOGGLE-06 — pausa total de la emisión electrónica por empresa — READY FOR REVIEW (2026-11-02)

> Conciliación 2026-11-26 — registro histórico: la capacidad ElectronicDocuments-05 (pausa de emisión) fue
> aprobada por el propietario el 2026-11-04 en [V1-EVIDENCE-CLOSE-01](#v1-evidence-close-01--cierre-por-evidencia-pass--corrección-ci-1083--ready-for-review-2026-11-04). El gate pendiente descrito abajo queda superado para esa
> capacidad; resultados y límites se conservan, sin acreditar producción ni SRI real.

`electronic_documents.emission_enabled` en OFF bloquea toda llamada al SRI sobre comprobantes propios de la empresa:
transmisiones, reintentos, consultas de autorización manuales y automáticas, historial R12, retransmisiones,
ConsultaComprobante (anulaciones de retención) y los jobs (reintentos y polling de anulaciones filtran en SQL en todo
estado). Conserva datos, estados, secuenciales, auditoría, lectura local y operaciones comerciales; sin DeadLetter
por exhaución mientras está pausada. ON restablece funciones, pero los procesos automáticos no retoman pendientes
anteriores a la última habilitación (transmisión ni consulta): requieren acción explícita. UI: aviso de pausa y
acciones SRI deshabilitadas en Monitor y anulación. Inventario de rutas SRI verificado por reflexión
(`SriAccessEmissionSwitchBoundaryTests`); fuera del alcance: XML/NC de proveedores. Contrato:
[backend.md § Límites y finalización](docs/architecture/backend.md#límites-y-finalización),
[ADR-023 addendum SRI-TOGGLE-06](docs/decisions/ADR-023-electronic-documents-v1-closure.md). Sin migraciones,
XML/XAdES/firma/SOAP/secuenciales, SRI real, commit ni push. Pendiente gate del propietario.
PASS agente: Application 617/617 (ElectronicDocuments, Retentions, SalesReturn, estado, preferencias), API 131/131
(job de reintentos PostgreSQL, contrato de errores, ElectronicInvoicing, OpenAPI), Architecture 18/18 (incl.
`SriAccessEmissionSwitchBoundaryTests`), Infrastructure PostgreSQL 258/259 + rerun del interruptor 15/15 (el único
fallo era la siembra de un test nuevo, corregida); frontend `tsc -b`, lint, vitest focal 72/72, build,
`architecture:check` 140/140; Dashboard regenerado.

## SRI-TOGGLE-04 — reanudación automática solo con actividad posterior a la habilitación — READY FOR REVIEW (2026-11-02)

> Conciliación 2026-11-26 — registro histórico: la capacidad ElectronicDocuments-05 (pausa de emisión) fue
> aprobada por el propietario el 2026-11-04 en [V1-EVIDENCE-CLOSE-01](#v1-evidence-close-01--cierre-por-evidencia-pass--corrección-ci-1083--ready-for-review-2026-11-04). El gate pendiente descrito abajo queda superado para esa
> capacidad; resultados y límites se conservan, sin acreditar producción ni SRI real.

Cierra sin migración las ventanas de Retenciones y de la recuperación de Ventas, incluida la re-habilitación entre
precheck e INSERT del Draft; sustituye los parches de SRI-TOGGLE-03. La decisión automática usa el último intento o el
instante persistido del origen (`UpdatedAt` de autorización/emisión), nunca la creación del comprobante; lecturas y
cambios del interruptor se serializan con lock consultivo por empresa (exclusivo antes de fechar el registro auditado).
Contrato: [backend.md § Límites y finalización](docs/architecture/backend.md#límites-y-finalización),
[ADR-023 addendum SRI-TOGGLE-02/03/04](docs/decisions/ADR-023-electronic-documents-v1-closure.md). Sin migraciones,
XML/XAdES/SOAP/secuencias, SRI real, commit ni push. Pendiente gate del propietario.

## SRI-TOGGLE-02 — emisión electrónica habilitable por empresa — READY FOR REVIEW (2026-11-02)

> Conciliación 2026-11-26 — registro histórico: la capacidad ElectronicDocuments-05 (pausa de emisión) fue
> aprobada por el propietario el 2026-11-04 en [V1-EVIDENCE-CLOSE-01](#v1-evidence-close-01--cierre-por-evidencia-pass--corrección-ci-1083--ready-for-review-2026-11-04). El gate pendiente descrito abajo queda superado para esa
> capacidad; resultados y límites se conservan, sin acreditar producción ni SRI real.

FALTA implementada con intervención FROZEN autorizada y limitada al control: `electronic_documents.emission_enabled`
(org_settings, scope Company, auditado, **ausente = deshabilitada**) en Preferencias operativas
(`settings.operations.configure`). `ElectronicDocumentIssuer` consulta `IElectronicEmissionSwitch` antes de toda
transmisión nueva (pipeline Draft/Failed, reclamo de envío y de retransmisión con `FOR SHARE`, reactivación de
DeadLetter) y responde `ELECTRONIC_DOCUMENT_EMISSION_DISABLED` (422) sin escribir. Consultas de autorización,
conciliación y operaciones comerciales siguen. Al rehabilitar, los pendientes solo se reanudan explícitamente:
los jobs (reintentos, recuperación Sales/Retentions) excluyen actividad anterior a la habilitación. Banner `Disabled`.
Contrato: [backend.md § Límites y finalización](docs/architecture/backend.md#límites-y-finalización),
[ADR-023 addendum SRI-TOGGLE-02](docs/decisions/ADR-023-electronic-documents-v1-closure.md).
PASS agente: Application 124/124 (issuer, retransmisión, estado, preferencias, política), Domain 169/169
(configuración/ED), API 136/136 (contrato de errores, snapshots, job de reintentos PostgreSQL, ElectronicInvoicing),
Architecture 87/87 (filtro), Infrastructure PostgreSQL 209/209 (interruptor, candidatos, recuperación, reclamos,
retenciones); frontend `tsc -b`, lint (0 errores), vitest focal 523/523, build, `architecture:check` PASS.
**Impacto de despliegue:** toda empresa deja de transmitir al SRI hasta habilitar el interruptor.
Sin migraciones, cambios XML/XAdES/SOAP/secuencias/estados, SRI real, staging, commit ni push. Pendiente gate del propietario.

## RESP-01 — código SRI 45 por colisión de secuencial — READY FOR REVIEW (2026-11-02)

BUG demostrado (logs 2026-10-31): `[45] SECUENCIAL REGISTRADO` se trataba como "ya existe" y las facturas 001/002
(secuencia reiniciada) quedaron en `Received` consultando una clave que el SRI nunca guardó. Ahora un 45 sin 43/70
en el primer envío → `Rejected` con el mensaje original, sin consulta. Conservan la consulta: retransmisión corregida
R12 (`TransmissionAttempt > 1`) y respuesta tras un POST incierto del mismo envío (reintento HTTP de `SriSoapClient`,
`SriReceptionResult.PrecededByUncertainPost`). Contrato: [backend.md § Caso #32](docs/architecture/backend.md),
[ADR-023 addendum 2026-11-02](docs/decisions/ADR-023-electronic-documents-v1-closure.md).
PASS agente: Application 91/91 (Reception, CorrectedRetransmission, IssuerRetry, RetransmissionPolicy,
ReceptionService), Infrastructure 48/48 (SriSoapClient, SriReceptionClient, decoradores), `architecture:check`.
Sin migraciones, BD, R12/R32 ni rutas de retransmisión nuevas; 001/002 históricas sin tocar (resolución operativa
pendiente). Sin commit. Pendiente gate del propietario.

Pendiente P0 aparte: facturas del 01/11/2026 (010–013) con SOAP Fault `GenericJDBCException` en Recepción de
Pruebas. XML, XSD, XAdES y SOAP verificados conformes; diagnóstico de bloqueo externo del SRI, pendiente prueba
discriminante autorizada por el propietario y reporte al SRI.

## Salud técnica SRI centralizada — READY FOR REVIEW (2026-11-01)

> Conciliación 2026-11-26 — registro histórico: la capacidad ElectronicDocuments-06 fue aprobada por el propietario
> el 2026-11-04 en [V1-EVIDENCE-CLOSE-01](#v1-evidence-close-01--cierre-por-evidencia-pass--corrección-ci-1083--ready-for-review-2026-11-04). La aprobación pendiente descrita abajo queda superada; las limitaciones se conservan.

FALTA implementada: estado técnico único de Recepción y Autorización SRI por ambiente (Disponible, Lento,
Intermitente, No disponible, Sin verificar), con motivo y última observación. Monitor en memoria por host+servicio
alimentado solo por decoradores de DI sobre los adaptadores existentes (resultado intacto, sin clave de acceso,
XML ni empresa); polling agotado con respuestas válidas = respuesta válida; un ping fallido nunca diagnostica caída.
Endpoint `GET /api/v1/electronic-invoicing/sri-health` (autenticado, empresa propia). Componente
`ZHSriServiceHealth` en Ventas (reemplaza el badge básico; ping y aviso al emitir se conservan), NC y Retenciones
(solo en tránsito al SRI), Monitor y Configuración SRI. Contrato:
[ELECTRONIC_ENVIRONMENT_BANNER.md § Salud técnica SRI](docs/frontend/ELECTRONIC_ENVIRONMENT_BANNER.md#salud-técnica-sri--monitor-central-zhsriservicehealth);
extensión registrada en [frozen-infrastructure.md](docs/architecture/frozen-infrastructure.md#electronicdocuments-v10-facturación-electrónica-sri).
PASS agente: Application 36/36 (monitor, handler, estado previo), Infrastructure decoradores 17/17, API
aislamiento 8/8, Architecture 143/143; frontend focal 205 + 119 + 15 + 14 (Ventas, Configuración, NC,
Retenciones, Monitor, Caja, store, componente), `tsc -b`, lint (0 errores), build, `architecture:check` 140/140.
Limitaciones: estado por proceso (reinicio o varias instancias → vistas independientes, "Sin verificar" al arrancar);
ConsultaComprobante no se observa; la consulta de decisiones fallida solo puede producir "Intermitente".
Sin migraciones, tablas, jobs, SOAP nuevo, cambios R11/R12/R32, staging, commit ni push. Pendiente gate del propietario.

Gate focal del propietario (PowerShell desde la raíz; Docker para la prueba API):
```powershell
dotnet test backend/src/ERP.Application.Tests/ERP.Application.Tests.csproj --no-restore --filter "FullyQualifiedName~SriServiceHealth|FullyQualifiedName~GetSriServiceHealthQueryHandlerTests|FullyQualifiedName~GetElectronicInvoicingStatusQueryHandlerTests" --verbosity quiet
dotnet test backend/src/ERP.Infrastructure.Tests/ERP.Infrastructure.Tests.csproj --no-restore --filter FullyQualifiedName~ObservedSriClientDecoratorTests --verbosity quiet
dotnet test backend/src/ERP.API.Tests/ERP.API.Tests.csproj --no-restore --filter FullyQualifiedName~CompanySettingsIsolationHttpTests --verbosity quiet
Push-Location frontend
npm.cmd run test:unit -- src/components/zh/ZHSriServiceHealth.test.tsx src/store/electronicInvoicingStatusStore.test.ts src/modules/sales/pages/SalesPage.sriConnectivity.test.tsx
npm.cmd run lint
npm.cmd run build
npm.cmd run architecture:check
Pop-Location
git diff --check
```

## Compras — plazos XML y cuotas — READY FOR REVIEW (2026-10-31)

> Registro histórico: estado vigente [Compras V1 CLOSED](#doc-cleanup-compras-01--compras-v1-aprobado-y-closed-2026-11-03).
> Los pendientes corresponden a su fecha; se conservan resultados y límites sin acreditar nuevos gates.

BUG REAL: plazo XML desconectado del formulario y default del proveedor omitido al cargar recepción.
Implementado: propuesta explícita para un pago con días enteros válidos (19/10 + 8 = 27/10),
default activo por empresa/proveedor como fallback, edición manual prioritaria, conservación al
guardar/reabrir, veto de Contado con vencimientos a crédito y cabecera alineada al último vencimiento.
KEEP: condición activa obligatoria, validación de cuotas, permisos y traslado del cronograma a CxP.
SSOT: [Compras § 2](docs/architecture/purchases.md#2-borrador). Sin interpretación de otras unidades
ni múltiples pagos; sin selección de catálogo por coincidencia de días.

PASS agente: Application focal 94/94 (propuesta XML, recepción, defaults y confirmación), frontend
focal 75/75 (cuotas, reapertura, formulario y retención), PostgreSQL 16 desechable 4/4 (27/10,
vencimiento manual 30/10, reapertura, CxP, rechazo de Contado y cuotas inconsistentes con rollback),
lint (0 errores; 37 advertencias existentes), build con TypeScript, `architecture:check` (140/140,
0 nuevas violaciones), `git diff --check`. Las pruebas PostgreSQL usan Testcontainers y el handler
real de confirmación; no usan bases persistentes ni SRI real.

Limitación de regresión ampliada: Compras frontend 587/594; reejecución aislada de los tres archivos
afectados 77/83 (el timeout del lote desaparece). Persisten 5 fallos en
`purchaseLinePresentation.test.ts` y 1 en `PurchaseFormFeedback.test.tsx`, con pruebas/lógica
correspondientes sin cambios en esta tarea. Fuera del alcance de plazos; no se investigaron ni
modificaron reglas de presentación, impuestos o importes. No se acredita suite general verde.
FALTA opcional: procedencia estructurada del vencimiento XML/default/manual requeriría persistencia
nueva; no implementada ni necesaria para el vencimiento operativo.

Archivos de implementación: `PurchaseDraftDto.cs`, `CreatePurchaseReceptionDraftHandler.cs`,
`PurchaseXmlPaymentTerms.cs`, `ConfirmPurchaseUseCases.cs`, `PurchaseInvoice.cs`,
`purchaseReceptionService.ts`, `usePurchasesPage.ts`, `PurchasesPage.tsx`.
Pruebas: `PurchaseXmlPaymentTermsTests.cs`, `PurchaseRetentionConfirmIntegrationTests.PaymentTerms.cs`,
`usePurchasesPage.draftRecovery.test.ts`, `PaymentScheduleSection.test.tsx`.
Documentación existente: esta entrada, `docs/architecture/purchases.md`, `docs/agent/WORK_QUEUE.md`.
Sin migraciones, tablas/columnas, bases persistentes, históricos confirmados, cambios en lógica de
inventario/contabilidad/fiscalidad, formas de pago SRI, redondeos, staging, commit ni push.
Pendiente gate focal y validación funcional del propietario; no CLOSED.

Gate del propietario desde la raíz (Docker requerido únicamente para PostgreSQL desechable):
```powershell
dotnet test backend/src/ERP.Application.Tests/ERP.Application.Tests.csproj --no-restore --filter "FullyQualifiedName~PurchaseXmlPaymentTermsTests|FullyQualifiedName~CreatePurchaseReceptionDraftHandlerTests|FullyQualifiedName~ConfirmPurchaseHandlerTests|FullyQualifiedName~PaymentTermDefaultResolverTests" --verbosity quiet
dotnet test backend/src/ERP.Infrastructure.Tests/ERP.Infrastructure.Tests.csproj --no-restore --filter FullyQualifiedName~Payment_terms_ --verbosity quiet
Push-Location frontend
npm.cmd run test:unit -- src/modules/purchases/hooks/usePurchasesPage.draftRecovery.test.ts src/modules/purchases/pages/PaymentScheduleSection.test.tsx src/modules/purchases/hooks/usePurchasesPage.pilotFix.test.ts src/modules/purchases/hooks/usePurchasesPage.retention.test.ts
npm.cmd run lint
npm.cmd run build
npm.cmd run architecture:check
Pop-Location
git diff --check
```

## SRI 2.34 R32 — cierre operativo de conciliación — READY FOR REVIEW (2026-10-31)

Base `main@fe5d20b8a`. BUG REAL documental corregido en §5.1 de la matriz SRI; decisión del propietario sustituye
las menciones inferiores a una decisión pendiente de R32 o reenvío de lo nunca registrado.
KEEP: Monitor con reconsulta, mensajes, intentos y registro de evidencia con permisos existentes.
FALTA resuelta: el timeline ahora muestra el motivo persistido de auditoría (referencia y observación);
aviso de conciliación y escalamiento en el detalle, sin nuevas acciones fiscales ni infraestructura.
Contrato: [backend.md § Límites y finalización](docs/architecture/backend.md#límites-y-finalización).
PASS agente: Application timeline 5/5, frontend Monitor 18/18, lint (0 errores, advertencias existentes),
build (`tsc -b`, guard de plataforma y Vite), `architecture:check` (140/140, 0 nuevas), `git diff --check`.
Sin migraciones, bases de datos, lógica R11/R12, SRI real, staging, commit ni push.
CI de la consolidación anterior pendiente según el propietario; no CLOSED, pendiente gate del propietario.

Gate focal del propietario (PowerShell desde la raíz; sin BD ni SRI real):
```powershell
dotnet test backend/src/ERP.Application.Tests/ERP.Application.Tests.csproj --no-restore --filter FullyQualifiedName~GetElectronicDocumentTimelineQueryHandlerTests --verbosity quiet
Push-Location frontend
npm.cmd run test:unit -- src/modules/electronicDocuments/monitor/components/ElectronicDocumentDetailPanel.test.tsx src/modules/electronicDocuments/monitor/components/ElectronicDocumentsTable.test.tsx
npm.cmd run lint
npm.cmd run build
npm.cmd run architecture:check
Pop-Location
git diff --check
```

## Consolidación de migraciones EF — migración única — READY FOR REVIEW (2026-11-01)

> **Marca 2026-11-26 — SUPERADO:** el esquema vigente es la única `InitialProductionBaseline`
> (`20261101012214`).

Base `main@8ded8783e`. Decisión del propietario: las 4 migraciones (`20261021162651_InitialProductionBaseline`,
`…_PhysicalDocumentAuthorization`, `…_IssuerFiscalDesignations`, `…_CorrectedRetransmission`) se sustituyen por la
única `20261101012214_InitialProductionBaseline` + ModelSnapshot regenerado; los objetos raw SQL (Up y Down) se
copiaron byte a byte. Deja sin efecto la decisión P0 de conservar la incremental `PhysicalDocumentAuthorization` y
las menciones a migraciones aditivas de R12, R21/R22 y F-1..F-5 en las entradas inferiores. Sin cambios de modelo,
módulos, reglas SRI ni bootstrap. Detalle y equivalencia: [DATABASE.md § Migraciones](docs/DATABASE.md#migraciones).
PASS agente: oráculo PostgreSQL 16 desechable (cadena anterior frente a la única) con catálogo y hash de datos de las
217 tablas idénticos; `has-pending-model-changes` sin cambios; ensayo de `Down`; Architecture 2/2 (raw SQL),
Infrastructure PostgreSQL 165/165 (raw SQL físicos, First Run, catálogos SRI, R12, R21/R22, Compras, precisión),
API 12/12 (First Run HTTP, readiness), build de la solución, `architecture:check` (0 nuevas), `git diff --check`.
Base local `erp_zh_dev` (localhost:5435, vacía) recreada con la migración única. `erp_zh_test` **no** se recreó:
contiene datos (1 tenant, 2 empresas, 7 ventas, 4 compras) y una cadena anterior; queda a decisión del propietario.
Sin producción, suites completas, staging, commit ni push. No CLOSED.

## SRI 2.34 R12 Fase B — corrección y retransmisión 01/04/07 — READY FOR REVIEW (2026-10-31)

> Conciliación 2026-11-26: el estado del encabezado es histórico. La capacidad ElectronicDocuments-07 fue aprobada
> por el propietario el 2026-11-04 con SRI simulado (ED-V1-CLOSE-07, abajo). La aceptación real en `celcer` de un
> reenvío corregido es evidencia futura, no requisito V1.

Base `main@6505e5734`. Única salida de `Rejected`: comando explícito del Monitor (permiso
`electronic-documents.retransmit-corrected`, motivo, clave de idempotencia) para errores del archivo
35/36/47/48/52/58/67 con procedencia registrada. Consulta única del historial SRI, XML regenerado por el mismo
pipeline, corrección semántica demostrada (sin firma; clave, contraparte y valores comerciales intactos),
evidencia versionada con SHA-256, reclamo bajo el lock de Fase A y una transmisión; NO AUTORIZADO históricos
descartados por fecha del SRI; R11 por intento. Migración aditiva `CorrectedRetransmission`. Contrato:
[backend.md § Límites y finalización](docs/architecture/backend.md#límites-y-finalización); addendum R12 Fase B
de [ADR-023](docs/decisions/ADR-023-electronic-documents-v1-closure.md); límites en §5.2 de la
[matriz](docs/sri/SRI-2.34-COMPLIANCE-CLOSURE.md).
PASS agente: Domain 62/62, Application 992/992 (Sales, Retentions, ElectronicDocuments, Communications, SRI),
Infrastructure PostgreSQL + SRI 497/497 y nuevas suites 29/29 en el build final, API focal 95/95, Architecture
143/143, frontend Monitor 20/20, lint, `tsc -b`, build, guardrails PowerShell, `architecture:check` (0 nuevas),
manifiesto CI (cobertura PASS), `git diff --check`. Cierre previo al commit: `fechaAutorizacion` de cada
decisión solo se acepta en ISO 8601 con desplazamiento explícito, truncada al microsegundo (sin zona o en otro
formato → null, fail-closed); recuperación tras reclamo con caída/timeout y reinicio del worker (una sola
transmisión) y orden historial → commit → Recepción verificados. Re-ejecución: Application 996/996,
Infrastructure ElectronicDocuments/SRI/Retenciones 456/456. Pendiente: aceptación real en `celcer` de un reenvío
corregido. Sin SRI real, suites completas, staging, commit ni push.

**ED-V1-CLOSE-07 (2026-11-04) — V1 aprobado por el propietario `[V1-APPROVED:ElectronicDocuments-07]`.**
Decisión del propietario: el alcance V1 se acredita con SRI simulado, sin provocar un rechazo artificial
en `celcer` (los códigos corregibles son estructurales y el XSD local los detiene antes del envío). Se
cerró el único hueco de cobertura, la nota de crédito 04, solo con pruebas; sin código productivo ni
defectos reales. PASS focal: Application 71/71 (`ElectronicDocumentRetransmissionPolicyTests`,
`ElectronicDocumentXmlCorrectionComparerTests`, `ElectronicDocumentCorrectedRetransmissionTests`: NC
elegible por Autorización y Recepción, código no corregible y devolución anulada bloquean; 13 campos
protegidos de la NC abortan; recorrido con una transmisión, fallo de transporte solo consulta, devolución
anulada bajo el lock e idempotencia); PostgreSQL 15/15 (`ElectronicDocumentCorrectedRetransmissionPostgreSqlTests`,
incluye reclamo concurrente bajo el lock de la devolución e idempotencia de la NC); HTTP 3/3 (403 sin
`electronic-documents.retransmit-corrected`, sin efectos). Resto de R12 reutilizado sin reejecutar. La
aceptación real en `celcer` de un reenvío corregido queda como evidencia futura oportunista, no como
requisito V1. Evidencia: [Application 71/71](TestResults/ed-v1-closure-01/r12-nc-application.trx),
[PostgreSQL 15/15](TestResults/ed-v1-closure-01/r12-nc-postgresql.trx) y
[HTTP 3/3](TestResults/ed-v1-closure-01/ed-actions-http-403.trx).

## SRI 2.34 R12 Fase A — concurrencia fiscal 01/04 — READY FOR REVIEW (2026-10-31)

Base `main@98f47a750`. Guard `Sales` (Factura 01 y NC 04): el reclamo de envío revalida la factura/devolución bajo
su lock y persiste `Signed` (sin `Dispatching`; job, consulta, R11 y Caso #32 sin cambios). `CancelSalesInvoice`
decide por el estado fiscal: `Authorized` e incierto bloquean; `Draft`/`Failed` → `Discarded`; `Rejected` anula.
Contrato: [backend.md § Revertir una venta](docs/architecture/backend.md#revertir-una-venta-un-solo-camino-por-factura-zh-sales-cancel-authorized-return-rule-01);
addendum R12 Fase A de [ADR-023](docs/decisions/ADR-023-electronic-documents-v1-closure.md).
PASS agente: Application focal 512/512, PostgreSQL real 274/274 (nueva suite 19/19 + regresión 01/04/07, R11/#32),
API focal 33/33, Architecture 143/143, guardrails y `architecture:check` (0 nuevas), `git diff --check`; RED
controlado (protocolo Dispatching en Ventas: 4 FAIL; sin decisión fiscal: 9 FAIL). Fase B (corrección y
retransmisión desde `Rejected`) no implementada. Sin SRI real, suites completas, migraciones, staging, commit ni push.

## SRI 2.34 — cierre de conformidad — READY FOR REVIEW (2026-10-31)

Base `main@8e5bfde66`. Matriz R01–R35, evidencia y bloqueos: [SRI-2.34-COMPLIANCE-CLOSURE](docs/sri/SRI-2.34-COMPLIANCE-CLOSURE.md).
Contrato: [backend.md § Límites y finalización](docs/architecture/backend.md#límites-y-finalización);
addendum 2026-10-31 de [ADR-023](docs/decisions/ADR-023-electronic-documents-v1-closure.md).
CORREGIDO (focal, núcleo FROZEN): R11 consulta de resultado SRI pendiente durante 24 h desde RECIBIDA (mismo job
y política), R13 DEVUELTA 50, R14 varias `<autorizacion>`, R16 tamaño del XML firmado (límite provisional), R23
`contribuyenteEspecial` en 01/04; ambiente ↔ host oficial SRI validado al guardar y antes de emitir.

PASS agente: Application 528/528 (ajustes finales), PostgreSQL real R11 28/28, Infrastructure SRI + PostgreSQL
185/185 (entrega previa), API job 9/9, Architecture
143/143, guardrails PowerShell y `architecture:check` (0 nuevas), `git diff --check`; RED controlado de R11, R13
y R14. Sin SRI real, suites completas, migraciones, frontend, staging, commit ni push.

BLOCKED (detalle en la matriz): R12, R20 (incompatibilidad oficial ficha ↔ XSD; protección implementada: RIMPE
Negocio Popular no emite 01/04/07), R32 (reenvío de lo nunca registrado), §N; limitados: R16
(unidad), R11 sin evidencia de recepción (consulta sin plazo) y hosts no oficiales. Pendiente aceptación real en `celcer` de 04, 07 y de 01/04 con `contribuyenteEspecial`. No CLOSED.

## SRI 2.34 R21/R22 — perfil fiscal del emisor — READY FOR REVIEW (2026-10-31)

Base `main@a65b00310`. Agente de retención (Anexo 21) y Gran Contribuyente (Anexo 24) como pares número + vigencia
en `Company` (migración aditiva `IssuerFiscalDesignations`), en Configuración › Empresa › Fiscal; XML 01/04/07
(`agenteRetencion`) y 01/04 (`campoAdicional` "Gran Contribuyente") solo con resolución vigente a la fecha de
emisión; RIDE con agente de retención y contribuyente especial; gate de emisión y formulario con el formato XSD de
`contribuyenteEspecial`. Detalle: [§3.1 de la matriz](docs/sri/SRI-2.34-COMPLIANCE-CLOSURE.md); addendum R21/R22 de
[ADR-023](docs/decisions/ADR-023-electronic-documents-v1-closure.md). Pendiente: resoluciones reales del piloto y
aceptación en `celcer`. Sin SRI real, suites completas, staging, commit ni push.

## P0 instalación limpia — READY FOR REVIEW (2026-10-31)

Base `main@d462cddde19a0b8196cf75089f388a4316dae2ad`, CI SUCCESS confirmado por el
propietario. Esta confirmación actualiza los pendientes de commit/CI de las entradas
históricas incluidas en ese commit (F-1..F-5 y corrección PR-7 `2e0977ec5`, entre ellas);
no acredita aceptación visual, E2E SRI ni nuevos cierres CLOSED. Se conservan abajo
las entradas originales como historial de la evidencia disponible en cada entrega.

Decisión del propietario para P0: conservar `PhysicalDocumentAuthorization` incremental,
sin consolidar la baseline ni modificar bases persistentes. Evidencia de ejecución:
[P0 instalación limpia](docs/evidence/p0-clean-install-20261031/README.md).

PASS agente: PostgreSQL 16 desechable vacío → ambas migraciones aplicadas, sin cambios
pendientes del modelo EF; 28 tablas GLOBAL y política física bloqueada preservadas.
Infrastructure 84/84, API 23/23 (arranque First Run y consulta operativa HTTP real),
Application 5/5, frontend público 4/4 y cuatro scripts oficiales del launcher PASS.
Sin error reproducido de instalación. Sin cambios de código ni bases persistentes,
emisión SRI, staging, commit o push. Pendiente gate/revisión del propietario; no CLOSED.

## F-1..F-5 — corrección final: captura acotada y Régimen General — READY FOR REVIEW (2026-10-30)

> **Marca 2026-11-26 — PUBLICADO:** publicación confirmada en [P0 instalación limpia](#p0-instalación-limpia--ready-for-review-2026-10-31);
> sin aceptación del propietario registrada; no es trabajo abierto en la cola.

1. Numeración física: el rango autorizado se comprueba bajo el lock de Secuencias Documentales
   (sobrecarga `CaptureNextAsync(…, authorizedRanges)`, [extensión](docs/architecture/frozen-infrastructure.md#secuencias-documentales));
   prueba de concurrencia real PostgreSQL (12 consumidores por el último número: uno lo obtiene, ninguno lo supera;
   RED confirmado sin la comprobación).
2. Régimen General: una autorización registrada habilitaba la factura física ordinaria. Fila General → 01
   inactiva (BLOCKED por falta de fundamento oficial verificable); hoy ningún régimen emite en físico.
   Nota de venta 02 sigue no implementada. Migración incremental conservada (editada, no aplicada aún).
Pendiente revisión/gate del propietario y CI; no CLOSED. Sin staging, commit ni push.

## F-1..F-5 — política fiscal de emisión física — READY FOR REVIEW (2026-10-30)

> **Marca 2026-11-26 — PUBLICADO:** publicación confirmada en [P0 instalación limpia](#p0-instalación-limpia--ready-for-review-2026-10-31);
> sin aceptación del propietario registrada; no es trabajo abierto en la cola.

Política propietaria `IPhysicalEmissionRequirementsValidator` (Company), integrada en la apertura de caja,
Readiness y el gate de autorización de ventas antes de `CaptureNextAsync`; SSOT:
[Política fiscal de emisión física](docs/architecture/company-readiness.md#política-fiscal-de-emisión-física-f-1f-5).
Nuevos datos: `physical_document_authorization` y catálogo `global.sri_tax_regime_physical_doc_type`
(migración incremental `PhysicalDocumentAuthorization`; consolidación en la baseline a decisión del propietario).
UI: autorizaciones de impresión en Secuencias documentales. ElectronicDocuments sin cambios.
BLOCKED (fail-closed): factura física ordinaria del Régimen General (ver entrada superior), factura física RIMPE Emprendedor y cupo transitorio de preimpresos 2024.
Nota de venta 02 no implementada (sigue inactiva). La emisión física no queda certificada legalmente:
la autorización y su circunstancia excepcional no se verifican ante el SRI.

Evidencia agente (focal): Application 133, Infrastructure 62 + 151 (PostgreSQL real: ReadinessGap,
catálogos GLOBAL, objetos raw, secuencias), API 86 (E2E de caja/ventas/devoluciones/cobros con la
política física real), Architecture.Tests 143; frontend vitest 31 + 51, `tsc -b`, lint (0 errores), build,
`architecture:check` (140/140, gate PASS, 0 violaciones nuevas). Sin suites completas.
Pendiente revisión/gate del propietario y CI; no CLOSED. Sin staging, commit ni push.

## CI 2B-3 — corrección focal PR-7 — READY FOR REVIEW (2026-10-30)

> **Marca 2026-11-26 — PUBLICADO:** publicado en `2e0977ec5`, cubierto por CI #1094 SUCCESS sobre `d7b07f6c8`. Sin
> aceptación del propietario registrada para esta entrega; no es trabajo abierto en la cola.

Clasificación: BUG REAL del gate en `598941f6f` (CI `41151151161`); KEEP comportamiento
y cobertura de [2B-3](docs/architecture/company-readiness.md#habilitación-preventiva-de-cajas-apertura-de-jornada).
Extracción literal de `SummaryCard` y columnas del detalle de cobros a `caja/components`, y de fixtures a
`useCajaPage.testFixtures.ts`, conservando setup, cleanup y cuerpos de pruebas.
PR-7: `CajaPage.tsx` 834/886 líneas no vacías; `useCajaPage.test.tsx` 1248/1390.
Sin cambios en límites, excepciones, ADR-047, reglas fiscales, backend ni contratos.

Evidencia agente: 72/72 pruebas focales, TypeScript, lint (0 errores; 37 advertencias),
build, architecture:check (140/140 fixtures; cero infracciones nuevas), guardrails PowerShell (árbol completo y chunk) y `git diff --check` PASS.
Gate del propietario desde `frontend`:
`npx.cmd vitest run src/modules/caja/hooks/useCajaPage.test.tsx src/modules/caja/hooks/useCajaPage.closingCounts.test.tsx src/modules/caja/pages/CajaPage.openingReadiness.test.tsx`;
`npx.cmd tsc -b --pretty false`; `npm.cmd run lint`; `npm.cmd run build`;
`npm.cmd run architecture:check`.
Desde raíz: `powershell -NoProfile -ExecutionPolicy Bypass -File tools/architecture/check-architecture-guardrails.ps1`;
`git diff --check`.
Pendiente revisión/gate del propietario y CI; no CLOSED. Sin staging, commit ni push;
F-1 a F-5 en la entrada superior.

## BUG REAL — diagnóstico de certificado SRI — IMPLEMENTADO — PASS FOCAL — PENDIENTE COMMIT/CI (2026-10-30)

> **Marca 2026-11-26 — PUBLICADO:** publicado en `d0ed35c4f`, cubierto por CI #1094 SUCCESS sobre `d7b07f6c8`. Sin
> aceptación del propietario registrada para esta entrega; no es trabajo abierto en la cola.

`ValidateSriConfigurationQueryHandler` podía devolver `IsValid=true` con certificado
instalado y contraseña ausente: omitía el control de contraseña. La corrección agrega
el control obligatorio `certificatePassword=false` en ese caso; contrato vigente en
[Backend — diagnóstico de configuración SRI](docs/architecture/backend.md#diagnóstico-de-configuración-sri).

Evidencia del agente: RED de la regresión antes de corregir; GREEN 15/15 pruebas focales
del handler y aislamiento por empresa. `ValidateSriConfigurationQueryHandlerTests`
comprueba contraseña ausente con resolver real y almacenamiento sintético, y conserva
los casos de certificado válido, vencido, contraseña incorrecta y archivo no instalado.
Comando ejecutado desde la raíz:
`dotnet test backend/src/ERP.Application.Tests/ERP.Application.Tests.csproj --no-restore --filter "FullyQualifiedName~ValidateSriConfigurationQueryHandlerTests|FullyQualifiedName~ElectronicInvoicingCompanyScopeTests" --verbosity minimal`.
`git diff --check` PASS. El PASS focal no sustituye el gate del propietario ni acredita E2E.

Sin cambios en firma, XML/XSD, SOAP ni transmisión al SRI; sin acceso a certificados
reales ni secretos, suites generales, migraciones, configuración operativa, staging,
commit ni push. Pendiente commit/CI; no CLOSED.

## BUG REAL — recuperación de notas de crédito — IMPLEMENTADO — PASS FOCAL — PENDIENTE COMMIT/CI (2026-10-30)

> **Marca 2026-11-26 — PUBLICADO:** publicado en `4cdf8cac1`, cubierto por CI #1094 SUCCESS sobre `d7b07f6c8`. Sin
> aceptación del propietario registrada para esta entrega; no es trabajo abierto en la cola.

Una devolución autorizada con número definitivo de nota de crédito, pero sin
`ElectronicDocument`, no era recuperada automáticamente: `SalesElectronicDocumentRecovery`
descubría únicamente facturas. La regresión PostgreSQL
`Authorized_return_without_electronic_document_is_recovered_once_by_registered_sales_recovery`
reprodujo FAIL con 0 documentos recuperados, cuando se esperaba exactamente un CreditNote.
La corrección amplía el recuperador existente a notas de crédito elegibles mediante
`RegisterMissingAsync` y el mismo job; contrato vigente en
[Backend — ownership de recuperación](docs/architecture/backend.md#lotes-fairness-y-ownership).

PASS focal del agente: 21/21 pruebas PostgreSQL (regresión y casos A9 del recuperador)
y 1/1 prueba del job. La regresión comprueba exactamente un CreditNote en ambas
rondas, estado Draft, número y snapshots comerciales intactos. Se conservan
aislamiento, idempotencia, protección ante carreras y checkpoint; sin nuevos
secuenciales ni repetición de efectos comerciales. Sin cambios en el motor SRI ni
en el esquema de BD. Revisión final: APTO PARA GATE; no sustituye el gate del propietario.

Evidencia local: `artifacts/credit-note-recovery/sales-recovery-focal.trx` y
`artifacts/credit-note-recovery/sales-recovery-job.trx`. Las pruebas no certifican
transmisión real al SRI ni E2E comercial completo; el harness usa contexto fijo y
publisher vacío, y las carreras existentes cubren facturas. Sin suites generales,
staging, commit ni push. Pendiente commit/CI; no CLOSED. No cambia el alcance ni
el estado del caso #32 y no reabre otros módulos CLOSED.

## Compras — detalle compacto y resaltado — IMPLEMENTADO — PENDIENTE VALIDACIÓN VISUAL DEL PROPIETARIO (2026-10-29)

> Registro histórico: estado vigente [Compras V1 CLOSED](#doc-cleanup-compras-01--compras-v1-aprobado-y-closed-2026-11-03).
> Los pendientes corresponden a su fecha; se conservan resultados y límites sin acreditar nuevos gates.

Clasificación: FALTA autorizada en la presentación; KEEP datos, edición, guardado,
reapertura y lógica operativa/fiscal. `PurchasesPage.tsx` reutiliza las tarjetas y
botones ZH existentes, con el patrón de expansión por identificador del modal de
pendientes: inicio contraído, Detalle individual y control alternante Expandir todo /
Contraer todo limitado a las líneas de la compra. La cabecera esencial permanece
visible; contraer solo cambia estado de UI. Estado efímero, reiniciado al abrir otra
compra. `purchases-invoice.css` aplica el token compartido `--color-surface-hover`
a la tarjeta y rail por hover/focus-within, sin sobrescribir el foco de los controles.

PASS agente: `PurchaseLineCard.compact.test.tsx` 18/18 (incluye inicio contraído,
expansión global/individual, aislamiento de otra tarjeta, foco conservado, líneas
sin mutaciones y remontaje contraído); TypeScript y diff --check PASS. ESLint focal
sin errores; advertencia existente de tamaño de `PurchasesPage.tsx` (max-lines).
Gate técnico del propietario desde `frontend`:
`npx.cmd vitest run src/modules/purchases/pages/PurchaseLineCard.compact.test.tsx`;
`npx.cmd tsc -b --pretty false`;
`npx.cmd eslint src/modules/purchases/pages/PurchasesPage.tsx src/modules/purchases/pages/PurchaseLineCard.compact.test.tsx`.
Pendiente revisión visual de hover, foco por teclado y expansión con compra real,
incluida edición/guardado/reapertura; las pruebas de componente no acreditan ese
recorrido persistido. Sin navegador, suites generales, backend, BD, migraciones,
baseline, caso #32, otros módulos, staging, commit ni push; no CLOSED.

## BUG REAL DISURGAL — corregido; validación funcional del propietario PASS DISURGAL y ALPINA (2026-10-29)

> Registro histórico: el estado funcional vigente es [Compras V1 CLOSED](#doc-cleanup-compras-01--compras-v1-aprobado-y-closed-2026-11-03).
> Pendientes y límites de esta entrada corresponden a su fecha; no acreditan nuevos gates ni reabren el módulo.

El rechazo reproducido provenía de StockMovement.Create: PurchaseEntry exigía costo > 0
sin reconocer las promociones XML legítimas. El repositorio valida evidencia de la compra
confirmada/detalle congelado y del origen fiscal antes de habilitar exclusivamente el cero
documentado; compras ordinarias a cero, costo desconocido y negativo siguen bloqueados.
Regla vigente: [Compras § 4](docs/architecture/purchases.md#4-confirmación).
RED: las dos variantes DISURGAL reprodujeron el mensaje exacto; GREEN Application 74/74,
Domain 13/13 y PostgreSQL desechable 2/2. La prueba real de confirmación conserva 13 líneas,
4 promociones, XML intacto, Kardex 473.77 y CxP/asiento balanceado 544.84; la compra ordinaria
con línea a cero revierte sin efectos persistidos. Compilación API con salida aislada PASS
(la salida habitual estaba bloqueada por la API en ejecución); architecture:check PASS, cero
infracciones nuevas, y git diff --check PASS. Sin cambios en bases existentes,
modelo EF, migraciones, baseline, caso #32, staging, commit ni push; sin E2E/navegador/suites generales.
Gate del propietario desde la raíz:
`dotnet test backend/src/ERP.Application.Tests/ERP.Application.Tests.csproj --no-restore --filter "FullyQualifiedName~RealSupplierXmlRegressionTests|FullyQualifiedName~ConfirmPurchaseHandlerTests|FullyQualifiedName~PurchaseXmlConfirmationGuardTests"`
`dotnet test backend/src/ERP.Domain.Tests/ERP.Domain.Tests.csproj --no-restore --filter "FullyQualifiedName~StockMovementValuationCostTests"`
`dotnet test backend/src/ERP.Infrastructure.Tests/ERP.Infrastructure.Tests.csproj --no-restore --filter "FullyQualifiedName~Disurgal_promotions_confirm|FullyQualifiedName~Ordinary_zero_cost_purchase"`
El último comando requiere Docker/PostgreSQL desechable.
Validación funcional del propietario (DISURGAL `001-001-000005545`): PASS. Confirmación real
con 13 líneas y promociones del 100 %; inventario 858 unidades en 9 productos; Kardex e
inventario valorado $473.77; CxP pendiente $544.84; asiento N.º 1 Debe Inventario $473.77 +
IVA crédito tributario $71.07, Haber CxP $544.84; Libro Diario y Balance de Comprobación PASS;
diferencia fiscal de $0.01 conciliada al confirmar.
Validación funcional integral del propietario (ALPINA `012-004-004253387`): PASS. XML real con
4 líneas, IVA 0 % y total $16.15; confirmación PASS; inventario y Kardex 20 unidades en 4 productos,
$16.15; CxP una cuota de $16.15, sin pagos, saldo $16.15; asiento N.º 2 Debe Inventario $16.15,
Haber CxP $16.15; Libro Diario, Balance de Comprobación y Balance General PASS. Supera el bloqueo
de carga ALPINA registrado el 2026-10-28 (informe histórico conservado abajo).
Acumulado DISURGAL + ALPINA: inventario 878 unidades en 13 productos, $489.92; Debe/Haber
$560.99 / $560.99. El PASS cubre solo estos dos escenarios: siguen pendientes los demás
escenarios de Compras; Compras V1 no CLOSED.

## CI Infrastructure-01/06 Compras XML — fixtures alineados; pendiente gate del propietario (2026-10-29)

> Registro histórico: el estado funcional vigente es [Compras V1 CLOSED](#doc-cleanup-compras-01--compras-v1-aprobado-y-closed-2026-11-03).
> Pendientes y límites de esta entrada corresponden a su fecha; no acreditan nuevos gates ni reabren el módulo.

Reproducidos localmente los 3 FAIL del CI `40973768743` (PostgreSQL desechable). Sin BUG REAL de producción;
la corrección de promociones (entrada anterior) se conserva intacta.
- `Xml_service_without_global_warehouse_confirms_without_inventory`: fixture incorrecto; la línea de
  recepción no persistía su snapshot de impuestos y el XML no tenía `totalConImpuestos`.
- `Resolved_XML_saves_and_confirms_with_correct_base_stock_cost_and_Kardex`: fixture incorrecto; el XML
  sintético compartido (`BuildXml`) no tenía `totalConImpuestos`, una cabecera incompleta que
  [Compras § 2](docs/architecture/purchases.md#2-borrador) rechaza.
- `Draft_saved_before_a_correction_…`: expectativa desactualizada; `a55057a9c` retiró a propósito la
  exigencia de volver a guardar (el producto operativo puede diferir del vínculo XML). Decisión del
  propietario: alinear con la SSOT. El test pasa a llamarse
  `Correction_after_saving_keeps_the_saved_operational_product` (borrador sin reescritura, confirma con B y
  la recepción conserva C).
KEEP: guard de snapshot XML, conciliación fiscal, XML original y código productivo; solo cambian pruebas.
RED 0/3 → GREEN 3/3. Regresiones PASS: ambas clases de integración PostgreSQL 112/112 (incluyen promociones
DISURGAL) y Application focal 74/74; `git diff --check` PASS.
Gate del propietario (Docker):
`dotnet test backend/src/ERP.Infrastructure.Tests/ERP.Infrastructure.Tests.csproj --no-restore --filter "FullyQualifiedName~ResolvePurchaseReceptionLinesIntegrationTests|FullyQualifiedName~PurchaseRetentionConfirmIntegrationTests"`.
Sin BD, migraciones, baseline, caso #32, Ítems, suites generales, E2E, navegador, staging, commit ni push; no CLOSED.

## CI Compras XML V1 — pruebas alineadas; pendiente gate del propietario (2026-10-29)

> Registro histórico: el estado funcional vigente es [Compras V1 CLOSED](#doc-cleanup-compras-01--compras-v1-aprobado-y-closed-2026-11-03).
> Pendientes y límites de esta entrada corresponden a su fecha; no acreditan nuevos gates ni reabren el módulo.

Reproducidos los 3 FAIL reportados para `217d81cd8` (CI `40969761501`, Backend application).
Clasificación: BUG REAL en expectativas obsoletas de pruebas; KEEP implementación fiscal V1.
La SSOT [Compras §2](docs/architecture/purchases.md#2-borrador) conserva importes fiscales
al editar cantidad/precio operativo y exige conciliación al confirmar. Se retiraron las
expectativas de IVA recalculado y Source=Calculated de esos tres casos, manteniendo
comprobaciones de edición operativa, procedencia XML y recepción original intacta.
Sin cambios productivos, de SSOT, BD ni migraciones. PASS agente: 3/3 corregidas y 76/76
focales (incluyen esas tres, recuperación, precisión/costos, guard de confirmación,
XML reales DISURGAL/ALPINA y desglose). Comando para el gate del propietario:
`dotnet test backend/src/ERP.Application.Tests/ERP.Application.Tests.csproj --no-restore --filter "FullyQualifiedName~PurchaseDraftRecoveryTests|FullyQualifiedName~PurchaseDraftExplicitCostAllocationTests|FullyQualifiedName~PurchaseXmlConfirmationGuardTests|FullyQualifiedName~RealSupplierXmlRegressionTests|FullyQualifiedName~PurchaseXmlBreakdownTests"`.
Sin suites generales, E2E, navegador, staging, commit ni push; no CLOSED.


## Compras XML: identidad de lineas repetidas — pendiente validacion del propietario (2026-10-29)

> Registro histórico: el estado funcional vigente es [Compras V1 CLOSED](#doc-cleanup-compras-01--compras-v1-aprobado-y-closed-2026-11-03).
> Pendientes y límites de esta entrada corresponden a su fecha; no acreditan nuevos gates ni reabren el módulo.

BUG REAL: el merger emparejaba por posicion grupos de igual codigo/descripcion y conteo,
cruzando normales/promociones cuando cambiaba la enumeracion de la recepcion.
Los grupos repetidos ahora conservan el snapshot de cada PurchaseReceptionLineId y sus
PurchaseReceptionLineTaxId. KEEP: payload, lectura por ID, edicion operativa, XML inmutable
y conciliacion fiscal. Sin cambios de BD/EF/migraciones ni reparacion de borradores existentes.
PASS focal: backend 35/35 (incluye XML DISURGAL invertido y conciliacion 544.84), frontend
25/25 (guardar/reabrir las seis lineas normales/gratuitas en orden inverso).
Compilacion backend incluida en el test focal; TypeScript y diff --check PASS. Gate real PostgreSQL y funcional a cargo del
propietario; no CLOSED, sin staging, commit ni push. Comandos tecnicos:
`dotnet test backend/src/ERP.Application.Tests/ERP.Application.Tests.csproj --no-restore --filter "FullyQualifiedName~RealSupplierXmlRegressionTests|FullyQualifiedName~CreatePurchaseReceptionDraftHandlerTests"`
y desde frontend: `npx.cmd vitest run src/modules/purchases/hooks/usePurchasesPage.draftRecovery.test.ts`.

## Modal Editar empresa — IMPLEMENTADO — PENDIENTE VALIDACIÓN VISUAL DEL PROPIETARIO (2026-10-29)

> **Marca 2026-11-26 — SUPERADO:** por COMPANY-ADMIN-CONSOLIDATION-01 (CLOSED, CI #1151). No se registra
> aceptación visual de esta entrega.

BUG REAL de composición: campos sin `ZHGrid` y botones dentro del cuerpo, fuera del footer
oficial. Adaptado a `ZHGrid`, `ZHField`, `ZhTextInput`, checkbox compartido y `footer` de
`ZHModal`, con Guardar asociado al formulario y acciones deshabilitadas durante el envío.
Estilos globales existentes reutilizados, sin CSS nuevo ni cambios de negocio/API/permisos.
PASS focal: componentes 15/15, TypeScript, ESLint de los dos archivos afectados y compilación
frontend. Sin suites generales, E2E ni navegador. Validación visual real pendiente del propietario;
sin commit ni push. Contrato de composición: [modales](docs/architecture/modal-standard.md#formularios-dentro-del-modal).


## Compras XML V1 — IMPLEMENTADO — PENDIENTE VALIDACIÓN FUNCIONAL DEL PROPIETARIO (2026-10-29)

> Registro histórico: estado vigente [Compras V1 CLOSED](#doc-cleanup-compras-01--compras-v1-aprobado-y-closed-2026-11-03).
> Los pendientes corresponden a su fecha; se conservan resultados y límites sin acreditar nuevos gates.

- Regla única vigente: producto, cantidad, presentación, bodega y costo operativo editables
  antes de confirmar, sin igualdad literal con las líneas XML. Se mantienen conversiones reales,
  conciliación fiscal por categoría/tarifa, CxP exacta y persistencia normal de los costos finales
  usados por inventario, Kardex y contabilidad. XML/recepción fiscal intactos;
  desglose reutilizado. Sin EF, baseline, migraciones, escrituras de BD ni cambios al caso #32.
- DISURGAL `001-001-000005545`: regresión con XML real, descuentos del 100 %, cantidades,
  presentaciones y costos editados: costo final 473.77, IVA 71.07, CxP 544.84; ambos snapshots
  originales del XML conservados (detalle base/IVA 473.78/71.06). No hay asiento ficticio.
- PASS técnico focal: Application 98 casos (97 + regresión nueva de documento duplicado),
  Domain 32 y frontend 94; compilación API y frontend, TypeScript, ESLint de archivos afectados,
  guardrails de capas/precisión/imports y diff sin errores. Los tests comprueban también el
  evento contable balanceado, la base retenible y las unidades reales de inventario de DISURGAL.
- Reglas y limitaciones: [SSOT Compras](docs/architecture/purchases.md#2-borrador).
  Pendiente el gate manual del propietario; no CLOSED. No se ejecutan suites generales,
  E2E, navegador, API ni PostgreSQL; no se repiten R1–R4. Sin staging, commit ni push.
- Sigue vigente el bloqueo de esquema ALPINA descrito abajo: esta corrección no modifica bases.


## Compras XML reales — antecedentes DISURGAL y bloqueo de esquema ALPINA (2026-10-28)

> Registro histórico: estado vigente [Compras V1 CLOSED](#doc-cleanup-compras-01--compras-v1-aprobado-y-closed-2026-11-03).
> Los pendientes corresponden a su fecha; se conservan resultados y límites sin acreditar nuevos gates.

Revisión focal de DISURGAL `001-001-000005545` y ALPINA `012-004-004253387`;
no reabre el cierre histórico R2 ni continúa #32.

- **ALPINA — BUG REAL de esquema:** el log del POST de 18:37:49 (respuesta correlacionada
  `77767d8d-0cd0-4cbb-be8b-cf9b4ec33f0a`) muestra PostgreSQL `23502`, no duplicidad:
  `purchase_invoice_details.freight_allocated` recibe NULL. API efectiva en
  `localhost:5435/erp_zh_dev` (Development, user-secrets sin override de conexión).
  Inspección expresamente autorizada, mediante `BEGIN READ ONLY` y `ROLLBACK`: tanto
  `freight_allocated` como `other_costs_allocated` son `numeric(18,6) NOT NULL`, sin default;
  una fila existente, cero filas con importes distintos de cero en ambas columnas, sin
  dependencias de columna registradas en `pg_depend`. EF las ignora y la baseline/snapshot
  vigentes no las contienen. En aquella inspección, el historial EF de la base contenía dos registros;
  la migración nueva no aplicada fue retirada junto con su prueba de contrato por orden
  del propietario. Reparación SQL directa autorizada en `localhost:5435/erp_zh_dev`:
  respaldo completo `.local/alpina-backup/erp_zh_dev-before.dump` (ignorado por Git),
  verificado por lectura/descompresión con `pg_restore`, SHA-256
  `CDCF2F0172B14902B90BADCFC1501AC1F9F48094D0ADCA65738125531941584A`.
  Transacción con locks y guardas: ambas columnas solo ceros, sin NULL ni dependencias;
  eliminadas exclusivamente con `RESTRICT`, COMMIT confirmado. Conteos y huellas de
  226 tablas / 9570 filas idénticos antes/después, excluyendo solo las dos columnas.
  Verificación posterior: columnas ausentes, detalle existente conservado (1 fila),
  historial EF intacto (2 registros). Baseline, snapshot y migraciones anteriores intactos.
  Reintento del propietario: POST 201 a las 03:06:44.760Z; borrador ALPINA
  `739de567-9683-48c2-a499-36546854011e` persistido con 4 líneas. GET por id a las
  03:06:45.016Z falla con PostgreSQL `42P01`: falta `purchase_cost_distributions`
  (`PurchaseInvoiceRepository.cs:29`); el listado también falla (`:185`).
  El correlationId reportado `6d463e49-a677-4074-bbce-71d0ee50f9d2` no aparece
  literalmente en el log de archivo; asociación por hora y endpoint, no por id probado.
  Inspección PostgreSQL READ ONLY: faltan ambas tablas canónicas de distribuciones y
  las claves únicas compuestas de factura/detalle requeridas por sus FK. La baseline
  vigente sí las define; el respaldo previo tampoco contiene las tablas. BUG REAL de
  esquema independiente del DROP anterior. BLOQUEO: pendiente autorización expresa
  para reparación focal de esas tablas, claves e índices; sin nuevas escrituras de BD,
  cambios EF, migraciones ni código. Carga funcional todavía no PASS.
- **DISURGAL:** la nueva regla operativa y su conciliación están implementadas según la
  entrada vigente superior. Se conservan los fixtures firmados, el descuento exacto y la
  evidencia de diferencia cabecera/detalle; no se mantiene el bloqueo del guard anterior.

Gates focales previos: regresiones de XML reales/descuento/contrato de migración 7/7; Domain
`PurchaseInvoiceDetailMultiTaxTests` + `PurchaseInvoiceCostProrationConsistencyTests` 18/18;
build API PASS; `architecture:check` PASS (0 nuevas); `git diff --check` PASS. El test de
migración fue retirado con ella; corrección ALPINA validada en PostgreSQL real según lo
anterior. Sin suites generales, aplicación de migraciones, commit ni push. No CLOSED.
ALPINA continúa bloqueada en la carga por tablas ausentes según lo anterior. DISURGAL queda
pendiente de validación manual del propietario con la regla vigente de conciliación.

## Caso #32 — IMPLEMENTADO — V1 APROBADO (2026-11-04)

> Conciliación 2026-11-26: ElectronicDocuments-04 está aprobada (ED-V1-CLOSE-04, al final de esta sección). La
> frase de D3 sobre su aprobación pendiente corresponde a un momento anterior; D1/D2 no se reabren.

Validación integrada focal de recuperación y conciliación de respuestas inciertas del SRI.
Clasificación: **KEEP** implementación existente; cobertura de integración faltante incorporada.
Sin BUG REAL identificado ni cambios de código productivo en esta validación. Contrato:
[backend.md](docs/architecture/backend.md#límites-y-finalización); addendum ADR-023.

**Decisiones del propietario (2026-11-04), definitivas para V1:** D1 — comprobante que no consta
recibido: permanece en "Requiere conciliación" con escalamiento, sin reenvío ni cierre manual
(reenvío explícito: FUTURE). D2 — retención anterior al ciclo de ADR-036 con origen anulado: se
conserva el tratamiento vigente (evidencia sin consulta), sin cambios en ADR-036 ni en código. D3 —
aprobada y ejecutada (2026-11-04): consulta única de solo lectura (`BEGIN TRANSACTION READ ONLY` …
`ROLLBACK`) sobre `erp_zh_dev` (contenedor `postgreszh`, puerto 5435, entorno Development), comprobantes
`Retentions` en estado incierto (Signed/Sent/Received/Dispatching o DeadLetter desde ellos) con retención
`Cancelled` o inexistente: terminó correctamente, **0 registros**; no hay casos heredados que tratar en
ese entorno. Sin escrituras ni migraciones; no acredita otros entornos. Retira el bloqueo R32 del
Dashboard; ElectronicDocuments-04 sigue sin aprobación V1 hasta la E2E SRI integrada y el gate del
propietario. Sin código productivo.

**PASS focal del agente:** 1/1 integración PostgreSQL en
`backend/src/ERP.Infrastructure.Tests/ElectronicDocuments/ElectronicDocumentUncertainSriPostgreSqlTests.cs`
y 16/16 pruebas relacionadas de `ElectronicDocumentIssuerRetryTests` y
`ReconcileElectronicDocumentCommandHandlerTests`. Evidencias:
`artifacts/case32/case32-integration.trx` y `artifacts/case32/case32-related.trx`.
La prueba verificó dos consultas de autorización con la misma clave, cero llamadas a Recepción,
conservación de `Signed` y conciliación pendiente; evidencia de conciliación persistida con
usuario, tenant, empresa y fecha, sin autorización ni rechazo manual. Aislamiento comprobado
entre tenants y empresas mediante repositorios y persistencia PostgreSQL reales.

**Validación técnica previa (no reejecutada en esta fase):** Domain ElectronicDocuments 52/52 (incluye Kernel/permisos 50/50 en otra
corrida); Application ElectronicDocuments + Retenciones 368/368 y catálogo de permisos +
conciliación 11/11; Infrastructure ED/Retención electrónica/A9 90/90; API Admin permisos + Monitor
11/11; Architecture 143/143; vitest Monitor/diagnóstico/NC 25/25 e i18n 15/15; `tsc -b`, ESLint
focal, build y `architecture:check` (0 violaciones nuevas). `ERP.API` y las pruebas Architecture/API
se compilaron con salida alternativa porque un `ERP.API.exe` ajeno a la sesión (PID 25680) bloqueaba
`ERP.API/bin`.

Limitación (2026-10-30): la integración focal utiliza el SRI simulado; no acredita comunicación real con
los servicios del SRI ni E2E funcional. Los pendientes de entonces (permiso efectivo/denegación,
evidencia visible en el Monitor y reconsulta real sin reenvío) se resuelven en el cierre siguiente.

**ED-V1-CLOSE-04 (2026-11-04) — V1 aprobado por el propietario
`[V1-APPROVED:ElectronicDocuments-04]`.** Alcance V1: comportamiento vigente más las decisiones
D1/D2 (D3 sin casos heredados). Evidencia, sin nuevas llamadas al SRI ni repetición de PASS:
- **Reconsulta real sin reenvío (SRI de Pruebas, `celcer`):** logs originales con SHA-256 de
  `artifacts/sri-incident-01` (SRI-INCIDENT-01, 01–02/11/2026): 5 facturas 01 con SOAP Fault de
  Recepción, exactamente 5 llamadas a Recepción (una por comprobante) y 28 reintentos «solo consulta
  de autorización, sin reenvío»; los 5 comprobantes siguen en `Signed` en `erp_zh_dev`. La NC 04 usa
  el mismo `RetryAsync` del guard `Sales`; su ruta está cubierta por
  `SalesElectronicSourceConcurrencyPostgreSqlTests` (fallo de transporte en 01/04: solo consulta).
- **Permiso efectivo y denegación:** nueva `ElectronicDocumentActionAuthorizationHttpTests` (pipeline
  HTTP real, `RuntimePermissionAuthorizer`, PostgreSQL Testcontainers) 3/3 PASS: sin
  `electronic-documents.reconcile` → 403 sin efectos (estado, contadores, auditoría, intentos); con
  el permiso la solicitud supera la autorización y la rechaza el negocio sin llamar al SRI. UI:
  `ElectronicDocumentDetailPanel.test.tsx` (acción solo con `reconcile`).
- **Conciliación, auditoría, aislamiento y Monitor:** PASS previos de este caso (integración
  PostgreSQL 1/1, relacionadas 16/16, vitest Monitor) sin reejecutar.
Evidencia: [HTTP 3/3](TestResults/ed-v1-closure-01/ed-actions-http-403.trx); los logs de
SRI-INCIDENT-01 se conservan fuera del repositorio (`artifacts/`, excluido) con sus SHA-256. Sin código productivo,
migraciones ni bases persistentes; las pruebas usaron contenedores PostgreSQL efímeros.
El PASS del agente no sustituye el gate del propietario. Sin migraciones, staging, commit ni
push. **No CLOSED.**

## Caso #20 — CLOSED integral por aprobación del propietario (2026-11-03)

**CASO-20-CLOSE:** el propietario aprueba expresamente el cierre integral de la anulación
documental de cobros, incluida la evidencia técnica de CASO-20-DEV-E2E-01 y la aceptación
funcional manual previa. Queda retirado el pendiente técnico del caso #20. Este cierre
no modifica el alcance ni el estado de #32 o #31 y no acredita despliegue ni SRI.
Los pendientes históricos de este caso descritos debajo quedan superados por este cierre.
**KEEP:** implementación productiva existente; sin BUG REAL productivo reproducible detectado.

Test y cierre documental incorporados en `469bd053ad2d889b99f77e159bc6d2ffdbd5233e`.
Confirmación posterior de publicación: `main` limpio y sincronizado con `origin/main`
en `ab8f4fb1bbb9a0690c83f64067bc481d14f84aaf`;
[CI #1076](https://github.com/szhinin89/erp-saas/actions/runs/41765246734) **SUCCESS**
(run `41765246734`, intento 1: 19 jobs exitosos, 0 fallidos y 1 omitido:
Deploy — Azure Web App). Incluye API e `infrastructure-01` exitosos. No acredita
despliegue ni amplía los límites de TestServer y datos sintéticos indicados debajo.
En esta confirmación no se repiten pruebas ni se vuelven a incorporar archivos ya versionados.

**Pruebas efectivamente ejecutadas y aprobadas:** 11 escenarios API/PostgreSQL PASS
en `CollectionReversalTechnicalTests.cs`, reutilizando `FinancialCommandIdempotencyFixture`
y `PostgreSqlTestWebAppFactory`, más 3 pruebas PostgreSQL existentes PASS de
`CollectionPostingIntegrationTests` (restauración del saldo, asiento inverso y republicación
del evento sin duplicar el reverso).

| Escenario API/PostgreSQL | Evidencia | Resultado |
|---|---|---|
| Permiso específico y denegación | Sin permiso 403; usuario con permiso específico 200 | PASS |
| Contexto de otro tenant | 403; cobro Applied y CxC sin alteración | PASS |
| Contexto de otra empresa | 403; cobro Applied y CxC sin alteración | PASS |
| Contexto válido sobre cobro de empresa ajena | 404; cobro Applied conservado | PASS |
| Concurrencia, auditoría, cuotas, nuevo cobro y contabilidad | Dos reversas: 200/422; motivo, actor, fecha UTC y Reversed persistidos; dos cuotas restauradas, saldo 100; nuevo cobro 25 con 201; original conservado y único reverso con débitos/créditos intercambiados | PASS |
| Período efectivo cerrado | 422; rollback de cobro/CxC y ausencia de asiento inverso | PASS |
| Destino bancario | Reversa 200; cuenta bancaria y movimientos de caja conservados | PASS |
| Turno cerrado sin movimiento vinculado | Reversa 200; turno, movimientos y saldo operativo conservados | PASS |
| Turno cerrado con movimiento vinculado | Reversa 422; cobro y estado operativo conservados | PASS |
| Histórico de caja sin trazabilidad | 422; cobro y CxC conservados | PASS |
| Histórico bancario sin trazabilidad | 422; cobro y CxC conservados | PASS |

Evidencias locales no versionadas (no implican nuevas ejecuciones de CI):
- `.local/caso20-results/caso20-http-final.trx`: 10 PASS y un fallo
  de preparación del escenario de empresa ajena por modo/contexto contable incompletos.
- `.local/caso20-results/caso20-foreign-company-final.trx`:
  ese único escenario repetido tras completar sus datos/contexto sintéticos, 1/1 PASS.
  Los 11 escenarios quedan acreditados entre ambas ejecuciones; no se presenta una
  ejecución única 11/11 ni se ocultan los fallos anteriores del arnés/aserciones.
- `.local/caso20-results/caso20-posting.trx`: 3/3 PASS.

**Entorno y límites:** API iniciada en proceso mediante TestServer, pipeline HTTP,
autorización, handlers y persistencia reales; JWT, usuarios y proveedores de contexto
tenant/empresa/actor sintéticos de la fábrica existente. No acredita login real ni un
servidor Kestrel accesible por red. PostgreSQL real vía Testcontainers `postgres:16-alpine`,
en bases nuevas y efímeras `erp_test` y `erp_collection_posting_test`, separadas del
PostgreSQL habitual. Migraciones y escrituras exclusivamente en esas bases autorizadas;
contenedores PostgreSQL de pruebas eliminados automáticamente. Sin uso de `erp_zh_test`,
base habitual ni producción. Sin llamadas al SRI, repetición de la prueba manual ni pruebas
de #32/#31. El único cambio de código es el archivo de pruebas; sin código productivo.

En CASO-20-CLOSE no se repiten pruebas aprobadas: solo documentación de cierre,
revisión del diff y `git diff --check`. El propietario autoriza expresamente al agente
a preparar un único commit local del test y estos dos documentos; sin despliegue ni push.

### Evidencia histórica — aceptación manual e implementación

Aceptación expresa del propietario el 03/11/2026: la anulación documental del cobro
funcionó correctamente en navegador real y se aprueba el cierre funcional manual
(CASO-20-FUNCTIONAL-CLOSE-01). Cliente: Sebastian Zhinin; factura `001-001-000000016`;
cobro de referencia `001458848`.

| Evidencia manual | Antes de anular | Después de anular |
|---|---|---|
| Factura | $21,00 | $21,00 |
| Cobrado | $10,50 | $0,00 |
| Pendiente | $10,50 | $21,00 |
| Estado de factura | Parcial | Pendiente |
| Asiento original | 21 | 21 conservado |

Cobro observado como **Anulado**, motivo `anulacion de pruebas`, fecha visible
03/11/2026 20:41:13. Asiento inverso 22 contabilizado por $10,50; balance de
comprobación: Debe $79,77 / Haber $79,77.

El cierre acredita exclusivamente el comportamiento funcional observado y aceptado
por el propietario; no acredita E2E completa ni nuevas verificaciones técnicas de
API/PostgreSQL. El gate técnico integrado sigue pendiente junto con #32 y #31,
sin duplicar la tarea ni cambiar sus estados. Se conserva debajo la evidencia técnica
de la implementación del 2026-10-28 y sus límites.

Publicado en `6b590644ca0b6ccad97b8eca57d18b2ab3e78b10`;
[CI #1074](https://github.com/szhinin89/erp-saas/actions/runs/41757329707) SUCCESS
(run `41757329707`: 19 jobs exitosos, 0 fallidos y 1 omitido: Azure Web App Deploy),
según evidencia verificada en GitHub por el propietario. No acredita despliegue ni
cierre del gate técnico integrado API/PostgreSQL. Todas las pruebas que dependan
del SRI permanecen suspendidas hasta autorización expresa del propietario.

Anulación documental de cobros erróneos desde CxC, con permiso específico, selección,
confirmación y motivo obligatorio. **KEEP:** `ReverseCollectionCommand`, restauración de
CxC, locks, auditoría y traducción contable existentes. **FALTA autorizada implementada:**
API, permiso asignable, consulta/UI y precondiciones de seguridad operativa. Sin devolución
de dinero. Los históricos con destino caja/banco sin trazabilidad de origen se bloquean.
Reglas y límites: [receivables.md](docs/architecture/receivables.md#reversa-de-un-cobro).

**PASS técnico del agente:** Application 15/15 (handler de reversa, registro posterior correcto
y traductor existente); controller 7/7 (unitarias, sin servidor HTTP); modal 4/4 (jsdom).
Compilación backend mediante los proyectos de prueba, frontend `tsc -b`/build, lint
(0 errores, 34 warnings), `architecture:check` (0 violaciones nuevas) y `git diff --check` PASS.
Sin BUG REAL funcional acreditado por E2E en esta entrega; los rechazos nuevos se verificaron
unitariamente. Comandos focales desde la raíz:

```powershell
dotnet test backend/src/ERP.Application.Tests/ERP.Application.Tests.csproj --filter "FullyQualifiedName~ReverseCollectionCommandHandlerTests|FullyQualifiedName~CollectionReversedPostingTranslatorTests" --no-restore
dotnet test backend/src/ERP.API.Tests/ERP.API.Tests.csproj --filter FullyQualifiedName~FinancePaymentsControllerTests --no-restore
cd frontend
npx.cmd vitest run src/modules/finance/components/ReverseCollectionModal.test.tsx
```

En la entrega del 2026-10-28, por ajuste expreso del propietario, **no se ejecutó E2E
funcional de navegador, HTTP ni PostgreSQL**. La aceptación manual del 03/11/2026
registrada arriba no sustituye el gate técnico. Pendiente para la cadena integrada:
permiso efectivo/denegación, aislamiento
tenant/empresa, duplicados concurrentes, persistencia de motivo/actor/fecha, restauración de
cuotas y nuevo cobro, reversión contable/gate de período y ausencia de cambios operativos
en caja/banco (incluidos turnos cerrados e históricos bloqueados). Estas propiedades no se
acreditan con mocks. Sin modificaciones de bases, migraciones, repetición de R1–R4,
suites funcionales completas, staging, commit ni push en aquella entrega. **Validación
funcional manual CLOSED; gate técnico integrado pendiente**, incluida su aprobación
por el propietario conforme al protocolo. No se declara el caso validado E2E completo.

## R4 — Contabilidad — CLOSED (2026-10-28)

Validación UI/API/PostgreSQL en `erp_zh_test`, empresa B: #26 manual 25 y reverso 26
por 7.25; #27 Diario (62 líneas, 1820.15 por lado), Mayor (109 cuentas), Balance
y Resultados conciliados con SQL y el libro R1–R3; #28 fallo controlado de un gasto
de 2.00, configuración restaurada y reproceso UI a Posted (asiento 27, dos intentos),
readiness sin POSTINGS_UNRESOLVED; #42 doce períodos mensuales Open de 2027,
regeneración idempotente. Aislamiento API PASS. Resultado 96.43, activo 780.63,
pasivo 315.70 y patrimonio incluido resultado 464.93. Se conserva la anomalía
histórica de R3. Cierre 2026 bloqueado correctamente por ejercicio no terminado y
cierre anual pendiente; no se cerró ningún período. Acceso desbloqueado mediante
restablecimiento de solo e2e.admin expresamente autorizado. Sin BUG REAL reproducido
ni cambios de código, commit o push. El propietario aprueba **4/4 PASS** y autoriza
el cierre, limitado exclusivamente a #26, #27, #28 y #42 ejecutados.
Evidencia y límites:
[r4-accounting-e2e-01](docs/evidence/r4-accounting-e2e-01/README.md).

## R3 — Caja y ventas de contado — CLOSED (2026-10-28)

E2E en navegador, API y PostgreSQL sobre la empresa B de `erp_zh_test`, con los datos de R1 y R2,
aprobado expresamente por el propietario: **6/6 PASS**. Escenarios: #17 venta de contado con vuelto, #19 devolución con reembolso en efectivo, #22
movimiento manual con motivo y asiento, #23 depósito bancario, #21 cierre con arqueo y diferencia, y #39
reporte de ventas conciliado con caja y contabilidad. Aislamiento entre empresas PASS. Evidencia:
[r3-cash-sales-e2e-01](docs/evidence/r3-cash-sales-e2e-01/README.md). Tres **BUG REAL** corregidos con
regresión focal RED → GREEN: (1) un turno abierto en otra empresa del tenant impedía abrir caja; ahora
hay un turno por TenantId + CompanyId (índice `ux_cash_sessions_open_per_company_user`, ahora
consolidado en `20261021162651_InitialProductionBaseline` y su Designer, sin incremental adicional;
EF Core y ModelSnapshot conservan el mismo índice). Comprobaciones técnicas focales de consolidación
PASS; estructuras de Compras preservadas. Instalación limpia pendiente del propietario, sin ejecución
sobre bases ni nueva validación funcional de R3; (2) depósito bancario, egreso manual y retiro permitían sobregirar la
caja; ahora aplican la misma regla que el pago a proveedor; (3) el arqueo mostraba «Total contado» $0.00
en la UI. SSOT: [backend.md § Turnos de caja](docs/architecture/backend.md#turnos-de-caja-uno-por-empresa-y-sin-sobregiro)
y [accounting.md §25](docs/architecture/accounting.md#25-caja-contable-accounting-12c). Gates focales:
PostgreSQL 10/10, Application 168/168, API HTTP 36/36, frontend Caja 108/108, lint/tsc/build,
`architecture:check` (0 nuevas) y `git diff --check`. Límites: no se valida la transmisión SRI (B sin
configuración SRI); no se probó con un segundo usuario; anomalía histórica E2E conservada: el depósito de
prueba de 100.00 previo a la corrección (asiento 20) permanece sin reversa bancaria, y el sobrante de 100.00 del
arqueo del turno 1 (asiento 21) solo repone el saldo contable de Caja. No acredita suite completa ni
despliegue. Sin commit ni push.

## R2 — Compras XML, retención, NC de proveedor, ajuste y transferencia — CLOSED (2026-10-28)

E2E en navegador, API y PostgreSQL sobre la empresa B de `erp_zh_test`, con datos sintéticos y los
datos de R1, aprobado expresamente por el propietario: **5/5 PASS** en #14 compra desde XML
(vincular, crear pendiente, flete, confirmar y reabrir), #31 retención funcional con CxP neta 24.95,
#16 NC de proveedor con devolución parcial, #10 ajuste de egreso con anulación y #11 transferencia
entre bodegas; aislamiento entre empresas PASS. Evidencia:
[r2-purchases-inventory-e2e-01](docs/evidence/r2-purchases-inventory-e2e-01/README.md).
Dos correcciones con regresión focal RED → GREEN: (1) **BUG REAL** #16,
`AccountsPayable.ApplyReturnCredit` no recalculaba el estado y la CxP quedaba «Pendiente» tras una
devolución autorizada; (2) **H-1** autorizado, `CreateItemCommandHandler` crea la presentación base
de todo Product nuevo (Ítems, IL-1 y Resolver productos pendientes), conforme a
[items.md §5](docs/architecture/items.md#5-variantes-empaques-y-conversiones); los Products
históricos no se migran. Gates focales PASS: Domain 13/13 y 60/60; Application 387/387 (CxP/NC) y
562/562 (Items, InitialLoad, ItemMatching, PurchaseReception, Packaging); Infrastructure PostgreSQL
8/8 (devoluciones), 62/62 (`ConfirmItemsAtomicPostgreSqlTests` + `ResolvePurchaseReceptionLinesIntegrationTests`)
y 31/31 (ajustes, alcance de Items, códigos de proveedor y búsqueda); `architecture:check` (0
nuevas) y `git diff --check`.
Límites: el XML autorizado se sirvió desde un mock local del WS de autorización; la transmisión
electrónica de la retención no se acredita (se detuvo antes del XML por falta de dirección del
emisor) y nada se envió al SRI. La configuración SRI temporal de la empresa B se retiró al cerrar
(estado previo: sin configuración). El arreglo H-1 no se repitió en E2E. Diferidos sin bloquear R2:
H-2 (retención de otra empresa: 200 con `data: null`, sin fuga) y H-3 (transferencias sin listado ni
detalle); las observaciones UX del README siguen sin cambios. No acredita suite completa ni
despliegue. Sin commit ni push.

## R1 — Arranque: carga inicial, apertura contable y usuario limitado — CLOSED (2026-10-28)

E2E en navegador, API y PostgreSQL sobre la empresa B de `erp_zh_test`, con datos sintéticos,
aprobado expresamente por el propietario: **5/5 PASS** en #37 IL-1, #6 IL-2/IL-3, #7 IL-4, #8
IL-5/IL-6 con apertura contable, cobro y pago parcial, y #3 usuario con perfil limitado. Evidencia:
[r1-initial-load-e2e-01](docs/evidence/r1-initial-load-e2e-01/README.md).
Dos **BUG REAL** corregidos con regresión focal RED → GREEN: (1) IL-1, el aviso de creación de
catálogo contaba avisos por fila («3 categorías y 3 marcas» cuando eran 1 y 1), en
`ImportWizardPage.tsx`; (2) CxC, «Fecha factura» de una CxC de saldo inicial mostraba la fecha de
carga en lugar de la emisión del documento, en `AccountsReceivablePage.tsx`. La corrección de CxC
fue autorizada expresamente y se limita a esa columna: las CxC con factura conservan la fecha y hora
de la factura. Con aprobación del propietario y conforme a ADR-034 (sufijo `At` solo para instantes),
el campo de fecha de negocio de la respuesta de CxC se renombró de `InvoiceIssuedAt` a
`InvoiceIssueDate` (`invoiceIssueDate` en JSON) en `SalesReceivableDto` y sus consumidores directos;
mismo tipo y valor; sin cambios de guardrails. Gates focales PASS: Vitest initialLoad + finance 82/82,
Application `SalesReceivable*` 9/9, Infrastructure `ValidateInitialReceivablesPostgreSqlTests` 28/28,
compilación de ERP.API, ESLint, `tsc -b`, build, `architecture:check` (0 violaciones nuevas) y
`git diff --check`.
Límites: no se ejecutó el cierre irreversible de la carga inicial (queda abierta y conciliada), ni la
liquidación total de saldos iniciales de CxC/CxP. No acredita suite completa ni despliegue. Sin
commit ni push.

## Ventas — E2E de devolución con crédito a CxC cobrada — CLOSED (2026-10-27)

Resultado E2E **14/14 PASS** en navegador y **23/23 PASS** en rechazos y aislamiento (37/37), con
verificación en PostgreSQL, aprobado expresamente por el propietario; CLOSED solo para la
devolución parcial con crédito a una CxC parcialmente cobrada. Sin BUG REAL ni cambios de código.
Evidencia: [sales-return-receivable-e2e-01](docs/evidence/sales-return-receivable-e2e-01/README.md).
Alcance: factura a crédito de un producto con IVA 15% por 115.00 en 2 cuotas; cobro parcial de
40.00; devolución parcial de 2 u (46.00) desde `/sales/returns` con crédito a CxC: CxC 69.00 /
40.00 / 29.00 con cuotas reconstruidas (14.50 + 14.50), Kardex +2 al costo de la venta, IVA 6.00
revertido, asientos de devolución y de costo balanceados, persistencia tras recargar. Rechazo de
crédito mayor al saldo, de exceso sobre el remanente y de anulación de la factura con devolución
autorizada; aislamiento frente a la empresa B. Límites: la emisión electrónica SRI de la Nota de
Crédito no queda acreditada (la empresa E2E no tiene configuración SRI) y las cuotas se reconstruyen
sobre el saldo conforme a la SSOT (lo cobrado queda en la CxC, no en las cuotas). Observación UX no
bloqueante: el listado de devoluciones muestra el GUID del cliente en vez del nombre; sin ticket ni
cambio de contrato. No acredita reembolso en efectivo o mixto, devolución total, mora, suite
completa ni despliegue. Sin commit ni push.

## Cuentas por cobrar — E2E de cobros a caja y sin destino — CLOSED (2026-10-27)

Resultado E2E **28/28 PASS** en navegador y **14/14 PASS** en rechazos, aislamiento y PostgreSQL,
aprobado expresamente por el propietario; CLOSED solo para el alcance descrito a continuación.
Sin BUG REAL ni cambios de código.
Evidencia: [receivables-e2e-03](docs/evidence/receivables-e2e-03/README.md).
Alcance: factura a crédito por 90.00 (1 cuota); cobro parcial de 40.00 en efectivo a «Caja
Principal» y cobro del saldo de 50.00 sin forma de pago ni destino (permitido por la SSOT), con
recarga y reapertura, asientos balanceados (Debe 1.1.01.001 Caja general en ambos: cuenta de la
caja y cuenta de la regla) y rechazo de caja ajena, de banco y caja a la vez y de cobros desde otra
empresa. No acredita mora, reversa de cobros, devolución con CxC cobrada, saldo inicial IL-5, suite
completa ni despliegue. Sin commit ni push.

## Cuentas por cobrar — E2E de factura con varias cuotas — CLOSED (2026-10-27)

Resultado E2E **58/58 PASS** y aislamiento **7/7 PASS**, aprobado expresamente por el propietario;
CLOSED solo para el alcance descrito a continuación.
Sin BUG REAL ni cambios de código de producción; se agregó un test focal de mora con varias cuotas.
Evidencia: [receivables-e2e-02](docs/evidence/receivables-e2e-02/README.md).
Alcance: factura a crédito por 300.00 en 3 cuotas con vencimientos distintos; cobro de 30.00 a la
cuota #2 (tras rechazar un monto mayor al saldo de la cuota), 120.00 sin cuota aplicado por FIFO y
liquidación de 150.00 sin cuota, con recarga y reapertura tras cada paso, «Vence» siguiendo a la
primera cuota no saldada, asientos de venta y cobro balanceados y aislamiento entre empresas. La
mora no se reprodujo en E2E (las fechas de los datos no lo permiten) y solo se acredita por test
focal. No acredita cobro a caja o sin destino, reversa de cobros, devolución con CxC cobrada, saldo
inicial IL-5, suite completa ni despliegue. Sin commit ni push.

## Compras/Gastos → CxP — E2E de reversa de pagos y anulación — CLOSED (2026-10-27)

Resultado E2E **46/46 PASS** (17 comprobaciones en navegador, 20 por API y 9 en PostgreSQL),
aprobado expresamente por el propietario. No se encontró BUG REAL ni hubo cambios de código. Evidencia:
[payables-reversal-cancel-e2e-01](docs/evidence/payables-reversal-cancel-e2e-01/README.md).
Se probaron una compra (115.00) y un gasto (80.00) a crédito, cada uno con un pago parcial por
transferencia. Con pagos activos, la anulación se bloqueó y no hubo cambios en la base. Luego se
reversaron los pagos desde «Reversar pago» del detalle del pago: las CxP recuperaron su saldo y se
generaron asientos inversos. Después se anularon compra y gasto: CxP y cuotas anuladas, kardex
revertido y asientos originales reversados. También se comprobaron las restricciones posteriores
(doble reversa, doble anulación y pago sobre una CxP anulada) y el aislamiento entre empresas. No
acredita pagos en efectivo o cheque, varias cuotas, retenciones, saldo a favor aplicado, suite
completa ni despliegue. Quedan dos DEBT no bloqueantes, documentados en la evidencia: «Reversado
por» muestra el UUID del usuario, y el bloqueo del gasto devuelve un código y un mensaje distintos
de los de la compra. No abren trabajos ni reabren módulos CLOSED. Sin commit ni push.

## Compras → CxP → Pago — E2E de compra a crédito — CLOSED (2026-10-27)

Resultado E2E **40/40 PASS** (flujo, asientos y aislamiento), aprobado expresamente por el
propietario junto con las dos correcciones, tras corregir dos **BUG REAL** de
UI en Compras: la cuota regenerada mostraba y re-confirmaba un monto obsoleto (0.00), lo que dejaba
«Las cuotas no cuadran» y bloqueaba «Confirmar compra»; y la compra confirmada sin retención mostraba
la clave i18n cruda `purchases.retention.noneIssued`. Corrección focal en `PaymentScheduleSection`
(`PurchasesPage.tsx`) y en `es.json`/`en.json`, con tests focales. Evidencia:
[purchases-payables-e2e-01](docs/evidence/purchases-payables-e2e-01/README.md).
Alcance: compra a crédito de una cuota por 115.00, pago parcial 50.00 y del saldo 65.00 por
transferencia, reapertura de compra, CxP y pagos, asientos de compra y pago balanceados y
aislamiento entre empresas. No acredita compras de varias cuotas, retención, reversa de pagos,
bloqueo de anulación, suite completa ni despliegue. Los DEBT observados en la evidencia no abren
trabajos ni reabren módulos CLOSED. Sin commit ni push.

## Cuentas por cobrar — E2E de cobros — CLOSED (2026-10-27)

Resultado E2E **21/21 PASS** y aislamiento **7/7 PASS**, aprobado expresamente por el
propietario, tras corregir un **BUG REAL**: el cobro no se acumulaba en la cuota de la CxC (cuota
`pending` con saldo cobrado). Corrección focal en `SalesReceivable`, `SalesReceivableInstallment`
y `RegisterCollectionCommandHandler`, con tests focales. Comportamiento: [SSOT de
CxC](docs/architecture/receivables.md); cobertura: [matriz QA](docs/QA/RECEIVABLES-COLLECTIONS-CLOSEOUT.md);
evidencia: [receivables-e2e-01](docs/evidence/receivables-e2e-01/README.md).
Alcance acreditado: factura a crédito de una cuota por 100.00, cobro parcial 40.00 y del saldo
60.00 con destino banco, reapertura de factura y CxC, asientos de venta y cobro balanceados y
aislamiento entre empresas. No acredita facturas de varias cuotas, cobro a caja o sin destino,
reversa de cobros (sin endpoint ni UI), devolución con CxC cobrada, saldo inicial IL-5, listado de
cobros (no existe), suite completa ni despliegue. No se reparan cuotas cobradas antes de la
corrección. Sin commit ni push.

## Pagos a proveedores — cierre E2E de gastos — CLOSED (2026-10-27)

Resultado E2E **17/17 PASS**, aprobado expresamente por el propietario. Clasificación:
**KEEP**, sin BUG REAL. Evidencia existente incorporada en
[supplier-payments-e2e-01](docs/evidence/supplier-payments-e2e-01/README.md)
([resultados](docs/evidence/supplier-payments-e2e-01/e2e-results.json) y seis capturas).
Alcance: gasto confirmado por 100.00, pago parcial de 40.00, reapertura del pago y de la CxP
con saldo 60.00, pago total del saldo y cartera sin pendientes. En la
[matriz QA](docs/QA/PURCHASES-EXPENSES-PAYABLES-CLOSEOUT.md) se acredita únicamente
el pago parcial/total de gastos.
No acredita pagos de compras, reversas, bloqueo de anulación, aislamiento entre empresas,
suite completa ni despliegue. Se conservan las observaciones y límites de la evidencia,
sin abrir pendientes ni reabrir módulos CLOSED. Cierre documental: sin cambios de código,
sin repetir pruebas y sin tocar el archivo RED histórico. Staging autorizado expresamente
para esta entrega; sin commit ni push.

## GOV-002 — CLOSED

Cierre documental del seguimiento de gobernanza aprobado expresamente por el propietario
(2026-10-27), sobre el contrato central implementado y las validaciones previamente acreditadas.
No certifica cumplimiento exhaustivo de todos los módulos ni acredita nuevas pruebas o despliegues.
Las dos deudas conocidas (códigos de módulo sin catalogar y formateador frontend alternativo)
se conservan como deuda no bloqueante en [error-handling.md](docs/architecture/error-handling.md#deudas-conocidas-y-límite-del-cierre).
No autoriza reauditar ni refactorizar módulos CLOSED. Esta fase solo modifica documentación;
staging autorizado por el propietario, commit y push no realizados.

## SEGURIDAD — SEC-06: revocación de permisos con caché — CLOSED — revisión técnica final PASS (2026-10-27)

La caché de permisos efectivos (TTL 300 s) podía seguir autorizando permisos ya revocados: la
entrada se publicaba con la versión vigente al escribir (una carga anterior a la revocación
quedaba válida), el cambio de perfil solo borraba la entrada (una carga concurrente del perfil
anterior la recreaba), el bump de versión era GET+1+SET (incrementos perdidos), los fallos de
invalidación se ignoraban y `UpsertCompanyUserMembership` podía guardar rol/perfil y salir sin
invalidar. Corregido en el mecanismo existente, sin cachés ni autorizadores nuevos: sello de
versiones (tenant, empresa, usuario) observado antes de cargar la BD, perfil dentro de la entrada,
versiones y marcas atómicas (Lua sobre el `IConnectionMultiplexer` del host; contadores del
proceso sin Redis), protocolo de invalidación en dos fases fail-closed en todos los handlers que
cambian permisos (503 `PERMISSIONS_INVALIDATION_UNAVAILABLE` sin persistir / 503
`PERMISSIONS_INVALIDATION_INCOMPLETE` con el alcance protegido), membership validada antes de
persistir y guardada en transacción, y regla de despliegue verificable `Redis:Required=true` para
más de una instancia de API. TTL sin cambios; sin cambios de base de datos ni migraciones.
Ajustes finales (opción A aprobada): una restauración o failover de Redis podía revivir versiones y
entradas anteriores a una revocación; ahora el Redis de autorización debe ser `noeviction`, sin
RDB/AOF y primario sin réplicas, y API/worker no arrancan si no cumple o no es verificable
(`CONFIG GET` + `INFO`); el Redis local de compose quedó declarado así (el contenedor existente
conserva la configuración anterior hasta recrearlo). Frontend: los dos 503 se presentan en las
pantallas IAM (perfiles, permisos, usuarios, configuración de usuario) sin éxito falso ni reintento
automático; el estado incierto recarga desde el servidor y deja la advertencia. Focales de los
ajustes PASS: Infrastructure 39/39 (worktree aislado; incluye Redis conforme/incompatible/sin
CONFIG/inaccesible, presión de memoria con `noeviction` y reinicio), API 21/21 (registro del
validador, contrato DevCache con Redis conforme e inaccesible), Vitest access 75/75, lint (0
errores), `tsc -b`, build, Arquitectura 143/143 y `architecture:check` PASS. Focales previos PASS: Application 214/214 (Access) + 161/161 (sesión, alta de usuario, scope),
Infrastructure (worktree aislado, sin el archivo RED) `PermissionsCacheRevocationTests` +
`PermissionsCacheRevocationRedisTests` 21/21 con Redis efímero, API 41/41 (regla de despliegue,
host, `CompanyAccessProfilesIsolationHttpTests`, `CrossCompanyAdminPrivilegeHttpTests`, contrato de
errores, sesión), Arquitectura 143/143, `architecture:check` PASS, tamaño de handlers PASS.
Gate independiente del propietario (PowerShell): Infrastructure `Security.PermissionsCache` 39/39
(worktree temporal sin el archivo RED), API Redis/hosts 14/14, Frontend Access 75/75, Architecture
frontend 140/140, `git diff --check` PASS. Revisión técnica final PASS. **SEC-06 CLOSED: commit `bbaa708cd`, CI #1011 SUCCESS.**
Sin despliegue: el Redis de producción (Coolify) no fue verificado contra el contrato. Riesgos en
[Riesgos y limitaciones vigentes](#riesgos-y-limitaciones-vigentes).
[SSOT Seguridad](docs/architecture/security.md#aislamiento-entre-empresas-del-mismo-tenant).

## SEGURIDAD — SEC-05: perfiles de acceso por empresa — CORREGIDO — revisión técnica final PASS (2026-10-26)

Los perfiles de acceso eran TENANT: un Admin de A podía consultar, editar, desactivar o cambiar
permisos de un perfil usado (o usado solo) por B, con efecto inmediato en B; un usuario Admin en A
y User en B podía autoescalarse en B editando el perfil de su membership de B; y un no Admin con
`access.company_user_memberships.view` podía asignarse rol Admin o un perfil más amplio que el suyo.
Decisión del propietario: perfiles independientes por `TenantId + CompanyId`. Corregido en el
mecanismo existente: `AccessProfile` es `ICompanyOperationalEntity` (unicidad por empresa, FK
compuesta membership → perfil de la misma empresa, esquema inicial y snapshot adaptados, sin
migración nueva ni cambios en bases existentes); los casos de uso de perfiles exigen empresa activa
(`IRequiresCompanyContext`) y resuelven el perfil por tenant + empresa; un perfil inactivo no
concede permisos; `UpsertCompanyUserMembership` y la revocación aplican anti-escalamiento con el
mismo bypass de SEC-04; el perfil por defecto "DataEntry" se siembra por empresa. Sin cambios de
contrato en frontend. Focales PASS: Application 213/213 (Access, sesión, `CompanyScopeBehavior`),
Arquitectura 143/143, API HTTP/PostgreSQL `CompanyAccessProfilesIsolationHttpTests` 12/12 +
`CrossCompanyAdminPrivilegeHttpTests` 8/8 y clases con fixtures de perfiles 103/103 + unitarias/
snapshot API 102/102, `architecture:check` PASS, `git diff --check` PASS. Infrastructure.Tests no
compilado en este árbol (archivo RED histórico). Gate independiente del propietario (PowerShell):
Application 22/22, API HTTP 20/20, compilación de ERP.API y coherencia EF/baseline PASS,
`git diff --check` PASS. Revisión técnica final PASS: aislamiento empresarial de perfiles aceptado
técnicamente. **CI del commit SEC-05: aún no ejecutado.** La revocación de permisos frente a la caché se
corrige en SEC-06. Riesgos en
[Riesgos y limitaciones vigentes](#riesgos-y-limitaciones-vigentes).
[SSOT Seguridad](docs/architecture/security.md#aislamiento-entre-empresas-del-mismo-tenant).

## SEGURIDAD — SEC-04: privilegios administrativos entre empresas — CORREGIDO — revisión técnica final PASS (2026-10-26)

`RuntimePermissionAuthorizer` concedía el bypass Admin (`*`) por el rol del JWT, emitido para la
empresa de apertura de sesión: un usuario Admin en A y User limitado en B podía, con el JWT de A y
`X-Company-Id: B`, ejecutar en B cualquier operación `perm:*` (y `GetMyPermissions` devolvía `*`).
Además, `CompanyContextProvider` sustituía en silencio un `X-Company-Id` sin membership por la única
membership del usuario. Corregido en el mecanismo existente: el bypass sale de la membership de la
empresa operativa u operador global (`IOperatorCompanyAccessPolicy`), alineando `GetMyPermissions`,
sesión, navegación y anti-escalamiento de `UpsertProfilePermissions`; un header sin membership activa
del tenant se rechaza con 403 `COMPANY_SCOPE_FORBIDDEN`, sin fallback. Sin cambios en tokens, first-run
ni base de datos. Focales PASS: Application 97/97 (incluye `CompanyScopedAdminAuthorizationTests`),
API HTTP/PostgreSQL 290/290 en las clases con host real (incluye `CrossCompanyAdminPrivilegeHttpTests`
8/8; fixtures de Caja, Ventas y BusinessPartner alineados: su JWT usaba un `sub` sin membership).
Regla funcional aprobada por el propietario: únicamente el Administrador Global de instalación
(modo operador) atraviesa tenants y empresas; los Administradores de Empresa quedan limitados a las
empresas donde su membership tiene rol Admin. Gate independiente del propietario (PowerShell):
Application 37/37, API HTTP 15/15, `architecture:check` 140/140, `git diff --check` PASS; revisión
técnica final PASS sin defectos bloqueantes. **CI del commit SEC-04: aún no ejecutado.** Riesgos en
[Riesgos y limitaciones vigentes](#riesgos-y-limitaciones-vigentes).
[SSOT Seguridad](docs/architecture/security.md#aislamiento-entre-empresas-del-mismo-tenant).

## SEGURIDAD — SEC-03: aislamiento entre empresas en configuración y retenciones — CORREGIDO (2026-10-26)

13 operaciones COMPANY no declaraban marcador de scope y `CompanyScopeBehavior` no validaba la
membership de la empresa de `X-Company-Id`: un usuario de A podía leer/modificar el SMTP, la política
fiscal de Consumidor Final, las preferencias operativas y los defaults de facturación de B, consultar
el estado de facturación electrónica de B y generar/registrar comprobantes de retención con el
contexto de B. Corregido protegiendo los 13 requests con el marcador existente
`IRequiresCompanyContext` (Communications ×3, Retenciones ×3, OrgConfig ×2, política fiscal ×2,
preferencias operativas ×2, estado FE ×1); `INV_E2` alineado a los namespaces reales (`Purchases`,
`Caja`) y ampliado a esas operaciones. Evidencia: `CompanySettingsIsolationHttpTests` RED 7/7 (fallos
esperados sin la corrección); focales PASS: API HTTP/PostgreSQL 15/15, Application 49/49,
`RetentionsControllerTests` 16/16, Arquitectura 17/17 y `architecture:check`; gate independiente del
propietario en PowerShell 32/32 PASS. Revisión técnica final PASS y alcance de la corrección aceptado
por el propietario (2026-10-26). **Estado: SEC-03 corregido y técnicamente validado.** Sin evidencia
de CI para este cambio hasta publicar su commit. Riesgos conocidos en
[Riesgos y limitaciones vigentes](#riesgos-y-limitaciones-vigentes).
[SSOT Seguridad](docs/architecture/security.md#aislamiento-entre-empresas-del-mismo-tenant).

## INVENTARIO V1 — D-1: aislamiento por empresa de motivos de ajuste — CORREGIDO (2026-10-26)

`InventoryAdjustmentReason` admitía `CompanyId` nulo y se filtraba solo por tenant: una empresa podía
listar, editar, desactivar y usar motivos de otra del mismo tenant. Corregido como dato de empresa
reutilizando el filtro global y `CompanyScopeBehavior` existentes; baseline única actualizada
(`company_id` NOT NULL, índice único Tenant + Company + código), sin migración incremental. Focales PASS:
Application 106/106, API HTTP/PostgreSQL 21/21 (incluye `InventoryAdjustmentReasonCompanyIsolationHttpTests`),
OpenAPI 3/3, Arquitectura backend 31/31, Infrastructure 59/59, frontend 10/10 y `architecture:check`.
Revisión técnica final PASS y aceptación del propietario (2026-10-26).
**Estado: D-1 corregido y técnicamente validado.** Las bases de desarrollo ya migradas conservan el
esquema anterior hasta reinstalarse.
[SSOT Inventario](docs/architecture/inventory.md#6-ajustes-de-inventario).

## INVENTARIO V1 — B4: Cuadre monetario Compras/Kardex/Contabilidad — CLOSED (2026-10-26)

12000 u × 0.1234 con 1.25 % de descuento e IVA 0: Compras y el asiento registraban 1462.29 y el Kardex
1462.30 (cantidad × `LandedUnitCost` redondeado); 3 × 100 + flete 10 prorrateado dejaba el Kardex en
309.99 frente a 310.00. Alcance: compras exclusivamente Product inventariable. El importe de
`TotalLineCost` se conserva entre Compras, Kardex y Contabilidad; la anulación revierte el importe
original persistido y un histórico ambiguo se rechaza en la transacción, sin efectos parciales. Sin
migración ni cambios en `PurchaseCostDistribution`. Compras mixtas Product + Service, ICE e IRBPNR
no forman parte de este cierre. Focales B4 en `PurchaseRetentionConfirmIntegrationTests.InventoryRounding.cs`:
6/6 PASS en CI #1001 (`infrastructure-01` 208/208 PASS, `application` SUCCESS). Revisión técnica final
PASS (2026-10-26), sin defectos reproducidos.
**Estado: B4 CLOSED; publicado en `8a2c3692d8fb5c870e2284e06832b60dc014cac5`.**
CI: [#999, #1000 y #1001](#inventario-v1--evidencia-ci-de-referencia).
[SSOT Inventario](docs/architecture/inventory.md#4-valoración-promedio-ponderado) · [SSOT Compras](docs/architecture/purchases.md#5-anulación-confirmed--cancelled).

## INVENTARIO V1 — B3: importe monetario canónico del Kardex — CLOSED (2026-10-26)

3 u por 10.00 y tres ventas dejaban cantidad 0 con valor 0.01 (y la compra siguiente lo heredaba);
una transferencia del saldo dejaba 0.01 en origen; A2 y el reproceso de NC usaban importes sin escala.
Corregidos los residuos y unificado el importe operativo; reglas exclusivamente en la SSOT enlazada.
Sin migración ni revalorización histórica. Implementación alineada con la SSOT. Focales PostgreSQL:
`InventoryValuationPostgreSqlTests` 6/6 y reproceso 2/2 PASS. Gates del propietario PASS (Domain 33/33,
Application 1080/1080, Infrastructure 150/150, API 98/98, Arquitectura backend 143/143, Arquitectura
frontend PASS). Revisión técnica final PASS (2026-10-26), sin defectos reproducidos.
**Estado: B3 CLOSED; publicado en `8dd2f91e2fc1de4cc36e5cc227e3f8c4f29f6ac5`.**
CI acumulativo #999 y #1000 SUCCESS ([referencia](#inventario-v1--evidencia-ci-de-referencia)); no sustituye los gates focales.
[SSOT Inventario](docs/architecture/inventory.md#4-valoración-promedio-ponderado).

## INVENTARIO V1 — Etapa 1: anulación con servicios y concurrencia de documentos — BUG REAL (2026-10-25)

B1: anular una compra Product + Service con bodega global fallaba ("El ítem no es un producto…");
corregida la selección de líneas inventariables. B2: ejecutar/anular ajuste y confirmar transferencia
concurrentes duplicaban Kardex y stock (5→10, 10→13, 6→2); corregida la concurrencia documental.
Sin migración. Gate del propietario aprobado: Application 137/137, Infrastructure 98/98,
API 71/71 y Arquitectura backend 143/143 PASS; revisión final del código PASS.
**Estado: B1/B2 CLOSED; publicados en `b16a412a0`, con gate y revisión final PASS registrados.**
CI acumulativo: [CI #999](#inventario-v1--evidencia-ci-de-referencia).
[SSOT Inventario](docs/architecture/inventory.md#6-ajustes-de-inventario) · [SSOT Compras](docs/architecture/purchases.md#5-anulación-confirmed--cancelled).

## INVENTARIO V1 — Kardex y Reporte de Stock UX/UI (2026-10-25)

Publicados en `50a1af3d9`, sobre la base histórica `8a2c3692d`. Kardex y selector: 32/32 PASS
focales registrados; Reporte de Stock: 17/17 PASS. La excepción obsoleta de tamaño de Kardex
se retiró en `6c5c8c111`. Sin cambios funcionales de inventario.
**Estado: PUBLICADO; Kardex y Reporte de Stock aceptados por el propietario (comunicado 2026-10-26).**
La aceptación se apoya en la evidencia ya registrada; no se ejecutó un nuevo smoke autenticado ni
se obtuvieron evidencias nuevas.
Limitaciones de fixtures, fuentes e hidratación en las evidencias de
[Kardex](docs/evidence/kardex-ux-01/README.md), [selector](docs/evidence/kardex-ux-01/selector/README.md)
y [Stock](docs/evidence/stock-report-ux-01/README.md).
CI: [CI #999](#inventario-v1--evidencia-ci-de-referencia). El workflow frontend no ejecuta las
pruebas Vitest focales; CI no sustituye esos resultados ni el smoke autenticado.

Buscador de documento (2026-10-29): **IMPLEMENTADO — PENDIENTE VALIDACIÓN
VISUAL DEL PROPIETARIO**. FALTA autorizada: alternativa A.
Ajuste visual final: dos lineas agrupadas a la izquierda; numero destacado y badge
juntos arriba, tercero y fecha con separador discreto debajo. Padding compacto,
nombres largos con ajuste de linea; hover/foco y ancho del buscador conservados.
Solo presentacion local sobre ZHPickerResultItem/Badge; logica del hook intacta.
Cada sugerencia muestra numero completo, proveedor/cliente, fecha (formatDate) y
estado en espanol: Compras Confirmed/Cancelled (Confirmada/Anulada), Ventas
Authorized/Cancelled (Autorizada/Anulada). Draft y Discarded quedan excluidos.
KEEP seleccion por ID, busqueda parcial/completa manual (boton/Enter), scope
existente y desplegable ZHPickerResultItem/Badge con estilos compartidos.
Dos consultas mediante las fachadas existentes, filtradas por estado ANTES de
paginar: pagina 1, 10 por estado, maximo 20 sugerencias. Sin N+1, detalles de
facturas ni consultas a Kardex para sugerencias. Respuestas antiguas invalidadas
ante otra busqueda, cambio de texto/tipo/modo o desmontaje.
Limites: lista no exhaustiva; mas de 10 coincidencias por estado requieren precisar
el texto. El estado no acredita movimientos: documentos solo de servicios pueden
aparecer y devolver Kardex vacio. Sin ampliar backend ni alterar inventario.
PASS agente: 14/14 pruebas focales hook/pagina, TypeScript, ESLint focal y diff --check.
Gate del propietario desde frontend:
`npx.cmd vitest run src/modules/inventory/kardex/pages/KardexPage.test.tsx src/modules/inventory/kardex/hooks/useInventoryInvestigationPage.documents.test.ts`;
`npx.cmd tsc -b --pretty false`;
`npx.cmd eslint src/modules/inventory/kardex/pages/KardexPage.tsx src/modules/inventory/kardex/pages/KardexPage.test.tsx src/modules/inventory/kardex/hooks/useInventoryInvestigationPage.ts src/modules/inventory/kardex/hooks/useInventoryInvestigationPage.documents.test.ts`.
Pendiente gate y validacion visual/funcional con datos reales. Mejoras pendientes de
Compras intactas. Sin suites generales, E2E, backend, BD, migraciones, baseline,
caso #32, staging, commit ni push; no CLOSED.

## INVENTARIO V1 — Evidencia CI de referencia

Referencia publicada: `6c5c8c1113f802a0f3ab2a9d795c261d0c8c05ab`.
CI #999, segundo intento: **SUCCESS, 19 PASS, 0 FAIL, deploy SKIPPED**, verificado en GitHub
por el propietario y aportado para esta corrección documental (2026-10-26). Es evidencia
acumulativa de la referencia, no una ejecución individual atribuida a cada commit anterior.
No acredita gates del propietario pendientes ni un despliegue.

Referencia publicada: `ba06799ac99b883bcca289d914c69f4cb261f672`.
[CI #1000](https://github.com/szhinin89/erp-saas/actions/runs/40322826093), intento 1:
**SUCCESS, 19 PASS, 0 FAIL, deploy Azure SKIPPED**. Resultado acumulativo del pipeline;
no sustituye los gates focales ni acredita un despliegue.

Referencia publicada: `fa7b2d842b457c7d2fbe2faef8d065cd01ecf4da`.
[CI #1001](https://github.com/szhinin89/erp-saas/actions/runs/40327986902): **SUCCESS**;
`backend / Backend (infrastructure-01)` 208/208 PASS, con las seis pruebas B4 de
`PurchaseRetentionConfirmIntegrationTests.InventoryRounding.cs` identificadas individualmente como PASS
en los logs; `backend / Backend (application)` SUCCESS. Acredita solo las pruebas que ejecutó el
pipeline; no acredita un despliegue.

Referencia publicada: `fce60ea1d52614fee5ce0f84c231df2643b18485`.
[CI #1002](https://github.com/szhinin89/erp-saas/actions/runs/40357020744), intento 1: **SUCCESS**.
Resultado acumulativo del pipeline; no acredita un smoke autenticado, una aceptación del
propietario ni un despliegue.

## Estado de entrega

Preproducción. Actualización documental: 2026-10-26. Este archivo conserva resultados
ya registrados; no acredita nuevas ejecuciones ni despliegues. Las aceptaciones del
propietario se registran solo donde se indican expresamente.
Las filas de Compras son históricas: estado vigente
[Compras V1 CLOSED](#doc-cleanup-compras-01--compras-v1-aprobado-y-closed-2026-11-03).
Reglas funcionales únicamente en las [SSOT](docs/architecture/README.md).

| Entrega | Evidencia registrada | Estado / límite pendiente |
|---|---|---|
| Compras: distribución canónica de costos A/B | Publicado en `29a69fcaa`; Backend Domain 34, Application 99, API 8, PostgreSQL 20 + 5 y arquitectura PASS; frontend implementado; [CI #1002](#inventario-v1--evidencia-ci-de-referencia) SUCCESS acumulativo | **CLOSED (2026-10-26)**; aceptación formal del propietario 2026-10-26. `PurchaseCostDistribution` es la única autoridad de distribución ([SSOT Compras](docs/architecture/purchases.md)) |
| Compras: precisión de prorrateo/base cero | Publicado en `617253d38`; reproducción 6/6 FAIL; focal 9/9 y PostgreSQL 8/8 PASS en [evidencia](docs/evidence/purchases-cost-precision-01/README.md); revisión técnica final PASS; [CI #1002](#inventario-v1--evidencia-ci-de-referencia) SUCCESS acumulativo | **CLOSED (2026-10-26)**; aceptación formal del propietario 2026-10-26. El frontend actual no calcula el reparto: usa el resultado del backend. El simulador frontend y su 178/178 pertenecen a una implementación sustituida en `29a69fcaa`; no son pruebas vigentes del cálculo |
| Compras XML: confirmación atómica y Service sin bodega | Publicado en `10afb8425`; PostgreSQL 7/7, Application 66/66, Domain 30/30; guardrails backend PASS; revisión técnica final PASS; [CI #1002](#inventario-v1--evidencia-ci-de-referencia) SUCCESS acumulativo | **CLOSED (2026-10-26)**; aceptación formal del propietario 2026-10-26. No resuelve la integración operativa futura de ICE mixto ni IRBPNR |
| Frontend: timeouts de Compras/Contabilidad | Publicado en `746a1f1c6`; focales, TypeScript, ESLint, build y arquitectura PASS; suite frontend 3252/3252 PASS según [evidencia](docs/evidence/frontend-timeouts-01/README.md); el CI frontend no ejecuta Vitest | **CLOSED (2026-10-26)**; aceptación formal del propietario 2026-10-26. Limitación independiente vigente: en la suite, `ZHOverlayGeometry.test.tsx` falló en `afterAll` y pasó 20/20 aislado; no corregida |
| Frontend: cuatro pruebas desactualizadas de Caja/Contabilidad | 3248/3248 PASS, TypeScript, lint, build y arquitectura; [evidencia](docs/evidence/frontend-preexisting-fails-01/README.md) | Corrección verificada en la entrega previa; sin nueva ejecución |
| Ítems: E2E visual Product/Service | Chromium 48/48 PASS sobre `erp_zh_test`; 2 BUG REAL corregidos (precio base perdido al reabrir; 13 claves `items.validation.*` sin traducir); `PricingTab` 17/17, lint, `tsc -b`, build y arquitectura PASS; [evidencia](docs/evidence/items-e2e-visual-01/README.md) | Implementado y verificado 2026-10-27; sin commit; suite completa no ejecutada |
| Ítems: formularios y catálogos asíncronos | Reproducción 4/4 FAIL; editor 32/32, frontend 313/313, Application 446/446 PASS; [evidencia](docs/evidence/items-forms-alignment-01/README.md) | Guardar/reabrir en ERP real verificado en [E2E visual](docs/evidence/items-e2e-visual-01/README.md) |
| Compras: conflictos de códigos | Frontend 767/767 y gates técnicos PASS; [evidencia](docs/evidence/purchases-code-conflicts-sync-01/README.md) | Validación previa, sin acreditar otro gate |
| Compras: avisos compactos de duplicados | Frontend 763/763, focal 37/37 PASS; [evidencia](docs/evidence/purchases-compact-code-conflicts-01/README.md) | Validación previa; capturas con límites documentados |
| Ítems: diagnóstico unificado de códigos | Application 423/423, PostgreSQL 22/22, frontend 755 y arquitectura 143/143 PASS; [evidencia](docs/evidence/items-code-conflicts-01/README.md) | Implementado; sin nueva ejecución |
| Compras: Internos provisionales | Application 63/63, frontend 86/86, PostgreSQL 11/11 PASS; [evidencia](docs/evidence/purchases-internal-barcodes-01/README.md) | Implementado; sin decisiones pendientes en esa entrega |
| Compras: desglose XML | Commits 478f5cc0b / 77f80985f; Domain 59, Application 121, frontend 77 y objetos SQL 2/2 PASS | Implementado; sin acreditar despliegue |
| Compras: vinculación estricta por proveedor | dc643c455; PostgreSQL 6/6, Application 100/100, selección manual 6/6 PASS | Implementado para la conciliación de recepción/código de proveedor; no exige que el producto, costo o cantidad operativos coincidan con el XML. Rige la regla única de Compras V1 indicada al inicio |
| Compras: productos pendientes compactos | 77f80985f; frontend 589/589 y PR-7 PASS; [evidencia](docs/evidence/purchases-pending-products-compact-01/README.md) | Implementado; excepción del modal retirada |
| Compras: modal Distribuir | Focal 16/16 y gates PASS; [evidencia](docs/evidence/purchases-distribute-cost-01/README.md) | Implementado; no amplía cálculo |
| Compras: validaciones comerciales | Focal 368 y gates PASS; [evidencia](docs/evidence/purchases-commercial-risk-01/README.md) | Observación histórica sobre precisión del costo mostrado, no resuelta en aquella consolidación; no constituye trabajo abierto tras el cierre global de Compras V1 |
| Design System: incidencias de línea | [Evidencia](docs/evidence/zh-ds-line-issues-01/README.md) | Capturas con límites de fuentes/iconos; sin nueva aceptación visual |
| Unificación de NC de compra | PostgreSQL 21/21 con SRI simulado + contabilización 6/6, API 24/24, Application 79/79, frontend 35/35; build/lint/TypeScript/arquitectura PASS | **CLOSED (2026-10-27)**; aceptación funcional expresa del propietario para el alcance implementado de [Compras §§6–7](docs/architecture/purchases.md#6-nota-de-crédito-del-proveedor--entrada-única), publicado en `51678b165`. Recuento frontend conciliado en [evidencia SSOT](docs/architecture/purchases.md#9-evidencia). El límite histórico externo de Gastos (516 > 514) ya no se observa: conteo puntual actual 514, techo 514; no acredita un nuevo gate completo. Sin nuevas pruebas, validación SRI real ni despliegue. |
| Anulación completa de compra | Validación focal PostgreSQL PASS | Implementada; calendario oficial y ventana interna Company siguen fuera del comportamiento operativo |

## Instalación inicial y GLOBAL

GREENFIELD-INSTALL: instalación única validada manualmente por el propietario en
`erp_zh_dev` (25/224/1048 INEC 2026 y SRI cargados). Oráculo PostgreSQL desechable:
212 tablas equivalentes salvo metadatos de procedencia/orden de columnas.
Infrastructure focal 256/256 y Architecture 2/2 PASS; suite previa 7371/7372,
snapshot OpenAPI corregido y focal 3/3 PASS. Regresión de arranque INEC 6/6 PASS.
No implica despliegue ni vuelve a autorizar recrear bases.
Instalación y pendientes normativos: [GLOBAL](docs/architecture/architecture.md#global-immutable-schema-global)
y [First Run](docs/architecture/first-run.md).
GLOBAL OFFICIAL-ALIGNMENT: Infrastructure 190/190, API 9/9, frontend 2/2 PASS;
ICE mixto representado en catálogo (65/65 PASS), sin integración de cálculo operativo.
Corrección Tabla 5: PostgreSQL 5/5, HTTP 1/1, frontend 46/46 PASS.

## Background Processing y despliegue

Implementación validada de catálogo/runner/locks/colas/host separado. Resultados de
los grupos originales solapados: 30/30, 19/19, 1/1, 20/20, 39/39 y 12/12 PASS;
no sumarlos como pruebas únicas. Aceptación posterior: API 20/20 e Infrastructure 4/4
con PostgreSQL 16 y SMTP simulado. La consulta de solo lectura del entorno anterior
observó siete recurring jobs, checkpoint durable y cero workers activos; no prueba
entrega SMTP/SRI ni un host local funcionando.
Fase D: Compose 4/4, focal 21/21 y PostgreSQL 4/4, imagen Linux y smoke Compose aislado PASS.
El arranque local sobre datos existentes no quedó acreditado; la aceptación aislada no lo sustituye.
Transición Coolify real pendiente de inspección, respaldo y autorización de operación.
No se instruye aplicar migraciones sustituidas. [Runbook](docs/deployment/README.md).
Collector del worker y ajuste de carga real pendientes de operación; no existe benchmark de producción.

## Contabilidad y Retenciones

Accounting: capacidades implementadas de continuidad 01–06, períodos 07, manuales 08,
reglas/reportes 11, ajustes 12A, caja 12C y cierre anual 12D documentadas en
[Accounting](docs/architecture/accounting.md). Son capacidades implementadas, no nuevos cierres.
Corrección de finalización SRI por job (2026-10-20): PostgreSQL focal 7 PASS registrados;
contabilización pendiente/fallida no equivale a anulación operativa fallida.
Retenciones: emisión, XML/RIDE, transmisión y anulación asistida implementados en el
alcance de [Backend](docs/architecture/backend.md); no quedan como tareas futuras genéricas.

## A3–A8 — CLOSED (2026-10-27)

Cierre documental y funcional aprobado expresamente por el propietario, con gate
independiente A5 **10/10 PASS en PostgreSQL real** comunicado en esta fase. Se conservan
los PASS ya acreditados de los demás casos, sin repetir pruebas.

| Caso | Evidencia focal acreditada | Estado |
|---|---|---|
| A3 — actualización atómica del borrador de venta | Application 24/24 + PostgreSQL 1/1 PASS | CLOSED |
| A4 — ICE/IRBPNR en devoluciones de venta | Application 7/7 PASS | CLOSED |
| A5 — búsqueda y selección por barcode de presentación | RED 2/2 FAIL esperados → GREEN PostgreSQL 10/10 PASS; gate independiente del propietario 10/10 PASS | CLOSED |
| A6 — guardas de bodega y carreras UI | Application 10/10 + PostgreSQL 6/6 PASS; carreras frontend PASS en el grupo indicado debajo | CLOSED |
| A7 — concurrencia de autorización de ventas | PostgreSQL 6/6 PASS | CLOSED |
| A8 — retry/idempotencia de autorización | PostgreSQL 13/13 + HTTP/PostgreSQL 3/3 PASS | CLOSED |

Frontend focal agrupado previo: 113/113 PASS (incluye autoselección de presentación y
carreras de búsqueda/bodega); no sumarlo como ejecuciones independientes por caso.
A5 conserva el fix de una línea y sus cuatro casos de regresión en
`InvoiceItemSearchRepositoryTests`; evidencias [RED](docs/evidence/a5-barcode-search-01/red.trx)
y [GREEN](docs/evidence/a5-barcode-search-01/green.trx). Contrato funcional únicamente en
[Backend](docs/architecture/backend.md#búsqueda-por-barcode-de-presentación-a5).
Validación del agente en copia temporal sin leer/copiar/compilar el archivo RED histórico;
revisión focal del diff y `git diff --check` PASS. Esta consolidación no ejecuta pruebas,
no acredita despliegue y no modifica otros cierres. Commit y push no realizados;
el propietario conserva su ejecución. CLOSED: no reauditar salvo BUG REAL relacionado.

## Cierres acreditados y límites

| Ámbito | Estado previamente registrado |
|---|---|
| A1 Ítems | CLOSED, 43cce57a9 |
| A2 costo negativo | CLOSED, 64e1b21ca |
| B1/B2 Inventario | CLOSED; evidencia en los bloques precedentes |
| First Run | Cerrado; SSOT en first-run.md |
| QA-INVENTORY-INFRA-SUITES-01 | CLOSED, 509ac6d75; PostgreSQL 39/39 PASS |
| Compras/Gastos/CxP/Pagos, cierre 2026-09-12 | LISTO / CERRADO para ese alcance; [matriz QA](docs/QA/PURCHASES-EXPENSES-PAYABLES-CLOSEOUT.md). No cierra ampliaciones posteriores ni Accounting global |
| CxC y cobros, cierre 2026-10-27 | **CLOSED** para el alcance de la sección precedente; [SSOT](docs/architecture/receivables.md) y [matriz QA](docs/QA/RECEIVABLES-COLLECTIONS-CLOSEOUT.md) |
| Pricing, BP, ElectronicDocuments e infraestructuras FROZEN | Conservan sus cierres y límites; [infraestructuras](docs/architecture/frozen-infrastructure.md) |
| A9 recovery comercial | **CLOSED (2026-10-27)**; cierre funcional aprobado expresamente por el propietario, exclusivamente para el alcance create-only de [Sales recovery](docs/architecture/backend.md#lotes-fairness-y-ownership). Evidencia PASS existente: PostgreSQL 19/19, guard 1/1, job 1/1, issuer 31/31, arquitectura 143/143 y gates técnicos. No incluye envío, reenvío ni nuevas funcionalidades; no acredita nuevas ejecuciones ni despliegue. |

A3–A8 quedan acreditados por el cierre aprobado en su sección precedente; la discrepancia
documental anterior queda resuelta, sin ampliar el alcance de A9.
AUTH sensitive logging: fix focal 21/21 PASS; sin modificar autenticación ni persistencia.
No usar resultados anteriores como evidencia de que el árbol actual pasó una suite.

## Riesgos y limitaciones vigentes

Registrados sin autorización de implementación; no constituyen trabajo abierto.

- **Aprobación documental:** elegir `SingleStep`/`MultiStep` en Políticas de documentos bloquea
  la confirmación de Gastos, porque no existe flujo de aprobación. Contrato:
  [security.md](docs/architecture/security.md#permisos-vs-política-de-flujo-documental-document-flow-policy-01).
  La aprobación es intención futura en [ROADMAP](docs/ROADMAP.md#etapa-1--completar-erp-core).
- **Comprobantes electrónicos sin respuesta concluyente (Caso #32, V1 aprobado 2026-11-04; límites aceptados):** se
  consultan durante el plazo de 24 h del SRI, nunca se reenvían; la conciliación manual solo registra evidencia
  y reconsulta. Límites V1 aceptados por el propietario (2026-11-04): un comprobante que no consta recibido
  permanece en "Requiere conciliación" y se escala al responsable fiscal o soporte, sin reenvío ni cierre
  manual (R32, D1; el reenvío explícito es intención futura en [ROADMAP](docs/ROADMAP.md#etapa-1--completar-erp-core)).
  Una retención anterior al ciclo de ADR-036 cuyo origen ya fue anulado admite evidencia, no consulta (D2);
  con el ciclo vigente la anulación del origen se bloquea mientras su comprobante es incierto. Verificación de
  solo lectura D3 (2026-11-04, `erp_zh_dev` Development): 0 registros heredados; otros entornos no verificados.
  Contrato: [backend.md](docs/architecture/backend.md#límites-y-finalización).
- **Comprobante electrónico que excede el tamaño admitido (R16):** se bloquea antes del envío y no tiene
  recuperación automática; Ventas no limita líneas (≈ 420 ítems en el peor caso medido). Decisión pendiente del
  propietario. Detalle: [matriz SRI §5.6](docs/sri/SRI-2.34-COMPLIANCE-CLOSURE.md#5-limitaciones-externas-y-puntos-blocked).
- **Logs de autenticación anteriores a la corrección de AUTH sensitive logging:** pueden
  contener el campo `successorHash` del evento de rotación de refresh token. No se acredita
  exposición ni incidente; su revisión o depuración depende de la operación de cada entorno.
- **Aislamiento entre empresas — límites conocidos tras SEC-03** (contrato:
  [security.md](docs/architecture/security.md#aislamiento-entre-empresas-del-mismo-tenant)):
  `CreateCompanyUserPreferences` es un consumidor interno sin marcador de
  empresa; `INV_E2` no cubre todos los módulos ni detecta un marcador TENANT puesto por error.
  Tras SEC-04 la resolución de permisos ya no usa la única membership cuando
  el header no tiene membership; la firma `IRuntimePermissionAuthorizer.IsAuthorizedAsync`
  conserva el parámetro `role`, sin efecto. Los perfiles de acceso son por empresa desde SEC-05.
  Retirado (2026-11-03): `UpdateCustomerRoleConfigValidator` (request TENANT) ya no revela
  códigos de otra empresa; SEC-04 rechaza con 403 un `X-Company-Id` sin membership activa antes
  del validator y, sin header, la consulta de catálogo no devuelve filas.
  Verificación de cobertura (2026-11-03): fuera de los namespaces de `INV_E2`, los requests que
  operan datos de una empresa declaran marcador o validan con el guard en el handler; el guardrail
  no impide que un request nuevo de esos módulos omita ambos. La edición empresarial de identidad
  opera solo sobre la empresa activa (`PUT /companies/profile`, sin id en el contrato) y exige
  `erp.companies.update` en ella (`CrossCompanyAdminPrivilegeHttpTests`,
  `CompanySettingsIsolationHttpTests`).
- **Seguridad — revocación de permisos con caché (SEC-06):** garantías y
  contrato en [security.md](docs/architecture/security.md#aislamiento-entre-empresas-del-mismo-tenant).
  Límites: (1) cumplir "Redis obligatorio con varias instancias" depende de que el despliegue declare
  `Redis:Required=true`; el repositorio no conoce la cantidad real de instancias. (2) Si Redis
  desaloja una marca de invalidación en curso (política de memoria `volatile-*`/`allkeys-*`) mientras
  Complete falló, la protección de ese alcance termina antes de los 900 s — excluido por el
  contrato `noeviction` verificado al arrancar. (3) En el alta de usuario
  (transacción ambiente) la invalidación se completa antes del commit externo; el usuario es nuevo y
  no tiene entradas previas. (4) La caché de navegación se invalida solo en el proceso local (no
  autoriza). (5) Escrituras de caché con más de 60 s entre la observación del sello y la escritura se
  descartan (más lecturas a BD, nunca más permisos). (6) Garantías solo operativas: no cambiar la
  configuración de Redis en caliente, no restaurar respaldos ni promover réplicas, monitoreo de
  memoria y alertas de disponibilidad; con `noeviction` y memoria llena los cambios de permisos
  responden 503 sin guardar. (7) Un Redis gestionado que bloquee `CONFIG` impide el arranque hasta
  aprobar una verificación equivalente. (8) El Redis de producción (Coolify) no está inspeccionado:
  si no cumple el contrato, la API no arrancará tras desplegar este cambio.

## Consolidación documental

2026-10-26: edición autorizada de documentos e índice ADR, sin lógica, pruebas funcionales,
base de datos, migraciones, capturas o logs. Publicada en `ba06799ac99b883bcca289d914c69f4cb261f672`;
[CI #1000](#inventario-v1--evidencia-ci-de-referencia) SUCCESS.
Trabajo abierto: [WORK_QUEUE](docs/agent/WORK_QUEUE.md). Futuro: [ROADMAP](docs/ROADMAP.md).
