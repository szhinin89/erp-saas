using System.Globalization;
using ERP.Application.Modules.Ride.Templates;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ERP.Infrastructure.Ride.Rendering.Sections;

/// <summary>
/// Formas de pago declaradas, en tabla con bordes — formato oficial del SRI. Consume
/// únicamente <c>Payments</c> del layout. Las columnas "Plazo"/"Unidad" solo se agregan cuando
/// al menos un pago realmente las trae (crédito) — el formato oficial muestra únicamente
/// "Forma de pago"/"Valor" para pagos de contado, sin columnas vacías de relleno.
/// </summary>
public static class PaymentsSection
{
    public static void Compose(IContainer container, InvoiceRideDocumentLayout layout)
    {
        if (!layout.PaymentsApplicable)
            return;

        if (layout.Payments.Count == 0)
        {
            container.RideBox().Padding(6).Text("Sin formas de pago registradas.").FontSize(8);
            return;
        }

        var hasCreditTerms = layout.Payments.Any(p => p.Term.HasValue || p.TimeUnit is not null);

        container.CommercialBox().Padding(12).Column(section =>
        {
            section.Item().PaddingBottom(7).Text("FORMAS Y PLAZOS DE PAGO").Bold().FontSize(9);
            section.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn(5);
                    columns.RelativeColumn(1.5f);
                    if (hasCreditTerms)
                    {
                        columns.RelativeColumn(1);
                        columns.RelativeColumn(1.5f);
                    }
                });

                table.Header(header =>
                {
                    header.Cell().Element(HeaderCell).Text("Forma de pago");
                    header.Cell().Element(HeaderCell).Text("Valor");
                    if (hasCreditTerms)
                    {
                        header.Cell().Element(HeaderCell).Text("Plazo");
                        header.Cell().Element(HeaderCell).Text("Unidad");
                    }
                });

                foreach (var payment in layout.Payments)
                {
                    var label = layout.PaymentMethodNames.TryGetValue(payment.PaymentMethodCode, out var name)
                        ? $"{payment.PaymentMethodCode} — {name}"
                        : payment.PaymentMethodCode;
                    table.Cell().Element(BodyCell).Text(label);
                    table
                        .Cell()
                        .Element(BodyCell)
                        .AlignRight()
                        .Text(payment.Amount.ToString("F2", CultureInfo.InvariantCulture));
                    if (hasCreditTerms)
                    {
                        table
                            .Cell()
                            .Element(BodyCell)
                            .AlignRight()
                            .Text(payment.Term?.ToString(CultureInfo.InvariantCulture) ?? "-");
                        table.Cell().Element(BodyCell).Text(payment.TimeUnit ?? "-");
                    }
                }
            });
        });
    }

    private static IContainer HeaderCell(IContainer container) =>
        container
            .BorderTop(0.6f).BorderColor("#CBD3DA")
            .PaddingVertical(5).PaddingHorizontal(2)
            .DefaultTextStyle(x => x.Bold().FontSize(8));

    private static IContainer BodyCell(IContainer container) =>
        container.BorderBottom(0.5f).BorderColor("#CBD3DA").PaddingVertical(5).PaddingHorizontal(2).DefaultTextStyle(x => x.FontSize(8));
}
