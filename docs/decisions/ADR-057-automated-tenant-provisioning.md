# ADR-057 — Aprovisionamiento automatizado de clientes ManagedSaaS (ZH-PLATFORM-F4-B)

**Fecha:** 2026-12-12
**Estado:** Aceptado (orden ZH-PLATFORM-F4-B del propietario, 2026-12-12). Implementación sin commit; pendiente de
auditoría y CI.
**Relacionados:** [ADR-055](ADR-055-commercial-entitlements-local-enforcement.md) (F3),
[ADR-056](ADR-056-commercial-quantitative-limits.md) (F4-A), [contrato F0](../future-platform/ZH-ERP-PLATFORM-INTEGRATION-ARCHITECTURE-01.md)
(F0-D03, F0-D07), [D13](../future-platform/ZH-PLATFORM-V1-APPROVED-DECISIONS.md).

## Contexto

F0-D07 y D13 exigen que Platform pueda preparar un cliente SaaS (tenant, primera empresa con administrador,
autorizaciones, activación y acceso seguro) sin intervención manual en la base de datos, de forma idempotente,
recuperable y auditable, reutilizando los servicios existentes y sin habilitar un alta incompleta. El alta de
empresa por integración de F2 (D2) exige un creador ya miembro del tenant, por lo que no resuelve la primera
empresa de un tenant nuevo.

## Decisión

1. **Orquestador persistente por etapas** (`tenant_provisionings`, una fila por cliente técnico y clave
   idempotente): 1 solicitud registrada, 2 tenant creado, 3 proyección publicada, 4 administrador preparado
   (empresa, bootstrap y administrador), 5 invitación emitida, 6 credenciales establecidas, 7 activado. Cada
   etapa es una transacción propia bajo `SELECT … FOR UPDATE` de la fila; no hay transacción global. La etapa
   confirmada es la evidencia desde la que se reanuda. Las etapas no sustituyen los estados administrativos,
   operativos ni comerciales existentes.
2. **Bloqueo de acceso operativo = estado administrativo existente:** el tenant nace inactivo en la misma
   transacción de su creación. Eso bloquea login, refresh, reautenticación, modo operador, recuperación de
   contraseña y altas de empresa por integración sin introducir un estado paralelo. `PUT …/tenants/{id}/activate`
   rechaza un tenant con aprovisionamiento sin activar (409 `PROVISIONING_STAGE_CONFLICT`); Admin Core no
   activa tenants. Solo la etapa 7 lo activa.
3. **Reutilización:** etapa 2 con `Tenant.Create`/`ITenantRepository`; etapa 3 enviando el mismo
   `PublishTenantEntitlementsCommand` de F3 (validación, ámbito, SEC-06, guarda de versión, historial;
   `applied`/`duplicate` la satisfacen y `stale` indica que Platform ya publicó una versión posterior); etapa 4
   con `CompanyProvisioningService.CreateManagedCompanyAsync` (H-16, H-25, bootstrap oficial y límites F4-A en
   la transacción de la etapa). Flujos manuales sin cambios.
4. **Primera empresa sin debilitar D2:** caso de uso propio. El administrador es una identidad nueva
   (`IdentityUser.Create`, nunca global ni técnica) creada en la transacción de la etapa 4 con un hash de un
   secreto aleatorio descartado (ninguna contraseña conocida) y es el creador de la empresa: recibe la membresía
   `Admin` y el acceso a la sucursal principal (`CompanyAdministratorInvariant`). Un rechazo (p. ej. sin cupo)
   revierte empresa, bootstrap y administrador. D2 sigue vigente para `POST /companies`.
