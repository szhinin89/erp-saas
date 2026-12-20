using System.Globalization;
using ERP.Application.Access.Authorization;
using ERP.Application.Common;
using ERP.Application.Modules.Labels;
using ERP.Domain.Exceptions;
using ERP.Domain.Kernel.Permissions;
using ERP.Domain.Modules.Labels.Entities;
using ERP.Domain.Modules.Labels.Interfaces;
using ERP.Domain.Modules.Labels.ValueObjects;
using FluentAssertions;
using Moq;

namespace ERP.Application.Tests.Labels;

/// <summary>LABELS-L3-C.2-A — configuración efectiva, preparación, huella y generación operativa.</summary>
public sealed class LabelPrintingTests
{
    private const string Rect = """{"schemaVersion":1,"widthMm":50,"heightMm":30,"elements":[{"id":"11111111-1111-4111-8111-111111111111","type":"Rectangle","xMm":1,"yMm":1,"widthMm":10,"heightMm":10,"strokeMm":0.2}]}""";
    private const string Rect2 = """{"schemaVersion":1,"widthMm":50,"heightMm":30,"elements":[{"id":"11111111-1111-4111-8111-111111111111","type":"Rectangle","xMm":2,"yMm":2,"widthMm":10,"heightMm":10,"strokeMm":0.2}]}""";
    private static readonly string[] Fonts = ["Alpha"];
    private readonly Guid tenant = Guid.NewGuid(), company = Guid.NewGuid(), user = Guid.NewGuid(), actor = Guid.NewGuid();
    private readonly Mock<IOperationalContext> context = new();
    private readonly Mock<IRuntimePermissionAuthorizer> authorizer = new();
    private readonly Mock<ILabelRepository> repository = new();
    private readonly Mock<ILabelCommercialDataProvider> commercial = new();
    private readonly Mock<ILabelPdfRenderer> renderer = new();
    private readonly Mock<ILabelFontCatalog> fonts = new();
    private readonly LabelJobSlots slots = new();
    private readonly LabelTemplate template;
    private LabelTemplateVersion published;
    private readonly LabelPaperFormat paper;
    private LabelContextDefault? defaultEntry;
    private decimal price = 1.25m;
    private LabelLogo? logo;

