ZH-LABEL-ENGINE-01 — Arquitectura y alcance de impresión de etiquetas
Fecha: 2026-12-15. Estado: diseño propuesto para revisión del propietario; no implementado. La autorización de documentar no autoriza implementar ni desplegar. V1 en este documento identifica la primera versión de Label Engine, no una ampliación automática de la matriz ERP V1 congelada.
1. Objetivo y decisión arquitectónica
Establecer un subsistema técnico transversal, centralizado y extensible de etiquetas dentro del monolito modular ERP ZH. Aplicar el patrón de vertical por capas de Accounting y la reutilización de contratos de servicios existentes. Los consumidores aportan contexto e identificadores; no implementan sus propios motores, formularios, plantillas, cálculos ni adaptadores de impresión.

ERP Standalone funciona sin Platform. No se introduce microservicio, proyecto ERP.Shared, base de datos separada, infraestructura adicional obligatoria ni dependencias directas entre módulos Application. La comunicación intermodular usa contratos, MediatR u orquestación explícita conforme a la arquitectura vigente. No se modifica el núcleo congelado ni se reutiliza una transacción de confirmación comercial para imprimir.
2. Fronteras y responsabilidades
Componente lógico	Responsabilidad
Configuración y plantillas	Administrar definiciones, versiones, formatos físicos y preferencias autorizadas.
Orquestador de etiquetas	Validar solicitud, contexto, permisos, compatibilidad y límites; coordinar datos, composición y salida.
Proveedores de datos	Resolver en lote referencias autorizadas utilizando servicios/consultas oficiales del dominio de origen.
Composición	Resolver campos permitidos y convertir la plantilla en un modelo gráfico independiente de impresoras.
Renderizado	Representar texto, símbolos, imágenes y geometría; generar artefactos de salida.
Salida	Entregar PDF en V1; permitir extensiones de formatos sin acoplar a los consumidores.
Frontend compartido	Selector de registros, plantillas, cantidades, vista previa, descarga e impresión.


Flujo: pantalla consumidora → componente compartido → API/caso de uso Labels → autorización y resolución de datos → plantilla y formato → composición → renderizador → PDF → diálogo de impresión del sistema. La configuración usa el mismo subsistema.

Distribución conceptual: ERP.Domain/Modules/Labels (entidades y reglas propias), ERP.Application/Modules/Labels (casos de uso, contratos, validadores y orquestación), ERP.Infrastructure (persistencia y renderizadores), ERP.API (endpoints), frontend/src/modules/labels (feature reutilizable y configuración). Nombres y rutas nuevos son candidatos, no archivos existentes ni contratos de código aprobados. Las dependencias respetan ADR-001, ADR-002, ADR-004 y ADR-013.
3. Alcance funcional Label Engine V1
Capacidad	Alcance de aceptación
Administración	Crear, editar borradores, validar, publicar versiones y desactivar plantillas de empresa; duplicar una plantilla de partida.
Diseñador	Configurador estructurado de elementos con posición X/Y, dimensiones, orden de superposición, alineación y tamaño de letra; vista previa. No requiere drag-and-drop.
Elementos	Texto fijo, nombre comercial, SKU, marca, presentación, precio de venta, barcode, logotipo autorizado, línea y rectángulo. QR genérico con contenido arbitrario queda fuera de V1.
Formatos	Etiqueta individual en rollo y hoja multietiqueta (A4 y dimensiones configuradas), con márgenes, separación, filas/columnas y orientación.
Salida	PDF con medidas físicas; vista previa del mismo artefacto, descarga e impresión por diálogo del navegador/sistema operativo.
Operación	Selección individual/masiva, búsqueda de ítems, selección de variante/presentación, número entero positivo de copias por fila y total de etiquetas.
Consumidores	Formulario central de impresión; acción en Ítems; precarga de líneas de Compras confirmadas; selección de productos en Inventario.
Identificación	Etiquetas de producto, precio y presentación; reutilización de SKU y códigos de barras registrados.
Configuración	Plantillas y formatos por empresa; predeterminados por contexto consumidor dentro de la empresa.
Seguridad	Permisos diferenciados para configurar e imprimir, permisos de lectura de origen, aislamiento tenant/company y branch cuando aplique.
Calidad	Validación de diseño, escala, legibilidad, datos, salida masiva, aislamiento y ausencia de efectos operativos; impresión física de referencia.


