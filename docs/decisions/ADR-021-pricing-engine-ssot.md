# ADR-021: Motor de Pricing v2 — Item.BaseSalePrice como SSOT + reglas de ajuste

**Estado:** ✅ CLOSED — Dominio Items+Pricing (Item, PriceList, PricingRule, PricingResolver) cerrado definitivamente. Integración con Ventas/Compras/POS/Facturación (consumo de `IPricingResolver`) queda para fases posteriores, sin reabrir este dominio.
**Fecha aprobación:** 2026-07-04 (Fase 1) — **Fecha de cierre: 2026-07-05**
**Autor:** Sebastian Zhinin (decisión tomada en sesión de evolución arquitectónica guiada)
**Contexto:** ERP SaaS multiempresa — el módulo Pricing v1 (cerrado dentro de las fases 4/7 de Items, 2026-07-02) no tenía un servicio de resolución de precio centralizado; la lógica de "precio vigente de un ítem" estaba reimplementada de forma independiente en 4 lugares (Purchases ×2, Items-Profitability ×2, Sales Infra), con criterios inconsistentes entre sí.

> **Reabre parcialmente** el freeze "Items Module FROZEN v1.0" (2026-06-17) y el freeze
> implícito de Pricing (Fases 4/7 de Items, 2026-07-02). Ambos quedan reemplazados por
> este ADR en lo referente al modelo de precios — el resto de Items (identidad,
> variantes, stock config, tax config, etc.) permanece sin cambios.

---

## Decisión

1. **`Item.BaseSalePrice`** (decimal `numeric(18,6)`, nullable) es la única fuente de verdad del precio base de un ítem. Ninguna otra entidad almacena un precio absoluto salvo mediante una regla explícita `FixedPrice`.
2. **`PriceList`** deja de ser un simple catálogo y pasa a representar una **regla general** opcional (`RuleType` + `RuleValue`) aplicable a todo el catálogo.
3. **`ItemPrice` se elimina y se reemplaza por `PricingRule`**: override de la regla general para un ítem (+ variante opcional) específico dentro de una lista. **A lo sumo una `PricingRule` activa por `(PriceListId, ItemId, ItemVariantId)`** — garantizado por índice único en BD.
4. **`PricingRuleType`**: `FixedPrice`, `PercentDiscount`, `PercentMarkup`, `FixedAdjustment`. Aplicado vía Strategy pattern (`IPricingAdjustmentStrategy`, registrado en DI) — agregar un tipo nuevo no requiere modificar el resolver (OCP).
5. **`PricingResolver`** (`ERP.Application.Modules.Pricing.Services`) es la única fuente oficial de resolución: Item.BaseSalePrice → PriceList (explícita o default, vigente) → PricingRule del ítem > regla general de la lista > sin ajuste → estrategia → `PricingResult`. **No calcula impuestos** — frontera respetada con la infraestructura tributaria congelada (`ISriTaxResolver`, ADR de Configuración Tributaria 2026-07-01).
6. Los 4 consumidores duplicados detectados en la auditoría (`GetPurchaseItemContextQueryHandler`, `LoadPvpSnapshotsHandler`, `GetItemProfitabilityHandler`, `SimulateItemPricingHandler`) fueron migrados a `IPricingResolver` como parte de esta fase (forzado por la eliminación de `ItemPrice.UnitPrice`, no una migración funcional completa — ver Pendientes). `ConfirmPurchaseHandler` fue actualizado para escribir el PVP confirmado directamente en `Item.BaseSalePrice` en vez de crear un `ItemPrice` en la lista default. `InvoiceItemSearchRepository` (Sales, hot-path de búsqueda) usa `Item.BaseSalePrice` directo sin resolver reglas — simplificación documentada, no delega al resolver por costo de N+1 en un batch.
7. Dato existente en `price_lists`/`item_prices` **no se preserva** (sistema no productivo) — migración `EvolvePricingEngineToRuleBasedModel` recrea las tablas desde cero.

## Consecuencias

