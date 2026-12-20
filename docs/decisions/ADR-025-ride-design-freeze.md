# ADR-025 — RIDE como presentación fiscal desacoplada

Estado: Accepted — límites de diseño conservados. No significa preimplementación global de RIDE.

## Decisión y justificación

Separar XML fiscal, modelo neutro, parser, plantilla, branding, renderer y storage
permite añadir tipos de comprobante sin modificar el pipeline fiscal ni depender de
QuestPDF desde Application. El archivo físico y la metadata tienen responsabilidades
separadas. La caché versionada evita reutilizar un PDF con interpretación/branding obsoletos.

## Responsabilidad y límites

RIDE no emite, firma ni cambia XML autorizado. La extensión background usa el mismo
pipeline con contexto explícito, preservando autorización HTTP y aislamiento; no es
un segundo motor. La metadata de autorización se compone fuera del parser XML.
No se mantienen como vigentes los inventarios antiguos de tipos sin parser/plantilla.
Resolución jerárquica avanzada y otros diseños pendientes requieren fase propia.

## SSOT y dependencias

[Backend — RIDE](../architecture/backend.md#ride), IFileStorage y lectura interna de
ElectronicDocuments. Orquestación de adjuntos: [Communications](../integration/communications.md).
Capacidades y gates: [FEATURES](../../FEATURES.md), [STATUS](../../STATUS.md).

## Addendum 2026-12-09 — RIDE-V1-RECONCILIATION-01

Autorización expresa del propietario para una extensión limitada de información comercial y
tributaria existente y presentación RIDE. Se reutilizan proyección, builders, parsers, QuestPDF,
catálogo oficial y almacenamiento actuales; se descartan conversión/reconstrucción de maestros,
otro generador, almacenamiento paralelo y cambios fiscales/financieros. La identidad física debe
distinguir el fingerprint completo para evitar que una revisión visual sobrescriba PDFs anteriores.
Contrato vigente y límites exclusivamente en [Backend — RIDE](../architecture/backend.md#ride).
Excepción: [infraestructura FROZEN](../architecture/frozen-infrastructure.md#ride-v1-reconciliation-01).
Compatibilidad, pruebas y evidencia en [informe](../evidence/RIDE-V1-RECONCILIATION-01.md).
Implementación pendiente de revisión independiente y aprobación; no constituye cierre ni producción.

Corrección de revisión independiente COR-01/COR-02, autorizada expresamente por el propietario:
plazo cero original representable y conservación de códigos/importes previos si no puede asignarse
un plazo sin inventar datos. Es exclusivamente compatibilidad operativa; la limitación tributaria
debe resolverse antes del GO de producción y no se acredita con XSD. Sin rediseño, cambio de
cronogramas/finanzas ni XSD. Contrato y evidencia en los enlaces anteriores; sin CLOSED.

Nota posterior (2026-12-19): por decisión del propietario, COR-02 deja de ser requisito previo al GO y se conserva
como limitación técnica conocida, sin certificación tributaria
([decisión](../evidence/RIDE-V1-RECONCILIATION-01.md#decisión-posterior-del-propietario-sobre-cor-02-2026-12-19)).
