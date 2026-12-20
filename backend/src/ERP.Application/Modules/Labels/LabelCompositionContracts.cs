using ERP.Application.Common;
using ERP.Domain.Modules.Labels.ValueObjects;
namespace ERP.Application.Modules.Labels;

/// <summary>Trabajo con datos ya resueltos y autorizados por el servidor; el motor no consulta otros dominios.</summary>
public sealed record LabelCompositionRequest(string DefinitionJson, PaperDefinition Paper, LabelPrintProfile Profile,
    IReadOnlyList<LabelRow> Rows, LabelLogo? Logo = null, LabelIssueScope IssueScope = LabelIssueScope.Row);

/// <summary>Fila solicitada. <paramref name="SelectionId"/> identifica la selección de origen en avisos y salida.</summary>
public sealed record LabelRow(Guid SelectionId, int Copies, LabelProductData Data);

/// <summary>Datos de la familia Product. Null significa dato ausente; nunca se sustituye ni se calcula aquí.</summary>
public sealed record LabelProductData(string? ProductName = null, string? Sku = null, string? Brand = null,
    string? PresentationName = null, ExactDecimal? BaseQuantity = null, LabelPrice? FinalPrice = null,
    LabelBarcodeData? Barcode = null);

/// <summary>Total final de la presentación, calculado por el dominio propietario del precio.</summary>
public sealed record LabelPrice(decimal Amount, string CurrencySymbol);

/// <summary>Valor registrado y código del catálogo <c>barcode_types</c>; el tipo nunca se infiere.</summary>
public sealed record LabelBarcodeData(string Value, string TypeCode);

/// <summary>Logotipo autorizado de la empresa con sus dimensiones reales en píxeles.</summary>
public sealed record LabelLogo(ReadOnlyMemory<byte> Content, int WidthPx, int HeightPx);

public enum LabelNoticeCode { EmptyField, TruncatedText, MissingLogo }

/// <summary><paramref name="SelectionId"/> es null cuando el aviso afecta a todo el trabajo.</summary>
public sealed record LabelNotice(LabelNoticeCode Code, Guid ElementId, Guid? SelectionId);

/// <summary>Modelo gráfico en milímetros, origen arriba izquierda, independiente del renderer.</summary>
public sealed record LabelComposition(decimal PageWidthMm, decimal PageHeightMm, int LabelCount,
    IReadOnlyList<LabelPage> Pages, IReadOnlyList<LabelNotice> Notices);
public sealed record LabelPage(IReadOnlyList<LabelPlacement> Labels);

/// <summary>Posición de una copia en la página. Las copias de una fila comparten el mismo dibujo.</summary>
public sealed record LabelPlacement(decimal XMm, decimal YMm, LabelDrawing Drawing);
public sealed record LabelDrawing(Guid SelectionId, decimal WidthMm, decimal HeightMm, IReadOnlyList<LabelGraphic> Graphics);

/// <summary>Primitiva relativa a la etiqueta; el orden de la lista es el orden de pintura.</summary>
public abstract record LabelGraphic(Guid ElementId, LabelBox Box);
public readonly record struct LabelBox(decimal XMm, decimal YMm, decimal WidthMm, decimal HeightMm);
public sealed record LabelTextGraphic(Guid ElementId, LabelBox Box, LabelTextStyle Style, IReadOnlyList<LabelTextLine> Lines)
    : LabelGraphic(ElementId, Box);
public sealed record LabelImageGraphic(Guid ElementId, LabelBox Box, LabelLogo Image) : LabelGraphic(ElementId, Box);

/// <summary>Línea: <c>Box</c> es exactamente el área pintada.</summary>
public sealed record LabelLineGraphic(Guid ElementId, LabelBox Box) : LabelGraphic(ElementId, Box);

/// <summary>Rectángulo con borde interior a <c>Box</c>, sin relleno.</summary>
public sealed record LabelRectangleGraphic(Guid ElementId, LabelBox Box, decimal StrokeMm) : LabelGraphic(ElementId, Box);

/// <summary><c>Box</c> es el símbolo con sus zonas de silencio; el texto legible va debajo.</summary>
public sealed record LabelBarcodeGraphic(Guid ElementId, LabelBox Box, LabelBarcodeSymbol Symbol, LabelTextGraphic? Text)
    : LabelGraphic(ElementId, Box);

