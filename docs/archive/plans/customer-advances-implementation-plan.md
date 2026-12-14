# Anticipos de clientes — Referencias de aceptación

CUSTOMER-ADVANCES-V1 CLOSED por el propietario el 2026-11-27; CA-F1–CA-F6 CLOSED.
Esta ruta se conserva por referencias de ADR-052 y capturas del Dashboard; no contiene un plan ejecutable.

| Materia | Fuente única |
|---|---|
| Comportamiento implementado, pantallas y permisos | [Anticipos](../../functional/customer-advances.md) |
| Decisiones TA-01–TA-13 y restricciones aprobadas | [ADR-052](../../decisions/ADR-052-customer-advances-v1-architecture.md) |
| Aceptaciones, commits, CI, pruebas y límites | [STATUS § Finanzas](../../../STATUS.md#finanzas); detalle de CA-F1–CA-F6 en `git show e9077708a:STATUS.md` |
| Nuevas actuaciones autorizadas | [WORK_QUEUE](../../agent/work-queue.md) y [flujo por fase](../../architecture/enforcement.md#flujo-obligatorio-del-agente-por-fase) |

Las autorizaciones concluidas no se reutilizan para modificar Caja, CxC, Contabilidad, identidad ni
infraestructuras FROZEN. TA-11 mantiene baseline única; cualquier operación sobre bases existentes
requiere su autorización expresa. El cierre no acredita producción.

<a id="anticipos-de-clientes-v1--plan-de-implementación-ca-f1-a-ca-f6-cerradas-funcionalidad-closed"></a>
<a id="reglas-transversales"></a>
<a id="secuencia"></a>
<a id="componentes-protegidos-extensiones-estrictamente-necesarias-ninguna-autorizada"></a>
<a id="ca-f0--documentación"></a>
<a id="ca-f1--dominio-persistencia-y-auditoría"></a>
<a id="ca-f2--hechos-contables-y-completitud"></a>
<a id="ca-f3--registro-consultas-caja-y-permisos"></a>
<a id="ca-f4--aplicación-a-cxc-y-reversa"></a>
<a id="ca-f5--devolución-reversa-de-devolución-reversa-del-ingreso-y-anulación"></a>
<a id="ca-f6--frontend-menú-y-cierre"></a>
<a id="condiciones-de-cierre"></a>