Las integraciones con pantallas CLOSED son extensiones aditivas expresamente autorizadas en una futura etapa; no cambian sus flujos aceptados. La ubicación de navegación se ajustará al registro canónico Kernel y al mapa de menú. El formulario central reutiliza los pickers y componentes ZH existentes; ningún consumidor necesita un formulario de impresión propio.
3.1 Datos de origen y reglas de selección
- Ítems es autoridad del producto, variante, SKU, identificación y presentación. Usar referencias persistidas y comprobar pertenencia y vigencia. No generar ni sustituir barcodes automáticamente. Un barcode de unidad no identifica una caja si la presentación carece de su código correspondiente. No inferir GTIN por longitud ni convertir un identificador interno en código comercial.
- Soportar inicialmente Code 128 para identificadores internos compatibles y EAN/UPC u otras simbologías comerciales únicamente cuando el tipo y valor registrados correspondan a un formato soportado y validado. El conjunto exacto se cierra al contrastar catálogo y biblioteca aprobada. Conservar ceros iniciales y valor original; no truncar, completar ni cambiar dígitos. Validar zona de silencio, ancho de módulo, resolución objetivo y legibilidad. Si un INT- + GUID no cabe, informar y exigir un formato físico compatible o una plantilla sin barcode; no cambiar el código.
- Pricing (ADR-021), precisión vigente y motor fiscal existente (ADR-053) son autoridades de precio y representación. La etiqueta de precio explicita lista/contexto de precio, presentación, moneda y tratamiento de impuestos; en V1 precio de venta actual al generar, con impuestos aplicables incluidos cuando se anuncia precio final al consumidor. No copiar costo, recalcular IVA/ICE/IRBPNR ni aplicar multiplicaciones o redondeos comerciales propios. Rechazar la etiqueta con precio si falta una cotización válida; no sustituir por cero ni inferir precio. Sin promociones, escalas especiales o precios históricos en V1.
- Compras: leer únicamente documentos confirmados y visibles. Proponer copias a partir de cantidades y presentación de origen solo si son enteras y representan unidades etiquetables; usar conversión oficial cuando sea necesaria y soportada. Si no se puede derivar un entero inequívoco, pedir cantidad explícita; nunca redondear, alterar compra ni convertir cantidades automáticamente con lógica propia. Permitir al usuario ajustar copias. Los servicios y líneas sin producto etiquetable no se incluyen silenciosamente: se informa su exclusión.
- Inventario: selección de productos visibles, sin cambiar saldos ni deducir automáticamente que cada existencia requiere una etiqueta. No habilitar lotes, series ni ubicaciones granulares inexistentes. Datos de empresa y branding provienen de su fuente oficial.
- Las reimpresiones V1 regeneran con datos vigentes; no prometen reproducir el contenido de una impresión histórica. Mostrar contexto y momento de resolución del precio antes de imprimir. Preview y descarga de una misma generación usan el mismo artefacto, sin recalcular entre ambos.
4. Configuración y modelo propio
Entidad conceptual	Responsabilidad
LabelTemplate	Identidad, nombre, tipo de fuente compatible, estado y pertenencia a empresa.
LabelTemplateVersion	Definición estructurada y versionada de dimensiones y elementos; una versión publicada es inmutable.
LabelPaperFormat	Hoja/rollo, dimensiones físicas, márgenes, filas/columnas y separación.
LabelPrintProfile	Perfil lógico de salida y parámetros de resolución/validación; no credenciales, rutas locales ni controladores.
LabelDefaultConfiguration	Referencias válidas a plantilla/formato/perfil por empresa y contexto consumidor.


Son conceptos de diseño, no exigencia de cinco tablas físicas. La persistencia concreta se define en diseño técnico autorizado. Mantener la configuración mínima de V1: defaults de empresa por contexto; no crear scopes de usuario/estación ni un segundo motor jerárquico. Evaluar reutilización de configuración empresarial vigente sin modificar sus contratos congelados. Todas las referencias se validan dentro de empresa. Plantillas iniciales del sistema pueden definirse como recursos de solo lectura y copiarse a empresa; no exponer un catálogo editable cross-tenant.

