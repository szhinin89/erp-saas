using System.Net;
using System.Net.Http.Headers;
using ERP.API.Tests.Support;
using ERP.Application.Common;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Company.Enums;
using ERP.Domain.Modules.Finance.Enums;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.Events;
using ERP.Infrastructure.Persistence;
using ERP.Infrastructure.Services;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace ERP.API.Tests.Integration;

/// <summary>
/// B04 — confirmación concurrente de cuatro facturas del mismo punto de emisión por el flujo HTTP
/// real (una petición = un scope y un DbContext), PostgreSQL real y el repositorio real de
/// secuenciales. Host derivado solo de prueba: usuario resuelto del JWT de cada petición y un fallo
/// inyectado desde la infraestructura de pruebas tras capturar el secuencial y antes del commit.
/// </summary>
public sealed partial class SalesInvoiceCustomerAdvanceApiTests
{
    private static readonly TimeSpan ConcurrencyTimeout = TimeSpan.FromSeconds(60);

    private sealed record Sale(Guid User, Guid Invoice, Guid? Advance);

    [Fact]
    public async Task B04_Cuatro_confirmaciones_concurrentes_del_mismo_punto_obtienen_151_a_154()
    {
        var emissionPoint = await CreateEmissionPointAsync(nextSequential: 151);
        var sales = new List<Sale>();
        for (var i = 0; i < 4; i++)
        {
            await StartOnEmissionPointAsync(emissionPoint);
            sales.Add(new(_user, await CreateDraftAsync(20m, [], Total(20m), 0m), null));
        }
        await using var host = ConcurrentHost(new InjectedConfirmationFault(Guid.Empty));
        var clients = sales.Select(s => SellerClient(host, s.User)).ToList();

        var results = await Task.WhenAll(sales.Select((s, i) => AuthorizeOnAsync(clients[i], s.Invoice)))
            .WaitAsync(ConcurrencyTimeout);

        results.Should().OnlyContain(r => r.Status == HttpStatusCode.OK, Bodies(results));
        results.Select(Sequential).Should().BeEquivalentTo([151, 152, 153, 154]);
        (await QueryAsync(db => db.SalesInvoices.IgnoreQueryFilters().CountAsync(i =>
            sales.Select(s => s.Invoice).Contains(i.Id) && i.Status == SalesInvoiceStatus.Authorized))).Should().Be(4);
        (await NextSequentialAsync(emissionPoint)).Should().Be(155, "el siguiente secuencial es 155");
    }

