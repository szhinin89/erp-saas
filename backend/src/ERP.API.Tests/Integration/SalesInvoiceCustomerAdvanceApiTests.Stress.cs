#if ERP_SALES_STRESS
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using ERP.Domain.Modules.Finance.Enums;
using ERP.Domain.Modules.Inventory.Enums;
using ERP.Domain.Modules.Inventory.Interfaces;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.ValueObjects;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ERP.API.Tests.Integration;

/// <summary>
/// SALES-CONCURRENCY-STRESS-01 — capacidad de facturación concurrente e integridad transaccional bajo
/// carga creciente: flujo HTTP real, motor de facturación real, PostgreSQL real (Testcontainers) y
/// punto de emisión físico. Manual y fuera del CI ordinario: solo compila con la constante
/// <c>ERP_SALES_STRESS</c> (sin ella el CI no la descubre). Ejecución:
/// <c>dotnet test ERP.API.Tests -c Stress -p:Optimize=true -p:DefineConstants=ERP_SALES_STRESS --filter "FullyQualifiedName~Stress_A"</c>.
/// Escenario libre: <c>Stress_Custom</c> con ERP_STRESS_USERS, ERP_STRESS_INVOICES, ERP_STRESS_SHARED_POINT.
/// Resultados: ERP_STRESS_REPORT (por defecto %TEMP%/erp-sales-stress.md).
/// </summary>
public sealed partial class SalesInvoiceCustomerAdvanceApiTests
{
    private const decimal StressUnitPrice = 174m;
    private const decimal StressAdvanceAmount = 50m;
    private const int StressStockMargin = 100;
    private static readonly TimeSpan StressTimeout = TimeSpan.FromMinutes(30);

    [Fact] public Task Stress_A_Estabilidad() => RunStressAsync("A", 4, 40, sharedPoint: true);
    [Fact] public Task Stress_B_Carga_comercial() => RunStressAsync("B", 8, 200, sharedPoint: true);
    [Fact] public Task Stress_B_Puntos_independientes() => RunStressAsync("B-indep", 8, 200, sharedPoint: false);
    [Fact] public Task Stress_C_Hora_pico() => RunStressAsync("C", 16, 500, sharedPoint: true);
    [Fact] public Task Stress_D_Estres() => RunStressAsync("D", 32, 1000, sharedPoint: true);
    [Fact] public Task Stress_E_Inventario_compartido() => RunStressAsync("E", 16, 500, sharedPoint: true, sharedItem: true);
    [Fact] public Task Stress_F_Puntos_independientes() => RunStressAsync("F", 32, 1000, sharedPoint: false);

    [Fact]
    public Task Stress_Custom() => RunStressAsync("Custom",
        int.Parse(Environment.GetEnvironmentVariable("ERP_STRESS_USERS") ?? "4", CultureInfo.InvariantCulture),
        int.Parse(Environment.GetEnvironmentVariable("ERP_STRESS_INVOICES") ?? "40", CultureInfo.InvariantCulture),
        Environment.GetEnvironmentVariable("ERP_STRESS_SHARED_POINT") != "false");

    /// <summary>Mezcla por posición: 0-5 contado, 6-7 anticipo parcial + contado, 8 CxC, 9 anticipo + contado + CxC.</summary>
    private enum StressKind { Cash, AdvanceCash, Credit, AdvanceCashCredit }

    private sealed record StressSeller(Guid User, Guid EmissionPoint, Guid Session, Guid Item, int Initial, HttpClient Client);

    private sealed record StressPlan(StressSeller Seller, StressKind Kind, Guid Invoice, Guid? Advance, decimal Applied, decimal Cash, decimal Credit);

    private sealed record StressSample(StressPlan Plan, HttpStatusCode Status, string Code, string Number, double Ms, string Body);

