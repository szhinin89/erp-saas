using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Purchases;
using ERP.Domain.Modules.SriCatalogs.Enums;

namespace ERP.Domain.Common;

/// <summary>
/// Single source of truth for Ecuador SRI tax arithmetic. Lives in Domain.Common (alongside
/// FiscalPrecision) because it is a cross-module authority shared by Sales and Purchases — neither
/// module owns it. Every tax rule exists once, as a private primitive reused by both entry points:
/// percentage tax = base × rate/100 (<see cref="ApplyPercentage"/>), IVA base = base + ICE
/// (<see cref="VatBase"/>), specific tax = unit value × base units.
/// <list type="bullet">
/// <item><see cref="Compute"/> — contract consumed by Purchases (PurchaseInvoiceDetail,
/// PurchaseCreditNote) to record the supplier's fiscal values from an already declared base. Unchanged
/// behaviour (ADR-053 §9), pinned by SriTaxCalculatorComputeCharacterizationTests.</item>
/// <item><see cref="CalculateLine"/> / <see cref="CalculateDocument"/> — sales calculation (ADR-053):
/// the official formula in exact decimal arithmetic. The exact line amounts are the only commercial
/// authority: they are persisted and every later amount derives from them.</item>
/// <item><see cref="DeclareDocument"/> — the declared (monetary) amounts of a sales fiscal document,
/// projected from its exact lines, whether just calculated or read back from persistence.</item>
/// <item><see cref="AllocatePending"/> — sales return amounts (ADR-053 §15): the share of the original
/// line's pending declared balance, so credit notes never refund more than the invoice declared.</item>
/// </list>
/// </summary>
public static class SriTaxCalculator
{
    /// <summary>Unidad monetaria fiscal (0.01), derivada de <see cref="FiscalPrecision.TaxAmount"/>.</summary>
    private static readonly decimal FiscalUnit = FiscalUnitOf(FiscalPrecision.TaxAmount);

    public static (decimal IceAmount, decimal VatAmount, decimal TaxInclusive) Compute(
        decimal taxableBase,
        decimal vatRate,
        decimal iceRate
    )
    {
        var ice =
            iceRate > 0
                ? Math.Round(ApplyPercentage(taxableBase, iceRate), FiscalPrecision.TaxAmount, MidpointRounding.AwayFromZero)
                : 0m;
        var vat =
            vatRate > 0
                ? Math.Round(
                    ApplyPercentage(VatBase(taxableBase, ice), vatRate),
                    FiscalPrecision.TaxAmount,
                    MidpointRounding.AwayFromZero
                )
                : 0m;
        return (ice, vat, Math.Round(taxableBase + ice + vat, FiscalPrecision.TaxAmount, MidpointRounding.AwayFromZero));
    }

    /// <summary>
    /// ADR-053 §3 — fórmula oficial de una línea de venta, en aritmética decimal exacta y sin ningún
    /// redondeo: bruto = precio × cantidad; descuento = bruto × % / 100; base = bruto − descuento;
    /// ICE e IRBPNR porcentual = base × tarifa / 100, específico = valor unitario × unidades base;
    /// IVA = (base + ICE) × tarifa / 100; total = base + ICE + IVA + IRBPNR.
    /// <para>Cantidad, precio y porcentaje fuera de la escala de la política se rechazan (nunca se
    /// redondean). Un resultado que no cabe en la precisión exacta
    /// (<see cref="FiscalPrecision.ExactAmount"/> decimales, valor menor que
    /// <see cref="FiscalPrecision.ExactAmountLimit"/>) se rechaza: el cálculo nunca pierde precisión
    /// en silencio.</para>
    /// </summary>
    public static FiscalExactLine CalculateLine(FiscalLineInput line, FiscalOperationalScale scale)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(scale);
        EnsureScaleDigits(scale);
        var n = line.LineNumber;
        EnsureScale(line.Quantity, scale.QuantityDecimals, n, "la cantidad");
        // ADR-053 §21 — la cantidad base es el producto exacto cantidad × factor: su escala es la de
        // BaseUnitQuantity, no la de la cantidad capturada.
        EnsureScale(line.QuantityInBaseUom, BaseUnitQuantity.Decimals, n, "la cantidad en unidad base");
        EnsureScale(line.UnitPrice, scale.UnitPriceDecimals, n, "el precio unitario");
        EnsureScale(line.DiscountPct, scale.PercentageDecimals, n, "el descuento");
        if (line.Quantity <= 0 || line.QuantityInBaseUom <= 0)
            throw new DomainRuleViolationException($"Línea {n}: la cantidad debe ser mayor que cero.");
        if (line.UnitPrice < 0)
            throw new DomainRuleViolationException($"Línea {n}: el precio unitario no puede ser negativo.");
        if (line.DiscountPct is < 0 or > 100)
            throw new DomainRuleViolationException($"Línea {n}: el descuento debe estar entre 0 y 100.");
        if (line.Vat is null || string.IsNullOrWhiteSpace(line.Vat.RateCode))
            throw new DomainRuleViolationException($"Línea {n}: el código IVA es obligatorio.");
        if (line.Vat.Rate < 0)
            throw new DomainRuleViolationException($"Línea {n}: la tarifa IVA no puede ser negativa.");

