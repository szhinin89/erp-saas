using ERP.Application.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Labels.ValueObjects;
using FluentValidation;
using MediatR;

namespace ERP.Application.Modules.Labels;

public sealed record LabelFontsQuery : IRequest<Result<IReadOnlyList<string>>>, ICompanyScopedRequest;
public sealed record LabelDesignerPreviewCommand(string DefinitionJson, int Dpi)
    : IRequest<Result<LabelDesignerPreview>>, ICompanyScopedRequest;
public sealed record LabelDesignerPreview(byte[] Content, IReadOnlyList<LabelNotice> Notices);

public sealed class LabelDesignerPreviewValidator : AbstractValidator<LabelDesignerPreviewCommand>
{
    public LabelDesignerPreviewValidator()
    {
        RuleFor(x => x.DefinitionJson).NotEmpty().MaximumLength(LabelTemplateDefinition.MaxJsonLength);
        RuleFor(x => x.Dpi).Must(dpi => dpi is 203 or 300);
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

public sealed class LabelDesignerPreviewHandler(IOperationalContext context, ILabelFontCatalog fonts,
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
        var data = new LabelProductData("Producto de muestra", "SKU-MUESTRA", "Marca de muestra", "Unidad", 1m,
            new LabelPrice(12.50m, "$"), new LabelBarcodeData("5901234123457", "EAN13"));
        var composition = composer.Compose(new LabelCompositionRequest(request.DefinitionJson, paper,
            new LabelPrintProfile("Preview ficticio", request.Dpi),
            [new LabelRow(Guid.Parse("11111111-1111-4111-8111-111111111111"), 1, data)]), ct);
        var bytes = renderer.Render(composition, ct);
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Result<LabelDesignerPreview>.Success(new(bytes, composition.Notices)));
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
