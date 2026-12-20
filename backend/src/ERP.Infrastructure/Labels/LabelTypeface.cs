using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using ERP.Domain.Exceptions;
using SkiaSharp;
namespace ERP.Infrastructure.Labels;

/// <summary>
/// Único criterio tipográfico de Labels para catálogo, medición y dibujo. Solo resuelve familias instaladas con
/// contornos vectoriales; nunca sustituye una familia por otra. La validación se realiza una vez por proceso.
/// </summary>
internal sealed class LabelTypeface
{
    // ASCII imprimible (incluye Code 128), alfabeto español, puntos suspensivos de Truncate y monedas.
    private static readonly string Required =
        string.Concat(Enumerable.Range('!', '~' - '!' + 1).Select(c => (char)c)) + " ÁÉÍÓÚÜÑáéíóúüñ¿¡ºª°…€£¥¢";

    // Preferencia fija: el orden de enumeración de fuentes instaladas no es estable entre servidores.
    private static readonly string[] Preferred = ["Segoe UI", "Arial", "Liberation Sans", "DejaVu Sans", "Noto Sans"];

    private static readonly Lazy<Dictionary<(string Family, bool Bold), LabelTypeface>> Compatible = new(Load);
    private static readonly Lazy<string[]> CompatibleFamilies = new(() =>
        Compatible.Value.Keys.Select(k => k.Family).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray());

    private readonly SKTypeface typeface;
    private readonly ConcurrentDictionary<ushort, bool> outlines = new();

    private LabelTypeface(SKTypeface typeface) => this.typeface = typeface;

    public static IReadOnlyCollection<string> Families => CompatibleFamilies.Value;
    public static string DefaultFamily => SelectDefault(CompatibleFamilies.Value);

    public static LabelTypeface Resolve(string family, bool bold) =>
        Compatible.Value.TryGetValue((family, bold), out var found) ? found
            : throw new DomainRuleViolationException($"La fuente «{family}» no está disponible para etiquetas en el servidor.");

    /// <summary>Referencia de 1.000 pt, sin ajuste a la rejilla de una pantalla. El llamador libera la fuente.</summary>
    public SKFont ReferenceFont() => new(typeface, 1000)
    {
        Subpixel = true,
        LinearMetrics = true,
        Hinting = SKFontHinting.None,
    };

    /// <summary>Glifos del texto; rechaza los ausentes o sin contorno. Un espacio o carácter de formato puede no tener tinta.</summary>
    public ushort[] Glyphs(string text)
    {
        var glyphs = typeface.GetGlyphs(text);
        var runes = text.EnumerateRunes().ToArray();
        if (glyphs.Length != runes.Length)
            throw new DomainRuleViolationException("el texto contiene caracteres no válidos.");
        for (var i = 0; i < glyphs.Length; i++)
            if (glyphs[i] == 0 || (!HasOutline(glyphs[i]) && !IsInkless(runes[i])))
                throw new DomainRuleViolationException(
                    $"la fuente «{typeface.FamilyName}» no puede imprimir el carácter «{runes[i]}» (U+{runes[i].Value:X4}).");
        return glyphs;
    }

    private static string SelectDefault(string[] families) =>
        Preferred.FirstOrDefault(p => families.Contains(p, StringComparer.Ordinal))
        ?? families.Order(StringComparer.Ordinal).FirstOrDefault()
        ?? throw new DomainRuleViolationException("El servidor no dispone de fuentes compatibles con la impresión de etiquetas.");

    private static Dictionary<(string, bool), LabelTypeface> Load()
    {
        var compatible = new Dictionary<(string, bool), LabelTypeface>();
        var rejected = new HashSet<SKTypeface>(ReferenceEqualityComparer.Instance);
        foreach (var family in SKFontManager.Default.FontFamilies.Distinct(StringComparer.Ordinal))
        {
            if (Find(family, SKFontStyle.Normal, rejected) is not { } normal)
                continue;
            if (Find(family, SKFontStyle.Bold, rejected) is not { } bold)
            {
                rejected.Add(normal.typeface);
                continue;
            }
            compatible[(family, false)] = normal;
            compatible[(family, true)] = bold;
        }
        // Skia comparte instancias: la sustituta rechazada para una familia puede ser la aceptada de otra,
        // o su predeterminada global. Por eso se libera al final y sin tocar las que siguen en uso.
        rejected.ExceptWith(compatible.Values.Select(v => v.typeface));
        rejected.Remove(SKTypeface.Default);
        foreach (var unused in rejected)
            unused.Dispose();
        return compatible;
    }

    private static LabelTypeface? Find(string family, SKFontStyle style, HashSet<SKTypeface> rejected)
    {
        // Skia devuelve otra familia cuando no encuentra la pedida: no se acepta esa sustitución.
        var found = SKTypeface.FromFamilyName(family, style);
        if (found is null)
            return null;
        if (string.Equals(found.FamilyName, family, StringComparison.OrdinalIgnoreCase) && IsCompatible(found))
            return new(found);
        rejected.Add(found);
        return null;
    }

    private static bool IsCompatible(SKTypeface candidate)
    {
        // Primero el mapa de caracteres: descarta la mayoría de familias sin extraer contornos.
        var glyphs = candidate.GetGlyphs(Required);
        if (glyphs.Length != Required.Length || glyphs.Contains((ushort)0))
            return false;
        var resolved = new LabelTypeface(candidate);
        for (var i = 0; i < glyphs.Length; i++)
            if (Required[i] != ' ' && !resolved.HasOutline(glyphs[i]))
                return false;
        return true;
    }

    private bool HasOutline(ushort glyph) => outlines.GetOrAdd(glyph, static (id, self) =>
    {
        using var font = self.ReferenceFont();
        using var path = font.GetGlyphPath(id);
        return path is { IsEmpty: false };
    }, this);

    private static bool IsInkless(Rune rune) =>
        Rune.IsWhiteSpace(rune) || Rune.GetUnicodeCategory(rune) == UnicodeCategory.Format;
}
