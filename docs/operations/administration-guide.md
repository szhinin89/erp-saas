# Manual de administración del ERP ZH V1

Manual para el administrador empresarial y el responsable técnico. Orienta la configuración y
supervisión de capacidades implementadas; los detalles funcionales y procedimientos se consultan
en las fuentes enlazadas. No sustituye las SSOT ni los runbooks y no concede permisos ni autoriza
intervenciones. Alcance del producto: [FEATURES](../../FEATURES.md). Entregas, aceptaciones y
limitaciones: [STATUS](../../STATUS.md).

**ERP FIRST y Standalone independiente de Platform. Producción NO-GO**, según los
[requisitos vigentes](../../STATUS.md#requisitos-previos-a-producción). Un ensayo local, la
preparación de empresa o una autorización SRI en Pruebas no habilitan la operación productiva.

La navegación disponible depende de la sesión y sus permisos; localizar las pantallas mediante
el [mapa de menú](../navigation/menu-map.md) y el menú autenticado. Los enlaces de preparación
orientan a la pantalla propietaria; no conceden autorización para editarla. El comportamiento
funcional se rige por las [SSOT funcionales](../functional/README.md).

El manual se organiza en configuración, permisos y acceso, preparación operativa y administración
continua. Cada tarea indica finalidad, responsable, configuración necesaria, resultado y fuente vigente.

## 1. Configuración del ERP

### 1.1 Configuración inicial de empresa

- **Finalidad:** completar la información que identifica a la empresa y revisar su preparación.
- **Responsable:** administrador empresarial para los datos editables de su empresa; el alta,
  RUC y estado de empresa corresponden a la administración global autorizada. El responsable
  técnico atiende los fallos de disponibilidad, no sustituye esa autorización empresarial.
- **Configuración necesaria:** revisar Datos de la empresa, información de contacto, datos
  regionales, marca y documentos en las secciones disponibles; consultar Preparación con la
  empresa y sucursal correctas y seguir sus destinos para atender faltantes.
- **Resultado esperado:** datos empresariales coherentes y faltantes identificados por su
  operación propietaria. El diagnóstico consulta la configuración; no la corrige automáticamente.
- **Fuente vigente:** [Configuración empresarial](../functional/company-configuration.md#identidad-de-empresa-quién-edita-qué),
  [preparación de empresa](../architecture/company-readiness.md) y [Empresa / SRI](./go-live-checklist.md#3-empresa--sri).

### 1.2 Sucursales, establecimientos, puntos de emisión y bodegas

- **Finalidad:** organizar la estructura operativa y su relación con la emisión y el inventario.
- **Responsable:** administrador empresarial o usuario con permisos de la empresa; responsable
  técnico para incidencias del servicio, sin sustituir la configuración mediante cambios directos en datos.
- **Configuración necesaria:** revisar sucursales, establecimientos y puntos de emisión en
  Configuración, y bodegas en Inventario; comprobar sus asociaciones y estado en la empresa.
  Revisar la bodega de venta de la sucursal y el punto asignado a cada caja.
- **Resultado esperado:** estructura correspondiente a la empresa y sucursal elegidas, con
  requisitos de caja, bodega y emisión visibles en Preparación.
- **Fuente vigente:** [Sucursales](../functional/company-configuration.md#sucursales),
  [establecimientos y puntos de emisión](../functional/company-configuration.md#establecimientos-y-puntos-de-emisión),
  [Inventario](../functional/inventory.md), [ámbito de la preparación](../architecture/company-readiness.md#ámbito-empresa-y-sucursal-activa)
  y [Mapa de menú](../navigation/menu-map.md).

### 1.3 Configuración fiscal, certificados y secuencias documentales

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
- **Fuente vigente:** [Índice SRI](../sri/README.md), [diagnóstico de configuración SRI](../functional/company-configuration.md#diagnóstico-de-configuración-sri),
  [preparación de empresa](../architecture/company-readiness.md), [Retenciones](../functional/retentions.md),
  [Secuencias documentales](../architecture/frozen-infrastructure.md#secuencias-documentales)
  y [Empresa / SRI](./go-live-checklist.md#3-empresa--sri).

### 1.4 Configuración contable y políticas operativas

- **Finalidad:** establecer la configuración contable y los parámetros que usa la operación.
- **Responsable:** administrador empresarial y usuario contable autorizado para la configuración
  de su empresa; responsable técnico para incidencias de ejecución o almacenamiento.
- **Configuración necesaria:** revisar modo contable y vigencia, plan, reglas, cuentas y períodos
  que correspondan al uso elegido, mediante las pantallas existentes. Consultar la SSOT antes de
  cambiar el modo; revisar Parámetros generales y Políticas de documentos según su contrato,
  sin interpretar una opción de aprobación como un flujo implementado.
- **Resultado esperado:** configuración aplicable a las operaciones y su fecha de negocio;
  permisos, políticas documentales y estado contable se revisan en sus fuentes respectivas.
- **Fuente vigente:** [Accounting](../functional/accounting.md),
  [Permisos y política documental](../security/security.md#permisos-vs-política-de-flujo-documental-document-flow-policy-01)
  [Configuración organizacional](../functional/company-configuration.md#configuración-organizacional),
  [Gastos](../functional/expenses.md) y [Mapa de menú](../navigation/menu-map.md).

### 1.5 Catálogos, clientes, proveedores e ítems

- **Finalidad:** disponer de maestros utilizables en los flujos comerciales e inventario.
- **Responsable:** administrador empresarial y usuarios delegados con permisos para cada catálogo;
  responsable técnico solo para incidencias o cargas técnicas expresamente autorizadas.
- **Configuración necesaria:** mantener clientes y proveedores desde sus módulos; productos,
  servicios, categorías, atributos y precios desde Productos y servicios; catálogos laborales desde
  Empleados. Revisar naturaleza, estado, códigos y configuración tributaria del ítem según su
  contrato; consumir los catálogos SRI existentes, sin sustituirlos por valores manuales de
  infraestructura.
- **Resultado esperado:** maestros identificados y seleccionables por las operaciones permitidas,
  con el alcance de empresa o tenant definido por su fuente propietaria.
- **Fuente vigente:** [Clientes y proveedores](../functional/business-partners.md), [Ítems](../functional/items.md),
  [Empleados](../functional/employees.md),
  [Mapa de menú](../navigation/menu-map.md) e [índice SRI](../sri/README.md).

## 2. Permisos y acceso

### 2.1 Responsabilidades del administrador empresarial y técnico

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
- **Fuente vigente:** [Seguridad](../security/security.md), [Identidad](../security/identity.md),
  [First Run](../architecture/first-run.md) y [seguridad de puesta en marcha](./go-live-checklist.md#2-seguridad).

### 2.2 Usuarios, perfiles, permisos y contexto operativo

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
- **Fuente vigente:** [Seguridad](../security/security.md), [Identidad y contexto operativo](../security/identity.md)
  y [navegación](../navigation/menu-map.md).

## 3. Preparación operativa

### 3.1 Carga inicial y preparación operativa

- **Finalidad:** preparar los saldos y datos de apertura antes de la operación empresarial.
- **Responsable:** administrador empresarial y responsables de inventario y contabilidad para
  los datos de apertura; responsable técnico para respaldo y disponibilidad del entorno.
- **Configuración necesaria:** utilizar Carga inicial y revisar sus datos de apertura según el
  contrato contable y de inventario. Contrastar catálogo e inventario inicial con el checklist;
  revisar Preparación por sucursal para identificar faltantes y sus pantallas de corrección.
- **Resultado esperado:** datos de apertura revisados y situación operativa visible por sucursal.
  Completar la preparación no equivale a autorización de producción ni a validación fiscal definitiva.
- **Fuente vigente:** [Carga inicial](../functional/initial-load.md), [Accounting](../functional/accounting.md),
  [Inventario](../functional/inventory.md), [preparación de empresa](../architecture/company-readiness.md),
  [Checklist de puesta en marcha](./go-live-checklist.md)
  y [STATUS](../../STATUS.md).

### 3.2 Cajas, medios de pago e impresión

- **Finalidad:** preparar el puesto de venta y los medios que utilizará la jornada.
- **Responsable:** administrador empresarial para cajas y configuración operativa; usuario
  autorizado para apertura y cierre; responsable técnico para impresora, Print Agent y fallos de servicio.
- **Configuración necesaria:** revisar caja activa, sucursal y punto de emisión, medios de pago
  y su correspondencia SRI, y cuentas contables cuando proceda. Preparar la estación de impresión
  o descarga de RIDE mediante las referencias existentes, sin confundir imprimir un RIDE con
  habilitar la emisión fiscal física.
- **Resultado esperado:** caja evaluada con sus propios requisitos, medios de pago preparados y
  salida documental disponible según el estado del comprobante y la preparación del puesto.
- **Fuente vigente:** [Caja y bancos](../functional/cash-banks.md),
  [preparación de cajas](../architecture/company-readiness.md#habilitación-preventiva-de-cajas-apertura-de-jornada),
  [Accounting](../functional/accounting.md), [Checklist](./go-live-checklist.md),
  [Runbook diario](./daily-runbook.md) y [Print Agent](../../print-agent/README.md).

## 4. Administración del ERP

### 4.1 Supervisión de comprobantes electrónicos y procesos pendientes

- **Finalidad:** identificar pendientes comerciales, fiscales y contables y derivarlos al flujo soportado.
- **Responsable:** administrador empresarial o usuario autorizado para el monitor y las consultas
  operativas; responsable técnico para salud del stack, conectividad y procesos recurrentes.
- **Configuración necesaria:** revisar el monitor de comprobantes y sus motivos, el ambiente y
  estado de emisión electrónica de la empresa, y los asientos automáticos pendientes según sus
  contratos. El técnico consulta salud, logs, heartbeat y métricas existentes sin exponer secretos.
- **Resultado esperado:** pendiente identificado con su motivo y tratamiento permitido; no
  se fuerza un reenvío o reproceso sin revisar las condiciones de la fuente propietaria.
  La supervisión del Worker no presupone un endpoint HTTP de métricas en ese proceso.
- **Fuente vigente:** [Índice SRI](../sri/README.md), [Ventas](../functional/sales.md),
  [Retenciones](../functional/retentions.md), [Backend — límites y finalización](../architecture/backend.md#límites-y-finalización),
  [Accounting](../functional/accounting.md), [Métricas](../observability/metrics.md)
  y [Verificación y supervisión](../deployment/README.md#verificación-y-supervisión).

### 4.2 Operación diaria, contingencias y recuperación

- **Finalidad:** orientar la jornada y la respuesta a incidencias por los procedimientos existentes.
- **Responsable:** administrador empresarial y operadores para revisión de actividad y cierre;
  responsable técnico para indisponibilidad, recuperación de servicios y restauración autorizada.
- **Configuración necesaria:** usar las secciones de inicio, durante y cierre del runbook diario;
  ante una incidencia consultar su tabla de contingencias y los límites del contrato afectado.
  Para recuperación de datos, identificar el entorno y seguir Backup / Restore con las
  confirmaciones que exige para el sistema real.
- **Resultado esperado:** actividad y pendientes revisados, incidencia escalada cuando corresponde
  y recuperación validada conforme al runbook. La restauración aislada no autoriza sobrescribir datos activos.
- **Fuente vigente:** [Runbook diario](./daily-runbook.md), [Backup / Restore](./backup-restore.md),
  [Índice SRI](../sri/README.md) y [STATUS](../../STATUS.md).

### 4.3 Mantenimiento, respaldos y seguridad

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
- **Fuente vigente:** [Backup / Restore](./backup-restore.md), [Despliegue](../deployment/README.md),
  [Seguridad](../security/security.md), [Métricas](../observability/metrics.md)
  y [requisitos previos a producción](../../STATUS.md#requisitos-previos-a-producción).
