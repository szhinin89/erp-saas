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
/// <item><see cref="CalculateDocument"/> — sales document calculation (ADR-053 §2, criterion Eh): exact
/// internal arithmetic, taxes consolidated per (tax code, codigoPorcentaje) over exact bases, one fiscal
/// rounding per definitive amount and deterministic largest-remainder allocation to lines.</item>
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
    /// <para>Capa declarada (un redondeo fiscal por importe definitivo): base de línea = r2(base);
    /// bruto de línea = r2(bruto); descuento de línea = bruto declarado − base declarada; cada impuesto
    /// = r2(Σ importes exactos de sus líneas) por (código, codigoPorcentaje), repartido a las líneas por
    /// mayor residuo (desempate: número de línea).</para>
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

        var lineResults = exactLines
            .Select(l =>
            {
                var iceAmount = AllocatedAmount(iceGroups, l.LineNumber) ?? 0m;
                var taxes = new List<FiscalTaxResult>
                {
                    ToTaxResult(l.Vat, l.TaxableBase + iceAmount, AllocatedAmount(vatGroups, l.LineNumber)!.Value),
                };
                if (l.Ice is not null)
                    taxes.Add(ToTaxResult(l.Ice, l.TaxableBase, iceAmount));
                if (l.Irbpnr is not null)
                    taxes.Add(
                        ToTaxResult(l.Irbpnr, l.TaxableBase, AllocatedAmount(irbpnrGroups, l.LineNumber)!.Value)
                    );
                return new FiscalLineResult(
                    l.LineNumber,
                    l.GrossAmount,
                    l.GrossAmount - l.TaxableBase,
                    l.TaxableBase,
                    taxes.OrderBy(t => t.TaxCode, StringComparer.Ordinal).ToList()
                );
            })
            .ToList();

        var taxGroups = iceGroups
            .Concat(irbpnrGroups)
            .Concat(vatGroups)
            .Select(g => new FiscalTaxGroupResult(
                g.Tax.TaxCode,
                g.Tax.RateCode,
                g.Tax.CalculationType,
                g.Tax.Rate,
                lineResults
                    .SelectMany(l => l.Taxes)
                    .Where(t => t.TaxCode == g.Tax.TaxCode && t.RateCode == g.Tax.RateCode)
                    .Sum(t => t.TaxableBase),
                g.Amount
            ))
            .OrderBy(g => g.TaxCode, StringComparer.Ordinal)
            .ThenBy(g => g.RateCode, StringComparer.Ordinal)
            .ToList();

        var subtotal = lineResults.Sum(l => l.TaxableBase);
        var totalTax = taxGroups.Sum(g => g.Amount);
        return new FiscalDocumentResult(
            lineResults,
            taxGroups,
            lineResults.Sum(l => l.GrossAmount),
            lineResults.Sum(l => l.DiscountAmount),
            subtotal,
            totalTax,
            subtotal + totalTax
        );
    }

    // ── Primitivas únicas ───────────────────────────────────────────────

    private static decimal ApplyPercentage(decimal amount, decimal ratePct) => amount * ratePct / 100m;

    private static decimal VatBase(decimal taxableBase, decimal iceAmount) => taxableBase + iceAmount;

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

    private sealed record ExactLine(
        int LineNumber,
        decimal GrossAmount,
        decimal TaxableBase,
        ExactTax Vat,
        ExactTax? Ice,
        ExactTax? Irbpnr
    );

    private sealed record TaxGroup(
        ExactTax Tax,
        decimal Amount,
        IReadOnlyDictionary<int, decimal> Allocated
    );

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
        return new ExactLine(
            n,
            Math.Round(gross, FiscalPrecision.TaxAmount, MidpointRounding.AwayFromZero),
            Math.Round(exactBase, FiscalPrecision.TaxAmount, MidpointRounding.AwayFromZero),
            vat,
            ice,
            irbpnr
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

            var amount = Math.Round(
                members.Sum(m => m.Tax!.Exact),
                FiscalPrecision.TaxAmount,
                MidpointRounding.AwayFromZero
            );
            groups.Add(
                new TaxGroup(first, amount, Allocate(members.Select(m => (m.Line.LineNumber, m.Tax!.Exact)).ToList(), amount))
            );
        }
        return groups;
    }

    /// <summary>
    /// Mayor residuo: cada línea recibe su importe exacto truncado a la unidad fiscal y las unidades que
    /// faltan para el monto consolidado se asignan a los mayores restos; empate por número de línea.
    /// Para importes no negativos, 0 ≤ unidades faltantes ≤ número de líneas siempre (r2(Σx) está entre
    /// Σ truncados y Σ truncados + n unidades), de modo que Σ repartido = consolidado exactamente.
    /// </summary>
    private static IReadOnlyDictionary<int, decimal> Allocate(
        IReadOnlyList<(int LineNumber, decimal Exact)> shares,
        decimal consolidated
    )
    {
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
        groups.Select(g => g.Allocated.TryGetValue(lineNumber, out var a) ? a : (decimal?)null).FirstOrDefault(a => a is not null);

    private static FiscalTaxResult ToTaxResult(ExactTax tax, decimal declaredBase, decimal amount) =>
        new(tax.TaxCode, tax.RateCode, tax.CalculationType, tax.Rate, declaredBase, tax.SpecificUnits, amount);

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
