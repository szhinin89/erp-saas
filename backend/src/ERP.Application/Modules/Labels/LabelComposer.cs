using System.Globalization;
using ERP.Domain.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Labels.ValueObjects;
namespace ERP.Application.Modules.Labels;

/// <summary>
/// Composición declarativa y distribución física. Recibe datos resueltos y devuelve el modelo gráfico; todo
/// rechazo de negocio usa <see cref="DomainRuleViolationException"/> e impide el trabajo completo.
/// </summary>
public sealed class LabelComposer(ILabelFontCatalog fonts, ILabelTextMeasurer measurer, ILabelBarcodeEncoder barcodes)
{
    public const int MaxRows = 200;
    public const int MaxCopies = 1_000;
    private const decimal BarcodeTextSizePt = 8m;

    public LabelComposition Compose(LabelCompositionRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ct.ThrowIfCancellationRequested();
        var total = ValidateQuantities(request.Rows);
        // Parse aplica el límite de elementos y las fuentes instaladas en este momento.
        var definition = LabelTemplateDefinition.Parse(request.DefinitionJson, fonts.Families);
        ValidatePaper(request.Paper, definition);

        var notices = new List<LabelNotice>();
        var elements = LabelElement.Read(definition);
        // Lo que no depende de la fila se compone y avisa una sola vez.
        var byElement = request.IssueScope == LabelIssueScope.Element;
        var names = elements.Select((e, i) => (e.Id, Name: ElementName(e, i))).ToDictionary(v => v.Id, v => v.Name);
        var shared = elements.Where(e => !IsRowBound(e)).ToDictionary(e => e.Id,
            e => ComposeShared(e, request.Logo, byElement ? names[e.Id] : "Texto fijo", notices));
        var drawings = new List<LabelDrawing>(request.Rows.Count);
        for (var i = 0; i < request.Rows.Count; i++)
        {
            var row = request.Rows[i];
            var graphics = new List<LabelGraphic>(elements.Count);
            foreach (var element in elements)
            {
                ct.ThrowIfCancellationRequested();
                var graphic = IsRowBound(element)
                    ? ComposeBound(element, row, byElement ? names[element.Id] : $"Fila {i + 1}", byElement ? null : row.Data.ProductName,
                        request.Profile.Dpi, notices)
                    : shared[element.Id];
                if (graphic is not null)
                    graphics.Add(graphic);
            }
            drawings.Add(new(row.SelectionId, definition.WidthMm, definition.HeightMm, graphics));
        }
        return new(request.Paper.WidthMm, request.Paper.HeightMm, total,
            Paginate(request, definition, drawings, ct), notices);
    }

    private static int ValidateQuantities(IReadOnlyList<LabelRow> rows)
    {
        if (rows.Count is 0 or > MaxRows)
            throw new DomainRuleViolationException($"Seleccione entre 1 y {MaxRows} filas de etiquetas.");
        if (rows.Any(r => r.Copies < 1))
            throw new DomainRuleViolationException("Cada fila requiere al menos una copia.");
        var total = rows.Sum(r => (long)r.Copies);
        if (total > MaxCopies)
            throw new DomainRuleViolationException($"El trabajo supera el máximo de {MaxCopies} etiquetas.");
        return (int)total;
    }

    private static void ValidatePaper(PaperDefinition p, LabelTemplateDefinition definition)
    {
        LabelGeometry.ValidatePaper(p.WidthMm, p.HeightMm, p.LeftMm, p.TopMm, p.RightMm, p.BottomMm,
            p.Columns, p.Rows, p.GapXMm, p.GapYMm, p.IsRoll);
        LabelGeometry.ValidateFit(p.WidthMm, p.HeightMm, p.LeftMm, p.TopMm, p.RightMm, p.BottomMm,
            p.Columns, p.Rows, p.GapXMm, p.GapYMm, definition.WidthMm, definition.HeightMm);
    }

