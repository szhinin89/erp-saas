# SRI — índice especializado

Índice descriptivo de arquitectura fiscal, cumplimiento, evidencias y decisiones. No crea
normativa tributaria ni sustituye las fuentes enlazadas. Se aplica la
[jerarquía documental](../../CLAUDE.md#jerarquía-documental) y el
[índice canónico](../architecture/README.md).

## Fuentes por responsabilidad

| Fuente | Clasificación y alcance |
|---|---|
| [SRI-ELECTRONIC-COMPLIANCE-ARCHITECTURE.md](./SRI-ELECTRONIC-COMPLIANCE-ARCHITECTURE.md) | Arquitectura fiscal implementada de ElectronicDocuments; describe el funcionamiento técnico vigente |
| [SRI-2.34-COMPLIANCE-CLOSURE.md](./SRI-2.34-COMPLIANCE-CLOSURE.md) | Requisitos, evidencias acreditadas y limitaciones fiscales; no declara conformidad tributaria definitiva |
| [SRI-ATS-INCOME-RETENTION-MATRIX-2026-08-06.md](./SRI-ATS-INCOME-RETENTION-MATRIX-2026-08-06.md) | Auditoría fechada y registro de decisiones no normativo, referido al bloque ATS del 06/08/2026; conserva su trazabilidad, sin sustituir el contrato vigente |

## Decisiones y contratos relacionados

| Fuente | Responsabilidad |
|---|---|
| [ADR-023](../decisions/ADR-023-electronic-documents-v1-closure.md) | Decisión de cierre del núcleo ElectronicDocuments y mantenimiento |
| [ADR-037](../decisions/ADR-037-sri-global-catalog-governance.md) | Justificación de la gobernanza de catálogos globales SRI; contrato vigente en [GLOBAL](../architecture/architecture.md#global-immutable-schema-global) |
| [ADR-038](../decisions/ADR-038-sri-electronic-compliance-architecture.md) | Decisiones de arquitectura de cumplimiento electrónico; no sustituye los cierres previos |
| [ElectronicDocuments FROZEN](../architecture/frozen-infrastructure.md#electronicdocuments-v10-facturación-electrónica-sri) | Restricciones vigentes de la infraestructura protegida |
| [Backend — límites y finalización](../architecture/backend.md#límites-y-finalización) | Contrato operativo de comprobantes electrónicos |
| [STATUS](../../STATUS.md) | Estado vigente de entregas, aceptaciones, limitaciones y producción |

## Lectura del estado

| Dimensión | Fuente y significado |
|---|---|
| Implementación técnica | La arquitectura implementada describe capacidades y límites del sistema; los resultados técnicos acreditan su alcance documentado |
| Aceptación funcional | Las aceptaciones registradas en STATUS y en las evidencias conservan su alcance aprobado; no equivalen a conformidad tributaria definitiva |
| Cumplimiento tributario | El documento SRI 2.34 reúne requisitos, evidencia fiscal y limitaciones; las autorizaciones del SRI en Pruebas no acreditan por sí solas conformidad tributaria definitiva |
| Autorización de producción | **Producción NO-GO**, conforme a [STATUS](../../STATUS.md#requisitos-previos-a-producción); el cierre funcional y el CI no constituyen permiso de despliegue |

Este índice conserva las verificaciones y aceptaciones acreditadas y remite a sus fuentes;
no las reabre ni añade requisitos de producción.
