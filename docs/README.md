# Documentación del ERP ZH

Entrada general de la documentación profesional. Este índice organiza fuentes por responsabilidad;
no agrega normativa, estados ni autorizaciones. Cada documento conserva su autoridad y alcance
bajo la [jerarquía global](../CLAUDE.md#jerarquía-documental).

| Responsabilidad | Fuentes |
|---|---|
| Arquitectura y contratos funcionales | [Arquitectura](architecture/README.md) · [Mapa del sistema](architecture/system-overview.md) · [SSOT funcionales](functional/README.md) |
| Frontend y Design System | [Frontend](frontend/README.md) · [Design System](design-system/README.md) · [Navegación](navigation/README.md) |
| Seguridad y persistencia | [Seguridad](security/README.md) · [Persistencia](database/README.md) |
| Integraciones y cumplimiento SRI | [Integraciones](integration/README.md) · [SRI](sri/README.md) |
| Platform | [Integración ERP–Platform](platform/README.md) |
| Decisiones y especificaciones | [ADRs](decisions/README.md) · [Especificaciones y diseños](specifications/README.md) |
| Desarrollo y pruebas | [Desarrollo](development/README.md) · [Pruebas](testing/README.md) |
| Instalación y administración | [Instalación](deployment/installation-guide.md) · [Despliegue](deployment/README.md) · [Administración y operación](operations/README.md) · [Observabilidad](observability/README.md) |
| Manual de usuario | [Manual](user-guide/user-manual.md) · [Índice por capítulos](user-guide/README.md) |
| Evidencias e históricos | [Evidencias](evidence/README.md) · [Históricos](archive/README.md) |
| Gobernanza y seguimiento | [Reglas globales](../CLAUDE.md#jerarquía-documental) · [Enforcement](architecture/enforcement.md) · [Gates](../ARCHITECTURE_GATES.md) · [Estado](../STATUS.md) · [Capacidades](../FEATURES.md) · [Actuaciones abiertas](agent/WORK_QUEUE.md) · [Planificación](ROADMAP.md) |

## Excepciones técnicas y trazabilidad

Se conservan las entradas convencionales `README.md`, `AGENTS.md` y `CLAUDE.md`;
los identificadores de ADR y evidencias, planes históricos y archivos oficiales externos
mantienen sus nombres para preservar citas y trazabilidad. Los criterios generales se consultan
en [nomenclatura documental](architecture/naming.md#nomenclatura-documental).

- [ARCHITECTURE-RULES.md](ARCHITECTURE-RULES.md): adaptador de entrada existente.
- [ROADMAP.md](ROADMAP.md) y [agent/WORK_QUEUE.md](agent/WORK_QUEUE.md): planificación y actuaciones abiertas; no autorizan implementación.
- [ProgressDashboard/](ProgressDashboard/README.md): contrato y consumidores automatizados; las salidas se mantienen por sus generadores y renderer existentes.
- [future-platform/API_USAGE_GRAPH.json](future-platform/API_USAGE_GRAPH.json): artefacto automatizado cuya ruta consumen el extractor y el validador de endpoints.

Las rutas retiradas que conserva el clasificador CI cubren el lado eliminado de diffs de
renombrado o borrado; no representan documentos vigentes ni adaptadores de compatibilidad.
Las referencias históricas deliberadas y los hashes de evidencia conservan el alcance de su registro.

El cambio `METRICS.md` → `metrics.md` conserva la materia y solo normaliza mayúsculas.
En sistemas sin distinción de mayúsculas se revisa la escritura exacta con
`git -c core.ignorecase=false status --short`; no se modifica la configuración del repositorio.
