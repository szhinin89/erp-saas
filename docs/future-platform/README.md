# Platform Control Plane — documentación

> ## 🚧 FUTURO / NO IMPLEMENTADO
>
> Este documento describe una posible plataforma externa futura.
>
> **NO forma parte del ERP actual.**
>
> No debe utilizarse como guía para desarrollar código dentro de ERP Core.

---

**Decisiones aprobadas por el propietario (2026-12-11):** prevalecen sobre las propuestas
históricas de esta carpeta; no autorizan implementación.

| Documento | Uso |
|-----------|-----|
| [ZH-PLATFORM-V1-APPROVED-DECISIONS.md](./ZH-PLATFORM-V1-APPROVED-DECISIONS.md) | Alcance funcional D01–D20 de ZH Platform V1 |
| [ZH-ERP-PLATFORM-INTEGRATION-ARCHITECTURE-01.md](./ZH-ERP-PLATFORM-INTEGRATION-ARCHITECTURE-01.md) | Contrato F0-D01–F0-D09 y ERP FIRST: condiciones de los ajustes del ERP; conciliado en los addenda de [ADR-ERP-001](../decisions/ADR-ERP-001-core-independence.md) y [ADR-ERP-002](../decisions/ADR-ERP-002-platform-separation.md) |

El aviso anterior se aplica a las propuestas históricas siguientes.

**Empezar aquí (equipo):** [TEAM-NAMING-GUIDE.md](./TEAM-NAMING-GUIDE.md)

| Documento | Uso |
|-----------|-----|
| [TEAM-NAMING-GUIDE.md](./TEAM-NAMING-GUIDE.md) | Naming, rutas, prohibiciones — **referencia diaria** |
| [CANONICAL-ROUTES.md](./CANONICAL-ROUTES.md) | API `/api/platform/*` y UI `/platform/*` |
| [CLEAN_TARGET_MODEL.md](./CLEAN_TARGET_MODEL.md) | Mapa entidad → tabla → API → frontend |
| [PRODUCTION-READINESS.md](./PRODUCTION-READINESS.md) | Checklist pre-producción |

Guards CI anti-regresión activos: [`docs/ci/CI_GUARD_RULES.md`](../ci/CI_GUARD_RULES.md) (protección del repo actual, no es contenido futuro).

Artefacto CI (generado): [API_USAGE_GRAPH.json](./API_USAGE_GRAPH.json) — no editar a mano; regenerar con `node tools/architecture/extract-api-usage-graph.mjs`.
