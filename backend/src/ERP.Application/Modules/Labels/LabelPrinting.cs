using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ERP.Application.Access.Authorization;
using ERP.Application.Common;
using ERP.Domain.Exceptions;
using ERP.Domain.Kernel.Permissions;
using ERP.Domain.Modules.Labels.Entities;
using ERP.Domain.Modules.Labels.Interfaces;
using ERP.Domain.Modules.Labels.ValueObjects;
using FluentValidation;
using MediatR;
namespace ERP.Application.Modules.Labels;

// ── Contratos operativos (labels.generate) ─────────────────────────────────────────────────────

/// <summary>Plantilla activa con su versión publicada vigente; nunca borradores ni versiones históricas.</summary>
public sealed record LabelPrintTemplateDto(Guid Id, string Name, Guid VersionId, int VersionNumber, decimal WidthMm, decimal HeightMm);
public sealed record LabelPrintPaperDto(Guid Id, string Name, PaperDefinition Definition);
/// <summary>Default operativo: referencias, perfil y validez actual; sin tokens administrativos.</summary>
public sealed record LabelPrintDefaultDto(LabelContext Context, Guid TemplateId, Guid? TemplateVersionId, Guid PaperFormatId,
    string ProfileName, int Dpi, bool IsValid);

/// <summary>
/// Solicitud operativa por referencias. Cada componente nulo se toma del default válido del contexto;
/// uno explícito inválido es un error. El perfil explícito exige nombre y DPI.
/// </summary>
public sealed record LabelPrintRequest(LabelContext Context, IReadOnlyList<LabelCommercialSelection> Rows,
    Guid? TemplateId = null, Guid? TemplateVersionId = null, Guid? PaperFormatId = null,
    string? ProfileName = null, int? Dpi = null, Guid? PriceListId = null);

public enum LabelConfigurationSource { Explicit, Default }

public sealed record LabelEffectiveConfigurationDto(LabelContext Context, Guid TemplateId, string TemplateName,
    Guid TemplateVersionId, int VersionNumber, LabelConfigurationSource TemplateSource, Guid PaperFormatId, string PaperName,
    LabelConfigurationSource PaperSource, string ProfileName, int Dpi, LabelConfigurationSource ProfileSource, Guid? PriceListId);

/// <summary>Datos comerciales autorizados usados por la plantilla; null = no usado o ausente.</summary>
public sealed record LabelPreparedDataDto(string? ProductName, string? Sku, string? Brand, string? PresentationName,
    ExactDecimal? BaseQuantity, decimal? FinalPrice, string? CurrencyCode, string? BarcodeValue, string? BarcodeType);
public sealed record LabelPreparedRowDto(Guid SelectionId, Guid ItemId, Guid? VariantId, Guid? PackagingLevelId, int Copies,
    LabelPreparedDataDto Data);

/// <summary>Resultado informativo de prepare: no contiene PDF ni se persiste.</summary>
public sealed record LabelPreparationDto(LabelEffectiveConfigurationDto Configuration, IReadOnlyList<LabelPreparedRowDto> Rows,
    int LabelCount, int PageCount, IReadOnlyList<LabelNotice> Notices, DateTime ResolvedAtUtc, string Fingerprint);

/// <summary>PDF efímero y metadatos mínimos; los avisos detallados pertenecen a prepare.</summary>
public sealed record LabelPrintDocument(byte[] Content, int LabelCount, int PageCount, DateTime ResolvedAtUtc, int NoticeCount);

public sealed record ListLabelPrintTemplatesQuery(int Skip = 0, int Take = 50)
    : IRequest<Result<IReadOnlyList<LabelPrintTemplateDto>>>, ICompanyScopedRequest;
public sealed record ListLabelPrintPapersQuery(int Skip = 0, int Take = 50)
    : IRequest<Result<IReadOnlyList<LabelPrintPaperDto>>>, ICompanyScopedRequest;
public sealed record GetLabelPrintDefaultQuery(LabelContext Context) : IRequest<Result<LabelPrintDefaultDto>>, ICompanyScopedRequest;
public sealed record PrepareLabelPrintCommand(LabelPrintRequest Request) : IRequest<Result<LabelPreparationDto>>, ICompanyScopedRequest;
public sealed record GenerateLabelPrintCommand(LabelPrintRequest Request, string Fingerprint)
    : IRequest<Result<LabelPrintDocument>>, ICompanyScopedRequest;

