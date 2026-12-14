# ERP ZH V1 — ZH Technologies

Monorepo enterprise: **backend** (.NET 10, Clean Architecture, PostgreSQL) + **frontend** (Vite, React, TypeScript).

## Visión

ERP **multi-tenant** para Ecuador, independiente en modalidad Standalone y con integración opcional con Platform: facturación electrónica **SRI**, inventario, contabilidad, ventas, compras, RBAC e i18n **es / en**.

## Documentación

| Necesito | Documento |
|----------|-----------|
| Documentación por responsabilidad | [docs/README.md](docs/README.md) |
| Índice maestro | [`CONTEXT.md`](CONTEXT.md) |
| Arquitectura vigente | [`docs/architecture/system-overview.md`](docs/architecture/system-overview.md) — ver jerarquía documental en [`CLAUDE.md`](CLAUDE.md#jerarquía-documental) |
| Reglas globales de agentes | [`CLAUDE.md`](CLAUDE.md); entrada Codex: [`AGENTS.md`](AGENTS.md) |
| Reglas técnicas canónicas (Codex, Claude, Cursor, PR) | [`docs/architecture/README.md`](docs/architecture/README.md) |
| Gates bloqueantes PR / CI / agentes | [`ARCHITECTURE_GATES.md`](ARCHITECTURE_GATES.md) |
| Congelamiento arquitectura ERP Core | [`ERP_CORE_FREEZE.md`](ERP_CORE_FREEZE.md) |
| Estado delivery | [`STATUS.md`](STATUS.md) |
| Módulos del producto | [`FEATURES.md`](FEATURES.md) |
| Arranque, stack, tests | [`docs/development/development.md`](docs/development/development.md) |
| Instalación secuencial, ensayo local y preparación de producción (NO-GO) | [Guía de instalación](docs/deployment/installation-guide.md) |
| Administración empresarial, operación y mantenimiento técnico | [Índice operativo](docs/operations/README.md) |
| Capacitación y consulta de procesos empresariales | [Manual de usuario](docs/user-guide/user-manual.md) · [Índice](docs/user-guide/README.md) |
| Contribución (PR, tests, estándares) | [`CONTRIBUTING.md`](CONTRIBUTING.md) |
| Decisiones de arquitectura (ADRs) | [`docs/decisions/`](docs/decisions/) |

## Estructura del repositorio

```
erp-saas/
├── backend/           # .NET — src/, tests en ERP.*.Tests
├── frontend/          # React SPA — src/, e2e/
├── infrastructure/    # Docker, postgres, deploy templates
├── docs/              # Documentación producto + ADRs + security
├── scripts/           # dev/, ci/, db/
├── tools/             # Guardrails, generators, quality
└── .github/workflows/ # CI modular (architecture, backend, frontend, e2e, security)
```

## Stack

PostgreSQL 16 · Redis 7 · EF Core · MediatR · FluentValidation · JWT + refresh rotation · Vite · Playwright · Docker Compose · GitHub Actions.

Stack permitido y auditoría: [`docs/development/development.md`](docs/development/development.md#stack-oficial) · `scripts/ci/verify-stack-allowlist.ps1`.

## Arranque rápido

```powershell
docker compose up -d                    # Postgres :5435, Redis :6379
.\scripts\dev-launcher.ps1            # menú: migraciones + API + Vite + estado First Run
# Manual EF:
cd backend/src && dotnet ef database update --project ERP.Infrastructure --startup-project ERP.API
dotnet run --project ERP.API --launch-profile http   # http://localhost:5003
cd frontend && npm run dev                             # http://localhost:5173
```

First Run (alta del primer administrador): [`docs/architecture/first-run.md`](docs/architecture/first-run.md)

Config: user-secrets de ERP.API (`erp_zh_dev`) — ver [`docs/development/development.md`](docs/development/development.md#configuración-y-bases-por-entorno). Stack app: [`docs/deployment/README.md`](docs/deployment/README.md).

## Auth

Access token en memoria · refresh en cookie httpOnly · rotación por familia · multi-tab (Web Locks + BroadcastChannel). Ver [`docs/security/security.md`](docs/security/security.md) · [`docs/security/identity.md`](docs/security/identity.md).

## CI/CD

Orquestador: [`.github/workflows/ci.yml`](.github/workflows/ci.yml)

| Workflow | Job |
|----------|-----|
| `architecture.yml` | Stack allowlist + guardrails |
| `backend-ci.yml` | 4 proyectos completos + 8 grupos Infrastructure + 6 golden en Windows; TRX y tiempos |
| `build-and-deploy.yml` | Publicación tras los gates de CI; sin repetir pruebas |
| `frontend-ci.yml` | lint, build y guardrails frontend (sin API ni E2E) |
| `security.yml` | Identity guardrails (reusable) |
| `e2e.yml` | Entrada manual que reutiliza `e2e-manual.yml` |
| `e2e-manual.yml` | E2E completo: PostgreSQL, migraciones, seed, API disponible y Playwright |

## Baseline arquitectura

Tag Git: **`architecture-v1.0`** — estructura y gobernanza congeladas. Evolución: ver [`docs/architecture/system-overview.md`](docs/architecture/system-overview.md) y [`RELEASES/README.md`](RELEASES/README.md).

## Troubleshooting

| Problema | Acción |
|----------|--------|
| Puerto 5435 ocupado | `docker compose down` o cambiar puerto en compose |
| Migraciones EF | `dotnet ef migrations list --project ERP.Infrastructure --startup-project ERP.API` (en `backend/src`) |
| Refresh 401 tras F5 | Verificar cookie `Path=/api`; ver [`docs/security/identity.md`](docs/security/identity.md) |
| CI stack audit falla | Revisar `scripts/stack-allowlist.json` |

Detalle: [`docs/development/development.md`](docs/development/development.md).
