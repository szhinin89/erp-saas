using System.Globalization;
using ERP.Domain.Modules.Items.Entities;

namespace ERP.Application.Modules.InitialLoad.Processors;

/// <summary>
/// Índice por nombre y código de un catálogo de la empresa activa (marcas o categorías), leído una vez por lote
/// y fase y actualizado al crear entradas. Guarda copias, no entidades: sobrevive a la limpieza del
/// ChangeTracker entre páginas.
/// </summary>
internal sealed class ItemImportCatalogIndex
{
    private const int CodeMaxLength = Brand.MaxCodeLength; // mismo máximo en marca y categoría

    private readonly Dictionary<string, Entry> _byName = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _codes = new(StringComparer.OrdinalIgnoreCase);

    public sealed record Entry(Guid Id, bool IsActive);

    /// <summary>El nombre no es único en el catálogo: una entrada activa prevalece sobre una homónima inactiva.</summary>
    public void Add(Guid id, string name, string code, bool isActive)
    {
        _codes.Add(code);
        if (!_byName.TryGetValue(name, out var current) || (isActive && !current.IsActive))
            _byName[name] = new Entry(id, isActive);
    }

    public Entry? FindByName(string? name) =>
        name is not null && _byName.TryGetValue(name.Trim(), out var entry) ? entry : null;

    /// <summary>
    /// Código derivado del nombre. Nombres distintos pueden derivar el mismo código ("Van Camps" y
    /// "Van Camp's"): si está ocupado se usa el primer sufijo libre (-2, -3, …) recortando la base al
    /// máximo. Se consideran los códigos de la empresa (activos e inactivos) y los creados en el lote.
    /// </summary>
    public string DeriveCode(string name)
    {
        var upper = name.Trim().ToUpperInvariant();
        var code = new string(upper.Where(c => char.IsLetterOrDigit(c) || c == '-' || c == '_').ToArray());
        code = code.Length == 0 ? "CAT" : Truncate(code, CodeMaxLength);
        if (!_codes.Contains(code))
            return code;

        // Las alternativas son distintas entre sí: con una más que los códigos ocupados siempre hay una libre.
        var alternatives = _codes.Count + 1;
        for (var i = 0; i < alternatives; i++)
        {
            var suffix = "-" + (i + 2).ToString(CultureInfo.InvariantCulture);
            var candidate = Truncate(code, CodeMaxLength - suffix.Length) + suffix;
            if (!_codes.Contains(candidate))
                return candidate;
        }
        throw new InvalidOperationException("Invariante violada: no hay código de catálogo disponible.");
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length > maxLength ? value[..maxLength] : value;
}
