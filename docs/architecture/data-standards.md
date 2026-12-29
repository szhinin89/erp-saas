# Estándares de Datos — Precisión Numérica y Fechas/Horas (INMUTABLE)

Decisiones arquitectónicas congeladas 2026-06-25. No modificar sin revisión arquitectónica formal.

---

## Estándar de Precisión Numérica

Aplica a toda implementación que cree, modifique, calcule, compare, redondee o persista valores
numéricos de negocio: costos, precios, cantidades, importes, descuentos, impuestos, porcentajes,
márgenes, COGS, inventario/Kardex, compras, ventas, contabilidad, reportes y exportes.

### Autoridad única

Una sola política de precisión, leída siempre como `EffectivePrecisionPolicyDto`:

| Clase | Campos | Fuente | Configurable |
|---|---|---|---|
| Operativa por empresa | precio unitario de venta y de compra, cantidad, porcentaje operativo, costo unitario, costo promedio, factor de conversión, margen informativo de cuadre de cobros (nunca autoriza diferencias: ADR-053 §20) | `CompanyPrecisionPolicy` (tabla `company_precision_policy`); keys, rangos y perfiles solo en `PrecisionPolicyDefinitions` | Sí, por empresa, dentro de los rangos definidos |
| Fija del sistema | dinero, impuestos, contabilidad (`numeric(18,2)`), porcentaje fiscal | `FiscalPrecision` | No (invariante fiscal) |
| Contrato fijo de dominio | capacidad de bodega, peso de empaque | `WarehousePrecision`, `ItemPrecision` | No |
| Derivada (ADR-053 §21) | cantidad en unidad base (cantidad × factor) | `BaseUnitQuantity`: escala = máximo de cantidad + máximo de factor de `PrecisionPolicyDefinitions` (16), publicada como `BaseQuantityDecimals` | No |

- Backend: `ICompanyPrecisionPolicyProvider.GetEffectiveAsync()` (empresa activa; fail-closed: sin
  contexto de empresa o sin política lanza excepción, nunca un default silencioso).
- Frontend: `GET /api/v1/config/precision-policy` y `/precision-policy/metadata` →
  `precisionPolicy.config.ts`; ruta y guard en [frontend.md § Presentación numérica](../frontend/frontend.md).
  Ambos GET solo exigen sesión; `PUT /api/v1/config/precision-policy` exige `erp.companies.update`.
- Asignaciones internas del prorrateo de Compras: `EffectivePrecisionPolicyDto.CostAllocationDecimals`
  publica la escala fija existente `FiscalPrecision.UnitCost` (6), compatible con
  `purchase_cost_distribution_allocations.amount` y `total_line_cost` (`numeric(18,6)`); el importe
  de cada distribución es dinero (`purchase_cost_distributions.amount`, `numeric(18,2)`). No es un
  campo editable de empresa ni reemplaza `UnitCostDecimals` para el costo unitario. Decisión del
  propietario aprobada el 2026-10-25; frontend consume este campo sin otra escala independiente.
- Conversión a unidades base (ADR-053 §21): `BaseUnitQuantity.FromPresentation(cantidad, factor)` es la única
  fórmula; devuelve el producto exacto (nunca redondeado) y rechaza lo que excede su capacidad (más de 16
  decimales o un valor ≥ 10¹²: dentro de ella `decimal` calcula sin pérdida). La inversa (presentaciones
  completas, hacia abajo a `quantityDecimals`) es `BaseUnitQuantity.CompletePresentations`. El factor no se
  redondea en ningún documento: `conversionFactorDecimals` se valida al configurar la presentación (nueva o con
  cantidad base modificada); un factor ya guardado conserva su valor. El motor fiscal valida la cantidad base con
  la escala de `BaseUnitQuantity`, no con `quantityDecimals`.
- Los precios por presentación de Ventas/Pedidos los calcula
  `SalesLineCommercialRules.PresentationUnitPrice` en Application, a `SalesUnitPriceDecimals`, y los publica
  como `presentationUnitPrice`. Reutiliza el precio de `IPricingResolver` o el precio de origen explícito
  de una línea de pedido; el cliente no convierte precios por factor. La resolución por presentación de
  `IPricingResolver` reutiliza la misma función ([ADR-021](../decisions/ADR-021-pricing-engine-ssot.md)).
- Prohibido crear otra política, servicio, configuración o regla de precisión (también por módulo,
  p. ej. Accounting): todos los módulos consumen esta autoridad. Si no puede identificarse el campo
  aplicable o existe más de una implementación para el mismo dato, se clasifica DEBT/FALTA antes de
  introducir lógica nueva.