// ── Validación de forma (antes de cualquier lectura) ───────────────────────────────────────────

public sealed class ListLabelPrintTemplatesValidator : AbstractValidator<ListLabelPrintTemplatesQuery>
{
    public ListLabelPrintTemplatesValidator() { RuleFor(x => x.Skip).GreaterThanOrEqualTo(0); RuleFor(x => x.Take).InclusiveBetween(1, 200); }
}
public sealed class ListLabelPrintPapersValidator : AbstractValidator<ListLabelPrintPapersQuery>
{
    public ListLabelPrintPapersValidator() { RuleFor(x => x.Skip).GreaterThanOrEqualTo(0); RuleFor(x => x.Take).InclusiveBetween(1, 200); }
}
public sealed class GetLabelPrintDefaultValidator : AbstractValidator<GetLabelPrintDefaultQuery>
{
    public GetLabelPrintDefaultValidator() =>
        RuleFor(x => x.Context).Must(LabelPrintConfiguration.IsOperational).WithMessage(LabelPrintConfiguration.ContextMessage);
}
public sealed class LabelPrintRequestValidator : AbstractValidator<LabelPrintRequest>
{
    public LabelPrintRequestValidator()
    {
        RuleFor(x => x.Context).Must(LabelPrintConfiguration.IsOperational).WithMessage(LabelPrintConfiguration.ContextMessage);
        RuleFor(x => x.Rows).NotNull();
        RuleFor(x => x.TemplateId).NotEqual(Guid.Empty);
        RuleFor(x => x.TemplateVersionId).NotEqual(Guid.Empty);
        RuleFor(x => x.TemplateVersionId).Null().When(x => x.TemplateId is null)
            .WithMessage("La versión requiere indicar su plantilla.");
        RuleFor(x => x.PaperFormatId).NotEqual(Guid.Empty);
        RuleFor(x => x.PriceListId).NotEqual(Guid.Empty);
        RuleFor(x => x.Dpi).Must(dpi => dpi is null or 203 or 300);
        RuleFor(x => x.ProfileName).MaximumLength(100);
        RuleFor(x => x).Must(x => (x.Dpi is null) == string.IsNullOrWhiteSpace(x.ProfileName))
            .WithName("profile").WithMessage("El perfil explícito requiere nombre y DPI.");
    }
}
public sealed class PrepareLabelPrintValidator : AbstractValidator<PrepareLabelPrintCommand>
{
    public PrepareLabelPrintValidator() => RuleFor(x => x.Request).NotNull().SetValidator(new LabelPrintRequestValidator());
}
public sealed class GenerateLabelPrintValidator : AbstractValidator<GenerateLabelPrintCommand>
{
    public GenerateLabelPrintValidator()
    {
        RuleFor(x => x.Request).NotNull().SetValidator(new LabelPrintRequestValidator());
        RuleFor(x => x.Fingerprint).NotEmpty().Matches("^[0-9a-f]{64}$").WithMessage("Huella de preparación inválida.");
    }
}

// ── Consultas operativas ───────────────────────────────────────────────────────────────────────

public sealed class LabelPrintQueries(ILabelRepository repository, IOperationalContext context, LabelPrintConfiguration configuration) :
    IRequestHandler<ListLabelPrintTemplatesQuery, Result<IReadOnlyList<LabelPrintTemplateDto>>>,
    IRequestHandler<ListLabelPrintPapersQuery, Result<IReadOnlyList<LabelPrintPaperDto>>>,
    IRequestHandler<GetLabelPrintDefaultQuery, Result<LabelPrintDefaultDto>>
{
    public async Task<Result<IReadOnlyList<LabelPrintTemplateDto>>> Handle(ListLabelPrintTemplatesQuery q, CancellationToken ct) =>
        Result<IReadOnlyList<LabelPrintTemplateDto>>.Success((await repository.PublishedTemplates(context.TenantId, context.CompanyId, q.Skip, q.Take, ct))
            .Select(x => new LabelPrintTemplateDto(x.Template.Id, x.Template.Name, x.Version.Id, x.Version.VersionNumber, x.Version.WidthMm, x.Version.HeightMm))
            .ToArray());

    public async Task<Result<IReadOnlyList<LabelPrintPaperDto>>> Handle(ListLabelPrintPapersQuery q, CancellationToken ct) =>
        Result<IReadOnlyList<LabelPrintPaperDto>>.Success((await repository.ActivePapers(context.TenantId, context.CompanyId, q.Skip, q.Take, ct))
            .Select(x => new LabelPrintPaperDto(x.Id, x.Name, LabelPrintConfiguration.Paper(x))).ToArray());

    public async Task<Result<LabelPrintDefaultDto>> Handle(GetLabelPrintDefaultQuery q, CancellationToken ct)
    {
        var entry = await configuration.DefaultAsync(q.Context, ct);
        if (entry is null) return LabelSupport.Missing<LabelPrintDefaultDto>();
        var d = entry.Default;
        return Result<LabelPrintDefaultDto>.Success(new(d.Context, d.TemplateId, entry.Valid ? entry.Version!.Id : null,
            d.PaperFormatId, d.ProfileName, d.Dpi, entry.Valid));
    }
}

