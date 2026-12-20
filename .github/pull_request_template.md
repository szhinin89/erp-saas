## Qué cambia

<!-- Breve descripción para revisores. -->

### Decisiones de arquitectura (si aplica)

- [ ] Si esta PR cambia arquitectura, scopes o BD, actualizá el doc en [`docs/`](../docs/) (`architecture/system-overview.md`, `database/database.md`, `security/identity.md`, etc.) y [`STATUS.md`](../STATUS.md) si afecta delivery.

## Checklist (definición de hecho sugerida)

Marcá lo que aplica a este PR.

### Backend

- [ ] Caso de uso con handler y validación acorde a [validación en 4 capas](../docs/architecture/enforcement.md#validación-en-4-capas-datos-persistidos) (donde corresponda).
- [ ] Tests nuevos o ajustados (`ERP.*.Tests`) y `dotnet test` local OK.

### Frontend (si aplica)

- [ ] Ruta en `frontend/src/App.tsx` y menú en `frontend/src/nav/navConfig.ts` si la pantalla es navegable.
- [ ] Inventario de pantallas/rutas reflejado en [`STATUS.md`](../STATUS.md) si aplica.
- [ ] Texto nuevo con i18n **es** y **en** en su dominio (`frontend/src/i18n/locales/{es,en}/{dominio}.json`).
- [ ] Si cambió el login o el arranque de la SPA: `cd frontend && npm run test:e2e` (Playwright smoke).

### Datos / despliegue (si aplica)

- [ ] Migración EF probada (`dotnet ef database update` desde entorno local).
- [ ] [`STATUS.md`](../STATUS.md) actualizado si cambia estado de entrega (migraciones, auth, puertos, módulos).

## Cómo lo probé

<!-- Comandos o pasos manuales. -->