- `SetInitialItemPriceCommand` fue eliminado — el precio inicial de un ítem se define directamente en `CreateItemCommand.BaseSalePrice` / `UpdateItemCommand.BaseSalePrice`.
- El endpoint `POST /api/v1/pricing/item-prices/set-initial` fue eliminado; `item-prices/*` fue renombrado a `pricing-rules/*`.
- **Pendiente (fuera de este dominio):** los consumidores adaptados en el punto 6 fueron modificados solo para compilar contra el nuevo modelo — no se auditó si su semántica de negocio (ej. "primer precio activo" en `GetPurchaseItemContext`, que no filtraba por lista default) debe alinearse 1:1 con la resolución oficial del resolver. Requiere revisión funcional explícita al integrar cada módulo consumidor.
- **Pendiente (fuera de este dominio):** Ventas no reconcilia `UnitPrice` de línea contra `PricingResolver` al guardar — sigue confiando en el precio que trajo el frontend. No se corrige aquí porque pertenece al módulo Ventas, no a Items+Pricing.
- **Pendiente (fuera de este dominio):** Frontend `modules/pricing/` no fue tocado — seguirá llamando a endpoints eliminados hasta que se rediseñe.

## Addendum 2026-07-05 — Cierre definitivo (CLOSED)

Auditoría de cierre confirmó y corrigió lo siguiente antes de declarar el dominio CLOSED:

- **`PricingRule.MinQuantity` fue eliminado por completo** (propiedad, parámetro de `Create`/`UpdateRule`, columna `min_quantity`, validación, DTO, comando `SetPricingRuleCommand`). Quiebres de cantidad / descuentos por volumen son alcance explícito del futuro **Promotion Engine** (fuera de Pricing) — no debía quedar infraestructura parcial preparada para eso dentro de este dominio. Migración `ClosePricingEngineRemoveVolumeQuantityScope` (2026-07-05) dropea la columna.
- El parámetro `quantity` de `IPricingResolver.ResolveAsync` fue eliminado — quedó sin uso tras retirar `MinQuantity`.
- `IPricingRuleRepository.GetActiveForItemInListAsync` pasó de devolver `IReadOnlyList<PricingRule>` a `PricingRule?` (a lo sumo una fila posible, dado el índice único). Esto además elimina el bug de precedencia detectado en la auditoría técnica previa (`ORDER BY ... DESC` con `NULLS FIRST` de PostgreSQL sobre una columna que ya no existe).
- `IPricingRuleRepository.ExistsAsync` fue eliminado por no tener ningún invocador (código muerto).
- Duplicación de reglas FluentValidation entre `CreatePriceListCommandValidator`/`UpdatePriceListCommandValidator` fue refactorizada a un método compartido (`PriceListCommonRules.Apply<T>`), sin cambiar comportamiento.
- **Deliberadamente NO se agregó** `Priority` a `PriceList`/`PricingRule`: no hay hoy ningún escenario de conflicto entre múltiples `PriceList` que lo requiera (la resolución siempre usa una lista explícita o la única marcada `IsDefault`), y agregarlo sería diseñar para un escenario hipotético fuera del alcance de este cierre.
- **Deliberadamente NO se agregaron** adaptadores de Tax/Currency/Rounding: el redondeo vive inline en `PricingResolver` por ser la única transformación numérica final del pipeline actual; agregar abstracciones sin un segundo caso de uso real habría sido sobre-ingeniería.

Con esto, el dominio Items+Pricing (`Item.BaseSalePrice`, `PriceList`, `PricingRule`, `PricingResolver`) queda **CLOSED**. Cualquier módulo del ERP que necesite el precio vigente de un ítem debe consumir únicamente `IPricingResolver.ResolveAsync(itemId, itemVariantId?, priceListId?, ct)` — no debe volver a modificarse esta infraestructura para dar soporte a promociones, cupones, campañas, combos o programas de fidelización; esas capacidades pertenecen a un futuro módulo `Promotions` independiente.

## Addendum 2026-07-05b — Eliminación de `PriceListType`

