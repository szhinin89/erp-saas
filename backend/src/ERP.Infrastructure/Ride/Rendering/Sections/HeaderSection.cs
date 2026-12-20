using System.Globalization;
using ERP.Application.Modules.Ride.Templates;
using ERP.Domain.Configuration.Constants;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ERP.Infrastructure.Ride.Rendering.Sections;

/// <summary>
/// Encabezado del RIDE: logo proporcional integrado con la identificación del emisor, sin
/// placeholder ni reserva de espacio cuando está ausente (razón social, nombre comercial, dirección,
/// obligación contable, régimen). Columna derecha: una única caja alta con los datos del
/// comprobante (tipo, número, autorización, ambiente, emisión, clave de acceso, código de barras
/// Code128). Consume únicamente <c>Issuer</c>/<c>Header</c> del layout y los bytes de
/// logo/código de barras ya resueltos por
/// <see cref="ERP.Infrastructure.Ride.Rendering.QuestPdfRideRenderer"/> — nunca lee storage,
/// branding ni el Building Block Codes directamente.
/// </summary>
public static class HeaderSection
{
    public static void Compose(
        IContainer container,
        InvoiceRideDocumentLayout layout,
        byte[]? logoBytes,
        byte[] barcodeImageBytes
    )
    {
        var issuer = layout.Issuer;
        var header = layout.Header;

        container.Row(row =>
        {
            row.RelativeItem(1.1f)
                .Element(c => logoBytes is null ? c.AlignTop() : c)
                .CommercialBox("#EEF1F4")
                .Padding(12)
                .Column(info =>
                {
                    info.Spacing(5);
                    if (logoBytes is not null)
                        info.Item().Height(78).PaddingBottom(8).AlignLeft()
                            .Image(logoBytes).FitArea();

                    info.Item().Element(c => logoBytes is null ? c
                            : c.BorderTop(0.6f).BorderColor("#CBD3DA").PaddingTop(8))
                        .Text(issuer.LegalName).Bold().FontSize(11);
                    if (issuer.TradeName is not null)
                        info.Item().Text(issuer.TradeName).FontSize(8);
                    if (issuer.Address is not null)
                        info.Item().Text($"Dirección Matriz: {issuer.Address}").FontSize(8);
                    info.Item()
                        .Text($"Dirección Sucursal: {header.EstablishmentAddress}")
                        .FontSize(8);
                    // Orden del RIDE de la ficha 2.34 (Anexo 21, Ejemplo 2).
                    if (issuer.SpecialTaxpayerNumber is not null)
                        info.Item()
                            .Text($"Contribuyente Especial Nro.: {issuer.SpecialTaxpayerNumber}")
                            .FontSize(8);
                    if (issuer.IsAccountingRequired.HasValue)
                        info.Item()
                            .Text(
                                $"Obligado a Llevar Contabilidad: {(issuer.IsAccountingRequired.Value ? "SI" : "NO")}"
                            )
                            .FontSize(8);
                    if (issuer.RetentionAgentResolution is not null)
                        info.Item()
                            .Text(
                                $"Agente de Retención Resolución No. {issuer.RetentionAgentResolution}"
                            )
                            .FontSize(8);
                    if (issuer.TaxRegime is not null)
                        info.Item().PaddingTop(1).Text(issuer.TaxRegime).FontSize(8);
                });

            row.ConstantItem(8);
            row.RelativeItem(1)
                .CommercialBox()
                .PaddingHorizontal(12)
                .PaddingVertical(logoBytes is null ? 6 : 12)
                .Column(right =>
                {
                    right.Spacing(1);

                    right.Item().Text($"R.U.C.: {issuer.IdentificationNumber}").Bold().FontSize(9);
                    right.Item().PaddingTop(1).Text(layout.DocumentTitle).Bold().FontSize(18);
                    right
                        .Item()
                        .PaddingTop(1)
                        .Text(
                            $"No. {header.Establishment}-{header.EmissionPoint}-{header.Sequential}"
                        )
                        .Bold().FontSize(11);
                    right.Item().PaddingTop(1).Text("NÚMERO DE AUTORIZACIÓN").Bold().FontSize(8);
                    right.Item().Text(header.AuthorizationNumber).FontSize(7);
                    right
                        .Item()
                        .PaddingTop(1)
                        .Text(text =>
                        {
                            text.DefaultTextStyle(x => x.FontSize(8));
                            text.Span("FECHA Y HORA DE AUTORIZACIÓN: ").Bold();
                            text.Span(
                                header.AuthorizationDate.HasValue
                                    ? header.AuthorizationDate.Value.ToString(
                                        "dd/MM/yyyy HH:mm:ss",
                                        CultureInfo.InvariantCulture
                                    )
                                    : "no disponible"
                            );
                        });
                    right
                        .Item()
                        .Text(text =>
                        {
                            text.DefaultTextStyle(x => x.FontSize(8));
                            text.Span("AMBIENTE: ").Bold();
                            text.Span(
                                SriEnvironmentCodes.IsProduction(header.Environment)
                                    ? "PRODUCCIÓN"
                                    : "PRUEBAS"
                            );
                        });
                    right
                        .Item()
                        .Text(text =>
                        {
                            text.DefaultTextStyle(x => x.FontSize(8));
                            text.Span("EMISIÓN: ").Bold();
                            text.Span(
                                header.EmissionType == "1"
                                    ? "NORMAL"
                                    : "INDISPONIBILIDAD DEL SISTEMA"
                            );
                        });
                    right.Item().Element(c =>
                        AccessKeyBarcodeSection.Compose(c, header.AccessKey, barcodeImageBytes, compact: true));
                });
        });
    }
}
