using System.Globalization;
using ERP.Application.Modules.Ride.Templates;
using ERP.Domain.Common;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ERP.Infrastructure.Ride.Rendering.Sections;

/// <summary>
/// Tabla de líneas de detalle, con bordes por celda y encabezado destacado — formato oficial
/// del SRI. Consume únicamente <c>Lines</c> del layout — nunca recalcula subtotales.
///
/// Los datos adicionales del XML se presentan debajo de la descripción.
/// </summary>
public static class LinesSection
{
    public static void Compose(IContainer container, InvoiceRideDocumentLayout layout)
    {
        if (layout.Lines.Count == 0)
        {
            container.RideBox().Padding(6).Text("Sin líneas de detalle.").FontSize(8);
            return;
        }

        var hasAuxiliaryCode = layout.Lines.Any(l => l.AuxiliaryCode is not null);
        container.CommercialBox().Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.RelativeColumn(1.3f); // Cód. Principal
                if (hasAuxiliaryCode)
                    columns.RelativeColumn(1.3f);
                columns.RelativeColumn(4.5f); // Descripción
                columns.RelativeColumn(1f); // Cantidad
                columns.RelativeColumn(1.2f); // Precio Unitario
                columns.RelativeColumn(1f); // Descuento
                columns.RelativeColumn(1.2f); // Precio Total
            });

            table.Header(header =>
            {
                header.Cell().Element(HeaderCell).Text("Cod. Principal");
                if (hasAuxiliaryCode)
                    header.Cell().Element(HeaderCell).Text("Cod. Auxiliar");
                header.Cell().Element(HeaderCell).Text("Descripción");
                header.Cell().Element(HeaderCell).AlignRight().Text("Cant.");
                header.Cell().Element(HeaderCell).AlignRight().Text("P. unit.");
                header.Cell().Element(HeaderCell).AlignRight().Text("Desc.");
                header.Cell().Element(HeaderCell).AlignRight().Text("Importe");
            });

            foreach (var line in layout.Lines)
            {
                table.Cell().Element(BodyCell).Text(line.Code);
                if (hasAuxiliaryCode)
                    table.Cell().Element(BodyCell).Text(line.AuxiliaryCode ?? string.Empty);
                table.Cell().Element(BodyCell).Column(description =>
                {
                    description.Item().Text(line.Description).SemiBold().FontSize(8);
                    foreach (var detail in line.AdditionalDetails)
                        description.Item().PaddingTop(2).Text($"{detail.Name}: {detail.Value}")
                            .FontSize(7).FontColor(Colors.Grey.Darken2);
                });
                table
                    .Cell()
                    .Element(BodyCell)
                    .AlignRight()
                    .Text(
                        line.Quantity.ToString(
                            $"F{layout.Precision.QuantityDecimals}",
                            CultureInfo.InvariantCulture
                        )
                    );
                table
                    .Cell()
                    .Element(BodyCell)
                    .AlignRight()
                    .Text(
                        line.UnitPrice.ToString(
                            $"F{layout.Precision.SalesUnitPriceDecimals}",
                            CultureInfo.InvariantCulture
                        )
                    );
                table
                    .Cell()
                    .Element(BodyCell)
                    .AlignRight()
                    .Text(
                        line.Discount.ToString(
                            $"F{FiscalPrecision.TaxAmount}",
                            CultureInfo.InvariantCulture
                        )
                    );
                table
                    .Cell()
                    .Element(BodyCell)
                    .AlignRight()
                    .Text(
                        line.Subtotal.ToString(
                            $"F{FiscalPrecision.TaxAmount}",
                            CultureInfo.InvariantCulture
                        )
                    ).SemiBold();
            }
        });
    }

    private static IContainer HeaderCell(IContainer container) =>
        container
            .Background("#EEF1F4")
            .BorderBottom(0.6f).BorderColor("#CBD3DA")
            .PaddingVertical(8).PaddingHorizontal(9)
            .DefaultTextStyle(x => x.Bold().FontSize(8));

    private static IContainer BodyCell(IContainer container) =>
        container.ShowEntire().BorderBottom(0.5f).BorderColor("#CBD3DA").PaddingVertical(5).PaddingHorizontal(9).DefaultTextStyle(x => x.FontSize(8));
}
