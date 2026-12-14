# ERP ZH V1 — ZH Technologies

ERP **multiempresa** para Ecuador, con facturación electrónica **SRI**, ventas y caja, compras y gastos,
inventario, cuentas por cobrar y por pagar, contabilidad, empleados y carga inicial; interfaz en
**español e inglés**. Producto **ERP FIRST**: funciona de forma independiente en modalidad Standalone y
admite integración opcional con ZH Platform ([frontera](ERP_CORE_FREEZE.md)).

## Estado

Desarrollo funcional V1 terminado y alcance congelado; **producción NO-GO** hasta satisfacer sus requisitos
obligatorios. Estado vigente, aceptaciones, riesgos y requisitos de producción: [STATUS](STATUS.md).
Capacidades implementadas: [FEATURES](FEATURES.md).

## Arquitectura resumida

- **Backend:** .NET 10, Clean Architecture (Domain, Application, Infrastructure, API), CQRS con MediatR,
  FluentValidation y EF Core sobre PostgreSQL 16; Redis 7 para autorización y caché.
- **Frontend:** SPA en React + TypeScript con Vite y Design System propio.
- **Aislamiento:** tenant → empresa → sucursal, fail-closed; autorización por permisos efectivos.
- **Calidad:** guardrails de arquitectura, pruebas por capa, E2E con Playwright y CI modular en GitHub Actions.

Detalle: [mapa del sistema](docs/architecture/system-overview.md), [Arquitectura](docs/architecture/architecture.md)
y [Seguridad](docs/security/security.md). Stack permitido: [desarrollo](docs/development/development.md#stack-oficial).

## Centro documental

Entrada general por responsabilidad: [docs/README.md](docs/README.md). Las reglas globales y la jerarquía
documental están en [CLAUDE.md](CLAUDE.md#jerarquía-documental) (entrada Codex: [AGENTS.md](AGENTS.md)).

| Necesito | Fuente oficial |
|----------|----------------|
| Comportamiento funcional por módulo | [SSOT funcionales](docs/functional/README.md) |
| Reglas técnicas y gates | [Índice normativo](docs/architecture/README.md) · [Gates](ARCHITECTURE_GATES.md) |
| Decisiones de arquitectura | [ADRs](docs/decisions/README.md) |
| Arranque local, stack y pruebas | [Desarrollo](docs/development/development.md) · [Pruebas](docs/testing/README.md) |
| Instalación y preparación de producción | [Guía de instalación](docs/deployment/installation-guide.md) · [Despliegue](docs/deployment/README.md) |
| Administración y operación | [Índice operativo](docs/operations/README.md) |
| Uso del sistema | [Manual de usuario](docs/user-guide/user-manual.md) |
| Actuaciones abiertas y ampliaciones futuras | [WORK_QUEUE](docs/agent/work-queue.md) · [ROADMAP](docs/roadmap.md) |
| Contribución | [CONTRIBUTING](CONTRIBUTING.md) |
| Índice maestro | [CONTEXT](CONTEXT.md) |

## Estructura del repositorio

```
erp-saas/
├── backend/           # .NET — src/, tests en ERP.*.Tests
├── frontend/          # React SPA — src/, e2e/
├── infrastructure/    # Docker, postgres, deploy templates
├── docs/              # Centro documental: SSOT, arquitectura, ADRs, operación y evidencias
├── scripts/           # dev/, ci/, db/
├── tools/             # Guardrails, generators, quality
└── .github/workflows/ # CI modular
```

## Arranque rápido

```powershell
docker compose up -d                  # Postgres :5435, Redis :6379
.\scripts\dev-launcher.ps1            # menú: migraciones + API + Vite + estado First Run
```

Arranque manual, configuración por entorno y scripts: [Desarrollo](docs/development/development.md#arranque-local).
La instalación inicial del primer administrador la completa el propietario mediante
[First Run](docs/architecture/first-run.md).

## Troubleshooting

| Problema | Acción |
|----------|--------|
| Puerto 5435 ocupado | `docker compose down` o cambiar puerto en compose |
| Migraciones EF | `dotnet ef migrations list --project ERP.Infrastructure --startup-project ERP.API` (en `backend/src`) |
| Refresh 401 tras F5 | Verificar cookie `Path=/api`; ver [identidad](docs/security/identity.md) |
| CI stack audit falla | Revisar `scripts/stack-allowlist.json` |

## Baseline de arquitectura

Tag Git **`architecture-v1.0`**: estructura y gobernanza congeladas; no es un congelamiento funcional.
Registro: [RELEASES](RELEASES/README.md).
