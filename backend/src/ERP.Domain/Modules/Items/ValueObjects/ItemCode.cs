namespace ERP.Domain.Modules.Items.ValueObjects;

/// <summary>
/// Identidad del ítem. SKU es inmutable post-creación.
/// </summary>
public sealed class ItemCode
{
    /// <summary>Longitud máxima del nombre del ítem; fuente única para validadores, importación y persistencia.</summary>
    public const int ShortNameMaxLength = 300;

    /// <summary>La importación copia el nombre en la descripción: nunca admite menos que el nombre.</summary>
    public const int DescriptionMaxLength = ShortNameMaxLength;

    public string SKU { get; private set; } = null!;
    public string ShortName { get; private set; } = null!;
    public string Description { get; private set; } = null!;

    private ItemCode() { }

    public static ItemCode Create(string sku, string shortName, string description)
    {
        if (string.IsNullOrWhiteSpace(sku))
            throw new ArgumentException("El SKU es obligatorio.", nameof(sku));
        if (sku.Length > 50)
            throw new ArgumentException("El SKU no puede superar 50 caracteres.", nameof(sku));
        if (string.IsNullOrWhiteSpace(shortName))
            throw new ArgumentException("El nombre corto es obligatorio.", nameof(shortName));
        if (shortName.Length > ShortNameMaxLength)
            throw new ArgumentException(
                $"El nombre corto no puede superar {ShortNameMaxLength} caracteres.",
                nameof(shortName)
            );
        if (string.IsNullOrWhiteSpace(description))
            throw new ArgumentException("La descripción es obligatoria.", nameof(description));
        if (description.Length > DescriptionMaxLength)
            throw new ArgumentException(
                $"La descripción no puede superar {DescriptionMaxLength} caracteres.",
                nameof(description)
            );

        return new ItemCode
        {
            SKU = sku.Trim().ToUpperInvariant(),
            ShortName = shortName.Trim(),
            Description = description.Trim(),
        };
    }
}