### Backend

- Application resuelve la política con `ICompanyPrecisionPolicyProvider` y pasa explícitamente a
  Domain los dígitos que necesita. Domain no consulta configuración empresarial.
- Los parámetros de Domain con valor por defecto `FiscalPrecision.*` para un campo configurable
  (cantidad, costo unitario, factor…) son compatibilidad histórica: no agregar nuevos y pasar siempre
  el valor de la política.
- Redondeo funcional: `Math.Round(valor, política.<Campo>Decimals, MidpointRounding.AwayFromZero)`, sin
  helpers ni escalas literales paralelas. Cálculo, comparación con cero y validación de signo usan la
  misma precisión.
- Resultados derivados de ventas (ADR-053 §20): la fórmula oficial se calcula en decimal exacto y la línea persiste
  ese resultado, sin redondear. Capacidad fija `FiscalPrecision.ExactAmount` (20 decimales) con
  `FiscalPrecision.ExactAmountDigits` (28 dígitos): un resultado que no cabe se rechaza, nunca se redondea. Los importes
  monetarios (cabecera, XML, RIDE, pagos, CxC, asientos) son la proyección declarada de esas líneas exactas
  (`SriTaxCalculator.DeclareDocument`) con `FiscalPrecision.TaxAmount`. La política exige precio de venta + cantidad +
  porcentaje ≤ `PrecisionPolicyDefinitions.MaxSalesExactInputDecimals` (14) para que ninguna combinación admitida
  exceda esa capacidad. Los detalles de línea de Facturación y Pedidos exponen los exactos;
  `EffectivePrecisionPolicyDto.ExactAmountDecimals` publica la escala para la semántica de presentación `exactAmount`
  ([frontend.md § Presentación numérica](../frontend/frontend.md)).
- Validación de escala: predicado único `DecimalScale.Fits(valor, dígitos)` (`ERP.Domain/Common`); los dígitos
  vienen de la fuente oficial del campo y un valor fuera de escala se rechaza, nunca se redondea. Cada consumidor
  conserva su propio rechazo (mensaje, excepción o resultado). Gate: `DecimalScalePredicateGuardrailTests` rechaza
  `Round(x, d) ==/!= x` fuera de la primitiva.
  Los importes financieros definitivos de cobros (total y aplicaciones), pagos a proveedores (total, medios,
  aplicaciones, distribuciones y anticipo resultante), asignaciones de reembolso de devoluciones y líneas de
  asiento deben caber en `FiscalPrecision.TaxAmount` antes de aceptarse. Los ceros decimales adicionales no
  cambian su representabilidad. Las igualdades financieras comparan los valores válidos exactos, sin redondear
  componentes ni sumas para forzar el cuadre.
- **Domain**: solo `decimal`/`int`/`long` — prohibido string monetario.
- **Infrastructure**: `CultureInfo.InvariantCulture` obligatorio en todo parsing.
- **API**: JSON numbers nativos — prohibido strings numéricos. Única excepción (ADR-053 §20/§21): los importes
  exactos de línea de venta y toda cantidad en unidad base que entrega el servidor (líneas de Ventas, Pedidos,
  Devoluciones, Compras y Ajustes; existencias, disponibilidad y Kardex; vistas previas de Compras y Ajustes)
  viajan como `ERP.Application.Common.ExactDecimal`: texto decimal canónico (`"0.36522"`, punto decimal, sin
  ceros de escala ni exponente; OpenAPI `string`/`decimal`) para que el cliente no los convierta a un número
  binario. Los importes monetarios y las cantidades capturadas siguen siendo números.

### Frontend

- **Input obligatorio**: `ZhDecimalInput` para todo decimal, `ZhNumberInput` para enteros.
- **Separador**: solo punto (`.`) — coma prohibida.
- **Utilities**: `sanitizeDecimal()`, `parseDecimal()`, `formatMoney()` de `lib/sanitizers.ts`.
- **Decimales**: solo desde la política (sin defaults en frontend); el legacy `GET/PUT
  /api/v1/config/decimals` fue eliminado (COMPANY-PRECISION-POLICY-BACKEND-LEGACY-DECIMAL-CONFIG-CLEANUP-08).

### PostgreSQL — escalas técnicas

La escala técnica de la columna es la capacidad de persistencia y debe cubrir el máximo configurable;
la precisión funcional la decide la política. No confundir ambas.