// ── Resolución de configuración ────────────────────────────────────────────────────────────────

/// <summary>Configuración efectiva validada: entidades de la empresa operativa y perfil compatible.</summary>
public sealed record LabelEffectiveConfiguration(LabelContext Context, LabelTemplate Template, LabelTemplateVersion Version,
    LabelConfigurationSource TemplateSource, LabelPaperFormat Paper, LabelConfigurationSource PaperSource,
    LabelPrintProfile Profile, LabelConfigurationSource ProfileSource, Guid? PriceListId);

/// <summary>
/// Precedencia V1: selección explícita válida → default válido del contexto → selección requerida.
/// Nunca sustituye una selección explícita inválida ni elige registros arbitrarios.
/// </summary>
public sealed class LabelPrintConfiguration(ILabelRepository repository, IOperationalContext context)
{
    public const string ContextMessage = "La generación operativa admite solo los contextos Central e Items.";
    public static bool IsOperational(LabelContext value) => value is LabelContext.Central or LabelContext.Items;

    public sealed record DefaultEntry(LabelContextDefault Default, LabelTemplate? Template, LabelTemplateVersion? Version,
        LabelPaperFormat? Paper, bool Valid);

    public static PaperDefinition Paper(LabelPaperFormat x) => new(x.Name, x.IsRoll, x.WidthMm, x.HeightMm, x.LeftMm, x.TopMm,
        x.RightMm, x.BottomMm, x.Columns, x.Rows, x.GapXMm, x.GapYMm);

    public async Task<DefaultEntry?> DefaultAsync(LabelContext labelContext, CancellationToken ct)
    {
        var (tenant, company) = (context.TenantId, context.CompanyId);
        var d = await repository.Default(tenant, company, labelContext, ct);
        // Un default retirado equivale a ausencia: selección explícita requerida.
        if (d is null || !d.IsActive) return null;
        var t = await repository.Template(tenant, company, d.TemplateId, ct);
        var p = await repository.Paper(tenant, company, d.PaperFormatId, ct);
        var v = t?.CurrentPublishedVersionId is { } id ? await repository.Version(tenant, company, t.Id, id, ct) : null;
        var valid = t is not null && p is not null && v is not null;
        if (valid)
        {
            try { d.ValidateReferences(t!, v!, p!); }
            catch (DomainRuleViolationException) { valid = false; }
        }
        return new(d, t, v, p, valid);
    }

