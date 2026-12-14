# ADR-058 — Frontera de seguridad financiera de la integración (ZH-PLATFORM-F5-A)

**Fecha:** 2026-12-13
**Estado:** Aceptado (órdenes ZH-PLATFORM-F5-A, F5-B1, F5-B2 y F5-C del propietario). F5-A, F5-B1, F5-B2 y F5-C
están implementadas y versionadas en `18383da5e`. Verificación local del agente acreditada para F5-A, F5-B1 y
F5-B2; las pruebas de F5-C están creadas sin ejecución acreditada. Auditoría independiente, aceptación del
propietario y CI no acreditados para ninguna de las cuatro. F5 no está completada; F6 pendiente. Estado vigente en
[STATUS](../../STATUS.md#integración-zh-platform).
**Relacionados:** [ADR-ERP-001](ADR-ERP-001-core-independence.md), [ADR-ERP-002](ADR-ERP-002-platform-separation.md),
[contrato F0](../future-platform/ZH-ERP-PLATFORM-INTEGRATION-ARCHITECTURE-01.md) (F0-D03, F0-D08),
[decisiones Platform V1](../future-platform/ZH-PLATFORM-V1-APPROVED-DECISIONS.md) (D18, D19),
[ADR-057](ADR-057-automated-tenant-provisioning.md) (F4-B).

## Contexto

F0-D03 exige separar el acceso administrativo de integración del acceso financiero a la empresa emisora de ZH, y
F0-D08/D18/D19 que la facturación y los cobros SaaS se ejecuten exclusivamente sobre la empresa facturadora propia
de ZH, sin sesión humana, respetando contexto, caja, sucursal, punto de emisión y precondiciones. F2 dejó reservado
el tipo de identidad `Financial` (sin scopes ni operaciones) y protegidos los tenants de ZH frente a toda identidad
administrativa. F5-A prepara la frontera que usarán F5-B y F5-C; no factura ni cobra.

## Decisión

1. **Identidad `Financial` (configuración protegida, sin tablas).** Un cliente `Kind=Financial` exige exactamente
   un tenant (que debe figurar en `Integration:ProtectedTenantIds`), exactamente una empresa explícita, ningún
   comodín ni exclusión, y la sección `Finance` con `BranchId`, `CashRegisterId` y `EmissionPointId` explícitos, no
   vacíos y distintos. Cualquier desviación invalida el cliente al cargar (nunca autentica). Un cliente
   `Administrative` con sección `Finance` también es inválido. El ámbito administrativo de la identidad financiera
   es `IntegrationAccessScope.None`; el ámbito administrativo existente y la protección de los tenants de ZH frente
   a identidades administrativas no cambian.
2. **Scopes.** `integration.finance.context.read` (operación vigente) e `integration.finance.{invoices,collections}.
   {create,read}` (reservados para F5-B/F5-C, sin política ni endpoint). Solo una identidad `Financial` puede
   recibirlos y una `Financial` no admite scopes administrativos. Además, `HasScope` exige que el scope pertenezca a
   la familia del tipo de identidad (defensa en profundidad).
3. **Autorización por petición.** La política `integration-scope:integration.finance.context.read` exige el
   esquema `IntegrationBearer`, el requisito de identidad financiera (cliente vigente `Financial` con contexto) y el
   scope; todo se revalida contra la configuración vigente en cada petición (habilitación, versión de credencial,
   actor, scopes). Rechazo de identidad no financiera: 403 y evento `integration.finance.identity_denied` (4317).
4. **Contexto financiero explícito.** `IIntegrationCallerContext.Financial` expone el contexto solo desde la
   configuración del cliente vigente; nunca desde la petición. `FinancialIntegrationContextResolver` lo valida en
   cada consulta contra la persistencia con consultas explícitas (`AsPlatformQuery` + predicados de tenant/empresa/
   sucursal): tenant existente, empresa del tenant, sucursal de la empresa, caja de la sucursal, punto configurado =
   punto asociado vigente de la caja, de la empresa y con establecimiento en la sucursal. Si la caja cambia de punto,
   la configuración deja de ser válida (nunca se adopta otro punto ni otra secuencia).
5. **Configuración inválida ≠ indisponibilidad operativa.** Incoherencia con la persistencia → 409
   `INTEGRATION_FINANCE_CONTEXT_INVALID`, respuesta uniforme sin motivo; el motivo cerrado queda en la auditoría
   (`finance_context_invalid:<motivo>`). Contexto coherente → 200 con `availability` `Available`/`Unavailable`,
   `blockingCodes` y `warningCodes`: estados activos (tenant, empresa operativa, sucursal, caja, establecimiento,
   punto) y el checklist existente de company-readiness (`ICompanyOperationalReadinessResolver`) para esa sucursal
   y esa caja (ítems de áreas Ventas/Caja, y Facturación electrónica si el punto es electrónico). `Available` no
   autoriza ninguna factura ni cobro: F5-B/F5-C revalidan todo en su operación.
6. **Reutilización del contexto sin sustitución global.** Company-readiness depende en parte de los filtros globales
   y de `ICurrentCompany`. El resolver lo evalúa dentro de `JobExecutionContext` (mecanismo existente de contexto
   acotado) con el tenant y la empresa del ámbito, y aborta si el contexto ambiente no coincide exactamente.
   `FinancialIntegrationContextIsolationMiddleware` descarta `X-Company-Id` y `X-Branch-Id` en
   `/api/integration/v1/finance` para que ningún encabezado pueda desviar el ámbito. `ICurrentTenant`,
   `ICurrentCompany` e `ICurrentUser` no se sustituyen globalmente; no se simulan usuarios, JWT humanos, sesiones,
   roles AdminGlobal ni membresías; no se usa `Guid.Empty` como identidad operativa.
7. **Sin efectos.** La consulta no abre cajas, no crea sesiones, no consume secuenciales, no emite documentos ni
   escribe (`AsNoTracking`, sin `SaveChanges`); auditoría técnica sin secretos con el actor técnico.

## Consecuencias

- F5-B/F5-C dispondrán de un ámbito financiero único, validado por petición, sin acceso a empresas de suscriptores
  ni a endpoints operativos ordinarios (el token técnico sigue sin autenticar en el esquema humano).
- Standalone: sin la sección `Integration` nada cambia; la frontera financiera responde 401.
- **Identidad operativa:** los motores existentes de caja y ventas persisten un usuario operativo (p. ej.
  `CashSession.UserId` obligatorio, sesión abierta única por usuario). Principio aprobado en
  [F5-D13](../future-platform/ZH-ERP-PLATFORM-INTEGRATION-ARCHITECTURE-01.md#decisiones-complementarias-f5-f5-decisions-01);
  implementación en la sección F5-B1. Sin usuarios ficticios ni alteración de las invariantes de identidad humanas.
- Esta frontera materializa F5-D01, F5-D05, F5-D07 y F5-D13 (emisor por configuración protegida, aislamiento
  financiero, contexto bajo autoridad ERP, identidad de servicio dedicada).

## Decisión complementaria F5-B1 — identidad operativa de servicio y contexto de ejecución

8. **Tipo de identidad persistente** (`identity_users.kind`, baseline única): `Human` (todas las existentes) o
   `Service`, inmutable. La de servicio es persistente, activa y auditable, sin correo, sin contraseña utilizable,
   sin rol global y sin privilegios administrativos (membresía `User`). Se crea y revoca solo con el comando
   protegido de infraestructura (tenant protegido, actor humano AdminGlobalCore, `--confirm`), nunca durante una
   solicitud. No se crean actores ficticios ni se usa `Guid.Empty`.
9. **Exclusión IAM en puntos centrales, sin políticas duplicadas:** búsquedas interactivas solo humanas (login, login
   global, recuperación e IAM por username con la misma respuesta antienumeración); invariante de dominio de
   contraseña; `AccessTokenService` sin tokens humanos; persistencia de refresh tokens, `UserSession`, membresías y
   roles globales rechazada para servicios (`InteractiveIdentityGuard`); `IamIdentityScope` la trata como no
   administrable (no se puede convertir en humana ni ampliar su ámbito). Su actividad sigue visible en auditoría.
10. **Vinculación con F5-A:** `Finance:OperatorUserId` en la configuración protegida (nunca de headers, body ni query),
    distinto del actor técnico. `FinancialContextValidator` (compartido por la consulta y la ejecución) revalida en cada
    uso identidad técnica, contexto F5-A, identidad operativa (existente, de servicio, sin rol global, membresía `User`
    exclusiva), membresía activa, perfil existente, activo y del tenant/empresa configurados (F5B1-02), sucursal
    autorizada y sesión de caja; falla cerrado.
11. **Contexto de ejecución** (`IFinancialOperationExecutor` + `FinancialExecutionContext`): `AsyncLocal` acotado y no
    anidable que los cuatro servicios de contexto leen con prioridad sobre la petición; ámbito de DI propio; pipeline
    MediatR con `CompanyAccessGuard`/`BranchAccessGuard`; solo operaciones de una lista cerrada, con el scope técnico
    de la operación concedido en el token y en la configuración vigente (F5B1-01, misma validación que F2/F5-A) y el permiso
    `perm:*` de la identidad operativa (sin bypass Admin); actor técnico y operativo auditados por separado (4318).
    Peticiones humanas, Standalone y jobs no cambian (sin contexto financiero activo el comportamiento es idéntico).
12. **Caja dedicada:** solo la sesión abierta de la identidad operativa en la caja, sucursal y punto configurados;
    nunca una sesión ajena. Lista cerrada F5-B1: `OpenCashSessionCommand` en cero sobre la caja configurada (scope
    `integration.finance.invoices.create`, permiso `caja.open`; un cliente con solo `context.read` no la ejecuta; sin
    efectivo físico). La automatización del ciclo de apertura/cierre y los arqueos quedan para F5-B2; la consulta F5-A
    sigue siendo de solo lectura.

## Decisión complementaria F5-B2 — facturación electrónica integrada

13. **Contrato:** `POST /api/integration/v1/finance/invoices` (`integration.finance.invoices.create`) y
    `GET …/invoices/{externalOperationId}` (`…invoices.read`, solo lectura), identidad `Financial`, ámbito autorizado y
    permisos operativos efectivos (`sales.view`, `sales.create`, `sales.update`, `caja.open`). La solicitud trae la
    obligación (id externo estable), cliente, fecha, referencia y período, condición de pago y líneas de servicios
    (cantidad, precio comercial, descuento). Tenant, empresa, sucursal, caja, punto (electrónico), identidad operativa,
    comprobante 01, IVA del ítem, forma de cobro Crédito y su forma de pago SRI, secuencial y contabilización los
    resuelve el ERP; no se aceptan sustituciones.
14. **Ejecución:** solo por `IFinancialOperationExecutor` y MediatR; lista cerrada ampliada con
    `CalculateSalesInvoiceQuery` (lectura, fija el saldo con el motor), `CreateSalesDraftCommand` (factura 01 de
    servicios a crédito: un único "pago" con la forma de cobro Crédito como marcador de cartera, sin efectivo ni
    detalles de cobro), `AuthorizeSalesInvoiceCommand` (idempotente) y la lectura del resultado. Sin cobros, sin
    inventario, sin motores paralelos; la transmisión electrónica y su recuperación son las existentes.
15. **Correlación persistente** (`financial_invoice_correlations`, baseline única): única por `external_operation_id`
    en toda la instalación y por factura; conserva emisor y contexto originales, identidad técnica y operativa, huella
    canónica (SHA-256), borrador/factura, estado (`Received`, `DraftCreated`, `Authorized`, `Rejected`), intentos,
    fallo y evidencia temporal. Misma obligación y contenido → recupera; contenido distinto → 409; otra empresa → 409
    sin redirección (F5-D06); concurrente → 409 en proceso (arrendamiento por fila con `UPDATE` condicional, sin
    transacciones abiertas durante el SRI). La identidad de la obligación no depende de credenciales. Un rechazo
    solo admite contenido corregido (nueva huella) si un `UPDATE` atómico comprueba que no existe borrador vinculado;
    con borrador vinculado se conserva la huella original, contenido distinto → 409 y solo se recupera esa operación
    (F5B2-03).
16. **Vínculo y recuperación (F5B2-01/02):** el borrador queda vinculado a su correlación por la columna técnica
    inmutable `sales_invoices.financial_correlation_id` (índice único parcial `ux_sales_invoices_financial_correlation`),
    fijada solo por el servidor en el mismo `INSERT` del borrador: el ejecutor financiero la toma de una correlación
    existente del mismo tenant/empresa no autorizada y la propaga por su contexto; ni el body ni el endpoint ordinario de
    Ventas pueden fijarla. Si el arrendamiento vence con el ejecutor original activo, el segundo borrador lo rechaza la
    base de datos y el ejecutor anterior no puede marcar la correlación (`MarkDraft` exige su arrendamiento y el vínculo).
    El `INSERT` del borrador y su marca en la correlación ocurren en una transacción corta que bloquea la fila solo con
    el arrendamiento vigente y la huella esperada (también exigida al adquirir el arrendamiento): la reapertura de un
    rechazo con otra huella queda serializada y un ejecutor rezagado no persiste contenido antiguo.
    Notas y referencias comerciales nunca son autoridad de recuperación. Una factura ya
    autorizada se devuelve sin consumir secuencial; los estados electrónicos se leen en vivo (pendiente, autorizado,
    rechazado) y `sriAuthorized` solo es true con autorización definitiva. Un rechazo sin borrador se puede reenviar
    con contenido corregido.
17. **Caja dedicada:** se reutiliza la sesión compatible del operador o se abre en cero (aperturas concurrentes:
    un ganador, los demás la reutilizan). **No se automatiza el cierre** (no hay condición segura sin arqueo
    automatizado): la sesión permanece abierta e identificable; su cierre queda como decisión operativa pendiente.
18. **Fundamento normativo (documental):** LRTI art. 61 num. 6; Reglamento de Comprobantes de Venta art. 17 lit. e;
    transmisión electrónica inmediata aplicable desde enero de 2026. La emisión no se condiciona al cobro; Platform
    determina la obligación y el ERP valida la emisión con sus mecanismos. Confirmación profesional y de vigencia
    consolidada pendiente antes de producción; motores tributarios sin cambios.
19. **Alcance V1 (F5-DECISIONS-02):** cada solicitud corresponde a una factura revisada y confirmada expresamente por
    un operador autorizado de Platform ([F5-D10](../future-platform/ZH-ERP-PLATFORM-INTEGRATION-ARCHITECTURE-01.md#decisiones-complementarias-f5-f5-decisions-01));
    la recuperación idempotente solo devuelve o completa esa misma factura y nunca autoriza otra. Facturación masiva o
    automática programada: FUTURE.

## Decisión complementaria F5-C — cobros integrados

20. **Contrato:** `POST /api/integration/v1/finance/collections` (`integration.finance.collections.create`) y
    `GET …/collections/{externalOperationId}` (`…collections.read`, solo lectura y sin efectos financieros), identidad
    `Financial`, ámbito autorizado y permisos operativos efectivos (`finance.create`, `finance.view`). La solicitud trae
    la operación (id externo estable), la obligación facturada por F5-B2, importe, fecha, forma de pago ERP, cuenta
    bancaria receptora, referencia y, opcionalmente, la aplicación por cuotas (por número). Cliente, empresa, factura,
    cartera e identificadores de cuota los resuelve el ERP en la empresa facturadora vigente; nunca otra empresa.
21. **Reutilización del motor:** solo `RegisterCollectionCommand` por `IFinancialOperationExecutor` y MediatR; la lista
    cerrada se amplía exclusivamente con ese comando (scope `collections.create`, permiso `finance.create`; rechaza
    `CashRegisterId` y exige cuenta bancaria, forma de pago e intención) y con la lectura del resultado. Transacción,
    bloqueo de CxC, validaciones de saldo y cuota, distribución por vencimiento, `CollectionIntentV1`,
    `CanonicalRequestFingerprint`, contabilización (`CollectionApplied` con la cuenta contable de la cuenta bancaria) y
    precisión monetaria son los existentes, sin cambios.
22. **Correlación mínima** (`financial_collection_correlations`, baseline única): única por `external_operation_id` en
    la instalación y por `client_request_id`; fija al registrarse el `ClientRequestId` estable del motor, la empresa
    original, la obligación facturada (FK a su correlación F5-B2), la factura y la cartera, la identidad técnica y
    operativa, la huella canónica (`f5c.v1`), intentos y último motivo de rechazo. El cobro no se duplica en la
    correlación: se lee en vivo por la intención. **Sin arrendamientos**: el registro usa `INSERT … ON CONFLICT DO
    NOTHING` y la barrera definitiva de escritura es el índice único `(tenant_id, client_request_id)` del motor en el
    mismo SaveChanges que cobro, CxC, asiento y outbox. Misma operación y contenido → el cobro existente (secuencial,
    concurrente, respuesta perdida, rotación de credenciales); contenido distinto → 409 (un contenido corregido exige
    otro id externo); otra empresa → 409 sin redirección (F5-D06), la consulta responde 404. Una solicitud nueva
    inválida no deja efectos.
23. **Destino y cartera:** solo formas de cobro activas no físicas, no crédito, de transferencia o tarjeta, y cuentas
    bancarias activas de la empresa con cuenta contable imputable; nunca efectivo, cajas humanas, destinos ajenos ni
    cuentas de sustitución, y sin abrir ni cerrar sesiones de caja. Cobro total, parcial o por cuotas; nunca superior
    al saldo; sin conversión de excedentes en anticipos.
24. **Resultado:** cobro, empresa original, factura y cartera, importe registrado y aplicado, saldo oficial vigente,
    estado vigente del cobro y asiento si existe. El ERP no calcula vigencias ni renueva suscripciones (Platform
    decide). **Pendientes fuera del contrato inicial:** reversas, anticipos, retenciones, conciliación bancaria y una
    lista de cuentas bancarias autorizadas por cliente técnico; se tratan con los procedimientos ordinarios del ERP.

## Verificación

Pruebas `FinancialIntegrationContextHttpTests` (PostgreSQL real), `FinancialIntegrationContextHandlerTests`,
`IntegrationClientRegistryTests` (identidad financiera) y el guardrail de un scope por operación de
`IntegrationSecurityHttpTests`. F5-B1: `FinancialServiceIdentityHttpTests` (PostgreSQL real), `IdentityUserKindTests`,
`AccessTokenServiceTests`. F5-B2: `FinancialInvoiceIntegrationHttpTests` (PostgreSQL real, SRI simulado en firma, certificado y SOAP).
F5-C: `FinancialCollectionIntegrationHttpTests` (PostgreSQL real) y `FinancialCollectionIntegrationTests`. Contrato: [contracts.md](../architecture/contracts.md#frontera-financiera--apiintegrationv1finance-zh-platform-f5-a);
seguridad: [security.md](../architecture/security.md#frontera-financiera-zh-platform-f5-a).
