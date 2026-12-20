using System.Text.Json.Nodes;
using ERP.Application.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Labels.ValueObjects;
using FluentValidation;
using MediatR;

namespace ERP.Application.Modules.Labels;

public sealed record LabelFontsQuery : IRequest<Result<IReadOnlyList<string>>>, ICompanyScopedRequest;
/// <param name="SampleBarcodeType">Tipo del código ficticio: EAN13 (predeterminado), EAN8 o Code128. Solo diseño:
/// no se guarda en la plantilla ni cambia el tipo registrado en Ítems.</param>
/// <param name="SampleBarcodeValue">Código de ejemplo propio, solo para Code128; null usa el ejemplo del tipo.</param>
public sealed record LabelDesignerPreviewCommand(string DefinitionJson, int Dpi,
    string SampleBarcodeType = LabelDesignerSamples.DefaultType, string? SampleBarcodeValue = null)
    : IRequest<Result<LabelDesignerPreview>>, ICompanyScopedRequest;
public sealed record LabelDesignerPreview(byte[] Content, IReadOnlyList<LabelNotice> Notices);

/// <summary>Verificación de códigos de barras y textos del borrador con las reglas del motor; no genera PDF.</summary>
public sealed record LabelDesignerBarcodeCheckCommand(string DefinitionJson, int Dpi,
    string SampleBarcodeType = LabelDesignerSamples.DefaultType, string? SampleBarcodeValue = null)
    : IRequest<Result<LabelDesignerBarcodeCheckDto>>, ICompanyScopedRequest;

/// <param name="MinimumWithText">Caja mínima de un elemento con texto legible.</param>
/// <param name="MinimumWithoutText">Caja mínima de un elemento sin texto legible.</param>
/// <param name="Elements">Un resultado por elemento Barcode, en el orden de la definición.</param>
/// <param name="Texts">Un resultado por elemento Text con los datos de muestra, en el orden de la definición.</param>
public sealed record LabelDesignerBarcodeCheckDto(string SampleBarcodeType, string SampleValue, int Dpi,
    LabelSizeDto MinimumWithText, LabelSizeDto MinimumWithoutText, IReadOnlyList<LabelDesignerBarcodeDto> Elements,
    IReadOnlyList<LabelDesignerTextDto> Texts);

/// <param name="Status">Fits, Truncated (permitido: política Truncate), Overflow (no cabe), Unsupported (carácter
/// sin glifo) o Empty.</param>
/// <param name="Available">Caja actual del texto.</param>
/// <param name="Required">Ancho y alto del texto completo (en Wrap, ancho actual y alto de todas sus líneas).</param>
public sealed record LabelDesignerTextDto(Guid ElementId, string Status, string Overflow, LabelSizeDto Available,
    LabelSizeDto Required, int Lines, decimal LineHeightMm);

/// <param name="Available">Caja actual del elemento en la plantilla.</param>
/// <param name="Required">Caja mínima del motor para la muestra, la resolución y el texto legible del elemento.</param>
/// <param name="Compatible">El motor compone el elemento: <c>Available</c> iguala o supera <c>Required</c>.</param>
/// <param name="Adjustment">Caja con el tamaño mínimo, desde la posición actual y dentro de la etiqueta, que la
/// plantilla admite sin mover otros elementos; null si no existe.</param>
/// <param name="AdjustmentBlocker">Motivo sin ajuste: <c>LabelTooSmall</c> (la etiqueta es menor que el mínimo) u
/// <c>Overlap</c> (el tamaño mínimo invadiría otros elementos).</param>
public sealed record LabelDesignerBarcodeDto(Guid ElementId, LabelSizeDto Available, LabelSizeDto Required,
    bool Compatible, LabelBoxDto? Adjustment, string? AdjustmentBlocker);
public sealed record LabelSizeDto(decimal WidthMm, decimal HeightMm);
public sealed record LabelBoxDto(decimal XMm, decimal YMm, decimal WidthMm, decimal HeightMm);

