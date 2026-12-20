using System.Xml.Linq;
using ERP.Application.Modules.ElectronicDocuments.DTOs;

namespace ERP.Application.Modules.ElectronicDocuments.XmlBuilders;

/// <summary>Restricciones comunes de detallesAdicionales de Factura/NC v1.1.0.</summary>
internal static class ElectronicDocumentLineAdditionalDetails
{
    public static void Validate(IReadOnlyList<ElectronicDocumentAdditionalField>? fields, List<string> errors)
    {
        if (fields is null)
            return;
        if (fields.Count > 3)
            errors.Add("El SRI permite hasta 3 detalles adicionales por línea.");
        if (fields.Any(f => string.IsNullOrWhiteSpace(f.Name) || f.Name.Length > 300
            || string.IsNullOrWhiteSpace(f.Value) || f.Value.Length > 300))
            errors.Add("Cada nombre y valor de detalle adicional debe tener entre 1 y 300 caracteres.");
    }

    public static XElement? Build(IReadOnlyList<ElectronicDocumentAdditionalField>? fields) =>
        fields is not { Count: > 0 } ? null : new XElement("detallesAdicionales",
            fields.Select(f => new XElement("detAdicional", new XAttribute("nombre", f.Name),
                new XAttribute("valor", f.Value))));
}
