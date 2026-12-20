using FluentValidation;
using ERP.Domain.Modules.Labels.Entities;
using ERP.Domain.Modules.Labels.ValueObjects;
using ERP.Domain.Exceptions;
namespace ERP.Application.Modules.Labels;

public sealed class CreateLabelTemplateValidator : AbstractValidator<CreateLabelTemplateCommand>
{
    public CreateLabelTemplateValidator(ILabelFontCatalog fonts)
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x.DefinitionJson).NotEmpty().MaximumLength(LabelTemplateDefinition.MaxJsonLength).Must(x => LabelValidation.ValidDefinition(x, fonts));
    }
}
internal static class LabelValidation
{
    public static bool ValidDefinition(string? json, ILabelFontCatalog fonts)
    {
        if (string.IsNullOrWhiteSpace(json)) return false;
        try { LabelTemplateDefinition.Parse(json, fonts.Families); return true; }
        catch (DomainRuleViolationException) { return false; }
    }
}
public sealed class ChangeLabelTemplateValidator : AbstractValidator<ChangeLabelTemplateCommand>
{
    public ChangeLabelTemplateValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.RowVersion).GreaterThan(0u);
        RuleFor(x => x.Action).IsInEnum();
    }
}
public sealed class SaveLabelTemplateValidator : AbstractValidator<SaveLabelTemplateCommand>
{
    public SaveLabelTemplateValidator(ILabelFontCatalog fonts)
    {
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.RowVersion).GreaterThan(0u);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x.DefinitionJson).NotEmpty().MaximumLength(LabelTemplateDefinition.MaxJsonLength).Must(x => LabelValidation.ValidDefinition(x, fonts));
        When(x => x.DraftId is not null, () => {
            RuleFor(x => x.DraftId).NotEqual(Guid.Empty);
            RuleFor(x => x.DraftRowVersion).NotNull().GreaterThan(0u);
        });
    }
}
public sealed class PaperDefinitionValidator : AbstractValidator<PaperDefinition>
{
    public PaperDefinitionValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x).Must(d => {
            try { LabelGeometry.ValidatePaper(d.WidthMm, d.HeightMm, d.LeftMm, d.TopMm, d.RightMm, d.BottomMm, d.Columns, d.Rows, d.GapXMm, d.GapYMm, d.IsRoll); return true; }
            catch (DomainRuleViolationException) { return false; }
        }).WithMessage("Geometría de papel inválida.");
    }
}
public sealed class SaveLabelPaperValidator : AbstractValidator<SaveLabelPaperCommand>
{
    public SaveLabelPaperValidator()
    {
        RuleFor(x => x.Definition).NotNull().SetValidator(new PaperDefinitionValidator());
        When(x => x.Id.HasValue, () => {
            RuleFor(x => x.Id).NotEqual(Guid.Empty);
            RuleFor(x => x.RowVersion).NotNull().GreaterThan(0u);
        });
    }
}
public sealed class SetLabelPaperActiveValidator : AbstractValidator<SetLabelPaperActiveCommand>
{
    public SetLabelPaperActiveValidator() { RuleFor(x => x.Id).NotEmpty(); RuleFor(x => x.RowVersion).GreaterThan(0u); }
}
public sealed class SetLabelDefaultValidator : AbstractValidator<SetLabelDefaultCommand>
{
    public SetLabelDefaultValidator()
    {
        RuleFor(x => x.Context).IsInEnum();
        RuleFor(x => x.TemplateId).NotEmpty(); RuleFor(x => x.PaperFormatId).NotEmpty();
        RuleFor(x => x.ProfileName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Dpi).Must(x => x is 203 or 300);
        When(x => x.RowVersion.HasValue, () => RuleFor(x => x.RowVersion).GreaterThan(0u));
    }
}
public sealed class ListLabelTemplatesValidator : AbstractValidator<ListLabelTemplatesQuery>
{
    public ListLabelTemplatesValidator() { RuleFor(x => x.Skip).GreaterThanOrEqualTo(0); RuleFor(x => x.Take).InclusiveBetween(1, 200); }
}
public sealed class ListLabelPapersValidator : AbstractValidator<ListLabelPapersQuery>
{
    public ListLabelPapersValidator() { RuleFor(x => x.Skip).GreaterThanOrEqualTo(0); RuleFor(x => x.Take).InclusiveBetween(1, 200); }
}
public sealed class ListLabelVersionsValidator : AbstractValidator<ListLabelVersionsQuery>
{
    public ListLabelVersionsValidator() { RuleFor(x => x.TemplateId).NotEmpty(); }
}
public sealed class GetLabelDefaultValidator : AbstractValidator<GetLabelDefaultQuery>
{
    public GetLabelDefaultValidator() { RuleFor(x => x.Context).IsInEnum(); }
}
public sealed class ClearLabelDefaultValidator : AbstractValidator<ClearLabelDefaultCommand>
{
    public ClearLabelDefaultValidator() { RuleFor(x => x.Context).IsInEnum(); RuleFor(x => x.RowVersion).GreaterThan(0u); }
}
