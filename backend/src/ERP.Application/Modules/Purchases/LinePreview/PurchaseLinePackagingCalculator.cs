using ERP.Application.Common;
using ERP.Domain.Common;
using ERP.Domain.Modules.Purchases.Entities;

namespace ERP.Application.Modules.Purchases.LinePreview;

/// <summary>Datos de la línea que provienen del ítem y de la política de la empresa.</summary>
/// <param name="FactorOf">Cantidad base de una presentación del ítem (null si no le pertenece); sin presentación, 1.</param>
/// <param name="BaseUnitPackagingLevelId">Presentación base del ítem (cantidad base 1), si existe.</param>
internal sealed record PurchaseLinePackagingContext(
    Func<Guid?, decimal?> FactorOf,
    Guid? BaseUnitPackagingLevelId,
    int QuantityDecimals,
    int PurchaseUnitPriceDecimals,
    int UnitCostDecimals
);

/// <summary>
/// ADR-053 §21 — cálculo de una línea del formulario de compra en unidad base: única implementación de
/// las reglas de registro (cantidad y costo a registrar autoritativos, cambio de presentación, retorno al
/// documento del proveedor y forma de guardado). Convierte solo con <see cref="BaseUnitQuantity"/> y
/// calcula el costo con las fórmulas de <see cref="PurchaseInvoiceDetail"/>; el precio base se conserva
/// como fracción (precio ÷ divisor) para no materializar cocientes. Nunca compara con tolerancias.
/// </summary>
internal static class PurchaseLinePackagingCalculator
{
    private sealed record State(
        Guid? PackagingLevelId,
        decimal Factor,
        decimal Quantity,
        decimal UnitPrice,
        decimal? BaseQuantity,
        decimal? BasePrice,
        decimal? BasePriceDivisor,
        Guid? OriginPackagingLevelId,
        decimal? OriginFactor
    );

    public static PurchaseLinePreviewResultDto Calculate(
        PurchaseLinePreviewInput input,
        PurchaseLinePackagingContext context
    )
    {
        if (context.FactorOf(input.PackagingLevelId) is not { } factor)
            return Failure(input, "La presentación de la línea no pertenece al ítem.");

        var originFactor =
            input.XmlOriginFactor
            ?? (input.XmlOriginPackagingLevelId is { } originId ? context.FactorOf(originId) : null);
        var state = new State(
            input.PackagingLevelId,
            factor,
            input.Quantity,
            input.UnitPrice,
            input.QuantityInBaseUom?.Value,
            input.BaseUnitPrice?.Value,
            input.BaseUnitPrice is null ? null : input.BaseUnitPriceDivisor?.Value ?? 1m,
            input.XmlOriginPackagingLevelId,
            originFactor
        );

        var (next, error) = Apply(input, state, context);
        return next is null ? Failure(input, error!) : new(input.Key, Result(input, next, context), null);
    }

    // ── Acciones ────────────────────────────────────────────────────────

