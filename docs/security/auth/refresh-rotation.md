# Refresh token rotation — security model

Resumen descriptivo especializado, subordinado a la
[SSOT de seguridad — Refresh rotation](../../architecture/security.md#refresh-rotation).
Conserva el modelo de amenazas y sus mitigaciones; no establece políticas de tokens
independientes. Justificación: [ADR-014](../../decisions/ADR-014-refresh-token-rotation.md).

## Resumen

| Aspecto | Implementación |
|---------|----------------|
| Almacenamiento refresh | Cookie httpOnly, `Path=/api` |
| Access token | Solo memoria (SPA) |
| Rotación | Atómica (transacción EF) |
| Familia | `FamilyId` + `RotationDepth` |
| Replay benigno | Grace `Auth:RefreshRotationGraceSeconds` |
| Replay sospechoso | `RevokeFamilyAsync` |
| Multi-tab FE | Web Locks + BroadcastChannel |
| Rate limit | IP + user + family |

## Threat model (resumen)

| Amenaza | Mitigación |
|---------|------------|
| Robo refresh token | Rotación + detección reuso |
| Replay concurrente | ExecuteUpdate / transacción + Web Locks |
| Logout falsos multi-tab | BC sync + retry bootstrap |
| Refresh storm | Rate limiting |
| XSS robo access | Token corto en memoria; refresh no accesible JS |

## Referencias

- [`docs/architecture/security.md`](../../architecture/security.md#refresh-rotation)
- [`docs/decisions/ADR-014-refresh-token-rotation.md`](../../decisions/ADR-014-refresh-token-rotation.md)
- Código: `RefreshTokenService`, `authRefreshManager.ts`
