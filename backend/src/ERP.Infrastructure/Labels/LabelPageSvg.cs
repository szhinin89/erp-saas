using System.Globalization;
using System.Text;
using ERP.Application.Modules.Labels;
using ERP.Domain.Exceptions;
using SkiaSharp;

namespace ERP.Infrastructure.Labels;

/// <summary>Primitivas vectoriales en puntos. Texto convertido en contornos con las métricas de L2-A.</summary>
internal static class LabelPageSvg
{
    private static string N(decimal mm) => QuestPdfLabelRenderer.Points(mm).ToString("R", CultureInfo.InvariantCulture);

    public static string Create(LabelComposition composition, LabelPage page, Action check)
    {
        var svg = new StringBuilder($"<svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink' width='{N(composition.PageWidthMm)}' height='{N(composition.PageHeightMm)}' viewBox='0 0 {N(composition.PageWidthMm)} {N(composition.PageHeightMm)}'>");
        foreach (var label in page.Labels)
        {
            check();
            if (label.Drawing.Graphics.Count > 50 || label.XMm < 0 || label.YMm < 0 ||
                label.XMm + label.Drawing.WidthMm > composition.PageWidthMm ||
                label.YMm + label.Drawing.HeightMm > composition.PageHeightMm)
                throw new DomainRuleViolationException("La etiqueta excede la página PDF.");
            svg.Append($"<g transform='translate({N(label.XMm)} {N(label.YMm)})'>");
            foreach (var graphic in label.Drawing.Graphics)
                Draw(graphic);
            svg.Append("</g>");
        }
        svg.Append("</svg>");
        return svg.ToString();

        void Rect(decimal x, decimal y, decimal w, decimal h) =>
            svg.Append($"<rect x='{N(x)}' y='{N(y)}' width='{N(w)}' height='{N(h)}' fill='black'/>");

        void Draw(LabelGraphic graphic)
        {
            check();
            var b = graphic.Box;
            switch (graphic)
            {
                case LabelTextGraphic text:
                    Text(text);
                    break;
                case LabelLineGraphic:
                    Rect(b.XMm, b.YMm, b.WidthMm, b.HeightMm);
                    break;
                case LabelRectangleGraphic r:
                    Rect(b.XMm, b.YMm, b.WidthMm, r.StrokeMm);
                    Rect(b.XMm, b.YMm + b.HeightMm - r.StrokeMm, b.WidthMm, r.StrokeMm);
                    Rect(b.XMm, b.YMm, r.StrokeMm, b.HeightMm);
                    Rect(b.XMm + b.WidthMm - r.StrokeMm, b.YMm, r.StrokeMm, b.HeightMm);
                    break;
                case LabelBarcodeGraphic barcode:
                    foreach (var bar in barcode.Symbol.Bars)
                    {
                        check();
                        Rect(b.XMm + barcode.Symbol.ToMm(bar.StartModule), b.YMm,
                            barcode.Symbol.ToMm(bar.WidthModules), b.HeightMm);
                    }
                    if (barcode.Text is not null) Text(barcode.Text);
                    break;
                case LabelImageGraphic image:
                    if (image.Image.Content.Length > QuestPdfLabelRenderer.MaximumBytes || image.Image.WidthPx < 1 ||
                        image.Image.HeightPx < 1 || (long)image.Image.WidthPx * image.Image.HeightPx > QuestPdfLabelRenderer.MaximumBytes / 4)
                        throw new DomainRuleViolationException("El logotipo de etiquetas excede el límite de recursos.");
                    using (var data = SKData.CreateCopy(image.Image.Content.Span))
                    using (var codec = SKCodec.Create(data))
                    {
                        if (codec is null || codec.Info.Width != image.Image.WidthPx || codec.Info.Height != image.Image.HeightPx)
                            throw new DomainRuleViolationException("El logotipo de etiquetas no es una imagen válida.");
                        using var decoded = SKImage.FromEncodedData(data);
                        if (decoded is null)
                            throw new DomainRuleViolationException("El logotipo de etiquetas no es una imagen válida.");
                        using var png = decoded.Encode(SKEncodedImageFormat.Png, 100);
                        svg.Append($"<image x='{N(b.XMm)}' y='{N(b.YMm)}' width='{N(b.WidthMm)}' height='{N(b.HeightMm)}' preserveAspectRatio='xMidYMid meet' xlink:href='data:image/png;base64,{Convert.ToBase64String(png.ToArray())}'/>");
                    }
                    break;
                default:
                    throw new DomainRuleViolationException("Primitiva gráfica de etiquetas no soportada.");
            }
            if (svg.Length > QuestPdfLabelRenderer.MaximumBytes)
                throw new DomainRuleViolationException("La página gráfica de etiquetas excede el límite de recursos.");
        }

        void Text(LabelTextGraphic text)
        {
            using var typeface = SKTypeface.FromFamilyName(text.Style.FontFamily,
                text.Style.Bold ? SKFontStyle.Bold : SKFontStyle.Normal);
            using var font = SkiaLabelTextMeasurer.ReferenceFont(typeface);
            var scale = (float)SkiaLabelTextMeasurer.Scale(text.Style);
            foreach (var line in text.Lines)
            {
                check();
                var glyphs = typeface.GetGlyphs(line.Text);
                var offsets = new float[glyphs.Length];
                font.GetGlyphOffsets(glyphs, offsets);
                using var path = new SKPath();
                for (var i = 0; i < glyphs.Length; i++)
                {
                    using var glyph = font.GetGlyphPath(glyphs[i]);
                    if (glyph is not null) path.AddPath(glyph, offsets[i], 0);
                }
                // Contornos ya en puntos físicos: el SVG no lleva transformación propia del texto.
                path.Transform(SKMatrix.CreateScaleTranslation(scale, scale,
                    QuestPdfLabelRenderer.Points(line.XMm), QuestPdfLabelRenderer.Points(line.BaselineYMm)));
                svg.Append($"<path d='{path.ToSvgPathData()}' fill='black'/>");
            }
        }
    }
}