    private static (State? State, string? Error) Apply(
        PurchaseLinePreviewInput input,
        State s,
        PurchaseLinePackagingContext context
    )
    {
        var operation = input.Operation;
        switch (operation?.Kind ?? PurchaseLinePreviewOperationKind.None)
        {
            case PurchaseLinePreviewOperationKind.None:
                return (s, null);

            case PurchaseLinePreviewOperationKind.ChangePackaging:
                if (context.FactorOf(operation!.PackagingLevelId) is not { } nextFactor)
                    return (null, "La presentación seleccionada no pertenece al ítem.");
                if (input.HasSupplierOrigin && !EditedFromOrigin(input, s))
                {
                    var quantity = input.XmlQuantity ?? s.Quantity;
                    return (
                        s with
                        {
                            PackagingLevelId = operation.PackagingLevelId,
                            Factor = nextFactor,
                            Quantity = quantity,
                            UnitPrice = input.XmlUnitPrice ?? s.UnitPrice,
                            BaseQuantity = BaseUnitQuantity.FromPresentation(quantity, nextFactor),
                            BasePrice = null,
                            BasePriceDivisor = null,
                            OriginPackagingLevelId = operation.PackagingLevelId,
                            OriginFactor = nextFactor,
                        },
                        null
                    );
                }
                var (price, divisor) = BasePriceOf(s);
                return (
                    s with
                    {
                        PackagingLevelId = operation.PackagingLevelId,
                        Factor = nextFactor,
                        Quantity = BaseQuantityOf(s) / nextFactor,
                        UnitPrice = price * nextFactor / divisor,
                        BaseQuantity = BaseQuantityOf(s),
                        BasePrice = price,
                        BasePriceDivisor = divisor,
                    },
                    null
                );

            case PurchaseLinePreviewOperationKind.ResetToSupplierOrigin:
                if (input.XmlQuantity is not { } xmlQuantity || input.XmlUnitPrice is not { } xmlPrice)
                    return (null, "La línea no tiene documento del proveedor.");
                var factorOfOrigin = s.OriginFactor ?? s.Factor;
                var levelOfOrigin = s.OriginPackagingLevelId ?? s.PackagingLevelId;
                return (
                    s with
                    {
                        PackagingLevelId = levelOfOrigin,
                        Factor = factorOfOrigin,
                        Quantity = xmlQuantity,
                        UnitPrice = xmlPrice,
                        BaseQuantity = BaseUnitQuantity.FromPresentation(xmlQuantity, factorOfOrigin),
                        BasePrice = null,
                        BasePriceDivisor = null,
                        OriginPackagingLevelId = levelOfOrigin,
                        OriginFactor = factorOfOrigin,
                    },
                    null
                );

            case PurchaseLinePreviewOperationKind.RegisteredQuantity:
                if (operation!.Value is not { } registered || registered <= 0)
                    return (null, "La cantidad a registrar debe ser mayor a cero.");
                if (!DecimalScale.Fits(registered, context.QuantityDecimals))
                    return (null, $"La cantidad a registrar admite hasta {context.QuantityDecimals} decimales.");
                var (keptPrice, keptDivisor) = BasePriceOf(s);
                return (
                    s with
                    {
                        Quantity = registered / s.Factor,
                        BaseQuantity = registered,
                        BasePrice = keptPrice,
                        BasePriceDivisor = keptDivisor,
                    },
                    null
                );

            case PurchaseLinePreviewOperationKind.RegisteredUnitCost:
                if (operation!.Value is not { } cost || cost < 0)
                    return (null, "El costo a registrar no puede ser negativo.");
                if (!DecimalScale.Fits(cost, context.PurchaseUnitPriceDecimals))
                    return (null, $"El costo a registrar admite hasta {context.PurchaseUnitPriceDecimals} decimales.");
                if (input.DiscountPct >= 100)
                    return (null, "Con un descuento del 100 % el costo no determina el precio.");
                var baseQuantity = BaseQuantityOf(s);
                if (baseQuantity <= 0)
                    return (null, "La cantidad a registrar debe ser mayor a cero.");
                // Costo = (B × P × (100 − d) / 100 + costos asignados) ÷ B  ⇒  P = (costo × B − asignados) × 100 ÷ (B × (100 − d)).
                var allocated = input.FreightAllocated + input.OtherCostsAllocated;
                var numerator = allocated == 0 && input.DiscountPct == 0
                    ? cost
                    : (cost * baseQuantity - allocated) * 100m;
                var denominator = allocated == 0 && input.DiscountPct == 0
                    ? 1m
                    : baseQuantity * (100m - input.DiscountPct);
                if (numerator < 0)
                    return (null, "El costo a registrar no cubre los costos asignados a la línea.");
                return (
                    s with
                    {
                        UnitPrice = numerator * s.Factor / denominator,
                        BaseQuantity = baseQuantity,
                        BasePrice = numerator,
                        BasePriceDivisor = denominator,
                    },
                    null
                );

            default:
                return (null, "Acción no reconocida.");
        }
    }

    // ── Resultado ───────────────────────────────────────────────────────

    private static PurchaseLinePreviewDto Result(
        PurchaseLinePreviewInput input,
        State s,
        PurchaseLinePackagingContext context
    )
    {
        var baseQuantity = BaseQuantityOf(s);
        var presentationQuantity = baseQuantity / s.Factor;
        var presentationIsExact = IsExactPresentationQuantity(baseQuantity, s.Factor, context);
        var edited = EditedFromOrigin(input, s);
        var persistence = Persistence(input, s, edited, context);

        var persistedFactor = persistence.Mode == "base" ? 1m : s.Factor;
        var persistedQuantity = persistence.Quantity.Value;
        var lineSubtotal = input.AllocatedSubtotal ?? persistedQuantity * persistence.UnitPrice.Value;
        var discount =
            input.AllocatedDiscount ?? PurchaseInvoiceDetail.DiscountAmountOf(lineSubtotal, input.DiscountPct);
        var (_, landedUnitCost) = PurchaseInvoiceDetail.CostsOf(
            PurchaseInvoiceDetail.OperationalCostBaseOf(lineSubtotal, discount),
            input.FreightAllocated + input.OtherCostsAllocated,
            BaseUnitQuantity.FromPresentation(persistedQuantity, persistedFactor),
            context.UnitCostDecimals
        );

        return new PurchaseLinePreviewDto(
            input.Key,
            s.PackagingLevelId,
            s.Factor,
            s.Quantity,
            s.UnitPrice,
            baseQuantity,
            s.BasePrice is { } price ? price : null,
            s.BasePriceDivisor is { } divisor ? divisor : null,
            s.OriginPackagingLevelId,
            s.OriginFactor,
            landedUnitCost,
            presentationQuantity,
            presentationIsExact,
            landedUnitCost * s.Factor,
            input.HasSupplierOrigin && input.XmlQuantity is { } xmlQuantity
                ? BaseUnitQuantity.FromPresentation(xmlQuantity, s.OriginFactor ?? s.Factor)
                : null,
            edited,
            persistence
        );
    }

