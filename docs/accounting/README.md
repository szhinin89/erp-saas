# Contabilidad — índice especializado

Índice descriptivo de contratos, decisiones y evidencias contables. No es normativo ni
reproduce reglas contables. Se aplica la [jerarquía documental](../../CLAUDE.md#jerarquía-documental)
y el [índice canónico](../architecture/README.md).

## Contratos vigentes

| Fuente | Alcance |
|---|---|
| [Accounting](../architecture/accounting.md) | SSOT contable: única especificación funcional de Accounting |
| [Precisión y contrato temporal](../architecture/data-standards.md) | Fuente transversal de valores numéricos y fechas/horas |
| [Inventario](../architecture/inventory.md) | Contrato funcional de Inventario |
| [Compras](../architecture/purchases.md) | Contrato funcional de Compras |
| [Gastos](../architecture/expenses.md) | Contrato funcional de Gastos |
| [Cuentas por Cobrar](../architecture/receivables.md) | Contrato funcional de CxC |
| [Anticipos de clientes](../architecture/customer-advances.md) | Contrato funcional de Anticipos |

## Decisiones y evidencia

| Fuente | Clasificación y alcance |
|---|---|
| [ADR-026](../decisions/ADR-026-accounting-core.md) | Justificación de la arquitectura del core contable; no sustituye la SSOT |
| [ADR-045](../decisions/ADR-045-accounting-operational-continuity.md) | Decisión de consolidación del contrato contable en la SSOT |
| [ICE-CAPITALIZADO-TRAZABILIDAD-01](../evidence/ICE-CAPITALIZADO-TRAZABILIDAD-01.md) | Evidencia de cierre técnico, con sus límites; no es contrato contable ni acredita validación visual |

Estado de entregas, aceptaciones y producción: [STATUS](../../STATUS.md).

## Adaptador de compatibilidad

[SALES_COLLECTION_ACCOUNT_ROUTING.md](./SALES_COLLECTION_ACCOUNT_ROUTING.md) conserva
la entrada de consulta para el ruteo de cobros de venta. Es un adaptador no normativo
hacia la SSOT contable; no define una política contable alternativa.
