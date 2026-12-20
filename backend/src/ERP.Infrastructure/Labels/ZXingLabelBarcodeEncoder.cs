using ERP.Application.Modules.Labels;
using ERP.Domain.Exceptions;
using ZXing.OneD;
namespace ERP.Infrastructure.Labels;

/// <summary>
/// Codificación 1D de Labels con ZXing.Net: solo obtiene los módulos; la geometría es propia. Independiente del
/// generador Code 128 del RIDE, que produce un PNG con margen fijo.
/// </summary>
public sealed class ZXingLabelBarcodeEncoder : ILabelBarcodeEncoder
{
    private const decimal MinEanModuleMm = 0.264m;
    private const decimal MinCode128ModuleMm = 0.19m;
    private const decimal MaxModuleMm = 0.66m;
    // EAN: altura de barras nominal para el módulo nominal; escala con el módulo efectivo.
    private const decimal NominalEanModuleMm = 0.330m;
    private const decimal NominalEan13HeightMm = 22.85m;
    private const decimal NominalEan8HeightMm = 18.23m;
    // Code 128: el mayor entre 5 mm y el 15 % del ancho de barras.
    private const decimal MinCode128HeightMm = 5m;
    private const decimal MinCode128HeightRatio = 0.15m;

    public LabelBarcodeSymbol Encode(LabelBarcodeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var rules = Symbology(request.Data);

        // Mayor módulo entero que cumple ancho y altura: nunca se estira ni se comprime el símbolo.
        foreach (var dots in ModuleDots(rules.MinModule, request.Dpi))
        {
            var symbol = Symbol(request.Data.Value, rules, request.Dpi, dots);
            if (symbol.WidthMm <= request.WidthMm && request.HeightMm >= MinBarHeight(symbol, rules))
                return symbol;
        }
        throw new DomainRuleViolationException(
            $"el código de barras no cabe en su espacio a {request.Dpi} DPI; amplíe el elemento en la plantilla.");
    }

    /// <summary>
    /// Menor módulo entero del mismo recorrido que <see cref="Encode"/>. Ancho y alto crecen con el módulo:
    /// un espacio admite el símbolo si y solo si admite este mínimo.
    /// </summary>
    public LabelBarcodeMinimum Minimum(LabelBarcodeData data, int dpi)
    {
        ArgumentNullException.ThrowIfNull(data);
        var rules = Symbology(data);
        var dots = ModuleDots(rules.MinModule, dpi).LastOrDefault();
        if (dots == 0)
            throw new DomainRuleViolationException($"el código de barras no admite un módulo entero a {dpi} DPI.");
        var symbol = Symbol(data.Value, rules, dpi, dots);
        return new(symbol.WidthMm, MinBarHeight(symbol, rules));
    }

    /// <summary>Puntos por módulo admitidos, de mayor a menor, dentro de los límites de la simbología.</summary>
    private static IEnumerable<int> ModuleDots(decimal minModule, int dpi)
    {
        for (var dots = (int)(MaxModuleMm * dpi / 25.4m); dots >= 1 && dots * 25.4m / dpi >= minModule; dots--)
            yield return dots;
    }

    private static LabelBarcodeSymbol Symbol(string value, SymbologyRules rules, int dpi, int dots) =>
        new(value, dpi, dots, rules.Left + rules.Modules.Length + rules.Right, rules.Left, rules.Right, Bars(rules.Modules, rules.Left));

    /// <summary>Altura mínima de barras, sin texto legible, para el módulo efectivo del símbolo.</summary>
    private static decimal MinBarHeight(LabelBarcodeSymbol symbol, SymbologyRules rules) =>
        rules.EanHeight is { } nominal
            ? nominal * symbol.ToMm(1) / NominalEanModuleMm
            : Math.Max(MinCode128HeightMm, symbol.ToMm(rules.Modules.Length) * MinCode128HeightRatio);

    public void Validate(LabelBarcodeData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        _ = Symbology(data);
    }

    /// <summary>Única decisión de tipo y contenido: módulos y parámetros de la simbología registrada.</summary>
    private static SymbologyRules Symbology(LabelBarcodeData data) =>
        data.TypeCode switch
        {
            "EAN13" => new(Ean(new EAN13Writer(), data.Value, 13), 11, 7, MinEanModuleMm, NominalEan13HeightMm),
            "EAN8" => new(Ean(new EAN8Writer(), data.Value, 8), 7, 7, MinEanModuleMm, NominalEan8HeightMm),
            "Code128" or "Internal" => new(Code128(data.Value), 10, 10, MinCode128ModuleMm, null),
            _ => throw new DomainRuleViolationException("el tipo de código de barras no se admite en etiquetas."),
        };

    /// <summary>ZXing completaría un dígito omitido: se exige la longitud exacta para no alterar el dato.</summary>
    private static bool[] Ean(OneDimensionalCodeWriter writer, string value, int length)
    {
        if (value.Length != length || !value.All(char.IsAsciiDigit) || !HasValidCheckDigit(value))
            throw new DomainRuleViolationException(
                $"el código EAN-{length} no es válido; revise sus dígitos y el dígito verificador en Ítems.");
        return writer.encode(value);
    }

    private static bool HasValidCheckDigit(string value)
    {
        var sum = 0;
        for (var i = 0; i < value.Length; i++)
            sum += (value[^(i + 1)] - '0') * (i % 2 == 0 ? 1 : 3);
        return sum % 10 == 0;
    }

    /// <summary>ZXing interpreta caracteres como «ñ» (0xF1) como funciones FNC: solo se admite ASCII imprimible.</summary>
    private static bool[] Code128(string value)
    {
        if (value.Length == 0 || value.Any(c => c is < ' ' or > '~'))
            throw new DomainRuleViolationException("el código de barras contiene caracteres que Code 128 no admite.");
        return new Code128Writer().encode(value);
    }

    private sealed record SymbologyRules(bool[] Modules, int Left, int Right, decimal MinModule, decimal? EanHeight);

    private static List<LabelBar> Bars(bool[] modules, int offset)
    {
        var bars = new List<LabelBar>();
        for (var i = 0; i < modules.Length; i++)
        {
            if (!modules[i])
                continue;
            var start = i;
            while (i + 1 < modules.Length && modules[i + 1])
                i++;
            bars.Add(new(offset + start, i - start + 1));
        }
        return bars;
    }
}
