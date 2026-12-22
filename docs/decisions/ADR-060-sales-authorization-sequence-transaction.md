# ADR-060 — Captura del secuencial dentro de la transacción de autorización de Ventas

Estado: ACCEPTED — formaliza el comportamiento aprobado por el propietario en SALES-RETURN-CUSTOMER-ADVANCE-01
(B04, 2026-12-21). Fecha: 2026-12-22. No modifica código ni la infraestructura FROZEN de
[ADR-019](ADR-019-document-sequence-infrastructure.md): precisa su semántica transaccional cuando el llamador ya tiene
una transacción abierta. Estado de la iniciativa: [STATUS](../../STATUS.md).

## Contexto

ADR-019 describe `IDocumentSequenceRepository.CaptureNextAsync` con transacción propia y número irrevocable aunque el
llamador falle después. La implementación vigente distingue dos casos (`DocumentSequenceRepository`): sin transacción
ambiente abre, bloquea y confirma la suya; con transacción ambiente la captura corre dentro de ella (Npgsql no anida
transacciones en la misma conexión) y el llamador decide commit o rollback. `pg_advisory_xact_lock` se ata a la
transacción activa, de modo que la exclusión mutua es la misma en ambos casos.

Desde B04, la confirmación de una factura de venta es una única transacción explícita (factura, anticipos, cobros, CxC,
Kardex, secuencial, auditoría y obligaciones contables), y la autorización de una devolución de venta captura el
número de su nota de crédito dentro de la transacción que sostiene su advisory lock. El texto de ADR-019 sobre
transacción interna independiente y huecos por fallo posterior ya no describe estos flujos.

## Decisión

En la autorización de Ventas (factura y nota de crédito de la devolución) el secuencial se captura dentro de la
transacción ambiente de la autorización:

1. **Antes del commit:** cualquier fallo o rechazo revierte íntegramente la operación, incluida la captura; el número
   no queda consumido y la siguiente autorización del mismo punto y tipo lo recibe.
2. **Después del commit:** el número queda consumido de forma definitiva junto con el documento.
3. **Cancelación posterior:** anular o cancelar el documento nunca libera, reutiliza ni decrementa el número.
4. **SRI:** toda comunicación con el SRI (registro, firma, envío, consulta) ocurre después del commit; un fallo
   electrónico no revierte la autorización comercial ni el número.
5. **Sin cambios en la infraestructura:** se preservan el advisory lock por (punto de emisión, tipo documental), el
   nivel de aislamiento ReadCommitted, la unicidad `uq_doc_seq`, la comprobación de rangos autorizados antes de
   escribir (fuera de rango: `null`, sin escritura) y el orden de locks vigente de cada flujo. En la autorización de
   facturas es el definido en [ADR-052 §19](ADR-052-customer-advances-v1-architecture.md#19-aplicación-directa-a-facturas-de-venta-aprobado-2026-12-21):
   factura → anticipos en Id ascendente → devoluciones de origen → secuencial → inventario → contabilidad. La
   autorización de devoluciones conserva su propio orden, sin cambios por este ADR.
6. **Sin transacción ambiente:** el comportamiento histórico de ADR-019 se mantiene: la captura abre su propia
   transacción y confirma de inmediato, con el número irrevocable aunque el llamador falle después.

## Alternativas descartadas

- **Transacción propia también con transacción ambiente:** no es posible en la misma conexión y, en una conexión
  aparte, consumiría números de autorizaciones revertidas y separaría el número del documento.
- **Comunicar con el SRI antes del commit:** mantendría locks durante la E/S externa y acoplaría la autorización
  comercial a la disponibilidad del SRI.
- **Liberar números al anular:** el número ya pudo declararse al SRI o imprimirse; reutilizarlo duplicaría
  comprobantes.

## Consecuencias

- Una autorización revertida no deja huecos ni consume números; el siguiente documento confirmado los recibe en orden.
- El secuencial forma parte del rollback de la autorización: no requiere compensación.
- El advisory lock del secuencial se mantiene hasta el commit o rollback de la autorización, por lo que las
  autorizaciones del mismo punto y tipo se serializan durante toda la transacción (comportamiento medido en las
  evidencias).
- Cualquier cambio en la estrategia de concurrencia sigue exigiendo nueva ADR y la suite con PostgreSQL real
  (ADR-019, restricción 7).

## Evidencia

- `DocumentSequenceAmbientTransactionTests` (PostgreSQL real): captura sin transacción ambiente con transacción
  propia, captura dentro de la ambiente sin anidar, rollback del llamador revierte la captura, serialización
  concurrente sin duplicados y rangos autorizados dentro y fuera de transacción ambiente.
- Commit `bc9612a` — `SalesInvoiceCustomerAdvanceApiTests.Concurrency.cs` (HTTP + PostgreSQL real): cuatro
  confirmaciones concurrentes del mismo punto obtienen 151–154; un fallo inyectado tras capturar el 151 y antes del
  commit revierte factura, anticipo, cobros, CxC, inventario y obligaciones, las otras tres obtienen 151–153 y el
  reintento obtiene 154, sin deadlocks ni duplicados.
- Commit `e844982` — `SalesInvoiceCustomerAdvanceApiTests.Stress.cs`: escenarios de carga concurrente
  (SALES-CONCURRENCY-STRESS-01) con conciliación exacta de secuenciales, inventario, caja, anticipos, CxC y
  obligaciones contables; suite manual fuera del CI ordinario (constante `ERP_SALES_STRESS`).

## Referencias

[ADR-019](ADR-019-document-sequence-infrastructure.md) · [ADR-052 §19](ADR-052-customer-advances-v1-architecture.md#19-aplicación-directa-a-facturas-de-venta-aprobado-2026-12-21) ·
[Infraestructura congelada](../architecture/frozen-infrastructure.md#secuencias-documentales) ·
[Ventas](../functional/sales.md) · [ADR-031](ADR-031-credit-note-v1-activation.md)