Modelo de plantilla declarativo y versionado: campos permitidos según el proveedor; geometría en milímetros; fuentes autorizadas; reglas explícitas de desbordamiento. Prohibidos SQL, scripts, HTML/CSS arbitrario, acceso reflexivo a propiedades, URL remotas y expresiones ejecutables. Validar dimensiones, compatibilidad de papel y visibilidad de elementos. No permitir cortar precio o barcode; truncamiento de texto descriptivo únicamente explícito y visible en preview. Conservar recursos de imagen autorizados por la infraestructura vigente.
5. Contrato conceptual de consumo
Entrada: tipo de origen registrado, identificadores de registros o documento de origen, selección de variante/presentación cuando aplique, plantilla publicada/versionada, formato/perfil compatible, cantidades y contexto permitido de precios. El servidor obtiene tenant/company/actor del contexto autenticado; nunca acepta esos valores como autoridad desde el cliente. El contexto de sucursal debe validarse conforme a las reglas vigentes.

Salida: artefacto PDF autorizado, total de etiquetas, advertencias y errores por fila cuando aplique; impedir generación si una fila solicitada es inválida salvo exclusión explícitamente confirmada. Los errores y respuestas JSON usan el contrato API oficial; la entrega binaria sigue el mecanismo de archivos autorizado existente, sin inventar un segundo envelope. No se fijan rutas HTTP, códigos de permiso, DTOs ni librerías definitivas antes del diseño técnico.

El frontend envía referencias y opciones, nunca un precio, barcode o dato empresarial como autoridad. La API resuelve y autoriza nuevamente. Un nuevo consumidor añade su conector/proveedor y configuración compatible, sin cambiar la composición ni los renderizadores salvo que requiera un tipo de elemento genuinamente nuevo.
6. Seguridad, integridad y límites
- Aislamiento tenant/company fail-closed, control de sucursal y autorización de cada recurso de origen. No confiar en visibilidad previa de UI; no exponer costos ni datos privados innecesarios. La administración de plantillas no concede acceso a datos de otros dominios.
- Reutilizar registro Kernel, políticas de autorización, auditoría de entidades, mensajes, i18n y manejo de errores vigentes. No habilitar una capacidad comercial obligatoria para que el Core opere ni modificar F0–F6.
- Consultas en lote, límites configurados y comprobados en servidor de filas, copias, elementos, tamaño de PDF y tiempo de ejecución; cancelar solicitudes y liberar recursos. Las cifras concretas se fijan con una prueba representativa antes de aceptación. Sin colas persistentes, workers nuevos o historial duradero en V1 salvo revisión expresa.
- No usar contenido remoto no autorizado, comandos raw de impresora suministrados por usuarios, acceso a red local ni impresión silenciosa en V1. La impresora real la controla el sistema operativo. No declarar impresión física confirmada por abrir el diálogo o generar PDF.
- Generar, cancelar o repetir etiquetas no modifica ítems, precios, compras, ventas, stock, Kardex, contabilidad, caja, CxC/CxP, XML/RIDE ni estados SRI. Los cambios de configuración propios son independientes. Un fallo de impresión no bloquea la confirmación de documentos.
- Antes de elegir dependencias externas: comprobar stack allowlist, licencias, mantenimiento, compatibilidad .NET y seguridad; reutilizar renderizadores existentes si son adecuados. No se aprueba ninguna biblioteca en este documento.
7. FUTURE — fuera de V1 de etiquetas
Ampliación	Condición
ZPL, TSPL, EPL u otros protocolos	Demanda real y pruebas de modelos de impresoras, resolución, escape de datos y fidelidad.
Impresión directa/silenciosa y agente local	Arquitectura de confianza, autenticación, consentimiento y distribución segura; sin acceso arbitrario a la red local.
Diseñador visual avanzado	Drag-and-drop, reglas de alineación, guías, agrupación y edición avanzada sin reemplazar el modelo declarativo.
QR y simbologías adicionales	Casos de uso y contenido permitido definidos; preservar la identidad del producto.
Historial, trabajos persistentes y reproducción exacta	Política de snapshots, retención, permisos, almacenamiento y estados distinguibles de entrega/impresión física.
Defaults por sucursal, usuario o estación	Necesidad real y compatibilidad con configuración jerárquica y permisos existentes.
Automatización	Impresión por eventos o lotes programados fuera de la transacción de negocio; reutilizar orquestación oficial, ADR-043; deduplicación y reintentos definidos.
Precios promocionales y otras listas avanzadas	Pricing como autoridad; vigencia y tratamiento fiscal explícitos.
Etiquetas logísticas, lote, serie, vencimiento y activos	Disponibilidad previa de datos y módulos autorizados; sin inventar trazabilidad ni anticipar modelos.
Integraciones adicionales	Ventas/POS, despacho, producción, móvil y terceros mediante los contratos oficiales aplicables.
GS1 avanzado y requisitos sectoriales	Validar estándares y obligaciones aplicables antes de emitir etiquetas que pretendan conformidad.


