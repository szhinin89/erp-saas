# Integración ERP–Platform — índice especializado

Índice descriptivo de decisiones aprobadas y contratos de integración ERP–Platform.
No define normativa independiente; se aplica la [jerarquía documental](../../CLAUDE.md#jerarquía-documental)
y el [índice canónico](../architecture/README.md).

## ERP FIRST e independencia Standalone

El ERP es el producto operativo principal y conserva su independencia de Platform.
La modalidad Standalone no requiere conexión a Platform. El principio aprobado y la
frontera entre productos se consultan en el [contrato F0](./erp-platform-integration-architecture-01.md).
Los pendientes de Platform no se convierten en requisitos de producción del ERP independiente.

Existen capacidades de integración implementadas en el ERP. Su implementación no acredita
la construcción de Platform como producto externo ni sustituye su aceptación funcional.
El estado vigente se consulta exclusivamente en [STATUS](../../STATUS.md).

## Decisiones aprobadas

| Fuente | Responsabilidad |
|---|---|
| [Decisiones funcionales D01–D20](./platform-v1-approved-decisions.md) | Alcance funcional aprobado de ZH Platform V1 |
| [Contrato arquitectónico F0](./erp-platform-integration-architecture-01.md) | F0-D01–F0-D09, ERP FIRST y decisiones complementarias de integración, incluidas las de F5 |

Estos registros conservan las decisiones y su contexto; para el comportamiento implementado
y el estado actual se consultan los contratos y las fuentes de seguimiento siguientes.
La aprobación de una decisión no autoriza por sí sola su implementación.

## Contratos implementados

| Fuente | Responsabilidad |
|---|---|
| [Contratos API](../integration/contracts.md) | Registro vigente de contratos de integración ERP–Platform |
| [Seguridad](../security/security.md) | Modalidades de operación, identidad técnica, controles comerciales, aprovisionamiento e integración financiera implementados |
| [Arquitectura](../architecture/architecture.md) | Frontera ERP–Platform y arquitectura vigente del ERP |

## Decisiones arquitectónicas y fundamento

| Fuente | Materia |
|---|---|
| [ADR-ERP-001](../decisions/ADR-ERP-001-core-independence.md) | Independencia del ERP Core |
| [ADR-ERP-002](../decisions/ADR-ERP-002-platform-separation.md) | Separación ERP–Platform |
| [ADR-055](../decisions/ADR-055-commercial-entitlements-local-enforcement.md) | Derechos comerciales y cumplimiento local |
| [ADR-056](../decisions/ADR-056-commercial-quantitative-limits.md) | Límites comerciales cuantitativos |
| [ADR-057](../decisions/ADR-057-automated-tenant-provisioning.md) | Aprovisionamiento automatizado de tenants |
| [ADR-058](../decisions/ADR-058-financial-integration-security-boundary.md) | Frontera de seguridad de integración financiera |

Los ADR justifican decisiones; no sustituyen los contratos vigentes.

## Estado y actuaciones

- [STATUS](../../STATUS.md): fuente única del estado de implementación, evidencias, aceptación y cierres.
- [WORK_QUEUE](../agent/WORK_QUEUE.md): actuaciones abiertas y referencias a su alcance; figurar en la cola no autoriza implementarlas. Las autorizaciones expresas se consultan en los registros referenciados.

## Documentación histórica y artefactos

Los cinco diseños anteriores se conservan en el [índice histórico de Platform](../archive/platform/README.md).
Son documentos históricos, no normativos ni ejecutables, superados por las decisiones
aprobadas en diciembre de 2026; no son guías de implementación ni requisitos de producción.

[API_USAGE_GRAPH.json](../future-platform/API_USAGE_GRAPH.json) es un artefacto generado conservado en su ruta;
no sustituye los contratos ni acredita implementación o aceptación.
Los guards del repositorio se consultan en [CI_GUARD_RULES](../ci/CI_GUARD_RULES.md).
