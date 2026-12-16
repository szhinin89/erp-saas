using System.Text.Json;
using ERP.Domain.Exceptions;

namespace ERP.Domain.Modules.Labels.ValueObjects;

/// <summary>Definición declarativa cerrada. Las cadenas de texto se representan literalmente.</summary>
public sealed class LabelTemplateDefinition
{
    public const int SchemaVersion = 1;
    public const int MaxElements = 50;
    public const int MaxFixedTextLength = 500;
    // Límite defensivo del documento, no un límite de PDF.
    public const int MaxJsonLength = 512_000;
    private static readonly HashSet<string> TextFields = new(StringComparer.Ordinal)
    {
        "product.name", "product.sku", "product.brand", "presentation.name",
        "presentation.baseQuantity", "price.final",
    };

    public string Json { get; }
    public decimal WidthMm { get; }
    public decimal HeightMm { get; }
    public int ElementCount { get; }

    private LabelTemplateDefinition(string json, decimal width, decimal height, int elementCount)
    {
        Json = json;
        WidthMm = width;
        HeightMm = height;
        ElementCount = elementCount;
    }

    /// <param name="allowedFonts">Familias autorizadas por el servidor; nunca por el cliente.</param>
    public static LabelTemplateDefinition Parse(string json, IReadOnlyCollection<string> allowedFonts)
    {
        ArgumentNullException.ThrowIfNull(allowedFonts);
        if (string.IsNullOrWhiteSpace(json) || json.Length > MaxJsonLength)
            throw Invalid("Definición vacía o demasiado grande.");
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
            var root = document.RootElement;
            ValidateKeys(root, "schemaVersion", "widthMm", "heightMm", "elements");
            if (!root.TryGetProperty("schemaVersion", out var schema) ||
                schema.ValueKind != JsonValueKind.Number || !schema.TryGetInt32(out var version) || version != SchemaVersion)
                throw Invalid("Versión de esquema no soportada.");
            var width = Number(root, "widthMm");
            var height = Number(root, "heightMm");
            LabelGeometry.ValidateLabel(width, height);
            if (!root.TryGetProperty("elements", out var elements) || elements.ValueKind != JsonValueKind.Array ||
                elements.GetArrayLength() > MaxElements)
                throw Invalid("Colección de elementos inválida.");
            var ids = new HashSet<Guid>();
            var shapes = new List<Shape>();
            foreach (var element in elements.EnumerateArray())
                shapes.Add(ValidateElement(element, width, height, allowedFonts, ids));
            ValidateOcclusion(shapes);
            return new LabelTemplateDefinition(root.GetRawText(), width, height, shapes.Count);
        }
        catch (JsonException)
        {
            throw Invalid("JSON de plantilla inválido.");
        }
    }

    private static Shape ValidateElement(JsonElement item, decimal width, decimal height,
        IReadOnlyCollection<string> allowedFonts, HashSet<Guid> ids)
    {
        var type = Text(item, "type");
        string[] common = ["id", "type", "xMm", "yMm", "widthMm", "heightMm"];
        string[] extra = type switch
        {
            "Text" => ["text", "field", "fontFamily", "fontSizePt", "alignment", "bold", "overflow"],
            "Barcode" => ["field", "showText"],
            "Logo" => [],
            "Line" => ["strokeMm", "orientation"],
            "Rectangle" => ["strokeMm"],
            _ => throw Invalid("Tipo de elemento no permitido."),
        };
        ValidateKeys(item, [.. common, .. extra]);
        if (!Guid.TryParseExact(Text(item, "id"), "D", out var id) || id == Guid.Empty || !ids.Add(id))
            throw Invalid("Identificador de elemento inválido o repetido.");
        var x = Number(item, "xMm");
        var y = Number(item, "yMm");
        var w = Number(item, "widthMm");
        var h = Number(item, "heightMm");
        LabelGeometry.ValidateBox(x, y, w, h, width, height);
        var box = new Box(x, y, w, h);
        var protectedContent = false;
        Box[] painted = [box];
        switch (type)
        {
            case "Text":
                protectedContent = ValidateText(item, allowedFonts);
                break;
            case "Barcode":
                if (Text(item, "field") != "barcode.value")
                    throw Invalid("Campo de código de barras no permitido.");
                Boolean(item, "showText");
                protectedContent = true;
                break;
            case "Line":
            case "Rectangle":
                var stroke = Number(item, "strokeMm");
                LabelGeometry.ValidateMeasure(stroke, 0.01m, Math.Min(w, h));
                if (type == "Line")
                {
                    var orientation = Choice(item, "orientation", "Horizontal", "Vertical");
                    painted = orientation == "Horizontal"
                        ? [new Box(x, y + (h - stroke) / 2, w, stroke)]
                        : [new Box(x + (w - stroke) / 2, y, stroke, h)];
                }
                else
                {
                    // Borde interior; no se considera pintado el centro del rectángulo.
                    painted = [new Box(x, y, w, stroke), new Box(x, y + h - stroke, w, stroke),
                        new Box(x, y, stroke, h), new Box(x + w - stroke, y, stroke, h)];
                }
                break;
        }
        return new Shape(box, protectedContent, painted);
    }

    private static bool ValidateText(JsonElement item, IReadOnlyCollection<string> allowedFonts)
    {
        var hasText = item.TryGetProperty("text", out _);
        var hasField = item.TryGetProperty("field", out _);
        if (hasText == hasField)
            throw Invalid("Indique texto fijo o campo, no ambos.");
        if (hasText && (Text(item, "text").Length > MaxFixedTextLength ||
            string.IsNullOrWhiteSpace(Text(item, "text"))))
            throw Invalid("Texto fijo vacío o demasiado largo.");
        var field = hasField ? Text(item, "field") : null;
        if (field is not null && !TextFields.Contains(field))
            throw Invalid("Campo de texto no permitido.");
        if (!allowedFonts.Contains(Text(item, "fontFamily"), StringComparer.Ordinal))
            throw Invalid("Familia tipográfica no autorizada.");
        var size = Number(item, "fontSizePt");
        if (size <= 0 || size > 500)
            throw Invalid("Tamaño de letra inválido.");
        Choice(item, "alignment", "Left", "Center", "Right");
        Boolean(item, "bold");
        var overflow = Choice(item, "overflow", "Reject", "Wrap", "Truncate");
        if (field == "price.final" && overflow != "Reject")
            throw Invalid("El precio no puede truncarse ni dividirse.");
        return field == "price.final";
    }

    private static void ValidateOcclusion(List<Shape> shapes)
    {
        for (var i = 0; i < shapes.Count; i++)
        {
            if (!shapes[i].Protected)
                continue;
            // Conservador: una figura previa o posterior no puede invadir la caja reservada.
            for (var j = 0; j < shapes.Count; j++)
                if (j != i && shapes[j].Painted.Any(shapes[i].Bounds.Intersects))
                    throw Invalid("Un elemento invade el espacio reservado para el precio o código de barras.");
        }
    }

    private static void ValidateKeys(JsonElement item, params string[] keys)
    {
        if (item.ValueKind != JsonValueKind.Object)
            throw Invalid("Se esperaba un objeto de plantilla.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in item.EnumerateObject())
            if (!seen.Add(property.Name) || !keys.Contains(property.Name, StringComparer.Ordinal))
                throw Invalid("Propiedad repetida o no permitida en la plantilla.");
    }

    private static string Text(JsonElement item, string key)
    {
        if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty(key, out var value) ||
            value.ValueKind != JsonValueKind.String)
            throw Invalid("Propiedad textual de plantilla inválida.");
        var text = value.GetString()!;
        if (text.Contains('\0'))
            throw Invalid("Texto de plantilla con caracteres no admitidos.");
        return text;
    }

    private static decimal Number(JsonElement item, string key)
    {
        if (!item.TryGetProperty(key, out var value) || value.ValueKind != JsonValueKind.Number ||
            !value.TryGetDecimal(out var result))
            throw Invalid("Propiedad numérica de plantilla inválida.");
        return result;
    }

    private static void Boolean(JsonElement item, string key)
    {
        if (!item.TryGetProperty(key, out var value) ||
            value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw Invalid("Propiedad booleana de plantilla inválida.");
    }

    private static string Choice(JsonElement item, string key, params string[] values)
    {
        var value = Text(item, key);
        if (!values.Contains(value, StringComparer.Ordinal))
            throw Invalid("Opción de plantilla no permitida.");
        return value;
    }

    private static DomainRuleViolationException Invalid(string message) => new(message);
    private readonly record struct Box(decimal X, decimal Y, decimal W, decimal H)
    {
        public bool Intersects(Box other) => X < other.X + other.W && other.X < X + W &&
            Y < other.Y + other.H && other.Y < Y + H;
    }
    private sealed record Shape(Box Bounds, bool Protected, Box[] Painted);
}