Auditoría posterior confirmó que `PriceListType` (`Default/Wholesale/Promo/Custom`) no participaba en ninguna regla de negocio: `PricingResolver` nunca lo consultaba, ningún handler ni repositorio dependía de él — era una etiqueta visual hardcodeada y duplicada además en el frontend (`PRICE_LIST_TYPES` en `pricingService.ts`). El único campo que realmente influye en la resolución es `IsDefault`.

Se eliminó completamente: enum `PriceListType.cs`, propiedad `PriceList.Type`, parámetro `type` de `Create()`/`Update()`, columna `type` de `price_lists` (migración `RemovePriceListType`, 2026-07-05), campo `Type` en `CreatePriceListCommand`/`UpdatePriceListCommand`/`PriceListDto`/`IPriceListFields`, su regla `RuleFor(x => x.Type).IsInEnum()`, y en frontend el select "Tipo", `PRICE_LIST_TYPES`, `priceListTypeName()` y los campos `type` de los payloads/DTO TypeScript.

Una `PriceList` queda definida únicamente por: `Code, Name, CurrencyCode, ValidFrom, ValidUntil, IsDefault, RuleType, RuleValue, IsActive`. Si una lista necesita diferenciarse de otra, debe hacerlo mediante su nombre, código, regla comercial y vigencia — nunca mediante una clasificación hardcodeada sin impacto en el comportamiento del dominio. No se reemplazó por ningún otro enum o clasificación.

## Addendum 2026-07-05c — `PriceListItem` (asignación administrativa Item↔PriceList)

Auditoría confirmó que `PricingRule` no puede representar una simple pertenencia de un ítem a una lista: `RuleType`/`RuleValue` son `NOT NULL` tanto en el dominio como en la columna de BD, y `PricingResolver` asume que toda `PricingRule` trae una estrategia aplicable. Extender esos campos a nullable habría obligado a tocar `PricingResolver` — fuera de alcance de esta tarea.

Se agregó **`PriceListItem`** (`ERP.Domain/Modules/Pricing/Entities/PriceListItem.cs`): entidad de asociación pura (`PriceListId`, `ItemId`, `IsActive`), **sin `RuleType`/`RuleValue`**, **sin ninguna referencia en `PricingResolver`**. Tabla `price_list_items`, índice único `(price_list_id, item_id)`. CQRS: `SetItemPriceListsCommand` (reemplaza el conjunto completo, patrón "Replace" ya usado en Items para imágenes/conversiones/sustitutos) y `GetItemPriceListsQuery`. Endpoints `GET`/`PUT /api/v1/items/{id}/price-lists`. Frontend: checklist en la pestaña Precios del formulario de Item (`PricingTab.tsx`), reemplazando el aviso que remitía al módulo Precios.

Esta entidad es deliberadamente ciega a reglas de precio — un módulo de Ventas/Compras que necesite el precio de un ítem sigue consumiendo exclusivamente `IPricingResolver`, nunca `PriceListItem`. `PriceListItem` solo responde "¿a qué listas pertenece este ítem", nunca "cuánto cuesta".

## Addendum 2026-12-29 — `PresentationPrice` (PRICING-PRESENTATIONS-01 F1)

Ampliación autorizada por el propietario, limitada a precios específicos por presentación. Precisa la decisión 1: además
de una regla `FixedPrice`, **`PresentationPrice`** almacena un precio neto absoluto, el de una presentación completa
(`ItemPackagingLevel`), general (`PriceListId` nulo) o de una lista a la que el ítem esté asignado. `Item.BaseSalePrice`
sigue siendo la única fuente del precio base: no se guardan precios derivados por factor ni copias del precio base.

- Identidad (empresa, ítem, presentación, lista) inmutable y única aunque el registro esté inactivo; se reactiva, no se
  duplica. Dos índices únicos parciales porque PostgreSQL no considera iguales dos `NULL`.
- La base impide referencias cruzadas mediante FK compuestas con tenant y empresa; la de `PriceListItem` exige que la
  asignación exista, no que esté activa (eso corresponde a la resolución).
