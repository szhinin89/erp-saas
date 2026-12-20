using System.Text.RegularExpressions;
using FluentAssertions;

namespace ERP.Architecture.Tests;

/// <summary>
/// ADR-053 §9 — Compras registra los valores fiscales del proveedor mediante
/// <c>SriTaxCalculator.Compute</c>; el cálculo de documento de venta (<c>CalculateDocument</c>, consolidación
/// por código y tarifa y reparto) nunca se usa en Compras.
/// </summary>
public sealed class SriTaxCalculatorPurchasesBoundaryTests
{
    private static readonly Regex SalesDocumentCalculation = new(
        @"\bCalculateDocument\b|\bFiscalLineInput\b|\bFiscalDocumentResult\b|\bFiscalOperationalScale\b",
        RegexOptions.Compiled
    );

    private static string SourceRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "ERP.Domain")))
            dir = dir.Parent;
        dir.Should().NotBeNull("no se encontró backend/src");
        return dir!.FullName;
    }

    [Fact]
    public void Compras_no_usa_el_calculo_de_documento_de_venta()
    {
        var root = SourceRoot();
        var violations = new[] { "ERP.Domain", "ERP.Application", "ERP.Infrastructure", "ERP.API" }
            .SelectMany(p => Directory.EnumerateFiles(Path.Combine(root, p), "*.cs", SearchOption.AllDirectories))
            .Select(f => (Relative: Path.GetRelativePath(root, f).Replace('\\', '/'), Path: f))
            .Where(f => !f.Relative.Contains("/bin/") && !f.Relative.Contains("/obj/"))
            .Where(f => f.Relative.Contains("/Purchases/", StringComparison.Ordinal))
            .SelectMany(f => SalesDocumentCalculation.Matches(File.ReadAllText(f.Path)).Select(m => $"{f.Relative}: {m.Value}"))
            .ToList();

        violations.Should().BeEmpty("Compras conserva Compute como registro de los valores del proveedor");
    }

    [Theory]
    [InlineData("var r = SriTaxCalculator.CalculateDocument(lines, scale);")]
    [InlineData("new FiscalLineInput(1, 1m, 1m, 1m, 0m, vat);")]
    public void El_patron_detecta_el_uso(string sample) => SalesDocumentCalculation.IsMatch(sample).Should().BeTrue();
}
