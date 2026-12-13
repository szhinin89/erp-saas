# ZH Platform V1 — Registro de decisiones funcionales aprobadas

**Proyecto:** ERP ZH / ZH Platform
**Fecha de consolidación:** 11 de diciembre de 2026
**Estado:** alcance funcional aprobado y congelado; diseño técnico pendiente.
**Autoridad:** decisiones D01–D20 aprobadas por el propietario en la conversación de definición comercial.
**Implementación:** no iniciada ni autorizada por este documento.

## 1. Propósito y frontera del producto

ZH Platform V1 permitirá comercializar, contratar, administrar y controlar el servicio SaaS de ERP ZH mediante planes configurables. ERP ZH seguirá siendo el producto operativo que utilizan las empresas para sus ventas, compras, inventarios, finanzas, contabilidad y gestión tributaria.

La versión del software ERP y el plan comercial son conceptos distintos: las capacidades disponibles en ERP ZH V1 constituyen el catálogo inicial a partir del cual se podrán construir distintos planes. Una nueva versión del ERP podrá ampliar ese catálogo sin conceder automáticamente nuevas capacidades a los suscriptores.

El alcance funcional aprobado del ERP no se reabre por este proyecto. Las extensiones de integración y autorización comercial deberán delimitarse y aprobarse expresamente, sin reconstruir los motores operativos ni alterar sus reglas de negocio.

## 2. Decisiones aprobadas

### D01 — Independencia de ERP y Platform

- ERP ZH y ZH Platform serán aplicaciones independientes, con repositorios, proyectos, bases de datos lógicas y autenticación independientes.
- Platform administra el negocio SaaS; ERP administra las operaciones empresariales.
- La comunicación se realizará mediante API segura y versionada, respetando la frontera de integración del ERP.
- No se compartirán tablas de negocio, entidades de dominio, DbContexts ni credenciales de aplicación. No habrá dependencias de compilación cruzadas.
- Se podrán aprovechar patrones arquitectónicos y componentes visuales compatibles sin comprometer la independencia de los productos.
- El alojamiento físico no queda definido por esta decisión. Se podrá evaluar infraestructura compartida sin mezclar las aplicaciones.

### D02 — Planes dinámicos, escalonados y acumulativos

- El operador podrá crear y configurar planes sin modificar código por cada cambio de oferta comercial.
- Los planes de una misma escala comercial serán acumulativos: cada nivel superior incluirá todas las capacidades del nivel inferior y podrá añadir otras.
- Se admitirán planes personalizados independientes de la escala comercial.
- Los nombres, número de planes y cantidades concretas de formularios no quedan fijados por esta decisión.
- Ejemplo ilustrativo: Plan 1 = 20 formularios; Plan 2 = los 20 del Plan 1 + 5; Plan 3 = los 25 del Plan 2 + otros 5.

### D03 — Catálogo oficial sincronizado desde ERP

- ERP será la fuente oficial de las funcionalidades disponibles. Platform no mantendrá un segundo inventario técnico elaborado manualmente.
- Se aprovechará el registro centralizado existente (`KernelRegistry`) como base del catálogo; su cobertura comercial y de procesos deberá completarse en el diseño técnico.
- La sincronización inicial será manual y controlada, mediante API de integración.
- Platform administrará la inclusión comercial de las capacidades, no su implementación técnica.
- Las capacidades nuevas detectadas al sincronizar no se habilitarán automáticamente en planes ni suscripciones existentes.

### D04 — Configuración funcional y dependencias

- El configurador permitirá seleccionar módulos, categorías, formularios y capacidades o grupos de procesos comercializables.
- Una selección visual deberá corresponder a capacidades funcionales reales, no únicamente a rutas o elementos de menú.
- Se distinguirán capacidades comercializables, capacidades con dependencias y procesos internos obligatorios. Una capacidad comercializable puede tener dependencias.
- El sistema deberá validar las dependencias obligatorias antes de publicar un plan; estas serán definidas por el ERP y su arquitectura, no arbitrariamente por el operador comercial.
- Los procesos internos necesarios para seguridad, precisión decimal, tributación, integridad transaccional, contabilización y auditoría no podrán desactivarse por ausencia de una pantalla contratada.
- Ejemplo: no contratar formularios contables no desactiva la contabilización que corresponde a las operaciones habilitadas, según la configuración y reglas vigentes del ERP.

