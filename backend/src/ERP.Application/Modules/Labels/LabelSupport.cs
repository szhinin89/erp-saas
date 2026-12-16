using ERP.Application.Audit;
using ERP.Application.Common;
using ERP.Application.Common.Persistence;
using ERP.Domain.Modules.Labels.Entities;
using ERP.Domain.Modules.Labels.Interfaces;
namespace ERP.Application.Modules.Labels;

public sealed class LabelSupport(ILabelRepository repository, IOperationalContext context,
    IAuditService audit, IAuditContext auditContext, IDatabaseExceptionTranslator translator)
{
    private bool duplicate;
    public Result<T> SaveFailure<T>() => duplicate
        ? Result<T>.UniqueViolation("Ya existe un nombre o una asignacion equivalente en esta empresa.")
        : Conflict<T>();
    public ILabelRepository Repository => repository;
    public IOperationalContext Context => context;
    public LabelTemplateDto TemplateDto(LabelTemplate x) => new(x.Id, x.Name, x.IsActive, x.CurrentPublishedVersionId, x.DraftVersionNumber, repository.RowVersion(x));
    public LabelVersionDto VersionDto(LabelTemplateVersion x) => new(x.Id, x.VersionNumber, x.IsPublished, x.DefinitionJson, repository.RowVersion(x));
    public LabelPaperDto PaperDto(LabelPaperFormat x) => new(x.Id, x.Name, x.IsActive,
        new(x.Name, x.IsRoll, x.WidthMm, x.HeightMm, x.LeftMm, x.TopMm, x.RightMm, x.BottomMm, x.Columns, x.Rows, x.GapXMm, x.GapYMm), repository.RowVersion(x));
    public LabelDefaultDto DefaultDto(LabelContextDefault x, bool valid = true) => new(x.Context, x.TemplateId, x.PaperFormatId, x.ProfileName, x.Dpi, repository.RowVersion(x), valid);
    public static Result<T> Missing<T>() => Result<T>.NotFound("Configuración de etiquetas no disponible.");
    public static Result<T> Conflict<T>() => Result<T>.Conflict("La configuración cambió; recargue e intente nuevamente.", ApiResponseCodes.Common.ConcurrencyConflict);
    public async Task<bool> Save(Guid id, string resource, string action, CancellationToken ct)
    {
        duplicate = false;
        await audit.RecordAsync(LabelConfigurationAudit.Create(auditContext.Actor, context.CompanyId, id, resource, action), ct);
        try { return await repository.Save(ct); }
        catch (Exception ex) when (translator.TryGetUniqueViolation(ex, out _)) { duplicate = true; return false; }
    }
}