    [Fact]
    public async Task B04_Fallo_concurrente_tras_capturar_el_secuencial_revierte_todo_y_el_reintento_obtiene_154()
    {
        var emissionPoint = await CreateEmissionPointAsync(nextSequential: 151);
        var sales = new List<Sale>();
        for (var i = 0; i < 4; i++)
        {
            await StartOnEmissionPointAsync(emissionPoint);
            var advance = await CreateAdvanceAsync(50m);
            // Anticipo + cobro real + deuda comercial (CxC) + egreso de inventario.
            sales.Add(new(_user, await CreateDraftAsync(174m, [(advance, 50m)], 30m, Total(174m) - 80m), advance));
        }
        var victim = sales[0];
        var fault = new InjectedConfirmationFault(victim.Invoice);
        await using var host = ConcurrentHost(fault);
        var clients = sales.Select(s => SellerClient(host, s.User)).ToList();

        // La víctima captura el 151 y queda retenida dentro de su transacción (lock del secuencial
        // tomado); las otras tres confirman y quedan esperando ese lock; entonces la víctima falla.
        var failing = AuthorizeOnAsync(clients[0], victim.Invoice);
        await fault.Captured.Task.WaitAsync(ConcurrencyTimeout);
        var others = sales.Skip(1).Select((s, i) => AuthorizeOnAsync(clients[i + 1], s.Invoice)).ToArray();
        await WaitForSequenceLockWaitersAsync(3);
        fault.Release();

        var failed = await failing.WaitAsync(ConcurrencyTimeout);
        var confirmed = await Task.WhenAll(others).WaitAsync(ConcurrencyTimeout);

        failed.Status.Should().NotBe(HttpStatusCode.OK, failed.Body);
        failed.Body.Should().NotContainAny("40P01", "deadlock");
        confirmed.Should().OnlyContain(r => r.Status == HttpStatusCode.OK, Bodies(confirmed));
        confirmed.Select(Sequential).Should().BeEquivalentTo([151, 152, 153]);
        (await NextSequentialAsync(emissionPoint)).Should().Be(154);

        // Rollback íntegro de la víctima.
        (await QueryAsync(db => db.SalesInvoices.IgnoreQueryFilters().Where(i => i.Id == victim.Invoice)
            .Select(i => i.Status).SingleAsync())).Should().Be(SalesInvoiceStatus.Draft);
        var ledger = await LedgerAsync(victim.Advance!.Value);
        ledger.Available.Should().Be(50m);
        ledger.Movements.Should().ContainSingle("el consumo del anticipo se revirtió");
        (await EffectsAsync(victim.Invoice)).Should().Be(new InvoiceEffects(0, 0, 0, 0, 0, 0));

        // Reintento de la factura fallida.
        var retry = await AuthorizeOnAsync(clients[0], victim.Invoice).WaitAsync(ConcurrencyTimeout);
        retry.Status.Should().Be(HttpStatusCode.OK, retry.Body);
        Sequential(retry).Should().Be(154);
        (await NextSequentialAsync(emissionPoint)).Should().Be(155, "el siguiente secuencial es 155");
        (await LedgerAsync(victim.Advance!.Value)).Movements
            .Count(m => m.MovementType == CustomerAdvanceMovementType.InvoiceApplication).Should().Be(1);
        (await EffectsAsync(victim.Invoice)).Should().Be(new InvoiceEffects(1, 1, 1, 30m, 1, 0));

        // Sin duplicados ni efectos residuales en las cuatro.
        foreach (var sale in sales)
            (await EffectsAsync(sale.Invoice)).Should().Be(new InvoiceEffects(1, 1, 1, 30m, 1, 0), sale.Invoice.ToString());
        (await QueryAsync(db => db.SalesInvoices.IgnoreQueryFilters()
            .Where(i => sales.Select(s => s.Invoice).Contains(i.Id) && i.Status == SalesInvoiceStatus.Authorized)
            .Select(i => i.InvoiceNumber).Distinct().CountAsync())).Should().Be(4);
    }

    // ── Soporte ─────────────────────────────────────────────────────────

    /// <summary>Movimientos de inventario, CxC, obligación contable, caja, aplicaciones de anticipo y documentos electrónicos.</summary>
    private sealed record InvoiceEffects(int Stock, int Receivables, int InvoicePostings, decimal Cash, int AdvanceMovements, int ElectronicDocuments);

    private Task<InvoiceEffects> EffectsAsync(Guid invoiceId) =>
        QueryAsync(async db => new InvoiceEffects(
            await db.StockMovements.IgnoreQueryFilters().CountAsync(m => m.SourceDocId == invoiceId),
            await db.SalesReceivables.IgnoreQueryFilters().CountAsync(r => r.InvoiceId == invoiceId),
            await db.AccountingPostings.IgnoreQueryFilters().CountAsync(p => p.SourceEventId == invoiceId && p.FactType == "InvoiceIssued"),
            await db.CashMovements.IgnoreQueryFilters().Where(m => m.ReferenceId == invoiceId).SumAsync(m => (decimal?)m.Amount) ?? 0m,
            await db.CustomerAdvanceMovements.IgnoreQueryFilters().CountAsync(m => m.SalesInvoiceId == invoiceId),
            await db.ElectronicDocuments.IgnoreQueryFilters().CountAsync(d => d.SourceModule == "Sales" && d.SourceEntityId == invoiceId)));

    private static int Sequential(Response response) =>
        int.Parse(response.Data.GetProperty("invoiceNumber").GetString()!.Split('-')[^1]);

    /// <summary>Siguiente secuencial (current_seq) de la factura 01 del punto.</summary>
    private Task<int> NextSequentialAsync(Guid emissionPointId) =>
        QueryAsync(db => db.DocumentSequences.IgnoreQueryFilters()
            .Where(s => s.EmissionPointId == emissionPointId && s.DocTypeCode == "01")
            .Select(s => s.CurrentSeq).SingleAsync());

    private static int _emissionPointCode = 900;

