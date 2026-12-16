using System.Text.Json;
using ERP.Domain.Modules.Labels.ValueObjects;
namespace ERP.Application.Modules.Labels;

/// <summary>
/// Lectura tipada de una <see cref="LabelTemplateDefinition"/> ya validada. No repite sus reglas: el único
/// origen admitido es una definición aceptada por <c>Parse</c>.
/// </summary>
internal abstract record LabelElement(Guid Id, LabelBox Box)
{
    public static IReadOnlyList<LabelElement> Read(LabelTemplateDefinition definition)
    {
        using var document = JsonDocument.Parse(definition.Json);
        return document.RootElement.GetProperty("elements").EnumerateArray().Select(Read).ToArray();
    }

    private static LabelElement Read(JsonElement item)
    {
        var id = item.GetProperty("id").GetGuid();
        var box = new LabelBox(Mm("xMm"), Mm("yMm"), Mm("widthMm"), Mm("heightMm"));
        return Value("type") switch
        {
            "Text" => new LabelTextElement(id, box, Optional("text"), Optional("field"),
                new(Value("fontFamily"), Mm("fontSizePt"), item.GetProperty("bold").GetBoolean()),
                Value("alignment"), Value("overflow")),
            "Barcode" => new LabelBarcodeElement(id, box, item.GetProperty("showText").GetBoolean()),
            "Logo" => new LabelLogoElement(id, box),
            "Line" => new LabelLineElement(id, box, Mm("strokeMm"), Value("orientation") == "Horizontal"),
            "Rectangle" => new LabelRectangleElement(id, box, Mm("strokeMm")),
            var type => throw new InvalidOperationException($"Elemento {type} sin composición."),
        };

        decimal Mm(string key) => item.GetProperty(key).GetDecimal();
        string Value(string key) => item.GetProperty(key).GetString()!;
        string? Optional(string key) => item.TryGetProperty(key, out var value) ? value.GetString() : null;
    }
}
internal sealed record LabelTextElement(Guid Id, LabelBox Box, string? Text, string? Field, LabelTextStyle Style,
    string Alignment, string Overflow) : LabelElement(Id, Box);
internal sealed record LabelBarcodeElement(Guid Id, LabelBox Box, bool ShowText) : LabelElement(Id, Box);
internal sealed record LabelLogoElement(Guid Id, LabelBox Box) : LabelElement(Id, Box);
internal sealed record LabelLineElement(Guid Id, LabelBox Box, decimal StrokeMm, bool Horizontal) : LabelElement(Id, Box);
internal sealed record LabelRectangleElement(Guid Id, LabelBox Box, decimal StrokeMm) : LabelElement(Id, Box);