- Domain recibe la escala del precio desde Application (`CompanyPrecisionPolicy`); fuera de escala se rechaza.
- Concurrencia optimista con `xmin`; auditoría propia `PresentationPriceAudit` según
  [audit-infrastructure](../security/audit-infrastructure.md).

## Addendum 2026-12-29 — Resolución por presentación (PRICING-PRESENTATIONS-01 F2)

`IPricingResolver` resuelve el precio neto de una presentación completa, individual o por lote, con cliente o lista
explícita (`ResolvePresentation*`, `ResolveManyPresentations*`). La selección, vigencia y asignación de la lista son las
mismas que por unidad base; el motor no se duplica. Con la lista ya seleccionada, prevalece el primero que exista:

1. precio activo de la presentación en esa lista; 2. regla activa del ítem en ella; 3. regla general de la lista;
4. precio general activo de la presentación; 5. precio base × factor.

- El precio de lista es final: no recibe reglas. Nunca se combinan configuraciones de listas distintas.
- Porcentajes: sobre el precio general de la presentación o, si no existe, su equivalente proporcional. `FixedPrice` y
  `FixedAdjustment` son por unidad base y se multiplican por el factor; `FixedPrice` no usa el precio general.
- Sin precio general que intervenga se conserva la secuencia vigente: precio por unidad base redondeado × factor
  (`SalesLineCommercialRules.PresentationUnitPrice`, [ADR-053](./ADR-053-sales-fiscal-calculation-engine.md)). Con él se
  redondea una sola vez, a `SalesUnitPriceDecimals`. El límite inferior es cero, y cero es un precio válido.
- Presentación `null` y presentación base explícita tienen el mismo precio; el resultado conserva la solicitada.
- `Item.BaseSalePrice` sigue siendo obligatorio, aunque exista un precio por presentación.
- `PresentationPricingResult` es un contrato aparte; `PricingResult` y sus métodos no cambian de significado.

**F2 es solo motor**, sin consumidores propios; el consumo en Facturación y POS corresponde a F4-A.

## Addendum 2026-12-29 — Administración y simulación por presentación (PRICING-PRESENTATIONS-01 F3-A)

- La administración vive en Ítems; reglas y ciclo de vida en [Ítems](../functional/items.md). Los precios generales usan los
  permisos de Ítems; los de lista exigen además el permiso de Pricing de la operación, verificado en Application para que
  la ruta de Ítems no lo eluda.
- Precios, asignaciones a listas y presentaciones comparten invariantes que `xmin` no protege. Sus mutaciones bloquean la
  fila del ítem (`IItemRepository.LockForUpdateAsync`) antes de validar y hasta el commit; no hay bloqueos globales.
- `GetItemPricingSimulationQuery` acepta una presentación con valores en edición, sin persistirlos. El precio sale de
  `PricingCalculation.ResolvePresentation` y los impuestos y totales de la cotización oficial de factura con el factor de
  la presentación ([ADR-053](./ADR-053-sales-fiscal-calculation-engine.md)). Sin presentación, el contrato
  y los permisos anteriores no cambian. Con ella, las listas exigen `pricing.view`, verificado antes de consultarlas: sin él
  solo se simula el precio sin lista y los valores temporales de listas se rechazan (403).
- Consumo en Facturación y POS desde F4-A y en Pedidos desde F4-B y en Etiquetas desde F4-D.

## Addendum 2026-12-29 — Alta atómica con configuración comercial (PRICING-PRESENTATIONS-01 F3-B1)

- `CreateItemCommand.CommercialConfiguration` es opcional; sin ella el alta no cambia. Con ella, un handler de Application
  envía los comandos existentes de alta, presentaciones, listas y precios dentro de una única transacción: no hay reglas,
  permisos, eventos ni auditoría propios del alta. El primer resultado fallido o excepción revierte todo.