    private async Task RunStressAsync(string scenario, int users, int invoices, bool sharedPoint, bool sharedItem = false)
    {
        var total = Total(StressUnitPrice);
        // Calentamiento fuera de la medición y del escenario (punto y datos propios del fixture).
        await StartAsync();
        (await AuthorizeAsync(await CreateDraftAsync(20m, [], Total(20m), 0m))).Status.Should().Be(HttpStatusCode.OK);
        var prep = Stopwatch.StartNew();
        var shared = sharedPoint ? await CreateEmissionPointAsync(nextSequential: 1) : Guid.Empty;
        // Producto y bodega comunes a todos los facturadores (E) o uno propio por facturador.
        var commonItem = sharedItem ? await CreateStressItemAsync(invoices + StressStockMargin) : Guid.Empty;
        await using var host = ConcurrentHost(new InjectedConfirmationFault(Guid.Empty));
        var sellers = new List<StressSeller>();
        var drafts = new List<(StressSeller Seller, StressKind Kind, Guid? Advance, decimal Applied, decimal Cash, decimal Credit)>();
        for (var u = 0; u < users; u++)
        {
            var count = invoices / users + (u < invoices % users ? 1 : 0);
            var point = sharedPoint ? shared : await CreateEmissionPointAsync(nextSequential: 1);
            await StartOnEmissionPointAsync(point);
            var session = await QueryAsync(db => db.CashSessions.IgnoreQueryFilters()
                .Where(s => s.UserId == _user && s.Status == ERP.Domain.Modules.Caja.Enums.CashSessionStatus.Open)
                .Select(s => s.Id).SingleAsync());
            var seller = sharedItem
                ? new StressSeller(_user, point, session, commonItem, invoices + StressStockMargin, SellerClient(host, _user))
                : new StressSeller(_user, point, session, await CreateStressItemAsync(count + StressStockMargin),
                    count + StressStockMargin, SellerClient(host, _user));
            sellers.Add(seller);
            for (var i = 0; i < count; i++)
            {
                var kind = (i % 10) switch { <= 5 => StressKind.Cash, <= 7 => StressKind.AdvanceCash, 8 => StressKind.Credit, _ => StressKind.AdvanceCashCredit };
                Guid? advance = kind is StressKind.AdvanceCash or StressKind.AdvanceCashCredit ? await CreateAdvanceAsync(StressAdvanceAmount) : null;
                drafts.Add(kind switch
                {
                    StressKind.Cash => (seller, kind, advance, 0m, total, 0m),
                    StressKind.AdvanceCash => (seller, kind, advance, 20m, total - 20m, 0m),
                    StressKind.Credit => (seller, kind, advance, 0m, 0m, total),
                    _ => (seller, kind, advance, StressAdvanceAmount, 30m, total - StressAdvanceAmount - 30m),
                });
            }
        }
        // Borradores en paralelo por vendedor (consecutivos dentro de cada uno).
        var plans = new ConcurrentBag<StressPlan>();
        await Task.WhenAll(drafts.GroupBy(d => d.Seller).Select(async g =>
        {
            foreach (var d in g)
            {
                var applications = d.Advance is { } a ? new object[] { new { customerAdvanceId = a, amount = d.Applied } } : [];
                var response = await ReadAsync(await d.Seller.Client.PostAsJsonAsync("/api/v1/sales",
                    StressDraft(d.Seller.Item, applications, d.Cash, d.Credit)));
                response.Status.Should().Be(HttpStatusCode.Created, response.Body);
                plans.Add(new(d.Seller, d.Kind, response.Data.GetProperty("id").GetGuid(), d.Advance, d.Applied, d.Cash, d.Credit));
            }
        })).WaitAsync(StressTimeout);
        prep.Stop();

        // Confirmación: todos los vendedores arrancan a la vez y confirman consecutivamente sus facturas.
        var connectionString = await ConnectionStringAsync();
        var before = await PgCountersAsync(connectionString);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var byUser = plans.GroupBy(p => p.Seller.User).ToList();
        var runs = byUser.Select(async g =>
        {
            await gate.Task;
            var samples = new List<StressSample>();
            foreach (var plan in g)
            {
                var sw = Stopwatch.StartNew();
                var r = await AuthorizeOnAsync(plan.Seller.Client, plan.Invoice);
                sw.Stop();
                var number = r.Status == HttpStatusCode.OK ? r.Data.GetProperty("invoiceNumber").GetString() ?? "" : "";
                samples.Add(new(plan, r.Status, r.Code, number, sw.Elapsed.TotalMilliseconds, r.Status == HttpStatusCode.OK ? "" : r.Body));
            }
            return samples;
        }).ToList();
        await using var sampler = new StressLockSampler(connectionString);
        var confirm = Stopwatch.StartNew();
        gate.SetResult();
        var results = (await Task.WhenAll(runs).WaitAsync(StressTimeout)).SelectMany(s => s).ToList();
        confirm.Stop();
        await sampler.StopAsync();
        var after = await PgCountersAsync(connectionString);

        var validation = Stopwatch.StartNew();
        var defects = await ReconcileStressAsync(plans.ToList(), sellers, sharedPoint ? [shared] : sellers.Select(s => s.EmissionPoint).ToList(), total);
        validation.Stop();

        var errors = results.Where(r => r.Status != HttpStatusCode.OK).ToList();
        var lat = results.Select(r => r.Ms).Order().ToArray();
        var report = new StringBuilder()
            .Append(CultureInfo.InvariantCulture, $"| {scenario} | {users} | {invoices} | {(sharedPoint ? "compartido" : "independiente")}/{(sharedItem ? "producto común" : "producto propio")} ")
            .Append(CultureInfo.InvariantCulture, $"| {prep.Elapsed.TotalSeconds:F1} | {confirm.Elapsed.TotalSeconds:F2} | {invoices / confirm.Elapsed.TotalSeconds:F1} ")
            .Append(CultureInfo.InvariantCulture, $"| {Pct(lat, 50):F0} | {Pct(lat, 95):F0} | {Pct(lat, 99):F0} | {lat.LastOrDefault():F0} ")
            .Append(CultureInfo.InvariantCulture, $"| {errors.Count} | {after.Deadlocks - before.Deadlocks} | {after.Rollbacks - before.Rollbacks} ")
            .Append(CultureInfo.InvariantCulture, $"| {sampler.Summary()} | {validation.Elapsed.TotalSeconds:F1} | {(defects.Count == 0 ? "OK" : $"FALLA ({defects.Count})")} |")
            .AppendLine();
        foreach (var e in errors.GroupBy(e => $"{(int)e.Status} {e.Code}").Take(5))
            report.AppendLine(CultureInfo.InvariantCulture, $"  - error {e.Key} x{e.Count()}: {Truncate(e.First().Body)}");
        foreach (var d in defects.Take(20))
            report.AppendLine(CultureInfo.InvariantCulture, $"  - defecto: {d}");
        var path = Environment.GetEnvironmentVariable("ERP_STRESS_REPORT") ?? Path.Combine(Path.GetTempPath(), "erp-sales-stress.md");
        await File.AppendAllTextAsync(path, report.ToString());

        defects.Should().BeEmpty(report.ToString());
        errors.Should().BeEmpty(report.ToString());
        (after.Deadlocks - before.Deadlocks).Should().Be(0, report.ToString());
    }

