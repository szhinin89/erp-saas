# ZH ERP ↔ ZH Platform — Contrato arquitectónico de integración F0

**Identificador:** ZH-ERP-PLATFORM-INTEGRATION-ARCHITECTURE-01
**Fecha:** 2026-12-11
**Estado:** F0-D01–F0-D09 y principio ERP FIRST aprobados por el propietario en conversación; formalización normativa en repositorio pendiente.
**Alcance:** preparación del ERP para integrar ZH Platform V1, sin reabrir el alcance funcional del ERP.
**Implementación:** no autorizada por este documento.

## 1. Propósito y autoridad

Este registro complementa `ZH-PLATFORM-V1-APPROVED-DECISIONS.md` (D01–D20), que define el producto comercial. F0 define las condiciones arquitectónicas que deben cumplir los ajustes del ERP. Ambos documentos deben conservarse juntos. Las decisiones aquí recogidas no sustituyen silenciosamente las ADR vigentes: cualquier incompatibilidad deberá conciliarse formalmente antes de implementar.

El ERP es el producto operativo principal. Platform administra exclusivamente el negocio comercial SaaS. La integración debe permitir vender el ERP como servicio y también instalar el mismo producto en infraestructura privada del cliente sin conexión a Platform.

## 2. Principio rector aprobado — ERP FIRST

> ERP ZH es el producto principal y prioritario. Toda integración con ZH Platform deberá preservar su independencia, estabilidad, seguridad, rendimiento e integridad funcional. Las necesidades comerciales de Platform no tendrán precedencia sobre las reglas operativas, fiscales, contables ni arquitectónicas del ERP.

- Platform se adapta al ERP; si un requisito comercial entra en conflicto con una garantía operativa, se rediseña la integración, no se debilita la garantía.
- Se preservan Compras, Ventas, Facturación electrónica, Inventarios, Costos, Finanzas, Cartera, Contabilidad, seguridad, perfiles, permisos, precisión decimal y demás capacidades aprobadas.
- No se duplican motores ni se introducen refactorizaciones generales. Cada cambio deberá ser mínimo, delimitado, justificado y autorizado.
- La modalidad independiente conserva el comportamiento actual; la modalidad SaaS añade controles comerciales expresamente definidos, sin cambiar las reglas de ejecución de las operaciones permitidas.
- No se acepta una degradación significativa del rendimiento. Se deberá medir el impacto de las intervenciones relevantes frente a una referencia representativa del ERP; los umbrales concretos quedan pendientes de diseño.
- No avanzar a una fase posterior si la intervención introduce regresiones en el ERP. Una garantía no se declara satisfecha sin evidencia.
- Se priorizan la estabilidad del ERP y sus requisitos obligatorios de primera salida a producción; Platform no convierte sus pendientes de integración en faltantes funcionales de ERP V1 ni en requisitos automáticos de producción del ERP independiente.

## 3. Decisiones arquitectónicas aprobadas

### F0-D01 — Independencia y modalidades de funcionamiento

ERP ZH tendrá un único código fuente, con dos modalidades de despliegue:

| Aspecto | Independiente (Standalone) | SaaS administrado (ManagedSaaS) |
|---|---|---|
| Código y capacidades operativas | Mismo ERP | Mismo ERP |
| Infraestructura | Propia del cliente, incluso aislada de Platform | Administrada por ZH |
| Dependencia de Platform | Ninguna | Recepción de autorizaciones comerciales |
| Restricciones comerciales de Platform | No aplican | Aplican por tenant |
| Seguridad, contexto, reglas fiscales y contables | Obligatorias | Obligatorias |
| Aprovisionamiento manual existente | Conservado | Automatización adicional, sin vías de evasión |

- La instalación independiente debe iniciar y operar sin credenciales, servicios, DNS, API, disponibilidad ni sincronización de Platform. No exige registrar una suscripción comercial en Platform.
- Los mismos módulos, reglas, permisos, validaciones y aislamiento siguen disponibles conforme a su configuración operativa existente. No habrá bifurcaciones del producto por modalidad.
- La modalidad se protege mediante configuración de despliegue bajo control del operador de infraestructura, nunca mediante formularios o perfiles ordinarios del suscriptor. No debe existir una transición automática de SaaS a independiente por un fallo de comunicación.
- `Standalone` y `ManagedSaaS` son nombres conceptuales, no claves de configuración ya implementadas. El arranque, la validación de configuración y las transiciones autorizadas quedan por especificar.
- Autonomía respecto de Platform no equivale a operación totalmente desconectada de Internet: SRI y otros servicios externos propios del ERP conservan sus requisitos de conectividad.
- El licenciamiento de instalaciones privadas queda fuera del diseño actual; no se introducirá una dependencia obligatoria de Platform para resolverlo.
- Deben probarse las dos modalidades, incluida una instalación independiente sin conexión a Platform.

