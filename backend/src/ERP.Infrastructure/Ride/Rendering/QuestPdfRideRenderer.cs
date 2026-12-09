using ERP.Application.Common.Interfaces;
using ERP.Application.Modules.Ride.Barcodes;
using ERP.Application.Modules.Ride.Qr;
using ERP.Application.Modules.Ride.Rendering;
using ERP.Application.Modules.Ride.Templates;
using ERP.Infrastructure.Ride.Rendering.Sections;
using QuestPDF.Fluent;
using QuestPDF.Helpers;

namespace ERP.Infrastructure.Ride.Rendering;

/// <summary>
/// Única implementación de <see cref="IRideRenderer"/> (ADR-025 §13). Transformación pura:
/// <see cref="IRideDocumentLayout"/> → PDF. Nunca vuelve a interpretar XML, nunca consulta
/// <c>RideModel</c> directamente ni ningún repositorio — todo dato visual proviene exclusivamente
/// de las propiedades ya compuestas del layout recibido. Dos excepciones puntuales de I/O, ambas
/// resueltas antes de componer el documento: la generación visual del QR, delegada a
/// <see cref="IRideQrCodeGenerator"/> (contrato interno de Ride, ADR-025 §8), y la lectura de los
/// bytes del logo de marca vía <see cref="IFileStorage"/> (interfaz ya existente, sin
/// modificarla) — nunca implementadas aquí.
///
/// COR-03, candidato pendiente de aprobación visual: composición de la referencia aprobada,
/// emisor y logo integrados a la izquierda, bloque tributario a la derecha, cliente en dos
/// columnas, detalle con separadores horizontales y resumen diferenciado junto a información
/// adicional/pagos. Conserva campos fiscales, Code128 y QR; no calcula datos de negocio.
///
/// Soporta dos formas de layout: <see cref="InvoiceRideDocumentLayout"/> (Factura/Nota de
/// Crédito, Fase 6) y <see cref="RetentionRideDocumentLayout"/> (Comprobante de Retención,
/// RETENTIONS-RIDE-PDF-RENDERER-03D) — el chequeo sigue siendo sobre la FORMA de los datos ya
/// compuestos, nunca sobre <c>RideDocumentType</c> ni un <c>switch</c> documental: cada forma usa
/// sus propias Sections (<c>Retention*Section</c>), reutilizando las que ya son genéricas por
/// forma de datos (<c>AdditionalInfoSection</c>/<c>QrFooterSection</c>, con overload para cada
/// layout) sin tocar el render de Factura/Nota de Crédito. Un layout no soportado produce una
/// excepción que <c>RidePipeline</c> ya captura (Fase 5) y convierte en
/// <c>RideOutcome.Failed</c> — nunca se propaga sin control.
/// </summary>
public sealed class QuestPdfRideRenderer : IRideRenderer
{
    private readonly IRideQrCodeGenerator _qrCodeGenerator;
    private readonly IRideBarcodeGenerator _barcodeGenerator;
    private readonly IFileStorage _fileStorage;

    public QuestPdfRideRenderer(
        IRideQrCodeGenerator qrCodeGenerator,
        IRideBarcodeGenerator barcodeGenerator,
        IFileStorage fileStorage
    )
    {
        _qrCodeGenerator = qrCodeGenerator;
        _barcodeGenerator = barcodeGenerator;
        _fileStorage = fileStorage;
    }

    public Task<byte[]> RenderAsync(IRideDocumentLayout layout, CancellationToken ct = default) =>
        layout switch
        {
            InvoiceRideDocumentLayout invoiceLayout => RenderInvoiceAsync(invoiceLayout, ct),
            RetentionRideDocumentLayout retentionLayout => RenderRetentionAsync(
                retentionLayout,
                ct
            ),
            _ => throw new NotSupportedException(
                $"QuestPdfRideRenderer no soporta todavía el tipo de layout '{layout.GetType().Name}'."
            ),
        };

