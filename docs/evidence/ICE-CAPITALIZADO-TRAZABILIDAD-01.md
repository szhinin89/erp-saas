# ICE-CAPITALIZADO-TRAZABILIDAD-01 — CLOSED técnico

Cierre documental autorizado por el propietario el 2026-12-08, con la siguiente evidencia comunicada:

- Implementación: `7e8ac00b86987e31f29b0ae1bc025af1e9f5b9ce`.
- Corrección UTF-8: `c2459cfa0612a0f0a0ad423ec5ea16cc56b2a33d`.
- Gate local: 299/299 PASS; revalidación PostgreSQL: 1/1 PASS.
- Staged guardrails PASS y revisión independiente conforme.
- CI #1277 falló exclusivamente por DOC-anchor; corregido.
- CI #1278 SUCCESS: 20 jobs aprobados, cero fallidos, publish omitido.
- `erp_zh_dev` actualizada mediante SQL autorizado: `amount_kind integer` nullable sin default,
  110 líneas históricas conservadas, cero reclasificadas e historial de migraciones intacto.
- Baseline inicial consolidada validada. SQL temporal exclusivo del propietario, excluido del commit.

Los gates técnicos pendientes anteriores quedan satisfechos por esta evidencia del propietario.
**Validación visual manual no acreditada**. El CLOSED es técnico; no acredita publish ni validación visual.
Este cierre solo actualiza documentación; no ejecuta pruebas, guardrails, staging, commit ni push.

