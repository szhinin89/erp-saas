# Administración y operación del ERP ZH V1

Manual para el administrador empresarial y el responsable técnico. Orienta la configuración y
supervisión de capacidades implementadas; los detalles funcionales y procedimientos se consultan
en las fuentes enlazadas. No sustituye las SSOT ni los runbooks y no concede permisos ni autoriza
intervenciones. Alcance del producto: [FEATURES](../../FEATURES.md). Entregas, aceptaciones y
limitaciones: [STATUS](../../STATUS.md).

**ERP FIRST y Standalone independiente de Platform. Producción NO-GO**, según los
[requisitos vigentes](../../STATUS.md#requisitos-previos-a-producción). Un ensayo local, la
preparación de empresa o una autorización SRI en Pruebas no habilitan la operación productiva.

La navegación disponible depende de la sesión y sus permisos; localizar las pantallas mediante
el [mapa de menú](../navigation/MENU_MAP.md) y el menú autenticado. Los enlaces de preparación
orientan a la pantalla propietaria; no conceden autorización para editarla.

## 1. Responsabilidades del administrador empresarial y técnico

- **Finalidad:** identificar quién gestiona los datos empresariales y quién interviene el entorno.
- **Responsable:** el administrador empresarial gestiona la empresa y sus usuarios dentro de su
  alcance; el responsable técnico administra servicios, red, almacenamiento, secretos y respaldos.
  Ser responsable técnico no concede por sí solo acceso administrativo al ERP o a Admin Core.
- **Configuración necesaria:** empresa y sucursal de trabajo, membresía y permisos efectivos para
  las acciones empresariales; acceso autorizado al entorno para las tareas técnicas. El alta
  inicial corresponde al propietario mediante First Run; las cuentas globales se administran
  desde Admin Core, no desde la administración empresarial.
- **Resultado esperado:** cada tarea se deriva al responsable con el alcance adecuado y los
  usuarios operativos trabajan con sus cuentas, sin usar al administrador inicial a diario.
- **Fuente vigente:** [Seguridad](../architecture/security.md), [Identidad](../IDENTITY.md),
  [First Run](../architecture/first-run.md) y [seguridad de puesta en marcha](./GO_LIVE_CHECKLIST.md#2-seguridad).

## 2. Configuración inicial de empresa

- **Finalidad:** completar la información que identifica a la empresa y revisar su preparación.
- **Responsable:** administrador empresarial para los datos editables de su empresa; el alta,
  RUC y estado de empresa corresponden a la administración global autorizada. El responsable
  técnico atiende los fallos de disponibilidad, no sustituye esa autorización empresarial.
- **Configuración necesaria:** revisar Datos de la empresa, información de contacto, datos
  regionales, marca y documentos en las secciones disponibles; consultar Preparación con la
  empresa y sucursal correctas y seguir sus destinos para atender faltantes.
- **Resultado esperado:** datos empresariales coherentes y faltantes identificados por su
  operación propietaria. El diagnóstico consulta la configuración; no la corrige automáticamente.
- **Fuente vigente:** [Company Readiness](../architecture/company-readiness.md),
  [administración del ERP en FEATURES](../../FEATURES.md) y [Empresa / SRI](./GO_LIVE_CHECKLIST.md#3-empresa--sri).

## 3. Sucursales, establecimientos, puntos de emisión y bodegas

- **Finalidad:** organizar la estructura operativa y su relación con la emisión y el inventario.
- **Responsable:** administrador empresarial o usuario con permisos de la empresa; responsable
  técnico para incidencias del servicio, sin sustituir la configuración mediante cambios directos en datos.
- **Configuración necesaria:** revisar sucursales, establecimientos y puntos de emisión en
  Configuración, y bodegas en Inventario; comprobar sus asociaciones y estado en la empresa.
  Revisar la bodega de venta de la sucursal y el punto asignado a cada caja.
- **Resultado esperado:** estructura correspondiente a la empresa y sucursal elegidas, con
  requisitos de caja, bodega y emisión visibles en Preparación.
- **Fuente vigente:** [Mapa de menú](../navigation/MENU_MAP.md),
  [ámbito de Readiness](../architecture/company-readiness.md#ámbito-empresa-y-sucursal-activa),
  [Seguridad](../architecture/security.md) e [Inventario](../architecture/inventory.md).

## 4. Usuarios, perfiles, permisos y contexto operativo

- **Finalidad:** dar acceso a las personas y mantener el contexto de operación autorizado.
- **Responsable:** administrador empresarial para usuarios administrables de su empresa;
  administración global para identidades globales. El responsable técnico conserva la seguridad
  del servicio y los mecanismos de autenticación del despliegue.
- **Configuración necesaria:** gestionar usuarios, función administrativa u operativa, perfiles,
  permisos, sucursales autorizadas y preferencias de ingreso mediante las superficies IAM
  existentes. Confirmar empresa y sucursal de la sesión antes de operar; revisar sesiones desde
  su administración cuando se disponga del permiso correspondiente.
- **Resultado esperado:** acceso coherente con la membresía y el perfil; las preferencias de
  ingreso no se interpretan como autorización a otra sucursal.
- **Fuente vigente:** [Seguridad](../architecture/security.md), [Identidad y contexto operativo](../IDENTITY.md)
  y [navegación](../navigation/MENU_MAP.md).

## 5. Configuración fiscal, certificados y secuencias documentales

- **Finalidad:** preparar los datos fiscales y la emisión conforme a las capacidades soportadas.
- **Responsable:** administrador empresarial con permisos para datos fiscales, configuración
  SRI, certificado y numeración; responsable técnico para conectividad, secretos y persistencia
  de archivos. El cambio a SRI Producción requiere la autorización explícita prevista en el checklist.
- **Configuración necesaria:** revisar perfil fiscal, ambiente SRI, servicios y certificado en
  las pantallas propietarias; administrar la numeración por el mecanismo documentado. Atender
  los requisitos de cada punto según su modalidad, sin asumir que registrar una autorización
  física habilita su emisión.
- **Resultado esperado:** requisitos y limitaciones visibles para los puntos que se usarán.
  La preparación técnica no certifica cumplimiento tributario ni elimina bloqueos fiscales.
- **Fuente vigente:** [Índice SRI](../sri/README.md), [Readiness](../architecture/company-readiness.md),
  [Secuencias documentales](../architecture/frozen-infrastructure.md#secuencias-documentales)
  y [Empresa / SRI](./GO_LIVE_CHECKLIST.md#3-empresa--sri).

## 6. Configuración contable y políticas operativas

- **Finalidad:** establecer la configuración contable y los parámetros que usa la operación.
- **Responsable:** administrador empresarial y usuario contable autorizado para la configuración
  de su empresa; responsable técnico para incidencias de ejecución o almacenamiento.
- **Configuración necesaria:** revisar modo contable y vigencia, plan, reglas, cuentas y períodos
  que correspondan al uso elegido, mediante las pantallas existentes. Consultar la SSOT antes de
  cambiar el modo; revisar Parámetros generales y Políticas de documentos según su contrato,
  sin interpretar una opción de aprobación como un flujo implementado.
- **Resultado esperado:** configuración aplicable a las operaciones y su fecha de negocio;
  permisos, políticas documentales y estado contable se revisan en sus fuentes respectivas.
- **Fuente vigente:** [Accounting](../architecture/accounting.md),
  [Permisos y política documental](../architecture/security.md#permisos-vs-política-de-flujo-documental-document-flow-policy-01)
  y [Mapa de menú](../navigation/MENU_MAP.md).

## 7. Catálogos, clientes, proveedores e ítems

- **Finalidad:** disponer de maestros utilizables en los flujos comerciales e inventario.
- **Responsable:** administrador empresarial y usuarios delegados con permisos para cada catálogo;
  responsable técnico solo para incidencias o cargas técnicas expresamente autorizadas.
- **Configuración necesaria:** mantener clientes y proveedores desde sus módulos; productos,
  servicios, categorías, atributos y precios desde Productos y servicios. Revisar naturaleza,
  estado, códigos y configuración tributaria del ítem según su contrato; consumir los catálogos
  SRI existentes, sin sustituirlos por valores manuales de infraestructura.
- **Resultado esperado:** maestros identificados y seleccionables por las operaciones permitidas,
  con el alcance de empresa o tenant definido por su fuente propietaria.
- **Fuente vigente:** [FEATURES](../../FEATURES.md), [Ítems](../architecture/items.md),
  [Mapa de menú](../navigation/MENU_MAP.md) e [índice SRI](../sri/README.md).

## 8. Carga inicial y preparación operativa

- **Finalidad:** preparar los saldos y datos de apertura antes de la operación empresarial.
- **Responsable:** administrador empresarial y responsables de inventario y contabilidad para
  los datos de apertura; responsable técnico para respaldo y disponibilidad del entorno.
- **Configuración necesaria:** utilizar Carga inicial y revisar sus datos de apertura según el
  contrato contable y de inventario. Contrastar catálogo e inventario inicial con el checklist;
  revisar Preparación por sucursal para identificar faltantes y sus pantallas de corrección.
- **Resultado esperado:** datos de apertura revisados y situación operativa visible por sucursal.
  Completar Readiness no equivale a autorización de producción ni a validación fiscal definitiva.
- **Fuente vigente:** [Accounting](../architecture/accounting.md), [Inventario](../architecture/inventory.md),
  [Company Readiness](../architecture/company-readiness.md), [Checklist de puesta en marcha](./GO_LIVE_CHECKLIST.md)
  y [STATUS](../../STATUS.md).

## 9. Cajas, medios de pago e impresión

- **Finalidad:** preparar el puesto de venta y los medios que utilizará la jornada.
- **Responsable:** administrador empresarial para cajas y configuración operativa; usuario
  autorizado para apertura y cierre; responsable técnico para impresora, Print Agent y fallos de servicio.
- **Configuración necesaria:** revisar caja activa, sucursal y punto de emisión, medios de pago
  y su correspondencia SRI, y cuentas contables cuando proceda. Preparar la estación de impresión
  o descarga de RIDE mediante las referencias existentes, sin confundir imprimir un RIDE con
  habilitar la emisión fiscal física.
- **Resultado esperado:** caja evaluada con sus propios requisitos, medios de pago preparados y
  salida documental disponible según el estado del comprobante y la preparación del puesto.
- **Fuente vigente:** [Readiness de cajas](../architecture/company-readiness.md#habilitación-preventiva-de-cajas-apertura-de-jornada),
  [Accounting](../architecture/accounting.md), [Checklist](./GO_LIVE_CHECKLIST.md),
  [Runbook diario](./DAILY_RUNBOOK.md) y [Print Agent](../../print-agent/README.md).

## 10. Supervisión de comprobantes electrónicos y procesos pendientes

- **Finalidad:** identificar pendientes comerciales, fiscales y contables y derivarlos al flujo soportado.
- **Responsable:** administrador empresarial o usuario autorizado para el monitor y las consultas
  operativas; responsable técnico para salud del stack, conectividad y procesos recurrentes.
- **Configuración necesaria:** revisar el monitor de comprobantes y sus motivos, el ambiente y
  estado de emisión electrónica de la empresa, y los asientos automáticos pendientes según sus
  contratos. El técnico consulta salud, logs, heartbeat y métricas existentes sin exponer secretos.
- **Resultado esperado:** pendiente identificado con su motivo y tratamiento permitido; no
  se fuerza un reenvío o reproceso sin revisar las condiciones de la fuente propietaria.
  La supervisión del Worker no presupone un endpoint HTTP de métricas en ese proceso.
- **Fuente vigente:** [Índice SRI](../sri/README.md),
  [Backend — límites y finalización](../architecture/backend.md#límites-y-finalización),
  [Accounting](../architecture/accounting.md), [Métricas](../observability/METRICS.md)
  y [Verificación y supervisión](../deployment/README.md#verificación-y-supervisión).

## 11. Operación diaria, contingencias y recuperación

- **Finalidad:** orientar la jornada y la respuesta a incidencias por los procedimientos existentes.
- **Responsable:** administrador empresarial y operadores para revisión de actividad y cierre;
  responsable técnico para indisponibilidad, recuperación de servicios y restauración autorizada.
- **Configuración necesaria:** usar las secciones de inicio, durante y cierre del runbook diario;
  ante una incidencia consultar su tabla de contingencias y los límites del contrato afectado.
  Para recuperación de datos, identificar el entorno y seguir Backup / Restore con las
  confirmaciones que exige para el sistema real.
- **Resultado esperado:** actividad y pendientes revisados, incidencia escalada cuando corresponde
  y recuperación validada conforme al runbook. La restauración aislada no autoriza sobrescribir datos activos.
- **Fuente vigente:** [Runbook diario](./DAILY_RUNBOOK.md), [Backup / Restore](./BACKUP_RESTORE.md),
  [Índice SRI](../sri/README.md) y [STATUS](../../STATUS.md).

## 12. Mantenimiento, respaldos y seguridad

- **Finalidad:** conservar datos, archivos y configuración y supervisar las garantías del servicio.
- **Responsable:** responsable técnico para respaldos, integridad, restauración aislada,
  secretos, almacenamiento y actualización autorizada; administrador empresarial para revisar
  accesos de su empresa y coordinar las intervenciones que afecten a la operación.
- **Configuración necesaria:** aplicar el runbook de respaldo con destino explícito, resguardo
  separado de secretos y copia externa; usar los procedimientos existentes de actualización y
  rollback. Revisar Redis de autorización, acceso de red y señales de seguridad según el
  despliegue; las intervenciones sobre identidades siguen reservadas al alcance IAM correspondiente.
- **Resultado esperado:** respaldo verificable, acceso y servicios supervisados y cambios
  trazables dentro del alcance autorizado. Los pendientes externos conservan su estado; este
  manual no los declara resueltos ni añade condiciones de producción.
- **Fuente vigente:** [Backup / Restore](./BACKUP_RESTORE.md), [Despliegue](../deployment/README.md),
  [Seguridad](../architecture/security.md), [Métricas](../observability/METRICS.md)
  y [requisitos previos a producción](../../STATUS.md#requisitos-previos-a-producción).
