# Documentación del ERP ZH

Entrada general de la documentación profesional. Este índice organiza fuentes por responsabilidad;
no agrega normativa, estados ni autorizaciones. Cada documento conserva su autoridad y alcance
bajo la [jerarquía global](../CLAUDE.md#jerarquía-documental).

| Responsabilidad | Fuentes |
|---|---|
| Comportamiento funcional | [SSOT funcionales](functional/README.md) (dieciséis fuentes únicas; ver [abajo](#ssot-funcionales)) |
| Arquitectura y contratos técnicos | [Arquitectura](architecture/README.md) · [Mapa del sistema](architecture/system-overview.md) |
| Frontend y Design System | [Frontend](frontend/README.md) · [Design System](design-system/README.md) · [Navegación](navigation/README.md) |
| Seguridad y persistencia | [Seguridad](security/README.md) · [Persistencia](database/README.md) |
| Integraciones y cumplimiento SRI | [Integraciones](integration/README.md) · [SRI](sri/README.md) |
| Platform | [Integración ERP–Platform](platform/README.md) |
| Decisiones y especificaciones | [ADRs](decisions/README.md) · [Especificaciones y diseños](specifications/README.md) |
| Desarrollo y pruebas | [Desarrollo](development/README.md) · [Pruebas](testing/README.md) |
| Instalación y administración | [Instalación](deployment/installation-guide.md) · [Despliegue](deployment/README.md) · [Administración y operación](operations/README.md) · [Observabilidad](observability/README.md) |
| Manual de usuario | [Manual](user-guide/user-manual.md) · [Índice por capítulos](user-guide/README.md) |
| Evidencias e históricos | [Evidencias](evidence/README.md) · [Históricos](archive/README.md) |
| Gobernanza | [Reglas globales](../CLAUDE.md#jerarquía-documental) · [Enforcement](architecture/enforcement.md) · [Gates](../architecture-gates.md) |
| Seguimiento del producto | [Capacidades implementadas](../FEATURES.md) · [Estado, aceptación y producción](../STATUS.md) · [Actuaciones abiertas](agent/work-queue.md) · [Ampliaciones futuras](roadmap.md) |

## SSOT funcionales

Fuentes únicas del comportamiento implementado; su índice y alcance están en
[functional/README.md](functional/README.md).

| Área | SSOT |
|---|---|
| Comercial | [Ventas](functional/sales.md) · [Pedidos de venta](functional/sales-orders.md) · [Clientes y proveedores](functional/business-partners.md) · [Anticipos de clientes](functional/customer-advances.md) |
| Abastecimiento e inventario | [Compras](functional/purchases.md) · [Gastos](functional/expenses.md) · [Ítems](functional/items.md) · [Inventario](functional/inventory.md) |
| Finanzas y contabilidad | [Cuentas por cobrar](functional/receivables.md) · [Cuentas por pagar](functional/payables.md) · [Caja y bancos](functional/cash-banks.md) · [Retenciones](functional/retentions.md) · [Contabilidad](functional/accounting.md) |
| Organización y arranque | [Configuración empresarial](functional/company-configuration.md) · [Empleados](functional/employees.md) · [Carga inicial](functional/initial-load.md) |

## Excepciones técnicas y trazabilidad

Se conservan las entradas convencionales `README.md`, `AGENTS.md` y `CLAUDE.md` y los documentos
de gobierno de la raíz enlazados por la [jerarquía global](../CLAUDE.md#jerarquía-documental). Los
identificadores de ADR y evidencias, los históricos archivados, las versiones regulatorias (por ejemplo,
`2.34` en [sri-2.34-compliance-closure.md](sri/sri-2.34-compliance-closure.md)) y los archivos oficiales
externos mantienen sus identificadores para preservar citas y trazabilidad. Los criterios generales se
consultan en [nomenclatura documental](architecture/naming.md#nomenclatura-documental).

- [architecture-rules.md](architecture-rules.md): adaptador de entrada existente.
- [roadmap.md](roadmap.md) y [agent/work-queue.md](agent/work-queue.md): planificación y actuaciones abiertas; no autorizan implementación.
- [progress-dashboard/](progress-dashboard/README.md): contrato y consumidores automatizados; las salidas se mantienen por sus generadores y renderer existentes.
- [future-platform/api-usage-graph.json](future-platform/api-usage-graph.json) y [ci/platform-guard-report.md](ci/platform-guard-report.md): artefactos generados cuyas rutas consumen sus herramientas de `tools/` y los workflows.

Las rutas retiradas que conserva el clasificador CI cubren el lado eliminado de diffs de
renombrado o borrado; no representan documentos vigentes ni adaptadores de compatibilidad.
Las referencias históricas deliberadas y los hashes de evidencia conservan el alcance de su registro.

Los cambios `METRICS.md` → `metrics.md`, `ARCHITECTURE-RULES.md` → `architecture-rules.md`,
`ROADMAP.md` → `roadmap.md` y `SRI-2.34-COMPLIANCE-CLOSURE.md` → `sri-2.34-compliance-closure.md`
conservan la materia y solo normalizan mayúsculas.
En sistemas sin distinción de mayúsculas se revisa la escritura exacta con
`git -c core.ignorecase=false status --short`; no se modifica la configuración del repositorio.
