using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ERP.Infrastructure.Ride.Rendering.Sections;

/// <summary>
/// Único punto donde vive el estilo de borde de caja del RIDE (1pt, negro) — antes repetido
/// como <c>.Border(1).BorderColor(Colors.Black)</c> literal en 13 sitios distintos entre las 7
/// Sections (auditoría de cierre). Cambiar el estilo de borde del formato oficial requiere editar
/// un único lugar en vez de 13.
/// </summary>
internal static class RideBoxBorderExtensions
{
    public static IContainer RideBox(this IContainer container) =>
        container.Border(1).BorderColor(Colors.Black);

    // Factura/NC: borde fino de la referencia COR-03; retenciones conserva RideBox.
    public static IContainer CommercialBox(this IContainer container, string fill = "#FFFFFF")
    {
        IContainer? content = null;
        container.Layers(layers =>
        {
            // SVG nativo de QuestPDF: el runtime aprobado no dispone de CornerRadius.
            layers.Layer().Svg(size => FormattableString.Invariant(
                $"<svg xmlns='http://www.w3.org/2000/svg' width='{size.Width}' height='{size.Height}' viewBox='0 0 {size.Width} {size.Height}'><rect x='0.3' y='0.3' width='{Math.Max(0, size.Width - 0.6f)}' height='{Math.Max(0, size.Height - 0.6f)}' rx='5' fill='{fill}' stroke='#CBD3DA' stroke-width='0.6'/></svg>"));
            content = layers.PrimaryLayer().Padding(0.6f);
        });
        return content!;
    }
}