### F0-D02 — Dirección de integración y proyección local

- ERP y Platform conservan aplicaciones, repositorios, proyectos, autenticación y bases de datos lógicas independientes. No comparten entidades de dominio, DbContexts, tablas de negocio ni credenciales, ni referencias de compilación cruzadas.
- Toda comunicación entre ambos productos es iniciada por Platform hacia ERP por la API segura y versionada `/api/integration/v{n}/*`. Las respuestas y consultas de estado por Platform no constituyen una dependencia ERP → Platform.
- Platform es la autoridad de los derechos comerciales efectivos y publica al ERP una proyección técnica local de capacidades, límites y condiciones de vigencia necesarias para aplicarlos.
- ERP verifica y aplica la última proyección válida sin consultar a Platform en cada operación. No calcula planes, precios, complementos, suscripciones ni renovaciones.
- Platform no accede directamente a repositorios, entidades, tablas ni otros internals del ERP. Las nuevas necesidades se resuelven mediante contratos versionados en la frontera de integración.
- En modalidad independiente no se exige proyección comercial ni conexión a Platform.
- El formato, almacenamiento técnico, atomicidad de actualización, sincronización y tratamiento de inconsistencias se especificarán posteriormente. No se fija un esquema físico ni un endpoint nuevo en F0.

### F0-D03 — Seguridad de integración