    /// <summary>
    /// Forma de guardado: XML sin editar en la unidad del proveedor; manual o editada en la presentación
    /// solo si cantidad y precio se expresan exactos en ella (cantidad × factor reproduce la base y el
    /// precio cabe en su escala); si no, en unidad base (las XML, con la presentación base del ítem).
    /// </summary>
    private static PurchaseLinePersistenceDto Persistence(
        PurchaseLinePreviewInput input,
        State s,
        bool edited,
        PurchaseLinePackagingContext context
    )
    {
        PurchaseLinePersistenceDto AsIs(string mode) =>
            new(mode, s.Quantity, PersistedPrice(input, s.UnitPrice, context), s.PackagingLevelId);

        if (input.AllocatedSubtotal is not null || (input.HasSupplierOrigin && !edited))
            return AsIs("document");

        var baseQuantity = BaseQuantityOf(s);
        var (price, divisor) = BasePriceOf(s);
        if (s.PackagingLevelId is null || s.Factor == 1m)
            return new(
                "presentation",
                baseQuantity / s.Factor,
                PersistedPrice(input, price * s.Factor / divisor, context),
                s.PackagingLevelId
            );

        var presentationPrice = price * s.Factor / divisor;
        if (
            IsExactPresentationQuantity(baseQuantity, s.Factor, context)
            && presentationPrice * divisor == price * s.Factor
            && DecimalScale.Fits(presentationPrice, context.PurchaseUnitPriceDecimals)
        )
            return new("presentation", baseQuantity / s.Factor, presentationPrice, s.PackagingLevelId);

        // XML sin presentación base conocida: sin ella el guardado aplicaría la presentación aprendida.
        if (input.HasSupplierOrigin && context.BaseUnitPackagingLevelId is null)
            return AsIs("presentation");
        return new(
            "base",
            baseQuantity,
            PersistedPrice(input, price / divisor, context),
            input.HasSupplierOrigin ? context.BaseUnitPackagingLevelId : null
        );
    }

    // ── Reglas ──────────────────────────────────────────────────────────

    private static decimal BaseQuantityOf(State s) =>
        s.BaseQuantity ?? BaseUnitQuantity.FromPresentation(s.Quantity, s.Factor);

    /// <summary>Precio base como fracción: el autoritativo, o el de la presentación ÷ su factor.</summary>
    private static (decimal Price, decimal Divisor) BasePriceOf(State s) =>
        s.BasePrice is { } price ? (price, s.BasePriceDivisor ?? 1m) : (s.UnitPrice, s.Factor);

    /// <summary>
    /// La línea ya no coincide con el documento del proveedor: cantidad base frente a cantidad del
    /// documento × factor de origen, y precio base frente a precio del documento ÷ factor de origen
    /// (comparado en productos cruzados, sin dividir).
    /// </summary>
    private static bool EditedFromOrigin(PurchaseLinePreviewInput input, State s)
    {
        if (!input.HasSupplierOrigin || input.XmlQuantity is not { } xmlQuantity || input.XmlUnitPrice is not { } xmlPrice)
            return false;
        var originFactor = s.OriginFactor ?? s.Factor;
        var (price, divisor) = BasePriceOf(s);
        return BaseQuantityOf(s) != BaseUnitQuantity.FromPresentation(xmlQuantity, originFactor)
            || price * originFactor != xmlPrice * divisor;
    }

    /// <summary>La cantidad base se expresa exacta en la presentación, en la escala de cantidad de la política.</summary>
    private static bool IsExactPresentationQuantity(
        decimal baseQuantity,
        decimal factor,
        PurchaseLinePackagingContext context
    )
    {
        var quantity = baseQuantity / factor;
        return DecimalScale.Fits(quantity, context.QuantityDecimals)
            && BaseUnitQuantity.FromPresentation(quantity, factor) == baseQuantity;
    }

    /// <summary>Precio que persiste el guardado: el del documento si coincide; si no, a su escala.</summary>
    private static decimal PersistedPrice(
        PurchaseLinePreviewInput input,
        decimal unitPrice,
        PurchaseLinePackagingContext context
    ) =>
        input.XmlUnitPrice == unitPrice
            ? unitPrice
            : PurchaseUnitPriceScale.Normalize(unitPrice, context.PurchaseUnitPriceDecimals);

    private static PurchaseLinePreviewResultDto Failure(PurchaseLinePreviewInput input, string error) =>
        new(input.Key, null, error);
}