    public async Task<Result<LabelEffectiveConfiguration>> ResolveAsync(LabelPrintRequest request, CancellationToken ct)
    {
        var (tenant, company) = (context.TenantId, context.CompanyId);
        var fallback = request.TemplateId is null || request.PaperFormatId is null || request.Dpi is null
            ? await DefaultAsync(request.Context, ct) : null;
        var usable = fallback is { Valid: true } ? fallback : null;
        static string Required(string what) => $"Seleccione {what}: el contexto no tiene un default válido.";

        LabelTemplate? template; LabelTemplateVersion? version; LabelConfigurationSource templateSource;
        if (request.TemplateId is { } templateId)
        {
            template = await repository.Template(tenant, company, templateId, ct);
            var versionId = request.TemplateVersionId ?? template?.CurrentPublishedVersionId;
            version = template is not null && versionId is { } vid ? await repository.Version(tenant, company, template.Id, vid, ct) : null;
            if (template is null || version is null || !template.CanGenerateWith(version))
                return Invalid("La plantilla seleccionada no está activa o no corresponde a su versión publicada vigente.");
            templateSource = LabelConfigurationSource.Explicit;
        }
        else if (usable is not null)
            (template, version, templateSource) = (usable.Template!, usable.Version!, LabelConfigurationSource.Default);
        else
            return Invalid(Required("una plantilla"));

        LabelPaperFormat? paper; LabelConfigurationSource paperSource;
        if (request.PaperFormatId is { } paperId)
        {
            paper = await repository.Paper(tenant, company, paperId, ct);
            if (paper is null || !paper.IsActive)
                return Invalid("El formato de papel seleccionado no está disponible.");
            paperSource = LabelConfigurationSource.Explicit;
        }
        else if (usable is not null)
            (paper, paperSource) = (usable.Paper!, LabelConfigurationSource.Default);
        else
            return Invalid(Required("un formato de papel"));

        LabelPrintProfile profile; LabelConfigurationSource profileSource;
        if (request.Dpi is { } dpi)
            (profile, profileSource) = (new LabelPrintProfile(request.ProfileName!, dpi), LabelConfigurationSource.Explicit);
        else if (usable is not null)
            (profile, profileSource) = (new LabelPrintProfile(usable.Default.ProfileName, usable.Default.Dpi), LabelConfigurationSource.Default);
        else
            return Invalid(Required("un perfil PDF"));

        // Compatibilidad física entre plantilla y papel efectivos (también si uno viene del default).
        paper.EnsureCompatible(version);
        return Result<LabelEffectiveConfiguration>.Success(new(request.Context, template, version, templateSource,
            paper, paperSource, profile, profileSource, request.PriceListId));
    }

    private static Result<LabelEffectiveConfiguration> Invalid(string message) =>
        Result<LabelEffectiveConfiguration>.ValidationFailure(message);
}

// ── Preparación compartida ─────────────────────────────────────────────────────────────────────

/// <summary>Trabajo resuelto y compuesto en memoria; nunca se persiste.</summary>
public sealed record LabelPreparedJob(LabelEffectiveConfiguration Configuration, LabelPrintRequest Request,
    LabelCommercialData Data, LabelComposition Composition, DateTime ResolvedAtUtc, string Fingerprint);

/// <summary>
/// Caso de uso compartido por prepare y generate: autoriza, resuelve configuración y datos comerciales
/// (<see cref="ILabelCommercialDataProvider"/>) y compone (<see cref="LabelComposer"/>). Sin escrituras.
/// </summary>
public sealed class LabelPrintPreparer(IOperationalContext context, IRuntimePermissionAuthorizer authorizer,
    LabelPrintConfiguration configuration, ILabelCommercialDataProvider commercial, LabelComposer composer, TimeProvider clock)
{
    public async Task<Result<LabelPreparedJob>> PrepareAsync(LabelPrintRequest request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!context.IsAuthenticated || !context.HasTenant || !context.HasCompany || context.UserId == Guid.Empty)
            return Result<LabelPreparedJob>.Forbidden("Seleccione una empresa operativa autorizada.");
        if (!LabelPrintConfiguration.IsOperational(request.Context))
            return Result<LabelPreparedJob>.ValidationFailure(LabelPrintConfiguration.ContextMessage);
        // labels.generate antes de leer configuración; el proveedor vuelve a autorizar sus permisos comerciales.
        if (!await authorizer.IsAuthorizedAsync(LabelsPermissions.Generate, context.UserId, context.Role, ct))
            return Result<LabelPreparedJob>.Forbidden("No tiene permiso para generar etiquetas.");

        var resolved = await configuration.ResolveAsync(request, ct);
        if (!resolved.IsSuccess) return Result<LabelPreparedJob>.Failure(resolved.Error!, resolved.Code);
        var config = resolved.Value!;

        var data = await commercial.ResolveAsync(new LabelCommercialRequest(request.Context, config.Version.DefinitionJson,
            request.Rows, request.PriceListId), ct);
        if (!data.IsSuccess) return Result<LabelPreparedJob>.Failure(data.Error!, data.Code);

        var composition = composer.Compose(new LabelCompositionRequest(config.Version.DefinitionJson,
            LabelPrintConfiguration.Paper(config.Paper), config.Profile, data.Value!.Rows, data.Value.Logo), ct);
        ct.ThrowIfCancellationRequested();
        var fingerprint = LabelPrintFingerprint.Compute(context.TenantId, context.CompanyId, context.UserId, request, config, data.Value);
        return Result<LabelPreparedJob>.Success(new(config, request, data.Value, composition, clock.GetUtcNow().UtcDateTime, fingerprint));
    }
}

