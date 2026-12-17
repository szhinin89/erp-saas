using ERP.Application.Modules.Labels;
namespace ERP.Infrastructure.Labels;

/// <summary>Mide con las mismas fuentes instaladas que publica <see cref="LabelFontCatalog"/>.</summary>
public sealed class SkiaLabelTextMeasurer : ILabelTextMeasurer
{
    private const decimal MmPerPoint = 25.4m / 72m;

    public string DefaultFamily => LabelTypeface.DefaultFamily;

    public LabelFontMetrics Metrics(LabelTextStyle style)
    {
        using var font = LabelTypeface.Resolve(style.FontFamily, style.Bold).ReferenceFont();
        var metrics = font.Metrics;
        // Skia expresa el ascenso como desplazamiento negativo respecto de la línea base.
        return new(Mm(-metrics.Ascent, style), Mm(metrics.Descent - metrics.Ascent + metrics.Leading, style));
    }

    public decimal WidthMm(string text, LabelTextStyle style)
    {
        var typeface = LabelTypeface.Resolve(style.FontFamily, style.Bold);
        using var font = typeface.ReferenceFont();
        return Mm(font.MeasureText(typeface.Glyphs(text)), style);
    }

    // Normalizar también los contornos evita redondeos de avances dependientes del tamaño nativo.
    internal static decimal Scale(LabelTextStyle style) => style.SizePt / 1000m;

    private static decimal Mm(float points, LabelTextStyle style) => (decimal)points * Scale(style) * MmPerPoint;
}