Las extensiones se incorporan sobre los mismos contratos y componentes. V1 no incluye tablas, workers, adaptadores vacíos ni permisos preventivos para funcionalidades futuras.
8. Secuencia de entrega (sin autorización implícita)
- L0: aprobar alcance y arquitectura; verificar catálogo barcode, servicios de datos, impresión existente, formatos físicos, restricciones de dependencias y contratos exactos.
- L1: implementar núcleo, plantillas, formatos, configuración, autorizaciones y persistencia propias.
- L2: composición, renderizado PDF y validación de símbolos; comprobar dimensión física y preview consistente.
- L3: interfaz compartida y formulario central; integrar Ítems como primer consumidor.
- L4: integrar Compras e Inventario mediante conectores aditivos; comprobar reutilización real y ausencia de efectos de negocio.
- L5: validación física y aceptación del propietario, pruebas afectadas, guardrails y CI aplicable; consolidar SSOT y documentación de operación.
No exigir commit por fase ni repetir suites aprobadas fuera del impacto. No iniciar código antes de autorización específica y verificación del estado vigente.
9. Criterios mínimos de aceptación
- Dos consumidores independientes como mínimo utilizan el mismo caso de uso, servicio y componente de impresión; completar los tres consumidores V1 descritos antes de declarar cierre.
- Crear/publicar/desactivar plantillas, configurar formatos y defaults; conservar versiones publicadas y rechazar referencias fuera de alcance o combinaciones incompatibles.
- Verificar en PDF dimensiones físicas, recuento, contenido, páginas y márgenes; imprimir a escala 100 % en al menos una impresora térmica y una convencional con los formatos correspondientes, y leer físicamente los códigos soportados con escáner. Identificar modelos, DPI y formatos probados sin prometer compatibilidad universal.
- Probar barcode interno largo, EAN/UPC soportado con ceros iniciales, presentación sin código, precio ausente y precio final conforme a servicio oficial; compras con cantidades enteras y fraccionarias, exclusión informada de líneas no etiquetables.
- Probar denegación por tenant/company, sucursal, permisos de configuración/impresión y permisos del origen; límites y rechazo de entradas maliciosas; errores según contrato; preview/descarga del mismo PDF.
- Verificar ausencia de escrituras operativas al generar o repetir etiquetas, incluido un fallo de renderizado; no alterar motores congelados. Revisar pruebas nuevas/afectadas y CI; la aceptación física y funcional corresponde al propietario.
10. Gobernanza documental y estado
Este documento es una especificación de planificación, no una SSOT de comportamiento implementado. Ruta propuesta: docs/specifications/label-engine-v1-design.md, indexada en docs/specifications/README.md. Referenciar en docs/roadmap.md, Etapa 1, como ampliación futura del ERP. Una vez aceptada la decisión arquitectónica, registrar ADR con número libre verificado en el momento de publicación; el índice consultado llega a ADR-058, no se reserva número aquí. Al implementar y aceptar, consolidar el contrato técnico y SSOT funcional conforme a la jerarquía vigente, sin duplicar reglas entre documentos.

No modificar FEATURES, STATUS, matrices de aceptación, producción NO-GO ni cola operativa actual para simular implementación o convertir este diseño en gate. El freeze ERP V1 se mantiene. La incorporación de Label Engine requiere autorización de desarrollo separada.

Referencias vigentes consultadas en main: [arquitectura](../architecture/architecture.md), [backend](../architecture/backend.md), [índice arquitectónico](../architecture/README.md), [visión objetivo](../architecture/target-architecture.md), [Ítems](../functional/items.md), [ADRs](../decisions/README.md), [ADR-039 Communications](../decisions/ADR-039-communications-architecture.md), [Roadmap](../roadmap.md), [cola](../agent/work-queue.md) y [STATUS](../../STATUS.md). Los ADR y contratos citados por referencia conservan su autoridad; sus requisitos detallados y el código real deberán verificarse en L0 antes de implementar.