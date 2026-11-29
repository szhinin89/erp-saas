using System.Text.RegularExpressions;
using FluentAssertions;

namespace ERP.Architecture.Tests;

/// <summary>
/// Estándar de Precisión Numérica (data-standards.md § Backend) — el predicado de escala decimal tiene una única
/// implementación: <c>ERP.Domain.Common.DecimalScale.Fits</c>. Detecta solo el predicado (un valor comparado con su
/// propio redondeo: <c>Round(x, d) ==/!= x</c> o <c>x ==/!= Round(x, d)</c>); no afecta redondeos legítimos
/// (normalizar importes, comparar con cero o con otro valor).
/// </summary>
public sealed class DecimalScalePredicateGuardrailTests
{
    private static readonly Regex InlineScalePredicate = new(
        @"(?:decimal|Math)\.Round\(\s*(?<v>[\w.]+)\s*,[^()]*\)\s*(?:==|!=)\s*\k<v>(?![\w.(])"
            + @"|(?<![\w.])(?<w>[\w.]+)\s*(?:==|!=)\s*(?:decimal|Math)\.Round\(\s*\k<w>\s*,",
        RegexOptions.Compiled
    );

    private const string Primitive = "ERP.Domain/Common/DecimalScale.cs";

    private static string SourceRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "ERP.Domain")))
            dir = dir.Parent;
        dir.Should().NotBeNull("no se encontró backend/src");
        return dir!.FullName;
    }

    [Fact]
    public void El_predicado_de_escala_solo_se_implementa_en_DecimalScale()
    {
        var root = SourceRoot();
        var violations = new[] { "ERP.Domain", "ERP.Application", "ERP.Infrastructure", "ERP.API" }
            .SelectMany(p => Directory.EnumerateFiles(Path.Combine(root, p), "*.cs", SearchOption.AllDirectories))
            .Select(f => (Relative: Path.GetRelativePath(root, f).Replace('\\', '/'), Path: f))
            .Where(f => !f.Relative.Contains("/bin/") && !f.Relative.Contains("/obj/") && f.Relative != Primitive)
            .SelectMany(f => InlineScalePredicate.Matches(File.ReadAllText(f.Path)).Select(m => $"{f.Relative}: {m.Value}"))
            .ToList();

        violations.Should().BeEmpty("la validación de escala usa DecimalScale.Fits (predicado único)");
    }

    [Theory]
    [InlineData("if (decimal.Round(amount, FiscalPrecision.TaxAmount) != amount)")]
    [InlineData(".Must(v => decimal.Round(v, CreditTermsPrecision.InstallmentPercentage) == v)")]
    [InlineData("|| Math.Round(l.Debit, decimals, MidpointRounding.AwayFromZero) != l.Debit")]
    [InlineData("|| a.Amount != Math.Round(a.Amount, FiscalPrecision.UnitCost))")]
    [InlineData("decimal.Round(v.Value, WarehousePrecision.Capacity)\n    == v.Value")]
    public void Detecta_el_predicado_en_linea(string sample) => InlineScalePredicate.IsMatch(sample).Should().BeTrue();

    [Theory]
    [InlineData("if (Math.Round(amount, decimals, MidpointRounding.AwayFromZero) == 0m)")]
    [InlineData("|| Math.Round(sent.UnitPrice, decimals, MidpointRounding.AwayFromZero) != saved.UnitPrice")]
    [InlineData("&& o.Discount == Math.Round(o.Quantity * o.UnitPrice, FiscalPrecision.TaxAmount, MidpointRounding.AwayFromZero)")]
    [InlineData("var total = Math.Round(subtotal + tax, FiscalPrecision.TaxAmount, MidpointRounding.AwayFromZero);")]
    [InlineData("if (decimal.Round(amount, 2) == amountTotal)")]
    [InlineData("if (DecimalScale.Fits(amount, FiscalPrecision.TaxAmount))")]
    public void No_afecta_redondeos_legitimos(string sample) => InlineScalePredicate.IsMatch(sample).Should().BeFalse();
}