    public LabelPrintingTests()
    {
        fonts.SetupGet(x => x.Families).Returns(Fonts);
        context.SetupGet(x => x.IsAuthenticated).Returns(true);
        context.SetupGet(x => x.HasTenant).Returns(true);
        context.SetupGet(x => x.HasCompany).Returns(true);
        context.SetupGet(x => x.TenantId).Returns(tenant);
        context.SetupGet(x => x.CompanyId).Returns(company);
        context.SetupGet(x => x.UserId).Returns(user);
        context.SetupGet(x => x.Role).Returns("User");
        authorizer.Setup(x => x.IsAuthorizedAsync(It.IsAny<string>(), user, "User", It.IsAny<CancellationToken>())).ReturnsAsync(true);
        (template, published) = Published("Góndola", Rect);
        paper = Paper("Rollo 50x30");
        repository.Setup(x => x.Template(tenant, company, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, Guid _, Guid id, CancellationToken _) => templates.FirstOrDefault(t => t.Id == id));
        repository.Setup(x => x.Version(tenant, company, It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, Guid _, Guid t, Guid id, CancellationToken _) => versions.FirstOrDefault(v => v.TemplateId == t && v.Id == id));
        repository.Setup(x => x.Paper(tenant, company, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, Guid _, Guid id, CancellationToken _) => papers.FirstOrDefault(p => p.Id == id));
        repository.Setup(x => x.Default(tenant, company, It.IsAny<LabelContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, Guid _, LabelContext c, CancellationToken _) => defaultEntry?.Context == c ? defaultEntry : null);
        commercial.Setup(x => x.ResolveAsync(It.IsAny<LabelCommercialRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((LabelCommercialRequest r, CancellationToken _) => Result<LabelCommercialData>.Success(new(
                r.Selections.Select(s => new LabelRow(s.SelectionId, s.Copies, new LabelProductData("Arroz", "SKU-1", null, "Unidad", 1m,
                    new LabelPrice(price, "USD "), new LabelBarcodeData("5901234123457", "EAN13")))).ToArray(), logo)));
        renderer.Setup(x => x.Render(It.IsAny<LabelComposition>(), It.IsAny<CancellationToken>())).Returns([37, 80, 68, 70]);
    }

    private readonly List<LabelTemplate> templates = [];
    private readonly List<LabelTemplateVersion> versions = [];
    private readonly List<LabelPaperFormat> papers = [];

    private (LabelTemplate, LabelTemplateVersion) Published(string name, string json)
    {
        var (t, draft) = LabelTemplate.Create(tenant, company, name, LabelTemplateDefinition.Parse(json, Fonts), actor);
        t.Publish(draft, Fonts, actor);
        templates.Add(t); versions.Add(draft);
        return (t, draft);
    }

    private LabelPaperFormat Paper(string name, bool roll = true, int columns = 1, int rows = 1, decimal width = 50, decimal height = 30)
    {
        var p = LabelPaperFormat.Create(tenant, company, name, roll, width, height, 0, 0, 0, 0, columns, rows, 0, 0, actor);
        papers.Add(p);
        return p;
    }

    private void Default(LabelContext labelContext = LabelContext.Items) =>
        defaultEntry = LabelContextDefault.Create(labelContext, template, published, paper, new LabelPrintProfile("Térmica", 203), actor);

    private static LabelCommercialSelection Row(int copies = 1, Guid? selection = null) =>
        new(selection ?? Guid.NewGuid(), Guid.NewGuid(), null, null, copies);

    private LabelPrintRequest Explicit(params LabelCommercialSelection[] rows) =>
        new(LabelContext.Central, rows.Length == 0 ? [Row()] : rows, template.Id, published.Id, paper.Id, "PDF", 300);

    private LabelComposer Composer() => new(fonts.Object, Mock.Of<ILabelTextMeasurer>(), Mock.Of<ILabelBarcodeEncoder>());
    private LabelPrintPreparer Preparer() => new(context.Object, authorizer.Object,
        new LabelPrintConfiguration(repository.Object, context.Object), commercial.Object, Composer(), TimeProvider.System);
    private Task<Result<LabelPreparationDto>> Prepare(LabelPrintRequest request, TimeProvider? clock = null, CancellationToken ct = default) =>
        new PrepareLabelPrintHandler(context.Object, slots, clock ?? TimeProvider.System, Preparer()).Handle(new(request), ct);
    private Task<Result<LabelPrintDocument>> Generate(LabelPrintRequest request, string fingerprint, CancellationToken ct = default) =>
        new GenerateLabelPrintHandler(context.Object, slots, TimeProvider.System, Preparer(), renderer.Object).Handle(new(request, fingerprint), ct);

    private void NeverRendered() => renderer.Verify(x => x.Render(It.IsAny<LabelComposition>(), It.IsAny<CancellationToken>()), Times.Never);
    private void NeverResolved() => commercial.Verify(x => x.ResolveAsync(It.IsAny<LabelCommercialRequest>(), It.IsAny<CancellationToken>()), Times.Never);

    // ── Configuración ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Explicit_valid_configuration_is_used_with_the_published_definition()
    {
        Default();
        var result = await Prepare(Explicit());
        result.IsSuccess.Should().BeTrue(result.Error);
        var c = result.Value!.Configuration;
        (c.TemplateSource, c.PaperSource, c.ProfileSource).Should().Be((LabelConfigurationSource.Explicit, LabelConfigurationSource.Explicit, LabelConfigurationSource.Explicit));
        (c.TemplateVersionId, c.Dpi, c.ProfileName).Should().Be((published.Id, 300, "PDF"));
        commercial.Verify(x => x.ResolveAsync(It.Is<LabelCommercialRequest>(r => r.DefinitionJson == published.DefinitionJson
            && r.Context == LabelContext.Central), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Missing_references_use_the_valid_context_default_and_missing_version_uses_the_current_publication()
    {
        Default();
        var all = await Prepare(new(LabelContext.Items, [Row()]));
        all.IsSuccess.Should().BeTrue(all.Error);
        all.Value!.Configuration.Should().Match<LabelEffectiveConfigurationDto>(c => c.TemplateSource == LabelConfigurationSource.Default
            && c.PaperSource == LabelConfigurationSource.Default && c.ProfileSource == LabelConfigurationSource.Default
            && c.TemplateId == template.Id && c.PaperFormatId == paper.Id && c.Dpi == 203 && c.ProfileName == "Térmica");

        var mixed = await Prepare(new(LabelContext.Items, [Row()], TemplateId: template.Id, Dpi: 300, ProfileName: "Laser"));
        mixed.Value!.Configuration.Should().Match<LabelEffectiveConfigurationDto>(c => c.TemplateSource == LabelConfigurationSource.Explicit
            && c.TemplateVersionId == published.Id && c.PaperSource == LabelConfigurationSource.Default && c.Dpi == 300);
    }

    [Fact]
    public async Task Without_valid_default_the_selection_is_required()
    {
        (await Prepare(new(LabelContext.Items, [Row()]))).Code.Should().Be(ApiResponseCodes.Common.ValidationError);
        // Default de otro contexto: nunca se toma prestado.
        Default(LabelContext.Central);
        (await Prepare(new(LabelContext.Items, [Row()]))).IsSuccess.Should().BeFalse();
        Default();
        paper.Deactivate(actor);
        var invalid = await Prepare(new(LabelContext.Items, [Row()]));
        invalid.IsSuccess.Should().BeFalse();
        invalid.Error.Should().Contain("default válido");
        NeverResolved();
    }

    [Fact]
    public async Task Invalid_explicit_selection_is_rejected_and_never_replaced_by_the_default()
    {
        Default();
        var inactivePaper = Paper("Inactivo");
        inactivePaper.Deactivate(actor);
        (await Prepare(new(LabelContext.Items, [Row()], PaperFormatId: inactivePaper.Id))).Error.Should().Contain("formato");
        (await Prepare(new(LabelContext.Items, [Row()], PaperFormatId: Guid.NewGuid()))).Error.Should().Contain("formato");
        (await Prepare(new(LabelContext.Items, [Row()], TemplateId: Guid.NewGuid()))).Error.Should().Contain("plantilla");
        var small = Paper("Pequeño", width: 40, height: 20);
        await FluentActions.Awaiting(() => Prepare(new(LabelContext.Items, [Row()], PaperFormatId: small.Id)))
            .Should().ThrowAsync<DomainRuleViolationException>();
        NeverResolved();
    }

    [Fact]
    public async Task Inactive_template_draft_or_historical_version_is_not_operational()
    {
        var (other, firstVersion) = Published("Otra", Rect);
        var draft = other.CreateDraft(firstVersion, Fonts, actor);
        versions.Add(draft);
        (await Prepare(Explicit() with { TemplateId = other.Id, TemplateVersionId = draft.Id })).IsSuccess.Should().BeFalse();
        other.Publish(draft, Fonts, actor);
        (await Prepare(Explicit() with { TemplateId = other.Id, TemplateVersionId = firstVersion.Id })).IsSuccess.Should().BeFalse();
        (await Prepare(Explicit() with { TemplateId = other.Id, TemplateVersionId = draft.Id })).IsSuccess.Should().BeTrue();
        other.Deactivate(actor);
        (await Prepare(Explicit() with { TemplateId = other.Id, TemplateVersionId = draft.Id })).Error.Should().Contain("plantilla");
        // Una versión de otra plantilla tampoco se acepta.
        (await Prepare(Explicit() with { TemplateVersionId = draft.Id })).IsSuccess.Should().BeFalse();
    }

    [Theory]
    [InlineData(LabelContext.Purchases)]
    [InlineData(LabelContext.Inventory)]
    public async Task Only_central_and_items_are_operational(LabelContext labelContext)
    {
        (await Prepare(Explicit() with { Context = labelContext })).Error.Should().Be(LabelPrintConfiguration.ContextMessage);
        repository.VerifyNoOtherCalls();
        new LabelPrintRequestValidator().Validate(Explicit() with { Context = labelContext }).IsValid.Should().BeFalse();
        new GetLabelPrintDefaultValidator().Validate(new GetLabelPrintDefaultQuery(labelContext)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Request_validator_requires_complete_profile_and_template_for_version()
    {
        var validator = new LabelPrintRequestValidator();
        validator.Validate(Explicit() with { ProfileName = null }).IsValid.Should().BeFalse();
        validator.Validate(Explicit() with { Dpi = null }).IsValid.Should().BeFalse();
        validator.Validate(Explicit() with { Dpi = 204 }).IsValid.Should().BeFalse();
        validator.Validate(Explicit() with { TemplateId = null }).IsValid.Should().BeFalse();
        validator.Validate(new LabelPrintRequest(LabelContext.Items, [Row()])).IsValid.Should().BeTrue();
        new GenerateLabelPrintValidator().Validate(new GenerateLabelPrintCommand(Explicit(), "ABC")).IsValid.Should().BeFalse();
        new GenerateLabelPrintValidator().Validate(new GenerateLabelPrintCommand(Explicit(), new string('a', 64))).IsValid.Should().BeTrue();
    }

    // ── Preparación y generación ───────────────────────────────────────────────────────

    [Fact]
    public async Task Prepare_preserves_order_selection_ids_and_copies_and_reports_counts_without_pdf()
    {
        var sheet = Paper("A4", roll: false, columns: 2, rows: 2, width: 120, height: 80);
        var rows = new[] { Row(3), Row(1), Row(2) };
        var result = await Prepare(Explicit(rows) with { PaperFormatId = sheet.Id });
        result.IsSuccess.Should().BeTrue(result.Error);
        var value = result.Value!;
        value.Rows.Select(r => (r.SelectionId, r.ItemId, r.Copies)).Should().Equal(rows.Select(r => (r.SelectionId, r.ItemId, r.Copies)));
        (value.LabelCount, value.PageCount).Should().Be((6, 2));
        value.Rows[0].Data.Should().Be(new LabelPreparedDataDto("Arroz", "SKU-1", null, "Unidad", 1m, 1.25m, "USD", "5901234123457", "EAN13"));
        value.Fingerprint.Should().MatchRegex("^[0-9a-f]{64}$");
        value.ResolvedAtUtc.Kind.Should().Be(DateTimeKind.Utc);
        NeverRendered();
    }

    [Fact]
    public async Task Generate_with_the_prepared_fingerprint_renders_the_fresh_composition()
    {
        var request = Explicit(Row(2), Row(1));
        var prepared = (await Prepare(request)).Value!;
        LabelComposition? rendered = null;
        renderer.Setup(x => x.Render(It.IsAny<LabelComposition>(), It.IsAny<CancellationToken>()))
            .Callback<LabelComposition, CancellationToken>((c, _) => rendered = c).Returns([1, 2, 3]);
        var result = await Generate(request, prepared.Fingerprint);
        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.Content.Should().Equal(1, 2, 3);
        (result.Value.LabelCount, result.Value.PageCount, result.Value.NoticeCount).Should().Be((3, 3, 0));
        rendered!.Pages.SelectMany(p => p.Labels).Select(l => l.Drawing.SelectionId)
            .Should().Equal(request.Rows[0].SelectionId, request.Rows[0].SelectionId, request.Rows[1].SelectionId);
        commercial.Verify(x => x.ResolveAsync(It.IsAny<LabelCommercialRequest>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task Material_changes_after_prepare_return_conflict_without_pdf()
    {
        var request = Explicit(Row(2));
        async Task Stale(LabelPrintRequest r, string because)
        {
            var result = await Generate(r, (await Prepare(request)).Value!.Fingerprint);
            result.Code.Should().Be(ApiResponseCodes.Labels.PreparationStale, because);
            result.Error.Should().Be(GenerateLabelPrintHandler.StaleMessage);
        }
        async Task StaleAfter(Action change, string because)
        {
            var fingerprint = (await Prepare(request)).Value!.Fingerprint;
            change();
            (await Generate(request, fingerprint)).Code.Should().Be(ApiResponseCodes.Labels.PreparationStale, because);
        }

        await Stale(request with { Rows = [request.Rows[0] with { Copies = 3 }] }, "copias");
        await Stale(request with { Dpi = 203 }, "perfil");
        await StaleAfter(() => price = 1.30m, "precio");
        await StaleAfter(() => logo = new LabelLogo(new byte[] { 1, 2 }, 10, 10), "logo");
        await StaleAfter(() => paper.Update("Rollo 50x30", true, 52, 30, 1, 0, 1, 0, 1, 1, 0, 0, actor), "papel");
        NeverRendered();
        // La plantilla publica una versión nueva: la versión preparada deja de ser vigente y se rechaza.
        var fingerprint = (await Prepare(request with { TemplateVersionId = null })).Value!.Fingerprint;
        var draft = template.CreateDraft(published, Fonts, actor);
        versions.Add(draft);
        template.UpdateDraft(draft, LabelTemplateDefinition.Parse(Rect2, Fonts), actor);
        template.Publish(draft, Fonts, actor);
        (await Generate(request with { TemplateVersionId = null }, fingerprint)).Code.Should().Be(ApiResponseCodes.Labels.PreparationStale);
        (await Generate(request, fingerprint)).IsSuccess.Should().BeFalse("la versión explícita ya es histórica");
        NeverRendered();
    }

    [Fact]
    public async Task Generate_revalidates_permissions_before_reading()
    {
        var request = Explicit();
        var fingerprint = (await Prepare(request)).Value!.Fingerprint;
        authorizer.Setup(x => x.IsAuthorizedAsync(LabelsPermissions.Generate, user, "User", It.IsAny<CancellationToken>())).ReturnsAsync(false);
        repository.Invocations.Clear(); commercial.Invocations.Clear();
        (await Generate(request, fingerprint)).Code.Should().Be(ApiResponseCodes.Common.Forbidden);
        repository.VerifyNoOtherCalls();
        NeverResolved();
        NeverRendered();
    }

    [Fact]
    public async Task Commercial_rejection_is_propagated_whole_and_no_pdf_is_generated()
    {
        commercial.Setup(x => x.ResolveAsync(It.IsAny<LabelCommercialRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<LabelCommercialData>.Forbidden("Sin pricing.view"));
        (await Prepare(Explicit())).Code.Should().Be(ApiResponseCodes.Common.Forbidden);
        (await Generate(Explicit(), new string('a', 64))).Code.Should().Be(ApiResponseCodes.Common.Forbidden);
        NeverRendered();
    }

    // ── Huella ─────────────────────────────────────────────────────────────────────────

    private string Fingerprint(LabelPrintRequest request, LabelCommercialData data, Guid? userId = null) =>
        LabelPrintFingerprint.Compute(tenant, company, userId ?? user, request, new LabelEffectiveConfiguration(request.Context, template,
            published, LabelConfigurationSource.Explicit, paper, LabelConfigurationSource.Explicit, new LabelPrintProfile("PDF", 300),
            LabelConfigurationSource.Explicit, request.PriceListId), data);

    private static LabelCommercialData Data(LabelPrintRequest request, decimal amount = 1.25m, string? brand = null,
        string barcode = "5901234123457", LabelLogo? image = null) =>
        new(request.Rows.Select(r => new LabelRow(r.SelectionId, r.Copies, new LabelProductData("Arroz", "SKU", brand, null, null,
            new LabelPrice(amount, "USD "), new LabelBarcodeData(barcode, "EAN13")))).ToArray(), image);

    [Fact]
    public void Fingerprint_is_deterministic_culture_invariant_and_ignores_decimal_scale()
    {
        var request = Explicit(Row(2), Row(1));
        var reference = Fingerprint(request, Data(request));
        var previous = CultureInfo.CurrentCulture;
        try
        {
            foreach (var culture in new[] { "de-DE", "tr-TR", "ar-SA", "es-EC" })
            {
                CultureInfo.CurrentCulture = new CultureInfo(culture);
                Fingerprint(request, Data(request)).Should().Be(reference, culture);
            }
        }
        finally { CultureInfo.CurrentCulture = previous; }
        Fingerprint(request, Data(request, 1.250m)).Should().Be(reference);
        reference.Should().MatchRegex("^[0-9a-f]{64}$");
    }

    [Fact]
    public void Fingerprint_changes_with_every_material_value()
    {
        var request = Explicit(Row(2), Row(1));
        var reference = Fingerprint(request, Data(request));
        var variants = new[]
        {
            Fingerprint(request, Data(request, 1.26m)),
            Fingerprint(request, Data(request, brand: "")),
            Fingerprint(request, Data(request, barcode: "5901234123464")),
            Fingerprint(request, Data(request, image: new LabelLogo(new byte[] { 1 }, 1, 1))),
            Fingerprint(request, Data(request, image: new LabelLogo(new byte[] { 1 }, 1, 2))),
            Fingerprint(request with { Rows = [request.Rows[1], request.Rows[0]] }, Data(request with { Rows = [request.Rows[1], request.Rows[0]] })),
            Fingerprint(request with { Rows = [request.Rows[0] with { Copies = 3 }, request.Rows[1]] }, Data(request)),
            Fingerprint(request with { PriceListId = Guid.NewGuid() }, Data(request)),
            Fingerprint(request, Data(request), Guid.NewGuid()),
        };
        variants.Should().OnlyHaveUniqueItems().And.NotContain(reference);
    }

    // ── Recursos ───────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Designer_preview_preparation_and_generation_share_the_job_limit_and_release_on_error()
    {
        using (slots.Acquire(tenant, company, user))
        using (slots.Acquire(tenant, company, user))
        {
            await FluentActions.Awaiting(() => Prepare(Explicit())).Should().ThrowAsync<DomainRuleViolationException>();
            await FluentActions.Awaiting(() => Generate(Explicit(), new string('a', 64))).Should().ThrowAsync<DomainRuleViolationException>();
            var preview = new LabelDesignerPreviewHandler(context.Object, fonts.Object, Mock.Of<ILabelBarcodeEncoder>(), Composer(), renderer.Object, slots);
            await FluentActions.Awaiting(() => preview.Handle(new(Rect, 203), default)).Should().ThrowAsync<DomainRuleViolationException>();
        }
        commercial.Setup(x => x.ResolveAsync(It.IsAny<LabelCommercialRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("fallo"));
        for (var i = 0; i < 3; i++)
            await FluentActions.Awaiting(() => Prepare(Explicit())).Should().ThrowAsync<InvalidOperationException>();
        using var a = slots.Acquire(tenant, company, user);
        using var b = slots.Acquire(tenant, company, user);
    }

    [Fact]
    public async Task Cancellation_and_budget_expiry_deliver_nothing_and_release_the_slot()
    {
        await FluentActions.Awaiting(() => Generate(Explicit(), new string('a', 64), new CancellationToken(true)))
            .Should().ThrowAsync<OperationCanceledException>();
        commercial.Setup(x => x.ResolveAsync(It.IsAny<LabelCommercialRequest>(), It.IsAny<CancellationToken>()))
            .Returns(async (LabelCommercialRequest _, CancellationToken ct) =>
            {
                await Task.Delay(Timeout.Infinite, ct);
                return Result<LabelCommercialData>.Failure("inalcanzable");
            });
        await FluentActions.Awaiting(() => Prepare(Explicit(), clock: new ExpiredClock()))
            .Should().ThrowAsync<TimeoutException>().WithMessage("*30 segundos*");
        using var cts = new CancellationTokenSource();
        var pending = Prepare(Explicit(), ct: cts.Token);
        await cts.CancelAsync();
        await FluentActions.Awaiting(() => pending).Should().ThrowAsync<OperationCanceledException>();
        NeverRendered();
        using var a = slots.Acquire(tenant, company, user);
        using var b = slots.Acquire(tenant, company, user);
    }

    [Fact]
    public async Task Renderer_receives_the_budget_token_and_cancellation_after_render_discards_the_pdf()
    {
        using var cts = new CancellationTokenSource();
        var request = Explicit();
        var fingerprint = (await Prepare(request)).Value!.Fingerprint;
        renderer.Setup(x => x.Render(It.IsAny<LabelComposition>(), It.IsAny<CancellationToken>()))
            .Callback<LabelComposition, CancellationToken>((_, token) => { token.CanBeCanceled.Should().BeTrue(); cts.Cancel(); })
            .Returns([1]);
        await FluentActions.Awaiting(() => Generate(request, fingerprint, cts.Token)).Should().ThrowAsync<OperationCanceledException>();
    }

    /// <summary>Reloj cuyo temporizador vence de inmediato: simula el presupuesto de 30 s agotado.</summary>
    private sealed class ExpiredClock : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            if (dueTime != Timeout.InfiniteTimeSpan)
                ThreadPool.QueueUserWorkItem(_ => callback(state));
            return new NoTimer();
        }
        private sealed class NoTimer : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;
            public void Dispose() { }
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