| Tipo | Escala técnica | Aplica a |
|------|----------------|----------|
| Montos/totales fiscales y contables | `numeric(18,2)` | Subtotales, impuestos, grand total, pagos, CxC, CxP, asientos |
| Precios y costos unitarios configurables | `numeric(22,10)` | Precio unitario de compra/venta, costo unitario, `LandedUnitCost`, costo promedio, costos del Kardex/COGS, copia del factor de conversión en las líneas de documento |
| Factor de presentación | `numeric(18,10)` | `BaseQuantity` de la presentación (fuente del factor de conversión; se valida contra `conversionFactorDecimals` al configurarla) |
| Cantidades capturadas | `numeric(20,6)` | Cantidades de línea en la presentación del documento, cantidades de transferencia y de documentos sin presentación |
| Cantidades en unidad base (ADR-053 §21) | `numeric(28,16)` (`BaseUnitQuantity.ColumnType`) | `QuantityInBaseUom` de factura, pedido, devolución de venta, compra y ajuste; existencias (cantidad y reservada); Kardex (cantidad, anterior y resultante); obligaciones y asignaciones de costo de venta; existencia antes y después del ajuste |
| Importes exactos de línea de venta (ADR-053 §20) | `numeric(28,20)` | Descuento, base e impuestos de líneas de factura y pedido, y su total; total del pedido auditado (`FiscalPrecision.ExactAmount`) |
| Valores derivados de escala fija | `numeric(18,6)` | `DiscountAmount` de compras y devoluciones, `TotalLineCost`, costos totales, precios base, de lista y por presentación |
| Porcentajes operativos | `numeric(9,6)` | Descuento %, descuento máximo % |
| Porcentajes fiscales | `numeric(5,2)` | IVA, ICE, retención % |
| Escalas fijas de contrato | `numeric(18,4)` / `numeric(16,6)` / `numeric(10,3)` | Capacidad de bodega, tipo de cambio, metas de despacho / stock mínimo y máximo / peso de empaque |

### Gate para nuevas columnas decimales

Cualquier nueva columna decimal debe justificar antes de implementar:

1. **Tipo de dato** (monto, cantidad, precio/costo, porcentaje operativo o fiscal)
2. **Campo de la política** que gobierna su precisión funcional (o la constante fija que la define)
3. **Escala técnica** según la tabla anterior
4. **Motivo de negocio**

Si no coincide con una fila de la tabla → requiere revisión arquitectónica formal.

### Prohibido en todo el sistema (precisión numérica)

- Crear otra política de precisión o duplicar estas reglas
- Hardcodear escalas funcionales (`2`, `4`, `6`, …) donde la política define la precisión
- Resolver configuración de precisión desde Domain
- `toLocaleString()` / `Intl.NumberFormat()` para montos
- `<input type="number">` para campos decimales
- `decimal.Parse` sin `InvariantCulture`
- `Convert.ToDecimal` para datos financieros
- Crear columnas decimales sin justificar tipo/campo/escala/motivo

---

## Estándar de Fechas y Horas

### Contrato temporal (ZH-TEMPORAL-CONTRACT-SINGLE-SOURCE-02 — ADR-034)

Dos tipos de dato temporal. Nunca se mezclan ni se compensan entre sí.

| Capa | FECHA DE NEGOCIO (día calendario) | INSTANTE (momento exacto) |
|------|-----------------------------------|---------------------------|
| PostgreSQL | `date` | `timestamp with time zone` |
| Backend | `DateOnly` / `DateOnly?` | `DateTime` Kind=`Utc` |
| API JSON | `"2026-09-25"` | `"2026-09-25T19:38:00Z"` (ISO-8601 con `Z`) |
| Query string | `[FromQuery] DateOnly` | `[FromQuery] DateTime <nombre>Utc` (zona explícita obligatoria) |
| Frontend | string `"YYYY-MM-DD"` | string ISO UTC |
| UI | `dd/MM/yyyy` (`formatDate`) | `dd/MM/yyyy HH:mm:ss` (`formatDateTime`, única salida visual de instantes, segundos siempre), **en `Company.Timezone`** |