    /// <summary>Izquierda a derecha y arriba a abajo; la última página queda parcial, sin etiquetas ficticias.</summary>
    private static List<LabelPage> Paginate(LabelCompositionRequest request, LabelTemplateDefinition definition,
        List<LabelDrawing> drawings, CancellationToken ct)
    {
        var p = request.Paper;
        var pages = new List<LabelPage>();
        var copies = drawings.SelectMany((drawing, i) => Enumerable.Repeat(drawing, request.Rows[i].Copies));
        foreach (var page in copies.Chunk(p.Columns * p.Rows))
        {
            ct.ThrowIfCancellationRequested();
            pages.Add(new(page.Select((drawing, cell) => new LabelPlacement(
                p.LeftMm + cell % p.Columns * (definition.WidthMm + p.GapXMm),
                p.TopMm + cell / p.Columns * (definition.HeightMm + p.GapYMm), drawing)).ToArray()));
        }
        return pages;
    }

    private static bool IsRowBound(LabelElement element) =>
        element is LabelBarcodeElement or LabelTextElement { Field: not null };

    /// <summary>Nombre visible del diseñador: tipo y posición en la lista de elementos (desde 1).</summary>
    internal static string ElementName(LabelElement element, int index) => element switch
    {
        LabelTextElement => "Texto",
        LabelBarcodeElement => "Código de barras",
        LabelLogoElement => "Logotipo",
        LabelLineElement => "Línea",
        _ => "Rectángulo",
    } + $" {index + 1}";

    private LabelGraphic? ComposeShared(LabelElement element, LabelLogo? logo, string where, List<LabelNotice> notices)
    {
        var box = element.Box;
        switch (element)
        {
            case LabelTextElement text:
                return ComposeText(text, text.Text!, where, null, notices);
            case LabelLineElement line:
                return new LabelLineGraphic(line.Id, line.Horizontal
                    ? box with { YMm = box.YMm + (box.HeightMm - line.StrokeMm) / 2, HeightMm = line.StrokeMm }
                    : box with { XMm = box.XMm + (box.WidthMm - line.StrokeMm) / 2, WidthMm = line.StrokeMm });
            case LabelRectangleElement rectangle:
                return new LabelRectangleGraphic(rectangle.Id, box, rectangle.StrokeMm);
            case LabelLogoElement when logo is null:
                notices.Add(new(LabelNoticeCode.MissingLogo, element.Id, null));
                return null;
            case LabelLogoElement:
                return new LabelImageGraphic(element.Id, FitLogo(box, logo), logo);
            default:
                throw new InvalidOperationException("Elemento compartido sin composición.");
        }
    }

    private static LabelBox FitLogo(LabelBox box, LabelLogo logo)
    {
        if (logo.Content.IsEmpty || logo.WidthPx < 1 || logo.HeightPx < 1)
            throw new DomainRuleViolationException("El logotipo de la empresa no es una imagen válida.");
        // Comparación de proporciones por producto cruzado; el lado limitante conserva su medida exacta.
        var byWidth = (decimal)logo.WidthPx * box.HeightMm >= logo.HeightPx * box.WidthMm;
        var width = byWidth ? box.WidthMm : box.HeightMm * logo.WidthPx / logo.HeightPx;
        var height = byWidth ? box.WidthMm * logo.HeightPx / logo.WidthPx : box.HeightMm;
        return new(box.XMm + (box.WidthMm - width) / 2, box.YMm + (box.HeightMm - height) / 2, width, height);
    }

    private LabelGraphic? ComposeBound(LabelElement element, LabelRow row, string where, string? product, int dpi,
        List<LabelNotice> notices)
    {
        if (element is LabelBarcodeElement barcode)
            return ComposeBarcode(barcode, row.Data.Barcode, where, dpi, product);
        var text = (LabelTextElement)element;
        var value = Resolve(text.Field!, row.Data, where);
        if (!string.IsNullOrWhiteSpace(value))
            return ComposeText(text, value, where, row.SelectionId, notices);
        notices.Add(new(LabelNoticeCode.EmptyField, text.Id, row.SelectionId));
        return null;
    }

