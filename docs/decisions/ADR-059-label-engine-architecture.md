# ADR-059 — ZH Label Engine como capacidad transversal

Estado: ACCEPTED — decisión aprobada por el propietario el 2026-12-15. L1 cuenta con autorización expresa posterior (2026-12-16) e implementación revisada y aprobada técnicamente; ver [contrato Labels](../architecture/label-engine.md#implementación-local-l1). Fecha: 2026-12-15. La aprobación de documentación no autoriza código ni producción.

## Contexto

Ítems, Compras e Inventario necesitan etiquetas físicas con datos comerciales coherentes. Implementar cada consumidor por separado duplicaría configuración, validación, precios y representación de códigos. El ERP V1 permanece congelado; esta iniciativa es una ampliación planificada, no un gate de producción.

## Decisión y justificación

Adoptar una vertical modular Labels dentro del ERP según el patrón Accounting: configuración y plantillas propias, orquestación única, proveedores de datos autorizados, composición declarativa y renderizadores sustituibles. Un componente frontend compartido consume el mismo caso de uso desde las pantallas. La independencia es lógica, no una separación de despliegue. PDF será la primera salida para limitar dependencias operativas y permitir validar dimensiones físicas antes de introducir protocolos nativos.

Separar plantilla, papel y perfil de salida porque evolucionan por motivos distintos. Versionar plantillas publicadas para evitar cambios accidentales; no persistir snapshots comerciales ni historial de impresión en V1 sin necesidad demostrada. Los datos y reglas comerciales siguen siendo responsabilidad de sus dominios; Labels representa datos y no altera hechos de negocio. La generación queda fuera de sus transacciones. ERP Standalone no depende de Platform.

## Alternativas descartadas

- Motores/formularios por pantalla: duplicación y divergencia.
- Microservicio, base independiente o ERP.Shared: complejidad y ruptura injustificadas de las fronteras actuales.
- Extender RIDE como motor universal: mezcla responsabilidades fiscales y etiquetas.
- Diseñador ejecutable o protocolos nativos desde V1: superficie de seguridad y costo sin necesidad inicial demostrada.

## Consecuencias y fuentes

Las integraciones deben ser aditivas y respetar Core congelado, permisos, precisión y contratos existentes. No se aprueban nuevas dependencias ni se autorizan fases por este ADR. Contrato técnico: [Labels](../architecture/label-engine.md). Alcance, FUTURE y aceptación: [especificación](../specifications/label-engine-v1-design.md). Estado de planificación: [Roadmap](../roadmap.md). Referencias de precedencia: [arquitectura](../architecture/README.md), [ADR-001](ADR-001-modular-monolith.md), [ADR-002](ADR-002-no-erp-shared.md), [ADR-004](ADR-004-clean-architecture-enforcement.md), [ADR-013](ADR-013-cqrs-mediatr.md), [ADR-039](ADR-039-communications-architecture.md). No sustituye SSOT ni gates.
