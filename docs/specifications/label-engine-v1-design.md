# ZH-LABEL-ENGINE-01 — Alcance de impresión de etiquetas V1

Fecha: 2026-12-15. Diseño V1; L1 cerrada técnicamente: revisión independiente aprobada y CI #1330 SUCCESS, commit `7ea6fa406`. L2-A y L2-B aprobadas técnicamente sobre `aef95f3ae`, CI #1338 SUCCESS, run `50049868721`. L3-A técnicamente CLOSED sobre `5842e0f9e`, CI #1340 SUCCESS, run `50119090767`, 24 jobs aprobados, según confirmación del propietario. L3-B y L3-C.1 (proveedor comercial Central/Ítems) técnicamente CLOSED sobre `c539adc211`, CI #1343 SUCCESS; L3-C.2-A (API operativa de preparación y generación PDF) técnicamente CLOSED sobre `9e0246d0a`, CI #1344 SUCCESS; L3-C.2-B (pantalla operativa central) publicada en `d3f559a0b`, pendiente de confirmación CI; L3-C.3 (integración desde Ítems) implementada localmente, pendiente de publicación; Compras/Inventario, L4 y L5 no iniciados; despliegue no autorizado. V1 se refiere a Label Engine, no modifica la matriz ERP V1 congelada. Arquitectura y reglas técnicas: [contrato Labels](../architecture/label-engine.md); decisión: [ADR-059](../decisions/ADR-059-label-engine-architecture.md). Este documento conserva alcance, fases y aceptación, no es SSOT de comportamiento implementado.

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

El propietario confirmó el cierre técnico de L2-A y L2-B sobre `aef95f3ae`, CI #1338 SUCCESS, run `50049868721`, y de L3-A sobre `5842e0f9e`, CI #1340 SUCCESS, run `50119090767`. Implementación y limitaciones: [L2-B](../architecture/label-engine.md#implementación-local-l2-b) y [L3-B](../architecture/label-engine.md#implementación-local-l3-b). La orden vigente autoriza ejecutar exclusivamente L3-B como una entrega de diseñador estructurado, catálogo tipográfico y preview administrativo con datos ficticios, sin generación operativa. No inicia L3-C/L4/L5, no cierra L0 ni autoriza producción. La orden LABELS-L3-C.1 autoriza solo el proveedor comercial de Central/Ítems ([L3-C.1](../architecture/label-engine.md#implementación-local-l3-c1)), sin endpoints, formulario, navegación, Compras, Inventario ni impresión. La orden LABELS-L3-C.2-A autoriza solo la API operativa de preparación y generación PDF para Central/Ítems ([L3-C.2-A](../architecture/label-engine.md#implementación-local-l3-c2-a)), sin frontend, navegación Kernel, integración desde Ítems, L4 ni L5. La orden LABELS-L3-C.2-B autoriza solo la pantalla operativa central y su navegación Kernel ([L3-C.2-B](../architecture/label-engine.md#implementación-local-l3-c2-b)), sin cambios de endpoints ni integración desde Ítems, Compras o Inventario. La orden LABELS-L3-C.3 autoriza solo la acción en el listado de Ítems y el contexto Items del mismo formulario ([L3-C.3](../architecture/label-engine.md#implementación-local-l3-c3)), sin cambios backend ni Compras/Inventario. No exigir commit por fase ni repetir suites ajenas al impacto.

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

Planificación registrada en [Roadmap, Etapa 2](../roadmap.md#etapa-2--consolidar-plataforma-técnica-del-erp). El ADR explica la decisión; arquitectura contiene el contrato técnico; esta especificación define alcance y aceptación. La SSOT funcional definitiva y las referencias de API, persistencia, seguridad y operación se consolidarán con implementación validada. No modificar FEATURES, STATUS, matrices de aceptación ni cola operativa para simular implementación. La ampliación no es requisito previo a producción y conserva el freeze ERP V1.
