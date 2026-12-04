using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Purchases;
using ERP.Domain.Modules.SriCatalogs.Enums;

namespace ERP.Domain.Common;

/// <summary>
/// Single source of truth for Ecuador SRI tax arithmetic. Lives in Domain.Common (alongside
/// FiscalPrecision) because it is a cross-module authority shared by Sales and Purchases — neither
/// module owns it. Every tax rule exists once, as a private primitive reused by both entry points:
/// percentage tax = base × rate/100 (<see cref="ApplyPercentage"/>), IVA base = base + ICE
/// (<see cref="VatBase"/>), specific tax = unit value × base units. Definitive amounts are rounded with
/// the canonical form of data-standards.md (Math.Round with FiscalPrecision.TaxAmount and
/// MidpointRounding.AwayFromZero), without a rounding helper.
/// <list type="bullet">
/// <item><see cref="Compute"/> — contract consumed by Purchases (PurchaseInvoiceDetail,
/// PurchaseCreditNote) to record the supplier's fiscal values from an already declared base. Unchanged
/// behaviour (ADR-053 §9), pinned by SriTaxCalculatorComputeCharacterizationTests.</item>
/// <item><see cref="CalculateDocument"/> — sales document calculation (ADR-053 §19, definitive criterion):
/// exact internal arithmetic for every line and document amount; each declared amount is one fiscal
/// rounding of an exact document sum (base and discount per tax cell, each tax per code and rate); the
/// declared detail is the deterministic joint allocation of those amounts to the lines.</item>
/// <item><see cref="AllocatePending"/> — sales return allocation (ADR-053 §15): the share of the original
/// line's pending balance assigned to a returned quantity.</item>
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
    /// ADR-053 — calcula los importes definitivos de un documento de venta.
    /// <para>Capa interna (decimal exacto, sin redondeos): bruto = cantidad × precio; descuento =
    /// bruto × %/100; base = bruto − descuento; ICE/IRBPNR porcentual = base × tarifa/100; específico =
    /// valor unitario × unidades base; IVA = (base + ICE) × tarifa/100.</para>
    /// <para>Capa declarada (ADR-053 §19, criterio definitivo): cada importe del documento es un único
    /// redondeo fiscal de la suma exacta de sus líneas — base y descuento por celda tributaria (misma
    /// tarifa de IVA, ICE e IRBPNR), cada impuesto por (código, codigoPorcentaje). El detalle es el
    /// reparto conjunto de esos importes: cada componente de línea es su exacto redondeado hacia abajo
    /// o hacia arriba al centavo, cada columna suma exactamente su importe del documento y los centavos
    /// se ubican de modo que el total de cada línea quede lo más cerca posible de su total exacto
    /// (<see cref="BalanceLineTotals"/>). El bruto declarado de la línea es base + descuento.</para>
    /// <para>El resultado expone ambas capas de esta única ejecución: la exacta en
    /// <see cref="FiscalDocumentResult.Exact"/> (sin redondeos ni traslados) y la declarada en el resto
    /// de miembros. El reparto solo actúa sobre la capa declarada.</para>
    /// Cantidad, precio y porcentaje fuera de la escala de la política se rechazan; nunca se redondean.
    /// </summary>
    public static FiscalDocumentResult CalculateDocument(
        IReadOnlyList<FiscalLineInput> lines,
        FiscalOperationalScale scale
    )
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(scale);
        EnsureScaleDigits(scale);

        var repeated = lines.GroupBy(l => l.LineNumber).FirstOrDefault(g => g.Count() > 1);
        if (repeated is not null)
            throw new DomainRuleViolationException(
                $"El número de línea {repeated.Key} está repetido en el documento."
            );

        var exactLines = lines.Select(l => ToExactLine(l, scale)).ToList();

        var iceGroups = Consolidate(exactLines, l => l.Ice);
        var irbpnrGroups = Consolidate(exactLines, l => l.Irbpnr);

        // El IVA usa el ICE interno exacto (ADR-053 §2): su base no se redondea anticipadamente.
        var vatGroups = Consolidate(exactLines, l => l.Vat);

        // Base: un redondeo de la suma exacta por celda tributaria (ADR-053 §19). Descuento de la celda =
        // r2(Σ bruto exacto) − base declarada: el bruto declarado es siempre el redondeo de cantidad ×
        // precio (nunca otro precio implícito) y sin descuentos ficticios.
        var baseCells = ConsolidateAmounts(exactLines, l => l.TaxableBase, cellBase: null);
        var discountCells = ConsolidateAmounts(exactLines, l => l.DiscountAmount, cellBase: baseCells);

        // Reparto conjunto: el descuento no forma parte del total de la línea.
        BalanceLineTotals(
            exactLines.Select(l => l.LineNumber).ToList(),
            exactLines.ToDictionary(l => l.LineNumber, ExactTotal),
            [.. baseCells, .. iceGroups.Concat(irbpnrGroups).Concat(vatGroups).Select(g => g.Column)]
        );

        var lineResults = exactLines
            .Select(l =>
            {
                var lineBase = AllocatedAmount(baseCells, l.LineNumber);
                var discount = AllocatedAmount(discountCells, l.LineNumber);
                var iceAmount = AllocatedAmount(iceGroups, l.LineNumber) ?? 0m;
                var taxes = new List<FiscalTaxResult>
                {
                    ToTaxResult(l.Vat, lineBase, iceAmount, AllocatedAmount(vatGroups, l.LineNumber)!.Value),
                };
                if (l.Ice is not null)
                    taxes.Add(ToTaxResult(l.Ice, lineBase, iceAmount, iceAmount));
                if (l.Irbpnr is not null)
                    taxes.Add(
                        ToTaxResult(l.Irbpnr, lineBase, iceAmount, AllocatedAmount(irbpnrGroups, l.LineNumber)!.Value)
                    );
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
            ToExactDocument(exactLines),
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
    /// ADR-053 §7/§15 — asigna a una devolución de <paramref name="quantity"/> unidades la parte del
    /// saldo pendiente de la línea original. Cada componente (descuento, base y cada impuesto por
    /// código y tarifa) = r2(saldo pendiente × cantidad devuelta / cantidad pendiente); devolver la
    /// cantidad pendiente completa asigna exactamente el saldo. Nunca recalcula desde el precio ni
    /// desde el catálogo vigente, y ningún componente asignado supera su saldo.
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
    /// ADR-053 etapa 7 — precio unitario sin impuestos, a la escala de precio de la política, cuyo
    /// resultado oficial para <paramref name="line"/> (su cantidad y configuración tributaria) se
    /// acerca a <paramref name="targetTotal"/>. Candidato = inverso de la capa interna exacta (el
    /// total exacto es lineal en el precio: base, porcentajes e IVA sobre base + ICE; los específicos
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

        var fixedPart = ExactTotal(line with { UnitPrice = 0m }, scale);
        var perUnitPrice = ExactTotal(line with { UnitPrice = 1m }, scale) - fixedPart;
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

    /// <summary>Total exacto (sin redondear) de una línea: base exacta + impuestos exactos.</summary>
    private static decimal ExactTotal(FiscalLineInput line, FiscalOperationalScale scale) =>
        ExactTotal(ToExactLine(line, scale));

    private static decimal ExactTotal(ExactLine line) =>
        line.TaxableBase + line.Vat.Exact + (line.Ice?.Exact ?? 0m) + (line.Irbpnr?.Exact ?? 0m);

    /// <summary>
    /// ADR-053 etapa 5 — importes declarados de una línea a partir de sus valores definitivos
    /// persistidos (factura o devolución), sin recalcular: descuento, base comercial (precio total sin
    /// impuestos) e importe de cada impuesto. Cada impuesto declara su base con la misma regla que
    /// <see cref="CalculateDocument"/> (<see cref="TaxBase"/>). Un importe que no cabe en la
    /// precisión fiscal (O1) no es declarable y se rechaza: nunca se redondea al declararlo.
    /// </summary>
    public static FiscalLineResult DeclareLine(
        int lineNumber,
        decimal discountAmount,
        decimal taxableBase,
        decimal baseUnits,
        IReadOnlyList<FiscalPersistedTax> taxes
    )
    {
        ArgumentNullException.ThrowIfNull(taxes);
        EnsureDeclarable(discountAmount, lineNumber, "el descuento");
        EnsureDeclarable(taxableBase, lineNumber, "el precio total sin impuestos");
        foreach (var tax in taxes)
            EnsureDeclarable(tax.Amount, lineNumber, $"el impuesto {tax.TaxCode}/{tax.RateCode}");
        if (taxes.Count(t => t.TaxCode == SriTaxCategoryCodes.Vat) != 1)
            throw new InvalidOperationException(
                $"Invariante violada: la línea {lineNumber} debe declarar exactamente un IVA."
            );

        var iceAmount = taxes.Where(t => t.TaxCode == SriTaxCategoryCodes.Ice).Sum(t => t.Amount);
        var declared = taxes
            .Select(t =>
            {
                decimal? units = t.CalculationType == SriTaxCalculationType.Specific ? baseUnits : null;
                return new FiscalTaxResult(
                    t.TaxCode,
                    t.RateCode,
                    t.CalculationType,
                    t.Rate,
                    TaxBase(t.TaxCode, t.CalculationType, taxableBase, iceAmount, units),
                    units,
                    t.Amount
                );
            })
            .OrderBy(t => t.TaxCode, StringComparer.Ordinal)
            .ToList();
        foreach (var tax in declared)
            EnsureDeclarable(tax.TaxableBase, lineNumber, $"la base del impuesto {tax.TaxCode}/{tax.RateCode}");
        return new FiscalLineResult(lineNumber, taxableBase + discountAmount, discountAmount, taxableBase, declared);
    }

    /// <summary>
    /// Resumen tributario por (código, codigoPorcentaje): Σ bases declaradas y Σ importes de las
    /// líneas. Único punto de consolidación de lo declarado; lo usan <see cref="CalculateDocument"/> y
    /// los comprobantes electrónicos.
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

    private static void EnsureDeclarable(decimal amount, int lineNumber, string field)
    {
        if (!DecimalScale.Fits(amount, FiscalPrecision.TaxAmount))
            throw new DomainRuleViolationException(
                $"Línea {lineNumber}: {field} ({amount}) tiene más de {FiscalPrecision.TaxAmount} decimales y no puede declararse en el comprobante."
            );
    }

    private static decimal FloorFiscal(decimal amount) => decimal.Floor(amount / FiscalUnit) * FiscalUnit;

    private static decimal FiscalUnitOf(int decimals)
    {
        var unit = 1m;
        for (var i = 0; i < decimals; i++)
            unit /= 10m;
        return unit;
    }

    // ── Capa interna ────────────────────────────────────────────────────

    private sealed record ExactTax(
        string TaxCode,
        string RateCode,
        SriTaxCalculationType CalculationType,
        decimal Rate,
        decimal? SpecificUnits,
        decimal Exact
    );

    /// <summary>Línea en la capa interna: todos los importes exactos, sin redondear.</summary>
    private sealed record ExactLine(
        int LineNumber,
        decimal GrossAmount,
        decimal DiscountAmount,
        decimal TaxableBase,
        ExactTax Vat,
        ExactTax? Ice,
        ExactTax? Irbpnr
    )
    {
        /// <summary>Celda tributaria: líneas con la misma tarifa de IVA, ICE e IRBPNR.</summary>
        public (string Vat, string? Ice, string? Irbpnr) Cell => (Vat.RateCode, Ice?.RateCode, Irbpnr?.RateCode);
    }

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

    private sealed record TaxGroup(ExactTax Tax, MonetaryColumn Column)
    {
        public decimal Amount => Column.Amount;
    }

    private static ExactLine ToExactLine(FiscalLineInput line, FiscalOperationalScale scale)
    {
        ArgumentNullException.ThrowIfNull(line);
        var n = line.LineNumber;
        EnsureScale(line.Quantity, scale.QuantityDecimals, n, "la cantidad");
        EnsureScale(line.QuantityInBaseUom, scale.QuantityDecimals, n, "la cantidad en unidad base");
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

        var gross = line.Quantity * line.UnitPrice;
        var exactBase = gross - ApplyPercentage(gross, line.DiscountPct);
        var ice = ToExactSpecialTax(SriTaxCategoryCodes.Ice, line.Ice, exactBase, line.QuantityInBaseUom, n);
        var irbpnr = ToExactSpecialTax(
            SriTaxCategoryCodes.Irbpnr,
            line.Irbpnr,
            exactBase,
            line.QuantityInBaseUom,
            n
        );
        var vat = new ExactTax(
            SriTaxCategoryCodes.Vat,
            line.Vat.RateCode,
            SriTaxCalculationType.Percentage,
            line.Vat.Rate,
            null,
            ApplyPercentage(VatBase(exactBase, ice?.Exact ?? 0m), line.Vat.Rate)
        );
        return new ExactLine(n, gross, gross - exactBase, exactBase, vat, ice, irbpnr);
    }

    /// <summary>
    /// Expone la capa interna de esta misma ejecución sin redondeos ni traslados: cada importe del
    /// documento es la suma exacta de sus líneas.
    /// </summary>
    private static FiscalExactDocument ToExactDocument(IReadOnlyList<ExactLine> lines)
    {
        var exactLines = lines
            .Select(l =>
            {
                var iceAmount = l.Ice?.Exact ?? 0m;
                var taxes = new[] { l.Vat, l.Ice, l.Irbpnr }
                    .Where(t => t is not null)
                    .Select(t => new FiscalExactTax(
                        t!.TaxCode,
                        t.RateCode,
                        t.CalculationType,
                        t.Rate,
                        TaxBase(t.TaxCode, t.CalculationType, l.TaxableBase, iceAmount, t.SpecificUnits),
                        t.SpecificUnits,
                        t.Exact
                    ))
                    .OrderBy(t => t.TaxCode, StringComparer.Ordinal)
                    .ToList();
                return new FiscalExactLine(l.LineNumber, l.GrossAmount, l.DiscountAmount, l.TaxableBase, taxes);
            })
            .ToList();

        var taxGroups = exactLines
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
                    g.Sum(t => t.TaxableBase),
                    g.Sum(t => t.Amount)
                );
            })
            .OrderBy(g => g.TaxCode, StringComparer.Ordinal)
            .ThenBy(g => g.RateCode, StringComparer.Ordinal)
            .ToList();

        var subtotal = exactLines.Sum(l => l.TaxableBase);
        var totalTax = exactLines.Sum(l => l.TotalTax);
        return new FiscalExactDocument(
            exactLines,
            taxGroups,
            exactLines.Sum(l => l.GrossAmount),
            exactLines.Sum(l => l.DiscountAmount),
            subtotal,
            totalTax,
            exactLines.Sum(l => l.Total)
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
                return new ExactTax(taxCode, input.RateCode, input.CalculationType, pct, null, ApplyPercentage(exactBase, pct));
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
                return new ExactTax(taxCode, input.RateCode, input.CalculationType, unitValue, baseUnits, unitValue * baseUnits);
            default:
                throw new DomainRuleViolationException(
                    $"Línea {lineNumber}: el impuesto {taxCode} '{input.RateCode}' de cálculo {input.CalculationType} no habilita cálculo operativo."
                );
        }
    }

    // ── Consolidación y reparto ─────────────────────────────────────────

    private static List<TaxGroup> Consolidate(
        IReadOnlyList<ExactLine> lines,
        Func<ExactLine, ExactTax?> select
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

            var exact = members.ToDictionary(m => m.Line.LineNumber, m => m.Tax!.Exact);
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
        IReadOnlyList<ExactLine> lines,
        Func<ExactLine, decimal> amount,
        IReadOnlyList<MonetaryColumn>? cellBase
    ) =>
        lines
            .GroupBy(l => l.Cell)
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
    /// ADR-053 §19 — reparto conjunto. Parte del mayor residuo de cada columna (válido: cada componente
    /// es su exacto al piso o al techo y cada columna suma su importe declarado) y traslada unidades
    /// entre líneas sin alterar ninguna columna: una unidad pasa de una línea que la tiene a otra que
    /// puede recibirla en la misma columna, y una cadena de traslados conecta la línea cuyo total más
    /// excede su total exacto con la que más le falta. Cada traslado reduce estrictamente
    /// Σ (total declarado − total exacto)², por lo que termina; al terminar ningún traslado puede
    /// acercar más los totales de línea a sus exactos. Las líneas equivalentes quedan con el mismo total
    /// salvo cuando el importe que les corresponde no es divisible entre ellas (entonces difieren en una
    /// unidad). Determinista: líneas por número y columnas en orden fijo.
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

    private static FiscalTaxResult ToTaxResult(ExactTax tax, decimal lineBase, decimal iceAmount, decimal amount) =>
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