    private async Task<byte[]> RenderInvoiceAsync(
        InvoiceRideDocumentLayout invoiceLayout,
        CancellationToken ct
    )
    {
        var qrImageBytes = _qrCodeGenerator.Generate(invoiceLayout.Header.AccessKey);
        var barcodeImageBytes = _barcodeGenerator.Generate(invoiceLayout.Header.AccessKey);
        var logoBytes = await ResolveLogoBytesAsync(invoiceLayout.Branding, ct);

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(28);
                page.DefaultTextStyle(style => style.FontSize(8).FontColor("#243444"));

                page.Header()
                    .Element(c =>
                        HeaderSection.Compose(c, invoiceLayout, logoBytes, barcodeImageBytes)
                    );

                page.Content()
                    .PaddingVertical(10)
                    .Column(column =>
                    {
                        column.Spacing(9);
                        column.Item().Element(c => BuyerSection.Compose(c, invoiceLayout));
                        column.Item().PaddingTop(2).Text("DETALLE DE PRODUCTOS").Bold().FontSize(10);
                        column.Item().Element(c => LinesSection.Compose(c, invoiceLayout));
                        column
                            .Item()
                            .Row(row =>
                            {
                                row.RelativeItem(1.45f)
                                    .Column(left =>
                                    {
                                        left.Spacing(10);
                                        if (invoiceLayout.AdditionalInfo.Count > 0)
                                            left.Item()
                                                .Element(c => AdditionalInfoSection.Compose(c, invoiceLayout));
                                        if (invoiceLayout.PaymentsApplicable)
                                            left.Item()
                                                .Element(c => PaymentsSection.Compose(c, invoiceLayout));
                                    });
                                row.ConstantItem(12);
                                row.RelativeItem(1)
                                    .Element(c => TaxSummarySection.Compose(c, invoiceLayout));
                            });
                    });

                page.Footer().BorderTop(0.6f).BorderColor("#CBD3DA").PaddingTop(6).Row(footer =>
                {
                    footer.ConstantItem(34).Height(34).Image(qrImageBytes).FitArea();
                    footer.RelativeItem().PaddingLeft(8).Column(text =>
                    {
                        text.Item().Text("Representación impresa del comprobante electrónico.").FontSize(7);
                        text.Item().Text("www.sri.gob.ec").FontSize(7);
                        if (invoiceLayout.Branding.FooterText is { } brandingFooter)
                            text.Item().Text(brandingFooter).FontSize(7);
                    });
                    footer.ConstantItem(40).AlignRight().Text(text =>
                    {
                        text.CurrentPageNumber();
                        text.Span(" / ");
                        text.TotalPages();
                    });
                });
            });
        });

        return document.GeneratePdf();
    }

    private async Task<byte[]> RenderRetentionAsync(
        RetentionRideDocumentLayout retentionLayout,
        CancellationToken ct
    )
    {
        var qrImageBytes = _qrCodeGenerator.Generate(retentionLayout.Header.AccessKey);
        var barcodeImageBytes = _barcodeGenerator.Generate(retentionLayout.Header.AccessKey);
        var logoBytes = await ResolveLogoBytesAsync(retentionLayout.Branding, ct);

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(20);
                page.DefaultTextStyle(style => style.FontSize(8));

                page.Header()
                    .Element(c =>
                        RetentionHeaderSection.Compose(
                            c,
                            retentionLayout,
                            logoBytes,
                            barcodeImageBytes
                        )
                    );

                page.Content()
                    .PaddingVertical(6)
                    .Column(column =>
                    {
                        column.Spacing(6);
                        column
                            .Item()
                            .Element(c => RetentionSubjectSection.Compose(c, retentionLayout));
                        column
                            .Item()
                            .Element(c =>
                                RetentionSourceDocumentSection.Compose(c, retentionLayout)
                            );
                        column
                            .Item()
                            .Element(c => RetentionTaxLinesSection.Compose(c, retentionLayout));
                        column
                            .Item()
                            .Row(row =>
                            {
                                row.RelativeItem(3)
                                    .Element(c =>
                                        AdditionalInfoSection.Compose(c, retentionLayout)
                                    );
                                row.ConstantItem(8);
                                row.RelativeItem(2)
                                    .Element(c =>
                                        RetentionTotalSection.Compose(c, retentionLayout)
                                    );
                            });
                    });

                page.Footer()
                    .Column(footer =>
                    {
                        footer
                            .Item()
                            .Element(c =>
                                QrFooterSection.Compose(c, retentionLayout, qrImageBytes)
                            );
                        footer
                            .Item()
                            .PaddingTop(4)
                            .AlignCenter()
                            .Text("Representación impresa del comprobante electrónico.")
                            .FontSize(7);
                        footer.Item().AlignCenter().Text("www.sri.gob.ec").FontSize(7);
                    });
            });
        });

        return document.GeneratePdf();
    }

    private async Task<byte[]?> ResolveLogoBytesAsync(
        ERP.Domain.Modules.Ride.ValueObjects.RideBranding branding,
        CancellationToken ct
    )
    {
        if (branding.LogoStoragePath is not { } path)
            return null;

        var stream = await _fileStorage.GetAsync(path, ct);
        if (stream is null)
            return null;

        await using (stream)
        {
            using var memoryStream = new MemoryStream();
            await stream.CopyToAsync(memoryStream, ct);
            return memoryStream.ToArray();
        }
    }
}
