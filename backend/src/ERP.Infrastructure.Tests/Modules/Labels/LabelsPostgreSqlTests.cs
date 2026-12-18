using ERP.Application;
using ERP.Application.Audit;
using ERP.Application.Common;
using ERP.Application.Modules.Labels;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Labels.Entities;
using ERP.Domain.Modules.Labels.Interfaces;
using ERP.Domain.Modules.Labels.ValueObjects;
using ERP.Infrastructure.Audit;
using ERP.Infrastructure.Persistence;
using ERP.Infrastructure.Persistence.Repositories.Labels;
using ERP.Infrastructure.Tests.Audit;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;
namespace ERP.Infrastructure.Tests.Modules.Labels;

[Trait("Category", "PostgreSql")]
public sealed class LabelsPostgreSqlTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder().WithImage("postgres:16-alpine")
        .WithDatabase("labels_l1_test").WithUsername("erp").WithPassword("labels_test_only").Build();
    private readonly Guid tenant = Guid.NewGuid(), company = Guid.NewGuid(), actor = Guid.NewGuid();
    private ServiceProvider sp = null!;
    private const string Json = """{"schemaVersion":1,"widthMm":50,"heightMm":30,"elements":[{"id":"11111111-1111-1111-1111-111111111111","type":"Rectangle","xMm":1,"yMm":1,"widthMm":10,"heightMm":10,"strokeMm":0.2}]}""";
    private static LabelTemplateDefinition Definition() => LabelTemplateDefinition.Parse(Json, []);
    public async Task InitializeAsync()
    {
        await postgres.StartAsync();
        var services = new ServiceCollection();
        services.AddLogging(); services.AddApplication();
        services.AddScoped<ICurrentTenant>(_ => new FixedCurrentTenant(() => tenant));
        services.AddScoped<ICurrentCompany>(_ => new FixedCurrentCompany(() => company));
        services.AddScoped<IOperationalContext>(_ => new Context(tenant, company, actor));
        services.AddScoped<IAuditContext>(_ => new FixedAuditContext(() => tenant, () => company, actor));
        services.AddScoped(typeof(IAuditWriter<>), typeof(EfAuditWriter<>));
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<ILabelRepository, LabelRepository>();
        services.AddScoped<LabelSupport>();
        services.AddScoped<IUnitOfWork, ERP.Infrastructure.Persistence.UnitOfWork>();
        services.AddSingleton<ILabelFontCatalog, Fonts>();
        services.AddScoped<ERP.Application.Common.Persistence.IDatabaseExceptionTranslator, PostgresDatabaseExceptionTranslator>();
        services.AddDbContext<ErpDbContext>(o => o.UseNpgsql(postgres.GetConnectionString()));
        sp = services.BuildServiceProvider();
        await using var scope = sp.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ErpDbContext>().Database.MigrateAsync();
    }
    public async Task DisposeAsync() { if (sp is not null) await sp.DisposeAsync(); await postgres.DisposeAsync(); }
    private async Task<(Guid, Guid)> Create()
    {
        await using var scope = sp.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<ILabelRepository>();
        var pair = LabelTemplate.Create(tenant, company, Guid.NewGuid().ToString(), Definition(), actor);
        repo.Add(pair.Template); repo.Add(pair.Draft); Assert.True(await repo.Save(default));
        return (pair.Template.Id, pair.Draft.Id);
    }
    [Fact]
    public async Task Global_filters_and_repository_fail_closed_in_both_dimensions()
    {
        var (id, _) = await Create();
        await using var scope = sp.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<ILabelRepository>();
        Assert.NotNull(await repo.Template(tenant, company, id, default));
        Assert.Null(await repo.Template(Guid.NewGuid(), company, id, default));
        Assert.Null(await repo.Template(tenant, Guid.NewGuid(), id, default));
        foreach (var scopeIds in new[] { (Guid.Empty, company), (tenant, Guid.Empty), (Guid.NewGuid(), company), (tenant, Guid.NewGuid()) })
        {
            await using var db = new ErpDbContext(new DbContextOptionsBuilder<ErpDbContext>().UseNpgsql(postgres.GetConnectionString()).Options,
                new FixedCurrentTenant(() => scopeIds.Item1), new NoOpPublisher(), new FixedCurrentCompany(() => scopeIds.Item2));
            Assert.Empty(await db.Set<LabelTemplate>().ToListAsync());
            Assert.Empty(await db.Set<LabelTemplateVersion>().ToListAsync());
        }
    }
    [Fact]
    public async Task Publish_and_stale_edit_are_atomic_with_audit()
    {
        var (id, versionId) = await Create();
        await using var a = sp.CreateAsyncScope(); await using var b = sp.CreateAsyncScope();
        var ra = a.ServiceProvider.GetRequiredService<ILabelRepository>();
        var rb = b.ServiceProvider.GetRequiredService<ILabelRepository>();
        var ta = (await ra.Template(tenant, company, id, default))!;
        var va = (await ra.Version(tenant, company, id, versionId, default))!;
        var tb = (await rb.Template(tenant, company, id, default))!;
        var vb = (await rb.Version(tenant, company, id, versionId, default))!;
        ta.Publish(va, [], actor);
        Assert.True(await a.ServiceProvider.GetRequiredService<LabelSupport>().Save(id, "Template", "Publish", default));
        tb.UpdateDraft(vb, Definition(), actor);
        Assert.False(await b.ServiceProvider.GetRequiredService<LabelSupport>().Save(id, "Template", "UpdateDraft", default));
        await using var check = sp.CreateAsyncScope();
        var db = check.ServiceProvider.GetRequiredService<ErpDbContext>();
        var saved = await db.Set<LabelTemplate>().SingleAsync(x => x.Id == id);
        Assert.Equal(versionId, saved.CurrentPublishedVersionId); Assert.Null(saved.DraftVersionNumber);
        Assert.True((await db.Set<LabelTemplateVersion>().SingleAsync(x => x.Id == versionId)).IsPublished);
        Assert.Equal(1, await db.Set<LabelConfigurationAudit>().CountAsync(x => x.EntityId == id));
    }
    [Fact]
    public async Task Create_publishes_in_one_transaction_and_a_failed_publication_leaves_nothing()
    {
        Guid created;
        await using (var scope = sp.CreateAsyncScope())
        {
            var handler = new CreateLabelTemplateHandler(scope.ServiceProvider.GetRequiredService<LabelSupport>(), scope.ServiceProvider.GetRequiredService<ILabelFontCatalog>());
            var result = await handler.Handle(new CreateLabelTemplateCommand("Atómica", Json), default);
            Assert.True(result.IsSuccess, result.Error); created = result.Value!.Id;
        }
        Guid failed;
        await using (var scope = sp.CreateAsyncScope())
        {
            var support = scope.ServiceProvider.GetRequiredService<LabelSupport>();
            var (t, d) = LabelTemplate.Create(tenant, company, "Fallida", Definition(), actor);
            support.Repository.Add(t); support.Repository.Add(d); failed = t.Id;
            await Assert.ThrowsAsync<DomainRuleViolationException>(() => support.SaveStaged(t.Id, "Template", "Create",
                () => throw new DomainRuleViolationException("Publicación rechazada."), default));
        }
        await using var check = sp.CreateAsyncScope();
        var db = check.ServiceProvider.GetRequiredService<ErpDbContext>();
        var saved = await db.Set<LabelTemplate>().SingleAsync(x => x.Id == created);
        var version = await db.Set<LabelTemplateVersion>().SingleAsync(x => x.TemplateId == created);
        Assert.Equal((version.Id, (int?)null, true), (saved.CurrentPublishedVersionId!.Value, saved.DraftVersionNumber, version.IsPublished));
        Assert.Equal(1, await db.Set<LabelConfigurationAudit>().CountAsync(x => x.EntityId == created));
        Assert.False(await db.Set<LabelTemplate>().AnyAsync(x => x.Id == failed));
        Assert.False(await db.Set<LabelTemplateVersion>().AnyAsync(x => x.TemplateId == failed));
        Assert.False(await db.Set<LabelConfigurationAudit>().AnyAsync(x => x.EntityId == failed));
    }
    [Fact]
    public async Task Database_rejects_duplicate_normalized_name_and_cross_company_reference()
    {
        var (id, versionId) = await Create();
        await using var scope = sp.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var repo = scope.ServiceProvider.GetRequiredService<ILabelRepository>();
        var t = (await repo.Template(tenant, company, id, default))!;
        var duplicate = LabelTemplate.Create(tenant, company, "  " + t.Name.ToUpperInvariant() + "  ", Definition(), actor);
        repo.Add(duplicate.Template); repo.Add(duplicate.Draft);
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => repo.Save(default));
        Assert.Equal("23505", ((PostgresException)ex.InnerException!).SqlState);
        db.ChangeTracker.Clear();
        var connection = new NpgsqlConnection(postgres.GetConnectionString()); await using var owned = connection;
        await connection.OpenAsync();
        await using var cmd = new NpgsqlCommand("UPDATE label_template_versions SET company_id = @company WHERE id = @id", connection);
        cmd.Parameters.AddWithValue("company", Guid.NewGuid()); cmd.Parameters.AddWithValue("id", versionId);
        Assert.Equal("23503", (await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync())).SqlState);
    }
    [Fact]
    public async Task Unique_draft_and_version_number_are_database_invariants()
    {
        var (id, versionId) = await Create();
        await using var connection = new NpgsqlConnection(postgres.GetConnectionString()); await connection.OpenAsync();
        foreach (var number in new[] { 1, 2 })
        {
            await using var cmd = new NpgsqlCommand("INSERT INTO label_template_versions (id,tenant_id,company_id,template_id,version_number,schema_version,width_mm,height_mm,definition_json,is_published,created_at,created_by) SELECT @newid,tenant_id,company_id,template_id,@number,schema_version,width_mm,height_mm,definition_json,false,created_at,created_by FROM label_template_versions WHERE id=@id", connection);
            cmd.Parameters.AddWithValue("newid", Guid.NewGuid()); cmd.Parameters.AddWithValue("number", number); cmd.Parameters.AddWithValue("id", versionId);
            Assert.Equal("23505", (await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync())).SqlState);
        }
    }
    [Fact]
    public async Task Defaults_become_invalid_without_reassignment_and_reject_foreign_references()
    {
        var (id, versionId) = await Create();
        await using var scope = sp.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<ILabelRepository>();
        var t = (await repo.Template(tenant, company, id, default))!;
        var v = (await repo.Version(tenant, company, id, versionId, default))!;
        t.Publish(v, [], actor); Assert.True(await repo.Save(default));
        var p = LabelPaperFormat.Create(tenant, company, Guid.NewGuid().ToString(), true, 50, 30, 0, 0, 0, 0, 1, 1, 0, 0, actor);
        repo.Add(p); Assert.True(await repo.Save(default));
        var support = scope.ServiceProvider.GetRequiredService<LabelSupport>();
        var writer = new SetLabelDefaultHandler(support);
        var reader = new LabelQueries(support);
        var result = await writer.Handle(new SetLabelDefaultCommand(LabelContext.Items, id, p.Id, "PDF", 203, null), default);
        Assert.True(result.IsSuccess, result.Error);
        p.Deactivate(actor); Assert.True(await repo.Save(default));
        var invalid = await reader.Handle(new GetLabelDefaultQuery(LabelContext.Items), default);
        Assert.True(invalid.IsSuccess); Assert.False(invalid.Value!.IsValid); Assert.Equal(p.Id, invalid.Value.PaperFormatId);
        var missing = await writer.Handle(new SetLabelDefaultCommand(LabelContext.Central, id, Guid.NewGuid(), "PDF", 300, null), default);
        Assert.False(missing.IsSuccess);
    }
    [Fact]
    public async Task Snapshot_matches_model_and_paper_xmin_rejects_lost_updates()
    {
        Guid id;
        await using (var create = sp.CreateAsyncScope())
        {
            var db = create.ServiceProvider.GetRequiredService<ErpDbContext>();
            Assert.False(db.Database.HasPendingModelChanges());
            var p = LabelPaperFormat.Create(tenant, company, "Concurrent paper", true, 50, 30, 0, 0, 0, 0, 1, 1, 0, 0, actor);
            db.Add(p); await db.SaveChangesAsync(); id = p.Id;
        }
        await using var a = sp.CreateAsyncScope(); await using var b = sp.CreateAsyncScope();
        var ra = a.ServiceProvider.GetRequiredService<ILabelRepository>(); var rb = b.ServiceProvider.GetRequiredService<ILabelRepository>();
        var pa = (await ra.Paper(tenant, company, id, default))!; var pb = (await rb.Paper(tenant, company, id, default))!;
        pa.Deactivate(actor); Assert.True(await ra.Save(default));
        pb.Update("Obsolete", true, 50, 30, 0, 0, 0, 0, 1, 1, 0, 0, actor);
        Assert.False(await rb.Save(default));
    }
    private sealed class Fonts : ILabelFontCatalog { public IReadOnlyCollection<string> Families => []; }
    private sealed record Context(Guid TenantId, Guid CompanyId, Guid UserId) : IOperationalContext
    {
        public string Role => ""; public bool HasTenant => true; public bool HasCompany => true; public bool IsAuthenticated => true;
    }
}