/// <summary>
/// Datos ficticios del diseñador; nunca se consultan productos reales. EAN13/EAN8 usan siempre su ejemplo válido;
/// Code128 admite un código de ejemplo propio (estado transitorio del diseñador, nunca persistido), aceptado solo si
/// el codificador oficial lo admite (<see cref="ILabelBarcodeEncoder.Validate"/>).
/// </summary>
public static class LabelDesignerSamples
{
    public const string DefaultType = "EAN13";
    public const string EditableType = "Code128";
    /// <summary>Límite defensivo de la solicitud, no una regla de la simbología.</summary>
    public const int MaxValueLength = 100;
    private static readonly Dictionary<string, string> Barcodes = new(StringComparer.Ordinal)
    {
        ["EAN13"] = "5901234123457",
        ["EAN8"] = "96385074",
        ["Code128"] = "SKU-MUESTRA",
    };
    public static bool IsType(string? type) => type is not null && Barcodes.ContainsKey(type);

    /// <summary>Ejemplo del tipo, o el valor propio de Code128 validado por el codificador oficial.</summary>
    public static LabelBarcodeData Barcode(string type, string? value, ILabelBarcodeEncoder encoder)
    {
        ArgumentNullException.ThrowIfNull(encoder);
        if (!Barcodes.TryGetValue(type, out var sample))
            throw new DomainRuleViolationException("Tipo de código de ejemplo no admitido: use EAN13, EAN8 o Code128.");
        if (value is not null && type != EditableType)
            throw new DomainRuleViolationException("El código de ejemplo solo puede editarse para Code 128.");
        var data = new LabelBarcodeData(value ?? sample, type);
        try
        {
            encoder.Validate(data);
        }
        catch (DomainRuleViolationException ex)
        {
            throw new DomainRuleViolationException($"Código de ejemplo no válido: {ex.Message}", ex);
        }
        return data;
    }

    public static LabelProductData Product(LabelBarcodeData barcode) => new("Producto de muestra", "SKU-MUESTRA",
        "Marca de muestra", "Unidad", 1m, new LabelPrice(12.50m, "$"), barcode);
}

public sealed class LabelDesignerPreviewValidator : AbstractValidator<LabelDesignerPreviewCommand>
{
    public LabelDesignerPreviewValidator()
    {
        RuleFor(x => x.DefinitionJson).NotEmpty().MaximumLength(LabelTemplateDefinition.MaxJsonLength);
        RuleFor(x => x.Dpi).Must(dpi => dpi is 203 or 300);
        RuleFor(x => x.SampleBarcodeType).Must(LabelDesignerSamples.IsType)
            .WithMessage("Tipo de código de ejemplo no admitido: use EAN13, EAN8 o Code128.");
        RuleFor(x => x.SampleBarcodeValue).NotEmpty().MaximumLength(LabelDesignerSamples.MaxValueLength)
            .When(x => x.SampleBarcodeValue is not null)
            .WithMessage($"Ingrese un código de ejemplo de 1 a {LabelDesignerSamples.MaxValueLength} caracteres.");
    }
}

public sealed class LabelDesignerBarcodeCheckValidator : AbstractValidator<LabelDesignerBarcodeCheckCommand>
{
    public LabelDesignerBarcodeCheckValidator()
    {
        RuleFor(x => x.DefinitionJson).NotEmpty().MaximumLength(LabelTemplateDefinition.MaxJsonLength);
        RuleFor(x => x.Dpi).Must(dpi => dpi is 203 or 300);
        RuleFor(x => x.SampleBarcodeType).Must(LabelDesignerSamples.IsType)
            .WithMessage("Tipo de código de ejemplo no admitido: use EAN13, EAN8 o Code128.");
        RuleFor(x => x.SampleBarcodeValue).NotEmpty().MaximumLength(LabelDesignerSamples.MaxValueLength)
            .When(x => x.SampleBarcodeValue is not null)
            .WithMessage($"Ingrese un código de ejemplo de 1 a {LabelDesignerSamples.MaxValueLength} caracteres.");
    }
}

