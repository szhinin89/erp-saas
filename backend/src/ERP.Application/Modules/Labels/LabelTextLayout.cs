using System.Globalization;
using ERP.Domain.Exceptions;
namespace ERP.Application.Modules.Labels;

/// <summary>Aplica la política de desbordamiento declarada. Nunca reduce la letra ni pierde texto sin aviso.</summary>
internal static class LabelTextLayout
{
    private const string Ellipsis = "…";
    private static readonly string[] Breaks = ["\r\n", "\n", "\r"];

    public static (LabelTextGraphic Graphic, bool Truncated) Compose(Guid elementId, LabelBox box, string text,
        LabelTextStyle style, string alignment, string overflow, ILabelTextMeasurer measurer, string where)
    {
        var truncated = false;
        IReadOnlyList<string> lines = text.Split(Breaks, StringSplitOptions.None);
        if (overflow == "Truncate")
        {
            var single = string.Join(' ', lines);
            truncated = !Fits(single);
            lines = [truncated ? Truncate(single) : single];
        }
        else if (overflow == "Wrap")
            lines = lines.SelectMany(Wrap).ToArray();

        var metrics = measurer.Metrics(style);
        if (lines.Count * metrics.LineHeightMm > box.HeightMm || lines.Any(line => !Fits(line)))
            throw new DomainRuleViolationException(
                $"{where}: el texto no cabe en su espacio; amplíe el elemento o reduzca la letra en la plantilla.");
        return (new LabelTextGraphic(elementId, box, style, lines.Select(Place).ToArray()), truncated);

        bool Fits(string value)
        {
            try { return measurer.WidthMm(value, style) <= box.WidthMm; }
            catch (DomainRuleViolationException ex)
            {
                throw new DomainRuleViolationException($"{where}: {ex.Message}", ex);
            }
        }

        LabelTextLine Place(string line, int index)
        {
            var free = box.WidthMm - measurer.WidthMm(line, style);
            var x = box.XMm + alignment switch { "Center" => free / 2, "Right" => free, _ => 0 };
            return new(line, x, box.YMm + index * metrics.LineHeightMm + metrics.AscentMm);
        }

        string Truncate(string value)
        {
            var length = LongestPrefix(value, Ellipsis);
            if (length == 0)
                throw new DomainRuleViolationException(
                    $"{where}: el espacio no admite ni un carácter; amplíe el elemento o reduzca la letra en la plantilla.");
            return value[..length].TrimEnd() + Ellipsis;
        }

        IEnumerable<string> Wrap(string paragraph)
        {
            var current = "";
            foreach (var word in paragraph.Split(' '))
            {
                var candidate = current.Length == 0 ? word : current + " " + word;
                if (Fits(candidate))
                {
                    current = candidate;
                    continue;
                }
                if (current.Length > 0)
                    yield return current;
                current = word;
                // Palabra más ancha que la línea: se divide por caracteres completos, sin perder contenido.
                while (!Fits(current))
                {
                    var length = LongestPrefix(current, "");
                    if (length == 0)
                        break; // Ni un carácter cabe: lo rechaza la comprobación final.
                    yield return current[..length];
                    current = current[length..];
                }
            }
            yield return current;
        }

        // Corta solo entre elementos de texto: no separa pares sustitutos ni diacríticos combinados.
        int LongestPrefix(string value, string suffix)
        {
            var starts = StringInfo.ParseCombiningCharacters(value);
            int low = 0, high = starts.Length;
            while (low < high)
            {
                var middle = (low + high + 1) / 2;
                var end = middle == starts.Length ? value.Length : starts[middle];
                if (Fits(value[..end] + suffix)) low = middle; else high = middle - 1;
            }
            return low == starts.Length ? value.Length : starts[low];
        }
    }
}
