using ERP.Domain.Exceptions;
namespace ERP.Domain.Modules.Labels.ValueObjects;

public sealed record LabelPrintProfile
{
    public string Name { get; }
    public int Dpi { get; }
    public LabelPrintProfile(string name, int dpi)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Contains('\0') || name.Trim().Length > 100 || dpi is not (203 or 300))
            throw new DomainRuleViolationException("Perfil PDF inválido: use 203 o 300 DPI y un nombre de hasta 100 caracteres.");
        Name = name.Trim();
        Dpi = dpi;
    }
}

public enum LabelContext { Central, Items, Purchases, Inventory }