public sealed class LabelFontsHandler(ILabelFontCatalog fonts)
    : IRequestHandler<LabelFontsQuery, Result<IReadOnlyList<string>>>
{
    public Task<Result<IReadOnlyList<string>>> Handle(LabelFontsQuery request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Result<IReadOnlyList<string>>.Success(fonts.Families.Order(StringComparer.Ordinal).ToArray()));
    }
}

public sealed class LabelDesignerPreviewHandler(IOperationalContext context, ILabelFontCatalog fonts, ILabelBarcodeEncoder barcodes,
    LabelComposer composer, ILabelPdfRenderer renderer, LabelJobSlots slots)
    : IRequestHandler<LabelDesignerPreviewCommand, Result<LabelDesignerPreview>>
{
    public Task<Result<LabelDesignerPreview>> Handle(LabelDesignerPreviewCommand request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!context.IsAuthenticated || !context.HasCompany || !context.HasTenant || context.UserId == Guid.Empty)
            throw new DomainRuleViolationException("Seleccione una empresa operativa autorizada.");
        using var lease = slots.Acquire(context.TenantId, context.CompanyId, context.UserId);
        var definition = LabelTemplateDefinition.Parse(request.DefinitionJson, fonts.Families);
        var paper = new PaperDefinition("Muestra", false, definition.WidthMm, definition.HeightMm, 0, 0, 0, 0, 1, 1, 0, 0);
        var data = LabelDesignerSamples.Product(LabelDesignerSamples.Barcode(request.SampleBarcodeType, request.SampleBarcodeValue, barcodes));
        // Mismo compositor que la generación operativa; los rechazos nombran el elemento, no una fila.
        var composition = composer.Compose(new LabelCompositionRequest(request.DefinitionJson, paper,
            new LabelPrintProfile("Preview ficticio", request.Dpi),
            [new LabelRow(Guid.Parse("11111111-1111-4111-8111-111111111111"), 1, data)],
            IssueScope: LabelIssueScope.Element), ct);
        var bytes = renderer.Render(composition, ct);
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Result<LabelDesignerPreview>.Success(new(bytes, composition.Notices)));
    }
}