        var gross = ExactProduct(line.Quantity, line.UnitPrice, n, "el bruto (cantidad × precio)");
        var discount = ExactPercentage(gross, line.DiscountPct, n, "el descuento");
        var lineBase = ExactAmount(gross - discount, n, "la base");
        var ice = ToExactSpecialTax(SriTaxCategoryCodes.Ice, line.Ice, lineBase, line.QuantityInBaseUom, n);
        var irbpnr = ToExactSpecialTax(SriTaxCategoryCodes.Irbpnr, line.Irbpnr, lineBase, line.QuantityInBaseUom, n);
        var vatBase = ExactAmount(VatBase(lineBase, ice?.Amount ?? 0m), n, "la base del IVA");
        var vat = new ExactTax(
            SriTaxCategoryCodes.Vat,
            line.Vat.RateCode,
            SriTaxCalculationType.Percentage,
            line.Vat.Rate,
            null,
            ExactPercentage(vatBase, line.Vat.Rate, n, "el IVA")
        );

        var exactLine = ToExactLine(n, gross, discount, lineBase, [vat, .. new[] { ice, irbpnr }.OfType<ExactTax>()]);
        ExactAmount(exactLine.Total, n, "el total");
        return exactLine;
    }

    /// <summary>
    /// ADR-053 — calcula un documento de venta: la fórmula oficial por línea
    /// (<see cref="CalculateLine"/>) y su proyección declarada (<see cref="DeclareDocument"/>), en una
    /// única ejecución. El número de línea debe ser único.
    /// </summary>
    public static FiscalDocumentResult CalculateDocument(
        IReadOnlyList<FiscalLineInput> lines,
        FiscalOperationalScale scale
    )
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(scale);
        EnsureUniqueLineNumbers(lines.Select(l => l.LineNumber));
        return DeclareDocument(lines.Select(l => CalculateLine(l, scale)).ToList());
    }

    /// <summary>
    /// ADR-053 — importes declarados (monetarios, escala <see cref="FiscalPrecision.TaxAmount"/>) de un
    /// documento fiscal de venta, proyectados de sus líneas exactas (la única autoridad) sin
    /// modificarlas: cada importe del documento es un único redondeo fiscal de la suma exacta de sus
    /// líneas — base y descuento por celda tributaria (misma tarifa de IVA, ICE e IRBPNR), cada impuesto
    /// por (código, codigoPorcentaje) —; el detalle declarado es el reparto de esos importes entre las
    /// líneas (cada componente es su exacto redondeado hacia abajo o hacia arriba al centavo y cada
    /// columna suma su importe del documento, <see cref="BalanceLineTotals"/>). Es una función
    /// determinista de las líneas exactas: proyectar las mismas líneas persistidas reproduce los mismos
    /// importes declarados, y unas líneas cuyos importes exactos ya son centavos se declaran tal cual.
    /// <para>La conciliación entre el total declarado y el redondeo del total exacto
    /// (<see cref="FiscalExactDocument.RoundedTotal"/>) está pendiente de decisión (ADR-053).</para>
    /// </summary>
    public static FiscalDocumentResult DeclareDocument(IReadOnlyList<FiscalExactLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        EnsureUniqueLineNumbers(lines.Select(l => l.LineNumber));
        foreach (var line in lines)
            EnsureExactLine(line);
        var exact = ToExactDocument(lines);

        var iceGroups = Consolidate(lines, l => TaxOf(l, SriTaxCategoryCodes.Ice));
        var irbpnrGroups = Consolidate(lines, l => TaxOf(l, SriTaxCategoryCodes.Irbpnr));
        // El IVA consolida el IVA exacto de cada línea, calculado sobre su ICE exacto (ADR-053 §2).
        var vatGroups = Consolidate(lines, Vat);

        // Base: un redondeo de la suma exacta por celda tributaria. Descuento de la celda =
        // r2(Σ bruto exacto) − base declarada: sin descuentos ficticios.
        var baseCells = ConsolidateAmounts(lines, l => l.TaxableBase, cellBase: null);
        var discountCells = ConsolidateAmounts(lines, l => l.DiscountAmount, cellBase: baseCells);

        // Reparto conjunto: el descuento no forma parte del total de la línea.
        BalanceLineTotals(
            lines.Select(l => l.LineNumber).ToList(),
            lines.ToDictionary(l => l.LineNumber, l => l.Total),
            [.. baseCells, .. iceGroups.Concat(irbpnrGroups).Concat(vatGroups).Select(g => g.Column)]
        );

        var lineResults = lines
            .Select(l =>
            {
                var lineBase = AllocatedAmount(baseCells, l.LineNumber);
                var discount = AllocatedAmount(discountCells, l.LineNumber);
                var iceAmount = AllocatedAmount(iceGroups, l.LineNumber) ?? 0m;
                var taxes = new List<FiscalTaxResult>
                {
                    ToTaxResult(Vat(l), lineBase, iceAmount, AllocatedAmount(vatGroups, l.LineNumber)!.Value),
                };
                if (TaxOf(l, SriTaxCategoryCodes.Ice) is { } ice)
                    taxes.Add(ToTaxResult(ice, lineBase, iceAmount, iceAmount));
                if (TaxOf(l, SriTaxCategoryCodes.Irbpnr) is { } irbpnr)
                    taxes.Add(ToTaxResult(irbpnr, lineBase, iceAmount, AllocatedAmount(irbpnrGroups, l.LineNumber)!.Value));
                return new FiscalLineResult(
                    l.LineNumber,
                    lineBase + discount,
                    discount,
                    lineBase,
                    taxes.OrderBy(t => t.TaxCode, StringComparer.Ordinal).ToList()
                );
            })
            .ToList();

        var taxGroups = Summarize(lineResults);
        foreach (var consolidated in iceGroups.Concat(irbpnrGroups).Concat(vatGroups))
            if (
                taxGroups.Single(g => g.TaxCode == consolidated.Tax.TaxCode && g.RateCode == consolidated.Tax.RateCode).Amount
                != consolidated.Amount
            )
                throw new InvalidOperationException(
                    $"Invariante violada: el reparto del impuesto {consolidated.Tax.TaxCode}/{consolidated.Tax.RateCode} no suma su importe consolidado."
                );

        var subtotal = lineResults.Sum(l => l.TaxableBase);
        var totalTax = taxGroups.Sum(g => g.Amount);
        return new FiscalDocumentResult(
            exact,
            lineResults,
            taxGroups,
            lineResults.Sum(l => l.GrossAmount),
            lineResults.Sum(l => l.DiscountAmount),
            subtotal,
            totalTax,
            subtotal + totalTax
        );
    }

    /// <summary>
    /// ADR-053 — línea exacta reconstruida de sus importes persistidos (factura, devolución o pedido),
    /// sin recalcular: descuento, base comercial e importe exacto de cada impuesto. Cada impuesto
    /// recibe su base con la misma regla que el cálculo (<see cref="TaxBase"/>): IVA = base + ICE;
    /// específico = unidades base; ICE/IRBPNR porcentual = base. El bruto es base + descuento.
    /// </summary>
    public static FiscalExactLine PersistedLine(
        int lineNumber,
        decimal discountAmount,
        decimal taxableBase,
        decimal baseUnits,
        IReadOnlyList<FiscalPersistedTax> taxes
    )
    {
        ArgumentNullException.ThrowIfNull(taxes);
        return ToExactLine(
            lineNumber,
            taxableBase + discountAmount,
            discountAmount,
            taxableBase,
            taxes
                .Select(t => new ExactTax(
                    t.TaxCode,
                    t.RateCode,
                    t.CalculationType,
                    t.Rate,
                    t.CalculationType == SriTaxCalculationType.Specific ? baseUnits : null,
                    t.Amount
                ))
                .ToList()
        );
    }

    /// <summary>
    /// ADR-053 §7/§15 — asigna a una devolución de <paramref name="quantity"/> unidades la parte del
    /// saldo declarado pendiente de la línea original (importes declarados de la factura −
    /// devoluciones autorizadas). La Nota de Crédito reembolsa importes monetarios ya declarados: cada
    /// componente (descuento, base y cada impuesto por código y tarifa) = r2(saldo pendiente × cantidad
    /// devuelta / cantidad pendiente) y devolver la cantidad pendiente completa asigna exactamente el
    /// saldo, de modo que Σ devoluciones = importes declarados de la factura. Nunca recalcula desde el
    /// precio ni desde el catálogo vigente, y ningún componente asignado supera su saldo.
    /// </summary>
    public static FiscalLineBalance AllocatePending(FiscalLineBalance pending, decimal quantity)
    {
        ArgumentNullException.ThrowIfNull(pending);
        if (quantity <= 0m)
            throw new ArgumentOutOfRangeException(
                nameof(quantity),
                "La cantidad devuelta debe ser mayor a cero."
            );
        if (quantity > pending.Quantity)
            throw new DomainRuleViolationException(
                $"La cantidad devuelta ({quantity}) excede la cantidad pendiente de devolución ({pending.Quantity})."
            );
        if (quantity == pending.Quantity)
            return pending;

        var assigned = new FiscalLineBalance(
            quantity,
            Math.Round(pending.DiscountAmount * quantity / pending.Quantity, FiscalPrecision.TaxAmount, MidpointRounding.AwayFromZero),
            Math.Round(pending.TaxableBase * quantity / pending.Quantity, FiscalPrecision.TaxAmount, MidpointRounding.AwayFromZero),
            pending
                .Taxes.Select(t => t with
                {
                    Amount = Math.Round(t.Amount * quantity / pending.Quantity, FiscalPrecision.TaxAmount, MidpointRounding.AwayFromZero),
                })
                .ToList()
        );
        if (
            assigned.DiscountAmount > pending.DiscountAmount
            || assigned.TaxableBase > pending.TaxableBase
            || assigned.Taxes.Any(t => t.Amount > pending.AmountOf(t.TaxCode, t.RateCode))
        )
            throw new DomainRuleViolationException(
                "La devolución excede el saldo pendiente de la línea original; devuelva la cantidad pendiente completa."
            );
        return assigned;
    }

    /// <summary>
    /// ADR-053 §15 — saldo declarado de una línea en la proyección declarada de su documento: cantidad,
    /// descuento, base e impuestos tal como se emitieron. Punto de partida de las devoluciones.
    /// </summary>
    public static FiscalLineBalance DeclaredBalance(FiscalLineResult declared, decimal quantity)
    {
        ArgumentNullException.ThrowIfNull(declared);
        return new FiscalLineBalance(
            quantity,
            declared.DiscountAmount,
            declared.TaxableBase,
            declared.Taxes.Select(t => new FiscalTaxBalance(t.TaxCode, t.RateCode, t.Amount)).ToList()
        );
    }

    /// <summary>
    /// ADR-053 etapa 7 — precio unitario sin impuestos, a la escala de precio de la política, cuyo
    /// resultado oficial para <paramref name="line"/> (su cantidad y configuración tributaria) se
    /// acerca a <paramref name="targetTotal"/>. Candidato = inverso de la fórmula exacta (el total
    /// exacto es lineal en el precio: base, porcentajes e IVA sobre base + ICE; los específicos
    /// son constantes), redondeado una vez a la escala de precio; el resultado se calcula después con
    /// <see cref="CalculateDocument"/>. Nunca se ajusta el precio para forzar el total: si el resultado
    /// oficial difiere del objetivo, <see cref="FiscalUnitPriceQuote.Representable"/> es falso.
    /// </summary>
    public static FiscalUnitPriceQuote QuoteUnitPriceForTotal(
        decimal targetTotal,
        FiscalLineInput line,
        FiscalOperationalScale scale
    )
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(scale);
        if (targetTotal <= 0m)
            throw new DomainRuleViolationException("El precio final debe ser mayor que cero.");

        var fixedPart = CalculateLine(line with { UnitPrice = 0m }, scale).Total;
        var perUnitPrice = CalculateLine(line with { UnitPrice = 1m }, scale).Total - fixedPart;
        if (perUnitPrice <= 0m)
            throw new DomainRuleViolationException(
                "La línea no admite derivar el precio desde el total (cantidad o descuento nulos)."
            );
        var unitPrice = Math.Round(
            (targetTotal - fixedPart) / perUnitPrice,
            scale.UnitPriceDecimals,
            MidpointRounding.AwayFromZero
        );
        if (unitPrice < 0m)
            throw new DomainRuleViolationException(
                $"El precio final {targetTotal} es menor que los impuestos fijos de la línea."
            );

        FiscalDocumentResult Official(decimal price) => CalculateDocument([line with { UnitPrice = price }], scale);
        var result = Official(unitPrice);
        if (result.Total == targetTotal)
            return new FiscalUnitPriceQuote(unitPrice, result, true);

        // El redondeo del inverso exacto puede no reproducir el objetivo aunque otro precio de la
        // escala sí lo haga. El total oficial es no decreciente en el precio (cada importe se
        // redondea de forma monótona), así que el precio más cercano que lo reproduce, si existe,
        // está en el tramo donde el total cruza el objetivo: se busca con el motor oficial, por
        // bisección, dentro del margen en que el total exacto varía más que el redondeo posible.
        var step = FiscalUnitOf(scale.UnitPriceDecimals);
        var reach = (long)decimal.Ceiling(RepresentabilityMargin / (perUnitPrice * step)) + 1;
        var origin = (long)(unitPrice / step);
        var upward = result.Total < targetTotal;
        var (low, high) = upward ? (origin + 1, origin + reach) : (Math.Max(origin - reach, 0), origin - 1);
        // Hacia arriba: el primer precio con total ≥ objetivo; hacia abajo: el último con total ≤ objetivo.
        long? boundary = null;
        while (low <= high)
        {
            var middle = low + (high - low) / 2;
            var total = Official(middle * step).Total;
            if (upward ? total >= targetTotal : total <= targetTotal)
            {
                boundary = middle;
                if (upward)
                    high = middle - 1;
                else
                    low = middle + 1;
            }
            else if (upward)
                low = middle + 1;
            else
                high = middle - 1;
        }
        if (boundary is { } units && Official(units * step) is { } candidate && candidate.Total == targetTotal)
            return new FiscalUnitPriceQuote(units * step, candidate, true);
        return new FiscalUnitPriceQuote(unitPrice, result, false);
    }

    /// <summary>
    /// Variación del total exacto que supera la máxima diferencia posible entre el total oficial y el
    /// exacto de una línea (un medio centavo por cada importe redondeado: base, ICE, IVA, IRBPNR).
    /// </summary>
    private const decimal RepresentabilityMargin = 0.05m;

    /// <summary>
    /// Resumen tributario por (código, codigoPorcentaje): Σ bases declaradas y Σ importes de las
    /// líneas. Único punto de consolidación de lo declarado.
    /// </summary>
    public static IReadOnlyList<FiscalTaxGroupResult> Summarize(IEnumerable<FiscalLineResult> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return lines
            .SelectMany(l => l.Taxes)
            .GroupBy(t => (t.TaxCode, t.RateCode))
            .Select(g =>
            {
                var first = g.First();
                if (g.Any(t => t.CalculationType != first.CalculationType || t.Rate != first.Rate))
                    throw new DomainRuleViolationException(
                        $"El impuesto {first.TaxCode} con código '{first.RateCode}' tiene tarifas distintas en el mismo documento."
                    );
                return new FiscalTaxGroupResult(
                    first.TaxCode,
                    first.RateCode,
                    first.CalculationType,
                    first.Rate,
                    g.Sum(t => t.TaxableBase),
                    g.Sum(t => t.Amount)
                );
            })
            .OrderBy(g => g.TaxCode, StringComparer.Ordinal)
            .ThenBy(g => g.RateCode, StringComparer.Ordinal)
            .ToList();
    }

    // ── Primitivas únicas ───────────────────────────────────────────────

    private static decimal ApplyPercentage(decimal amount, decimal ratePct) => amount * ratePct / 100m;

    private static decimal VatBase(decimal taxableBase, decimal iceAmount) => taxableBase + iceAmount;

    /// <summary>
    /// Base de un impuesto de la línea (ADR-053 §3, etapa 5): IVA = base + ICE (O4); IRBPNR
    /// específico = unidades base (O7); ICE e IRBPNR porcentual = base comercial (O3). Regla única
    /// para la capa exacta (base e ICE exactos) y la declarada (base e ICE declarados).
    /// </summary>
    private static decimal TaxBase(
        string taxCode,
        SriTaxCalculationType calculationType,
        decimal lineBase,
        decimal iceAmount,
        decimal? specificUnits
    ) =>
        taxCode switch
        {
            SriTaxCategoryCodes.Vat => VatBase(lineBase, iceAmount),
            SriTaxCategoryCodes.Irbpnr when calculationType == SriTaxCalculationType.Specific =>
                specificUnits
                    ?? throw new InvalidOperationException(
                        "Invariante violada: el IRBPNR específico no tiene unidades base."
                    ),
            _ => lineBase,
        };

    private static decimal FloorFiscal(decimal amount) => decimal.Floor(amount / FiscalUnit) * FiscalUnit;

    private static decimal FiscalUnitOf(int decimals)
    {
        var unit = 1m;
        for (var i = 0; i < decimals; i++)
            unit /= 10m;
        return unit;
    }

    // ── Precisión exacta (ADR-053) ──────────────────────────────────────
    // decimal representa sin pérdida todo valor de hasta 28 dígitos significativos. Un importe
    // exacto tiene como máximo FiscalPrecision.ExactAmount decimales y es menor que
    // FiscalPrecision.ExactAmountLimit (28 dígitos). Un producto cuyos operandos suman como máximo
    // ExactAmount decimales tiene a lo sumo ExactAmount decimales; si además es menor que el límite,
    // decimal lo calculó exactamente. Si decimal tuvo que redondearlo, el valor supera el límite y se
    // rechaza. Nada se redondea en silencio.

    private static decimal ExactProduct(decimal a, decimal b, int lineNumber, string field)
    {
        EnsureExactOperands(DecimalScale.Decimals(a) + DecimalScale.Decimals(b), lineNumber, field);
        return ExactAmount(a * b, lineNumber, field);
    }

    private static decimal ExactPercentage(decimal amount, decimal ratePct, int lineNumber, string field)
    {
        // ÷ 100 agrega dos decimales al producto.
        EnsureExactOperands(DecimalScale.Decimals(amount) + DecimalScale.Decimals(ratePct) + 2, lineNumber, field);
        return ExactAmount(ApplyPercentage(amount, ratePct), lineNumber, field);
    }

    private static void EnsureExactOperands(int decimals, int lineNumber, string field)
    {
        if (decimals > FiscalPrecision.ExactAmount)
            throw new DomainRuleViolationException(
                $"Línea {lineNumber}: {field} requiere {decimals} decimales; el cálculo exacto admite hasta {FiscalPrecision.ExactAmount}."
            );
    }

    private static decimal ExactAmount(decimal value, int lineNumber, string field)
    {
        if (!DecimalScale.Fits(value, FiscalPrecision.ExactAmount) || Math.Abs(value) >= FiscalPrecision.ExactAmountLimit)
            throw new DomainRuleViolationException(
                $"Línea {lineNumber}: {field} ({value}) excede la capacidad del cálculo exacto ({FiscalPrecision.ExactAmount} decimales y valores menores que {FiscalPrecision.ExactAmountLimit})."
            );
        return value;
    }

    /// <summary>Suma exacta: cada suma parcial debe caber en la capacidad exacta.</summary>
    private static decimal ExactSum(IEnumerable<decimal> values, string field)
    {
        var sum = 0m;
        foreach (var value in values)
        {
            sum += value;
            if (Math.Abs(sum) >= FiscalPrecision.ExactAmountLimit)
                throw new DomainRuleViolationException(
                    $"El documento: {field} excede la capacidad del cálculo exacto (valores menores que {FiscalPrecision.ExactAmountLimit})."
                );
        }
        return sum;
    }

    // ── Capa exacta ─────────────────────────────────────────────────────

    /// <summary>Impuesto exacto en construcción (sin su base, que depende de la línea).</summary>
    private sealed record ExactTax(
        string TaxCode,
        string RateCode,
        SriTaxCalculationType CalculationType,
        decimal Rate,
        decimal? SpecificUnits,
        decimal Amount
    );

    private static FiscalExactLine ToExactLine(
        int lineNumber,
        decimal gross,
        decimal discount,
        decimal lineBase,
        IReadOnlyList<ExactTax> taxes
    )
    {
        var ice = taxes.Where(t => t.TaxCode == SriTaxCategoryCodes.Ice).Sum(t => t.Amount);
        return new FiscalExactLine(
            lineNumber,
            gross,
            discount,
            lineBase,
            taxes
                .Select(t => new FiscalExactTax(
                    t.TaxCode,
                    t.RateCode,
                    t.CalculationType,
                    t.Rate,
                    TaxBase(t.TaxCode, t.CalculationType, lineBase, ice, t.SpecificUnits),
                    t.SpecificUnits,
                    t.Amount
                ))
                .OrderBy(t => t.TaxCode, StringComparer.Ordinal)
                .ToList()
        );
    }

    private static ExactTax? ToExactSpecialTax(
        string taxCode,
        FiscalSpecialTaxInput? input,
        decimal exactBase,
        decimal baseUnits,
        int lineNumber
    )
    {
        if (input is null)
            return null;
        if (string.IsNullOrWhiteSpace(input.RateCode))
            throw new DomainRuleViolationException(
                $"Línea {lineNumber}: el código del impuesto {taxCode} es obligatorio."
            );

        switch (input.CalculationType)
        {
            case SriTaxCalculationType.Percentage:
                var pct =
                    input.Percentage
                    ?? throw new DomainRuleViolationException(
                        $"Línea {lineNumber}: el impuesto {taxCode} '{input.RateCode}' no tiene porcentaje en el catálogo."
                    );
                if (pct < 0)
                    throw new DomainRuleViolationException(
                        $"Línea {lineNumber}: el porcentaje del impuesto {taxCode} no puede ser negativo."
                    );
                return new ExactTax(
                    taxCode,
                    input.RateCode,
                    input.CalculationType,
                    pct,
                    null,
                    ExactPercentage(exactBase, pct, lineNumber, $"el impuesto {taxCode}")
                );
            case SriTaxCalculationType.Specific:
                var unitValue =
                    input.UnitValue
                    ?? throw new DomainRuleViolationException(
                        $"Línea {lineNumber}: el impuesto {taxCode} '{input.RateCode}' no tiene valor unitario en el catálogo."
                    );
                if (unitValue < 0)
                    throw new DomainRuleViolationException(
                        $"Línea {lineNumber}: el valor unitario del impuesto {taxCode} no puede ser negativo."
                    );
                return new ExactTax(
                    taxCode,
                    input.RateCode,
                    input.CalculationType,
                    unitValue,
                    baseUnits,
                    ExactProduct(unitValue, baseUnits, lineNumber, $"el impuesto {taxCode}")
                );
            default:
                throw new DomainRuleViolationException(
                    $"Línea {lineNumber}: el impuesto {taxCode} '{input.RateCode}' de cálculo {input.CalculationType} no habilita cálculo operativo."
                );
        }
    }

    /// <summary>
    /// Valida una línea exacta (calculada o leída de persistencia): un IVA, a lo sumo un ICE y un
    /// IRBPNR, ningún otro impuesto, importes no negativos dentro de la capacidad exacta y bruto =
    /// base + descuento.
    /// </summary>
    private static void EnsureExactLine(FiscalExactLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var n = line.LineNumber;
        if (line.Taxes.Count(t => t.TaxCode == SriTaxCategoryCodes.Vat) != 1)
            throw new InvalidOperationException($"Invariante violada: la línea {n} debe tener exactamente un IVA.");
        foreach (var code in new[] { SriTaxCategoryCodes.Ice, SriTaxCategoryCodes.Irbpnr })
            if (line.Taxes.Count(t => t.TaxCode == code) > 1)
                throw new InvalidOperationException($"Invariante violada: la línea {n} tiene más de un impuesto {code}.");
        if (line.Taxes.Any(t => t.TaxCode is not (SriTaxCategoryCodes.Vat or SriTaxCategoryCodes.Ice or SriTaxCategoryCodes.Irbpnr)))
            throw new InvalidOperationException($"Invariante violada: la línea {n} tiene un impuesto no admitido en ventas.");
        if (line.GrossAmount != line.TaxableBase + line.DiscountAmount)
            throw new InvalidOperationException($"Invariante violada: en la línea {n} el bruto no es base + descuento.");
        if (line.DiscountAmount < 0m || line.TaxableBase < 0m || line.Taxes.Any(t => t.Amount < 0m))
            throw new InvalidOperationException($"Invariante violada: la línea {n} tiene importes negativos.");
        ExactAmount(line.GrossAmount, n, "el bruto");
        ExactAmount(line.DiscountAmount, n, "el descuento");
        ExactAmount(line.TaxableBase, n, "la base");
        foreach (var tax in line.Taxes)
        {
            ExactAmount(tax.Amount, n, $"el impuesto {tax.TaxCode}");
            ExactAmount(tax.TaxableBase, n, $"la base del impuesto {tax.TaxCode}");
        }
        ExactAmount(line.Total, n, "el total");
    }

    /// <summary>Documento exacto: cada importe es la suma exacta de sus líneas, sin redondeos ni traslados.</summary>
    private static FiscalExactDocument ToExactDocument(IReadOnlyList<FiscalExactLine> lines)
    {
        var taxGroups = lines
            .SelectMany(l => l.Taxes)
            .GroupBy(t => (t.TaxCode, t.RateCode))
            .Select(g =>
            {
                var first = g.First();
                return new FiscalExactTaxGroup(
                    first.TaxCode,
                    first.RateCode,
                    first.CalculationType,
                    first.Rate,
                    ExactSum(g.Select(t => t.TaxableBase), $"la base del impuesto {first.TaxCode}/{first.RateCode}"),
                    ExactSum(g.Select(t => t.Amount), $"el impuesto {first.TaxCode}/{first.RateCode}")
                );
            })
            .OrderBy(g => g.TaxCode, StringComparer.Ordinal)
            .ThenBy(g => g.RateCode, StringComparer.Ordinal)
            .ToList();

        return new FiscalExactDocument(
            lines,
            taxGroups,
            ExactSum(lines.Select(l => l.GrossAmount), "el bruto"),
            ExactSum(lines.Select(l => l.DiscountAmount), "el descuento"),
            ExactSum(lines.Select(l => l.TaxableBase), "el subtotal"),
            ExactSum(lines.Select(l => l.TotalTax), "el total de impuestos"),
            ExactSum(lines.Select(l => l.Total), "el total")
        );
    }

    private static FiscalExactTax Vat(FiscalExactLine line) =>
        line.Taxes.Single(t => t.TaxCode == SriTaxCategoryCodes.Vat);

    private static FiscalExactTax? TaxOf(FiscalExactLine line, string taxCode) =>
        line.Taxes.SingleOrDefault(t => t.TaxCode == taxCode);

    /// <summary>Celda tributaria: líneas con la misma tarifa de IVA, ICE e IRBPNR.</summary>
    private static (string Vat, string? Ice, string? Irbpnr) CellOf(FiscalExactLine line) =>
        (
            Vat(line).RateCode,
            TaxOf(line, SriTaxCategoryCodes.Ice)?.RateCode,
            TaxOf(line, SriTaxCategoryCodes.Irbpnr)?.RateCode
        );

    // ── Proyección declarada: consolidación y reparto ───────────────────

    /// <summary>
    /// Importe declarado del documento (una columna del reparto): r2(Σ exactos de sus líneas) y su
    /// reparto vigente por línea. Cada línea recibe su exacto redondeado hacia abajo o hacia arriba.
    /// </summary>
    private sealed class MonetaryColumn(IReadOnlyDictionary<int, decimal> exact, decimal amount)
    {
        public IReadOnlyDictionary<int, decimal> Exact { get; } = exact;
        public decimal Amount { get; } = amount;
        public Dictionary<int, decimal> Allocated { get; } = Allocate(exact, amount);

        /// <summary>La línea tiene la unidad superior (exacto con fracción, asignado al techo).</summary>
        public bool HoldsUnit(int line) =>
            Exact.TryGetValue(line, out var e) && Allocated[line] > FloorFiscal(e);

        /// <summary>La línea puede recibir la unidad (exacto con fracción, asignado al piso).</summary>
        public bool CanReceiveUnit(int line) =>
            Exact.TryGetValue(line, out var e) && FloorFiscal(e) != e && Allocated[line] == FloorFiscal(e);

        public void MoveUnit(int from, int to)
        {
            Allocated[from] -= FiscalUnit;
            Allocated[to] += FiscalUnit;
        }
    }

    private sealed record TaxGroup(FiscalExactTax Tax, MonetaryColumn Column)
    {
        public decimal Amount => Column.Amount;
    }

    private static List<TaxGroup> Consolidate(
        IReadOnlyList<FiscalExactLine> lines,
        Func<FiscalExactLine, FiscalExactTax?> select
    )
    {
        var groups = new List<TaxGroup>();
        foreach (
            var group in lines
                .Select(l => (Line: l, Tax: select(l)))
                .Where(x => x.Tax is not null)
                .GroupBy(x => x.Tax!.RateCode, StringComparer.Ordinal)
                .OrderBy(g => g.Key, StringComparer.Ordinal)
        )
        {
            var members = group.ToList();
            var first = members[0].Tax!;
            if (members.Any(m => m.Tax!.CalculationType != first.CalculationType || m.Tax.Rate != first.Rate))
                throw new DomainRuleViolationException(
                    $"El impuesto {first.TaxCode} con código '{group.Key}' tiene tarifas distintas en el mismo documento."
                );

            var exact = members.ToDictionary(m => m.Line.LineNumber, m => m.Tax!.Amount);
            groups.Add(
                new TaxGroup(
                    first,
                    new MonetaryColumn(
                        exact,
                        Math.Round(exact.Values.Sum(), FiscalPrecision.TaxAmount, MidpointRounding.AwayFromZero)
                    )
                )
            );
        }
        return groups;
    }

    /// <summary>
    /// Por celda tributaria: base declarada = r2(Σ bases exactas); descuento declarado (con
    /// <paramref name="cellBase"/>) = r2(Σ brutos exactos) − base declarada de la celda. Como
    /// |descuento declarado − Σ descuentos exactos| &lt; una unidad, el reparto por mayor residuo nunca
    /// asigna descuento a una línea que no lo tiene.
    /// </summary>
    private static List<MonetaryColumn> ConsolidateAmounts(
        IReadOnlyList<FiscalExactLine> lines,
        Func<FiscalExactLine, decimal> amount,
        IReadOnlyList<MonetaryColumn>? cellBase
    ) =>
        lines
            .GroupBy(CellOf)
            .OrderBy(g => g.Key.Vat, StringComparer.Ordinal)
            .ThenBy(g => g.Key.Ice, StringComparer.Ordinal)
            .ThenBy(g => g.Key.Irbpnr, StringComparer.Ordinal)
            .Select(cell =>
            {
                var exact = cell.ToDictionary(l => l.LineNumber, amount);
                var declared = cellBase is null
                    ? Math.Round(exact.Values.Sum(), FiscalPrecision.TaxAmount, MidpointRounding.AwayFromZero)
                    : Math.Round(cell.Sum(l => l.GrossAmount), FiscalPrecision.TaxAmount, MidpointRounding.AwayFromZero)
                        - cellBase.Single(c => c.Exact.ContainsKey(cell.First().LineNumber)).Amount;
                return new MonetaryColumn(exact, declared);
            })
            .ToList();

    /// <summary>
    /// ADR-053 §19 — reparto conjunto de la proyección declarada. Parte del mayor residuo de cada
    /// columna (válido: cada componente es su exacto al piso o al techo y cada columna suma su importe
    /// declarado) y traslada unidades declaradas entre líneas sin alterar ninguna columna ni ningún
    /// importe exacto: una cadena de traslados conecta la línea cuyo total declarado más excede su total
    /// exacto con la que más le falta. Cada traslado reduce estrictamente
    /// Σ (total declarado − total exacto)², por lo que termina. Determinista: líneas por número y
    /// columnas en orden fijo.
    /// </summary>
    private static void BalanceLineTotals(
        IReadOnlyList<int> lineNumbers,
        IReadOnlyDictionary<int, decimal> exactTotals,
        IReadOnlyList<MonetaryColumn> columns
    )
    {
        var ordered = lineNumbers.OrderBy(n => n).ToList();
        decimal Gap(int line) =>
            columns.Sum(c => c.Allocated.TryGetValue(line, out var a) ? a : 0m) - exactTotals[line];

        while (true)
        {
            var moved = false;
            foreach (var source in ordered.OrderByDescending(Gap).ThenBy(n => n))
            {
                // Búsqueda en anchura de líneas alcanzables con traslados de una unidad.
                var reachedBy = new Dictionary<int, (int From, MonetaryColumn Via)> { [source] = default };
                var expanded = new HashSet<MonetaryColumn>();
                var queue = new Queue<int>([source]);
                while (queue.Count > 0)
                {
                    var from = queue.Dequeue();
                    foreach (var column in columns)
                    {
                        if (expanded.Contains(column) || !column.HoldsUnit(from))
                            continue;
                        expanded.Add(column);
                        foreach (var to in ordered)
                            if (!reachedBy.ContainsKey(to) && column.CanReceiveUnit(to))
                            {
                                reachedBy[to] = (from, column);
                                queue.Enqueue(to);
                            }
                    }
                }

                var target = reachedBy.Keys.Where(n => n != source).OrderBy(Gap).ThenBy(n => n).Cast<int?>().FirstOrDefault();
                if (target is not { } to2 || Gap(source) - Gap(to2) <= FiscalUnit)
                    continue;
                for (var at = to2; at != source; at = reachedBy[at].From)
                    reachedBy[at].Via.MoveUnit(reachedBy[at].From, at);
                moved = true;
                break;
            }
            if (!moved)
                return;
        }
    }

    /// <summary>
    /// Mayor residuo: cada línea recibe su importe exacto truncado a la unidad fiscal y las unidades que
    /// faltan para el monto consolidado se asignan a los mayores restos; empate por número de línea.
    /// Para importes no negativos, 0 ≤ unidades faltantes ≤ número de líneas siempre (r2(Σx) está entre
    /// Σ truncados y Σ truncados + n unidades), de modo que Σ repartido = consolidado exactamente.
    /// </summary>
    private static Dictionary<int, decimal> Allocate(IReadOnlyDictionary<int, decimal> exact, decimal consolidated)
    {
        var shares = exact.OrderBy(e => e.Key).Select(e => (LineNumber: e.Key, Exact: e.Value)).ToList();
        var allocated = shares.Select(s => FloorFiscal(s.Exact)).ToArray();
        var missingUnits = (consolidated - allocated.Sum()) / FiscalUnit;
        if (missingUnits < 0 || missingUnits > shares.Count || missingUnits != decimal.Truncate(missingUnits))
            throw new InvalidOperationException(
                "Invariante violada: el monto consolidado no es repartible entre las líneas del grupo."
            );

        foreach (
            var index in Enumerable
                .Range(0, shares.Count)
                .OrderByDescending(i => shares[i].Exact - allocated[i])
                .ThenBy(i => shares[i].LineNumber)
                .Take((int)missingUnits)
        )
            allocated[index] += FiscalUnit;

        return shares.Select((s, i) => (s.LineNumber, Amount: allocated[i])).ToDictionary(x => x.LineNumber, x => x.Amount);
    }

    private static decimal? AllocatedAmount(IEnumerable<TaxGroup> groups, int lineNumber) =>
        groups.Select(g => g.Column.Allocated.TryGetValue(lineNumber, out var a) ? a : (decimal?)null).FirstOrDefault(a => a is not null);

    private static decimal AllocatedAmount(IEnumerable<MonetaryColumn> cells, int lineNumber) =>
        cells.Single(c => c.Exact.ContainsKey(lineNumber)).Allocated[lineNumber];

    private static FiscalTaxResult ToTaxResult(FiscalExactTax tax, decimal lineBase, decimal iceAmount, decimal amount) =>
        new(
            tax.TaxCode,
            tax.RateCode,
            tax.CalculationType,
            tax.Rate,
            TaxBase(tax.TaxCode, tax.CalculationType, lineBase, iceAmount, tax.SpecificUnits),
            tax.SpecificUnits,
            amount
        );

    // ── Precisión operativa ─────────────────────────────────────────────

    private static void EnsureUniqueLineNumbers(IEnumerable<int> lineNumbers)
    {
        var repeated = lineNumbers.GroupBy(n => n).FirstOrDefault(g => g.Count() > 1);
        if (repeated is not null)
            throw new DomainRuleViolationException(
                $"El número de línea {repeated.Key} está repetido en el documento."
            );
    }

    private static void EnsureScaleDigits(FiscalOperationalScale scale)
    {
        if (scale.QuantityDecimals is < 0 or > 28 || scale.UnitPriceDecimals is < 0 or > 28 || scale.PercentageDecimals is < 0 or > 28)
            throw new ArgumentOutOfRangeException(nameof(scale), "Escala operativa fuera de rango.");
    }

    /// <summary>SALES-OPERATIONAL-PRECISION-01: un valor fuera de la escala de la política se rechaza, nunca se redondea.</summary>
    private static void EnsureScale(decimal value, int decimals, int lineNumber, string field)
    {
        if (!DecimalScale.Fits(value, decimals))
            throw new DomainRuleViolationException(
                $"Línea {lineNumber}: {field} admite hasta {decimals} decimales."
            );
    }
}
