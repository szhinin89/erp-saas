# ADR-008: Modelo SaaS comercial (planes y features)

## Estado
Superseded — eliminado del ERP Core en FASE 1 (ver [`docs/STATUS.md`](../../STATUS.md) y [`erp-core-freeze.md`](../../../erp-core-freeze.md)). `SaasFeatureDefinition`/`saas_plan_features`/`SuperAdmin` no existen en el código actual. Posible reintroducción en una futura Platform externa — ver [`docs/platform/`](../../platform/).

## Contexto
Producto vendido por planes con módulos/formularios habilitables por tenant.

## Decisión
- `SaasFeatureDefinition` + `saas_plan_features` en BD
- SuperAdmin configura planes; menú filtrado por entitlements
- Nuevo módulo/pantalla debe asignarse a planes explícitamente

## Consecuencias
- ✅ Catálogo comercial en datos, no hardcode
- ⚠️ Checklist obligatorio al crear módulos (ver reglas agente)

## Referencias
- [`docs/archive/platform/saas-commercial.md`](./saas-commercial.md)