- **Fecha de negocio**: el día jamás se suma ni se resta por zona horaria — "2026-09-25" es "2026-09-25" en BD, backend, API, frontend y UI, sea cual sea la zona del navegador, del servidor o de la sesión PostgreSQL. No pasa por `Date`, `toISOString()`, `DateTime` ni conversiones.
- **Instante**: se guarda en UTC real y se presenta en la zona de la empresa (`Company.Timezone`, expuesta en `GET /session/context` como `tenant.timezone`), nunca en la zona del navegador ni del servidor. Editar/guardar N veces conserva exactamente el mismo instante (cero drift).
- **Hora ingresada por el usuario** (`<input type="datetime-local">`) = hora de pared de la empresa → UTC **una sola vez** (`fromDateTimeLocalInputValue`); al cargar, UTC → hora de empresa (`toDateTimeLocalInputValue`).
- **Hora sin offset de una fuente externa** (FECHA_AUTORIZACION del TXT SRI, en hora Ecuador) = hora de pared de la empresa → UTC con `ICompanyClock.CompanyLocalToUtcAsync`. Nunca `DateTime.SpecifyKind(Utc)`.
- **Filtro "día de empresa" sobre un instante**: `DateOnly` → `ICompanyClock.DayUtcRangeAsync` → rango semiabierto `[inicioUtc, finUtc)`. Única implementación (frontend: `companyDayUtcRange`).
- Una hora ambigua (retroceso de horario de verano) se resuelve en horario estándar; una hora inexistente (salto) se rechaza — nunca se inventa un instante.

### Fuentes únicas (SSOT)

| Necesidad | Backend | Frontend (`lib/formatters/dateFormatters.ts`) |
|-----------|---------|-----------------------------------------------|
| "Hoy" de negocio | `ICompanyClock.TodayAsync` | `todayIso()` / `firstDayOfMonthIso()` |
| Día de empresa de un instante | `ICompanyClock.LocalDateAsync` | `formatDate(instante)` |
| Hora de empresa → UTC | `ICompanyClock.CompanyLocalToUtcAsync` | `fromDateTimeLocalInputValue` |
| UTC → hora de empresa | `CompanyTimeZone.ToLocal` | `toDateTimeLocalInputValue` (conserva segundos reales; `ZhDateTimeInput` usa `step=1`) / `formatDateTime` |
| Día de empresa → rango UTC | `ICompanyClock.DayUtcRangeAsync` | `companyDayUtcRange` |
| Aritmética de calendario | `DateOnly.AddDays` | `addDaysIso` |
| Guard "ya es instante UTC" | `UtcDateTime.EnsureUtc` | — |
| Parser de instantes de la API | `UtcDateTime.TryParseInstant` (vía `UtcInstantJsonConverter` / `UtcInstantModelBinder`) | — |

`ICompanyClock` resuelve `Company.Timezone` y delega toda la aritmética en `CompanyTimeZone` (única implementación; el catálogo SRI platform-scoped usa la misma con la zona fiscal nacional `America/Guayaquil`).

**Fecha contable:** [Accounting](../functional/accounting.md).

### Prohibido (fechas) — bloqueado por guards

- Backend (`ERP.Architecture.Tests/DateTimeCompanyClockGuardrailTests`): `DateTime.Now`, `DateTime.Today`, `DateTimeOffset.Now`, `DateTime.UtcNow.Date`/`DateOnly.FromDateTime(DateTime.UtcNow)` como fecha de negocio; `DateTime.SpecifyKind(` y `DateOnly.ToDateTime(` fuera de `CompanyTimeZone`; `.ToLocalTime()` / `.LocalDateTime`; `DateTime(Offset).(Try)Parse(Exact)` sin `DateTimeStyles` explícito; `[FromQuery] DateTime` cuyo nombre no termine en `Utc`; `DateOnly.(Try)Parse(Exact)` sin `InvariantCulture`; declarar `DateTimeOffset` o fechas como `string …Date/…At/…Utc` (terceras representaciones — 02J). Excepción documentada: `XadesBesSigner` (vigencia de certificado X509, expuesta por .NET en hora local).
- Frontend (`tools/architecture/check-frontend-datetime.mjs`, regla F-DT): `toISOString().slice(0,10)` / `.split("T")` como fecha; `new Date("YYYY-MM-DD")` o `new Date(x + "T00:00")`; `Intl.DateTimeFormat`, `timeZone:`, `getTimezoneOffset()`, `toLocaleString/DateString/TimeString`, opciones Intl `hour:`/`minute:`/`second:` y getters/setters de calendario (`getDate`, `getUTCHours`, `setDate`, …) fuera de `dateFormatters.ts`; `formatDate(…At|…Utc|authorizationDate)` — un instante se presenta solo con `formatDateTime` (ZH-TEMPORAL-DATETIME-SECONDS-02I).
- `toLocaleString()` / `Intl.NumberFormat` para montos (ver precisión).
- Hardcodear locale en formateo de fechas financieras.
