# ZH-LABEL-ENGINE-01 — Alcance de impresión de etiquetas V1

Fecha: 2026-12-15. Diseño V1; L1–L3 (motor, administración, diseñador y generación desde el formulario central e Ítems) implementadas y técnicamente CLOSED. Motor, UX y UI aceptados funcionalmente por el propietario el 2026-12-19. L5 parcialmente aceptada, no bloqueante para producción del ERP independiente; L4 (Compras/Inventario) no iniciada y fuera del alcance autorizado; despliegue no autorizado (producción NO-GO). V1 se refiere a Label Engine, no modifica la matriz ERP V1 congelada. Arquitectura y reglas técnicas: [contrato Labels](../architecture/label-engine.md); decisión: [ADR-059](../decisions/ADR-059-label-engine-architecture.md). Este documento conserva alcance, fases y aceptación, no es SSOT de comportamiento implementado.

## 1. Objetivo

Una capacidad única de configuración, diseño, generación e impresión de etiquetas físicas reutilizable en cualquier pantalla autorizada. En V1 se atenderán productos, precios y presentaciones desde el formulario central, Ítems, Compras e Inventario. Sin dependencia de Platform ni efectos sobre datos comerciales, contables, fiscales o de inventario.

## 2. Alcance V1

| Capacidad | Resultado funcional esperado |
|---|---|
| Administración | Crear, modificar y usar como base en un diseñador único; Guardar valida y publica versiones inmutables; desactivar plantillas de empresa. |
| Diseñador | Configurador estructurado de posición, dimensiones, orden visual, alineación, tipografía y vista previa, sin drag-and-drop. |
| Elementos | Texto fijo, nombre comercial, SKU, marca, presentación, precio de venta, barcode, logotipo, línea y rectángulo. |
| Papel | Rollo individual y hojas multietiqueta A4/configurables, márgenes, separaciones, filas/columnas, orientación. |
| Identidad | EAN-13, EAN-8, Code 128 e internos compatibles; QR/Other y UPC nativo fuera de alcance. |
| Precios | Precio actual de lista/contexto autorizado, presentación, moneda y tratamiento fiscal explícitos; sin promociones ni precios históricos. |
| Operación | Selección individual/masiva, búsqueda, variante/presentación y copias enteras positivas por fila. |
| Salida | PDF de dimensiones físicas, preview del mismo artefacto, descarga e impresión mediante diálogo del sistema. |
| Configuración | Plantillas y formatos por empresa, predeterminados por contexto; sin selección silenciosa de impresora. |
| Seguridad | Permisos separados, lectura del origen, aislamiento tenant/company y sucursal cuando corresponda. |

### Consumidores

| Consumidor | Flujo |
|---|---|
| Formulario central e Ítems | Seleccionar productos activos y presentación/variante; elegir plantilla y copias. |
| Compras | Precargar líneas de documento confirmado visible; sugerir copias solo si la cantidad etiquetable es entera inequívoca. Si no, solicitar cantidad explícita. Informar servicios y líneas excluidas. |
| Inventario | Seleccionar productos visibles; no convertir stock automáticamente en copias ni habilitar trazabilidad inexistente. |

El usuario puede corregir selección y cantidades antes de generar. Mostrar precio/contexto y momento de resolución cuando corresponda. Reimprimir genera con datos vigentes, no reproduce una impresión histórica. Las integraciones son aditivas, no reabren flujos CLOSED. Los contratos técnicos de resolución, errores y validación pertenecen al documento arquitectónico.

## 3. FUTURE — fuera de V1 de Labels

| Ampliación | Condición |
|---|---|
| ZPL, TSPL, EPL y otros protocolos | Demanda real y pruebas de impresoras/resolución/fidelidad. |
| Impresión directa/silenciosa y agente local | Arquitectura de confianza, autenticación, consentimiento y distribución segura. |
| Diseñador visual avanzado | Drag-and-drop, guías, agrupación y alineación, sobre el modelo existente. |
| QR, UPC nativo y otras simbologías | Casos de uso, catálogo y contenido permitido definidos. |
| Historial, trabajos persistentes y reproducción exacta | Snapshots, retención, permisos y estados de entrega/impresión definidos. |
| Defaults por sucursal, usuario o estación | Necesidad real y compatibilidad con configuración jerárquica. |
| Automatización | Eventos o lotes programados fuera de transacción, orquestación ADR-043, deduplicación y reintentos. |
| Promociones y listas avanzadas | Pricing como autoridad; vigencia y tratamiento fiscal explícitos. |
| Logística, lotes, series, vencimiento, activos | Datos y módulos previamente disponibles y autorizados. |
| Otros consumidores | Ventas/POS, despacho, producción, móvil y terceros por contratos oficiales. |
| GS1 avanzado y requisitos sectoriales | Verificar estándares y obligaciones antes de declarar conformidad. |

