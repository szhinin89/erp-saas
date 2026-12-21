using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ERP.Domain.Common;
using ERP.Domain.Modules.ElectronicDocuments.Entities;
using ERP.Domain.Modules.ElectronicDocuments.Enums;
using ERP.Domain.Modules.Finance.Entities;
using ERP.Domain.Modules.Finance.Enums;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ERP.API.Tests.Integration;

/// <summary>
/// SALES-RETURN-CUSTOMER-ADVANCE-01 (B04) — aplicación de anticipos al confirmar una venta, con HTTP
/// real y PostgreSQL real: liquidación (cobros reales + anticipos + deuda comercial), un movimiento
/// por factura y anticipo, concurrencia bajo los locks de la confirmación, rollback completo,
/// reintento idempotente, restitución al anular, obligación contable única y alcance relacional.
/// Punto de emisión físico (el XML se prueba en Application).
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed partial class SalesInvoiceCustomerAdvanceApiTests : IClassFixture<SalesReturnFlowFixture>
{
    private readonly SalesReturnFlowFixture _f;
    private Guid _user;
    private Guid _cashRegister;

    public SalesInvoiceCustomerAdvanceApiTests(SalesReturnFlowFixture f) => _f = f;

    private sealed record Response(HttpStatusCode Status, string Code, JsonElement Data, string Body);

    private DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-5));

    // ── Liquidación ─────────────────────────────────────────────────────

    [Theory]
    // Anticipo parcial + cobro real: sin CxC.
    [InlineData(70, 100, 50, false)]
    // Factura cubierta por completo con anticipo: saldo restante del anticipo.
    [InlineData(20, 50, -1, false)]
    // Anticipo + cobro real + deuda comercial (crédito).
    [InlineData(174, 100, 50, true)]
    public async Task Confirmar_liquida_cobros_anticipos_y_deuda_comercial_real(
        decimal unitPrice,
        decimal advanceAmount,
        decimal applied,
        bool withCredit
    )
    {
        await StartAsync();
        var advance = await CreateAdvanceAsync(advanceAmount);
        var total = Total(unitPrice);
        var advanceApplied = applied < 0 ? total : applied;
        var cash = withCredit ? 30m : total - advanceApplied;
        var credit = total - advanceApplied - cash;

        var invoiceId = await CreateDraftAsync(unitPrice, [(advance, advanceApplied)], cash, credit);
        var authorized = await AuthorizeAsync(invoiceId);

        authorized.Status.Should().Be(HttpStatusCode.OK, authorized.Body);
        authorized.Data.GetProperty("advanceAppliedAmount").GetDecimal().Should().Be(advanceApplied);
        authorized.Data.GetProperty("advanceApplications")[0].GetProperty("customerAdvanceId").GetGuid().Should().Be(advance);
        var receivable = await QueryAsync(db => db.SalesReceivables.IgnoreQueryFilters().AsNoTracking()
            .SingleOrDefaultAsync(r => r.InvoiceId == invoiceId));
        if (credit > 0)
            receivable!.OriginalAmount.Should().Be(credit, "la CxC es solo la deuda comercial real");
        else
            receivable.Should().BeNull("una factura cubierta no genera CxC");
        var ledger = await LedgerAsync(advance);
        ledger.Available.Should().Be(advanceAmount - advanceApplied);
        var movement = ledger.Movements.Single(m => m.MovementType == CustomerAdvanceMovementType.InvoiceApplication);
        movement.SalesInvoiceId.Should().Be(invoiceId);
        movement.Amount.Should().Be(advanceApplied);
        movement.ReceivableId.Should().BeNull();
        (await CashIncomeAsync(invoiceId)).Should().Be(cash, "el anticipo no genera ingreso de caja");
        var posting = await InvoicePostingAsync(invoiceId);
        posting.GetProperty("customerAdvanceAmount").GetDecimal().Should().Be(advanceApplied);
        posting.GetProperty("pendingBalance").GetDecimal().Should().Be(credit);
        (await PostingsForAsync(movement.Id)).Should().Be(0, "la aplicación directa no tiene obligación propia");
        (await AuditActionsAsync(advance)).Should().Contain("AppliedToInvoice");
    }

    [Fact]
    public async Task Confirmar_aplica_varios_anticipos_y_una_venta_sin_anticipos_no_cambia()
    {
        await StartAsync();
        var first = await CreateAdvanceAsync(30m);
        var second = await CreateAdvanceAsync(80m);
        var total = Total(60m);

        var invoiceId = await CreateDraftAsync(60m, [(second, total - 30m), (first, 30m)], 0m, 0m);
        (await AuthorizeAsync(invoiceId)).Status.Should().Be(HttpStatusCode.OK);
        (await LedgerAsync(first)).Available.Should().Be(0m);
        (await LedgerAsync(second)).Available.Should().Be(80m - (total - 30m));

        var plain = await CreateDraftAsync(60m, [], total, 0m);
        var response = await AuthorizeAsync(plain);
        response.Status.Should().Be(HttpStatusCode.OK, response.Body);
        response.Data.GetProperty("advanceAppliedAmount").GetDecimal().Should().Be(0m);
        response.Data.GetProperty("advanceSriPaymentMethodCode").ValueKind.Should().Be(JsonValueKind.Null);
        (await InvoicePostingAsync(plain)).TryGetProperty("customerAdvanceAmount", out var amount)
            .Should().BeTrue();
        amount.ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task Venta_exclusivamente_de_servicios_aplica_el_anticipo_sin_inventario()
    {
        await StartAsync();
        var advance = await CreateAdvanceAsync(100m);
        var total = Total(40m);
        var create = await PostAsync("/api/v1/sales", new
        {
            customerId = _f.CustomerId,
            issueDate = Today.AddDays(-1),
            paymentTermId = _f.CashPaymentTermId,
            lines = new[] { new { description = "Servicio de instalación", quantity = 1m, unitPrice = 40m, vatCode = _f.VatCode } },
            advanceApplications = new[] { new { customerAdvanceId = advance, amount = total } },
        });
        create.Status.Should().Be(HttpStatusCode.Created, create.Body);
        var invoiceId = create.Data.GetProperty("id").GetGuid();

        (await AuthorizeAsync(invoiceId)).Status.Should().Be(HttpStatusCode.OK);
        (await QueryAsync(db => db.StockMovements.IgnoreQueryFilters().CountAsync(m => m.SourceDocId == invoiceId))).Should().Be(0);
        (await LedgerAsync(advance)).Available.Should().Be(100m - total);
    }

    // ── Validación del borrador y de la confirmación ───────────────────

    [Fact]
    public async Task Borrador_rechaza_exceso_de_saldo_exceso_del_total_duplicados_cliente_ajeno_y_anticipo_inexistente()
    {
        await StartAsync();
        var advance = await CreateAdvanceAsync(10m);
        var foreign = await CreateAdvanceAsync(50m, customerId: await CreateOtherCustomerAsync());
        var total = Total(20m);

        foreach (var (applications, expected) in new (object[] Applications, HttpStatusCode Expected)[]
        {
            ([new { customerAdvanceId = advance, amount = 10.01m }], HttpStatusCode.UnprocessableEntity),
            ([new { customerAdvanceId = advance, amount = -1m }], HttpStatusCode.UnprocessableEntity),
            ([new { customerAdvanceId = advance, amount = 5m }, new { customerAdvanceId = advance, amount = 5m }], HttpStatusCode.UnprocessableEntity),
            ([new { customerAdvanceId = foreign, amount = 5m }], HttpStatusCode.UnprocessableEntity),
            ([new { customerAdvanceId = Guid.NewGuid(), amount = 5m }], HttpStatusCode.NotFound),
        })
        {
            var response = await PostAsync("/api/v1/sales", Draft(20m, applications, total, 0m));
            response.Status.Should().Be(expected, response.Body);
        }

        // Anticipo + cobros por encima del total.
        var over = await PostAsync("/api/v1/sales", Draft(20m, [new { customerAdvanceId = advance, amount = 10m }], total, 0m));
        over.Status.Should().Be(HttpStatusCode.UnprocessableEntity, over.Body);
        (await LedgerAsync(advance)).Movements.Should().ContainSingle("el borrador no reserva ni consume saldo");
    }

    [Fact]
    public async Task Fallo_posterior_al_consumo_revierte_todos_los_efectos()
    {
        await StartAsync();
        var advance = await CreateAdvanceAsync(50m);
        // Cobro + anticipo inferior al total en una venta de contado: el cuadre exacto falla en
        // Authorize, después de consumir el anticipo y capturar el secuencial.
        var total = Total(70m);
        var invoiceId = await CreateDraftAsync(70m, [(advance, 50m)], total - 50m - 1m, 0m);
        var sequenceBefore = await SequenceAsync();

        var response = await AuthorizeAsync(invoiceId);

        response.Status.Should().Be(HttpStatusCode.UnprocessableEntity, response.Body);
        var ledger = await LedgerAsync(advance);
        ledger.Available.Should().Be(50m);
        ledger.Movements.Should().ContainSingle();
        (await QueryAsync(db => db.SalesInvoices.IgnoreQueryFilters().Where(i => i.Id == invoiceId)
            .Select(i => i.Status).SingleAsync())).Should().Be(SalesInvoiceStatus.Draft);
        (await QueryAsync(db => db.StockMovements.IgnoreQueryFilters().CountAsync(m => m.SourceDocId == invoiceId))).Should().Be(0);
        (await QueryAsync(db => db.AccountingPostings.IgnoreQueryFilters().CountAsync(p => p.SourceEventId == invoiceId))).Should().Be(0);
        (await SequenceAsync()).Should().Be(sequenceBefore, "el secuencial participa de la transacción revertida");
    }

    [Fact]
    public async Task Reintentar_la_confirmacion_no_duplica_movimientos_ni_obligaciones()
    {
        await StartAsync();
        var advance = await CreateAdvanceAsync(50m);
        var total = Total(30m);
        var invoiceId = await CreateDraftAsync(30m, [(advance, total)], 0m, 0m);

        var first = await AuthorizeAsync(invoiceId);
        var retry = await AuthorizeAsync(invoiceId);

        first.Status.Should().Be(HttpStatusCode.OK, first.Body);
        retry.Status.Should().Be(HttpStatusCode.OK, retry.Body);
        retry.Data.GetProperty("invoiceNumber").GetString().Should().Be(first.Data.GetProperty("invoiceNumber").GetString());
        (await LedgerAsync(advance)).Movements.Count(m => m.MovementType == CustomerAdvanceMovementType.InvoiceApplication).Should().Be(1);
        (await QueryAsync(db => db.AccountingPostings.IgnoreQueryFilters().CountAsync(p => p.SourceEventId == invoiceId && p.FactType == "InvoiceIssued"))).Should().Be(1);
    }

    // ── Concurrencia ────────────────────────────────────────────────────

    [Fact]
    public async Task Dos_ventas_concurrentes_sobre_el_mismo_anticipo_solo_una_lo_consume()
    {
        await StartAsync();
        var advance = await CreateAdvanceAsync(50m);
        var first = await CreateDraftAsync(30m, [(advance, Total(30m))], 0m, 0m);
        var second = await CreateDraftAsync(30m, [(advance, Total(30m))], 0m, 0m);

        var results = await Task.WhenAll(AuthorizeAsync(first), AuthorizeAsync(second));

        results.Count(r => r.Status == HttpStatusCode.OK).Should().Be(1, Bodies(results));
        results.Count(r => r.Status == HttpStatusCode.UnprocessableEntity).Should().Be(1, Bodies(results));
        (await LedgerAsync(advance)).Available.Should().Be(50m - Total(30m));
        (await QueryAsync(db => db.SalesInvoices.IgnoreQueryFilters()
            .CountAsync(i => (i.Id == first || i.Id == second) && i.Status == SalesInvoiceStatus.Authorized))).Should().Be(1);
    }

    [Fact]
    public async Task Ventas_concurrentes_con_varios_anticipos_en_distinto_orden_no_se_interbloquean()
    {
        await StartAsync();
        var a = await CreateAdvanceAsync(100m);
        var b = await CreateAdvanceAsync(100m);
        var half = Total(40m) / 2;
        var first = await CreateDraftAsync(40m, [(a, half), (b, Total(40m) - half)], 0m, 0m);
        var second = await CreateDraftAsync(40m, [(b, half), (a, Total(40m) - half)], 0m, 0m);

        var results = await Task.WhenAll(AuthorizeAsync(first), AuthorizeAsync(second));

        results.Should().OnlyContain(r => r.Status == HttpStatusCode.OK, Bodies(results));
        ((await LedgerAsync(a)).Available + (await LedgerAsync(b)).Available).Should().Be(200m - 2 * Total(40m));
    }

    [Fact]
    public async Task Consumo_concurrente_con_aplicacion_a_CxC_solo_uno_obtiene_el_saldo()
    {
        await StartAsync();
        var advance = await CreateAdvanceAsync(Total(30m));
        var creditInvoice = await CreateDraftAsync(30m, [], 0m, Total(30m));
        (await AuthorizeAsync(creditInvoice)).Status.Should().Be(HttpStatusCode.OK);
        var receivableId = await QueryAsync(db => db.SalesReceivables.IgnoreQueryFilters()
            .Where(r => r.InvoiceId == creditInvoice).Select(r => r.Id).SingleAsync());
        var sale = await CreateDraftAsync(30m, [(advance, Total(30m))], 0m, 0m);

        var results = await Task.WhenAll(
            AuthorizeAsync(sale),
            PostAsync($"/api/v1/finance/customer-advances/{advance}/applications", new
            {
                effectiveDate = Today,
                lines = new[] { new { receivableId, installmentId = (Guid?)null, amount = Total(30m) } },
                clientRequestId = Guid.NewGuid(),
            }));

        results.Count(r => r.Status == HttpStatusCode.OK).Should().Be(1, Bodies(results));
        (await LedgerAsync(advance)).Available.Should().Be(0m);
    }

    [Fact]
    public async Task Consumo_concurrente_con_la_transicion_fiscal_de_la_NC_de_origen_ve_el_estado_confirmado()
    {
        await StartAsync();
        var (advance, returnId) = await CreateSalesReturnAdvanceAsync();
        var amount = (await LedgerAsync(advance)).Available;
        var sale = await CreateDraftAsync(10m, [(advance, Math.Min(amount, Total(10m)))], Total(10m) - Math.Min(amount, Total(10m)), 0m);

        // Una transición del comprobante (p. ej. anulación SRI) toma el lock de origen de la
        // devolución y deja la NC fuera de Authorized: la confirmación espera y ve el estado final.
        await using var connection = new NpgsqlConnection(await ConnectionStringAsync());
        await connection.OpenAsync();
        await using var tx = await connection.BeginTransactionAsync();
        await ExecuteAsync(connection, tx, $"SELECT 1 FROM sales_returns WHERE id = '{returnId}' FOR UPDATE");
        await ExecuteAsync(connection, tx,
            $"UPDATE electronic_documents SET current_state = {(int)ElectronicDocumentState.Rejected} WHERE source_module = 'Sales' AND source_entity_id = '{returnId}'");
        var authorize = AuthorizeAsync(sale);
        await WaitForBlockedOnSalesReturnAsync();
        await tx.CommitAsync();

        var response = await authorize;
        response.Status.Should().Be(HttpStatusCode.UnprocessableEntity, response.Body);
        response.Body.Should().Contain("nota de crédito autorizada");
        (await LedgerAsync(advance)).Available.Should().Be(amount);
    }

    // ── Anulación ───────────────────────────────────────────────────────

    [Fact]
    public async Task Anular_restituye_exactamente_el_anticipo_una_sola_vez_y_revierte_la_contabilizacion()
    {
        await StartAsync();
        var advance = await CreateAdvanceAsync(50m);
        var total = Total(30m);
        var invoiceId = await CreateDraftAsync(30m, [(advance, total)], 0m, 0m);
        (await AuthorizeAsync(invoiceId)).Status.Should().Be(HttpStatusCode.OK);
        var cashBefore = await QueryAsync(db => db.CashMovements.IgnoreQueryFilters().CountAsync());

        var cancel = await PostAsync($"/api/v1/sales/{invoiceId}/cancel", new { reason = "Error de digitación" });
        var again = await PostAsync($"/api/v1/sales/{invoiceId}/cancel", new { reason = "Otra vez" });

        cancel.Status.Should().Be(HttpStatusCode.OK, cancel.Body);
        again.Status.Should().NotBe(HttpStatusCode.OK);
        var ledger = await LedgerAsync(advance);
        ledger.Available.Should().Be(50m);
        var applied = ledger.Movements.Single(m => m.MovementType == CustomerAdvanceMovementType.InvoiceApplication);
        var reversal = ledger.Movements.Should().ContainSingle(m => m.MovementType == CustomerAdvanceMovementType.ReversalOfInvoiceApplication).Which;
        reversal.ReversalOfMovementId.Should().Be(applied.Id);
        reversal.Amount.Should().Be(total);
        reversal.SalesInvoiceId.Should().Be(invoiceId);
        (await QueryAsync(db => db.CashMovements.IgnoreQueryFilters().CountAsync())).Should().Be(cashBefore, "restituir no mueve caja");
        (await PostingsForAsync(reversal.Id)).Should().Be(0);
        (await AuditActionsAsync(advance)).Should().Contain("InvoiceApplicationReversed");
        (await QueryAsync(db => db.AccountingPostings.IgnoreQueryFilters()
            .Where(p => p.SourceEventId == invoiceId && p.FactType == "InvoiceIssued")
            .Select(p => p.Status).SingleAsync())).Should().NotBe(ERP.Domain.Modules.Accounting.Enums.AccountingPostingStatus.Pending,
                "el reverso común de Sales/InvoiceIssued resuelve la obligación de la factura");
    }

    // ── Alcance relacional ──────────────────────────────────────────────

    [Fact]
    public async Task La_base_fija_factura_y_anticipo_al_tenant_y_empresa_de_cada_fila()
    {
        await StartAsync();
        var advance = await CreateAdvanceAsync(50m);
        var invoiceId = await CreateDraftAsync(20m, [(advance, 10m)], Total(20m) - 10m, 0m);

        var error = await SqlFailsAsync(
            $"UPDATE sales_invoice_advance_applications SET company_id = gen_random_uuid() WHERE sales_invoice_id = '{invoiceId}'");

        error.SqlState.Should().Be(PostgresErrorCodes.ForeignKeyViolation);
        error.ConstraintName.Should().BeOneOf(
            "fk_sales_invoice_advance_applications_advance_scope",
            "fk_sales_invoice_advance_applications_invoice_scope");
        var movementFk = await SqlFailsAsync(
            $"UPDATE customer_advance_movements SET movement_type = 9, sales_invoice_id = gen_random_uuid() WHERE customer_advance_id = '{advance}'");
        movementFk.ConstraintName.Should().Be("fk_customer_advance_movements_sales_invoice_scope");
    }

    // ── Pendientes B04 (2026-12-21) ─────────────────────────────────────

    [Fact]
    public async Task B04_Factura_electronica_con_anticipos_sin_configuracion_valida_no_se_confirma()
    {
        await StartAsync();
        var advance = await CreateAdvanceAsync(100m);
        var invoiceId = await CreateDraftAsync(30m, [(advance, Total(30m))], 0m, 0m);
        // El fixture usa un punto físico; el tipo de emisión es el snapshot de la factura.
        await QueryAsync(db => db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE sales_invoices SET emission_type = {(short)ERP.Domain.Modules.Company.Enums.EmissionType.Electronic} WHERE id = {invoiceId}"));
        (await QueryAsync(db => db.OrgSettings.IgnoreQueryFilters().CountAsync(s =>
            s.TenantId == _f.TenantId && s.Key == ERP.Domain.Configuration.Constants.OrgSettingKeys.Sales.CustomerAdvanceSriPaymentMethodCode
            && s.Value != null))).Should().Be(0, "la empresa no configuró la forma de pago SRI de anticipos");
        var sequenceBefore = await SequenceAsync();

        var response = await AuthorizeAsync(invoiceId);

        response.Status.Should().Be(HttpStatusCode.UnprocessableEntity, response.Body);
        response.Body.Should().Contain("forma de pago SRI válida para la aplicación de anticipos");
        (await QueryAsync(db => db.SalesInvoices.IgnoreQueryFilters().Where(i => i.Id == invoiceId)
            .Select(i => i.Status).SingleAsync())).Should().Be(SalesInvoiceStatus.Draft);
        var ledger = await LedgerAsync(advance);
        ledger.Available.Should().Be(100m);
        ledger.Movements.Should().ContainSingle();
        (await SequenceAsync()).Should().Be(sequenceBefore, "el rechazo ocurre antes de capturar el secuencial");
    }

    [Fact]
    public async Task B04_Consumo_concurrente_con_devolucion_de_dinero_solo_uno_obtiene_el_saldo()
    {
        await StartAsync();
        var amount = Total(30m);
        var advance = await CreateAdvanceAsync(amount);
        var sale = await CreateDraftAsync(30m, [(advance, amount)], 0m, 0m);

        var results = await Task.WhenAll(
            AuthorizeAsync(sale),
            PostAsync($"/api/v1/finance/customer-advances/{advance}/refunds", new
            {
                amount,
                effectiveDate = Today,
                paymentMethodId = _f.PaymentMethodId,
                cashRegisterId = _cashRegister,
                reference = "REC-B04",
                reason = "Devolución al cliente",
                clientRequestId = Guid.NewGuid(),
            }));

        results.Count(r => r.Status == HttpStatusCode.OK).Should().Be(1, Bodies(results));
        results.Count(r => r.Status == HttpStatusCode.UnprocessableEntity).Should().Be(1, Bodies(results));
        var ledger = await LedgerAsync(advance);
        ledger.Available.Should().Be(0m);
        ledger.Movements.Count(m => m.MovementType is CustomerAdvanceMovementType.InvoiceApplication
            or CustomerAdvanceMovementType.Refund).Should().Be(1, "un solo consumo del saldo");
    }

    [Fact]
    public async Task B04_Anticipo_de_otra_empresa_del_tenant_no_se_selecciona_ni_se_puede_forzar()
    {
        await StartAsync();
        var foreign = await CreateOtherCompanyAdvanceAsync(100m);
        var own = await CreateAdvanceAsync(100m);

        var draft = await PostAsync("/api/v1/sales", Draft(30m, [new { customerAdvanceId = foreign, amount = 10m }], Total(30m) - 10m, 0m));
        draft.Status.Should().Be(HttpStatusCode.NotFound, draft.Body);

        // La base impide asociar a la factura un anticipo de otra empresa (FK compuesta de alcance).
        var invoiceId = await CreateDraftAsync(30m, [(own, 10m)], Total(30m) - 10m, 0m);
        var error = await SqlFailsAsync(
            $"UPDATE sales_invoice_advance_applications SET customer_advance_id = '{foreign}' WHERE sales_invoice_id = '{invoiceId}'");
        error.SqlState.Should().Be(PostgresErrorCodes.ForeignKeyViolation);
        error.ConstraintName.Should().Be("fk_sales_invoice_advance_applications_advance_scope");

        (await AuthorizeAsync(invoiceId)).Status.Should().Be(HttpStatusCode.OK);
        var foreignLedger = await LedgerAsync(foreign);
        foreignLedger.Available.Should().Be(100m);
        foreignLedger.Movements.Should().ContainSingle();
    }

    /// <summary>Segunda empresa del mismo tenant con su sucursal y un anticipo directo del mismo cliente.</summary>
    private async Task<Guid> CreateOtherCompanyAdvanceAsync(decimal amount)
    {
        using var scope = _f.CreateDbScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var company = ERP.Domain.Modules.Company.Entities.Company.CreateManaged(
            _f.TenantId, $"098{Guid.NewGuid():N}"[..13], "Empresa Ajena B04 S.A.", createdBy: _user);
        db.Companies.Add(company);
        await db.SaveChangesAsync();
        var branch = ERP.Domain.Branches.Entities.Branch.Create(
            _f.TenantId, "Ajena B04", "Av. 5", $"B{Random.Shared.Next(100, 999)}",
            description: null, reference: null, postalCode: null, phone: null, secondaryPhone: null,
            email: null, website: null, managerName: null, managerPosition: null, managerEmail: null,
            managerPhone: null, countryId: null, provinceId: null, cantonId: null, parishId: null,
            latitude: null, longitude: null, openingDate: null, internalNotes: null, isMainBranch: true,
            createdBy: _user, companyId: company.Id);
        db.Branches.Add(branch);
        await db.SaveChangesAsync();
        var advance = CustomerAdvance.Register(_f.TenantId, company.Id, branch.Id, _f.CustomerId, "USD", amount,
            Today.AddDays(-2), _f.PaymentMethodId, null, _cashRegister, _user,
            new(Guid.NewGuid(), new string('B', ClientRequestKey.PayloadHashLength)));
        advance.ClearDomainEvents();
        db.CustomerAdvances.Add(advance);
        await db.SaveChangesAsync();
        return advance.Id;
    }

    // ── Helpers ─────────────────────────────────────────────────────────

    private async Task StartAsync()
    {
        _user = await _f.CreateUserWithBranchAccessAsync();
        _f.SetActiveContext(_user);
        _cashRegister = await _f.CreateCashRegisterAsync();
        var open = await PostAsync("/api/v1/cash-sessions/open", new { cashRegisterId = _cashRegister, openingAmount = 200m });
        open.Status.Should().Be(HttpStatusCode.Created, open.Body);
    }

    private decimal Total(decimal unitPrice) =>
        unitPrice + Math.Round(unitPrice * _f.VatPercentage / 100m, 2, MidpointRounding.AwayFromZero);

    private object Draft(decimal unitPrice, object[] applications, decimal cash, decimal credit)
    {
        var payments = new List<object>();
        if (cash > 0) payments.Add(new { paymentMethodId = _f.PaymentMethodId, amount = cash });
        if (credit > 0) payments.Add(new { paymentMethodId = _f.CreditPaymentMethodId, amount = credit });
        return new
        {
            customerId = _f.CustomerId,
            issueDate = Today.AddDays(-1),
            paymentTermId = credit > 0 ? _f.CreditPaymentTermId : _f.CashPaymentTermId,
            lines = new[]
            {
                new { itemId = _f.ItemId, description = "Producto B04", quantity = 1m, unitPrice, vatCode = _f.VatCode, warehouseId = _f.WarehouseId },
            },
            payments,
            advanceApplications = applications,
        };
    }

    private async Task<Guid> CreateDraftAsync(decimal unitPrice, (Guid Advance, decimal Amount)[] applications, decimal cash, decimal credit)
    {
        var response = await PostAsync("/api/v1/sales", Draft(unitPrice,
            applications.Select(a => (object)new { customerAdvanceId = a.Advance, amount = a.Amount }).ToArray(), cash, credit));
        response.Status.Should().Be(HttpStatusCode.Created, response.Body);
        return response.Data.GetProperty("id").GetGuid();
    }

    private async Task<Response> AuthorizeAsync(Guid invoiceId) =>
        await ReadAsync(await _f.Client.PostAsync($"/api/v1/sales/{invoiceId}/authorize", null));

    /// <summary>Anticipo directo en efectivo del cliente, por la fábrica de dominio.</summary>
    private async Task<Guid> CreateAdvanceAsync(decimal amount, Guid? customerId = null)
    {
        using var scope = _f.CreateDbScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var advance = CustomerAdvance.Register(_f.TenantId, _f.CompanyId, _f.BranchId, customerId ?? _f.CustomerId, "USD",
            amount, Today.AddDays(-2), _f.PaymentMethodId, null, _cashRegister, _user,
            new(Guid.NewGuid(), new string('A', ClientRequestKey.PayloadHashLength)));
        db.CustomerAdvances.Add(advance);
        await db.SaveChangesAsync();
        return advance.Id;
    }

    private async Task<Guid> CreateOtherCustomerAsync()
    {
        using var scope = _f.CreateDbScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var other = ERP.Domain.MasterData.Entities.BusinessPartner.Create(
            _f.TenantId, "05", "0926687856", 1, $"Otro cliente {Guid.NewGuid():N}"[..30], _user);
        db.BusinessPartners.Add(other);
        db.BusinessPartnerRoles.Add(ERP.Domain.MasterData.Entities.BusinessPartnerRole.Create(
            _f.TenantId, other.Id, ERP.Domain.MasterData.Enums.RoleType.Customer, _user));
        await db.SaveChangesAsync();
        return other.Id;
    }

    /// <summary>Anticipo originado por una devolución con su NC electrónica autorizada (flujo oficial B03).</summary>
    private async Task<(Guid Advance, Guid Return)> CreateSalesReturnAdvanceAsync()
    {
        var total = Total(50m);
        var invoiceId = await CreateDraftAsync(50m, [], total, 0m);
        var authorized = await AuthorizeAsync(invoiceId);
        authorized.Status.Should().Be(HttpStatusCode.OK, authorized.Body);
        var lineId = authorized.Data.GetProperty("lines")[0].GetProperty("id").GetGuid();
        var draft = await PostAsync("/api/v1/sales/returns", new
        {
            salesInvoiceId = invoiceId,
            reason = "Devolución",
            lines = new[] { new { invoiceDetailId = lineId, quantity = 1m } },
        });
        draft.Status.Should().Be(HttpStatusCode.Created, draft.Body);
        var returnId = draft.Data.GetProperty("id").GetGuid();
        var returned = await PostAsync($"/api/v1/sales/returns/{returnId}/authorize", new { });
        returned.Status.Should().Be(HttpStatusCode.OK, returned.Body);

        using var scope = _f.CreateDbScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        if (!await db.ElectronicDocuments.IgnoreQueryFilters().AnyAsync(d => d.SourceModule == "Sales" && d.SourceEntityId == returnId))
        {
            db.ElectronicDocuments.Add(ElectronicDocument.Create(_f.TenantId, _f.CompanyId, ElectronicDocumentType.CreditNote, "Sales", returnId, _user));
            await db.SaveChangesAsync();
        }
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE electronic_documents SET current_state = {(int)ElectronicDocumentState.Authorized} WHERE source_module = 'Sales' AND source_entity_id = {returnId}");
        var advance = await db.CustomerAdvances.IgnoreQueryFilters().Where(a => a.SalesReturnId == returnId).Select(a => a.Id).SingleAsync();
        return (advance, returnId);
    }

    private sealed record Ledger(decimal Available, List<CustomerAdvanceMovement> Movements);

    private Task<Ledger> LedgerAsync(Guid advanceId) =>
        QueryAsync(async db => new Ledger(
            await db.CustomerAdvances.IgnoreQueryFilters().Where(a => a.Id == advanceId).Select(a => a.AvailableAmount).SingleAsync(),
            await db.CustomerAdvanceMovements.IgnoreQueryFilters().AsNoTracking().Where(m => m.CustomerAdvanceId == advanceId).ToListAsync()));

    private Task<List<string>> AuditActionsAsync(Guid advanceId) =>
        QueryAsync(db => db.CustomerAdvanceAudits.IgnoreQueryFilters().Where(a => a.EntityId == advanceId).Select(a => a.Action).ToListAsync());

    private Task<decimal> CashIncomeAsync(Guid invoiceId) =>
        QueryAsync(db => db.CashMovements.IgnoreQueryFilters().Where(m => m.ReferenceId == invoiceId).SumAsync(m => (decimal?)m.Amount) )
            .ContinueWith(t => t.Result ?? 0m);

    private async Task<JsonElement> InvoicePostingAsync(Guid invoiceId)
    {
        var payload = await QueryAsync(db => db.AccountingPostings.IgnoreQueryFilters()
            .Where(p => p.SourceEventId == invoiceId && p.FactType == "InvoiceIssued").Select(p => p.Payload).SingleAsync());
        return JsonDocument.Parse(payload).RootElement.Clone();
    }

    private Task<int> PostingsForAsync(Guid movementId) =>
        QueryAsync(async db =>
            await db.AccountingPostings.IgnoreQueryFilters().CountAsync(p => p.SourceEventId == movementId)
            + await db.JournalEntries.IgnoreQueryFilters().CountAsync(j => j.SourceEventId == movementId));

    private Task<int> SequenceAsync() =>
        QueryAsync(db => db.DocumentSequences.IgnoreQueryFilters().Where(s => s.TenantId == _f.TenantId && s.DocTypeCode == "01")
            .SumAsync(s => s.CurrentSeq));

    private static string Bodies(IEnumerable<Response> responses) =>
        string.Join(Environment.NewLine, responses.Select(r => $"{r.Status}: {r.Body}"));

    private async Task<Response> ReadAsync(HttpResponseMessage http)
    {
        var body = await http.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(body))
            return new Response(http.StatusCode, "", default, body);
        var json = JsonDocument.Parse(body).RootElement;
        return new Response(http.StatusCode,
            json.TryGetProperty("code", out var c) ? c.GetString() ?? "" : "",
            json.TryGetProperty("data", out var d) ? d.Clone() : default,
            body);
    }

    private async Task<Response> PostAsync(string url, object body) =>
        await ReadAsync(await _f.Client.PostAsJsonAsync(url, body));

    private Task<string> ConnectionStringAsync() =>
        QueryAsync(db => Task.FromResult(db.Database.GetConnectionString()!));

    private static async Task ExecuteAsync(NpgsqlConnection connection, NpgsqlTransaction tx, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection, tx);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<PostgresException> SqlFailsAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(await ConnectionStringAsync());
        await connection.OpenAsync();
        await using var tx = await connection.BeginTransactionAsync();
        var act = () => ExecuteAsync(connection, tx, sql);
        return (await act.Should().ThrowAsync<PostgresException>()).Which;
    }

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
                connection);
            if ((long)(await command.ExecuteScalarAsync())! > 0)
                return;
            await Task.Delay(50);
        }
        throw new TimeoutException("La confirmación no quedó esperando el lock de la devolución.");
    }

    private async Task<T> QueryAsync<T>(Func<ErpDbContext, Task<T>> query)
    {
        using var scope = _f.CreateDbScope();
        return await query(scope.ServiceProvider.GetRequiredService<ErpDbContext>());
    }
}