Limitación reproducida por inspección: `JournalFactory` resolvía `PostingRuleLine.AmountKind`,
pero llamaba `AddLine` sin guardarlo; la entidad, tabla y proyecciones carecían del campo.
No se ejecutó un RED automatizado contra la versión anterior.
La clasificación es metadata aditiva; no se cambian cálculos ni reglas.
La verificación de ICE capitalizado y la limitación histórica están en la
[SSOT Accounting](../architecture/accounting.md#componente-monetario-por-línea-ice-capitalizado-trazabilidad-01).

Ejecución del agente: dominio 35/35, Application (`JournalFactoryTests` y
`PurchaseReturnPostingAmountKindRemediationTests`) 31/31 y detalle frontend 19/19 PASS.
Dos focales PostgreSQL fallaron al construir Testcontainers por Docker no accesible/configurado;
se repitió únicamente uno con logger normal para obtener la causa. No hubo conexión a la BD del propietario.
Después se añadió el caso de aislamiento y se amplió la comparación estructural del test SQL;
su validación técnica posterior queda acreditada por el gate del propietario indicado arriba.
En aquella ejecución del agente no se ejecutaron build independiente,
lint, suites completas ni guardrails generales.

## Comandos del gate entregado al propietario (referencia histórica)

Desde `C:\ProyectCursor\erp-saas`, con Docker disponible (PostgreSQL 16 desechable por Testcontainers):

```powershell
dotnet test backend/src/ERP.Domain.Tests/ERP.Domain.Tests.csproj --no-restore --filter 'FullyQualifiedName~JournalEntryTests|FullyQualifiedName~JournalEntryLineTests' --logger 'console;verbosity=normal'
dotnet test backend/src/ERP.Application.Tests/ERP.Application.Tests.csproj --no-restore --filter 'FullyQualifiedName~JournalFactoryTests|FullyQualifiedName~PurchaseReturnPostingAmountKindRemediationTests' --logger 'console;verbosity=normal'
dotnet test backend/src/ERP.Infrastructure.Tests/ERP.Infrastructure.Tests.csproj --no-restore --filter 'FullyQualifiedName~JournalEntryLinePersistenceTests.AmountKind_|FullyQualifiedName~JournalEntryLinePersistenceTests.Owner_sql_|FullyQualifiedName~PurchaseInvoiceConfirmedPostingIntegrationTests.Confirmar_PurchaseInvoice_|FullyQualifiedName~PurchaseInvoiceConfirmedPostingIntegrationTests.Smoke_IVA_ICE_IRBPNR_|FullyQualifiedName~PurchaseInvoiceConfirmedPostingIntegrationTests.Republicar_el_mismo_evento_|FullyQualifiedName~PurchaseRetentionConfirmIntegrationTests.Compra_con_ICE_|FullyQualifiedName~PurchaseRetentionConfirmIntegrationTests.Anular_compra_con_ICE_|FullyQualifiedName~PurchaseRetentionConfirmIntegrationTests.Anular_compra_anterior_|FullyQualifiedName~ReverseJournalEntryIntegrationTests|FullyQualifiedName~RawSqlDatabaseObjectsBaselineIntegrationTests' --logger 'console;verbosity=normal'
dotnet test backend/src/ERP.Architecture.Tests/ERP.Architecture.Tests.csproj --no-restore --filter 'FullyQualifiedName~RawSqlDatabaseObjectsSurviveMigrationSquashTests' --logger 'console;verbosity=normal'
Push-Location frontend
npm.cmd run test:unit -- src/modules/accounting/pages/JournalEntryDetailPage.test.tsx src/modules/accounting/pages/AccountingReportsPage.test.tsx
npm.cmd run architecture:check
Pop-Location
powershell -ExecutionPolicy Bypass -File tools/architecture/check-architecture-guardrails.ps1 -SkipFrontendChunk
git diff --check
```

El test `Owner_sql_matches_fresh_baseline_column_and_preserves_history_and_data` aplica la baseline
nueva, guarda líneas sin clasificación, captura firma de columnas/constraints/índices/rutinas/triggers/
extensiones, simula la ausencia del campo **solo en su contenedor**, aplica el SQL equivalente incorporado en la propia prueba y compara
estructura, hash de las filas originales e historial de migraciones. Ignora el orden físico de columnas:
`ADD COLUMN` coloca la nueva al final. No compara con la BD real del propietario ni acredita su contenido.

La validación visual manual no está acreditada. Los criterios visuales entregados eran confirmar en detalle, Diario y Mayor el componente traducido, ausencia de
componentes inventados en manuales/históricos, leyendas propias conservadas y navegación existente
al origen. Contrastar compra con ICE, sin ICE e IRBPNR, venta y reverso con su original; verificar
el tratamiento de costo congelado y Kardex en la compra antes de denominarlo capitalizado.

## SQL definitivo y verificación

SQL transaccional temporal, exclusivo del propietario, disponible localmente en
`scripts/sql/ICE-CAPITALIZADO-TRAZABILIDAD-01.sql`. Se conserva físicamente y queda excluido
del futuro commit mediante `.gitignore`; no es un recurso versionado ni una dependencia de la prueba.
La prueba incorpora el SQL equivalente y conserva todas sus verificaciones.
Ejecutado por el propietario sobre `erp_zh_dev`, con el resultado registrado en el cierre.
El agente no ejecutó el SQL sobre esa BD. El script comprueba la baseline y no modifica su historial.
No requiere SQL para instalaciones nuevas.

Comandos entregados para uso exclusivo del propietario (referencia histórica, no una instrucción de repetir la actualización):

```powershell
psql -X -v ON_ERROR_STOP=1 -c 'SELECT current_database(), current_user, inet_server_addr(), inet_server_port();'
psql -X -v ON_ERROR_STOP=1 -f scripts/sql/ICE-CAPITALIZADO-TRAZABILIDAD-01.sql
```

El SQL incluye consultas de tipo `integer`, nullabilidad `YES`, default ausente, conteos de líneas
clasificadas e historial. En la primera aplicación sin nuevas contabilizaciones se espera
`classified_lines = 0`; el total y el historial deben coincidir con la consulta previa del propietario:

```sql
SELECT count(*) AS total_lines, count(amount_kind) AS classified_lines
FROM public.journal_entry_lines; -- después del cambio
-- Antes del cambio, consultar únicamente count(*) (amount_kind todavía no existe).
SELECT "MigrationId", "ProductVersion" FROM public."__EFMigrationsHistory" ORDER BY "MigrationId";
SELECT column_name, data_type, is_nullable, column_default
FROM information_schema.columns
WHERE table_schema='public' AND table_name='journal_entry_lines' AND column_name='amount_kind';
```

El SQL es repetible si la columna ya cumple el contrato; no borra clasificaciones nuevas existentes.
Ante error de baseline, contrato o timeout hace rollback (psql termina por ON_ERROR_STOP).
La excepción puntual no crea una migración incremental ni un mecanismo general de actualización.
Los staged guardrails fueron comunicados PASS por el propietario; comando de referencia:
`powershell -ExecutionPolicy Bypass -File tools/architecture/check-staged-guardrails.ps1`.

## Archivos afectados

- Dominio: `JournalEntryLine`, `JournalEntry`, `IJournalEntryRepository` (proyección Mayor).
- Application: `JournalFactory`, `AccountingDtos`, consultas de detalle y reportes.
- Infrastructure: configuración de línea, repositorio, baseline oficial, Designer y snapshot.
- Frontend Accounting: contratos, detalle, Diario y Mayor; etiquetas i18n existentes reutilizadas.
- Pruebas: `JournalEntryTests`, `JournalFactoryTests`, `JournalEntryLinePersistenceTests`,
  `PurchaseInvoiceConfirmedPostingIntegrationTests`, `JournalEntryDetailPage.test.tsx`.
- Documentación: STATUS, WORK_QUEUE, SSOT Accounting/Compras, DATABASE y esta entrega.
- Artefacto local temporal, fuera del futuro commit: `scripts/sql/ICE-CAPITALIZADO-TRAZABILIDAD-01.sql`.

CLOSED técnico autorizado por el propietario. Retirada la entrada de WORK_QUEUE, sin abrir otra tarea.

Ajuste puntual autorizado: SQL incorporado en la prueba, sin dependencia del archivo local.
Código funcional, baseline, Designer y ModelSnapshot intactos en este ajuste.
En aquel ajuste no se ejecutaron pruebas, build ni guardrails. El gate posterior del propietario
queda acreditado en el cierre técnico registrado arriba.