    /// <summary>Punto de emisión propio del escenario (establecimiento del fixture) con su secuencia de factura configurada por dominio.</summary>
    private async Task<Guid> CreateEmissionPointAsync(int nextSequential)
    {
        using var scope = _f.CreateDbScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var establishmentId = await db.EmissionPoints.IgnoreQueryFilters()
            .Where(e => e.Id == _f.EmissionPointId).Select(e => e.EstablishmentId).SingleAsync();
        var emissionPoint = EmissionPoint.Create(_f.TenantId, _f.CompanyId, establishmentId,
            Interlocked.Increment(ref _emissionPointCode).ToString(), null, EmissionType.Physical, false, await _f.CreateUserWithBranchAccessAsync());
        db.EmissionPoints.Add(emissionPoint);
        var sequence = DocumentSequence.Create(_f.TenantId, _f.CompanyId, emissionPoint.Id, "01");
        sequence.ConfigureNextNumber(nextSequential);
        db.DocumentSequences.Add(sequence);
        await db.SaveChangesAsync();
        return emissionPoint.Id;
    }

    /// <summary>Como <see cref="StartAsync"/>, con la caja del vendedor asignada al punto del escenario.</summary>
    private async Task StartOnEmissionPointAsync(Guid emissionPointId)
    {
        _user = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(_user);
        _cashRegister = await _f.CreateCashRegisterAsync();
        await QueryAsync(async db =>
        {
            var register = await db.CashRegisters.IgnoreQueryFilters().SingleAsync(r => r.Id == _cashRegister);
            register.ChangeEmissionPoint(emissionPointId, _user);
            return await db.SaveChangesAsync();
        });
        var open = await PostAsync("/api/v1/cash-sessions/open", new { cashRegisterId = _cashRegister, openingAmount = 200m });
        open.Status.Should().Be(HttpStatusCode.Created, open.Body);
    }

    /// <summary>Host derivado: cada petición resuelve su usuario del JWT y el fallo inyectado observa la confirmación.</summary>
    private WebApplicationFactory<Program> ConcurrentHost(InjectedConfirmationFault fault) =>
        _f.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ICurrentUser>();
            services.AddScoped<ICurrentUser, CurrentUserService>();
            services.AddSingleton(fault);
            services.AddScoped<INotificationHandler<SalesInvoiceAuthorizedEvent>, InjectedConfirmationFaultHandler>();
        }));

    private HttpClient SellerClient(WebApplicationFactory<Program> host, Guid userId)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", TestJwtFactory.CreateSessionJwt(_f.TenantId, userId));
        client.DefaultRequestHeaders.Add("X-Branch-Id", _f.BranchId.ToString());
        return client;
    }

    private async Task<Response> AuthorizeOnAsync(HttpClient client, Guid invoiceId) =>
        await ReadAsync(await client.PostAsync($"/api/v1/sales/{invoiceId}/authorize", null));

    /// <summary>Espera, con límite, a que <paramref name="count"/> confirmaciones queden bloqueadas en el lock del secuencial.</summary>
    private async Task WaitForSequenceLockWaitersAsync(int count)
    {
        await using var connection = new NpgsqlConnection(await ConnectionStringAsync());
        await connection.OpenAsync();
        var deadline = DateTime.UtcNow + ConcurrencyTimeout;
        while (DateTime.UtcNow < deadline)
        {
            await using var command = new NpgsqlCommand(
                "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() "
                    + "AND wait_event_type = 'Lock' AND wait_event = 'advisory' AND query LIKE '%pg_advisory_xact_lock%'",
                connection);
            if ((long)(await command.ExecuteScalarAsync())! >= count)
                return;
            await Task.Delay(50);
        }
        throw new TimeoutException($"No quedaron {count} confirmaciones esperando el lock del secuencial.");
    }

    /// <summary>Fallo de prueba: retiene la confirmación objetivo (secuencial ya capturado) y la hace fallar antes del commit, una sola vez.</summary>
    private sealed class InjectedConfirmationFault(Guid invoiceId)
    {
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _fired;

        public TaskCompletionSource Captured { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Release() => _release.TrySetResult();

        public async Task OnAuthorizedAsync(Guid authorizedInvoiceId, CancellationToken ct)
        {
            if (authorizedInvoiceId != invoiceId || Interlocked.Exchange(ref _fired, 1) == 1)
                return;
            Captured.TrySetResult();
            await _release.Task.WaitAsync(ConcurrencyTimeout, ct);
            throw new InvalidOperationException("B04: fallo inyectado por la prueba antes del commit.");
        }
    }

    private sealed class InjectedConfirmationFaultHandler(InjectedConfirmationFault fault)
        : INotificationHandler<SalesInvoiceAuthorizedEvent>
    {
        public Task Handle(SalesInvoiceAuthorizedEvent notification, CancellationToken cancellationToken) =>
            fault.OnAuthorizedAsync(notification.InvoiceId, cancellationToken);
    }
}