    private object StressDraft(Guid itemId, object[] applications, decimal cash, decimal credit)
    {
        var payments = new List<object>();
        if (cash > 0) payments.Add(new { paymentMethodId = _f.PaymentMethodId, amount = cash });
        if (credit > 0) payments.Add(new { paymentMethodId = _f.CreditPaymentMethodId, amount = credit });
        return new
        {
            customerId = _f.CustomerId,
            issueDate = Today.AddDays(-1),
            paymentTermId = credit > 0 ? _f.CreditPaymentTermId : _f.CashPaymentTermId,
            lines = new[] { new { itemId, description = "Producto estrés", quantity = 1m, unitPrice = StressUnitPrice, vatCode = _f.VatCode, warehouseId = _f.WarehouseId } },
            payments,
            advanceApplications = applications,
        };
    }

    /// <summary>Ítem propio del vendedor con existencias iniciales (mismo alta que el fixture).</summary>
    private async Task<Guid> CreateStressItemAsync(int stock)
    {
        using var scope = _f.CreateDbScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var itemTypeId = await db.Set<ItemTypeDefinition>().IgnoreQueryFilters()
            .Where(t => t.TenantId == _f.TenantId && t.CompanyId == _f.CompanyId && t.Code == "MERCH").Select(t => t.Id).SingleAsync();
        var item = Item.Create(_f.TenantId, sku: $"STR-{Guid.NewGuid():N}"[..12], shortName: "Producto estrés",
            description: "Producto estrés", itemTypeId: itemTypeId, defaultUomCode: "UNIT",
            taxConfig: ItemTaxConfig.Create(saleVatCode: _f.VatCode, purchaseVatCode: null),
            saleConfig: ItemSaleConfig.Create(isForSale: true),
            stockConfig: ItemStockConfig.Create(stockControlEnabled: true),
            createdBy: _user, companyId: _f.CompanyId);
        db.Set<Item>().Add(item);
        await db.SaveChangesAsync();
        var stockRepo = scope.ServiceProvider.GetRequiredService<IStockRepository>();
        await stockRepo.AppendMovementAsync(_f.TenantId, _f.CompanyId, item.Id, _f.WarehouseId,
            StockMovementType.PurchaseEntry, stock, "UNIT", Today.AddDays(-2), "STOCK-ESTRES", null, null, _user, unitCost: 1m);
        await stockRepo.SaveChangesWithSequenceRetryAsync();
        return item.Id;
    }