- Los comandos de listas y precios participan en la transacción del llamador si existe, como ya hacía el de presentaciones.
- Exige `items.edit` además de `items.create`, y `pricing.create` para precios de listas: los mismos permisos que las
  operaciones individuales. Las claves temporales se resuelven en backend y no se persisten.

## Addendum 2026-12-30 — Consumo en Facturación y POS (PRICING-PRESENTATIONS-01 F4-A)

- Facturación y POS toman el precio de la línea de la resolución por presentación de F2: `GetSalesItemPricingQuery`, el
  cambio de cliente (`PreviewSalesRepricingQuery`, por lote) y el piso y el snapshot del borrador (por lote). No hay motor
  propio de Ventas ni cálculo comercial en el cliente.
- `PresentationPricingResult.HasIndependentPrice` indica si intervino un precio propio, de lista o general. Si intervino, el
  piso se mide contra el precio neto de la presentación, sin factor. Si no, se conserva exactamente la secuencia proporcional.
- El snapshot de la línea registra como origen la regla aplicada o, sin regla, `GeneralPresentationPrice`,
  `ListPresentationPrice` o `BaseSalePrice`.
- La búsqueda por código de barras cambia en F4-C y Etiquetas en F4-D.

## Addendum 2026-12-30 — Pedidos y conversión a factura (PRICING-PRESENTATIONS-01 F4-B)

- Pedidos usa la misma resolución por presentación, por lote. `SalesLinePriceReference` es la implementación única de la
  referencia, el piso y el precio de lista de las líneas de pedido y de factura; se retira el tratamiento proporcional
  temporal que F4-A mantenía para los pedidos y sus facturas.
- La factura conserva el precio acordado y, según D-1 de [ADR-049](./ADR-049-sales-order-v1-architecture.md), revalida el piso
  contra el catálogo vigente: si lo acordado queda por debajo, se rechaza; nunca se sustituye ni se exime.
- No hay excepción para pedidos anteriores: el pedido no registra si su precio nació de uno propio o del proporcional, y un
  importe igual no lo demuestra. Todos se miden con el piso vigente.
- Al cambiar la presentación de una línea, el servidor convierte el precio de origen con sus redondeos si es manual o
  acordado, o si es automático y ninguna de las dos presentaciones tiene precio propio. Si es automático e interviene un precio
  propio en cualquiera de ellas, propone el precio de catálogo de la de destino. `sourcePriceIsAutomatic` solo afecta esa
  propuesta; el guardado valida el piso en todos los casos.

## Addendum 2026-12-30 — Búsqueda y códigos de barras (PRICING-PRESENTATIONS-01 F4-C)

- La búsqueda de Facturación, POS y Pedidos resuelve en un solo lote la unidad base y, si el código leído identificó una, su
  presentación; las demás no se cotizan. El código identifica producto o presentación, nunca un precio.
- `presentationPrice` se añade al resultado: precio completo de la presentación que se agregará, con el total de
  `SalesUnitPriceQuoter` según su factor. Los campos de precio anteriores siguen siendo por unidad base.
- Un precio propio sin regla aplicada no se informa como promoción.
- El precio de la búsqueda es informativo: al agregar la línea se vuelve a resolver y al guardar se valida el piso.

## Addendum 2026-12-30 — Etiquetas (PRICING-PRESENTATIONS-01 F4-D)

- Etiquetas obtiene el precio de `ISalesPresentationPriceReader`, que resuelve en un solo lote por producto y presentación con
  `ResolveManyPresentationsAsync` o, con lista explícita, `ResolveManyPresentationsForPriceListAsync`.
- El precio neto resuelto es el de la presentación completa: no se vuelve a multiplicar. El factor solo interviene en los
  impuestos, mediante `SalesUnitPriceQuoter`.
- No hay contexto de cliente ni descuentos manuales: el precio coincide con el de Ventas para un cliente de la misma lista.

## Referencias

- Auditoría previa a esta decisión: sesión de evolución arquitectónica 2026-07-04/05 (ver conversación).
- erp-core-freeze.md no tiene entrada dedicada a Pricing — este ADR es la primera gobernanza formal e independiente del BC Pricing.