/// <summary>
/// Presupuesto de 30 segundos y límite compartido de dos trabajos activos por tenant/empresa/usuario.
/// Un vencimiento no entrega resultados; la cancelación del cliente se propaga sin traducir.
/// </summary>
internal static class LabelPrintBudget
{
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    public static async Task<T> RunAsync<T>(IOperationalContext context, LabelJobSlots slots, TimeProvider clock,
        Func<CancellationToken, Task<T>> work, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!context.IsAuthenticated || !context.HasTenant || !context.HasCompany || context.UserId == Guid.Empty)
            throw new DomainRuleViolationException("Seleccione una empresa operativa autorizada.");
        using var lease = slots.Acquire(context.TenantId, context.CompanyId, context.UserId);
        using var timeout = new CancellationTokenSource(Limit, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        try
        {
            var result = await work(linked.Token);
            linked.Token.ThrowIfCancellationRequested();
            return result;
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            throw new TimeoutException("La generación de etiquetas excedió 30 segundos.");
        }
    }
}

public sealed class PrepareLabelPrintHandler(IOperationalContext context, LabelJobSlots slots, TimeProvider clock,
    LabelPrintPreparer preparer) : IRequestHandler<PrepareLabelPrintCommand, Result<LabelPreparationDto>>
{
    public Task<Result<LabelPreparationDto>> Handle(PrepareLabelPrintCommand command, CancellationToken ct) =>
        LabelPrintBudget.RunAsync(context, slots, clock, async token =>
        {
            var job = await preparer.PrepareAsync(command.Request, token);
            return job.IsSuccess
                ? Result<LabelPreparationDto>.Success(Dto(job.Value!))
                : Result<LabelPreparationDto>.Failure(job.Error!, job.Code);
        }, ct);

    private static LabelPreparationDto Dto(LabelPreparedJob job)
    {
        var c = job.Configuration;
        var configuration = new LabelEffectiveConfigurationDto(c.Context, c.Template.Id, c.Template.Name, c.Version.Id,
            c.Version.VersionNumber, c.TemplateSource, c.Paper.Id, c.Paper.Name, c.PaperSource, c.Profile.Name, c.Profile.Dpi,
            c.ProfileSource, c.PriceListId);
        var rows = job.Request.Rows.Select((s, i) =>
        {
            var d = job.Data.Rows[i].Data;
            return new LabelPreparedRowDto(s.SelectionId, s.ItemId, s.VariantId, s.PackagingLevelId, s.Copies,
                new(d.ProductName, d.Sku, d.Brand, d.PresentationName, d.BaseQuantity, d.FinalPrice?.Amount,
                    d.FinalPrice?.CurrencySymbol.Trim(), d.Barcode?.Value, d.Barcode?.TypeCode));
        }).ToArray();
        return new(configuration, rows, job.Composition.LabelCount, job.Composition.Pages.Count, job.Composition.Notices,
            job.ResolvedAtUtc, job.Fingerprint);
    }
}

public sealed class GenerateLabelPrintHandler(IOperationalContext context, LabelJobSlots slots, TimeProvider clock,
    LabelPrintPreparer preparer, ILabelPdfRenderer renderer) : IRequestHandler<GenerateLabelPrintCommand, Result<LabelPrintDocument>>
{
    public const string StaleMessage = "La información de las etiquetas cambió desde la preparación; prepare nuevamente antes de generar.";

    public Task<Result<LabelPrintDocument>> Handle(GenerateLabelPrintCommand command, CancellationToken ct) =>
        LabelPrintBudget.RunAsync(context, slots, clock, async token =>
        {
            // Vuelve a autorizar, resolver y componer: la preparación previa es solo informativa.
            var job = await preparer.PrepareAsync(command.Request, token);
            if (!job.IsSuccess) return Result<LabelPrintDocument>.Failure(job.Error!, job.Code);
            var prepared = job.Value!;
            if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(prepared.Fingerprint),
                    Encoding.ASCII.GetBytes(command.Fingerprint)))
                return Result<LabelPrintDocument>.Conflict(StaleMessage, ApiResponseCodes.Labels.PreparationStale);
            var bytes = renderer.Render(prepared.Composition, token);
            token.ThrowIfCancellationRequested();
            return Result<LabelPrintDocument>.Success(new(bytes, prepared.Composition.LabelCount, prepared.Composition.Pages.Count,
                prepared.ResolvedAtUtc, prepared.Composition.Notices.Count));
        }, ct);
}