5. **Idempotencia:** hash SHA-256 de la representación canónica versionada de la solicitud (sin la clave);
   `INSERT … ON CONFLICT DO NOTHING` sobre `(client_id, idempotency_key)`. Misma clave y contenido → mismo
   proceso (continúa); otro contenido → 409 `PROVISIONING_IDEMPOTENCY_CONFLICT`. Nunca se adoptan recursos
   existentes por slug, RUC, usuario o correo (409 `PROVISIONING_RESOURCE_CONFLICT` o
   `COMPANY_RUC_ALREADY_EXISTS`).
   **Vencimiento (F4B-01):** la validación estructural y canónica no depende del reloj; la vigencia de los
   derechos de la solicitud solo se exige al registrar una solicitud nueva y al publicar su proyección. Una
   solicitud existente se identifica por su clave y hash aunque sus derechos hayan vencido: completada →
   resultado idempotente sin tocar recursos ni el tenant; incompleta → conserva sus etapas y, si la etapa 3 no
   está confirmada, solo la satisface una proyección posterior no vencida publicada por F3 (SEC-06); si no la
   hay, 409 `PROVISIONING_STAGE_CONFLICT` `entitlements_expired`. Los límites y estados de la etapa 4 y de la
   activación se siguen controlando con la proyección vigente. El hash original nunca cambia.
6. **Invitación** (`tenant_provisioning_invitations`): finalidad propia, token de 256 bits
   (`PasswordResetTokenCrypto`), un solo uso, caducidad de 24 h, solo el hash persistido (único) y como mucho una
   viva por aprovisionamiento (índice parcial). Se entrega solo en la respuesta de emisión
   (`Cache-Control: no-store`); reemitir revoca la anterior. `POST /api/v1/auth/accept-invitation` (anónimo,
   límite por IP) consume el token con `UPDATE` condicional y fija la contraseña (política vigente) en la misma
   transacción, sin emitir sesión. Respuesta uniforme `PROVISIONING_INVITATION_INVALID`.
7. **Activación:** bajo la fila y el bloqueo comercial por tenant de F4-A, verifica credenciales establecidas,
   administrador activo no global con membresía `Admin` activa, empresa activa del tenant, derechos que admiten
   operaciones nuevas y consumo ≤ límites (PostgreSQL, nunca la caché); luego activa el tenant. Una activación
   repetida devuelve el estado sin tocar el tenant (no rehabilita una suspensión posterior). No habilita
   facturación electrónica.
8. **Seguridad de integración:** scopes `integration.provisioning.{create,read,invite,activate}` (no se
   conceden a ningún cliente automáticamente); crear exige comodín de tenants y de empresas; consultar, invitar
   y activar exigen el mismo cliente técnico y el tenant en ámbito (404 uniforme en otro caso). **F4B-02:** esa
   comprobación (incluidos tenants protegidos y excluidos) precede a responder, registrar reintentos o ejecutar
   etapas de una solicitud existente y se repite bajo el bloqueo de la fila en cada frontera de ejecución; un
   rechazo no deja intentos, eventos ni recursos.
9. **Auditoría persistente** (`tenant_provisioning_events`, solo inserción): solicitudes, reintentos,
   etapas, fallos, emisión y revocación de invitaciones, aceptación, rechazos y activación, con actor
   (técnico o el propio administrador), tenant, empresa, correlación, motivo cerrado y fecha. Los fallos se
   escriben después del rollback, fuera de la transacción revertida. Nunca contraseñas, tokens ni hashes.
10. **Standalone:** `PROVISIONING_NOT_APPLICABLE`; First Run, aprovisionamiento manual y administración
    existente sin cambios.

## Consecuencias

- Un aprovisionamiento fallido deja recursos confirmados (p. ej. un tenant inactivo) que no se eliminan; se
  reanuda con la misma solicitud. Un tenant inactivo sin aprovisionamiento terminado no tiene acceso.
- `Company.CreatedBy` de la primera empresa es el administrador inicial; el actor técnico queda en
  `Tenant.CreatedBy`/`UpdatedBy` y en la auditoría del aprovisionamiento.
- F5 (planes, facturación y cobros) y F6 siguen sin autorizar.

## Referencias

- [Seguridad § Aprovisionamiento automatizado](../architecture/security.md#aprovisionamiento-automatizado-zh-platform-f4-b)
- [Contratos § Aprovisionamiento](../architecture/contracts.md#aprovisionamiento--apiintegrationv1provisioning-zh-platform-f4-b)