    /// <summary>Conciliación exacta de secuenciales, inventario, caja, anticipos, CxC y obligaciones contables.</summary>
    private async Task<List<string>> ReconcileStressAsync(List<StressPlan> plans, List<StressSeller> sellers, List<Guid> points, decimal total)
    {
        var defects = new List<string>();
        var ids = plans.Select(p => p.Invoice).ToList();
        var byId = plans.ToDictionary(p => p.Invoice);
        using var scope = _f.CreateDbScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();

        var invoices = await db.SalesInvoices.IgnoreQueryFilters().AsNoTracking().Where(i => ids.Contains(i.Id))
            .Select(i => new { i.Id, i.Status, i.InvoiceNumber, i.EmissionPointId, i.CashSessionId, i.AuthorizedGrandTotal }).ToListAsync();
        if (invoices.Count(i => i.Status == SalesInvoiceStatus.Authorized) != plans.Count)
            defects.Add($"autorizadas {invoices.Count(i => i.Status == SalesInvoiceStatus.Authorized)} de {plans.Count}");
        defects.AddRange(invoices.Where(i => i.AuthorizedGrandTotal != total).Select(i => $"total {i.AuthorizedGrandTotal} en {i.Id}"));
        defects.AddRange(invoices.Where(i => i.CashSessionId != byId[i.Id].Seller.Session).Select(i => $"sesión ajena en {i.Id}"));
        if (invoices.Select(i => i.InvoiceNumber).Distinct().Count() != invoices.Count)
            defects.Add("números de factura duplicados");
        foreach (var point in points)
        {
            var seqs = invoices.Where(i => i.EmissionPointId == point && i.Status == SalesInvoiceStatus.Authorized)
                .Select(i => int.Parse(i.InvoiceNumber.Split('-')[^1], CultureInfo.InvariantCulture)).Order().ToList();
            var expected = plans.Count(p => p.Seller.EmissionPoint == point);
            if (!seqs.SequenceEqual(Enumerable.Range(1, expected)))
                defects.Add($"secuenciales del punto {point} no son 1..{expected} (hay {seqs.Count}, distintos {seqs.Distinct().Count()})");
            var next = await db.DocumentSequences.IgnoreQueryFilters()
                .Where(s => s.EmissionPointId == point && s.DocTypeCode == "01").Select(s => s.CurrentSeq).SingleAsync();
            if (next != expected + 1) defects.Add($"siguiente secuencial del punto {point} = {next}, esperado {expected + 1}");
        }

        // Inventario: un egreso por factura y saldo exacto por ítem.
        var movements = await db.StockMovements.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.SourceDocId != null && ids.Contains(m.SourceDocId.Value))
            .Select(m => new { Invoice = m.SourceDocId!.Value, m.ProductId, m.MovementType, m.Quantity }).ToListAsync();
        defects.AddRange(ids.Where(id => movements.Count(m => m.Invoice == id) != 1).Select(id => $"movimientos de stock != 1 en {id}"));
        defects.AddRange(movements.Where(m => m.MovementType != StockMovementType.SaleExit || Math.Abs(m.Quantity) != 1m || m.ProductId != byId[m.Invoice].Seller.Item)
            .Select(m => $"movimiento de stock inesperado en {m.Invoice}"));
        foreach (var group in sellers.GroupBy(s => s.Item))
        {
            var item = group.Key;
            var initial = group.First().Initial;
            var sold = plans.Count(p => p.Seller.Item == item);
            var current = await db.CurrentStocks.IgnoreQueryFilters().AsNoTracking()
                .Where(c => c.ProductId == item && c.WarehouseId == _f.WarehouseId)
                .Select(c => new { c.Quantity, c.TotalStockValue }).SingleAsync();
            if (current.Quantity != initial - sold) defects.Add($"existencia {current.Quantity} del ítem {item}, esperado {initial - sold}");
            // Valoración: costo unitario único de 1, el valor del stock es la cantidad.
            if (current.TotalStockValue != initial - sold) defects.Add($"valor de stock {current.TotalStockValue} del ítem {item}, esperado {initial - sold}");

            // Kardex: cadena continua por secuencia (sin actualizaciones perdidas) y costo corrido estable.
            var kardex = await db.StockMovements.IgnoreQueryFilters().AsNoTracking()
                .Where(m => m.ProductId == item && m.WarehouseId == _f.WarehouseId).OrderBy(m => m.SequenceNumber)
                .Select(m => new { m.SequenceNumber, m.MovementType, m.Quantity, m.PreviousQuantity, m.ResultQuantity, m.TotalCost, m.RunningAverageCost, m.RunningStockValue })
                .ToListAsync();
            if (kardex.Count != sold + 1) defects.Add($"movimientos del ítem {item} = {kardex.Count}, esperado {sold + 1}");
            if (kardex.Select(m => m.SequenceNumber).Distinct().Count() != kardex.Count) defects.Add($"secuencias de Kardex duplicadas en {item}");
            var previous = 0m;
            foreach (var m in kardex)
            {
                if (m.PreviousQuantity != previous || m.ResultQuantity != m.PreviousQuantity + m.Quantity)
                    defects.Add($"cadena de Kardex rota en {item} sec {m.SequenceNumber}: previo {m.PreviousQuantity}, esperado {previous}");
                if (m.RunningAverageCost != 1m || m.RunningStockValue != m.ResultQuantity
                    || (m.MovementType == StockMovementType.SaleExit && m.TotalCost != 1m))
                    defects.Add($"valoración inesperada en {item} sec {m.SequenceNumber}");
                previous = m.ResultQuantity;
            }
            if (previous != current.Quantity) defects.Add($"Kardex cierra en {previous} y la existencia es {current.Quantity} en {item}");
        }
        // Costo de venta: una proyección por egreso, resuelta al costo 1 y sin cantidad pendiente.
        var costs = await db.Set<ERP.Domain.Modules.Inventory.Entities.SaleCostObligation>().IgnoreQueryFilters()
            .Where(o => ids.Contains(o.InvoiceId))
            .Select(o => new { o.InvoiceId, o.PendingQuantity, o.ResolvedQuantity, o.ResolvedCost, o.ProvisionalUnitCost }).ToListAsync();
        if (costs.Count != ids.Count || costs.Select(o => o.InvoiceId).Distinct().Count() != ids.Count
            || costs.Any(o => o.PendingQuantity != 0m || o.ResolvedQuantity != 1m || o.ResolvedCost != 1m || o.ProvisionalUnitCost != 1m))
            defects.Add($"costos de venta: {costs.Count} proyecciones, {costs.Count(o => o.PendingQuantity != 0m || o.ResolvedCost != 1m)} inconsistentes");

