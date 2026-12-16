using System.Collections.Concurrent;
using ERP.Application.Modules.Labels;
using SkiaSharp;
namespace ERP.Infrastructure.Labels;

/// <summary>Mide con las mismas fuentes instaladas que publica <see cref="LabelFontCatalog"/>.</summary>
public sealed class SkiaLabelTextMeasurer : ILabelTextMeasurer
{
    private const decimal MmPerPoint = 25.4m / 72m;
    private readonly ConcurrentDictionary<(string Family, bool Bold), SKTypeface> typefaces = new();

    public string DefaultFamily { get; } = SKTypeface.Default.FamilyName;

    public LabelFontMetrics Metrics(LabelTextStyle style)
    {
        using var font = ReferenceFont(Typeface(style));
        var metrics = font.Metrics;
        // Skia expresa el ascenso como desplazamiento negativo respecto de la línea base.
        return new(Mm(-metrics.Ascent, style), Mm(metrics.Descent - metrics.Ascent + metrics.Leading, style));
    }

    public decimal WidthMm(string text, LabelTextStyle style)
    {
        using var font = ReferenceFont(Typeface(style));
        return Mm(font.MeasureText(font.Typeface.GetGlyphs(text)), style);
    }

    private SKTypeface Typeface(LabelTextStyle style) =>
        typefaces.GetOrAdd((style.FontFamily, style.Bold), static key =>
            SKTypeface.FromFamilyName(key.Family, key.Bold ? SKFontStyle.Bold : SKFontStyle.Normal));

    // Normalizar también los contornos evita redondeos de avances dependientes del tamaño nativo.
    internal static decimal Scale(LabelTextStyle style) => style.SizePt / 1000m;

    internal static SKFont ReferenceFont(SKTypeface typeface) => new(typeface, 1000)
    {
        // Medida física: sin ajuste a la rejilla de una pantalla.
        Subpixel = true,
        LinearMetrics = true,
        Hinting = SKFontHinting.None,
    };

    private static decimal Mm(float points, LabelTextStyle style) => (decimal)points * Scale(style) * MmPerPoint;
}
