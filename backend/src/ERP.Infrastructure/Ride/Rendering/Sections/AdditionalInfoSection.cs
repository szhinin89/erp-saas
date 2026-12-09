using ERP.Application.Modules.Ride.Templates;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ERP.Infrastructure.Ride.Rendering.Sections;

/// <summary>
/// Campos adicionales del comprobante, en caja con borde — formato oficial del SRI
/// (<c>Nombre : Valor</c>, nunca texto corrido). Consume únicamente <c>AdditionalInfo</c> del layout.
///
/// Factura/NC omiten la caja vacía. Retención conserva su presentación anterior.
/// </summary>
public static class AdditionalInfoSection
{
    public static void Compose(IContainer container, InvoiceRideDocumentLayout layout)
    {
        if (layout.AdditionalInfo.Count == 0)
            return;

        Compose(container, layout.AdditionalInfo, commercial: true);
    }

    /// <summary>RETENTIONS-RIDE-PDF-RENDERER-03D — mismo render, para el Comprobante de Retención
    /// (<see cref="RetentionRideDocumentLayout"/> también expone <c>AdditionalInfo</c>, misma
    /// forma exacta) — evita duplicar esta sección para un segundo tipo de comprobante.</summary>
    public static void Compose(IContainer container, RetentionRideDocumentLayout layout) =>
        Compose(container, layout.AdditionalInfo);

    private static void Compose(
        IContainer container,
        IReadOnlyList<ERP.Domain.Modules.Ride.ValueObjects.RideAdditionalInfo> additionalInfo,
        bool commercial = false
    )
    {
        container
            .Element(c => commercial ? c.CommercialBox() : c.RideBox())
            .Column(column =>
            {
                column
                    .Item()
                    .Element(c => commercial ? c : c.Background(Colors.Grey.Lighten3))
                    .Padding(commercial ? 12 : 4)
                    .Text(commercial ? "INFORMACIÓN ADICIONAL" : "Información Adicional")
                    .Bold()
                    .FontSize(9);

                if (additionalInfo.Count == 0)
                    return;

                column
                    .Item()
                    .Element(c => commercial
                        ? c.PaddingHorizontal(12).PaddingBottom(12)
                        : c.Padding(6))
                    .Column(inner =>
                    {
                        inner.Spacing(2);
                        foreach (var field in additionalInfo)
                            inner.Item().Text($"{field.Name} : {field.Value}").FontSize(8);
                    });
            });
    }
}
