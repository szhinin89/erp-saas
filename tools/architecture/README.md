# Architecture enforcement (Node.js ESM)

Validaciones ejecutables de reglas documentadas en [`docs/architecture/`](../../docs/architecture/README.md). Complementan guardrails PowerShell y NetArchTest. **Cero impacto runtime** — solo CI y desarrollo local.

Rationale histórico: [`docs/decisions/`](../../docs/decisions/README.md) · CI authority: [`docs/architecture/enforcement.md`](../../docs/architecture/enforcement.md#ci-authority)

## Ejecución

Desde la raíz:

```bash
node tools/architecture/run-all.mjs
node tools/architecture/run-all.mjs --json
node tools/architecture/run-all.mjs --annotate   # GitHub ::error/::warning
node tools/architecture/run-all.mjs --only backend-layering
node tools/architecture/run-all.mjs --only documentation
```

Desde `frontend/`:

```bash
npm run architecture:check      # ratchet tests + checks + score + report + annotations en CI
npm run architecture:backend    # solo checks .NET
npm run architecture:report     # regenera architecture-report.json
```

## Salida unificada

Cada ejecución completa de `run-all.mjs` produce:

1. **Consola** — `[PASS]` / `[BASELINE]` / `[FAIL]` / `[WARN]` por check + resumen ratchet y score
2. **JSON** — `tools/architecture/architecture-report.json`, incluyendo findings históricos, novedades y resueltas
3. **GitHub annotations** — solo findings nuevos como errores; warnings conservan su nivel

## Ratchet

`npm run architecture:check` ejecuta primero las pruebas del comparador y del scanner y luego el conjunto completo de checks. La única fuente versionada de baseline es [`architecture-baseline.json`](./architecture-baseline.json): el inventario de ocurrencias agrupadas por identidad estable `(check, rule, file, message)`. La línea no forma parte de la identidad; ocurrencias idénticas sí cuentan con multiplicidad. El baseline se reduce solo por findings auditados y validados; nunca se incrementa automáticamente.

El baseline no se genera ni se incrementa desde el código. Una violación nueva siempre falla, incluso si el total no cambia por una violación histórica resuelta. Resolver deuda pasa y se informa; reducir el snapshot requiere editarlo explícitamente después de revisar la resolución. Baseline inválido/ausente falla cerrado. Un gate PASS significa “sin regresiones nuevas”, no que las violaciones históricas estén aprobadas; el score y los checks crudos continúan mostrándolas.

Ejemplo consola:

```
[PASS] pages-wrapper
[WARN] backend-controller-thin
  ~ backend/src/ERP.API/Controllers/AccessController.cs
    B-controller-warn: controller has 381 lines (warning threshold 150)

Architecture checks OK (9/9 passed).
Warnings: 13 (score impact only).
Architecture score: 74/100 (warning, drift: medium)
```

Ejemplo anotación GitHub:

```
::warning file=backend/src/ERP.API/Controllers/AccessController.cs::B-controller-warn: controller has 381 lines (warning threshold 150)
```

## Protección documental

El check `documentation` del runner existente valida las entradas principales,
el índice general, los índices de Design System, navegación y observabilidad,
las fuentes permanentes de esas familias, operación, SRI, contabilidad y manual de usuario,
`docs/architecture/*.md`, `docs/functional/*.md`, `docs/frontend/*.md`,
`docs/security/*.md`, `docs/database/*.md`, `docs/integration/*.md`,
`docs/integration/event-catalog/*.md`, `docs/specifications/*.md`,
`docs/platform/*.md`, `docs/development/*.md`, `docs/testing/*.md` y `.cursor/rules/*.mdc`: destinos Markdown locales
(incluidas referencias), mayúsculas exactas y anclas en Markdown. No accede a red;
ignora ejemplos en bloques/inline code y comentarios. No recorre archivos históricos
como fuentes, aunque comprueba los destinos que estos documentos enlazan.

Comprueba también que las entradas de agentes enlacen `CLAUDE.md`, que esta fuente
enlace los documentos oficiales y que los adaptadores no mantengan listas de
precedencia propias. No interpreta contradicciones semánticas o de negocio: siguen
requiriendo revisión humana. Alcance y entradas obligatorias: `DOCUMENT_ENTRIES`
en [run-all.mjs](run-all.mjs).

Se ejecuta en `npm run architecture:check` y en el job de arquitectura existente,
sin nuevas dependencias ni jobs. Pruebas focales del control y del ratchet:
`node --test tools/architecture/ratchet.test.mjs` desde la raíz. El score de una
invocación `--only` corresponde a ese subconjunto; no acredita salud global.

## Checks

### Frontend

| Script | Regla | Qué valida |
|--------|-------|------------|
| `check-pages-wrapper.mjs` | PR-6 | `frontend/src/pages/**/*.tsx` — ≤15 líneas, sin hooks/api |
| `check-import-boundaries.mjs` | F-import | Imports prohibidos en pages/modules |
| `check-module-boundaries.mjs` | F-module | Pares de módulos prohibidos (`moduleBoundaries.forbiddenCrossImports`) |
| `check-frontend-subscriber-naming.mjs` | F-subscriber | Owner → subscriber: imports cross-módulo (incl. `import type`/`import()`) solo hacia archivos directos de `modules/<owner>/**/facades/`; facades nombradas `<concepto><Propósito>Facade.ts`; ningún import de CSS privado de otro módulo (`F-subscriber-css-import`; permitido CSS propio, `src/styles/` y `src/components/zh/`). Excluye módulos shared, assets no-estilo y `vi.mock()`. Sin grandfather. Tests: `node --test tools/architecture/check-frontend-subscriber-naming.test.mjs` |
| `check-css-prefixes.mjs` | F-css | Prefijos por área; clases ambiguas |
| `check-design-system.mjs` | F-04 | Design System único (grid/toggle/icon/modal/tabs/table/activity) + pestañas manuales (`F-04-tabs-manual`) y controles nativos con equivalente oficial (`F-04-native-select/-textarea/-input/-checkbox`), con excepciones por archivo, conteo y motivo en `nativeControlAllowances` (solo bajan) |
| `check-css-reachability.mjs` | F-04-css-reach | Dependencia CSS entre rutas: una pantalla (raíz lazy de `routes/`) debe cargar por sí sola las hojas de las clases que usan sus componentes (acceso directo/recarga). Línea base que solo baja en `config/css-reachability.json`. Tests: `node --test tools/architecture/check-css-reachability.test.mjs`; `npm run architecture:css-deps` |
| `check-frontend-precision.mjs` | F-PREC | Ruta única de precisión (06): componente sin `precision`, cualquier `decimals` en JSX, formatter sin escala, `toFixed`/`Intl.NumberFormat`/lectura directa de policy locales y segundas tablas kind → `…Decimals`. Sin grandfather: solo excepciones justificadas que no deciden presentación (`config/frontend-precision.json`, archivo+regla+conteo+reason). Tests: `node --test tools/architecture/check-frontend-precision.test.mjs` |
| `check-backend-precision.mjs` | B-PREC | Trinquete de precisión decimal en backend (SSOT: `docs/architecture/data-standards.md` § Estándar de Precisión Numérica): `Math.Round`/`decimal.Round` con escala literal, helpers de redondeo propios (`Round2`, `RoundAmount`, …) y parámetros con default `FiscalPrecision.Quantity`/`UnitCost`. Deuda existente auditada en `config/backend-precision.json` (archivo+regla+conteo exacto+reason); superarla falla, bajarla avisa. No detecta "faltó usar el provider". Tests: `node --test tools/architecture/check-backend-precision.test.mjs` |
| `check-no-cross-layer.mjs` | F-cross-layer | Pages sin fetch/axios/api directo |

### Backend (heurístico, sin Roslyn)

| Script | Regla | Qué valida |
|--------|-------|------------|
| `check-backend-layering.mjs` | B-layering | `.csproj` — refs de proyecto/paquete por capa |
| `check-backend-clean-architecture.mjs` | B-domain/app | `using` prohibidos en Domain/Application |
| `check-backend-controller-thin.mjs` | B-controller | Líneas efectivas máx. (sin documentación XML `///` ni atributos `[ProducesResponseType(...)]`); EF/SQL inline = error; líneas altas = warning |
| `check-backend-subscriber-rules.mjs` | B-subscriber | `IgnoreQueryFilters()` allowlist; entidades tenant |

`backend-subscriber-rules` es el único check que omite proyectos `*.Tests`: sus fixtures verifican estado persistido sin filtros runtime. El resto del gate continúa escaneando tests. El detector omite comentarios C#/XML y solo reconoce como wrapper la expresión canónica de `PlatformQueryAccessor.AsPlatformQuery`; no infiere que sus callers sean seguros.

## Architecture score

`calculate-score.mjs` + `config/scoring-rules.json` → campos en `architecture-report.json`:

```json
{
  "architectureScore": 74,
  "status": "warning",
  "driftRisk": "medium",
  "summary": { "checksPassed": 9, "violations": 0, "warnings": 13 },
  "modules": { "api-controllers": { "violations": 0, "warnings": 13 } },
  "adrs": ["docs/decisions/ADR-001-modular-monolith.md", "..."]
}
```

Estados: `healthy` (≥90), `warning` (≥70), `critical` (<70). Warnings no fallan CI; violations sí.

## Configuración

| Archivo | Propósito |
|---------|-----------|
| `config/architecture-rules.json` | Reglas FE/BE, exemptions, `backend.*`, `adr.index` |
| `config/css-prefixes.json` | Mapa path → prefijos CSS + globales |
| `config/design-system.json` | Clases deprecadas y patrones F-04 (Design System) |
| `config/css-reachability.json` | Entrada, directorios de rutas y línea base de dependencias CSS entre rutas |
| `config/scoring-rules.json` | Penalizaciones y umbrales de score |
| `architecture-grandfather.json` | Legacy permitido (`backendControllerMaxLines`, `designSystemGrandfathered`, …). Integridad validada por `check-grandfather-integrity.mjs` (entradas muertas/fuera de alcance → FAIL; tests: `check-grandfather-integrity.test.mjs`) |

**Extender reglas:** editar JSON → `npm run architecture:check`. Documentar en [`docs/architecture/enforcement.md`](../../docs/architecture/enforcement.md).

**Excepciones:** preferir refactor. Si inevitable: `exemptions` o grandfather + ADR.

C-03: `handlerHandleMaxLines150` contiene objetos `{file, maxHandleLines, adr}` ([ADR-046](../../docs/decisions/ADR-046-historical-handler-size-debt.md)). El script real PowerShell impide superar cada techo y exige retirar entradas al alcanzar 150 líneas y que cada excepción esté autorizada por [`size-debt-baseline.json`](./size-debt-baseline.json) (línea base autónoma; ausente, inválida o superada → FAIL); el checker Node valida su integridad. Fixtures: `node --test tools/quality/check-handler-size.test.mjs` desde la raíz, incluidas en `npm run architecture:check`. Requieren PowerShell (`pwsh` en Linux; Windows PowerShell 5.1 como alternativa en Windows), sin Git ni servicios externos.

PR-7: `tsxMaxLines500` contiene objetos `{file, maxLines, adr}` ([ADR-047](../../docs/decisions/ADR-047-historical-tsx-size-debt.md)). `check-architecture-guardrails.ps1` impide superar cada techo (líneas no vacías) y exige retirar entradas al alcanzar 500 y la misma autorización en `size-debt-baseline.json`; el checker Node valida su integridad. Fixtures en `check-architecture-guardrails.test.mjs` (incluido en `npm run architecture:check`; se ejecuta en `pwsh` y, en Windows, también en Windows PowerShell 5.1).

## Estructura

```
tools/architecture/
├── run-all.mjs              # runner + export runAllChecks()
├── report-json.mjs
├── calculate-score.mjs
├── github-annotations.mjs
├── check-*.mjs              # 5 FE + 4 BE
├── formatters/
│   ├── github-formatter.mjs
│   └── console-formatter.mjs
├── config/
│   ├── architecture-rules.json
│   ├── css-prefixes.json
│   └── scoring-rules.json
└── shared/
    ├── fs-utils.mjs
    ├── report-utils.mjs
    ├── rule-utils.mjs
    └── backend-utils.mjs
```

## CI

`.github/workflows/architecture.yml` ejecuta `npm run architecture:check` (Node 22) tras guardrails PowerShell. Annotations automáticas en PRs vía `GITHUB_ACTIONS`.

## Precedencia

1. Scripts ejecutables + CI  
2. [`docs/architecture/*`](../../docs/architecture/README.md)  
3. Adaptadores (`.mdc`, `CLAUDE.md`)  
4. ADRs (rationale, no override de CI sin cambio de config)
