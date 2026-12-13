using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ERP.API.Tests.Support;
using ERP.Application.Common;
using ERP.Application.Modules.Finance.DTOs;
using ERP.Application.Modules.Finance.UseCases.Payments;
using ERP.Application.Modules.Integration.Finance;
using ERP.Application.Modules.Integration.Security;
using ERP.Domain.FinancialIntegration;
using ERP.Domain.Modules.Finance.Enums;
using FluentAssertions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.API.Tests.Integration;

/// <summary>
/// ZH-PLATFORM-F5-C — registro y consulta idempotentes de cobros bancarios de facturas emitidas por F5-B2 en la
/// empresa facturadora de ZH, con el motor existente de Finanzas (RegisterCollectionCommand: intención estable,
/// bloqueo de cartera, saldos, cuotas y contabilización). PostgreSQL real; reutiliza el fixture de F5-B2.
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class FinancialCollectionIntegrationHttpTests : IClassFixture<FinancialInvoiceIntegrationFixture>
{
    private const string Route = "/api/integration/v1/finance/collections";
    private const string InvoiceRoute = "/api/integration/v1/finance/invoices";
    private readonly FinancialInvoiceIntegrationFixture _f;

    public FinancialCollectionIntegrationHttpTests(FinancialInvoiceIntegrationFixture f) => _f = f;

    private static async Task<(HttpStatusCode Status, string? Code, JsonElement Root)> PostAsync(
        HttpClient http, string route, object body)
    {
        using var response = await http.PostAsJsonAsync(route, body);
        return await ReadAsync(response);
    }

    private static async Task<(HttpStatusCode Status, string? Code, JsonElement Root)> GetAsync(HttpClient http, string id)
    {
        using var response = await http.GetAsync($"{Route}/{id}");
        return await ReadAsync(response);
    }

    private static async Task<(HttpStatusCode, string?, JsonElement)> ReadAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        var root = string.IsNullOrWhiteSpace(text) ? default : JsonDocument.Parse(text).RootElement.Clone();
        var code = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("code", out var c) ? c.GetString() : null;
        return (response.StatusCode, code, root);
    }

    private static JsonElement Data(JsonElement root) => root.GetProperty("data");

    private static string NewId(string prefix) => $"{prefix}-{Guid.NewGuid():N}";

    /// <summary>Emite por F5-B2 una factura a crédito de 100 + IVA 15 = 115 y devuelve su obligación y su cartera.</summary>
    private async Task<(string InvoiceId, Guid SalesInvoiceId, Guid ReceivableId)> IssueInvoiceAsync()
    {
        _f.Sri.Mode = ScriptedSri.Authorized;
        var invoiceId = NewId("col-inv");
        using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinA);
        var (status, _, root) = await PostAsync(http, InvoiceRoute, _f.Request(invoiceId, 100m));
        status.Should().Be(HttpStatusCode.OK, root.ToString());
        Data(root).GetProperty("receivableBalance").GetDecimal().Should().Be(115m);
        return (invoiceId, Data(root).GetProperty("salesInvoiceId").GetGuid(), Data(root).GetProperty("receivableId").GetGuid());
    }

    private object Collection(string id, string invoiceId, decimal amount, Guid? method = null, Guid? bankAccount = null,
        object[]? installments = null, string reference = "TRF-000123") => new
        {
            externalOperationId = id,
            invoiceExternalOperationId = invoiceId,
            amount,
            paymentDate = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-5)).ToString("yyyy-MM-dd"),
            paymentMethodId = method ?? _f.TransferMethod,
            companyBankAccountId = bankAccount ?? _f.IssuerBankAccount,
            paymentReference = reference,
            installments,
        };

    private IntegrationFinancialCollectionRequest TypedCollection(string id, string invoiceId, decimal amount) => new(
        id, invoiceId, amount, DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-5)), _f.TransferMethod,
        _f.IssuerBankAccount, "TRF-000123");

    private Task<int> PaymentsForReceivableAsync(Guid receivableId) => _f.ReadAsync(db =>
        db.PaymentApplicationLines.IgnoreQueryFilters().Where(l => l.ReceivableId == receivableId)
            .Select(l => l.PaymentId).Distinct().CountAsync());

    private Task<decimal> BalanceAsync(Guid receivableId) => _f.ReadAsync(async db =>
        (await db.SalesReceivables.IgnoreQueryFilters().AsNoTracking().SingleAsync(r => r.Id == receivableId)).BalanceDue);

    private Task<FinancialCollectionCorrelation?> CorrelationAsync(string id) => _f.ReadAsync(db =>
        db.FinancialCollectionCorrelations.AsNoTracking().SingleOrDefaultAsync(c => c.ExternalOperationId == id));

    // ── Registro ─────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Cobro_bancario_completo_aplica_la_cartera_y_se_contabiliza_con_el_motor_existente()
    {
        var (invoiceId, salesInvoiceId, receivableId) = await IssueInvoiceAsync();
        var id = NewId("col-full");
        using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinA);

        var (status, _, root) = await PostAsync(http, Route, Collection(id, invoiceId, 115m));

        status.Should().Be(HttpStatusCode.OK, root.ToString());
        var data = Data(root);
        data.GetProperty("processingStatus").GetString().Should().Be(FinancialCollectionProcessingStatus.Registered);
        data.GetProperty("paymentStatus").GetString().Should().Be(nameof(PaymentStatus.Applied));
        data.GetProperty("companyId").GetGuid().Should().Be(_f.Issuer);
        data.GetProperty("salesInvoiceId").GetGuid().Should().Be(salesInvoiceId);
        data.GetProperty("receivableId").GetGuid().Should().Be(receivableId);
        data.GetProperty("invoiceExternalOperationId").GetString().Should().Be(invoiceId);
        data.GetProperty("registeredAmount").GetDecimal().Should().Be(115m);
        data.GetProperty("appliedAmount").GetDecimal().Should().Be(115m);
        data.GetProperty("receivableBalance").GetDecimal().Should().Be(0m);
        data.GetProperty("paymentReference").GetString().Should().Be("TRF-000123");
        var paymentId = data.GetProperty("paymentId").GetGuid();

        // Cobro del motor: intención estable de la correlación, destino bancario explícito, sin caja.
        var correlation = await CorrelationAsync(id);
        correlation.Should().NotBeNull();
        correlation!.Should().Match<FinancialCollectionCorrelation>(c => c.CompanyId == _f.Issuer
            && c.ReceivableId == receivableId && c.OperatorUserId == _f.OperatorA
            && c.TechnicalClientId == FinancialInvoiceIntegrationFixture.FinA.ClientId && c.LastFailureCode == null);
        var payment = await _f.ReadAsync(db => db.Payments.IgnoreQueryFilters().AsNoTracking().SingleAsync(p => p.Id == paymentId));
        payment.Should().Match<ERP.Domain.Modules.Finance.Entities.Payment>(p => p.ClientRequestId == correlation.ClientRequestId
            && p.CompanyId == _f.Issuer && p.CompanyBankAccountId == _f.IssuerBankAccount && p.CashRegisterId == null
            && p.PaymentMethodId == _f.TransferMethod && p.Direction == PaymentDirection.Collection);

        // Contabilización existente: Debe la cuenta contable de la cuenta bancaria receptora por el importe.
        var lines = await _f.ReadAsync(async db =>
        {
            var entry = await db.JournalEntries.IgnoreQueryFilters().AsNoTracking()
                .SingleAsync(e => e.SourceEventId == paymentId && e.SourceEventType == "CollectionApplied");
            return await db.JournalEntryLines.IgnoreQueryFilters().AsNoTracking().Where(l => l.JournalEntryId == entry.Id).ToListAsync();
        });
        lines.Should().Contain(l => l.AccountId == _f.IssuerBankLedgerAccount && l.Debit == 115m);
        lines.Sum(l => l.Debit).Should().Be(lines.Sum(l => l.Credit));

        // La consulta posterior expone la referencia contable disponible.
        var (_, _, read) = await GetAsync(http, id);
        Data(read).GetProperty("journalEntryId").ValueKind.Should().Be(JsonValueKind.String);
    }

    [Fact]
    public async Task Cobro_parcial_por_cuota_deja_el_saldo_restante_y_otro_cobro_lo_liquida()
    {
        var (invoiceId, _, receivableId) = await IssueInvoiceAsync();
        using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinA);

        var (status, _, root) = await PostAsync(http, Route,
            Collection(NewId("col-part"), invoiceId, 40m, installments: [new { installmentNumber = 1, amount = 40m }]));

        status.Should().Be(HttpStatusCode.OK, root.ToString());
        Data(root).GetProperty("registeredAmount").GetDecimal().Should().Be(40m);
        Data(root).GetProperty("receivableBalance").GetDecimal().Should().Be(75m);
        var application = Data(root).GetProperty("applications").EnumerateArray().Should().ContainSingle().Subject;
        application.GetProperty("installmentNumber").GetInt32().Should().Be(1);
        application.GetProperty("appliedAmount").GetDecimal().Should().Be(40m);
        var installmentPaid = await _f.ReadAsync(db => db.SalesReceivableInstallments.IgnoreQueryFilters()
            .Where(i => i.ReceivableId == receivableId && i.InstallmentNumber == 1).Select(i => i.PaidAmount).SingleAsync());
        installmentPaid.Should().Be(40m);

        var (rest, _, restRoot) = await PostAsync(http, Route, Collection(NewId("col-rest"), invoiceId, 75m));
        rest.Should().Be(HttpStatusCode.OK, restRoot.ToString());
        Data(restRoot).GetProperty("receivableBalance").GetDecimal().Should().Be(0m);
        (await PaymentsForReceivableAsync(receivableId)).Should().Be(2);
    }

    // ── Idempotencia ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Misma_operacion_secuencial_o_concurrente_registra_un_solo_cobro()
    {
        var (invoiceId, _, receivableId) = await IssueInvoiceAsync();
        var id = NewId("col-idem");
        using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinA);

        var (_, _, first) = await PostAsync(http, Route, Collection(id, invoiceId, 50m));
        var (again, _, second) = await PostAsync(http, Route, Collection(id, invoiceId, 50.00m));
        again.Should().Be(HttpStatusCode.OK, second.ToString());
        Data(second).GetProperty("paymentId").GetGuid().Should().Be(Data(first).GetProperty("paymentId").GetGuid());
        (await PaymentsForReceivableAsync(receivableId)).Should().Be(1);
        (await BalanceAsync(receivableId)).Should().Be(65m);

        var concurrentId = NewId("col-conc");
        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(async _ =>
        {
            using var client = _f.Http(FinancialInvoiceIntegrationFixture.FinA);
            return await PostAsync(client, Route, Collection(concurrentId, invoiceId, 30m));
        }));
        responses.Should().OnlyContain(r => r.Status == HttpStatusCode.OK, string.Join(" | ", responses.Select(r => r.Root.ToString())));
        responses.Select(r => Data(r.Root).GetProperty("paymentId").GetGuid()).Distinct().Should().ContainSingle();
        (await PaymentsForReceivableAsync(receivableId)).Should().Be(2);
        (await BalanceAsync(receivableId)).Should().Be(35m);
        (await _f.ReadAsync(db => db.FinancialCollectionCorrelations.CountAsync(c => c.ExternalOperationId == concurrentId)))
            .Should().Be(1);
    }

    [Fact]
    public async Task Misma_operacion_con_contenido_distinto_es_conflicto_sin_otro_cobro()
    {
        var (invoiceId, _, receivableId) = await IssueInvoiceAsync();
        var id = NewId("col-conf");
        using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinA);
        (await PostAsync(http, Route, Collection(id, invoiceId, 20m))).Status.Should().Be(HttpStatusCode.OK);

        var (status, code, _) = await PostAsync(http, Route, Collection(id, invoiceId, 21m));
        status.Should().Be(HttpStatusCode.Conflict);
        code.Should().Be(ApiResponseCodes.Integration.FinanceCollectionConflict);
        (await PostAsync(http, Route, Collection(id, invoiceId, 20m, reference: "OTRA-REF"))).Code
            .Should().Be(ApiResponseCodes.Integration.FinanceCollectionConflict);
        (await PaymentsForReceivableAsync(receivableId)).Should().Be(1);
        (await BalanceAsync(receivableId)).Should().Be(95m);
    }

    [Fact]
    public async Task Recupera_el_cobro_tras_perder_la_respuesta_o_interrumpirse_antes_del_motor()
    {
        var (invoiceId, _, receivableId) = await IssueInvoiceAsync();

        // 1) Respuesta perdida: el cobro se registró pero el cliente no recibió la respuesta.
        var lost = NewId("col-lost");
        var lostResult = await _f.AsTechnicalAsync(FinancialInvoiceIntegrationFixture.FinA, sp =>
            sp.GetRequiredService<IMediator>().Send(new RegisterFinancialCollectionCommand(TypedCollection(lost, invoiceId, 15m))));
        lostResult.IsSuccess.Should().BeTrue(lostResult.Error);
        using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinA);
        var (status, _, root) = await PostAsync(http, Route, Collection(lost, invoiceId, 15m));
        status.Should().Be(HttpStatusCode.OK, root.ToString());
        Data(root).GetProperty("paymentId").GetGuid().Should().Be(lostResult.Value!.PaymentId!.Value);

        // 2) Interrumpido tras registrar la correlación y antes del motor: el reintento usa la misma intención.
        var interrupted = NewId("col-int");
        var correlation = await _f.AsTechnicalAsync(FinancialInvoiceIntegrationFixture.FinA, async sp =>
        {
            var resolution = await sp.GetRequiredService<IFinancialCollectionReader>().ResolveAsync(
                _f.ZhTenant, _f.Issuer, TypedCollection(interrupted, invoiceId, 25m), true, CancellationToken.None);
            var c = FinancialCollectionCorrelation.Register(interrupted, _f.ZhTenant, _f.Issuer, resolution.InvoiceCorrelationId,
                resolution.SalesInvoiceId, resolution.ReceivableId,
                FinancialCollectionFingerprint.Compute(TypedCollection(interrupted, invoiceId, 25m)),
                FinancialInvoiceIntegrationFixture.FinA.ClientId, FinancialInvoiceIntegrationFixture.FinA.ActorId, _f.OperatorA,
                DateTime.UtcNow);
            (await sp.GetRequiredService<IFinancialCollectionCorrelationStore>().TryRegisterAsync(c, CancellationToken.None))
                .Should().BeTrue();
            return c;
        });
        var (resumed, _, resumedRoot) = await PostAsync(http, Route, Collection(interrupted, invoiceId, 25m));
        resumed.Should().Be(HttpStatusCode.OK, resumedRoot.ToString());
        var paymentId = Data(resumedRoot).GetProperty("paymentId").GetGuid();
        (await _f.ReadAsync(db => db.Payments.IgnoreQueryFilters().Where(p => p.Id == paymentId)
            .Select(p => p.ClientRequestId).SingleAsync())).Should().Be(correlation.ClientRequestId);

        (await PaymentsForReceivableAsync(receivableId)).Should().Be(2);
        (await BalanceAsync(receivableId)).Should().Be(75m);
    }

    // ── Saldos y cartera ─────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Sobreaplicacion_se_rechaza_sin_efectos_y_cobros_concurrentes_no_superan_el_saldo()
    {
        var (invoiceId, _, receivableId) = await IssueInvoiceAsync();
        using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinA);
        var over = NewId("col-over");

        var (status, code, root) = await PostAsync(http, Route, Collection(over, invoiceId, 115.01m));
        status.Should().Be(HttpStatusCode.UnprocessableEntity, root.ToString());
        code.Should().Be(ApiResponseCodes.Integration.FinanceCollectionInvalid);
        root.GetRawText().Should().Contain(FinancialCollectionRejections.AmountExceedsBalance);
        (await CorrelationAsync(over)).Should().BeNull("una solicitud inválida no deja efectos");

        (await PostAsync(http, Route, Collection(NewId("col-over-q"), invoiceId, 120m,
            installments: [new { installmentNumber = 1, amount = 120m }]))).Code
            .Should().Be(ApiResponseCodes.Integration.FinanceCollectionInvalid);

        // Dos operaciones distintas por el saldo completo: el bloqueo de la CxC del motor deja pasar una sola.
        var responses = await Task.WhenAll(new[] { NewId("col-race-a"), NewId("col-race-b") }.Select(async id =>
        {
            using var client = _f.Http(FinancialInvoiceIntegrationFixture.FinA);
            return await PostAsync(client, Route, Collection(id, invoiceId, 115m));
        }));
        responses.Count(r => r.Status == HttpStatusCode.OK).Should().Be(1);
        responses.Single(r => r.Status != HttpStatusCode.OK).Code.Should().BeOneOf(
            ApiResponseCodes.Integration.FinanceCollectionInvalid, ApiResponseCodes.Integration.FinanceCollectionRejected);
        (await PaymentsForReceivableAsync(receivableId)).Should().Be(1);
        (await BalanceAsync(receivableId)).Should().Be(0m);
    }

    [Fact]
    public async Task Factura_cuota_o_cuenta_bancaria_ajenas_se_rechazan_sin_cobro()
    {
        var (invoiceId, _, receivableId) = await IssueInvoiceAsync();
        using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinA);

        // Obligación facturada de la segunda empresa (nunca se resuelve desde la empresa facturadora vigente).
        var foreignInvoice = NewId("col-foreign-inv");
        await _f.AsTechnicalAsync(FinancialInvoiceIntegrationFixture.FinA, async sp =>
        {
            var now = DateTime.UtcNow;
            return await sp.GetRequiredService<IFinancialInvoiceCorrelationStore>().TryRegisterAsync(
                FinancialInvoiceCorrelation.Register(foreignInvoice, _f.ZhTenant, _f.SecondCompany, _f.MainBranch,
                    _f.Registers[0], _f.ElectronicPoint, "zh-inv-old", Guid.NewGuid(), _f.OperatorA,
                    FinancialInvoiceFingerprint.Compute(_f.TypedRequest(foreignInvoice)), Guid.NewGuid(), now.AddMinutes(-10), now),
                CancellationToken.None);
        });

        var cases = new (object Body, string Reason)[]
        {
            (Collection(NewId("col-x1"), foreignInvoice, 10m), FinancialCollectionRejections.InvoiceNotFound),
            (Collection(NewId("col-x2"), NewId("col-missing"), 10m), FinancialCollectionRejections.InvoiceNotFound),
            (Collection(NewId("col-x3"), invoiceId, 10m, bankAccount: _f.SecondCompanyBankAccount),
                FinancialCollectionRejections.BankAccountNotAuthorized),
            (Collection(NewId("col-x4"), invoiceId, 10m, bankAccount: _f.InactiveBankAccount),
                FinancialCollectionRejections.BankAccountNotAuthorized),
            (Collection(NewId("col-x5"), invoiceId, 10m, bankAccount: Guid.NewGuid()),
                FinancialCollectionRejections.BankAccountNotAuthorized),
            (Collection(NewId("col-x6"), invoiceId, 10m, installments: [new { installmentNumber = 9, amount = 10m }]),
                FinancialCollectionRejections.InstallmentInvalid),
        };
        foreach (var (body, reason) in cases)
        {
            var (status, code, root) = await PostAsync(http, Route, body);
            status.Should().Be(HttpStatusCode.UnprocessableEntity, root.ToString());
            code.Should().Be(ApiResponseCodes.Integration.FinanceCollectionInvalid);
            root.GetRawText().Should().Contain(reason);
        }

        (await PaymentsForReceivableAsync(receivableId)).Should().Be(0);
        (await BalanceAsync(receivableId)).Should().Be(115m);
    }

    [Fact]
    public async Task Efectivo_fisico_credito_o_caja_se_rechazan_sin_cobro()
    {
        var (invoiceId, _, receivableId) = await IssueInvoiceAsync();
        using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinA);

        foreach (var method in new[] { _f.CashMethod, _f.CreditMethod })
        {
            var (status, code, root) = await PostAsync(http, Route, Collection(NewId("col-cash"), invoiceId, 10m, method: method));
            status.Should().Be(HttpStatusCode.UnprocessableEntity, root.ToString());
            code.Should().Be(ApiResponseCodes.Integration.FinanceCollectionInvalid);
            root.GetRawText().Should().Contain(FinancialCollectionRejections.PaymentMethodNotBank);
        }

        // Defensa en profundidad: el ejecutor nunca registra un cobro con caja (efectivo/caja humana).
        var direct = await _f.AsTechnicalAsync(FinancialInvoiceIntegrationFixture.FinA, async sp =>
        {
            var customer = await _f.ReadAsync(db => db.SalesReceivables.IgnoreQueryFilters()
                .Where(r => r.Id == receivableId).Select(r => r.CustomerId).SingleAsync());
            return await sp.GetRequiredService<IFinancialOperationExecutor>().SendAsync(
                new RegisterCollectionCommand(customer, 10m, DateOnly.FromDateTime(DateTime.UtcNow), _f.CashMethod, "EFE",
                    [new PaymentApplicationLineInput(receivableId, null, 10m)], CashRegisterId: _f.Registers[0],
                    ClientRequestId: Guid.NewGuid()),
                CancellationToken.None);
        });
        direct.IsSuccess.Should().BeFalse();
        direct.Code.Should().Be(ApiResponseCodes.Integration.FinanceExecutionRejected);
        (await PaymentsForReceivableAsync(receivableId)).Should().Be(0);
    }

    // ── Autorización técnica y operativa ─────────────────────────────────────────────────────

    [Fact]
    public async Task Scope_o_permiso_insuficiente_se_rechaza_sin_cobro()
    {
        var (invoiceId, _, receivableId) = await IssueInvoiceAsync();
        var id = NewId("col-perm");

        using (var noScope = _f.Http(FinancialInvoiceIntegrationFixture.FinA,
                   IntegrationScopes.Financial.Except([IntegrationScopes.FinanceCollectionsCreate])))
            (await PostAsync(noScope, Route, Collection(id, invoiceId, 10m))).Status.Should().Be(HttpStatusCode.Forbidden);

        using (var readOnly = _f.Http(FinancialInvoiceIntegrationFixture.FinCollectRead,
                   [IntegrationScopes.FinanceContextRead, IntegrationScopes.FinanceCollectionsRead]))
            (await PostAsync(readOnly, Route, Collection(id, invoiceId, 10m))).Status.Should().Be(HttpStatusCode.Forbidden);

        using (var invoicesOnly = _f.Http(FinancialInvoiceIntegrationFixture.FinRead,
                   [IntegrationScopes.FinanceContextRead, IntegrationScopes.FinanceInvoicesRead]))
            (await GetAsync(invoicesOnly, id)).Status.Should().Be(HttpStatusCode.Forbidden);

        using (var admin = IntegrationTestSecurity.HttpsClient(_f.App, IntegrationTestSecurity.AdminToken(
                   [.. IntegrationScopes.Administrative, .. IntegrationScopes.Financial])))
            (await PostAsync(admin, Route, Collection(id, invoiceId, 10m))).Status.Should().Be(HttpStatusCode.Forbidden);

        // Identidad operativa sin finance.create: el ejecutor rechaza el cobro.
        using (var noPermission = _f.Http(FinancialInvoiceIntegrationFixture.FinView))
        {
            var (status, code, root) = await PostAsync(noPermission, Route, Collection(id, invoiceId, 10m));
            status.Should().Be(HttpStatusCode.Conflict, root.ToString());
            code.Should().Be(ApiResponseCodes.Integration.FinanceExecutionRejected);
        }
        (await PaymentsForReceivableAsync(receivableId)).Should().Be(0);

        // El token de solo lectura consulta el rechazo pero no registra.
        using var reader = _f.Http(FinancialInvoiceIntegrationFixture.FinCollectRead,
            [IntegrationScopes.FinanceContextRead, IntegrationScopes.FinanceCollectionsRead]);
        var (readStatus, _, readRoot) = await GetAsync(reader, id);
        readStatus.Should().Be(HttpStatusCode.OK, readRoot.ToString());
        Data(readRoot).GetProperty("processingStatus").GetString().Should().Be(FinancialCollectionProcessingStatus.Rejected);
        Data(readRoot).GetProperty("paymentId").ValueKind.Should().Be(JsonValueKind.Null);
        Data(readRoot).GetProperty("lastFailureCode").GetString().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Operacion_de_otra_empresa_emisora_nunca_se_redirige()
    {
        var foreignInvoice = NewId("col-hist-inv");
        var id = NewId("col-hist");
        await _f.AsTechnicalAsync(FinancialInvoiceIntegrationFixture.FinA, async sp =>
        {
            var now = DateTime.UtcNow;
            var invoice = FinancialInvoiceCorrelation.Register(foreignInvoice, _f.ZhTenant, _f.SecondCompany, _f.MainBranch,
                _f.Registers[0], _f.ElectronicPoint, "zh-inv-old", Guid.NewGuid(), _f.OperatorA,
                FinancialInvoiceFingerprint.Compute(_f.TypedRequest(foreignInvoice)), Guid.NewGuid(), now.AddMinutes(-10), now);
            await sp.GetRequiredService<IFinancialInvoiceCorrelationStore>().TryRegisterAsync(invoice, CancellationToken.None);
            return await sp.GetRequiredService<IFinancialCollectionCorrelationStore>().TryRegisterAsync(
                FinancialCollectionCorrelation.Register(id, _f.ZhTenant, _f.SecondCompany, invoice.Id, Guid.NewGuid(),
                    Guid.NewGuid(), FinancialCollectionFingerprint.Compute(TypedCollection(id, foreignInvoice, 10m)),
                    "zh-col-old", Guid.NewGuid(), _f.OperatorA, now),
                CancellationToken.None);
        });

        using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinA);
        var (status, code, _) = await PostAsync(http, Route, Collection(id, foreignInvoice, 10m));
        status.Should().Be(HttpStatusCode.Conflict);
        code.Should().Be(ApiResponseCodes.Integration.FinanceCollectionIssuerMismatch);
        (await GetAsync(http, id)).Status.Should().Be(HttpStatusCode.NotFound);
        (await CorrelationAsync(id))!.CompanyId.Should().Be(_f.SecondCompany);
    }

    // ── Consulta ─────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Consulta_es_de_solo_lectura_y_no_produce_efectos_financieros()
    {
        var (invoiceId, _, receivableId) = await IssueInvoiceAsync();
        var id = NewId("col-read");
        using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinA);
        var (_, _, posted) = await PostAsync(http, Route, Collection(id, invoiceId, 60m));
        var paymentId = Data(posted).GetProperty("paymentId").GetGuid();

        async Task<(int Payments, int Journal, decimal Balance, int Attempts)> SnapshotAsync() => (
            await PaymentsForReceivableAsync(receivableId),
            await _f.ReadAsync(db => db.JournalEntries.IgnoreQueryFilters().CountAsync(e => e.SourceEventId == paymentId)),
            await BalanceAsync(receivableId),
            (await CorrelationAsync(id))!.AttemptCount);
        var before = await SnapshotAsync();

        using var reader = _f.Http(FinancialInvoiceIntegrationFixture.FinCollectRead,
            [IntegrationScopes.FinanceContextRead, IntegrationScopes.FinanceCollectionsRead]);
        for (var i = 0; i < 2; i++)
        {
            var (status, _, root) = await GetAsync(reader, id);
            status.Should().Be(HttpStatusCode.OK, root.ToString());
            Data(root).GetProperty("paymentId").GetGuid().Should().Be(paymentId);
            Data(root).GetProperty("receivableBalance").GetDecimal().Should().Be(55m);
        }
        (await GetAsync(reader, NewId("col-none"))).Status.Should().Be(HttpStatusCode.NotFound);

        (await SnapshotAsync()).Should().Be(before);
    }

    // ── Frontera ─────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Los_endpoints_ordinarios_de_Finanzas_no_aceptan_tokens_tecnicos()
    {
        var (invoiceId, _, receivableId) = await IssueInvoiceAsync();
        using var http = _f.Http(FinancialInvoiceIntegrationFixture.FinA);
        using var response = await http.PostAsJsonAsync("/api/v1/finance/collections", new
        {
            customerId = _f.Customer,
            amount = 10m,
            paymentDate = "2026-12-13",
            paymentMethodId = _f.TransferMethod,
            lines = new[] { new { documentId = receivableId, appliedAmount = 10m } },
            companyBankAccountId = _f.IssuerBankAccount,
            clientRequestId = Guid.NewGuid(),
        });
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await PaymentsForReceivableAsync(receivableId)).Should().Be(0);

        // El flujo integrado sigue disponible con la misma factura (motor ordinario sin cambios).
        (await PostAsync(http, Route, Collection(NewId("col-after"), invoiceId, 10m))).Status.Should().Be(HttpStatusCode.OK);
    }
}
