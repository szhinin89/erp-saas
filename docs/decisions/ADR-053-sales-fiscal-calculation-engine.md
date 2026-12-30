# ADR-053 — Cálculo fiscal de documentos de venta: precisión interna, consolidación por código y tarifa, motor único

Estado: **ACCEPTED — CIERRE TÉCNICO CONDICIONADO** (autorización del propietario del **2026-12-07**; arquitectura
aprobada el 2026-11-29). Etapas 1–9 aprobadas técnicamente, con las excepciones documentadas; implementado. Decisiones D1–D5 y condiciones en §23. **El cierre técnico no es autorización tributaria
definitiva ni autorización de producción:** la autorización del SRI en el ambiente de Pruebas es evidencia técnica
(§11); los supuestos de ADR-054 §3 dejaron de ser requisito previo a producción V1
([ADR-054 §8](ADR-054-purchase-non-recoverable-taxes-inventory-cost.md#8-decisión-posterior--cierre-de-los-supuestos-de-3-2026-12-19)). D3 está cerrada por
[decisión del propietario del 2026-12-19](#decisión-posterior-del-propietario-sobre-d3-2026-12-19). Estado de entrega: [STATUS](../../STATUS.md).

Trabajo: SALES-PRICE-TAX-ROUNDING-CONSISTENCY-01. Precisión: [data-standards.md](../architecture/data-standards.md#estándar-de-precisión-numérica).
Configuración tributaria: [frozen-infrastructure.md](../architecture/frozen-infrastructure.md) y [ADR-032](ADR-032-tax-line-ssot-ice-irbpnr.md).

## Guía de vigencia

Esta guía clasifica el contenido sin modificar ninguna decisión, fórmula ni cálculo. Cuando una sección
posterior sustituye expresamente a otra, prevalece la posterior; lo no sustituido conserva su vigencia.

| Categoría | Secciones | Alcance |
|---|---|---|
| Estado y decisiones de cierre | §23 (D1–D5, niveles de autorización y decisión posterior sobre D3, que resuelve el pendiente (1) de §20) | Sustituye como estado vigente la cabecera histórica de etapas |
| Criterio vigente de cálculo y precisión | §19 (criterio monetario, conservado como proyección), §20 (importes exactos persistidos), §21 (unidades base exactas), §22 (integridad monetaria financiera) | §20 sustituye en §19 la persistencia de importes declarados por línea y `DeclareLine` |
| Decisiones vigentes por materia | §2, §3 (solo capa interna), §4, §5 (ICE específico fuera del alcance operativo, D2), §6, §7 y §8 (conservadas por D4), §9, §12, §14 a §18 | Salvo sustitución expresa por §19–§23 |
| Antecedentes | §1, capa declarada de §3 (sustituida por §19), §13 (organización por etapas) | Trazabilidad; no son contrato vigente |
| Evidencias y limitaciones | §10 (L1–L7), §11 (validación en Pruebas), limitaciones de §20 y §21; evidencia de cierre en [STATUS](../../STATUS.md#decisiones-de-cierre-vigentes) | Evidencia técnica; no es autorización tributaria ni de producción |

## 1. Contexto

El IVA de venta se calcula y redondea por línea y luego se suma; el descuento se redondea a 6 decimales antes del
impuesto; el buscador calcula sobre el neto sin redondear; Devoluciones mantiene su propia copia de la fórmula; el
XML emite el subtotal bruto, un descuento que no cuadra con la línea, la base del IRBPNR monetaria y la base del IVA
sin ICE. Resultado: totales que no coinciden con el precio comercial (p. ej. 2.80 → 2.79), desvíos acumulados
entre líneas y cabecera y fórmulas duplicadas.

## 2. Fundamento fiscal

Documentado en la ficha técnica de comprobantes electrónicos (v2.32/2.34):

- **O1** — importes con máximo 2 decimales; cantidad y precio unitario hasta 6 (§9.17).
- **O2** — Sub total = suma de los precios totales de los productos (Tabla 21, filas 1–4).
- **O3** — ICE calculado del Sub total según el porcentaje (fila 6).
- **O4** — Valor IVA: suma del Sub total IVA % y el ICE; al resultado se aplica la tarifa (fila 8). No define la
  precisión con la que entra el Sub total ni el modo de redondeo.
- **O5** — Total = Sub total + ICE + IRBPNR + IVA + propina (fila 10).
- Respaldo parcial: **O6** `precioTotalSinImpuesto` neto de descuento; **O7** base del IRBPNR en unidades.

No demostrado (se comprueba en §11): **N1** modo de redondeo (se usa `AwayFromZero`); **N2** fórmula del IVA por
línea; **N3** aplicación de la Tabla 21 a la nota de crédito; **N4** comparación del precio de la NC con la factura;
**N5** validación de cantidad × precio − descuento = precio total; **N6** validación de
valor = r2(baseImponible × tarifa). No existe una disposición explícita que prohíba calcular el impuesto sobre la
base interna exacta. La ficha regula valores declarados, no la precisión interna del motor.

## 3. Decisión: criterio Eh

> **Sustituido el 2026-12-04 por el criterio definitivo de §19** (decisión del propietario, opción B). La capa interna
> se conserva; la capa declarada de esta sección (base, bruto y descuento redondeados por línea) ya no rige.

**Capa interna (decimal exacto, sin redondeos):** bruto g = cantidad × precio; descuento d = g × % / 100; base
b = g − d; impuesto porcentual = b × tarifa / 100; impuesto específico = valor unitario × unidades base;
IVA = (b + ICE exacto) × tarifa / 100.

**Capa declarada (un solo redondeo fiscal por importe definitivo):**

| Importe | Definición |
|---|---|
| Bruto de línea | r2(g) |
| Base de línea | PT = r2(b) |
| Descuento de línea | r2(g) − PT (≥ 0; 0 sin descuento) |
| ICE / IRBPNR por código | r2(Σ importes exactos de sus líneas) |
| IVA por codigoPorcentaje | r2(Σ (b + ICE exacto) × tarifa / 100) |
| Base de IVA declarada | PT + ICE declarado de la línea |
| Sub total | Σ PT (O2) |
| Total | Sub total + Σ impuestos (O5) |

Cada impuesto consolidado se reparte a sus líneas por **mayor residuo** de los importes exactos (desempate: número
de línea): Σ líneas = cabecera por (código, codigoPorcentaje), determinista e independiente del orden de entrada.
Prohibido: redondear antes la base del IVA, redondear el descuento por separado, calcular el IVA aislado por línea.

## 4. Precisión operativa

`CompanyPrecisionPolicy` es la única fuente de precisión operativa; `FiscalPrecision` la de importes fiscales.
Cantidad, cantidad en unidad base, precio y porcentaje fuera de escala **se rechazan, nunca se redondean**
(contrato SALES-OPERATIONAL-PRECISION-01); Application pasa los dígitos a Domain. El predicado de escala es
único (`DecimalScale.Fits`), compartido por el motor, `SalesLineCommercialRules` y `SalesInvoicePayment`.

## 5. Impuestos especiales

Tarifas, códigos, valores unitarios y tipo de cálculo provienen exclusivamente del catálogo oficial
(`ISriTaxResolver` / `SriTaxCatalogEntry`); el motor no contiene constantes tributarias ni fallbacks.
`Percentage` se aplica sobre la base exacta; `Specific` = valor unitario × `QuantityInBaseUom`; `Mixed` no habilita
cálculo operativo y se rechaza. ICE entra exacto en la base del IVA; IRBPNR no.

## 6. Motor único

`SriTaxCalculator` (`ERP.Domain/Common`) concentra la aritmética tributaria con primitivas privadas únicas
(porcentaje, base del IVA, redondeo fiscal):

- `CalculateDocument(IReadOnlyList<FiscalLineInput>, FiscalOperationalScale) → FiscalDocumentResult` — cálculo de
  documento de venta (§3).
- `Compute` — contrato de Compras (registro de los valores fiscales del proveedor), sin cambios de comportamiento.
- `AllocatePending(FiscalLineBalance, cantidad) → FiscalLineBalance` — asignación del saldo pendiente de una línea
  original a una devolución (§15).

Facturación y Pedidos consumen `CalculateDocument` (etapa 2), Devoluciones `AllocatePending` (etapa 4); buscador y
Pricing consumirán `CalculateDocument` (etapa 7); desaparecen sus fórmulas propias. XML, RIDE y Contabilidad solo
leen valores persistidos. Backend es la autoridad del cálculo.

## 7. Devoluciones (control estricto)

Saldo pendiente por línea original (cantidad, descuento, base y cada impuesto por código y tarifa; el bruto es
base + descuento) = original − devoluciones autorizadas. Ningún importe de una NC supera su saldo. **Regla aprobada
e implementada (§15):** cada componente se asigna como `r2(saldo pendiente × cantidad devuelta / cantidad
pendiente)` y la cantidad pendiente completa liquida el saldo exacto, con el precio unitario original sin alterar
y sin descuentos ficticios. La alternativa de recalcular la parcial con la foto de la línea y rechazar la
liquidación que el precio no reproduce queda descartada (precio 0.333333 / 0.335 × 3 → tres NC de 1 unidad
sumarían 0.99 / 1.02 frente a 1.00 / 1.01). **Pendiente de autorización:** liquidar con precio derivado del saldo.

## 8. Documentos históricos

Los documentos autorizados no se recalculan. Las propiedades de línea leen valores persistidos: la base comercial
de la fila de IVA (`sales_invoice_detail_taxes.taxable_base`, §14), `DiscountAmount`, `VatAmount` y las filas de
impuesto; la cabecera emitida usa `Authorized*`; el RIDE sale del XML autorizado. La estructura actual basta sin
cambio de esquema (demostración en §14). **Pendiente de autorización:** columnas de foto explícitas y cualquier
operación sobre datos existentes.

## 9. Compras

`Compute` conserva su contrato (pruebas de caracterización); Compras no usa `CalculateDocument`
(`SriTaxCalculatorPurchasesBoundaryTests`).

## 10. Limitaciones matemáticas demostradas

- **L1** — la precisión interna existe solo si el precio la guarda: con `SalesUnitPriceDecimals` ≥ 4, todo PVP en
  centavos con cantidad 1 se emite exacto (IVA 15 % y 5 %); con 2 decimales la política guarda el neto redondeado
  (2.80 → 2.43 → 2.79), consecuencia de la configuración de la empresa, que este ADR no modifica.
- **L2** — el total no es lineal en la cantidad.
- **L3** — *(superada por §19)* con el criterio Eh las bases se redondeaban por línea y N líneas iguales ≠ 1 línea
  con cantidad N. Con el criterio definitivo la cabecera depende solo de las sumas exactas; las líneas equivalentes
  quedan con el mismo total salvo cuando su importe no es divisible entre ellas (difieren en una unidad).
- **L4** — el IVA de una línea puede no ser r2(base × tarifa) por el reparto (N2).
- **L5** — |valor − r2(baseImponible declarada × tarifa)| ≤ 0.01 + tarifa × Σ|PT − b|: ≤ 0.01 en casos realistas,
  0.06 en el extremo de 80 líneas de 0.104999 (N6).
- **L6** — devoluciones parciales (§7).
- **L7** — `decimal` conserva 28 dígitos significativos. Decimales internos del IVA = precio + cantidad +
  porcentaje + 6 (más 4 con ICE porcentual de tarifa con 2 decimales). Exactitud garantizada para importes de grupo inferiores a: Estándar
  (2/4/2) 10¹⁴ sin ICE y 10¹⁰ con ICE; Alta precisión (4/6/4) 10⁸ y 10⁴; escalas máximas (6/6/6) 10⁴ y 1. Por
  encima, `decimal` redondea en el dígito 28 (error absoluto < 10^(k−28), k = dígitos enteros; p. ej. < 10⁻²² para
  un millón); solo alteraría un redondeo fiscal si el valor exacto distara de un medio centavo menos que ese error.

## 11. Validación fiscal

Con el flujo normal del ERP en Pruebas: una línea de 6 decimales (2.43 / 0.37 / 2.80), canasta de 8 líneas
(4.54 / 34.84), tres tarifas, descuento, extremo de 80 líneas, ICE ad valorem y específico, IRBPNR, NC parcial y de
liquidación. Cubre N1–N6. La aceptación es evidencia técnica, no autorización tributaria.

## 12. Alternativas descartadas

Cálculo por línea vigente (acumula redondeos del IVA); D (IVA sobre la base redondeada, contra el principio
aprobado); B (suma de IVA redondeado por línea); C y E pura (descuentos negativos); agrupar líneas; tolerancias en
devoluciones; descuentos para cuadrar; modificación automática del PVP.

## 13. Etapas

1. Motor de dominio (CLOSED). 2. **Unidad secuencial autorizada:** 2A Facturación → 2B Pedidos → 2C validación
conjunta. Se reorganizó porque la factura consolidada por documento es incompatible con la conciliación DT-2 de
PEDIDOS-VENTA-V1 si el pedido sigue calculándose línea por línea; Facturación no se publica sin Pedidos. 3. (absorbida
por 2B: el cálculo del pedido; sin reabrir funcionalmente PEDIDOS-VENTA-V1). 4. Devoluciones (autorizada con corrección estructural, §15). 5. XML de factura y NC (§16).
6. RIDE y Contabilidad (§17). 7. Buscador, Pricing y frontend (§18). 8. Validación fiscal oficial.
9. Documentación. Cada etapa requiere autorización y gate del propietario.

## 14. Etapa 2: decisiones de implementación

- **Una sola fuente de cálculo.** `SalesInvoiceDetail.CalculateDocument(lines, scale)` es el único punto en que las
  líneas de venta obtienen importes: traduce las líneas al motor `SriTaxCalculator.CalculateDocument` y escribe el
  resultado. Lo usan la factura (`ReplaceLines`, `ApplyGlobalDiscount`, `RecalculateFiscalAmounts`) y el pedido
  (`SalesOrderTaxCalculator`, que calcula el pedido completo en el mismo orden de líneas que el borrador de factura
  generado desde él). Se eliminaron `RecalcDiscount`/`RecalcTaxes` de la línea, las fórmulas de ICE específico e
  IRBPNR de `SalesLineTaxResolver`, su valor de respaldo `?? 0m` y la reaplicación duplicada del catálogo en la
  emisión.
- **Configuración e importes separados.** `ApplyTaxes`/`ApplyIrbpnr` solo registran la configuración del catálogo
  (código, nombre, tipo de cálculo, tarifa: porcentaje o valor unitario); un catálogo sin valor o mixto es error de
  configuración. Toda recalculación del borrador (crear, editar, descuento global, emitir) resuelve la configuración
  vigente con el resolutor único. Una línea con configuración o descuento cambiados queda pendiente de cálculo (en
  memoria, no persistido) y `Authorize` rechaza emitirla: los importes emitidos son los del último cálculo.
- **Significado de los datos persistidos (sin cambio de esquema).** La base de toda fila de impuesto es la base
  comercial de la línea, igual que en los documentos históricos (la base declarada del IVA, base + ICE, la componen
  sus consumidores en la etapa 5). `TaxableBase` de la línea se lee de su fila de IVA; nunca se recalcula. Prueba de
  suficiencia para los históricos: las filas de impuesto de factura solo las escribía `SalesInvoiceDetail` (IVA/ICE,
  siempre con la base comercial, reescritas al congelar la línea) y el resolutor (IRBPNR); el archivo no cambió desde
  la baseline del 2026-11-01 y ninguna migración inserta filas. `DiscountAmount` conserva su significado (importe del
  descuento de la línea; en documentos nuevos es el descuento declarado, ya sin fracción de centavo) y cumple en ambos
  casos `LineSubtotalRounded = TaxableBase + DiscountAmount`. La tarifa (`rate`) de una fila de impuesto específico
  es su valor unitario de catálogo, como ya lo era en IRBPNR.
- **`AuthorizedTotalTax`** conserva su significado persistido: IVA + ICE; el IRBPNR se informa aparte
  (`TotalIrbpnr`) e integra `GrandTotal`, igual que la Tabla 21 lo declara en su propio campo. Cambiarlo daría
  significados distintos al mismo campo en documentos nuevos e históricos.
- **Defecto corregido:** el IRBPNR porcentual no se recalculaba tras un descuento global; ahora lo recalcula el
  documento.
- **Pedidos existentes:** sus importes persistidos no se recalculan; al facturarlos, la vista previa calcula el
  documento con el motor común y DT-2 exige confirmar cualquier diferencia, sin excepciones.

## 15. Devoluciones: corrección estructural y regla única de asignación (2026-12-01)

**Antecedente (2026-11-30):** la base de la línea devuelta no se persistía (`r2(Quantity × UnitPrice −
DiscountAmount)` derivada), lo que hacía imposible el control acumulado sin alterar el precio o declarar descuentos
inexistentes: precio 0.333333 × 3 → tres devoluciones de 1 u sumaban 0.99 (base original 1.00); 0.335 × 3 → 1.02
(original 1.01). Con la factura Eh, la devolución total de dos líneas de 0.10 daba IVA 0.04 (facturado 0.03) y la de
2.4348, 2.79 (facturado 2.80). El propietario autorizó la corrección estructural el 2026-11-30.

**Modelo de persistencia** (baseline única `20261101012214_InitialProductionBaseline`, sin migración incremental):

| Concepto | Ubicación | Significado |
|---|---|---|
| Base comercial de la línea | `sales_return_details.taxable_base` numeric(18,2) (**nueva**) | Precio total sin impuestos neto de descuento, asignado del saldo; importe fiscal definitivo |
| Descuento | `sales_return_details.discount_amount` (sin cambio) | Importe de descuento asignado del saldo |
| Importe tributario | `sales_return_detail_taxes.tax_amount` (sin cambio) | Importe por impuesto (código y tarifa heredados de la línea original) |
| Base tributaria por impuesto | No se persiste | Se compone de valores persistidos: IVA = base + ICE; ICE/IRBPNR porcentual = base; específico = unidades base |
| Bruto y total de la línea | No se persisten | Bruto = base + descuento; total = base + Σ impuestos |

La base se ubica en la línea y no en las filas de impuesto: es un atributo único de la línea (no hay una base
distinta por impuesto que asignar) y repetirla por fila duplicaría el dato con un nombre (`taxable_base` de fila)
cuyo significado en factura es la base comercial y no la base tributaria del IVA. `vat_amount` sigue siendo el espejo
existente de la fila de IVA.

**Regla única** (`SriTaxCalculator.AllocatePending`, consumida solo por `SalesReturnDetail.Allocate`):

- Saldo pendiente = importes definitivos persistidos de la línea de factura (`SalesInvoiceDetail.FiscalBalance`:
  cantidad, descuento, base de su fila de IVA e impuestos por código y tarifa) − devoluciones `Authorized`
  (`ISalesReturnRepository.GetReturnedBalanceByInvoiceDetailAsync`) − líneas previas del mismo documento sobre esa
  línea original. Nunca se recalcula la factura ni se consulta el catálogo vigente.
- Componente asignado = `r2(saldo × cantidad devuelta / cantidad pendiente)` (AwayFromZero); cantidad pendiente
  completa ⇒ saldo exacto. Cantidad superior a la pendiente, impuesto ausente en el original o lo aplicado mayor que
  lo original se rechazan; un componente asignado mayor que su saldo (solo posible con saldos históricos fuera de la
  retícula de centavo, p. ej. descuento de 6 decimales) se rechaza y se liquida devolviendo la cantidad pendiente.
- Precio unitario, porcentaje de descuento, códigos, tarifas y presentación se heredan sin cambios.
- **Concurrencia:** al autorizar, bajo el lock de la factura, cada línea se compara componente a componente con la
  asignación del saldo vigente; si otra devolución se autorizó entretanto, se rechaza sin efectos («el saldo
  pendiente de la factura cambió»). Una devolución cancelada (solo posible en borrador) nunca consumió saldo.
- **Defecto previo corregido:** `SalesReturnRepository.GetByIdAsync`/`GetPagedAsync` no cargaban las filas de
  impuesto de las líneas; un borrador persistido se autorizaba sin ICE/IRBPNR en su total.
- Eliminadas: la fórmula propia de descuento e IVA de `SalesReturnDetail.Create`, el prorrateo `fracción × importe`
  de ICE específico e IRBPNR y su helper `Round2` en `SalesReturnDraftUseCases`, `ReplaceTaxes`,
  `SyncVatIntoCollection`, `UpsertTaxRow` y la consulta de solo cantidad `GetReturnedQuantityByInvoiceDetailAsync`.

**Resultados:** 0.333333 × 3 → 0.33 / 0.34 / 0.33 = 1.00; 0.335 × 3 → 0.34 / 0.34 / 0.33 = 1.01; devolución total
de dos líneas de 0.10 → IVA 0.03; de 2.4348 → 2.43 + 0.37 = 2.80. **Diferencia documentada (N5):** una NC parcial
puede declarar una base que difiere en un centavo de `r2(cantidad × precio) − descuento` (segunda devolución de
0.333333: 0.34 frente a 0.33); el bruto declarado es base + descuento asignados. Su aceptación por el SRI queda en la
validación fiscal oficial (§11), junto con N3/N4. El XML de la NC (etapa 5) no se modificó: lee `TaxableBase` y
`LineSubtotal` de la línea devuelta, ahora persistidos/asignados.

## 16. Etapa 5: XML de Factura y Nota de Crédito (2026-12-01)

El XML declara los importes persistidos; el generador no calcula. Defectos corregidos desde su origen:

| Defecto | Antes | Ahora (fuente) |
|---|---|---|
| RC-06 `precioTotalSinImpuesto` | cantidad × precio bruto, sin redondear | Base comercial persistida (`TaxableBase`) |
| RC-06 `totalSinImpuestos` | Subtotal bruto | Σ precio total sin impuestos (`TotalWithoutTaxes` = Subtotal − Descuento) |
| RC-07 `descuento` | Coherente solo por coincidencia con el bruto sin redondear | Descuento persistido; en factura r2(cantidad × precio) − descuento = precio total |
| RC-13 base del IRBPNR | Base comercial monetaria | Unidades base de la línea (`QuantityInBaseUom`, O7) |
| RC-14 base del IVA con ICE | Base comercial sin ICE | Base + ICE de la línea (O4) |

**Mapeo definitivo** (factura 01 y NC 04): `cantidad`/`precioUnitario` = cantidad y precio originales (6 decimales);
`descuento` = descuento persistido; `precioTotalSinImpuesto` = base persistida; `impuesto/tarifa` = tarifa o valor
unitario persistido; `impuesto/baseImponible` = base declarada del impuesto; `impuesto/valor` = importe asignado
persistido; `totalImpuesto` = Σ por (código, codigoPorcentaje) de lo declarado en el detalle; `totalSinImpuestos` =
Σ precio total; `totalDescuento` = Σ descuentos (factura); `importeTotal`/`valorModificacion` = total persistido
(`Authorized*`), igual a totalSinImpuestos + Σ valores.

**Fuente única:** la base declarada por impuesto es una sola regla privada del motor (`DeclaredBase`) que usan tanto
`CalculateDocument` como `SriTaxCalculator.DeclareLine` (declaración desde valores persistidos de
`SalesInvoiceDetail`/`SalesReturnDetail.DeclaredFiscalLine`); el resumen es `SriTaxCalculator.Summarize`, también
usado por `CalculateDocument`. `SalesElectronicDocumentProjection` es la única proyección para ambos proveedores y
verifica el cuadre exacto detalle ↔ resumen ↔ total (una diferencia es violación de invariante). Eliminados de los
proveedores: la base comercial copiada a todo impuesto, el agrupado propio del resumen, los totales armados por
separado y el `?? 0m` de la tarifa (una tarifa nula es invariante). Un importe con más de 2 decimales (p. ej.
descuento histórico de 6 decimales) no es declarable: el comprobante se rechaza con mensaje, nunca se redondea.

**Históricos:** los XML ya autorizados se conservan almacenados y no se regeneran. Un documento cuyo XML se
regenerara declara sus importes persistidos tal cual (p. ej. IVA por línea 0.02 + 0.02 = 0.04 del cálculo
anterior). Una retransmisión corregida (R12 B) de un documento rechazado emitido con el mapeo anterior cambiaría
campos protegidos (`precioTotalSinImpuesto`, `totalSinImpuestos`) y el comparador la bloquea: no es la misma
operación.

**Pendiente de validación fiscal (§11):** N3–N6; la base declarada del ICE específico (se mantiene la base
comercial; la ficha no la define); la NC parcial con base asignada distinta de r2(cantidad × precio) − descuento
(N5). XSD superado ≠ aceptación del SRI.

## 17. Etapa 6: RIDE y Contabilidad (2026-12-01)

**6A RIDE.** La fuente del RIDE de 01/04 es el XML autorizado (o el firmado previo a la autorización, mismo contrato):
`InvoiceRideXmlParser`/`CreditNoteRideXmlParser` leen los importes declarados y el renderer solo los presenta. Defectos
corregidos: (1) el RIDE de NC mostraba `TOTAL DESCUENTO` 0.00 fijo aunque sus líneas declararan descuento — ahora es
la suma de los descuentos declarados por el propio XML (el esquema de NC no tiene `totalDescuento`); (2) las filas
`SUBTOTAL {tarifa}%`/`IVA {tarifa}%` volvían a sumar el detalle — ahora muestran la base y el valor del IVA
consolidados del `totalConImpuestos` declarado, agrupados por la tarifa que las líneas declaran para cada
`codigoPorcentaje`; la base mostrada es la declarada (con ICE cuando lo hay, RC-14). Versión del renderer
`declared-totals-4` (invalida la caché de PDFs; los almacenados se conservan). Golden tests sin cambios de salida. La
tirilla previa a la autorización (`GetSalesReceiptPrintPayload`) ya usaba los importes persistidos.

**6B Contabilidad.** Sin cambios de código contable: `SalesInvoiceAuthorizedPostingTranslator` y
`SalesReturnAuthorizedPostingTranslator` registran los importes oficiales del evento (Subtotal bruto, Descuento, IVA,
ICE, IRBPNR, contado/CxC o reembolso) con las reglas oficiales de `AccountingBootstrapStep`; no recalculan impuestos.
Su redondeo a numeric(18,2) de Subtotal y Descuento es un no-op en documentos Eh y solo actúa sobre descuentos
históricos de 6 decimales, conservando exacta su diferencia (Σ bases). **RC-08** (subtotal de la devolución =
cantidad × precio sin redondear, que podía descuadrar el asiento) quedó corregido en su origen en la etapa 4
(`SalesReturnDetail.LineSubtotal` = base + descuento asignados). Anticipos, CxC, Caja y costo de ventas consumen el
total o las cantidades, no los cálculos fiscales: sin cambios.

**Pendientes que se conservan:** validación fiscal N3–N6; base del ICE específico; diferencia de un centavo en NC
parciales (N5); NC que liquide un descuento histórico de 6 decimales no declarable; retransmisión corregida de
documentos históricos rechazados bloqueada por el comparador.

## 18. Etapa 7: Productos, Pricing, buscador y frontend (2026-12-01)

**Fuente única por pantalla (el cliente no calcula importes fiscales):**

| Pantalla | Fuente |
|---|---|
| Productos (`PricingTab`, editor rápido de ítems) y alta de productos desde la recepción de Compras | `POST /api/v1/items/sale-price-quote` → `SalesUnitPriceQuoter` |
| Buscador de artículos | `SalesUnitPriceQuoter` dentro de `GET /api/v1/sales/item-search` |
| Facturación en edición | `POST /api/v1/sales/calculate` (`CalculateSalesInvoiceQuery`: `SalesLineBuilder` del borrador + `CalculateDocument`) |
| Pedidos en edición | `POST /api/v1/sales/orders/calculate` (sin cambios) |
| Devoluciones, factura y pedido consultados | Importes persistidos |

`SalesUnitPriceQuoter` arma una línea de factura transitoria de una unidad (unidad base, sin descuento), le aplica el
resolutor oficial (`SalesLineTaxResolver`: IVA del ítem e ICE/IRBPNR según ítem y responsabilidad de la empresa) y
la calcula con el motor del documento: es exactamente el resultado de la factura para esa unidad. La conversión
inversa (precio final objetivo → precio sin impuestos) es `SriTaxCalculator.QuoteUnitPriceForTotal`: inverso de la
capa interna exacta (lineal en el precio), un solo redondeo a la escala de precio de la política y cálculo oficial
del resultado; si no reproduce el objetivo, `Representable = false` y la pantalla lo informa (p. ej. 2.80 con precio
a 2 decimales → 2.43 y 2.79, L1). Nunca se ajusta el precio ni se persiste un segundo precio.

**Contrato de cotización (2026-12-03):** una solicitud lleva de 1 a 200 líneas
`{vatCode, iceCode?, irbpnrCode?, unitPrice | targetTotal}` (exactamente uno de los dos) y devuelve una cotización por
línea, en el mismo orden: `unitPrice`, `taxableBase`, `vatAmount`, `iceAmount`, `irbpnrAmount`, `totalTax` (del motor;
el cliente no suma impuestos), `total`, `representable` y los códigos ICE/IRBPNR aplicados. Representa la
configuración tributaria **que se está editando** (IVA, ICE e IRBPNR del formulario, aún sin guardar), con la misma
decisión de la factura: un impuesto especial se aplica solo si la empresa es responsable de él en ventas
(`SalesItemSpecialTaxCodes`, regla única para el ítem guardado y para la configuración en edición). Es por unidad base
(`BaseSalePrice`, cantidad 1, factor 1): las presentaciones multiplican después en el documento. Configuración
incompleta (IVA vacío o inexistente; ICE/IRBPNR inexistente, inactivo, mixto o sin su porcentaje/valor unitario) →
error, nunca un precio final ni un impuesto en cero. Solo lectura: no persiste nada (prueba de API con huella de
inventario, cartera, caja, contabilidad, comprobantes, secuenciales y pedidos); exige `ItemsView` (calcular factura:
`SalesView`) y valida el contrato.

**Inverso con precios vecinos:** si el inverso redondeado no reproduce el objetivo, `QuoteUnitPriceForTotal` busca con
el propio motor (el total oficial es monótono en el precio) el precio de la escala más cercano que lo reproduzca, por
bisección dentro de un margen de 0.05 de total; solo si ninguno lo reproduce informa `Representable = false`. Pruebas:
IVA 15 % a 3 decimales (0.27 → 0.234), ICE 10 % (0.07 → 0.05), ICE específico 0.0333 (0.09 → 0.05); no alcanzables
con IRBPNR 0.02 (0.06) e ICE 75 % (0.07), verificando que ningún precio vecino produce el objetivo.

**Fórmulas duplicadas eliminadas:** `netFromGross`/`grossFromNet` en Productos (`PricingTab`, `ItemEditorForm`);
`SriTaxCalculator.Compute` (contrato de Compras) en el buscador, que además ignoraba ICE específico e IRBPNR;
`calcFiscalLine`, `calcSummary`, `calcLineTax`, `lineNet`, `lineGross` y `lineDiscountAmt` en Facturación y el mapa de
tarifas de ICE que solo los alimentaba. Se conservan los helpers comerciales (precio facturado tras descuento,
inversión del descuento) y de presentación.

**Edición fluida sin resultados obsoletos:** un único hook `useServerCalculation` (pausa de edición, sin solicitudes
repetidas para la misma entrada y descarte de respuestas fuera de orden) lo usan Productos, Facturación y Pedidos.
Mientras no hay un resultado vigente los importes se muestran vacíos, el cobro queda sin total y Emitir se bloquea
(«Calculando los importes de la factura…» o el error del servidor). En consulta se muestran los importes
persistidos. El PVP unitario no multiplicado por la cantidad: el total de varias líneas es el del documento (dos
líneas de 0.10 → 0.23, no 0.24).

**Compras — alta de productos desde la recepción:** el PVP final de cada fila que crea producto se cotiza en una sola
solicitud (`targetTotal`, producto nuevo); el `BaseSalePrice` que se envía es el `unitPrice` cotizado y el PVP que se
muestra es el `total` oficial. El margen sugerido da el precio sin impuestos (fórmula comercial de `lib/margin`, un solo
redondeo a la precisión de precios) y el PVP final lo calcula el servidor. Sin cotización vigente (calculando o error)
no hay precio que mostrar ni enviar y «Aplicar» queda bloqueado; el error del servidor se muestra. `netFromGross`,
`grossFromNet` y `salePriceFromGross` se eliminaron. No cambian el cálculo de impuestos de la factura de proveedor,
importes, retenciones, costos, inventario ni contabilidad de Compras (`purchaseCalc` es la regla propia de Compras,
§9).

**Configuración tributaria de productos (corrección definitiva, 2026-12-03; autorizada sobre Items / ADR-032):**
causa raíz demostrada: crear/editar un ítem (formulario, editor rápido, alta desde Compras) escribía el «Código ICE» en
`ItemTaxConfig.ExciseTaxCode`, mientras todos los lectores (DTO del ítem, Compras, Ventas, buscador, cotización) leen
`Item.SpecialTaxConfigurations`; el ICE guardado se perdía y el IRBPNR no era configurable. Fuente única: la escritura
también va a `ItemSpecialTaxConfiguration` (`CreateItem`/`UpdateItem` con `ExciseTaxCode` = ICE e `IrbpnrCode`), validada
contra el catálogo SRI oficial con la misma regla de operabilidad que aplica la venta
(`SriTaxCatalogEntryRules.OperationalError`, compartida). `ReplaceSpecialTaxConfigurations` reconfigura la fila
existente, desactiva la que se quita y crea la que falta (una fila por impuesto por el índice único; nunca se borra).
`ItemTaxConfig` es solo IVA: la columna heredada `excise_tax_code` se eliminó de la baseline única, del Designer, del
snapshot y del mapeo EF (autorizado 2026-12-04; ninguna base local tenía valores; sin cambios pendientes del modelo).
La responsabilidad de la empresa (`CompanySpecialTaxResponsibility`) se administra desde Datos de la empresa →
Fiscal/Tributario (`GET/PUT /companies/profile/special-tax-responsibilities`, `erp.companies.update`, auditada en
`ConfigurationChangeLog`); ninguna empresa es responsable por defecto y un cambio afecta solo a operaciones nuevas.
Catálogo (revisado 2026-12-04): sin defectos demostrados; las ICE específicas seleccionables requieren una base física
por producto (estructural, pendiente) y se rechazan en la configuración del ítem; IRBPNR 0,02 por botella verificado
en fuente oficial ([architecture.md § ICE](../architecture/architecture.md#ice-definición-oficial-y-corrección-de-referencias)).
Los catálogos `GET /catalog/sri-ice-rates` y `/sri-irbpnr-rates` informan `saleOperationalError` con esa misma regla
(null = operable): los selectores de Productos y del editor rápido lo muestran y no permiten elegir una tarifa no
operable en una configuración nueva; la configuración ya guardada del producto se conserva y se muestra aunque no sea
operable o ya no esté activa (histórica), y el backend la acepta solo si no cambia. Al crear un producto desde Compras,
un ICE del XML no operable en venta (p. ej. específico por cigarrillo) se conserva en la compra con su importe y no se
configura como impuesto de venta del producto. Alcance futuro (ICE específicos con base física y mixtos):
[ROADMAP](../roadmap.md#ampliaciones-trasladadas-desde-la-cola-v1).
**Comportamiento superado:** el registro anterior de Pedidos en [STATUS](../../STATUS.md) («los códigos de ICE
específico sin valor unitario en el catálogo calculan 0.00») describe un comportamiento ya reemplazado: un ICE sin su
porcentaje o valor unitario se rechaza siempre, tanto al configurar el producto como al calcular la venta
(`SriTaxCatalogEntryRules`); nunca se calcula como 0.00. La UI usa un componente único `SpecialTaxFields` (ICE e
IRBPNR desde `GET /catalog/sri-ice-rates` y el nuevo `GET /catalog/sri-irbpnr-rates`) en Impuestos y en el editor
rápido, que precarga y reenvía la configuración existente. Pruebas sobre PostgreSQL: alta por la API de Ítems con ICE
150 % e IRBPNR, con la responsabilidad de la empresa configurada por su endpoint oficial → recuperación → cotización →
buscador → cálculo → pedido → factura (2.90); edición a ICE 10 % (3054) sin IRBPNR → nueva factura 2.53 a precio 2.00 y
la emitida conserva 2.90; un ítem sin impuestos los gana al editarlo; retirar la responsabilidad de IRBPNR → nueva
factura 2.88; alta desde Compras con ICE del XML; rechazo de ICE mixto, ICE específico sin base física e IRBPNR
inexistente; permisos, validación y auditoría de la responsabilidad. El desglose por tarifa de una factura consultada agrupa las asignaciones persistidas de sus
líneas, que por construcción (resto mayor, §14) suman el impuesto consolidado; no recalcula.

## 19. Criterio definitivo: precisión exacta y reparto conjunto (2026-12-04)

**Decisión del propietario (opción B):** sustituye la capa declarada de §3. Una sola fórmula, un solo motor
(`SriTaxCalculator.CalculateDocument`); no se conserva el criterio anterior como alternativa.

**Capa exacta (decimal, sin redondeos intermedios):** bruto = precio × cantidad; descuento = bruto × % / 100;
base = bruto − descuento; ICE según su modalidad (porcentual sobre la base, específico = valor unitario × unidades
base); IVA = (base + ICE) × tarifa / 100; IRBPNR según su base (unidades); total = base + ICE + IVA + IRBPNR. Los
acumulados del documento son sumas de estos exactos. `CompanyPrecisionPolicy` solo valida la escala de los datos de
entrada; `FiscalPrecision` la del importe monetario final.

**Importes del documento (un único redondeo fiscal de una suma exacta):**

| Importe | Definición |
|---|---|
| Base por celda tributaria (misma tarifa de IVA, ICE e IRBPNR) | r2(Σ bases exactas) |
| Bruto por celda | r2(Σ brutos exactos) |
| Descuento por celda | bruto declarado − base declarada (el bruto implícito es siempre el redondeo de cantidad × precio) |
| Cada impuesto por (código, codigoPorcentaje) | r2(Σ importes exactos) |
| Sub total | Σ bases declaradas (O2) |
| Total | Sub total + Σ impuestos (O5) |

**Detalle por línea (etapa final del cálculo monetario, `BalanceLineTotals`):** cada componente de la línea (base,
ICE, IVA, IRBPNR) es su exacto redondeado hacia abajo o hacia arriba al centavo y cada columna suma exactamente su
importe del documento. Se parte del mayor residuo de cada columna y se trasladan unidades entre líneas, sin alterar
ninguna columna, mientras acerquen los totales de línea a sus totales exactos (reduce estrictamente
Σ (total declarado − total exacto)²; termina siempre; determinista por número de línea y orden de columnas). El
descuento se reparte por mayor residuo de los descuentos exactos: una línea sin descuento nunca lo recibe. Bruto de
línea = base + descuento (`DeclareLine`). El XML, el RIDE y la contabilidad no cambian: leen los importes persistidos.

**Resultados (2.4348, IVA 15 %):** 1 → 2.80; 1 + 1 → 2.80 y 2.80 (bases 2.43/2.44, IVA 0.37/0.36), total 5.60;
2 → 5.60; 3 y 2 + 1 → 8.40; 4, 2 + 1 + 1 y 1 + 3 → 11.20; 5 y 2 + 2 + 1 → 14.00; 10 → 28.00.

**Garantías (barrido de 12.320 escenarios, `SriTaxCalculatorDocumentRuleTests`):** cabecera independiente del reparto;
cuadre exacto línea ↔ cabecera; cada componente a menos de 0.01 de su exacto; |total de línea − exacto| < 0.014 y
|total del documento − exacto| < 0.014; líneas equivalentes con el mismo total en 4.418 grupos y a una unidad en
3.422, siempre que su importe no sea divisible entre ellas; 80 líneas de 0.104999 → 8.40 / 1.26 (antes 8.00 / 1.26).

**Limitaciones:** (1) el total no es lineal en la cantidad (0.105 → 0.13 por unidad, 0.24 por dos) y un PVP ya
redondeado multiplicado por la cantidad no reproduce siempre el total; (2) una línea puede declarar una base,
descuento o impuesto que no es el redondeo más cercano de su exacto (difiere menos de 0.01) y su IVA puede diferir en
0.01 de r2((base + ICE) × tarifa): su aceptación por el SRI (N5/N6) se comprueba en la etapa 8 con los casos de esta
regla; (3) los documentos emitidos con el criterio anterior conservan sus importes (no se recalculan).

## 20. Arquitectura de precisión corregida: importes exactos persistidos (2026-12-04)

**Decisión del propietario:** corregir la precisión desde su origen. Sustituye en §19 la persistencia de importes
declarados por línea y la declaración desde valores persistidos (`DeclareLine`); el criterio monetario de §19 se
conserva como proyección hasta que se resuelva la conciliación (abajo).

**Autoridad única.** `SriTaxCalculator.CalculateLine` aplica la fórmula oficial en decimal exacto; las líneas de
factura y de pedido persisten esos importes exactos (descuento, base e impuestos por código y tarifa). Los importes
declarados (cabecera, XML, RIDE, recibo, contabilidad, CxC) son la proyección `SriTaxCalculator.DeclareDocument` de
las líneas exactas persistidas (`SalesInvoice.FiscalDocument()`, numeradas por `SortOrder`): función determinista que
reproduce lo autorizado (`Authorized*` lo congela) y que declara tal cual las líneas cuyos importes ya son centavos
(documentos anteriores: no se recalculan). No existen dos autoridades: lo declarado se deriva siempre de lo exacto.

**Capacidad exacta (`FiscalPrecision`).** `ExactAmount` = 20 decimales y `ExactAmountDigits` = 28 dígitos
(los que `decimal` representa siempre sin pérdida), es decir importes menores que `ExactAmountLimit` = 10⁸. Cada
producto exige Σ decimales significativos de sus operandos ≤ 20 (`DecimalScale.Decimals`) y cada resultado y suma
parcial del documento debe caber en la capacidad: lo que no cabe se rechaza (`DomainRuleViolationException`), nunca
se redondea. Persistencia: `numeric(28,20)`, que almacena y devuelve todo importe admitido sin pérdida.

**Política (`PrecisionPolicyDefinitions.MaxSalesExactInputDecimals` = 14).** El IVA exacto de una línea tiene a lo
sumo precio + cantidad + porcentaje + 2 (descuento) + 2 (tarifa de IVA del catálogo, `FiscalPrecision.Percentage`) + 2
decimales: la política rechaza combinaciones con precio de venta + cantidad + porcentaje > 14 (entidad y CHECK
`ck_company_precision_policy_sales_exact_capacity`). Los perfiles Estándar (8) y Alta precisión (14) cumplen. Una
tarifa porcentual de ICE/IRBPNR con decimales que exceda la capacidad en una línea concreta se rechaza en esa línea.

**Persistencia (baseline única).** `numeric(28,20)`: `sales_invoice_details.discount_amount`, `vat_amount`;
`sales_invoice_detail_taxes.taxable_base`, `tax_amount`; `sales_order_lines.discount_amount`, `taxable_base`,
`tax_inclusive_total`; `sales_order_line_taxes.taxable_base`, `tax_amount`. Los importes monetarios de cabecera
(`authorized_*`), del historial del pedido (`sales_order_audits.total_amount`, total declarado), pagos, CxC y
asientos siguen en `numeric(18,2)`.

**Devoluciones.** Una Nota de Crédito reembolsa importes ya declarados: la línea devuelta recibe la parte del saldo
declarado pendiente de la línea original (`SalesInvoice.DeclaredBalance`, proyección de la factura;
`SriTaxCalculator.AllocatePending`, §15) y sus columnas siguen siendo monetarias. Asignarle importes exactos
independientes rompería la coherencia: tres devoluciones de 1 × 0.335 declararían 0.34 + 0.34 + 0.34 = 1.02 frente a
1.01 declarado en la factura (reembolso mayor que lo cobrado).

**Pedidos.** Sus líneas persisten los importes exactos (`SalesOrderLineAmounts` incluye las unidades base); los
totales, la vista previa y la huella DT-2 son la misma proyección declarada que la factura (`SalesOrderTotals.From`):
pedido, vista previa y factura muestran el mismo documento consolidado (etapa 2B).

**Presentación de líneas (decisión del propietario, 2026-12-04).** Los detalles de cálculo comercial de Facturación y
Pedidos (DTO de línea de factura y pedido, `POST /sales/calculate` y el cálculo del pedido) exponen los importes
exactos de cada línea, no los redistribuidos de la proyección declarada: dos líneas de 2.4348 con IVA 15 % muestran
0.36522 cada una y el documento declara 5.60; dos de 0.4348 muestran 0.06522 y declaran 1.00. El frontend los
presenta con la semántica oficial `exactAmount` (escala máxima `ExactAmountDecimals` publicada en
`EffectivePrecisionPolicyDto`, mínimo monetario, sin redondeo a 2 decimales ni relleno). Los totales monetarios, el
recibo, el RIDE, el XML, la contabilidad, la CxC y las devoluciones conservan la proyección declarada.

**Eliminado:** `DeclareLine`, `SalesInvoiceDetail.LineSubtotalRounded` y `SalesInvoiceDetail.FiscalBalance` (saldo
devolvible desde lo persistido; ahora `SalesInvoice.DeclaredBalance`).

**Evidencia.** `SriTaxCalculatorExactPrecisionTests`: 20.000 líneas aleatorias contra un oráculo de enteros
arbitrarios (`BigInteger`): todo resultado devuelto es exactamente el valor matemático; solo se rechaza lo que no cabe
o no admite la política. Máximo admitido (precio 6, cantidad 6, descuento 2, IVA de 2 decimales): IVA exacto de 20
decimales. Barrido de 12.320 escenarios: la capa exacta es la fórmula oficial con igualdad estricta y persistir y
releer las líneas reproduce el mismo resultado exacto y declarado. 2.4348 → base 2.4348, IVA 0.36522, total 2.80002;
dos líneas → 4.8696 / 0.73044 / 5.60004; 0.105 → 0.105 / 0.01575 / 0.12075; 2 × 0.105 → 0.2415 (declarado 0.24).

**Pendiente:** (1) conciliación entre el total declarado y el redondeo del total exacto (2.900 de 12.320 escenarios
difieren en un centavo; p. ej. 0.105 declara 0.13 frente a 0.12): requiere una decisión tributaria; (2) ~~las unidades
base se redondean al aplicar el factor de conversión~~ — resuelto en §21; (3) ~~una base ya migrada (p. ej. `erp_zh_dev`)
no recibe el cambio de tipos de la baseline sin recrearse~~ — resuelto para `erp_zh_dev`: reconstruida por el
propietario el 2026-12-04 y verificada en solo lectura el 2026-12-06 contra la baseline de esa fecha (0
diferencias reales de columnas, tipos y nulabilidad; importes `numeric(28,20)` y cantidades base `numeric(28,16)`).
Decisión definitiva del propietario: se conserva, no requiere reconstrucción ([STATUS](../../STATUS.md)). Cualquier otra
base ya migrada sigue requiriendo recrearse con autorización expresa.

**Consolidación de precisión (2026-12-04).**
- *Transporte:* los importes exactos de línea (DTO de línea de factura y pedido, cálculo en pantalla) viajan como
  `ExactDecimal` (texto decimal canónico); el frontend los tipa `DecimalText` y los formatea con Decimal.js sin
  convertirlos a `number`. La factura publica `TotalWithoutTaxes` y `TaxSummary` declarados; el cliente dejó de
  recomponer el desglose de IVA sumando líneas (con líneas exactas daba, p. ej., 0.73044 frente a 0.73 declarado).
- *Configuración:* el límite conjunto precio + cantidad + porcentaje tiene una sola definición
  (`PrecisionPolicyDefinitions.SalesExactCapacity`) de la que derivan la validación de la entidad, el CHECK de base de
  datos y la metadata pública (`combinedLimits`); la pantalla lo muestra y lo valida sin redefinirlo, e informa las
  precisiones internas (exacta de ventas, monetaria, impuestos declarados, porcentajes fiscales, contable) desde sus
  campos publicados.
- *Limpieza:* retiradas las excepciones de precisión sin ocurrencias (`SalesReturnDetail` fiscal-default) y el
  redondeo de cuota con literal `2` de `SalesInvoice` (ahora `FiscalPrecision.TaxAmount`).
- *Cuadre exacto (decisión del propietario, 2026-12-04):* sobre PostgreSQL se demostró que una diferencia admitida por
  la tolerancia en una venta de contado dejaba 0.01 de CxC contable sin `SalesReceivable` (pago menor) o una venta
  autorizada sin asiento por descuadre (pago mayor, «Débitos (100,01) distintos de Créditos (100,00)»). Se eliminaron la
  constante `SalesSettlementPolicy.Tolerance` (0.02) y el parámetro/valor alternativo de `SalesInvoice.Authorize`:
  cobros aplicados + crédito deben igualar exactamente el total declarado, se valida antes de congelar líneas o fijar
  `Authorized*` (una autorización rechazada no deja estado parcial) y `SalesSettlementResult.IsFullyCovered` es saldo
  pendiente = 0. Toda venta autorizada produce su asiento balanceado (Caja = cobrado, CxC = `SalesReceivable` del
  método Crédito). `CompanyPrecisionPolicy.SettlementToleranceAmount` es la única tolerancia y solo es un margen
  informativo de la pantalla de cobro (describe una diferencia pequeña como de redondeo, sin habilitar Emitir); el
  efectivo recibido se compara exacto (faltante o vuelto). Sin cuentas compensatorias ni ajustes automáticos.
- *Unidades base:* `QuantityInBaseUom = r(cantidad × factor, QuantityDecimals)` en `SalesInvoiceDetail.Create`,
  `SalesReturnDetail.Create` y `PurchaseInvoiceDetail` (el pedido recibe el valor ya calculado). Con factores
  fraccionarios se pierde precisión: 1.5 × 0.333333 = 0.4999995 → 0.5000 (4 decimales); un ICE específico de 0.16 por
  unidad base declara 0.08 frente al exacto 0.07999992. Consumidores: Kardex y existencias (movimientos de venta,
  devolución y compra), base de ICE e IRBPNR específicos y unidades base de devoluciones. Resuelto en §21.

## 21. Unidades base exactas: autoridad única de conversión (2026-12-04)

**Decisión del propietario (2026-12-04):** la precisión de la cantidad capturada no es la del resultado derivado
cantidad × factor; la conversión se centraliza en una autoridad de Domain, sin redondeos prematuros, y las columnas de
cantidades base se corrigen en la baseline única. Sin migraciones incrementales; `erp_zh_dev` no se modifica.

**Autoridad.** `BaseUnitQuantity.FromPresentation(cantidad, factor)` es la única fórmula: el producto exacto, nunca
redondeado. Escala `BaseUnitQuantity.Decimals` = máximo de `quantityDecimals` (6) + máximo de
`conversionFactorDecimals` (10) = 16, derivada de `PrecisionPolicyDefinitions` (no es un parámetro nuevo); cota
|valor| < 10¹². Con ambas, el producto tiene a lo sumo 28 dígitos significativos y `decimal` (96 bits, < 7.9·10²⁸)
lo calcula sin pérdida; fuera de ellas se rechaza (más de 16 decimales o ≥ 10¹²). PostgreSQL `numeric` no impone
límite práctico: el límite real es `decimal` de .NET, por eso la columna es `numeric(28,16)` (12 dígitos enteros,
16 decimales) y no una escala mayor. `CompletePresentations` es la conversión inversa (presentaciones completas hacia
abajo a `quantityDecimals`, usada por la existencia del pedido). Productores: `SalesInvoiceDetail`, `SalesOrderLine`,
`SalesReturnDetail`, `PurchaseInvoiceDetail`, `StockAdjustmentLine`; consumidores de Application que antes recalculaban
(devolución de compra, líneas devolvibles, vista previa del borrador de compra, existencia del pedido) usan la misma
autoridad.

**Factor.** Se valida contra `conversionFactorDecimals` al configurar la presentación (nueva o con cantidad base
modificada; `ReplaceItemPackagingLevels`) y se rechaza, nunca se redondea. Un factor ya guardado conserva su valor
aunque la política cambie: la conversión sigue siendo exacta con él. Se eliminaron los nueve redondeos del factor en
documentos (borrador de compra ×3, origen XML de compra, borrador de venta, pedido, existencia del pedido, ajuste de
inventario) y sus mensajes «no es representable».

**Columnas** (`numeric(20,6)` → `numeric(28,16)`, `BaseUnitQuantity.ColumnType`): `quantity_in_base_uom` de factura,
pedido, devolución de venta, compra y ajuste; `current_stocks.quantity`/`reserved_quantity`;
`stock_movements.quantity`/`previous_quantity`/`result_quantity`; `sale_cost_obligations` y `sale_cost_allocations`
(cantidades); `stock_adjustment_lines.current_stock_before/after`. Baseline, Designer y snapshot consistentes
(`has-pending-model-changes`: sin cambios). Ampliar la escala no altera valores existentes; los históricos no se
recalculan. `lots` (sin consumidores) y las cantidades capturadas conservan `numeric(20,6)`.

**Devoluciones.** La multiplicación exacta es lineal: Σ (cantidad devuelta × factor) = cantidad vendida × factor. Las
devoluciones completas o la suma de parciales restituyen exactamente las unidades base originales (antes: venta de 3 ×
0.333333 = 1.0000 con 4 decimales y tres devoluciones de 1 = 0.9999). Se eliminó la rama «devolución total = valor
guardado» de la devolución de compra; la devolución de venta valida la escala de la cantidad capturada contra
`quantityDecimals` (antes la ocultaba el redondeo).

**Impuestos específicos y motor.** El motor valida `QuantityInBaseUom` con la escala de `BaseUnitQuantity` (antes con
`quantityDecimals`, que habría rechazado todo factor fraccionario); la fórmula no cambia. Capacidad: ICE específico =
valor unitario × unidades base → decimales(valor) + 16 ≤ 20; IVA sobre (base + ICE) → decimales(ICE) + decimales(tarifa)
+ 2 ≤ 20. Con el catálogo oficial vigente (valores unitarios de 2 decimales: 0.16, 0.08, 0.02, …) e IVA entero, el caso
máximo (cantidad 6 + factor 10) da ICE de 18 decimales e IVA de 20: exacto
(`BaseUnitQuantityTests.Ice_especifico_e_IVA_sobre_ICE_…`). Un valor unitario de 3–4 decimales (escala de catálogo
`numeric(10,4)`) o una tarifa de IVA decimal combinados con cantidades base de más de 12–14 decimales superan
`FiscalPrecision.ExactAmount` y el motor rechaza la línea de forma explícita: es el límite de `decimal`, no se
compensa ni se reducen los perfiles.

**Transporte.** La cantidad base de las líneas de factura, pedido, devolución de venta y líneas devolvibles viaja como
`ExactDecimal`; `EffectivePrecisionPolicyDto.BaseQuantityDecimals` publica la escala y el frontend la presenta con la
semántica exacta `baseQuantity` (`ZHNumberValue` acepta texto exacto, mínimo = `quantityDecimals`).

**Eliminado:** `FiscalPrecision.Quantity` (4, comentario `numeric(18,4)` falso) y los parámetros/defaults
`quantityDecimals` de los cinco productores y de `SalesOrderLineData`/`SalesOrderTaxRequest`; el parámetro de
decimales del factor de `PurchaseXmlOriginPackagingResolver` y `SalesOrderStockUseCases`; el `Math.Pow` en coma
flotante de la existencia del pedido.

**Completado (decisión del propietario, 2026-12-05): vistas previas por el servidor y transporte exacto.**
- *Compras:* `POST /purchases/lines/preview` (`PreviewPurchaseLinesQuery`, `PurchaseLinePackagingCalculator`)
  reemplaza el modelo de edición local del formulario: aplica la acción de la línea (cambio de presentación,
  «Recalcular desde XML», cantidad o costo a registrar), convierte con `BaseUnitQuantity`, calcula el costo con las
  fórmulas de `PurchaseInvoiceDetail` (`DiscountAmountOf`, `OperationalCostBaseOf`, `CostsOf`, extraídas de la
  entidad, que las usa) y decide la forma de guardado con comparaciones exactas. El precio base se conserva como
  fracción (precio ÷ divisor) para no materializar cocientes. El precio persistido usa la regla única
  `PurchaseUnitPriceScale` (también la del guardado). El costo mostrado es ahora el que registra el dominio (base de
  costo a centavos: 25 × 2.1235 → 2.1236; DINADEC 0.996722), antes difería del registro (0.996729).
- *Ajustes:* `POST /inventory/stock/adjustments/lines/preview` reutiliza `StockAdjustmentLineResolver` y
  `StockAdjustmentLineDto` (cantidad base exacta y costo total del dominio).
- *Ventas/Pedidos:* el cálculo existente (`SalesOrderCalculatedLineDto`) expone `QuantityInBaseUom`; el aviso de stock
  y la equivalencia lo usan (factor 1: la cantidad capturada, sin conversión).
- *Transporte `ExactDecimal`:* líneas de compra y borrador, líneas de ajuste (y existencia antes/después), existencias
  (`CurrentStockDto`, agregado, disponibilidad por bodega, reporte), Kardex (`StockMovementDto`), costo pendiente,
  contexto de ítem de compra y existencias del buscador y del pedido de Ventas.
- *Eliminado del cliente:* `resolveLineBaseQuantity`, `resolveLineBaseUnitPrice`, `resolveXmlOriginFactor`,
  `isXmlLineEditedFromOrigin`, `resolvePackagingChange`, `resetLineToSupplierOrigin`, `resolveLinePersistence`,
  `applyRegisteredQuantity`, `applyRegisteredUnitCost`, `computeUnitPriceFromBaseUnitCost`, las tolerancias
  `FLOAT_EPS`/`PERSISTED_QUANTITY_DECIMALS`, `computeQuantityInBaseUom` (Ajustes), `lineQuantityInBaseUom` y
  `stockExceededMessage` (Ventas) y los cálculos `cantidad × factor` de evidencia XML, desglose y productos pendientes.
- *Catálogo vigente:* con valores unitarios de 2 decimales e IVA entero, los cálculos admitidos son exactos en el máximo
  de la política (`BaseUnitQuantityTests`); no hay bloqueo operativo.

**Completado (2026-12-05): precios por presentación.** `GetSalesItemPricingQuery` recibe la presentación;
`PreviewSalesRepricingQuery` recibe las parejas ítem/presentación. Ambos usan
`SalesLineCommercialRules.PresentationUnitPrice`, compartida con las líneas comerciales, y mantienen la resolución
de listas en `IPricingResolver`. Eliminados `suggestedUnitPriceForPresentation` y las multiplicaciones/divisiones
de precios por factor del cliente. Pedidos convierte el precio existente de la línea en el servidor (precio y
presentación de origen explícitos), conservando su precio manual o acordado; abrir o guardar no consulta pricing.
Desde el 2026-12-30, si la presentación tiene precio propio, Facturación usa ese precio y no el proporcional
([ADR-021, F4-A](./ADR-021-pricing-engine-ssot.md#addendum-2026-12-30--consumo-en-facturación-y-pos-pricing-presentations-01-f4-a)).
La consulta dedicada del repositorio carga impuestos y presentaciones con `AsSplitQuery`.
Los controles de vigencia y de operaciones pendientes se describen en las SSOT de Frontend, Compras y Pedidos.

**Análisis de costos de Compras (fórmula sin modificar).** La conversión exacta de cantidades no elimina el
redondeo anterior de `PurchaseInvoiceDetail.OperationalCostBaseOf`: subtotal operativo menos descuento se redondea
a `FiscalPrecision.TaxAmount` (2); `CostsOf` agrega costos asignados netos y redondea el total a
`FiscalPrecision.UnitCost` (6), después divide por la cantidad base exacta y redondea a `UnitCostDecimals`.
Por ejemplo, 25 × 2.1235 = 53.0875 → base 53.09 → costo unitario 2.1236, sin asignaciones.
Por tanto, el costo unitario puede diferir del precio exacto por unidad aun sin costos adicionales. La vista previa
ahora reproduce fielmente esta fórmula del dominio; no constituye una corrección del criterio de redondeo.
El recálculo y congelación de costos usa `TaxableBase`, que puede ser la base final conciliada del XML;
el ejemplo anterior corresponde a una línea operativa sin esa asignación fiscal.
**Decisión definitiva del propietario (2026-12-06): análisis de costos de Compras resuelto.** Se conserva el
redondeo vigente de `OperationalCostBase`, la fórmula de `LandedUnitCost` y la base fiscal conciliada del proveedor
en Compras XML. La valoración de Inventario sigue tomando los importes de adquisición definitivos y las cantidades
base exactas; nunca se reconstruye desde costos unitarios redondeados. Se conservan la asignación de costos
adicionales y la contabilización vigente.

Fundamento: el precio unitario capturado y el costo unitario derivado de un importe monetario definitivo tienen
naturaleza distinta. Sin impuestos, descuentos ni adicionales, tres líneas de 25 unidades a 2.1235 producen
53.0875 exactos y 53.09 monetarios por línea: documento 159.27. Eliminar aisladamente el redondeo de la base dejaría
el documento en 159.27, pero sumaría costos de 159.2625, que a centavos son 159.26: diferencia de 0.01. La compra XML
conserva la conciliación fiscal del proveedor, no sustituye sus importes por el producto operativo exacto.
No reabrir este análisis sin evidencia nueva de un defecto real. Esta decisión no declara ADR-053 CLOSED ni
autoriza cambios de código, fórmulas o históricos.

## 22. H1: integridad monetaria financiera (2026-12-06)

Implementación autorizada por el propietario, limitada a H1. Clasificación: **BUG REAL**.
Reproducción previa: 10 rechazos esperados fallaban en 14 pruebas nuevas de dominio (4 aceptaciones válidas
pasaban). Se reutilizan `DecimalScale.Fits` y `FiscalPrecision.TaxAmount`, con FluentValidation en Application
y `DomainRuleViolationException` en las fábricas existentes; no se crea otra autoridad ni se valida redondeando.
Invariante vigente en [data-standards.md](../architecture/data-standards.md#backend).

Protección: `Payment`/aplicaciones; `SupplierPayment`/medios/aplicaciones/distribuciones y el anticipo originado
en `SupplierCredit.CreateFromSupplierPayment`; `SalesReturnRefundAllocation`; `JournalEntryLine` (también
`EnsureValid`) y validadores de creación/edición manual. `SalesReturn.Authorize` compara la suma exacta contra
el total declarado antes de congelar líneas o fijar `Authorized*`. Los esquemas Zod afectados consumen la escala
monetaria publicada y Decimal.js; el reembolso deja de redondear la suma. Inputs, diseño y manejo de errores
oficiales se conservan. Motor fiscal, §19, pendientes de §20, fórmulas de costos, esquema e históricos sin cambios.

**Evidencia local focalizada:**
- Domain: **143/143** (106 casos financieros + 10 de anticipo/origen + 27 del agregado contable).
- Application: **102/102** (65 validadores/casos de uso, 2 regresiones de autorización sobre PostgreSQL y
  35 de fábrica/validador/motor contable).
- Infrastructure: **10/10** sobre Testcontainers `postgres:16-alpine`: 8 casos H1 nuevos y 2 regresiones
  de anticipo/reversa. Cobro y pago de 20.0100 con aplicaciones 10.0000 y 10.0100 conservan valores tras
  relectura desde contextos nuevos, saldos y Debe = Haber; sus reversas restauran saldos y conservan los asientos.
  Reembolsos válidos conservan asignaciones/total; rechazos no agregan pagos, devoluciones ni asientos.
  La prueba de rechazo de reembolso compara Caja/outbox contra su estado previo (incluye apertura de sesión).
- Frontend: **56/56**; `tsc -b`, build y lint PASS (0 errores, 37 advertencias).
- Arquitectura .NET: **12/12**; `architecture:check`: **199/199**, 0 violaciones nuevas;
  guardrail PowerShell `-SkipFrontendChunk` y `git diff --check`: PASS.

Los fallos intermedios de dos regresiones PostgreSQL de Application fueron por acceso al canal Docker dentro
del sandbox; fuera de él: 2/2 PASS. Los dos rechazos nuevos de reembolso fallaron por esperar cero movimientos
de Caja pese a la apertura sembrada; corregida la aserción a conservación del conteo: 2/2 PASS. Se corrigieron
además errores de compilación del test nuevo y encadenamiento Zod antes de las ejecuciones finales. Sin fallos
finales ni pruebas omitidas; no se repitieron suites completas ajenas. Los checks/build oficiales regeneraron
las marcas de tiempo de `platform-guard-report.md` y `api-usage-graph.json` (su diff final solo cambia timestamps);
los timestamps previos del árbol no se conservaron. Dashboard y `erp_zh_dev` sin regenerar.

**Gate del propietario (2026-12-06): PASS.** Ejecución manual: Domain `FinancialMonetaryIntegrityTests`
**20/20**, Application `FinancialMonetaryIntegrityTests` **3/3** e Infrastructure `H1_` **8/8** sobre PostgreSQL
mediante Testcontainers; total **31/31**, 0 fallos y 0 omitidas.
No CLOSED. No se resuelven pendientes fiscales de §20 ni se reabre la decisión de Compras de §21.

## 23. Cierre técnico condicionado (2026-12-07)

Autorizado expresamente por el propietario el 2026-12-07. Las secciones 1–22
conservan el análisis y las decisiones a su fecha; esta sección y la cabecera fijan el estado vigente.

| Decisión | Resolución del propietario | Efecto |
|---|---|---|
| D1 — extremo de 80 líneas (§10 L5, §11) | Se acepta la cobertura automatizada de la cota L5 | Riesgo residual aceptado: el caso extremo no se emitió electrónicamente (Facturación fusiona líneas idénticas) |
| D2 — ICE específico (§5, §11) | Excluido del alcance operativo aprobado | Pendiente funcional: requiere la base física por producto; no operable en venta |
| D3 — §20 (1), total declarado ≠ r2(total exacto) | Estrategia de importes declarados aprobada técnicamente | La confirmación tributaria es requisito previo a producción (sustituido por la [decisión posterior del 2026-12-19](#decisión-posterior-del-propietario-sobre-d3-2026-12-19)) |
| D4 — §7 y §8 | Se conservan precios originales, importes históricos y la regla de reparto de devoluciones vigentes | No se adoptan la liquidación con precio derivado ni las columnas de foto; sin operaciones sobre datos existentes |
| D5 — etapas 8 y 9 | Aprobadas técnicamente con las excepciones documentadas | Validación fiscal en Pruebas y documentación final aceptadas como cierre técnico |

**Niveles de autorización (no equivalentes):** (1) cierre técnico: este ADR; (2) autorización tributaria
definitiva: no existe ni se declara; dejó de ser requisito previo por las decisiones del 2026-12-19 (D3 y
[ADR-054 §8](ADR-054-purchase-non-recoverable-taxes-inventory-cost.md#8-decisión-posterior--cierre-de-los-supuestos-de-3-2026-12-19)); (3) autorización de producción V1: pendiente de los requisitos previos de V1. Para SALES-RETURN-CONSUMER-FINAL-NC-01, la decisión posterior
del propietario del 2026-12-09 mantiene F1 CLOSED y difiere la implementación general F2 por ausencia de necesidad
operativa demostrada: no implementada ni resuelta, sin autorización de desarrollo. Por decisión
posterior del propietario del 2026-12-19, el rechazo fiscal insubsanable deja de ser requisito previo a producción y es
[contingencia operativa no bloqueante](../agent/work-queue.md#contingencias-operativas-no-bloqueantes). La excepción
fiscal NC-003 (DEV-1cef7f35e2, Authorized en el ERP con efectos internos y NC rechazada por el SRI) se preserva íntegra,
sin regularización ejecutada. La consulta del propietario en pruebas no descarta rechazos futuros ni acredita
conformidad tributaria. Esta conciliación de referencias vigentes no modifica las decisiones históricas de este ADR.

Se conservan las limitaciones L1–L7 (§10), las limitaciones de §20 y §21 y la retransmisión corregida de históricos
rechazados como limitación documentada. RIDE-V1-RECONCILIATION-01 (RIDE-OBS-01 a 04) está CLOSED técnico y funcional
por decisión del propietario del 2026-12-09; COR-02 dejó de ser requisito de producción por
[decisión del 2026-12-19](../evidence/RIDE-V1-RECONCILIATION-01.md#decisión-posterior-del-propietario-sobre-cor-02-2026-12-19). Solo las condiciones abiertas permanecen en [WORK_QUEUE](../agent/work-queue.md); decisiones y evidencia
de cierre en [STATUS](../../STATUS.md#decisiones-de-cierre-vigentes).
Producción ERP V1 permanece NO-GO.

### Decisión posterior del propietario sobre D3 (2026-12-19)

Decisión expresa del propietario: **D3 queda cerrada**. Deja de ser requisito previo a producción y pendiente activo, y
resuelve el pendiente (1) de §20.

- La diferencia matemática entre el redondeo del total exacto y la suma de los componentes declarados es una
  característica inherente al criterio monetario aprobado (§19, §20); se conserva sin cambios.
- No es deuda técnica, defecto ni trabajo futuro.
- Las decisiones, evidencias y resultados anteriores de este ADR se conservan como registro histórico.
- El cierre es una decisión del propietario: no existe ni se declara una certificación tributaria independiente.
- Esta decisión no modificó los requisitos de ADR-054 §3, retirados por su propia decisión posterior
  ([ADR-054 §8](ADR-054-purchase-non-recoverable-taxes-inventory-cost.md#8-decisión-posterior--cierre-de-los-supuestos-de-3-2026-12-19)). No cambian fórmulas, precisión ni contabilización.