### D05 — Separación de contratación y permisos

- Platform establece el máximo de capacidades contratadas por el cliente.
- ERP conserva su sistema de perfiles y permisos por usuario y empresa. El administrador del cliente solo podrá asignar permisos dentro de las capacidades contratadas.
- La autorización efectiva debe respetar simultáneamente la capacidad comercial, el permiso operativo y el contexto de tenant y empresa.
- La interfaz deberá reflejar las restricciones, pero el backend será responsable de hacerlas cumplir, incluso ante llamadas directas a la API.
- No se construirá un segundo sistema de permisos operativos ni se sustituirá el RBAC existente.
- La contratación de nuevas capacidades no equivale a conceder automáticamente permisos a todos los usuarios.

### D06 — Versionado de planes

- Los planes podrán crearse, duplicarse, configurarse, publicarse y retirarse de la oferta comercial.
- Los borradores serán editables. Una versión publicada será inmutable; los cambios de contenido, límites o condiciones económicas requerirán una nueva versión comercial.
- Las suscripciones existentes conservarán las condiciones contratadas; una publicación nueva no modificará automáticamente sus derechos.
- La migración de clientes entre versiones será explícita y controlada.
- Las nuevas versiones de los planes escalonados deberán mantener la relación acumulativa aprobada en D02. La validación concreta entre versiones se definirá en el diseño técnico.

### D07 — Suscripción por tenant

- La contratación se realizará por suscriptor vinculado a un tenant, no por usuario individual.
- Habrá una suscripción por tenant, con capacidad para operar una o varias empresas dentro de los límites contratados.
- Las empresas del mismo tenant estarán sujetas al mismo plan y sus condiciones comerciales. No se ofrecerán inicialmente planes independientes por empresa dentro de un tenant.
- La independencia de datos y permisos de cada empresa se mantiene conforme al ERP.
- Tenant y suscripción son conceptos diferentes: el primero es organizacional; la segunda es comercial.

### D08 — Límites comerciales configurables

- Los límites iniciales configurables serán empresas, usuarios, sucursales y bodegas, con opción explícita de ilimitado.
- Productos, clientes, proveedores, facturas, compras y movimientos contables no tendrán límites comerciales cuantitativos inicialmente.
- La ausencia de un límite comercial no elimina las restricciones técnicas, de seguridad o de negocio del ERP.
- Al alcanzar un límite, se impedirá la incorporación adicional correspondiente; no se eliminarán recursos ni datos existentes.
- El cumplimiento de límites debe ser seguro ante operaciones concurrentes.
- La reducción de límites se regirá por D12. La definición exacta de qué recursos cuentan, su ámbito y sus estados computables queda pendiente del diseño técnico.

### D09 — Complementos comerciales

- Se podrán contratar complementos sin cambiar necesariamente de plan.
- Los complementos podrán ampliar recursos (usuarios, empresas, sucursales o bodegas) o incorporar capacidades funcionales.
- El operador podrá configurar su precio, disponibilidad y compatibilidad con los planes.
- No todas las capacidades deberán ofrecerse como complemento; podrán existir capacidades exclusivas de planes superiores.
- Los complementos respetarán las dependencias obligatorias y las condiciones de contratación.

### D10 — Tarifas y períodos de contratación

- Los precios serán configurables por plan, complemento y período, inicialmente en USD.
- Se podrán habilitar o deshabilitar períodos de contratación, por ejemplo mensual, trimestral, semestral o anual.
- Se permitirán precios especiales para clientes determinados.
- No se crearán planes funcionalmente distintos solo por cambiar la periodicidad de pago.
- Las condiciones económicas contratadas se conservarán durante su vigencia; un nuevo precio podrá aplicarse en una renovación conforme a las condiciones acordadas.
- Los precios reales, tratamiento de impuestos incluidos o excluidos y reglas de cálculo comercial detalladas aún no se han fijado.