        // Caja: un ingreso por el cobro real, en la sesión del vendedor; el anticipo no mueve caja.
        var cash = await db.CashMovements.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.ReferenceId != null && ids.Contains(m.ReferenceId.Value))
            .Select(m => new { Invoice = m.ReferenceId!.Value, m.CashSessionId, m.Amount }).ToListAsync();
        foreach (var plan in plans)
        {
            var own = cash.Where(m => m.Invoice == plan.Invoice).ToList();
            if (own.Sum(m => m.Amount) != plan.Cash || own.Count != (plan.Cash > 0 ? 1 : 0) || own.Any(m => m.CashSessionId != plan.Seller.Session))
                defects.Add($"caja {own.Sum(m => m.Amount)} ({own.Count} mov.) en {plan.Invoice}, esperado {plan.Cash}");
        }

        // CxC: solo la deuda comercial real.
        var receivables = await db.SalesReceivables.IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.InvoiceId != null && ids.Contains(r.InvoiceId.Value))
            .Select(r => new { Invoice = r.InvoiceId!.Value, r.OriginalAmount }).ToListAsync();
        foreach (var plan in plans)
        {
            var own = receivables.Where(r => r.Invoice == plan.Invoice).ToList();
            if (own.Count != (plan.Credit > 0 ? 1 : 0) || own.Sum(r => r.OriginalAmount) != plan.Credit)
                defects.Add($"CxC {own.Sum(r => r.OriginalAmount)} ({own.Count}) en {plan.Invoice}, esperado {plan.Credit}");
        }

        // Anticipos: una aplicación por factura y saldo exacto.
        var advanceIds = plans.Where(p => p.Advance != null).Select(p => p.Advance!.Value).ToList();
        var applications = await db.CustomerAdvanceMovements.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.SalesInvoiceId != null && ids.Contains(m.SalesInvoiceId.Value))
            .Select(m => new { Invoice = m.SalesInvoiceId!.Value, m.CustomerAdvanceId, m.MovementType, m.Amount }).ToListAsync();
        var available = await db.CustomerAdvances.IgnoreQueryFilters().Where(a => advanceIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, a => a.AvailableAmount);
        foreach (var plan in plans)
        {
            var own = applications.Where(m => m.Invoice == plan.Invoice).ToList();
            var ok = plan.Advance is { } advance
                ? own.Count == 1 && own[0].CustomerAdvanceId == advance && own[0].MovementType == CustomerAdvanceMovementType.InvoiceApplication
                    && own[0].Amount == plan.Applied && available[advance] == StressAdvanceAmount - plan.Applied
                : own.Count == 0;
            if (!ok) defects.Add($"anticipo inconsistente en {plan.Invoice}");
        }

        // Obligación contable única por factura y ningún documento electrónico (emisión física).
        var postings = await db.AccountingPostings.IgnoreQueryFilters()
            .Where(p => ids.Contains(p.SourceEventId) && p.FactType == "InvoiceIssued")
            .GroupBy(p => p.SourceEventId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync();
        if (postings.Count != ids.Count || postings.Any(p => p.Count != 1))
            defects.Add($"obligaciones InvoiceIssued: {postings.Count} facturas con obligación, {postings.Count(p => p.Count > 1)} duplicadas");
        if (await db.ElectronicDocuments.IgnoreQueryFilters().AnyAsync(d => d.SourceModule == "Sales" && ids.Contains(d.SourceEntityId)))
            defects.Add("documentos electrónicos en emisión física");
        return defects;
    }

    private static double Pct(double[] sorted, int p) =>
        sorted.Length == 0 ? 0 : sorted[Math.Clamp((int)Math.Ceiling(p / 100d * sorted.Length) - 1, 0, sorted.Length - 1)];

    private static string Truncate(string body) => body.Length <= 300 ? body : body[..300];

    private static async Task<(long Deadlocks, long Rollbacks)> PgCountersAsync(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT deadlocks, xact_rollback FROM pg_stat_database WHERE datname = current_database()", connection);
        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();
        return (reader.GetInt64(0), reader.GetInt64(1));
    }

    /// <summary>Muestrea pg_stat_activity: sesiones esperando un lock (por tipo), máximo simultáneo y tiempo estimado de espera.</summary>
    private sealed class StressLockSampler : IAsyncDisposable
    {
        private const int IntervalMs = 20;
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _loop;
        private readonly Dictionary<string, long> _byEvent = [];
        private long _samples, _withWaiters, _waiterSamples, _max;

        public StressLockSampler(string connectionString) => _loop = Task.Run(() => LoopAsync(connectionString));

        private async Task LoopAsync(string connectionString)
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync();
            while (!_stop.IsCancellationRequested)
            {
                await using (var command = new NpgsqlCommand(
                    "SELECT wait_event, count(*) FROM pg_stat_activity WHERE datname = current_database() "
                        + "AND wait_event_type = 'Lock' GROUP BY wait_event", connection))
                await using (var reader = await command.ExecuteReaderAsync())
                {
                    long waiting = 0;
                    while (await reader.ReadAsync())
                    {
                        var n = reader.GetInt64(1);
                        waiting += n;
                        _byEvent[reader.GetString(0)] = _byEvent.GetValueOrDefault(reader.GetString(0)) + n;
                    }
                    _samples++;
                    _waiterSamples += waiting;
                    if (waiting > 0) _withWaiters++;
                    _max = Math.Max(_max, waiting);
                }
                try { await Task.Delay(IntervalMs, _stop.Token); } catch (OperationCanceledException) { }
            }
        }

        public async Task StopAsync()
        {
            await _stop.CancelAsync();
            await _loop;
        }

        public string Summary() => string.Create(CultureInfo.InvariantCulture,
            $"{(_samples == 0 ? 0 : 100d * _withWaiters / _samples):F0}% muestras, máx {_max}, ~{_waiterSamples * IntervalMs / 1000d:F1} s·sesión [{string.Join(", ", _byEvent.OrderByDescending(e => e.Value).Select(e => string.Create(CultureInfo.InvariantCulture, $"{e.Key} {e.Value * IntervalMs / 1000d:F1}s")))}]");

        public async ValueTask DisposeAsync()
        {
            if (!_stop.IsCancellationRequested) await StopAsync();
            _stop.Dispose();
        }
    }
}
#endif