No anticipar tablas, workers, permisos o adaptadores para FUTURE. Todas las extensiones reutilizan la arquitectura central.

## 4. Secuencia de entrega

| Fase | Alcance | Criterio de salida |
|---|---|---|
| L0 | Diseño técnico, verificación de contratos reales y aprobación de alcance | Pendientes técnicos del contrato resueltos; decisión formalizada. |
| L1 | Núcleo, configuración, plantillas, formatos, persistencia y autorización | Ciclo de vida, concurrencia, aislamiento y defaults verificados. |
| L2 | Composición, barcode y PDF | Dimensiones, contenido, límites y decodificación digital verificados. |
| L3 | UI compartida, formulario central e Ítems | Flujo completo con PDF consistente, errores y cancelación. |
| L4 | Compras e Inventario | Reutilización comprobada, cantidades correctas, cero efectos operativos. |
| L5 | Validación física, aceptación y documentación de operación | Pruebas afectadas, guardrails, CI y aceptación del propietario acreditados. |

Estado por fase (2026-12-19; autoridad: [STATUS](../../STATUS.md)):

| Fase | Implementación | Aceptación |
|---|---|---|
| L0 | Arquitectura aceptada mediante ADR-059 | Cierre técnico no declarado |
| L1–L3 | Completada y publicada, incluidas las mejoras LABELS-UX-01, LABELS-UX-02, LABELS-UI-01-A y LABELS-UI-01 | Aceptación funcional del propietario; revisión independiente de LABELS-UX-01 y LABELS-UX-02 no acreditada |
| L4 | No iniciada; fuera del alcance autorizado | — |
| L5 | Sin desarrollo propio: validación física de lo implementado | Parcial, no bloqueante: térmica y PDF en hoja visualmente conformes; medición y escaneo de la última impresión pendientes de confirmación; convencional diferida por falta de equipo ([evidencia](../architecture/label-engine.md#validación-física-l5)) |

Cada ampliación requiere autorización expresa del propietario; ninguna autoriza producción. No exigir commit por fase ni repetir suites ajenas al impacto.

## 5. Criterios de aceptación

- Los tres consumidores V1 y el formulario central usan el mismo servicio/caso de uso y UI; sin generadores paralelos.
- Plantillas: crear, duplicar, publicar, desactivar, editar mediante nueva versión, rechazar cambios concurrentes obsoletos; defaults inválidos y referencias incompatibles informados.
- PDF: dimensiones físicas, márgenes, separación, recuento exacto, páginas parciales, orden y contenido; preview/descarga/impresión de los mismos bytes; cambios de selección invalidan el artefacto.
- Barcode: probar EAN13/EAN8 soportados con ceros iniciales y checksum, Code128 e interno largo, ausencia de barcode de empaque, tipos no soportados y zona de silencio; decodificar digitalmente PDF rasterizado sin reescalar.
- Precio: cotización oficial para unidad y presentación, impuestos aplicables, lista/contexto, precio cero válido y precio ausente; sin cálculo fiscal propio ni costo expuesto.
- Compras: cantidades enteras y fraccionarias, líneas no etiquetables, exclusión explícita y copias ajustadas; Inventario: selección sin cambio de stock.
- Seguridad: pruebas HTTP y PostgreSQL reales para aislamiento tenant/company, sucursal, permisos de configuración, impresión y origen; entradas maliciosas, referencias obsoletas, cancelación y límites; errores oficiales.
- Integridad: ninguna escritura operativa al generar, cancelar, reimprimir o fallar; no cambiar SRI, contabilidad, inventario, pricing, caja ni cartera. Pruebas nuevas/afectadas, guardrails y CI aplicable.
- Validación física por propietario: imprimir a escala 100 % en al menos una impresora térmica y una convencional con formatos correspondientes; medir etiqueta, comprobar márgenes y lectura con escáner. Registrar modelo, DPI, formato y resultado; no prometer compatibilidad universal. Sin prueba física no hay cierre de esta capacidad.

## 6. Gobernanza documental

Planificación registrada en [Roadmap, Etapa 2](../roadmap.md#etapa-2--consolidar-plataforma-técnica-del-erp). El ADR explica la decisión; arquitectura contiene el contrato técnico; esta especificación define alcance y aceptación. La SSOT funcional definitiva y las referencias de API, persistencia, seguridad y operación se consolidarán con implementación validada. La ampliación no es requisito previo a producción y conserva el freeze ERP V1.