/// <summary>
/// Compatibilidad de cada código de barras del borrador con la regla de <see cref="LabelComposer.BarcodeRequirement"/>
/// y de cada texto con <see cref="LabelTextLayout"/> (datos de muestra),
/// la misma con la que el preview y la generación aceptan o rechazan el elemento. El ajuste propuesto se valida con
/// <see cref="LabelTemplateDefinition.Parse"/> (límites y superposición); no mueve otros elementos. Sin PDF ni
/// escrituras: no ocupa los cupos de <see cref="LabelJobSlots"/>.
/// </summary>
public sealed class LabelDesignerBarcodeCheckHandler(IOperationalContext context, ILabelFontCatalog fonts, LabelComposer composer,
    ILabelBarcodeEncoder barcodes)
    : IRequestHandler<LabelDesignerBarcodeCheckCommand, Result<LabelDesignerBarcodeCheckDto>>
{
    public Task<Result<LabelDesignerBarcodeCheckDto>> Handle(LabelDesignerBarcodeCheckCommand request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!context.IsAuthenticated || !context.HasCompany || !context.HasTenant || context.UserId == Guid.Empty)
            throw new DomainRuleViolationException("Seleccione una empresa operativa autorizada.");
        _ = new LabelPrintProfile("Verificación ficticia", request.Dpi);
        var definition = LabelTemplateDefinition.Parse(request.DefinitionJson, fonts.Families);
        var sample = LabelDesignerSamples.Barcode(request.SampleBarcodeType, request.SampleBarcodeValue, barcodes);
        var withText = composer.BarcodeRequirement(sample, true, request.Dpi);
        var withoutText = composer.BarcodeRequirement(sample, false, request.Dpi);
        var elements = LabelElement.Read(definition);
        var results = new List<LabelDesignerBarcodeDto>();
        var texts = new List<LabelDesignerTextDto>();
        var product = LabelDesignerSamples.Product(sample);
        for (var i = 0; i < elements.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            if (elements[i] is LabelTextElement text)
            {
                // Misma maquetación que el preview y la generación (LabelTextLayout), con los datos de muestra.
                var fit = composer.FitText(text, product, LabelComposer.ElementName(text, i));
                texts.Add(new(text.Id, fit.Status.ToString(), text.Overflow, new(text.Box.WidthMm, text.Box.HeightMm),
                    new(fit.RequiredWidthMm, fit.RequiredHeightMm), fit.Lines, fit.LineHeightMm));
                continue;
            }
            if (elements[i] is not LabelBarcodeElement barcode)
                continue;
            var required = barcode.ShowText ? withText : withoutText;
            var (adjustment, blocker) = Adjust(definition, i, barcode.Box, required);
            results.Add(new(barcode.Id, new(barcode.Box.WidthMm, barcode.Box.HeightMm),
                new(required.WidthMm, required.HeightMm), required.Admits(barcode.Box), adjustment, blocker));
        }
        return Task.FromResult(Result<LabelDesignerBarcodeCheckDto>.Success(new(request.SampleBarcodeType, sample.Value,
            request.Dpi, new(withText.WidthMm, withText.HeightMm), new(withoutText.WidthMm, withoutText.HeightMm), results, texts)));
    }

    /// <summary>Tamaño mínimo exacto desde la posición actual, desplazado solo lo necesario para quedar dentro.</summary>
    private (LabelBoxDto?, string?) Adjust(LabelTemplateDefinition definition, int index, LabelBox box,
        LabelBarcodeRequirement required)
    {
        if (required.WidthMm > definition.WidthMm || required.HeightMm > definition.HeightMm)
            return (null, "LabelTooSmall");
        var candidate = new LabelBoxDto(Math.Min(box.XMm, definition.WidthMm - required.WidthMm),
            Math.Min(box.YMm, definition.HeightMm - required.HeightMm), required.WidthMm, required.HeightMm);
        var root = JsonNode.Parse(definition.Json)!;
        var element = root["elements"]![index]!;
        element["xMm"] = candidate.XMm;
        element["yMm"] = candidate.YMm;
        element["widthMm"] = candidate.WidthMm;
        element["heightMm"] = candidate.HeightMm;
        try
        {
            LabelTemplateDefinition.Parse(root.ToJsonString(), fonts.Families);
            return (candidate, null);
        }
        catch (DomainRuleViolationException)
        {
            return (null, "Overlap");
        }
    }
}

/// <summary>
/// Límite único de trabajos activos de Labels (preview del diseñador, preparación y generación operativa):
/// dos por tenant/empresa/usuario, local al proceso; sin cola, claves retenidas ni estado comercial.
/// </summary>
public sealed class LabelJobSlots
{
    private readonly object gate = new();
    private readonly Dictionary<(Guid Tenant, Guid Company, Guid User), int> active = [];
    public IDisposable Acquire(Guid tenant, Guid company, Guid user)
    {
        var key = (tenant, company, user);
        lock (gate)
        {
            var count = active.GetValueOrDefault(key);
            if (count >= 2) throw new DomainRuleViolationException("Ya hay dos trabajos de etiquetas en curso para este usuario y empresa.");
            active[key] = count + 1;
        }
        return new Lease(() => { lock (gate) { if (--active[key] == 0) active.Remove(key); } });
    }
    private sealed class Lease(Action release) : IDisposable
    {
        private Action? callback = release;
        public void Dispose() => Interlocked.Exchange(ref callback, null)?.Invoke();
    }
}