    private LabelTextGraphic ComposeText(LabelTextElement element, string value, string where, Guid? selectionId,
        List<LabelNotice> notices)
    {
        var (graphic, truncated) = LabelTextLayout.Compose(element.Id, element.Box, value, element.Style,
            element.Alignment, element.Overflow, measurer, where);
        if (truncated)
            notices.Add(new(LabelNoticeCode.TruncatedText, element.Id, selectionId));
        return graphic;
    }

    /// <summary>Caja sin límite práctico para medir lo que el texto necesita con la misma maquetación.</summary>
    private const decimal Unbounded = 100_000m;

    /// <summary>
    /// Diseñador: resultado de <see cref="LabelTextLayout"/> para el valor de muestra del elemento, con las mismas
    /// reglas que <see cref="Compose"/> (sin reducir la letra ni tocar otros elementos). Las medidas requeridas se
    /// obtienen componiendo el mismo texto en una caja sin límite: ancho de la línea más larga (en Wrap, el ancho
    /// actual) y alto de todas sus líneas, redondeados hacia arriba a la precisión de la plantilla.
    /// </summary>
    internal LabelTextFit FitText(LabelTextElement element, LabelProductData data, string where)
    {
        var value = element.Field is null ? element.Text : Resolve(element.Field, data, where);
        if (string.IsNullOrWhiteSpace(value))
            return new(LabelTextFitStatus.Empty, 0, 0, 0, 0);
        var lineHeight = measurer.Metrics(element.Style).LineHeightMm;
        try
        {
            var open = element.Overflow == "Wrap"
                ? element.Box with { HeightMm = Unbounded }
                : element.Box with { WidthMm = Unbounded, HeightMm = Unbounded };
            var natural = LabelTextLayout.Compose(element.Id, open, value, element.Style, element.Alignment,
                element.Overflow, measurer, where).Graphic.Lines;
            var width = element.Overflow == "Wrap" ? element.Box.WidthMm
                : natural.Max(line => measurer.WidthMm(line.Text, element.Style));
            var required = (Width: CeilMm(width), Height: CeilMm(natural.Count * lineHeight));
            LabelTextFitStatus status;
            try
            {
                var (_, truncated) = LabelTextLayout.Compose(element.Id, element.Box, value, element.Style,
                    element.Alignment, element.Overflow, measurer, where);
                status = truncated ? LabelTextFitStatus.Truncated : LabelTextFitStatus.Fits;
            }
            catch (DomainRuleViolationException)
            {
                status = LabelTextFitStatus.Overflow;
            }
            return new(status, required.Width, required.Height, natural.Count, CeilMm(lineHeight));
        }
        catch (DomainRuleViolationException)
        {
            // Solo un carácter sin glifo o sin contorno impide medir: el motor lo rechaza en cualquier caja.
            return new(LabelTextFitStatus.Unsupported, 0, 0, 0, CeilMm(lineHeight));
        }
    }

    /// <summary>
    /// Caja mínima de un elemento Barcode para el dato y la resolución: el símbolo mínimo del codificador
    /// (<see cref="ILabelBarcodeEncoder.Minimum"/>) más, si se muestra, la línea de texto legible, que también
    /// debe caber a lo ancho. Redondeo hacia arriba a la precisión de la plantilla. Es la misma regla con la que
    /// <see cref="Compose"/> acepta o rechaza el elemento: diseñador y generación no pueden discrepar.
    /// </summary>
    public LabelBarcodeRequirement BarcodeRequirement(LabelBarcodeData data, bool showText, int dpi)
    {
        ArgumentNullException.ThrowIfNull(data);
        var minimum = barcodes.Minimum(data, dpi);
        var (textWidth, textHeight) = showText ? ReadableText(data) : (0m, 0m);
        return new(CeilMm(Math.Max(minimum.WidthMm, textWidth)), CeilMm(minimum.BarHeightMm + textHeight));
    }

