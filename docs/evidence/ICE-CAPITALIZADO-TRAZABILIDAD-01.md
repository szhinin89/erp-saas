# ICE-CAPITALIZADO-TRAZABILIDAD-01 ? entrega para gate

Autorizaci?n expresa 2026-12-08; implementado, pendiente PASS/FAIL del propietario. Sin CLOSED.

Limitaci?n reproducida por inspecci?n: `JournalFactory` resolv?a `PostingRuleLine.AmountKind`,
pero llamaba `AddLine` sin guardarlo; la entidad, tabla y proyecciones carec?an del campo.
No se ejecut? un RED automatizado contra la versi?n anterior.
La clasificaci?n es metadata aditiva; no se cambian c?lculos ni reglas.
La verificaci?n de ICE capitalizado y la limitaci?n hist?rica est?n en la
[SSOT Accounting](../architecture/accounting.md#componente-monetario-por-l?nea-ice-capitalizado-trazabilidad-01).

Ejecuci?n del agente: dominio 35/35, Application (`JournalFactoryTests` y
`PurchaseReturnPostingAmountKindRemediationTests`) 31/31 y detalle frontend 19/19 PASS.
Dos focales PostgreSQL fallaron al construir Testcontainers por Docker no accesible/configurado;
se repiti? ?nicamente uno con logger normal para obtener la causa. No hubo conexi?n a la BD del propietario.
Despu?s se a?adi? el caso de aislamiento y se ampli? la comparaci?n estructural del test SQL;
su ejecuci?n queda pendiente junto al resto de PostgreSQL. No se ejecutaron build independiente,
lint, suites completas ni guardrails generales.

## Gate manual del propietario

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
nueva, guarda l?neas sin clasificaci?n, captura firma de columnas/constraints/?ndices/rutinas/triggers/
extensiones, simula la ausencia del campo **solo en su contenedor**, aplica el SQL equivalente incorporado en la propia prueba y compara
estructura, hash de las filas originales e historial de migraciones. Ignora el orden f?sico de columnas:
`ADD COLUMN` coloca la nueva al final. No compara con la BD real del propietario ni acredita su contenido.

El gate visual debe confirmar en detalle, Diario y Mayor el componente traducido, ausencia de
componentes inventados en manuales/hist?ricos, leyendas propias conservadas y navegaci?n existente
al origen. Contrastar compra con ICE, sin ICE e IRBPNR, venta y reverso con su original; verificar
el tratamiento de costo congelado y Kardex en la compra antes de denominarlo capitalizado.

## SQL definitivo y verificaci?n

SQL transaccional temporal, exclusivo del propietario, disponible localmente en
`scripts/sql/ICE-CAPITALIZADO-TRAZABILIDAD-01.sql`. Se conserva fisicamente y queda excluido
del futuro commit mediante `.gitignore`; no es un recurso versionado ni una dependencia de la prueba.
La prueba incorpora el SQL equivalente y conserva todas sus verificaciones.
No ejecutado sobre la BD del propietario. El propietario debe revisar el destino de su conexi?n
habitual antes de ejecutarlo; el script comprueba la baseline y no modifica su historial.
No requiere SQL para instalaciones nuevas.

Con la conexi?n habitual ya seleccionada por el propietario mediante las variables est?ndar de libpq:

```powershell
psql -X -v ON_ERROR_STOP=1 -c 'SELECT current_database(), current_user, inet_server_addr(), inet_server_port();'
psql -X -v ON_ERROR_STOP=1 -f scripts/sql/ICE-CAPITALIZADO-TRAZABILIDAD-01.sql
```

El SQL incluye consultas de tipo `integer`, nullabilidad `YES`, default ausente, conteos de l?neas
clasificadas e historial. En la primera aplicaci?n sin nuevas contabilizaciones se espera
`classified_lines = 0`; el total y el historial deben coincidir con la consulta previa del propietario:

```sql
SELECT count(*) AS total_lines, count(amount_kind) AS classified_lines
FROM public.journal_entry_lines; -- despu?s del cambio
-- Antes del cambio, consultar ?nicamente count(*) (amount_kind todav?a no existe).
SELECT "MigrationId", "ProductVersion" FROM public."__EFMigrationsHistory" ORDER BY "MigrationId";
SELECT column_name, data_type, is_nullable, column_default
FROM information_schema.columns
WHERE table_schema='public' AND table_name='journal_entry_lines' AND column_name='amount_kind';
```

El SQL es repetible si la columna ya cumple el contrato; no borra clasificaciones nuevas existentes.
Ante error de baseline, contrato o timeout hace rollback (psql termina por ON_ERROR_STOP).
La excepci?n puntual no crea una migraci?n incremental ni un mecanismo general de actualizaci?n.
Los guardrails sobre staging quedan exclusivamente para el propietario cuando decida hacer staging:
`powershell -ExecutionPolicy Bypass -File tools/architecture/check-staged-guardrails.ps1`.

## Archivos afectados

- Dominio: `JournalEntryLine`, `JournalEntry`, `IJournalEntryRepository` (proyecci?n Mayor).
- Application: `JournalFactory`, `AccountingDtos`, consultas de detalle y reportes.
- Infrastructure: configuraci?n de l?nea, repositorio, baseline oficial, Designer y snapshot.
- Frontend Accounting: contratos, detalle, Diario y Mayor; etiquetas i18n existentes reutilizadas.
- Pruebas: `JournalEntryTests`, `JournalFactoryTests`, `JournalEntryLinePersistenceTests`,
  `PurchaseInvoiceConfirmedPostingIntegrationTests`, `JournalEntryDetailPage.test.tsx`.
- Documentaci?n: STATUS, WORK_QUEUE, SSOT Accounting/Compras, DATABASE y esta entrega.
- Artefacto local temporal, fuera del futuro commit: `scripts/sql/ICE-CAPITALIZADO-TRAZABILIDAD-01.sql`.

Esperar PASS/FAIL del propietario; sin staging, commit, push, merge ni apertura de otra tarea.

Ajuste puntual autorizado: SQL incorporado en la prueba, sin dependencia del archivo local.
Codigo funcional, baseline, Designer y ModelSnapshot intactos en este ajuste.
No se ejecutaron pruebas, build ni guardrails. Gate pendiente del propietario.