- Identidades técnicas independientes de usuarios ordinarios, administradores ERP y operadores de Platform. No automatizar con credenciales de `AdminGlobalCore` ni simular una sesión humana.
- Autenticación entre aplicaciones mediante HTTPS, tokens de vigencia limitada, credenciales revocables y permisos mínimos específicos por operación.
- Validar identidad, autorización y ámbito de tenant/empresa para cada operación. Separar el acceso administrativo de integración del acceso financiero a la empresa emisora de ZH.
- La identidad facturadora no recibe por defecto acceso financiero a las empresas de suscriptores. Ser operador comercial no concede acceso a datos operativos de clientes.
- Auditar las modificaciones comerciales y operaciones técnicas; conservar trazabilidad del actor, ámbito y resultado sin exponer secretos.
- No exigir credenciales de Platform en instalaciones independientes.
- Reutilizar los mecanismos de seguridad existentes donde corresponda. El método concreto de emisión, renovación, revocación, rotación y alcance de tokens queda pendiente de F2.
- **F2 (2026-12-12, IMPLEMENTADO, pendiente de auditoría y CI):** mecanismo concreto en [Seguridad § Identidad técnica de integración](../architecture/security.md#identidad-técnica-de-integración-zh-platform-f2--implementado-pendiente-de-auditoría-y-ci); contrato HTTP en [contracts.md](../architecture/contracts.md#integration-api--apiintegrationv1).

### F0-D04 — Vigencia, contingencia y continuidad

- Cada proyección debe ser verificable, versionada y contar con fechas de emisión y vencimiento. Proteger contra manipulación y aplicación de versiones antiguas.
- Si Platform no está disponible, ERP utiliza la última proyección válida. No debe interrumpir operaciones normales exclusivamente por una caída transitoria de Platform.
- Una vez vencida la proyección, se admite un período de contingencia configurable y limitado. Agotado este, se restringen nuevas operaciones comerciales y se conserva la consulta y exportación histórica conforme a permisos y seguridad.
- Una suspensión comercial expresa no puede ser anulada por la contingencia de conectividad. El período de gracia comercial por impago (D11) y la contingencia técnica son distintos.
- Una proyección ausente o inválida en modalidad SaaS no concede acceso ilimitado. Se preservan únicamente los accesos y procesos autorizados por la política correspondiente.
- Los procesos obligatorios ya iniciados deben poder concluir: autorización electrónica pendiente, contabilización pendiente, generación y entrega de documentos vinculados a operaciones existentes. No se eliminan datos ni se dejan hechos fiscales o contables incompletos por un bloqueo comercial.
- Al restablecerse la comunicación, Platform actualiza la proyección mediante la API y ERP recupera automáticamente el funcionamiento autorizado, sin llamadas ERP → Platform.
- En modalidad independiente no aplican vencimientos, contingencias ni restricciones de Platform.
- Duraciones, tolerancia de reloj, protección de integridad, rechazo de versiones obsoletas, política exacta de restricción y excepciones de continuidad deberán definirse en F3. No se aprueban aquí valores numéricos ni mecanismos criptográficos específicos.
- **F3 (2026-12-12, IMPLEMENTADO, pendiente de auditoría y CI):** decisiones A–E del propietario y mecanismo en [ADR-055](../decisions/ADR-055-commercial-entitlements-local-enforcement.md) y [Seguridad § Cumplimiento comercial](../architecture/security.md#cumplimiento-comercial-por-tenant-zh-platform-f3): vigencia 48 h (1–72 h), publicación cada 6 h e inmediata ante cambios, contingencia 72 h (0–168 h), tolerancia de reloj 5 min; suspensión expresa nunca suavizada; correcciones vinculadas (A), consulta histórica (B) y alcance de la suspensión (C); exención explícita de tenants propios de ZH (D).

### F0-D05 — Capacidades comerciales y permisos operativos

Platform establece el techo comercial del tenant. ERP mantiene su RBAC, roles, perfiles, permisos y contexto operativo. El acceso efectivo exige capacidad comercial habilitada (solo SaaS), permiso operativo correspondiente y contexto válido de tenant, empresa y sucursal cuando aplique.

- `KernelRegistry` es la base oficial del catálogo funcional. Aprovechar `FeatureKey` y `RequiresExternalEntitlement` donde proceda; no crear otro inventario de pantallas desconectado del registro existente.
- Definir claves estables y distinguir formularios, capacidades, operaciones, dependencias y procesos internos obligatorios. Una pantalla no equivale necesariamente a una capacidad comercial aislable.
- Las restricciones deben reflejarse en menú, formularios, rutas, asignación y auditoría de permisos y, obligatoriamente, en el backend. Ocultar un menú no constituye control de acceso.
- El administrador del tenant SaaS está sujeto al techo contratado; no puede eludirlo por su rol. No sustituir ni debilitar el aislamiento o las reglas de autorización del ERP.
- Las capacidades contratadas no conceden automáticamente permisos a usuarios. Conservar las asignaciones previamente existentes cuando un plan pierde una capacidad, pero bloquear su utilización y nuevas asignaciones incompatibles mientras permanezca restringida.
- No comercializar como interruptores procesos internos imprescindibles para seguridad, auditoría, precisión, fiscalidad, integridad y contabilización. Por ejemplo, restringir pantallas contables no desactiva el asiento que corresponda según la configuración contable vigente.
- Las instalaciones independientes conservan la semántica actual de perfiles y permisos.
- F1 definirá el catálogo real y dependencias; F3 definirá los puntos de cumplimiento, invalidación de cachés y cobertura de operaciones. No se asume que cada pantalla pueda restringirse ya de forma individual.

### F0-D06 — Límites comerciales

- Platform determina límites efectivos por tenant; ERP cuenta la utilización real de recursos y aplica el control en backend.
- Recursos iniciales: empresas, usuarios, sucursales y bodegas. Los límites admiten valores numéricos o ilimitado explícito. Productos, clientes, proveedores, facturas, compras y movimientos contables no tendrán límites comerciales cuantitativos iniciales (D08).
- La suscripción corresponde al tenant; sus empresas conservan sus propios ámbitos operativos. No se introduce contratación por empresa dentro de un tenant en V1.
- Validar creación y reactivación por cualquier vía, incluidas API y automatizaciones, de forma segura ante solicitudes concurrentes. Platform consulta utilización real mediante API.
- Una reducción de plan o complemento exige regularizar previamente el exceso conforme a D12. No eliminar, desactivar arbitrariamente ni perder recursos o datos por un cambio comercial.
- Mantener reglas de negocio, identidad y administración de recursos existentes. En modalidad independiente no se aplican límites comerciales de Platform.
- F4 resolverá qué usuarios y estados cuentan, agregación de sucursales/bodegas, recursos iniciales obligatorios, ámbitos de conteo, concurrencia y tratamiento de cambios de límites. No se fijan cifras reales de planes.

### F0-D07 — Aprovisionamiento automatizado

- Platform registra el cliente y solicita la preparación del tenant, empresa y administrador mediante integración segura.
- Reutilizar servicios de creación de tenants, empresas, usuarios, perfiles, permisos y bootstrap de configuración existente. No duplicar la inicialización ni omitir sus invariantes.
- Aplicar las capacidades y límites autorizados antes de habilitar acceso operativo SaaS. Una preparación incompleta no habilita al cliente.
- Invitar al administrador mediante un mecanismo seguro de establecimiento de credenciales; no generar ni intercambiar contraseñas por canales inseguros.
- El proceso debe ser idempotente, recuperable y auditable: repetir una solicitud o reanudar una etapa fallida no duplica tenant, empresa, usuario ni configuración.
- Preservar aislamiento, precondiciones operativas y tributarias. El aprovisionamiento exitoso no equivale a habilitación automática de facturación electrónica ni a autorización de producción.
- Conservar el flujo manual existente para instalaciones independientes. En modalidad SaaS ninguna vía manual debe eludir el control comercial.
- F4 concretará contratos, identidad del actor, invitaciones, correlaciones, transacciones, estados de preparación, recuperación y activación.
- **F4-B (2026-12-12, IMPLEMENTADO, pendiente de auditoría y CI):** [ADR-057](../decisions/ADR-057-automated-tenant-provisioning.md) y [Seguridad § Aprovisionamiento automatizado](../architecture/security.md#aprovisionamiento-automatizado-zh-platform-f4-b).

### F0-D08 — Facturación y cobros integrados

- Platform administra la obligación comercial: importe, período, concepto, contratación y renovación. ERP es la autoridad de factura electrónica, XML/RIDE, cartera, cobro financiero, destino financiero y contabilización.
- Cada factura de una obligación recurrente se solicita al ERP de forma manual, individual y supervisada (F5-D10), conforme al ciclo y momento tributario aplicable; no se condiciona indiscriminadamente al pago (D18). Verificar normativa oficial antes del contrato definitivo.
- Las operaciones se realizan exclusivamente sobre la empresa facturadora propia de ZH, mediante identidad técnica autorizada y alcance financiero específico. Nunca sobre las empresas de suscriptores por el solo hecho de administrar su suscripción.
- Reutilizar clientes, catálogo de servicios, ventas, impuestos, emisión electrónica, cartera, cobros, destinos financieros y contabilidad existentes. No introducir un motor fiscal, contable o financiero paralelo en Platform.
- La ejecución en ERP de cada solicitud confirmada opera mediante identidad de servicio, sin sesión humana ERP abierta, respetando contexto, caja, sucursal, punto de emisión y precondiciones fiscales y financieras. No simular sesión ni omitir validaciones.
- El operador registra el cobro una sola vez en Platform; ERP procesa el hecho financiero. Platform conserva seguimiento comercial, consulta resultados y confirma renovación cuando el resultado financiero verificado cumple las condiciones acordadas (D19).
- Facturas, cobros y efectos contables deben resistir reintentos y fallos sin duplicados; vincular la obligación comercial y las identidades de los hechos ERP. Platform consulta estados y resultados mediante la API.
- Preservar los procesos normales de facturación/cobros y la autonomía de instalaciones independientes. El ERP no almacena modelos de planes, suscripciones, tarifas ni ciclos comerciales como lógica propia.
- F5 concretará el contexto de ejecución, identificación de clientes y servicios, emisión, consulta de estados, reintentos, correlaciones, conciliación, pagos parciales, anticipos, reversas, diferencias y tratamiento tributario. La viabilidad exacta del flujo automatizado debe comprobarse con el código vigente.
- **F5-A (2026-12-13, IMPLEMENTADA, pendiente de auditoría):** frontera de seguridad financiera (identidad `Financial`, scopes y consulta del contexto facturador) en [Seguridad § Frontera financiera](../architecture/security.md#frontera-financiera-zh-platform-f5-a) y [ADR-058](../decisions/ADR-058-financial-integration-security-boundary.md). Decisiones complementarias: [F5-D01–F5-D16](#decisiones-complementarias-f5-f5-decisions-01). **F5-B1 (2026-12-13, IMPLEMENTADA, pendiente de auditoría):** identidad operativa de servicio y contexto de ejecución validado ([Seguridad § F5-B1](../architecture/security.md#identidad-operativa-de-servicio-y-contexto-de-ejecución-zh-platform-f5-b1)). **F5-B2 (2026-12-13, IMPLEMENTADA, pendiente de auditoría):** facturación electrónica integrada ([Seguridad § F5-B2](../architecture/security.md#facturación-electrónica-integrada-zh-platform-f5-b2)). **F5-C (2026-12-13, IMPLEMENTADA, pendiente de verificación y auditoría):** cobros bancarios integrados ([Seguridad § F5-C](../architecture/security.md#cobros-integrados-zh-platform-f5-c)). Pendiente: F6.

### F0-D09 — Gobernanza y validación obligatoria

- Respetar Clean Architecture, CQRS, reglas de dependencia, aislamiento multitenant/multiempresa, seguridad, SSOT y guardrails del repositorio.
- Preservar las 75/75 capacidades funcionales V1 y 43/43 del núcleo operativo aprobadas; no volver a abrir módulos cerrados por conveniencia de Platform.
- Delimitar las extensiones de integración mediante autorización expresa. Si una intervención requiere modificar una garantía o comportamiento existente, detenerse y justificarla antes de actuar.
- Probar por fase la modalidad independiente sin Platform, la modalidad SaaS, restricciones no evadibles, aislamiento, recuperación y no duplicación de operaciones cuando corresponda.
- Ejecutar pruebas focalizadas, contratos, guardrails y regresiones proporcionales al cambio. No repetir pruebas previamente aprobadas cuyo alcance no cambió; no confundir esta regla con omitir pruebas necesarias de una modificación nueva.
- Revisar de forma independiente el diff y evidencias del agente. No aprobar una fase con regresiones o incumplimientos del contrato.
- No autorizar código, migraciones, commit, push, merge ni despliegue automáticamente por la aprobación de este documento. Mantener el proceso vigente de aprobación del propietario.
- ERP funcionalmente cerrado no equivale a ERP productivamente habilitado; los requisitos tributarios, contables, seguridad y despliegue pendientes conservan su autoridad.

### Decisiones complementarias F5 (F5-DECISIONS-01)

Aprobadas por el propietario (2026-12-13). Complementan F0-D03, F0-D08, D18 y D19 sin sustituirlos; son la fuente única de estas decisiones (los demás documentos solo las referencian).

- **F5-D01 — Configuración independiente del emisor.** Ningún RUC, tenant, empresa facturadora o identidad operativa estará fijado en código.
- **F5-D02 — Sustitución controlada.** La empresa facturadora podrá sustituirse mediante configuración protegida, sin reconstruir las aplicaciones.
- **F5-D03 — Integridad histórica.** Cada operación financiera conservará su empresa emisora y contexto de origen.
- **F5-D04 — Independencia de suscriptores.** Cambiar la empresa facturadora no modificará los tenants ni datos operativos de los suscriptores. La continuidad contractual deberá gestionarse cuando corresponda.
- **F5-D05 — Aislamiento financiero.** Cada identidad técnica financiera estará restringida a un único tenant protegido y una única empresa facturadora autorizada. Sin comodines ni acceso financiero a empresas de suscriptores.
- **F5-D06 — Recuperación histórica.** Los reintentos, consultas, cobros y correcciones de operaciones anteriores no se redirigirán automáticamente a otra empresa emisora.
- **F5-D07 — Configuración reutilizable.** ERP es autoridad sobre empresa, sucursal, establecimiento, caja, punto de emisión, identidad operativa y requisitos fiscales. Platform consulta el contexto autorizado y no sustituye estos parámetros arbitrariamente.
- **F5-D08 — Servicios facturables.** Platform vincula planes y complementos con servicios existentes de la empresa facturadora ERP. Platform determina el precio comercial contratado; ERP valida y calcula impuestos, importes fiscales y contables.
- **F5-D09 — Periodicidad comercial.** Platform administra ciclos mensuales, trimestrales, semestrales, anuales y demás períodos comerciales autorizados.
- **F5-D10 — Emisión manual, individual y supervisada (F5-DECISIONS-02).** En ZH Platform V1 la facturación de obligaciones comerciales es exclusivamente manual, individual y supervisada: (1) Platform identifica las obligaciones pendientes; (2) un operador autorizado revisa cada obligación individualmente; (3) el operador confirma expresamente cada nueva factura; (4) Platform envía una solicitud individual al ERP; (5) Platform consulta el resultado y recupera de forma idempotente la misma solicitud. La recuperación o el reintento de una solicitud previamente confirmada solo puede devolver o completar esa misma factura; nunca autoriza una factura nueva. FUTURE (fuera de V1): facturación manual masiva, facturación automática programada y cualquier emisión de nuevas facturas sin intervención humana. Se mantienen las periodicidades comerciales (F5-D09) y la infraestructura de integración, idempotencia y recuperación.
- **F5-D11 — Idempotencia.** Cada obligación se procesa individualmente, con correlación persistente y recuperación segura. Una misma obligación no podrá generar facturas duplicadas.
- **F5-D12 — Concurrencia controlada.** Preservar secuenciales, integridad transaccional, rendimiento y límites operativos del ERP. No utilizar transacciones que agrupen varias obligaciones ni que permanezcan abiertas durante la comunicación con el SRI.
- **F5-D13 — Contexto operativo dedicado.** La ejecución integrada en ERP utilizará una identidad de servicio no interactiva, persistente y auditable, con caja dedicada y respeto íntegro de las invariantes existentes. Su implementación concreta y la gestión de apertura/cierre permanecen pendientes de diseño técnico (F5-B1).
- **F5-D14 — Seguimiento individual.** Platform conserva el seguimiento comercial de cada obligación; ERP es autoridad sobre el resultado fiscal y financiero. Los fallos individuales no bloquearán innecesariamente otras operaciones. Los fallos globales deberán detener nuevas emisiones afectadas.
- **F5-D15 — Conexiones versionadas.** Platform administrará conexiones financieras versionadas, con historial y activación protegida para nuevas obligaciones. ERP conservará la autoridad sobre credenciales, permisos y ámbitos efectivos. Las conexiones administrativas y financieras serán independientes.
- **F5-D16 — Separación de responsabilidades.** Platform identifica las obligaciones pendientes, presenta cada una a revisión del operador autorizado y envía al ERP solo las facturas confirmadas expresamente, una por solicitud (F5-D10); en V1 no programa ni emite facturas sin intervención humana. ERP ejecuta y valida cada factura utilizando sus motores existentes.

Pendientes que conservan su autoridad: comprobación normativa oficial del momento tributario de emisión en servicios recurrentes (la facturación no se condiciona indiscriminadamente al pago, D18); la renovación comercial depende del resultado financiero verificado en ERP y de las condiciones comerciales aplicables (D19).

## 4. Autoridad de datos y frontera de responsabilidades

| Información | Autoridad | Consumo permitido |
|---|---|---|
| Catálogo funcional, permisos y dependencias técnicas | ERP | Platform sincroniza por API; no inventa capacidades |
| Planes, versiones, tarifas, complementos y suscripciones | Platform | ERP no modela ni calcula condiciones comerciales |
| Derechos efectivos y límites contratados | Platform | ERP conserva y aplica proyección técnica local en SaaS |
| Utilización real, usuarios, empresas, sucursales y bodegas | ERP | Platform consulta lo necesario mediante API |
| Operadores comerciales y su MFA/RBAC | Platform | No equivalen a usuarios ERP |
| Permisos operativos y datos empresariales | ERP | Sin acceso comercial general a datos privados |
| Obligaciones y renovaciones de suscripción | Platform | Conciliadas con resultados ERP |
| Comprobantes, cartera, cobros y contabilidad de ZH | ERP, empresa facturadora ZH | Platform solicita y consulta resultados autorizados |

**Autoridad y persistencia en facturación y cobros (F5-DECISIONS-01).**

| Persiste y es autoridad | Datos |
|---|---|
| Platform | Planes, precios, complementos, contratos, suscripciones, periodicidades, vigencias y renovaciones; obligaciones comerciales, su revisión y confirmación individual por operador autorizado y el seguimiento de cada solicitud de facturación (F5-D10); configuración protegida de conexiones, versiones e historial; referencias a tenants, clientes, servicios, facturas y cobros ERP; solicitudes de cobro y seguimiento comercial de resultados |
| ERP | Tenants, empresas, usuarios, sucursales y recursos operativos; clientes comerciales, productos, servicios y configuraciones tributarias; cajas, sesiones, establecimientos, puntos de emisión y secuenciales; condiciones y formas de pago, cuentas bancarias y destinos financieros; facturas, XML, RIDE, autorizaciones tributarias, cartera, cobros y contabilidad; autorización efectiva de las identidades técnicas; proyecciones locales de capacidades y límites; correlaciones e idempotencia necesarias para proteger operaciones financieras |

Platform podrá conservar referencias y proyecciones de seguimiento, pero no será autoridad sobre datos fiscales, financieros ni contables. Prohibido el acceso directo entre bases de datos y la duplicación de motores ERP.

**Alcance futuro de Platform (no se implementa en el ERP):** administración protegida de conexiones ERP; prueba de conexión y validación del contexto financiero; activación y versionado de conexiones; sustitución controlada de empresa facturadora; vinculación de planes con servicios ERP; identificación de obligaciones pendientes, revisión y confirmación individual, solicitud individual al ERP y seguimiento y recuperación idempotente de cada solicitud (F5-D10). Facturación masiva y automática programada: FUTURE.

Flujo lógico: `Platform → API de integración ERP → casos de uso existentes / proyección técnica local`. Las respuestas regresan al solicitante. No existe un cliente HTTP de Platform requerido por el ERP para operar. Los procesos externos propios del ERP (por ejemplo SRI) quedan fuera de esta restricción de dirección entre productos.

## 5. Evidencia existente y conciliación normativa pendiente

La revisión estática realizada durante esta conversación identificó:

| Fuente o componente | Evidencia y límite |
|---|---|
| `STATUS.md`, `docs/agent/WORK_QUEUE.md` | Cierre funcional 75/75 y núcleo 43/43; cierre publicado el 10/12/2026 con CI #1299 SUCCESS registrado, commit `2a4a190a2`; producción NO-GO. No representa una nueva ejecución de CI. |
| `ERP_CORE_FREEZE.md`, `docs/decisions/ADR-ERP-001-core-independence.md`, `ADR-ERP-002-platform-separation.md` | Independencia, prohibición de lógica SaaS dentro del ERP, frontera API y dirección Platform → ERP. |
| `backend/src/ERP.API/Controllers/Integration/IntegrationController.cs` | Ocho operaciones de creación, estado, activación y suspensión de tenants/empresas; política `IntegrationApi`. No cubre todo F0. |
| `backend/src/ERP.Application/Modules/Integration/IExternalEntitlementService.cs` | Puerto existente; `NoOpExternalEntitlementService` siempre devuelve true. Comentarios prevén consulta externa y no almacenamiento local, incompatibles con F0-D02 si se implementan literalmente. |
| `backend/src/ERP.Domain/Kernel/KernelRegistry.cs`, `Kernel/Attributes/NavItemAttribute.cs` | Registro central y metadatos comerciales opcionales; falta inventario y cobertura de operaciones. |
| `NavigationBuilder`, `UpsertProfilePermissionsHandler`, `GetProfilePermissionAuditHandler` | Navegación y autorización operativa existentes; sin aplicación efectiva de los derechos comerciales aprobados. |
| `IntegrationContracts.cs`, `TenantIntegrationUseCases.cs`, `CompanyIntegrationUseCases.cs`, `CompanyProvisioningService` | Aprovisionamiento parcial, empresa requiere `CreatedByUserId` existente; el alta de tenant responde conflicto ante slug existente. Debe diseñarse recuperación idempotente y activación segura. |
| `Program.cs`, policy `IntegrationApi` | Exige claim `integration_api=true`; la revisión no acreditó un emisor productivo específico para integración. |
| `SalesController`, `CreateSalesDraftCommand`, `AuthorizeSalesInvoiceCommand`, `docs/architecture/company-readiness.md` | Facturación existente con precondiciones operativas; contexto automatizado pendiente de diseño. |
| `RegisterCollectionCommand`, `docs/architecture/receivables.md` | Cobros existentes, endpoint `/api/v1/finance/collections` y reversa; falta frontera específica para Platform. |
| `/admin-core`, `backend/src/Platform.Contracts/README.md` | Administración técnica global existente y contratos preliminares; no son Platform implementada. |
| `docs/deployment/README.md` | ERP con API, Worker y frontend separados; PostgreSQL y Redis. No acredita topología futura de Platform. |

Conciliación previa obligatoria:

1. Mantener la independencia y dirección única de ADR-ERP-001/002 y el freeze. Formalizar explícitamente la excepción/extensión necesaria para almacenar derechos técnicos locales en ERP, sin entidades comerciales de Platform. No interpretar el freeze como autorización implícita de modificaciones.
2. Resolver la contradicción entre F0-D02 y los comentarios del puerto `IExternalEntitlementService`. Verificar la referencia histórica a `ITenantCapabilities`, cuya implementación no pudo confirmarse en la revisión anterior. Mantener un mecanismo canónico, no dos sistemas paralelos. **Resuelto en F3:** `ITenantCapabilities` nunca existió; `IExternalEntitlementService` es el único mecanismo, aplicado sobre la proyección local ([ADR-055](../decisions/ADR-055-commercial-entitlements-local-enforcement.md)).
3. Conciliar D01–D20, F0, ADR, SSOT de integración, seguridad, documentación del puerto y guardrails afectados. Los cambios normativos requieren aprobación expresa; este registro no modifica esos archivos.
4. Verificar el HEAD vigente antes de cada intervención, sin iniciar una auditoría general del ERP. La evidencia citada es estática y parcial; no acredita inventario exhaustivo ni pruebas nuevas.

## 6. Infraestructura: independencia sin decisión anticipada de alojamiento

- Aplicaciones, repositorios, proyectos, bases lógicas y credenciales independientes quedan ratificados. No se aprobó compartir host de aplicación, proceso .NET, Worker ni tablas para ahorrar recursos.
- Se podrá evaluar un único servidor y una instancia PostgreSQL con bases independientes, o infraestructura separada. Docker, Coolify, cantidad de procesos y proveedores concretos no quedan fijados por F0.
- Dimensionar CPU, RAM, almacenamiento, concurrencia, latencia, respaldo externo, aislamiento y riesgo de indisponibilidad compartida con evidencia. No comprometer el rendimiento del ERP para alojar Platform.
- Diseñar despliegues que permitan trasladar Platform a infraestructura independiente sin reconstruir ERP. El alojamiento privado del cliente no necesita infraestructura Platform.

## 7. Secuencia propuesta de preparación y criterios de salida

Las siguientes fases delimitan trabajo futuro; no son órdenes de implementación ni afirmaciones de que los controles ya existen. El diseño de una fase puede avanzar antes de implementar otra cuando no exista una dependencia bloqueante, pero ninguna intervención se ejecuta sin autorización.

| Fase | Entrega prevista | Criterio de salida propuesto |
|---|---|---|
| F0 — Contrato arquitectónico | Este registro, ERP FIRST y conciliación normativa | Decisiones aprobadas y documentos oficiales coherentes, con alcance autorizado para F1 |
| F1 — Catálogo comercial | Inventario real de módulos, pantallas, permisos, operaciones, capacidades, dependencias y procesos internos; contrato de consulta versionado | Trazabilidad a registro y código existentes, sin catálogo paralelo ni capacidades inventadas; cobertura y dependencias verificadas |
| F2 — Seguridad de integración | Identidades técnicas, credenciales y alcances por operación, auditoría | Accesos indebidos rechazados, aislamiento verificado y ausencia de dependencia de Platform en modo independiente |
| F3 — Autorizaciones comerciales | Proyección local, modalidad, validación, vigencia, contingencia, cumplimiento UI/backend y cachés | Restricciones efectivas, versiones inválidas rechazadas, continuidad y recuperación verificadas, ERP autónomo preservado |
| F4 — Límites y aprovisionamiento | Conteos y control concurrente, contratos de alta e invitación, activación recuperable | No superar límites, no duplicar recursos, no habilitar alta incompleta; flujo manual independiente conservado |
| F5 — Facturación y cobros | Contratos y contexto automatizado, resultados, correlaciones y conciliación | Reutilización de motores, alcance financiero ZH exclusivo, no duplicados, cumplimiento de precondiciones y evidencia fiscal/financiera aplicable |
| F6 — Validación integral | Validación cruzada ERP y Platform con escenarios reales de integración | Pruebas de ambas modalidades, contratos, aislamiento, continuidad, límites, aprovisionamiento, facturación/cobros y rendimiento; sin regresiones demostradas en el alcance validado |

F1 es la siguiente actividad técnica después de formalizar F0. Debe partir de `KernelRegistry`, módulos, catálogo de permisos, rutas reales y casos de uso; contrastar capacidades compartidas y dependencias. Primero inventario y diseño del ajuste mínimo; no agregar claves comerciales ni cambiar endpoints todavía sin autorización.

## 8. Control de entrega y estado final

- Consultar GitHub antes de cada intervención, comprobar el estado vigente y evitar repetir diagnósticos o pruebas ya acreditados.
- ChatGPT revisa y delimita; el agente implementa solamente la orden autorizada y entrega diff, evidencia y bloqueos; el propietario autoriza y controla commit/push conforme al flujo acordado.
- Registrar criterios de aceptación y resultados en documentación oficial; verificar CI cuando corresponda. Un cambio documental no equivale a una nueva prueba funcional ni a autorización productiva.
- Cualquier contradicción, regresión, falta de evidencia o necesidad de ampliar el alcance debe comunicarse antes de continuar. No transformar deudas ajenas a la integración en nuevas tareas obligatorias.
- Conservar los requisitos obligatorios de primera salida a producción del ERP, las aceptaciones residuales y el alcance congelado. La integración no sustituye sus gates.

**Estado:** D01–D20 aprobadas; F0-D01–F0-D09 aprobadas; ERP FIRST aprobado. Consolidación local de este documento completada. Incorporación al repositorio y conciliación ADR pendientes. F1–F6 pendientes de diseño/ejecución. Topología de alojamiento, contratos concretos, parámetros de vigencia y criterios técnicos detallados pendientes. No se han modificado archivos del repositorio ni código, ni ejecutado pruebas, commit, push, merge o despliegue por esta consolidación.

**Ubicación propuesta:** `docs/future-platform/ZH-ERP-PLATFORM-INTEGRATION-ARCHITECTURE-01.md`, junto a `ZH-PLATFORM-V1-APPROVED-DECISIONS.md`.
