# Instalación del ERP ZH V1

Guía secuencial para el responsable de instalación. Organiza la lectura y ejecución de los
procedimientos existentes; sus comandos, configuraciones y contratos permanecen en las fuentes
enlazadas. Se aplica la [jerarquía documental](../../CLAUDE.md#jerarquía-documental).

**Producción NO-GO**, conforme a [STATUS](../../STATUS.md#requisitos-previos-a-producción).
Esta guía no autoriza instalaciones, cambios sobre datos ni despliegues. Los resultados esperados
de cada etapa son criterios de lectura del procedimiento, no verificaciones ya ejecutadas ni
requisitos nuevos. Los pendientes externos conservan su estado en STATUS.

El ensayo local del stack de aplicación y la producción utilizan el
[runbook de despliegue](./README.md), con destinos y autorizaciones distintos. El arranque de
desarrollo descrito en [DEVELOPMENT](../development/development.md#arranque-local) no sustituye ese ensayo
ni acredita preparación del servidor productivo. ERP FIRST se mantiene: Standalone opera
independientemente de Platform; sus pendientes no son requisitos automáticos del ERP independiente.

## 1. Requisitos previos de infraestructura

- **Objetivo:** identificar el stack soportado y la topología que se va a preparar.
- **Procedimiento canónico:** consultar [Stack oficial](../development/development.md#stack-oficial),
  [Topología única](./README.md#topología-única) y [Preparación](./README.md#preparación).
  Para producción, consultar además [Dominio / SSL](./README.md#dominio--ssl) y los
  [requisitos pendientes](../../STATUS.md#requisitos-previos-a-producción).
- **Resultado esperado:** servicios externos, host, red, persistencia e imágenes identificados
  para la topología documentada; versiones tomadas de la fuente oficial.
- **Impide continuar:** infraestructura necesaria no disponible o destino sin identificar.
  Un dominio, TLS o recurso productivo pendiente no se considera resuelto por un ensayo local.

## 2. Selección del entorno y modalidad

- **Objetivo:** fijar el destino efectivo y distinguir Standalone de ManagedSaaS.
- **Procedimiento canónico:** seguir [Base de datos por entorno](./README.md#base-de-datos-por-entorno)
  y [Configuración y bases por entorno](../development/development.md#configuración-y-bases-por-entorno).
  Para la modalidad, consultar [Modalidad de despliegue](./README.md#modalidad-de-despliegue-y-derechos-comerciales-zh-platform-f3)
  e [Instalación inicial y paso a ManagedSaaS](./README.md#instalación-inicial-y-paso-a-managedsaas-zh-platform-f4-a).
- **Resultado esperado:** entorno y base inequívocos; instalación inicial en Standalone y,
  si corresponde, transición posterior mediante el procedimiento soportado. Standalone no
  requiere configurar la integración Platform.
- **Impide continuar:** confundir desarrollo, ensayo y producción; compartir el ensayo con un
  E2E activo; intentar First Run directamente en ManagedSaaS o eludir la marca de modalidad.

## 3. PostgreSQL, Redis, red y almacenamiento persistente

- **Objetivo:** disponer de los servicios y almacenamiento que utilizarán API y Worker.
- **Procedimiento canónico:** seguir [Preparación](./README.md#preparación),
  [Redis de autorización](./README.md#redis-de-autorización-requisito-de-seguridad-sec-06) y
  [Configuración compartida y específica](./README.md#configuración-compartida-y-específica).
  Consultar [Migraciones](../database/database.md#migraciones) para la instalación nueva y
  [Requisitos operativos de First Run](../architecture/first-run.md#requisitos-operativos-y-límites).
- **Resultado esperado:** conexiones del entorno previsto, red accesible y almacenamiento
  durable compartido; esquema de instalación definido por la baseline vigente.
- **Impide continuar:** Redis incompatible, conexiones incoherentes, red inaccesible o volumen
  previo sustituido por uno vacío. Una base existente no se da por actualizada al cambiar la
  baseline; cualquier intervención sobre ella conserva las autorizaciones de DATABASE.

## 4. Variables y secretos

- **Objetivo:** preparar la configuración del entorno sin exponer material sensible.
- **Procedimiento canónico:** aplicar [Preparación](./README.md#preparación),
  [Configuración compartida y específica](./README.md#configuración-compartida-y-específica),
  [Variables SEC-A01](./README.md#variables-sec-a01-envapp-y-obligaciones-de-despliegue) y
  [Resguardo de configuración](../operations/BACKUP_RESTORE.md#3-cómo-guardar-envapp-de-forma-segura).
  Solo si corresponde a la modalidad elegida, consultar [Integración Platform](./README.md#integración-zh-platform-zh-platform-f2).
- **Resultado esperado:** configuración completa y validable mediante el procedimiento del
  runbook; secretos conservados por el mecanismo del entorno y fuera del repositorio.
- **Impide continuar:** variables obligatorias ausentes, valores de plantilla sin completar,
  secretos expuestos o configuración de seguridad del despliegue sin verificar.

## 5. Construcción y arranque de API, Worker y frontend

- **Objetivo:** levantar el stack con el orden y las imágenes establecidos.
- **Procedimiento canónico:** seguir [Construir y arrancar](./README.md#construir-y-arrancar).
  La transición del servidor real sigue [Transición real de Coolify](./README.md#transición-real-de-coolify-pendiente-de-inspección),
  sujeta al NO-GO y a las autorizaciones vigentes.
- **Resultado esperado:** API disponible tras migraciones/bootstrap, Worker con la misma
  imagen de API y frontend conectado a la URL prevista.
- **Impide continuar:** validación de configuración fallida, API sin readiness, imágenes
  incompatibles o procesos anteriores con ejecución de jobs aún activos. El arranque del ensayo
  no autoriza repetirlo sobre producción.

## 6. Instalación inicial del propietario mediante First Run

- **Objetivo:** completar el alta inicial por la única vía soportada.
- **Procedimiento canónico:** el propietario sigue [First Run — Flujo](../architecture/first-run.md#flujo),
  [Alta inicial](../architecture/first-run.md#alta-inicial) y
  [Seguridad y reglas para agentes](../architecture/first-run.md#seguridad-y-reglas-para-agentes).
  El paso posterior a ManagedSaaS, si aplica, sigue la sección de modalidad enlazada en la etapa 2.
- **Resultado esperado:** instalación inicial confirmada y acceso del propietario mediante
  el flujo documentado. Si ya está inicializada, se conserva ese estado y no se repite el alta.
- **Impide continuar:** falta de propiedad exclusiva, token no válido o fallo transaccional.
  Los agentes no obtienen ni consumen el token, crean administradores o restablecen credenciales
  sin la autorización expresa exigida por First Run.

## 7. Verificación de servicios y procesos recurrentes

- **Objetivo:** comprobar disponibilidad y ejecución separada de los procesos de fondo.
- **Procedimiento canónico:** aplicar [Verificación y supervisión](./README.md#verificación-y-supervisión)
  y, ante fallos, [Troubleshooting](./README.md#troubleshooting).
- **Resultado esperado:** servicios disponibles y heartbeat, colas y procesos recurrentes
  coherentes con el runbook; los registros históricos se distinguen de procesos vivos.
- **Impide continuar:** servicios no disponibles, heartbeat vencido, reinicios reiterados o
  ejecución de jobs en procesos que no corresponden. La disponibilidad técnica no acredita
  aceptación funcional, conformidad tributaria ni autorización de producción.

## 8. Configuración inicial de empresa y servicios SRI

- **Objetivo:** preparar la operación de la empresa y los servicios aplicables.
- **Procedimiento canónico:** seguir [Empresa / SRI](../operations/GO_LIVE_CHECKLIST.md#3-empresa--sri)
  y las secciones operativas de empresa del [checklist](../operations/GO_LIVE_CHECKLIST.md).
  Consultar [SRI / Certificado electrónico](./README.md#sri--certificado-electrónico),
  [SMTP](./README.md#smtp-correo-de-factura-autorizada) y el
  [índice fiscal vigente](../sri/README.md); estado y limitaciones en [STATUS](../../STATUS.md).
- **Resultado esperado:** datos de empresa y preparación operativa identificados, con ambiente
  SRI confirmado y faltantes visibles para las capacidades que se habilitarán.
- **Impide continuar:** datos, certificado o configuración requeridos para la operación elegida
  ausentes; decisiones fiscales externas pendientes no se sustituyen por supuestos.
  El paso a SRI Producción exige la autorización explícita prevista en el checklist.

## 9. Backup inicial y restauración aislada

- **Objetivo:** disponer de un respaldo verificable y comprobar su recuperación sin tocar el sistema real.
- **Procedimiento canónico:** seguir [Backup / Restore](../operations/BACKUP_RESTORE.md),
  en particular [Ejecutar el backup](../operations/BACKUP_RESTORE.md#4-ejecutar-el-backup),
  [Validar integridad](../operations/BACKUP_RESTORE.md#5-validar-integridad-sin-restaurar-recomendado-primero)
  y [Restore drill aislado](../operations/BACKUP_RESTORE.md#6-restore-drill-aislado-recomendado-antes-de-una-puesta-en-marcha).
- **Resultado esperado:** respaldo correspondiente al entorno seleccionado, integridad
  comprobada y restauración en recursos temporales conforme al runbook; secretos resguardados aparte.
- **Impide continuar:** respaldo ilegible, discrepancia de integridad o de destino, o drill
  fallido. El drill no autoriza restaurar sobre la base o el almacenamiento activos.

## 10. Checklist de puesta en marcha y autorización de producción

- **Objetivo:** reunir la verificación operativa y las decisiones previas a la operación real.
- **Procedimiento canónico:** completar el [Checklist de puesta en marcha](../operations/GO_LIVE_CHECKLIST.md)
  por empresa con sus responsables y evidencias; contrastar los
  [requisitos previos a producción de STATUS](../../STATUS.md#requisitos-previos-a-producción).
- **Resultado esperado:** situación de cada punto documentada y decisiones pendientes
  identificadas en sus fuentes. El ensayo local solo acredita lo verificado en ese entorno.
- **Impide continuar:** **producción NO-GO** vigente, requisitos pendientes o ausencia de
  autorización de despliegue. Completar esta guía, superar CI o disponer de comprobantes
  autorizados en Pruebas no levanta el NO-GO ni acredita conformidad tributaria definitiva.

## 11. Actualización, rollback y recuperación

- **Objetivo:** utilizar los procedimientos existentes ante un cambio de versión o una recuperación.
- **Procedimiento canónico:** seguir [Apagar, respaldar y rollback](./README.md#apagar-respaldar-y-rollback)
  y [Migraciones](../database/database.md#migraciones). Para recuperación real, aplicar
  [Restaurar sobre el sistema real](../operations/BACKUP_RESTORE.md#8-restaurar-sobre-el-sistema-real-solo-con-confirmación-explícita)
  y [Validar después de un restore](../operations/BACKUP_RESTORE.md#9-validar-después-de-un-restore).
- **Resultado esperado:** versión y esquema compatibles, datos y archivos preservados y
  servicios verificados después de la intervención autorizada.
- **Impide continuar:** incompatibilidad del esquema con la versión anterior, respaldo no
  verificado o falta de confirmación explícita para restaurar datos reales. Cambiar una imagen
  no revierte migraciones ni crea un camino de actualización que DATABASE no contemple.
