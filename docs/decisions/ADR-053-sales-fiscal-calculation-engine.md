# ADR-053 — Cálculo fiscal de documentos de venta: precisión interna, consolidación por código y tarifa, motor único

Estado: **ACCEPTED / APROBADO (arquitectura)** — aprobación del propietario el **2026-11-29** del criterio Eh.
**Validación fiscal pendiente:** el criterio queda condicionado a su comprobación con el flujo oficial del ERP en el
ambiente de Pruebas del SRI (§11). **Autorizada solo la etapa 1** (motor de dominio, §13). No autorizadas: las
etapas 2 a 9, las decisiones pendientes de devoluciones (§7), de esquema de base de datos y de documentos
históricos (§8). Estado de entrega: [STATUS](../../STATUS.md).

Trabajo: SALES-PRICE-TAX-ROUNDING-CONSISTENCY-01. Precisión: [data-standards.md](../architecture/data-standards.md#estándar-de-precisión-numérica).
Configuración tributaria: [frozen-infrastructure.md](../architecture/frozen-infrastructure.md) y [ADR-032](ADR-032-tax-line-ssot-ice-irbpnr.md).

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

Facturación, Pedidos, Devoluciones, buscador y Pricing consumirán `CalculateDocument` (etapas 2–7); desaparecen sus
fórmulas propias. XML, RIDE y Contabilidad solo leen valores persistidos. Backend es la autoridad del cálculo.

## 7. Devoluciones (control estricto)

Saldo pendiente por línea original (cantidad, bruto, descuento, base y cada impuesto) = original − NC no anuladas.
Ningún importe de una NC supera su saldo. Parcial: el motor calcula con la foto de la línea original y se acepta
solo si cada importe ≤ saldo; si no, `DEVOLUCION_EXCEDE_SALDO`. Liquidación (cantidad pendiente completa): la NC
declara exactamente el saldo con el precio original cuando éste lo reproduce; si no lo reproduce,
`SALDO_NO_LIQUIDABLE_CON_PRECIO_ORIGINAL` y la NC no se emite. **Pendiente de autorización:** liquidar con precio
derivado del saldo. Incompatibilidad demostrada: precio 0.333333 / 0.335 × 3 → tres NC de 1 unidad suman 0.99 /
1.02 frente a 1.00 / 1.01.

## 8. Documentos históricos

Los documentos autorizados no se recalculan. En líneas congeladas, las propiedades derivadas leerán los valores
persistidos (filas de impuesto, `DiscountAmount`, `Authorized*`); el RIDE sale del XML autorizado. **Pendiente de
autorización:** columnas de foto explícitas y cualquier operación sobre datos existentes.

## 9. Compras

`Compute` conserva su contrato (pruebas de caracterización); Compras no usa `CalculateDocument`
(`SriTaxCalculatorPurchasesBoundaryTests`).

## 10. Limitaciones matemáticas demostradas

- **L1** — la precisión interna existe solo si el precio la guarda: con `SalesUnitPriceDecimals` ≥ 4, todo PVP en
  centavos con cantidad 1 se emite exacto (IVA 15 % y 5 %); con 2 decimales la política guarda el neto redondeado
  (2.80 → 2.43 → 2.79), consecuencia de la configuración de la empresa, que este ADR no modifica.
- **L2** — el total no es lineal en la cantidad.
- **L3** — bases de línea a 2 decimales (O1/O2): N líneas iguales ≠ 1 línea con cantidad N; el total se aparta del
  exacto proporcionalmente al número de líneas. No se agrupan líneas.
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

1. Motor de dominio (**autorizada**). 2. Facturación. 3. Pedidos. 4. Devoluciones. 5. XML de factura y NC.
6. RIDE y Contabilidad (regresión de históricos). 7. Buscador, Pricing y frontend. 8. Validación fiscal oficial.
9. Documentación. Cada etapa requiere autorización y gate del propietario.
