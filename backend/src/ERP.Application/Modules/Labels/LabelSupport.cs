using ERP.Application.Audit;
using ERP.Application.Common;
using ERP.Application.Common.Persistence;
using ERP.Domain.Modules.Labels.Entities;
using ERP.Domain.Modules.Labels.Interfaces;
namespace ERP.Application.Modules.Labels;

public sealed class LabelSupport(ILabelRepository repository, IOperationalContext context,
    IAuditService audit, IAuditContext auditContext, IDatabaseExceptionTranslator translator, IUnitOfWork unitOfWork)
{
    private bool duplicate;
    public Result<T> SaveFailure<T>() => duplicate
        ? Result<T>.UniqueViolation("Ya existe un nombre o una asignacion equivalente en esta empresa.")
        : Conflict<T>();
    public ILabelRepository Repository => repository;
    public IOperationalContext Context => context;
    /// <summary>Plantillas con las dimensiones de su publicación vigente y de su borrador: una consulta por lote, nunca una por plantilla.</summary>
    public async Task<IReadOnlyList<LabelTemplateDto>> TemplateDtos(IReadOnlyList<LabelTemplate> templates, CancellationToken ct)
    {
        var sizes = (await repository.CurrentVersionSizes(context.TenantId, context.CompanyId, templates.Select(x => x.Id).ToArray(), ct))
            .ToLookup(x => (x.TemplateId, x.IsPublished), x => new LabelSizeDto(x.WidthMm, x.HeightMm));
        return templates.Select(x => new LabelTemplateDto(x.Id, x.Name, x.IsActive, x.CurrentPublishedVersionId, x.DraftVersionNumber,
            repository.RowVersion(x), sizes[(x.Id, true)].FirstOrDefault(), sizes[(x.Id, false)].FirstOrDefault())).ToArray();
    }
    public async Task<LabelTemplateDto> TemplateDto(LabelTemplate x, CancellationToken ct) => (await TemplateDtos([x], ct))[0];
    public LabelVersionDto VersionDto(LabelTemplateVersion x) => new(x.Id, x.VersionNumber, x.IsPublished, x.DefinitionJson, repository.RowVersion(x), x.WidthMm, x.HeightMm);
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
    /// <summary>
    /// Dos escrituras en una única transacción: los cambios pendientes, luego <paramref name="stage"/> con su auditoría.
    /// Cualquier fallo revierte ambas; nada queda persistido a medias.
    /// </summary>
    public async Task<bool> SaveStaged(Guid id, string resource, string action, Action stage, CancellationToken ct)
    {
        duplicate = false;
        try
        {
            await unitOfWork.ExecuteInTransactionAsync(async tx =>
            {
                if (!await repository.Save(tx)) throw new StageAborted();
                stage();
                await audit.RecordAsync(LabelConfigurationAudit.Create(auditContext.Actor, context.CompanyId, id, resource, action), tx);
                if (!await repository.Save(tx)) throw new StageAborted();
            }, ct);
            return true;
        }
        catch (StageAborted) { return false; }
        catch (Exception ex) when (translator.TryGetUniqueViolation(ex, out _)) { duplicate = true; return false; }
    }
    private sealed class StageAborted : Exception;
}
