# Operación y administración del ERP ZH V1

Entrada para el administrador empresarial y el responsable técnico. Este índice organiza las
guías existentes; no sustituye los contratos del [índice canónico](../architecture/README.md)
ni modifica la [jerarquía documental](../../CLAUDE.md#jerarquía-documental).

**ERP FIRST: Standalone independiente de Platform. Producción NO-GO**, conforme a
[STATUS](../../STATUS.md#requisitos-previos-a-producción). La preparación operativa y el ensayo
local no equivalen a autorización de producción ni a conformidad tributaria definitiva.

| Necesidad | Fuente |
|---|---|
| Configuración, permisos, preparación operativa y administración | [Manual de administración](./administration-guide.md) |
| Instalación secuencial y preparación del entorno | [Guía de instalación](../deployment/installation-guide.md) |
| Configuración, arranque y supervisión del stack | [Despliegue API + Worker](../deployment/README.md) |
| Inicio, seguimiento y cierre de jornada; contingencias | [Runbook diario](./daily-runbook.md) |
| Respaldo, integridad y restauración aislada o real | [Backup / Restore](./backup-restore.md) |
| Preparación antes de la operación real de una empresa | [Checklist de puesta en marcha](./go-live-checklist.md) |
| Señales de seguridad y procesos recurrentes | [Métricas](../observability/metrics.md) y [supervisión del stack](../deployment/README.md#verificación-y-supervisión) |
| Estado de entregas, aceptaciones y limitaciones | [STATUS](../../STATUS.md) |
| Requisitos y autorización de producción | [STATUS — requisitos previos a producción](../../STATUS.md#requisitos-previos-a-producción) |

Los procedimientos se ejecutan solo dentro del entorno y alcance autorizados. Las capacidades
del producto se consultan en [FEATURES](../../FEATURES.md); los permisos y el contexto efectivo
determinan qué acciones puede realizar cada usuario.