### D11 — Ciclo de vida de la suscripción

- Cada suscripción tendrá fechas de inicio y vencimiento y estado comercial.
- Se administrarán pruebas, activaciones, renovaciones, extensiones, vencimientos, períodos de gracia, restricciones, suspensiones y reactivaciones.
- Los cambios temporales de estado se aplicarán automáticamente conforme a las políticas configuradas, aunque los pagos se registren manualmente.
- El operador podrá configurar duración de pruebas y períodos de gracia.

| Estado funcional | Comportamiento previsto |
|---|---|
| Pendiente | Servicio aún no habilitado. |
| Prueba | Acceso temporal conforme a las capacidades asignadas. |
| Activa | Acceso normal conforme a contratación. |
| Período de gracia | Acceso conforme al plan, con aviso de vencimiento. |
| Restringida | Consulta permitida conforme a política; sin nuevas operaciones comerciales ordinarias. |
| Suspendida | Acceso operativo bloqueado. |
| Cancelada | Contratación finalizada; sin eliminación automática de datos. |

El vencimiento o la suspensión no deben interrumpir indebidamente procesos tributarios, contables o transaccionales ya iniciados que requieran finalizarse. Las transiciones exactas, excepciones operativas, duración de períodos y política de acceso a información histórica quedan por especificar.

### D12 — Cambios de plan y complementos

- Se permitirán ampliaciones, reducciones, altas y retiros de complementos de forma controlada.
- Las ampliaciones podrán ser inmediatas o programadas. Las reducciones y retiros se aplicarán preferentemente en la siguiente renovación o al vencimiento correspondiente.
- Antes de confirmar se mostrará el impacto funcional, los límites resultantes y las nuevas condiciones económicas.
- Si los recursos utilizados exceden el nuevo límite, se deberá regularizar la situación antes de aplicar la reducción.
- No se eliminarán datos, usuarios o documentos históricos automáticamente por reducir un plan.
- Se conservará el acceso de consulta o exportación que corresponda y la continuidad de procesos obligatorios.
- Las reglas de prorrateo, ajustes económicos, operaciones pendientes y acceso histórico quedan pendientes de diseño detallado.

### D13 — Incorporación y aprovisionamiento de clientes

- La contratación inicial será administrada desde Platform; la contratación autónoma por Internet queda fuera de V1.
- Flujo aprobado: registrar cliente, seleccionar plan y complementos, confirmar condiciones, aprovisionar tenant y primera empresa con administrador, publicar autorizaciones, activar servicio y entregar acceso seguro.
- Se aprovecharán las API existentes de creación, estado, activación y suspensión de tenants y empresas.
- Se completarán los contratos necesarios para aprovisionamiento integral, invitación segura y recuperación ante fallos, sin intervención manual directa en la base de datos.
- El cliente realizará sus configuraciones operativas dentro del ERP con los permisos y capacidades que correspondan.

### D14 — Cobros manuales y renovaciones automatizadas

- V1 permitirá registrar y verificar manualmente los pagos de suscripciones, calcular los importes comerciales, controlar saldos y vencimientos, consultar el historial y gestionar renovaciones.
- Se incluirán notificaciones de vencimiento.
- Las pasarelas y los cobros automáticos con tarjetas quedan para una etapa posterior.
- D18 y D19 complementan esta decisión: el comprobante, cartera, registro financiero y contabilidad pertenecen al ERP; Platform no implementará motores duplicados.

### D15 — Autorizaciones locales y continuidad operativa

- Platform será la única autoridad de las condiciones comerciales y calculará las autorizaciones efectivas del cliente.
- Platform publicará dichas autorizaciones al ERP mediante API segura.
- ERP comprobará localmente las autorizaciones recibidas, sin depender de una consulta remota a Platform por cada operación.
- Durante una indisponibilidad de Platform, ERP conservará la última autorización válida dentro de su vigencia; las incidencias de sincronización deberán registrarse.
- ERP no almacenará planes, precios, pagos ni suscripciones como entidades comerciales. Solo conservará la proyección técnica necesaria para aplicar las autorizaciones.
- Esta decisión requiere conciliar y actualizar formalmente los contratos y reglas arquitectónicas vigentes antes de implementar. No autoriza una excepción implícita al congelamiento del ERP.
- La seguridad, integridad, vigencia, versionado, revocación, recuperación y tratamiento de autorizaciones ausentes o expiradas quedan pendientes de definición técnica.

