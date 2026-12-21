using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ERP.API.Tests.Support;
using ERP.Domain.Common;
using ERP.Domain.Modules.ElectronicDocuments.Entities;
using ERP.Domain.Modules.ElectronicDocuments.Enums;
using ERP.Domain.Modules.Finance.Entities;
using ERP.Domain.Modules.Finance.Enums;
using ERP.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ERP.API.Tests.Integration;

/// <summary>
/// SALES-RETURN-CUSTOMER-ADVANCE-01 B02 — anticipo originado por una devolución de venta sobre el
/// flujo oficial (factura a crédito y devolución autorizadas) con HTTP real y PostgreSQL real:
/// persistencia, unicidad, saldo financiero vs utilizable según la nota de crédito, consumo,
/// idempotencia, concurrencia, operaciones prohibidas y ausencia de efectos monetarios. El alta
/// del anticipo usa la fábrica de dominio: no existe un mecanismo público de creación.
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class CustomerAdvanceSalesReturnOriginApiTests : IClassFixture<SalesReturnFlowFixture>
{
    private const string Url = "/api/v1/finance/customer-advances";
    private const string DomainRule = "DOMAIN_RULE_VIOLATION";

    private readonly SalesReturnFlowFixture _f;
    private Guid _user;
    private Guid _cashRegister;

    public CustomerAdvanceSalesReturnOriginApiTests(SalesReturnFlowFixture f) => _f = f;

    private sealed record Response(HttpStatusCode Status, string Code, JsonElement Data, string Body);

    private sealed record Origin(Guid InvoiceId, Guid ReturnId, Guid ReceivableId, decimal Amount, string? CreditNote);

    private DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-5));

    // ── Persistencia, unicidad y efectos ─────────────────────────────────

    [Fact]
    public async Task El_alta_persiste_el_libro_y_la_auditoria_sin_dinero_caja_ni_asientos()
    {
        var origin = await StartWithReturnAsync();
        var before = await MoneyAsync();

        var advanceId = await CreateAdvanceAsync(origin);

        var (advance, movements, audits) = await QueryAsync(async db =>
            (
                await db.CustomerAdvances.IgnoreQueryFilters().AsNoTracking().SingleAsync(a => a.Id == advanceId),
                await db
                    .CustomerAdvanceMovements.IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(m => m.CustomerAdvanceId == advanceId)
                    .ToListAsync(),
                await db
                    .CustomerAdvanceAudits.IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(a => a.EntityId == advanceId)
                    .ToListAsync()
            )
        );
        advance.Origin.Should().Be(CustomerAdvanceOrigin.SalesReturn);
        advance.PaymentMethodId.Should().BeNull();
        advance.CompanyBankAccountId.Should().BeNull();
        advance.CashRegisterId.Should().BeNull();
        advance.SalesInvoiceId.Should().Be(origin.InvoiceId);
        advance.SalesReturnId.Should().Be(origin.ReturnId);
        advance.CreditNoteDocumentNumber.Should().Be(origin.CreditNote);
        advance.AvailableAmount.Should().Be(origin.Amount);
        var initial = movements.Should().ContainSingle().Which;
        initial.MovementType.Should().Be(CustomerAdvanceMovementType.SalesReturnCredit);
        initial.CashMovementId.Should().BeNull();
        var audit = audits.Should().ContainSingle().Which;
        audit.Action.Should().Be("CreditedFromSalesReturn");
        audit.PaymentMethodId.Should().BeNull();
        (await MoneyAsync()).Should().Be(before, because: "no hay ingreso, caja ni contabilización propia");
        (await PostingsForAsync(initial.Id)).Should().Be(0);
    }

    [Fact]
    public async Task Una_devolucion_origina_a_lo_sumo_un_anticipo()
    {
        var origin = await StartWithReturnAsync();
        var first = await CreateAdvanceAsync(origin);

        var act = () => CreateAdvanceAsync(origin);

        var error = (await act.Should().ThrowAsync<DbUpdateException>()).Which.InnerException;
        error.Should().BeOfType<PostgresException>()
            .Which.ConstraintName.Should().Be("uq_customer_advances_tenant_company_sales_return");
        (await QueryAsync(db => db.CustomerAdvances.IgnoreQueryFilters().CountAsync(a => a.SalesReturnId == origin.ReturnId)))
            .Should()
            .Be(1);
        (await GetAsync($"{Url}/{first}")).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Las_referencias_respetan_alcance_cliente_y_correspondencia_factura_devolucion()
    {
        var origin = await StartWithReturnAsync();
        var other = await StartWithReturnAsync();
        var advanceId = await CreateAdvanceAsync(origin);

        // La factura y la devolución deben corresponderse entre sí y con el anticipo.
        foreach (var assignment in new[]
        {
            $"sales_invoice_id = '{other.InvoiceId}'",
            $"sales_return_id = '{other.ReturnId}'",
        })
        {
            var error = await SqlFailsAsync(
                $"UPDATE customer_advances SET {assignment} WHERE id = '{advanceId}'"
            );
            error.SqlState.Should().Be(PostgresErrorCodes.ForeignKeyViolation, assignment);
            error.ConstraintName.Should().Be("fk_customer_advances_sales_return_scope", assignment);
        }

        // Cliente, empresa y tenant forman parte de las claves relacionales de alcance.
        var definitions = await QueryAsync(db =>
            db.Database.SqlQueryRaw<string>(
                    "SELECT conname || ': ' || pg_get_constraintdef(oid) AS \"Value\" FROM pg_constraint "
                        + "WHERE conname IN ('fk_customer_advances_sales_return_scope', 'fk_customer_advances_sales_invoice_scope') "
                        + "ORDER BY conname"
                )
                .ToListAsync()
        );
        definitions
            .Should()
            .Equal(
                "fk_customer_advances_sales_invoice_scope: FOREIGN KEY (sales_invoice_id, tenant_id, company_id) "
                    + "REFERENCES sales_invoices(id, tenant_id, company_id) ON DELETE RESTRICT",
                "fk_customer_advances_sales_return_scope: FOREIGN KEY (sales_return_id, sales_invoice_id, customer_id, tenant_id, company_id) "
                    + "REFERENCES sales_returns(id, sales_invoice_id, customer_id, tenant_id, company_id) ON DELETE RESTRICT"
            );
    }

    // ── Saldo utilizable ─────────────────────────────────────────────────

    [Fact]
    public async Task Una_transicion_del_comprobante_bajo_el_lock_de_origen_se_serializa_con_el_consumo()
    {
        var origin = await StartWithReturnAsync();
        await SetCreditNoteAsync(origin.ReturnId, ElectronicDocumentState.Authorized);
        var advanceId = await CreateAdvanceAsync(origin);
        var before = await LedgerAsync(advanceId);

        // Transición en curso con el mismo lock de origen que toma el guard de Ventas (anulación SRI,
        // cancelación del origen, reclamo de envío): la NC deja de estar autorizada, sin confirmar aún.
        await using var transition = new NpgsqlConnection(await ConnectionStringAsync());
        await transition.OpenAsync();
        await using var tx = await transition.BeginTransactionAsync();
        await ExecuteAsync(transition, tx, $"SELECT 1 FROM sales_returns WHERE id = '{origin.ReturnId}' FOR UPDATE");
        await ExecuteAsync(
            transition,
            tx,
            $"UPDATE electronic_documents SET current_state = {(int)ElectronicDocumentState.AnnulmentPending} "
                + $"WHERE source_module = 'Sales' AND source_entity_id = '{origin.ReturnId}'"
        );

        // El consumo espera el lock de la devolución en lugar de decidir con el estado previo.
        var apply = ApplyAsync(advanceId, origin.ReceivableId, 1m);
        await WaitForBlockedOnSalesReturnAsync();
        apply.IsCompleted.Should().BeFalse();
        await tx.CommitAsync();

        var result = await apply;
        result.Status.Should().Be(HttpStatusCode.UnprocessableEntity, result.Body);
        result.Body.Should().Contain("saldo utilizable");
        (await LedgerAsync(advanceId)).Should().Be(before);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(ElectronicDocumentState.Sent)]
    [InlineData(ElectronicDocumentState.Rejected)]
    [InlineData(ElectronicDocumentState.AnnulmentPending)]
    [InlineData(ElectronicDocumentState.Cancelled)]
    public async Task Sin_nota_de_credito_autorizada_el_saldo_queda_bloqueado(ElectronicDocumentState? state)
    {
        var origin = await StartWithReturnAsync();
        await SetCreditNoteAsync(origin.ReturnId, state);
        var advanceId = await CreateAdvanceAsync(origin);
        var before = await LedgerAsync(advanceId);

        var detail = await GetAsync($"{Url}/{advanceId}");
        detail.Data.GetProperty("origin").GetString().Should().Be("SalesReturn");
        detail.Data.GetProperty("availableAmount").GetDecimal().Should().Be(origin.Amount);
        detail.Data.GetProperty("usableAmount").GetDecimal().Should().Be(0m);
        detail.Data.GetProperty("salesReturnId").GetGuid().Should().Be(origin.ReturnId);
        var balance = await GetAsync($"{Url}/balance?customerId={_f.CustomerId}");
        balance.Data.GetProperty("availableAmount").GetDecimal()
            .Should().BeGreaterThanOrEqualTo(origin.Amount);
        var listed = (await GetAsync($"{Url}?customerId={_f.CustomerId}&pageSize=100"))
            .Data.GetProperty("items").EnumerateArray()
            .Single(i => i.GetProperty("id").GetGuid() == advanceId);
        listed.GetProperty("usableAmount").GetDecimal().Should().Be(0m);

        var apply = await ApplyAsync(advanceId, origin.ReceivableId, 1m);
        var refund = await RefundAsync(advanceId, 1m);

        apply.Status.Should().Be(HttpStatusCode.UnprocessableEntity, apply.Body);
        apply.Code.Should().Be(DomainRule);
        apply.Body.Should().Contain("saldo utilizable");
        refund.Status.Should().Be(HttpStatusCode.UnprocessableEntity, refund.Body);
        refund.Body.Should().Contain("saldo utilizable");
        (await LedgerAsync(advanceId)).Should().Be(before);
    }

    [Fact]
    public async Task Con_la_nota_de_credito_autorizada_el_mismo_saldo_se_consume_sin_duplicar_movimientos()
    {
        var origin = await StartWithReturnAsync();
        var advanceId = await CreateAdvanceAsync(origin);
        (await ApplyAsync(advanceId, origin.ReceivableId, 1m)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);

        await SetCreditNoteAsync(origin.ReturnId, ElectronicDocumentState.Authorized);

        var detail = await GetAsync($"{Url}/{advanceId}");
        detail.Data.GetProperty("usableAmount").GetDecimal().Should().Be(origin.Amount);
        detail.Data.GetProperty("availableAmount").GetDecimal().Should().Be(origin.Amount);
        var key = Guid.NewGuid();
        var apply = await ApplyAsync(advanceId, origin.ReceivableId, 10m, key);
        apply.Status.Should().Be(HttpStatusCode.OK, apply.Body);
        apply.Data.GetProperty("usableAmount").GetDecimal().Should().Be(origin.Amount - 10m);
        var refund = await RefundAsync(advanceId, 5m);
        refund.Status.Should().Be(HttpStatusCode.OK, refund.Body);

        var types = await TypesAsync(advanceId);
        types.Count(t => t == CustomerAdvanceMovementType.SalesReturnCredit).Should().Be(1);
        types.Should().HaveCount(3);
        (await LedgerAsync(advanceId)).Available.Should().Be(origin.Amount - 15m);

        // El replay de una intención ya aceptada no se vuelve a evaluar aunque el estado cambie.
        await SetCreditNoteAsync(origin.ReturnId, ElectronicDocumentState.AnnulmentPending);
        var replay = await ApplyAsync(advanceId, origin.ReceivableId, 10m, key);
        replay.Status.Should().Be(HttpStatusCode.OK, replay.Body);
        var blocked = await ApplyAsync(advanceId, origin.ReceivableId, 1m);
        blocked.Status.Should().Be(HttpStatusCode.UnprocessableEntity, blocked.Body);
        (await TypesAsync(advanceId)).Should().HaveCount(3);

        // Las reversas restituyen saldo: no son consumo y no exigen la nota de crédito.
        var reverse = await PostAsync(
            $"{Url}/{advanceId}/applications/{key}/reverse",
            new { reason = "Error", reference = "ACTA-1", clientRequestId = Guid.NewGuid() }
        );
        reverse.Status.Should().Be(HttpStatusCode.OK, reverse.Body);
        (await LedgerAsync(advanceId)).Available.Should().Be(origin.Amount - 5m);
    }

    [Fact]
    public async Task Consumos_concurrentes_no_exceden_el_saldo()
    {
        var origin = await StartWithReturnAsync();
        await SetCreditNoteAsync(origin.ReturnId, ElectronicDocumentState.Authorized);
        var advanceId = await CreateAdvanceAsync(origin);
        var amount = Math.Min(origin.Amount, 50m);

        var results = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => ApplyAsync(advanceId, origin.ReceivableId, amount))
        );

        results.Count(r => r.Status == HttpStatusCode.OK).Should().Be(1, Bodies(results));
        results.Where(r => r.Status != HttpStatusCode.OK)
            .Should().OnlyContain(r => r.Status == HttpStatusCode.UnprocessableEntity, Bodies(results));
        (await LedgerAsync(advanceId)).Available.Should().Be(origin.Amount - amount);
        (await TypesAsync(advanceId)).Count(t => t == CustomerAdvanceMovementType.Application).Should().Be(1);
    }

    // ── Operaciones prohibidas ───────────────────────────────────────────

    [Fact]
    public async Task No_admite_anulacion_administrativa_ni_reversa_del_ingreso()
    {
        var origin = await StartWithReturnAsync();
        await SetCreditNoteAsync(origin.ReturnId, ElectronicDocumentState.Authorized);
        var advanceId = await CreateAdvanceAsync(origin);
        var before = await LedgerAsync(advanceId);

        var cancel = await PostAsync(
            $"{Url}/{advanceId}/cancel",
            new { reason = "Error", reference = "ACTA-1", moneyNotReceived = true, clientRequestId = Guid.NewGuid() }
        );
        var reverse = await PostAsync(
            $"{Url}/{advanceId}/reverse-income",
            new { reason = "Error", reference = "ACTA-1", evidenceDate = Today, clientRequestId = Guid.NewGuid() }
        );

        cancel.Status.Should().Be(HttpStatusCode.UnprocessableEntity, cancel.Body);
        cancel.Body.Should().Contain("devolución de venta");
        reverse.Status.Should().Be(HttpStatusCode.UnprocessableEntity, reverse.Body);
        reverse.Body.Should().Contain("devolución de venta");
        (await LedgerAsync(advanceId)).Should().Be(before);
    }

    [Fact]
    public async Task Los_anticipos_directos_conservan_su_saldo_utilizable()
    {
        await StartAsync();
        var registered = await PostAsync(
            Url,
            new
            {
                customerId = _f.CustomerId,
                amount = 12m,
                advanceDate = Today,
                paymentMethodId = _f.PaymentMethodId,
                cashRegisterId = _cashRegister,
                clientRequestId = Guid.NewGuid(),
            }
        );

        registered.Status.Should().Be(HttpStatusCode.Created, registered.Body);
        registered.Data.GetProperty("origin").GetString().Should().Be("Direct");
        registered.Data.GetProperty("usableAmount").GetDecimal().Should().Be(12m);
        registered.Data.GetProperty("salesReturnId").ValueKind.Should().Be(JsonValueKind.Null);
    }

    // ── Helpers ──────────────────────────────────────────────────────────

    private static string Bodies(IEnumerable<Response> responses) =>
        string.Join(Environment.NewLine, responses.Select(r => $"{r.Status}: {r.Body}"));

    private async Task StartAsync()
    {
        _user = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(_user);
        _cashRegister = await _f.CreateCashRegisterAsync();
        var open = await PostAsync(
            "/api/v1/cash-sessions/open",
            new { cashRegisterId = _cashRegister, openingAmount = 200m }
        );
        open.Status.Should().Be(HttpStatusCode.Created, open.Body);
    }

    /// <summary>Factura a crédito autorizada y devolución autorizada de una unidad, por el flujo oficial.</summary>
    private async Task<Origin> StartWithReturnAsync()
    {
        await StartAsync();
        var create = await PostAsync(
            "/api/v1/sales",
            new
            {
                customerId = _f.CustomerId,
                issueDate = Today.AddDays(-1),
                paymentTermId = _f.CreditPaymentTermId,
                lines = new[]
                {
                    new
                    {
                        itemId = _f.ItemId,
                        description = "Producto devuelto",
                        quantity = 2m,
                        unitPrice = 50m,
                        vatCode = _f.VatCode,
                        warehouseId = _f.WarehouseId,
                    },
                },
                payments = new[] { new { paymentMethodId = _f.CreditPaymentMethodId, amount = 115m } },
            }
        );
        create.Status.Should().Be(HttpStatusCode.Created, create.Body);
        var invoiceId = create.Data.GetProperty("id").GetGuid();
        var authorize = await ReadAsync(await _f.Client.PostAsync($"/api/v1/sales/{invoiceId}/authorize", null));
        authorize.Status.Should().Be(HttpStatusCode.OK, authorize.Body);
        var lineId = authorize.Data.GetProperty("lines")[0].GetProperty("id").GetGuid();

        var draft = await PostAsync(
            "/api/v1/sales/returns",
            new
            {
                salesInvoiceId = invoiceId,
                reason = "Devolución",
                lines = new[] { new { invoiceDetailId = lineId, quantity = 1m } },
            }
        );
        draft.Status.Should().Be(HttpStatusCode.Created, draft.Body);
        var returnId = draft.Data.GetProperty("id").GetGuid();
        var amount = draft.Data.GetProperty("grandTotal").GetDecimal();
        var returned = await PostAsync(
            $"/api/v1/sales/returns/{returnId}/authorize",
            new { refundAllocations = new[] { new { method = "ReceivableCredit", amount } } }
        );
        returned.Status.Should().Be(HttpStatusCode.OK, returned.Body);

        return await QueryAsync(async db =>
        {
            var salesReturn = await db.SalesReturns.IgnoreQueryFilters().AsNoTracking().SingleAsync(r => r.Id == returnId);
            var receivable = await db.SalesReceivables.IgnoreQueryFilters().AsNoTracking().SingleAsync(r => r.InvoiceId == invoiceId);
            return new Origin(invoiceId, returnId, receivable.Id, amount, salesReturn.CreditNoteDocumentNumber);
        });
    }

    /// <summary>Lo que B03 hará al contabilizar la devolución: alta por la fábrica de dominio.</summary>
    private async Task<Guid> CreateAdvanceAsync(Origin origin)
    {
        using var scope = _f.CreateDbScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var invoice = await db.SalesInvoices.IgnoreQueryFilters().SingleAsync(i => i.Id == origin.InvoiceId);
        var salesReturn = await db.SalesReturns.IgnoreQueryFilters().SingleAsync(r => r.Id == origin.ReturnId);
        var advance = CustomerAdvance.CreateFromSalesReturn(
            invoice,
            salesReturn,
            "USD",
            origin.Amount,
            Today,
            _user,
            new(Guid.NewGuid(), new string('A', ClientRequestKey.PayloadHashLength))
        );
        db.CustomerAdvances.Add(advance);
        await db.SaveChangesAsync();
        return advance.Id;
    }

    /// <summary>Estado vigente del comprobante de la NC (null = sin comprobante).</summary>
    private async Task SetCreditNoteAsync(Guid returnId, ElectronicDocumentState? state)
    {
        using var scope = _f.CreateDbScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        if (state is null)
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM electronic_documents WHERE source_module = 'Sales' AND source_entity_id = {returnId}"
            );
            return;
        }
        var exists = await db.ElectronicDocuments.IgnoreQueryFilters()
            .AnyAsync(d => d.SourceModule == "Sales" && d.SourceEntityId == returnId);
        if (!exists)
        {
            db.ElectronicDocuments.Add(
                ElectronicDocument.Create(_f.TenantId, _f.CompanyId, ElectronicDocumentType.CreditNote, "Sales", returnId, _user)
            );
            await db.SaveChangesAsync();
        }
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE electronic_documents SET current_state = {(int)state} WHERE source_module = 'Sales' AND source_entity_id = {returnId}"
        );
    }

    private sealed record Ledger(int Movements, int Audits, decimal Available);

    private Task<Ledger> LedgerAsync(Guid advanceId) =>
        QueryAsync(async db => new Ledger(
            await db.CustomerAdvanceMovements.IgnoreQueryFilters().CountAsync(m => m.CustomerAdvanceId == advanceId),
            await db.CustomerAdvanceAudits.IgnoreQueryFilters().CountAsync(a => a.EntityId == advanceId),
            await db.CustomerAdvances.IgnoreQueryFilters().Where(a => a.Id == advanceId).Select(a => a.AvailableAmount).SingleAsync()
        ));

    private Task<List<CustomerAdvanceMovementType>> TypesAsync(Guid advanceId) =>
        QueryAsync(db =>
            db.CustomerAdvanceMovements.IgnoreQueryFilters()
                .Where(m => m.CustomerAdvanceId == advanceId)
                .Select(m => m.MovementType)
                .ToListAsync()
        );

    /// <summary>Rastros monetarios globales: pagos, movimientos de caja y obligaciones de recepción.</summary>
    private Task<(int Payments, int CashMovements, int Received)> MoneyAsync() =>
        QueryAsync(async db =>
            (
                await db.Payments.IgnoreQueryFilters().CountAsync(),
                await db.CashMovements.IgnoreQueryFilters().CountAsync(),
                await db.AccountingPostings.IgnoreQueryFilters().CountAsync(p => p.FactType == "CustomerAdvanceReceived")
            )
        );

    private Task<int> PostingsForAsync(Guid movementId) =>
        QueryAsync(async db =>
            await db.AccountingPostings.IgnoreQueryFilters().CountAsync(p => p.SourceEventId == movementId)
            + await db.JournalEntries.IgnoreQueryFilters().CountAsync(j => j.SourceEventId == movementId)
        );

    private Task<Response> ApplyAsync(Guid advanceId, Guid receivableId, decimal amount, Guid? key = null) =>
        PostAsync(
            $"{Url}/{advanceId}/applications",
            new
            {
                effectiveDate = Today,
                lines = new[] { new { receivableId, installmentId = (Guid?)null, amount } },
                clientRequestId = key ?? Guid.NewGuid(),
            }
        );

    private Task<Response> RefundAsync(Guid advanceId, decimal amount) =>
        PostAsync(
            $"{Url}/{advanceId}/refunds",
            new
            {
                amount,
                effectiveDate = Today,
                paymentMethodId = _f.PaymentMethodId,
                cashRegisterId = _cashRegister,
                reference = "REC-1",
                reason = "Devolución al cliente",
                clientRequestId = Guid.NewGuid(),
            }
        );

    private async Task<Response> ReadAsync(HttpResponseMessage http)
    {
        var body = await http.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(body))
            return new Response(http.StatusCode, "", default, body);
        var json = JsonDocument.Parse(body).RootElement;
        return new Response(
            http.StatusCode,
            json.TryGetProperty("code", out var c) ? c.GetString() ?? "" : "",
            json.TryGetProperty("data", out var d) ? d.Clone() : default,
            body
        );
    }

    private async Task<Response> PostAsync(string url, object body) =>
        await ReadAsync(await _f.Client.PostAsJsonAsync(url, body));

    private async Task<Response> GetAsync(string url) => await ReadAsync(await _f.Client.GetAsync(url));

    private Task<string> ConnectionStringAsync() =>
        QueryAsync(db => Task.FromResult(db.Database.GetConnectionString()!));

    private static async Task ExecuteAsync(NpgsqlConnection connection, NpgsqlTransaction tx, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection, tx);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Ejecuta SQL en una transacción que siempre se revierte y devuelve el error de PostgreSQL.</summary>
    private async Task<PostgresException> SqlFailsAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(await ConnectionStringAsync());
        await connection.OpenAsync();
        await using var tx = await connection.BeginTransactionAsync();
        var act = () => ExecuteAsync(connection, tx, sql);
        return (await act.Should().ThrowAsync<PostgresException>()).Which;
    }

    /// <summary>Espera a que PostgreSQL reporte una sesión bloqueada por el lock de la devolución.</summary>
    private async Task WaitForBlockedOnSalesReturnAsync()
    {
        var connectionString = await ConnectionStringAsync();
        for (var attempt = 0; attempt < 200; attempt++)
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(
                "SELECT count(*) FROM pg_stat_activity WHERE wait_event_type = 'Lock' "
                    + "AND query LIKE '%sales_returns%FOR UPDATE%' AND query NOT LIKE '%pg_stat_activity%'",
                connection
            );
            if ((long)(await command.ExecuteScalarAsync())! > 0)
                return;
            await Task.Delay(50);
        }
        throw new TimeoutException("El consumo no quedó esperando el lock de la devolución.");
    }

    private async Task<T> QueryAsync<T>(Func<ErpDbContext, Task<T>> query)
    {
        using var scope = _f.CreateDbScope();
        return await query(scope.ServiceProvider.GetRequiredService<ErpDbContext>());
    }
}
