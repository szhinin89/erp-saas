# ADR-054 — Impuestos no recuperables de compra en el costo inventariable y base imponible del IVA

Estado: **ACCEPTED / APROBADO** — decisión del propietario del **2026-12-06** (OV-OBS-07 y OV-OBS-08 de la validación
operativa de [ADR-053](ADR-053-sales-fiscal-calculation-engine.md)); implementado y validado
operativamente (OV-04). **Alcance operativo
aprobado:** compras locales de mercaderías por comercializadores; capitalización del ICE y del IRBPNR efectivamente no
recuperables; IVA recuperable separado del costo inventariable; base imponible del IVA conforme al tratamiento fiscal
aplicable (§2). Fuera del alcance aprobado: los supuestos especiales de §3. Los supuestos de §3 **no son
requisito previo a producción V1** por decisión del propietario del 2026-12-19 ([§8](#8-decisión-posterior--cierre-de-los-supuestos-de-3-2026-12-19)); no existe certificación profesional. Estado de entrega: [STATUS](../../STATUS.md). Comportamiento vigente: [Compras §4](../functional/purchases.md),
[Inventario §4](../functional/inventory.md) y [Contabilidad](../functional/accounting.md).

## 1. Contexto (defectos preexistentes)

- **OV-OBS-08.** La regla oficial `Purchases/InvoiceReceived` (`AccountingBootstrapStep`, desde 2026-08-24) carga Subtotal,
  ICE e IRBPNR a `1.1.04.001 Inventario mercaderías`, mientras el costo inventariable de Compras y el Kardex excluían el
  ICE/IRBPNR (SSOT de Compras 2026-10-23; B4 2026-10-25: «ICE e IRBPNR sin cambios»). Resultado: mayor de Inventario ≠
  Kardex (compra OV-03: 72.59 frente a 71.09). No lo introdujo ADR-053.
- **OV-OBS-07.** La fila de IVA calculada (línea manual) guardaba la base comercial (15.00) con un importe calculado sobre
  base + ICE (2.48 = 16.50 × 15 %); la fila del XML ya guarda la base declarada con ICE (2026-10-29). Misma columna, dos
  significados según el origen.

## 2. Decisión

1. Los impuestos **no recuperables directamente atribuibles a mercaderías** forman parte del costo inventariable; los
   recuperables (IVA) se reconocen aparte. Fundamento: [NIC 2 §11](https://www.ifrs.org/content/dam/ifrs/publications/html-standards/spanish/2025/issued/ias2.html)
   (el costo de adquisición incluye «otros impuestos que no sean recuperables» de la autoridad fiscal).
2. Una línea capitaliza su ICE e IRBPNR fiscales completos **solo si genera entrada de inventario** (ítem con
   `ParticipatesInInventory`, el mismo criterio del Kardex en la confirmación). Servicios y gastos no llevan esos impuestos a
   Inventario.
3. La fila de IVA guarda su **base imponible fiscal** (base comercial + ICE de la línea), como la fila del XML. La base
   comercial de la línea (`TaxableBase`) no cambia.
4. Se conservan `OperationalCostBase`, las fórmulas fiscales de Compras (`SriTaxCalculator.Compute`), el XML fiscal, los
   importes históricos y FASE 5 (captura en unidad base). El campo editable de la línea es el **costo unitario de compra**;
   el **costo inventariable** lo calcula el servidor (vista previa oficial) y se muestra en la frase de registro; la
   rentabilidad y los avisos de margen lo usan.

## 3. Alcance tributario de V1 y limitaciones

- **Soportado:** compra local con factura (01) de un comercializador, de mercaderías a las que el fabricante, importador o
  embotellador cargó ICE o IRBPNR. Ese impuesto no se recupera mediante la compra (no genera crédito tributario).
- **IRBPNR:** su valor se devuelve a quien entrega las botellas; embotelladores, importadores, recicladores y centros de
  acopio del sistema formal solicitan la devolución (el reciclador transformador, con certificado)
  ([procedimiento SRI](https://www.gob.ec/sites/default/files/sign/procedure-SRI-003-07-01-2026101008088-20410367-signed.pdf),
  [Resolución NAC-DGERCGC17-00000565](https://www.gob.ec/regulaciones/resolucion-nac-dgercgc17-00000565)). Su recuperación
  depende de devolver botellas, no de la compra.
- **No soportado (limitaciones documentadas):** importaciones (ICE en aduana), insumos de fabricación, empresa que recupera
  IRBPNR como centro de acopio, IVA no recuperable (sustento 07) y proporcionalidad del crédito. La responsabilidad de
  ICE/IRBPNR en Ventas (`CompanySpecialTaxResponsibility`) **no** es criterio de recuperabilidad.
- **Supuestos pendientes de confirmación normativa (contador)** — requisitos obligatorios previos a producción V1, aún sin
  confirmación profesional: marco contable aplicable a cada empresa (NIC 2 o NIIF para PYMES 13.6); tratamiento tributario
  del ICE para fabricantes e importadores; si la base de retención del impuesto a la renta debe incluir ICE; y, junto a
  ellos, la confirmación tributaria definitiva de la decisión D3 de ADR-053 (§23).
  Nota (2026-12-19): la mención a D3, aquí y en §6, queda sustituida por la
  [decisión posterior de ADR-053](ADR-053-sales-fiscal-calculation-engine.md#decisión-posterior-del-propietario-sobre-d3-2026-12-19).
  Los demás supuestos de este punto quedan resueltos por [§8](#8-decisión-posterior--cierre-de-los-supuestos-de-3-2026-12-19); el texto anterior se conserva como
  registro histórico.

## 4. Mecanismo

| Pieza | Regla |
|---|---|
| `PurchaseInvoiceDetail.InventoriableCostsOf` | Función estática única: `CostsOf(base, asignados + ICE + IRBPNR)` si capitaliza; la línea la aplica a sus datos (congelado, control de margen, derivación histórica) y la vista previa a los datos que guardará la línea |
| `PurchaseInvoice.Confirm(usuario, inventoryItemIds, naturalezas)` | El criterio de inventario es obligatorio (sin valor por omisión): congela capitalizando solo las líneas de ítems inventariables; un conjunto vacío declara que ninguna entra al inventario |
| Vista previa de línea | Base, descuento e impuestos resueltos por el servidor como el guardado del borrador (línea del XML de Recepción, desglose asignado o ICE manual) con sus validaciones oficiales; un ICE inválido rechaza la línea en lugar de omitirse |
| `NonRecoverableTaxesCapitalized` (derivado) | Compara el `TotalLineCost` congelado con sus dos formas exactas posibles (adquisición, o adquisición + ICE + IRBPNR: base e impuestos con 2 decimales, asignados con 6, total a 6). Una compra anterior coincide con la adquisición; otro valor es inconsistencia y se rechaza. Sin esquema nuevo ni recálculo de históricos |
| Hecho `InvoiceReceived` | `CostSubtotal` conserva su significado (base neta + flete/otros); `TotalIce`/`TotalIrbpnr` son los fiscales completos y la regla vigente los carga a Inventario: Kardex = mayor sin duplicar |
| Hecho `PurchaseReturn` | El evento conserva los importes fiscales y añade `CapitalizedIceTotal`/`CapitalizedIrbpnrTotal`; la diferencia de costo es `HistoricalCost − (Subtotal + capitalizados)`. Solo para este hecho, el constructor del hecho contabiliza ICE/IRBPNR por la parte no capitalizada (la capitalizada sale dentro del costo histórico); `JournalFactory` y los demás hechos no cambian |
| Anulación | Sin cambios: espejo exacto del asiento publicado y reverso del costo original del Kardex |

## 5. Consecuencias y pendientes

- Kardex y mayor de Inventario concilian en compras de mercaderías; costo promedio, costo de ventas y margen reflejan el
  costo real.
- **DEBT obligatoria antes de producción:** las líneas de servicio no distribuidas a productos se contabilizan hoy en
  Inventario (`CostSubtotal` incluye todas las líneas) sin entrada de Kardex; su corrección (servicios capitalizables frente
  a gasto del período, cuentas `5.1.01.002`/`5.1.01.003` existentes sin regla) es una fase propia
  ([WORK_QUEUE](../agent/work-queue.md)). Incluye la vista previa de una línea origen de transporte XML distribuida
  (Service): muestra su costo de compra previo a la distribución (`DistributedSourceAmount` no forma parte del contrato
  de la vista previa) mientras su costo congelado es 0; no afecta al costo inventariable ni al Kardex.

## 6. Decisión posterior — PURCHASES-EXPENSES-SCOPE-V1-01 (2026-12-09)

Decisión arquitectónica aprobada por el propietario. Las secciones 1–5 se conservan íntegramente como registro
histórico; esta sección posterior prevalece sobre la clasificación de pendientes de §5. Alcance vigente:
[Compras §1](../functional/purchases.md#1-alcance-y-estados) y [Gastos](../functional/expenses.md#1-alcance-y-scope).
Estados de entrega: [STATUS](../../STATUS.md).

Se mantienen ambos formularios y sus límites modulares: Compras gestiona adquisiciones de inventario y costos
directamente atribuibles a su adquisición; Gastos gestiona gastos independientes del período, mediante sus propias
subcategorías y cuentas contables. Esta separación es una política funcional del ERP, no una obligación tributaria
general. Se conservan recepción XML, Contabilidad, CxP y Retenciones como motores transversales, la exclusividad
del comprobante fiscal entre Compras y Gastos y la distribución existente de costos capitalizables.

Conciliación de `PURCHASES-SERVICE-LINES-POSTING-DEBT`:

| Alcance | Clasificación vigente |
|---|---|
| Prevención del descuadre Inventario/Kardex (`PURCHASES-INVENTORY-POSTING-GUARD-01`) | **CLOSED**: protección existente; no se reabre |
| Ampliación contable para facturas mixtas con gastos no capitalizables y adquisición de servicios para reventa | **FUTURE**: fuera del alcance operativo V1, no implementada ni autorizada; deja de ser ampliación obligatoria previa a producción V1 |
| Diferencia semántica del preview backend del transporte distribuido | **DEBT independiente no bloqueante para V1**, no resuelta: muestra el costo de compra previo al reparto mientras el costo congelado del origen es 0; `DistributedSourceAmount` no forma parte de su contrato. No afecta al costo inventariable ni al Kardex |
| Presentación del margen en Draft (`PURCHASES-DISTRIBUTED-TRANSPORT-PREVIEW-01`) | **CLOSED técnico**: no resuelve la diferencia semántica del preview backend |

Esta decisión no cambia código, contratos, reglas contables ni validaciones; tampoco declara operativas las
ampliaciones FUTURE ni permite dividir un comprobante entre Compras y Gastos. Los requisitos de §3 y D3 de
[ADR-053 §23](ADR-053-sales-fiscal-calculation-engine.md#23-cierre-técnico-condicionado-2026-12-07) se retiraron por
decisión posterior del propietario ([§8](#8-decisión-posterior--cierre-de-los-supuestos-de-3-2026-12-19)). No se acredita confirmación profesional ni GO de producción.

Clasificación residual posterior autorizada por el propietario (2026-12-09): la DEBT del preview backend
no bloquea V1, sin declararla corregida. La revisión independiente estática no demuestra afectación operativa
adicional en los flujos soportados: el contexto oficial excluye servicios de las consultas de stock y costos de
referencia, devuelve `AverageCost` y `LastPurchaseCost` en cero para Service; el aviso de desviación exige
referencia positiva y los controles de rentabilidad bloqueantes y comerciales excluyen servicios. No acredita
nuevas pruebas ni validación visual. Fundamento y cierre de la conciliación documental en
[STATUS](../../STATUS.md#purchases-expenses-scope-v1-01--closed-documental-2026-12-09).

## 7. Evidencia de revisión estática

La lectura de `PurchaseRetentionSource.IncomeRetainableBase` acredita que suma `Lines.TaxableBase`;
`CalculateRetentionUseCases` consume esa base para la elegibilidad y para `RetentionCalculator.Calculate`.
En `PurchaseInvoiceDetail`, las fórmulas revisadas son:

| Origen | Base revisada |
|---|---|
| Compra manual | Base operativa: subtotal − descuento, a escala monetaria |
| Compra XML no desglosada | Base IVA documental − ICE cuando existe la fila de IVA de origen XML; de lo contrario, base operativa |
| Desglose XML | Subtotal documental asignado − descuento, a escala monetaria |

Estas fórmulas excluyen el ICE discriminado. No se ha demostrado un defecto funcional. La indicación de
sumar ICE en el comentario XML de `taxableBaseIncome` era incorrecta; su corrección no cambia el cálculo.
La verificación estática de estas fórmulas queda realizada y deja de ser tarea pendiente. Esta evidencia
no acredita confirmación tributaria vigente ni profesional: se conserva íntegro el requisito de §3,
sin reabrir el costo inventariable ni el tratamiento de impuestos no recuperables aprobados.
El requisito de §3 quedó retirado después por [§8](#8-decisión-posterior--cierre-de-los-supuestos-de-3-2026-12-19).

## 8. Decisión posterior — cierre de los supuestos de §3 (2026-12-19)

Decisión expresa del propietario: los supuestos de §3 **dejan de ser requisitos previos a producción V1 y pendientes
activos**. Sustituye en ese punto a §3, §6 y §7, que conservan su contenido histórico.

| Supuesto | Resolución |
|---|---|
| NIC 2 o NIIF para PYMES | La determinación del marco contable aplicable corresponde a cada empresa |
| ICE de fabricantes e importadores | Tratamiento especializado **FUTURE**, fuera del alcance operativo aprobado (compras locales de mercaderías por comercializadores); no implementado ni autorizado |
| ICE en la base de retención de renta | El ICE discriminado se excluye, con respaldo en el artículo 111 del Reglamento para la Aplicación de la LRTI |

**Fundamento normativo:** el [artículo 111, página 77](https://www.tce.gob.ec/wp-content/uploads/2024/12/Reglamento-para-la-Aplicacion-de-la-Ley-de-Regimen-Tributario-Interno.pdf)
dispone que, en pagos por bienes o servicios gravados con tributos como el IVA o el ICE, la retención se hace
exclusivamente sobre el valor del bien o servicio, sin considerar tales tributos, siempre que estén discriminados o
separados en la factura. Es consistente con las fórmulas de §7, que excluyen el ICE discriminado.

**Límites:** no existe ni se declara una certificación profesional o tributaria independiente. Se conservan las
limitaciones de alcance de §3. No cambian cálculos, contabilidad ni inventario.