// ── Huella de preparación ──────────────────────────────────────────────────────────────────────

/// <summary>
/// SHA-256 sobre una representación canónica versionada, independiente de cultura: cada valor se escribe
/// con nombre, longitud y contenido; null tiene marca propia. Detecta cambios materiales; no es credencial.
/// Excluye timestamps, nombres descriptivos de configuración y tokens de concurrencia.
/// </summary>
public static class LabelPrintFingerprint
{
    public const string Version = "zh.labels.print-preparation/v1";

    public static string Compute(Guid tenant, Guid company, Guid user, LabelPrintRequest request,
        LabelEffectiveConfiguration config, LabelCommercialData data)
    {
        var w = new Writer();
        w.Add("tenant", tenant).Add("company", company).Add("user", user).Add("context", request.Context.ToString());
        w.Add("request.template", request.TemplateId).Add("request.version", request.TemplateVersionId)
            .Add("request.paper", request.PaperFormatId).Add("request.profile", request.ProfileName).Add("request.dpi", request.Dpi)
            .Add("request.priceList", request.PriceListId);
        var v = config.Version;
        w.Add("template", config.Template.Id).Add("template.source", config.TemplateSource.ToString())
            .Add("version", v.Id).Add("version.number", v.VersionNumber).Add("version.schema", v.SchemaVersion)
            .Add("version.definition", v.DefinitionJson);
        var p = config.Paper;
        w.Add("paper", p.Id).Add("paper.source", config.PaperSource.ToString()).Add("paper.roll", p.IsRoll)
            .Add("paper.width", p.WidthMm).Add("paper.height", p.HeightMm).Add("paper.left", p.LeftMm).Add("paper.top", p.TopMm)
            .Add("paper.right", p.RightMm).Add("paper.bottom", p.BottomMm).Add("paper.columns", p.Columns).Add("paper.rows", p.Rows)
            .Add("paper.gapX", p.GapXMm).Add("paper.gapY", p.GapYMm);
        w.Add("profile.name", config.Profile.Name).Add("profile.dpi", config.Profile.Dpi).Add("profile.source", config.ProfileSource.ToString())
            .Add("priceList", config.PriceListId);
        w.Add("rows", request.Rows.Count);
        for (var i = 0; i < request.Rows.Count; i++)
        {
            var s = request.Rows[i];
            var d = data.Rows[i].Data;
            w.Add("row", i).Add("row.selection", s.SelectionId).Add("row.item", s.ItemId).Add("row.variant", s.VariantId)
                .Add("row.packaging", s.PackagingLevelId).Add("row.copies", s.Copies)
                .Add("data.name", d.ProductName).Add("data.sku", d.Sku).Add("data.brand", d.Brand)
                .Add("data.presentation", d.PresentationName).Add("data.baseQuantity", d.BaseQuantity?.Value)
                .Add("data.price", d.FinalPrice?.Amount).Add("data.currency", d.FinalPrice?.CurrencySymbol)
                .Add("data.barcode", d.Barcode?.Value).Add("data.barcodeType", d.Barcode?.TypeCode);
        }
        var logo = data.Logo;
        w.Add("logo", logo is null ? null : Convert.ToHexStringLower(SHA256.HashData(logo.Content.Span)))
            .Add("logo.width", logo?.WidthPx).Add("logo.height", logo?.HeightPx);
        return w.Hash();
    }

    private sealed class Writer
    {
        private readonly StringBuilder text = new StringBuilder(Version).Append('\n');

        public Writer Add(string name, string? value)
        {
            text.Append(name).Append('=');
            if (value is null) text.Append('~');
            else text.Append(value.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(value);
            text.Append('\n');
            return this;
        }
        public Writer Add(string name, Guid? value) => Add(name, value?.ToString("D"));
        public Writer Add(string name, int? value) => Add(name, value?.ToString(CultureInfo.InvariantCulture));
        public Writer Add(string name, bool value) => Add(name, value ? "true" : "false");
        /// <summary>Texto decimal canónico sin ceros finales de escala: 12.5 y 12.50 son el mismo importe.</summary>
        public Writer Add(string name, decimal? value) =>
            Add(name, value?.ToString("0.############################", CultureInfo.InvariantCulture));
        public string Hash() => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }
}
