using ERP.Domain.Modules.InitialLoad.Enums;
using ERP.Domain.Modules.Items.Entities;
using ERP.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.Infrastructure.Tests.InitialLoad;

/// <summary>Lotes de más de una página (200 filas): el ChangeTracker se limpia entre páginas de la misma transacción.</summary>
public sealed partial class ConfirmItemsAtomicPostgreSqlTests
{
    private const int RowsPerPage = 200;

    /// <summary>Página 1 crea "Van Camps"; la fila de la página 2 usa <paramref name="lastName"/>.</summary>
    private Task<Guid> TwoPageBatchAsync(string lastName) =>
        UploadedBatchAsync(Enumerable.Range(1, RowsPerPage).Select(i => ("PAGE-" + i, "Van Camps", "Van Camps"))
            .Append(("LAST", lastName, lastName)).ToArray());

    [Fact]
    public async Task Multipagina_conserva_catalogos_auditoria_estado_y_aislamiento()
    {
        var other = await UploadedBatchAsync(("OTHER", "Van Camp's", "Van Camp's"));
        await ValidateAsync(other);
        (await ConfirmAsync(other)).IsSuccess.Should().BeTrue();
        var (otherTenant, otherCompany) = (_tenant, _company);
        await InitializeAsync(); // segundo tenant y empresa
        _createdDuringConfirmation = 0;
        var batch = await TwoPageBatchAsync("Van Camp's");
        (await ValidateAsync(batch)).Value!.IssueRows.Should().Be(0);

        var result = await ConfirmAsync(batch);

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.ImportedRows.Should().Be(RowsPerPage + 1);
        (await ConfirmAsync(batch)).Value.Should().Be(result.Value, "el reintento es idempotente");
        _createdDuringConfirmation.Should().Be(RowsPerPage + 1);
        await using (var scope = _services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
            var items = await db.Items.ToListAsync();
            items.Should().HaveCount(RowsPerPage + 1).And.OnlyContain(i => i.CompanyId == _company);
            var brands = await db.Set<Brand>().Where(b => b.Id != _brand).ToListAsync();
            brands.Select(b => (b.Name, b.Code)).Should().BeEquivalentTo(
                [("Van Camps", "VANCAMPS"), ("Van Camp's", "VANCAMPS-2")]);
            (await db.Set<ItemCategoryNode>().Where(c => c.Id != _category).Select(c => c.Code).ToListAsync())
                .Should().BeEquivalentTo("VANCAMPS", "VANCAMPS-2");
            items.Single(i => i.Code.SKU == "LAST").BrandId.Should().Be(brands.Single(b => b.Code == "VANCAMPS-2").Id);

            var audits = await db.Set<ItemAudit>().ToListAsync();
            audits.Should().OnlyContain(a => a.UserId == _user && a.TenantId == _tenant);
            audits.Select(a => a.EntityId).Should().BeEquivalentTo(items.Select(i => i.Id), "una auditoría por ítem");

            var rows = await db.ImportBatchRows.Where(r => r.ImportBatchId == batch).ToListAsync();
            rows.Should().OnlyContain(r => r.IsImported && r.UpdatedBy == _user);
            rows.Select(r => r.CreatedBusinessPartnerId!.Value).Should().BeEquivalentTo(items.Select(i => i.Id));
            var persisted = await db.ImportBatches.SingleAsync(b => b.Id == batch);
            persisted.Status.Should().Be(ImportStatus.Completed);
            persisted.ImportedRows.Should().Be(RowsPerPage + 1);
            persisted.ConfirmedAt.Should().NotBeNull();
            persisted.UpdatedBy.Should().Be(_user);
        }

        (_tenant, _company) = (otherTenant, otherCompany);
        await using var otherScope = _services.CreateAsyncScope();
        var otherDb = otherScope.ServiceProvider.GetRequiredService<ErpDbContext>();
        (await otherDb.Items.CountAsync()).Should().Be(1);
        (await otherDb.Set<Brand>().SingleAsync(b => b.Name == "Van Camp's")).Code.Should().Be("VANCAMPS");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Fallo_o_cancelacion_en_segunda_pagina_revierte_la_primera_y_permite_reintentar(bool cancellation)
    {
        var batch = await TwoPageBatchAsync("Van Camp's");
        (await ValidateAsync(batch)).Value!.IssueRows.Should().Be(0);
        (_failureSku, _cancel) = ("LAST", cancellation);

        // Misma request y mismo procesador: el índice de la fase revertida no debe sobrevivir.
        await using (var request = _services.CreateAsyncScope())
        {
            var mediator = request.ServiceProvider.GetRequiredService<MediatR.IMediator>();
            var command = new ERP.Application.Modules.InitialLoad.UseCases.ConfirmImportBatch.ConfirmImportBatchCommand(batch);
            _outboxBaseline = await request.ServiceProvider.GetRequiredService<ErpDbContext>().OutboxMessages.CountAsync();
            if (cancellation)
                await FluentActions.Awaiting(() => mediator.Send(command)).Should().ThrowAsync<OperationCanceledException>();
            else
                (await mediator.Send(command)).IsSuccess.Should().BeFalse();
            _createdDuringConfirmation.Should().Be(RowsPerPage);
            await AssertRolledBackAsync(batch);

            (_failureSku, _cancel) = (null, false);
            var retry = await mediator.Send(command);
            retry.IsSuccess.Should().BeTrue(retry.Error);
            retry.Value!.ImportedRows.Should().Be(RowsPerPage + 1);
        }
        await using var scope = _services.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<ErpDbContext>().Items.CountAsync()).Should().Be(RowsPerPage + 1);
    }
}