public sealed record LabelTextStyle(string FontFamily, decimal SizePt, bool Bold);
public sealed record LabelTextLine(string Text, decimal XMm, decimal BaselineYMm);
public sealed record LabelFontMetrics(decimal AscentMm, decimal LineHeightMm);

/// <summary>Medición de texto con las fuentes instaladas, sin dependencia del renderer.</summary>
public interface ILabelTextMeasurer
{
    /// <summary>Familia del runtime para el texto legible del símbolo, que no declara tipografía.</summary>
    string DefaultFamily { get; }
    LabelFontMetrics Metrics(LabelTextStyle style);
    decimal WidthMm(string text, LabelTextStyle style);
}

/// <summary>Espacio disponible para barras y zonas de silencio, en la resolución del perfil.</summary>
public sealed record LabelBarcodeRequest(LabelBarcodeData Data, decimal WidthMm, decimal HeightMm, int Dpi);

/// <summary>
/// Símbolo expresado en módulos enteros; cada módulo mide <paramref name="ModuleDots"/> puntos de dispositivo.
/// Las barras se posicionan desde el inicio de la zona de silencio izquierda.
/// </summary>
public sealed record LabelBarcodeSymbol(string Value, int Dpi, int ModuleDots, int TotalModules,
    int LeftQuietModules, int RightQuietModules, IReadOnlyList<LabelBar> Bars)
{
    /// <summary>Multiplicar antes de dividir: evita acumular error por módulo.</summary>
    public decimal ToMm(int modules) => modules * ModuleDots * 25.4m / Dpi;
    public decimal WidthMm => ToMm(TotalModules);
}
public readonly record struct LabelBar(int StartModule, int WidthModules);

/// <summary>Símbolo mínimo exacto del codificador (mm), antes de añadir el texto legible.</summary>
public readonly record struct LabelBarcodeMinimum(decimal WidthMm, decimal BarHeightMm);

/// <summary>
/// Caja mínima de un elemento Barcode, redondeada hacia arriba a la precisión de la plantilla: símbolo con
/// zonas de silencio y, si se muestra, el texto legible. Una caja de la plantilla es compatible si y solo si
/// iguala o supera ambas medidas.
/// </summary>
public readonly record struct LabelBarcodeRequirement(decimal WidthMm, decimal HeightMm)
{
    public bool Admits(LabelBox box) => box.WidthMm >= WidthMm && box.HeightMm >= HeightMm;
}

/// <summary>
/// Cómo identifican los rechazos su origen: <c>Row</c> (generación operativa: fila y producto) o
/// <c>Element</c> (diseñador: nombre del elemento, con su posición en la lista).
/// </summary>
public enum LabelIssueScope { Row, Element }

/// <summary>
/// Resultado tipográfico de un elemento Text con el valor de muestra: <c>Fits</c> compone completo,
/// <c>Truncated</c> compone con «…» (solo con la política Truncate), <c>Overflow</c> se rechaza por espacio,
/// <c>Unsupported</c> contiene un carácter sin glifo y <c>Empty</c> no tiene valor (aviso EmptyField).
/// </summary>
public enum LabelTextFitStatus { Fits, Truncated, Overflow, Unsupported, Empty }

/// <param name="RequiredWidthMm">Ancho para el texto completo (en Wrap, el ancho actual).</param>
/// <param name="RequiredHeightMm">Alto de todas las líneas del texto completo.</param>
/// <param name="Lines">Líneas del texto completo con la política del elemento.</param>
public sealed record LabelTextFit(LabelTextFitStatus Status, decimal RequiredWidthMm, decimal RequiredHeightMm,
    int Lines, decimal LineHeightMm);

public interface ILabelBarcodeEncoder
{
    LabelBarcodeSymbol Encode(LabelBarcodeRequest request);

    /// <summary>
    /// Símbolo más pequeño que <see cref="Encode"/> admite para el dato y la resolución, sin redondear:
    /// ancho con zonas de silencio y alto de barras sin texto legible. Mismas reglas y mismo módulo entero.
    /// </summary>
    LabelBarcodeMinimum Minimum(LabelBarcodeData data, int dpi);

    /// <summary>
    /// Simbología y contenido admitidos por Labels V1, con la misma regla que <see cref="Encode"/> y sin
    /// geometría: rechaza con <c>DomainRuleViolationException</c> lo que nunca podría codificarse.
    /// </summary>
    void Validate(LabelBarcodeData data);
}