    private (decimal Width, decimal Height) ReadableText(LabelBarcodeData data)
    {
        if (!fonts.Families.Contains(measurer.DefaultFamily, StringComparer.Ordinal))
            throw new DomainRuleViolationException("El servidor no dispone de tipografía para el texto del código de barras.");
        var style = BarcodeTextStyle;
        return (measurer.WidthMm(data.Value, style), measurer.Metrics(style).LineHeightMm);
    }

    private LabelTextStyle BarcodeTextStyle => new(measurer.DefaultFamily, BarcodeTextSizePt, false);

    private static decimal CeilMm(decimal value)
    {
        var scale = (decimal)Math.Pow(10, LabelGeometry.MillimeterDecimals);
        return Math.Ceiling(value * scale) / scale;
    }

    private static string Mm(decimal value) =>
        value.ToString("0." + new string('0', LabelGeometry.MillimeterDecimals), CultureInfo.InvariantCulture);

    private LabelBarcodeGraphic ComposeBarcode(LabelBarcodeElement element, LabelBarcodeData? data, string where, int dpi,
        string? product)
    {
        if (data is null || string.IsNullOrWhiteSpace(data.Value))
            throw new DomainRuleViolationException($"{where}: la plantilla requiere un código de barras y el producto no lo tiene.");
        var box = element.Box;
        LabelBarcodeRequirement required;
        try
        {
            required = BarcodeRequirement(data, element.ShowText, dpi);
        }
        catch (DomainRuleViolationException ex)
        {
            throw new DomainRuleViolationException($"{where}: {ex.Message}", ex);
        }
        if (!required.Admits(box))
        {
            var subject = string.IsNullOrWhiteSpace(product) ? where : $"{where} («{product}»)";
            throw new DomainRuleViolationException(
                $"{subject}: el código de barras necesita más espacio. A {dpi} DPI requiere al menos " +
                $"{Mm(required.WidthMm)} × {Mm(required.HeightMm)} mm y su espacio mide {Mm(box.WidthMm)} × {Mm(box.HeightMm)} mm. " +
                "Aumente su ancho y alto a esas dimensiones mínimas o utilice una etiqueta más grande.");
        }
        var style = BarcodeTextStyle;
        var textHeight = element.ShowText ? measurer.Metrics(style).LineHeightMm : 0m;
        var barHeight = box.HeightMm - textHeight;
        LabelBarcodeSymbol symbol;
        try
        {
            symbol = barcodes.Encode(new(data, box.WidthMm, barHeight, dpi));
        }
        catch (DomainRuleViolationException ex)
        {
            throw new DomainRuleViolationException($"{where}: {ex.Message}", ex);
        }
        var text = element.ShowText
            ? LabelTextLayout.Compose(element.Id, box with { YMm = box.YMm + barHeight, HeightMm = textHeight },
                data.Value, style, "Center", "Reject", measurer, where).Graphic
            : null;
        return new(element.Id, new(box.XMm + (box.WidthMm - symbol.WidthMm) / 2, box.YMm, symbol.WidthMm, barHeight),
            symbol, text);
    }

    private static string? Resolve(string field, LabelProductData data, string where) => field switch
    {
        "product.name" => data.ProductName,
        "product.sku" => data.Sku,
        "product.brand" => data.Brand,
        "presentation.name" => data.PresentationName,
        "presentation.baseQuantity" => data.BaseQuantity?.ToString(),
        "price.final" => PriceText(data.FinalPrice, where),
        _ => throw new InvalidOperationException($"Campo {field} sin resolución."),
    };

    /// <summary>Cero es un precio válido. Un importe fuera de escala se rechaza: redondear no corresponde a Labels.</summary>
    private static string PriceText(LabelPrice? price, string where)
    {
        if (price is null)
            throw new DomainRuleViolationException($"{where}: la plantilla requiere un precio y el producto no lo tiene.");
        if (price.Amount < 0 || !DecimalScale.Fits(price.Amount, FiscalPrecision.TaxAmount))
            throw new DomainRuleViolationException($"{where}: el precio final recibido no es un importe válido.");
        return price.CurrencySymbol + price.Amount.ToString("F" + FiscalPrecision.TaxAmount, CultureInfo.InvariantCulture);
    }
}