### D16 — Seguridad de Platform

- Platform tendrá autenticación independiente, perfiles y permisos configurables y autenticación multifactor para operadores.
- Se auditarán las actuaciones administrativas relevantes.
- Ser operador de Platform no concederá automáticamente acceso a los datos operativos de los clientes del ERP.
- Cualquier acceso excepcional de soporte deberá ser autorizado, limitado y auditado. Su mecanismo concreto no queda definido por esta decisión.
- Podrán reutilizarse principios de seguridad del ERP sin compartir usuarios, tablas o dependencias internas.

### D17 — Ficha comercial del suscriptor

- Cada suscriptor dispondrá de una ficha centralizada con identidad comercial, plan y versión, capacidades, complementos, vigencia, estado de pago, recursos utilizados, empresas vinculadas, historial y estado de sincronización.
- Desde la ficha se podrán administrar los cambios de contratación, pagos, renovaciones, suspensiones y reactivaciones, según permisos del operador.
- Los datos operativos estrictamente necesarios se consultarán mediante API autorizada, sin acceso directo a la base del ERP.
- Platform no permitirá modificar directamente facturas, inventarios, asientos u otros datos operativos del cliente.

### D18 — Facturación recurrente integrada con ERP

- ZH utilizará su propia empresa operativa registrada en ERP ZH para facturar los servicios SaaS a sus suscriptores.
- Platform determinará las obligaciones e importes comerciales conforme al ciclo contratado y al momento de emisión tributariamente aplicable. En V1 cada nueva factura se emite de forma manual, individual y supervisada: un operador autorizado revisa la obligación y confirma expresamente su facturación, y Platform envía una solicitud individual al ERP. Facturación masiva, automática programada o sin intervención humana: FUTURE. Detalle en F5-D10 del [contrato F0](ZH-ERP-PLATFORM-INTEGRATION-ARCHITECTURE-01.md#decisiones-complementarias-f5-f5-decisions-01).
- ERP aplicará sus reglas fiscales, generará y gestionará el comprobante electrónico, XML y RIDE, y producirá los efectos de cartera y contabilidad que correspondan.
- No se construirá un segundo motor de facturación electrónica, fiscal o contable en Platform.
- La emisión no se condicionará indiscriminadamente a la recepción del pago. El momento tributario exacto deberá verificarse con normativa oficial aplicable antes de cerrar el contrato técnico.
- Se requerirá integración segura e idempotente, vinculación entre obligación comercial y documento ERP y tratamiento de errores de emisión/autorización.
- La operación productiva dependerá de la configuración y habilitación tributaria de la empresa emisora y de los gates productivos correspondientes.

### D19 — Registro único de cobros integrado con ERP

- El operador registrará una sola vez el cobro desde Platform. ERP procesará el cobro mediante sus mecanismos financieros existentes.
- ERP será autoridad del registro financiero, cartera, destino financiero y contabilización. Platform conservará la información comercial necesaria para seguimiento y renovación, sin mantener un libro financiero independiente.
- Platform confirmará la renovación cuando el resultado financiero verificado cumpla las condiciones comerciales acordadas.
- Deberá existir recuperación ante fallos sin duplicar facturas, cobros ni renovaciones.
- Los contratos de integración y el tratamiento de pagos parciales, anticipos, reversas, diferencias y conciliación quedan pendientes de especificación.

### D20 — Cierre del alcance funcional de Platform V1

- Se aprueba y congela el alcance funcional inicial conforme a D01–D19, incluyendo facturación recurrente y cobros integrados con ERP.
- No se añadirán nuevas funcionalidades por conveniencia técnica ni se ampliará el alcance sin decisión expresa del propietario.
- El cierre funcional autoriza pasar al diseño técnico, no iniciar automáticamente el desarrollo ni desplegar en producción.
- Las decisiones técnicas pendientes deberán resolverse respetando este registro y la arquitectura vigente.

## 3. Alcance consolidado de V1

| Bloque | Incluido |
|---|---|
| Catálogo | Sincronización controlada, capacidades y dependencias. |
| Planes | Configuración dinámica, escala acumulativa, planes personalizados y versiones. |
| Condiciones comerciales | Límites, complementos, precios y períodos. |
| Suscriptores | Ficha comercial y aprovisionamiento automatizado. |
| Suscripciones | Pruebas, contratación, cambios, vigencia, renovación, restricciones y suspensión. |
| Facturación | Emisión manual, individual y supervisada de obligaciones recurrentes mediante ERP propio de ZH (D18, F5-D10). |
| Cobros | Registro manual único desde Platform, procesamiento financiero en ERP. |
| Notificaciones | Avisos de vencimiento. |
| Integración | API segura, autorizaciones locales y recuperación de operaciones. |
| Seguridad | Identidad independiente, MFA, perfiles, permisos y auditoría. |

**Fuera de V1:** contratación autónoma en Internet, pasarelas de pago y cobros automáticos con tarjeta, portal de autoservicio de suscriptores, cupones y promociones, distribuidores y marketplace, facturación manual masiva, facturación automática programada y emisión de nuevas facturas sin intervención humana. No se incorporarán al plan de implementación inicial.

## 4. Autoridad de los datos y responsabilidades

| Información o responsabilidad | Autoridad |
|---|---|
| Funcionalidades técnicas existentes, rutas y permisos | ERP |
| Clasificación y configuración de oferta comercial | Platform, respetando dependencias del ERP |
| Planes, versiones, precios, complementos, contratación y vigencia | Platform |
| Autorización comercial efectiva | Platform; ERP aplica la proyección técnica recibida |
| Usuarios operativos, empresas, datos y permisos del cliente | ERP |
| Operadores administrativos de Platform | Platform |
| Factura electrónica, XML/RIDE, cartera, cobro financiero y contabilidad de ZH | ERP, en la empresa emisora de ZH |
| Seguimiento comercial de obligaciones, cobros y renovaciones | Platform, conciliado con ERP |

Detalle de autoridad y persistencia en facturación y cobros, y decisiones complementarias F5-D01–F5-D16 que desarrollan D18 y D19: [contrato F0](ZH-ERP-PLATFORM-INTEGRATION-ARCHITECTURE-01.md#decisiones-complementarias-f5-f5-decisions-01).

Los registros de Platform no sustituyen los hechos fiscales ni financieros del ERP. La propiedad comercial de una suscripción no concede acceso a los datos operativos de sus empresas.

## 5. Base arquitectónica existente y límites de la evidencia

La revisión previa del repositorio identificó las siguientes fuentes y componentes. Deben verificarse nuevamente contra el HEAD vigente al iniciar el diseño técnico, no tratarse como prueba de implementación completa de Platform.

- `ERP_CORE_FREEZE.md` y `docs/decisions/ADR-ERP-001-core-independence.md`: independencia del ERP y exclusión de la lógica comercial SaaS.
- `docs/decisions/ADR-ERP-002-platform-separation.md`: frontera `/api/integration/v1/*`, sin acceso directo a internals ni bases del ERP.
- `backend/src/Platform.Contracts/README.md`: contratos preliminares, no una implementación de Platform.
- `backend/src/ERP.Domain/Kernel/KernelRegistry.cs` y `Kernel/Attributes/NavItemAttribute.cs`: fuente centralizada de navegación y permisos; metadatos `FeatureKey` y `RequiresExternalEntitlement` previstos.
- `backend/src/ERP.Application/Modules/Integration/IExternalEntitlementService.cs`: puerto de extensión con implementación permisiva (`NoOp`); no representa restricciones comerciales efectivas.
- `backend/src/ERP.API/Controllers/Integration/IntegrationController.cs`: operaciones de creación, estado, activación y suspensión de tenants y empresas. No cubre aún todo el alcance comercial aprobado.
- `FEATURES.md`, `docs/ROADMAP.md` y SSOT de los módulos: base para determinar las capacidades realmente disponibles.
- `docs/future-platform/`: propuestas futuras de referencia, no autoridad de implementación ni acreditación de funcionalidad existente.
- `/admin-core`: administración técnica global existente; no debe convertirse en el sistema comercial de Platform. Pueden aprovecharse sus patrones visuales.
- `docs/deployment/README.md`: topología ERP existente con API, Worker y frontend, PostgreSQL y Redis.

**Conciliación obligatoria:** la revisión previa encontró referencias históricas a `ITenantCapabilities`, pero no pudo confirmar su implementación actual (404 en la ruta documentada). El contrato actual de `IExternalEntitlementService` contempla una consulta externa y no prevé almacenamiento local, mientras D15 aprueba una proyección técnica local publicada por Platform. Debe establecerse una decisión arquitectónica coherente y un único mecanismo vigente, sin crear sistemas paralelos. Los permisos compartidos por varias pantallas tampoco permiten asumir que cada formulario ya es restringible de manera independiente.

## 6. Infraestructura y costos: decisión todavía pendiente

Se ratifica la independencia de aplicaciones, repositorios y bases de datos lógicas. El propietario planteó el costo de ejecutar procesos adicionales en Docker; no se aprobó compartir un proceso backend ni mezclar proyectos o tablas para reducirlo.

Se podrá evaluar alojar inicialmente ambas aplicaciones en un mismo servidor y utilizar una misma instancia PostgreSQL con bases y credenciales independientes. Esta es una alternativa de despliegue, no una topología definitiva aprobada. Deben medirse consumo real, capacidad, aislamiento, respaldos externos, seguridad y riesgo de indisponibilidad compartida antes de seleccionar servidor o proveedor. No se fijan precios ni tamaños de infraestructura en este registro.

## 7. Siguiente etapa: diseño técnico, no implementación

Orden de trabajo recomendado, sujeto a las decisiones aprobadas y a la evidencia vigente:

1. Consolidar este registro en la documentación oficial y verificar su correspondencia con las ADR y reglas de gobernanza vigentes.
2. Inventariar el catálogo real de módulos, categorías, pantallas, operaciones, permisos y dependencias; distinguir capacidades comercializables, internas y futuras. No inventar claves ni incluir funcionalidades inexistentes.
3. Definir modelo y reglas de planes, versiones, complementos, límites, tarifas, suscripciones y transiciones; resolver ámbitos de conteo, cambios y casos excepcionales.
4. Resolver la arquitectura de integración y autorización local (D15), autenticación de servicio, seguridad, sincronización, idempotencia, concurrencia, vigencia y recuperación.
5. Diseñar aprovisionamiento, facturación recurrente, cobros y conciliación entre Platform y ERP; verificar normativa tributaria aplicable antes de cerrar los contratos.
6. Diseñar las pantallas administrativas y criterios de aceptación, delimitar cambios en ERP y definir arquitectura propia de Platform.
7. Formalizar ADR, contratos y plan de implementación por fases; aprobar expresamente las intervenciones necesarias antes de ejecutarlas.

Los pasos anteriores son una secuencia propuesta de diseño, no fases ya ejecutadas ni autorización para modificar código.

## 8. Gobernanza y condiciones de cierre

- Las decisiones funcionales D01–D20 quedan cerradas por aprobación del propietario. Una modificación posterior requerirá decisión explícita y registro de su impacto.
- No reabrir funcionalidades CLOSED, ACCEPTED o FROZEN del ERP sin defecto bloqueante demostrado o extensión expresamente autorizada.
- No duplicar motores fiscales, financieros, contables, de navegación ni de seguridad operativa.
- No modificar el ERP Core para introducir entidades comerciales de Platform.
- No confundir alcance aprobado con implementación, pruebas aprobadas, cumplimiento tributario ni autorización productiva.
- Este registro no autoriza commit, push, merge, migración, despliegue ni ejecución de agentes de programación.

**Estado final:** D01–D20 aprobadas en conversación. Diseño técnico y formalización en repositorio pendientes. ZH Platform V1 no implementada. La autorización de producción de ERP ZH permanece sujeta a sus requisitos obligatorios independientes.
