using System.Globalization;
using System.Text;
using ERP.Domain.Exceptions;

namespace ERP.Domain.Modules.Labels.Services;

public static class LabelNameNormalizer
{
    internal static string NormalizeRequired(string name, int maxLength)
    {
        if (name.Contains('\0'))
            throw new DomainRuleViolationException("El nombre contiene caracteres no admitidos.");
        var normalized = Normalize(name);
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > maxLength)
            throw new DomainRuleViolationException("Nombre normalizado de etiqueta inválido.");
        return normalized;
    }

    public static string Normalize(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return string.Empty;

        var decomposed = name.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        var pendingSpace = false;

        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
                continue;

            if (char.IsWhiteSpace(ch))
            {
                pendingSpace = sb.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                sb.Append(' ');
                pendingSpace = false;
            }

            sb.Append(char.ToLowerInvariant(ch));
        }

        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
