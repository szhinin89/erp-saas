using System.Globalization;
using ERP.Application.Modules.Ride.Templates;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace ERP.Infrastructure.Ride.Rendering.Sections;

/// <summary>
/// Datos del comprador — caja independiente con borde, formato oficial del SRI. Consume
/// únicamente <c>Receiver</c>/<c>Header</c> del layout (el emisor ya se muestra en
/// <see cref="HeaderSection"/>, esta sección nunca lo repite).
///
/// "Placa / Matrícula" y "Guía Remisión" se muestran siempre como etiqueta, sin valor —
/// son campos estructurales del formato oficial (solo aplican a combustibles/traslado de
/// mercadería) que <c>RideModel</c> no modela porque el XML de factura estándar no los trae.
/// Mostrar la etiqueta en blanco replica la apariencia oficial sin inventar ningún dato.
/// </summary>
public static class BuyerSection
{
    public static void Compose(IContainer container, InvoiceRideDocumentLayout layout)
    {
        var receiver = layout.Receiver;
        var header = layout.Header;

        container
            .CommercialBox()
            .Padding(12)
            .Column(column =>
            {
                column.Spacing(5);
                column.Item().Row(row =>
                    {
                        row.RelativeItem(3).Column(client =>
                        {
                            client.Spacing(3);
                            client.Item().Text("CLIENTE").Bold().FontSize(8);
                            client.Item().Text(receiver.LegalName).Bold().FontSize(10);
                            client.Item().Text($"Identificación: {receiver.IdentificationNumber}").FontSize(8);
                        });
                        row.RelativeItem(2).Column(details =>
                        {
                            details.Spacing(4);
                            details.Item().Text($"Fecha de emisión: {header.IssueDate:dd/MM/yyyy}").Bold().FontSize(8);
                            details.Item().Text($"Dirección: {receiver.Address ?? string.Empty}").FontSize(8);
                        });
                    });
                if (header.ModifiedDocument is { } modified)
                {
                    column.Item().BorderTop(0.6f).BorderColor("#CBD3DA").PaddingTop(6)
                        .Text($"Comprobante modificado: {modified.DocumentTypeCode}  /  {modified.Number}  |  Fecha de emisión: {modified.IssueDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}").FontSize(8);
                }
                if (header.Reason is not null)
                    column.Item().Text($"Motivo de modificación: {header.Reason}").FontSize(8);
            });
    }
}
