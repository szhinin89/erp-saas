using ERP.Application.Common;
using ERP.Domain.Branches.Entities;
using ERP.Domain.MasterData.Entities;
using ERP.Domain.Modules.Caja.Entities;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Company.Enums;
using ERP.Domain.Common;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.ValueObjects;
using ERP.Domain.Tenants.Entities;
using ERP.Infrastructure.Persistence;
using ERP.Infrastructure.Persistence.Repositories.Sales;
using FluentAssertions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace ERP.Infrastructure.Tests.Persistence.Sales;

/// <summary>
/// Suite de integración (PostgreSQL 16 real vía Testcontainers) para
/// <c>SalesReturnRepository</c> — Fase 3 de P0-01 (persistencia del agregado SalesReturn).
/// Cubre el mapeo EF del agregado completo (líneas + asignaciones de reembolso), el cómputo de
/// remanente devolvible y el advisory lock de concurrencia por factura.
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class SalesReturnRepositoryTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("erp_sales_return_repo_test")
        .WithUsername("erp")
        .WithPassword("erp_test_secret")
        .Build();

    private Guid _tenantId;
    private Guid _companyId;
    private Guid _branchId;
    private Guid _customerId;
    private Guid _cashSessionId;
    private Guid _createdBy;

    [Theory]
    [InlineData(50.005, 49.995)]
    [InlineData(100.004, 0)]
    public async Task H1_refund_rejects_fractional_allocations_without_persisted_effects(decimal first, decimal second)
    {
        var (invoiceId, lineId) = await SeedAuthorizedInvoiceAsync("H1-INVALID", quantity: 1m, unitPrice: 100m);
        await using var db = CreateContext();
        var cashBefore = await db.CashMovements.CountAsync();
        var outboxBefore = await db.OutboxMessages.CountAsync();
        var returned = BuildDraftReturn(invoiceId, "H1-INVALID");
        returned.AddLine(BuildLine(returned.Id, _tenantId, lineId, 1m, 100m), _createdBy);
        var act = () =>
        {
            returned.AddRefundAllocation(SalesReturnRefundAllocation.Create(returned.Id, _tenantId, SalesReturnRefundMethod.Cash, first), _createdBy);
            if (second > 0)
                returned.AddRefundAllocation(SalesReturnRefundAllocation.Create(returned.Id, _tenantId, SalesReturnRefundMethod.ReceivableCredit, second), _createdBy);
            returned.Authorize(_createdBy);
        };
        act.Should().Throw<ERP.Domain.Exceptions.DomainRuleViolationException>();
        await db.SaveChangesAsync();
        await using var verify = CreateContext();
        (await verify.SalesReturns.CountAsync()).Should().Be(0);
        (await verify.JournalEntries.CountAsync()).Should().Be(0);
        (await verify.CashMovements.CountAsync()).Should().Be(cashBefore);
        (await verify.OutboxMessages.CountAsync()).Should().Be(outboxBefore);
    }

    [Fact]
    public async Task H1_refund_preserves_exact_allocation_sum_after_reload()
    {
        var (invoiceId, lineId) = await SeedAuthorizedInvoiceAsync("H1-VALID", quantity: 1m, unitPrice: 20.01m);
        await using var db = CreateContext();
        var returned = BuildDraftReturn(invoiceId, "H1-VALID");
        returned.AddLine(BuildLine(returned.Id, _tenantId, lineId, 1m, 20.01m), _createdBy);
        returned.AddRefundAllocation(SalesReturnRefundAllocation.Create(returned.Id, _tenantId, SalesReturnRefundMethod.Cash, 10.0000m), _createdBy);
        returned.AddRefundAllocation(SalesReturnRefundAllocation.Create(returned.Id, _tenantId, SalesReturnRefundMethod.ReceivableCredit, 10.0100m), _createdBy);
        returned.Authorize(_createdBy);
        db.SalesReturns.Add(returned);
        await db.SaveChangesAsync();
        await using var verify = CreateContext();
        var stored = await verify.SalesReturns.Include(r => r.RefundAllocations).SingleAsync();
        stored.AuthorizedGrandTotal.Should().Be(returned.AuthorizedGrandTotal).And.Be(20.01m);
        stored.RefundAllocations.Select(a => a.Amount).Order().Should().Equal(10m, 10.01m);
        stored.RefundAllocations.Sum(a => a.Amount).Should().Be(stored.AuthorizedGrandTotal);
    }

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        await using var db = CreateContext();
        await db.Database.MigrateAsync();

        _createdBy = Guid.NewGuid();
        var tenant = Tenant.Create("Test Tenant", $"test-{Guid.NewGuid():N}"[..16], _createdBy);
        var company = Company.CreateManaged(
            tenant.Id,
            "1790012345001",
            "Test S.A.",
            createdBy: _createdBy
        );
        var branch = Branch.Create(
            tenant.Id,
            "Matriz",
            "Av. Principal 123",
            "001",
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            true,
            _createdBy,
            companyId: company.Id
        );
        var customer = BusinessPartner.Create(
            tenant.Id,
            "05",
            "1710034065",
            1,
            "Cliente Test",
            _createdBy
        );
        var establishment = Establishment.Create(
            tenant.Id,
            branchId: branch.Id,
            company.Id,
            code: "001",
            name: "Matriz Test",
            address: "Av. Principal 123",
            phone: null,
            isMain: true,
            createdBy: _createdBy
        );
        var cashRegister = CashRegister.Create(
            tenant.Id,
            company.Id,
            branch.Id,
            "CAJA-01",
            "Caja Principal",
            _createdBy
        );

        db.Tenants.Add(tenant);
        db.Companies.Add(company);
        db.Branches.Add(branch);
        db.BusinessPartners.Add(customer);
        db.Establishments.Add(establishment);
        db.CashRegisters.Add(cashRegister);
        await db.SaveChangesAsync();

        var emissionPoint = EmissionPoint.Create(
            tenant.Id,
            company.Id,
            establishment.Id,
            code: "001",
            name: "PE-001",
            emissionType: EmissionType.Electronic,
            isDefault: true,
            createdBy: _createdBy
        );
        db.EmissionPoints.Add(emissionPoint);
        await db.SaveChangesAsync();

        var cashSession = CashSession.Open(
            tenant.Id,
            company.Id,
            branch.Id,
            _createdBy,
            cashRegister.Id,
            "CAJA-01",
            "Caja Principal",
            emissionPoint.Id,
            "001",
            0m,
            _createdBy
        );
        db.CashSessions.Add(cashSession);
        await db.SaveChangesAsync();

        _tenantId = tenant.Id;
        _companyId = company.Id;
        _branchId = branch.Id;
        _customerId = customer.Id;
        _cashSessionId = cashSession.Id;
    }

    public async Task DisposeAsync() => await _postgres.DisposeAsync();

    private ErpDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ErpDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options;

        return new ErpDbContext(
            options,
            new FixedCurrentTenant(_tenantId),
            new NoOpPublisher(),
            new FixedCurrentCompany(_companyId)
        );
    }

    // ── Helpers de siembra ────────────────────────────────────────────

    /// <summary>Crea y persiste una factura autorizada con una única línea, lista para servir de
    /// factura origen de una devolución (satisface los FKs sales_invoice_id/original_invoice_detail_id).</summary>
    private async Task<(Guid InvoiceId, Guid LineId)> SeedAuthorizedInvoiceAsync(
        string invoiceNumber,
        decimal quantity = 10m,
        decimal unitPrice = 10m
    )
    {
        await using var db = CreateContext();

        var customer = CustomerSnapshot.Create("Cliente Test", "1710034065", "05");
        var paymentTerm = PaymentTermSnapshot.Create(
            Guid.NewGuid(),
            "Contado",
            installments: 1,
            daysBetween: 0
        );

        var inv = SalesInvoice.CreateDraft(
            _tenantId,
            _companyId,
            _branchId,
            _customerId,
            customer,
            invoiceNumber: invoiceNumber,
            issueDate: new DateOnly(2026, 7, 25),
            createdBy: _createdBy,
            paymentTerm: paymentTerm,
            cashSessionId: _cashSessionId,
            emissionType: EmissionType.Electronic
        );

        var line = SalesInvoiceDetail.Create(
            inv.Id,
            _tenantId,
            "Producto Test",
            quantity: quantity,
            unitPrice: unitPrice,
            vatCode: "0",
            uomCode: "UNIT"
        );
        line.ApplyTaxes(line.VatCode, 0m, null, line.IceCode, 0m, null);
        inv.ReplaceLines(new[] { line }, SalesTestFiscalScale.Maximum, _createdBy);

        var payment = SalesInvoicePayment.Create(
            inv.Id,
            _tenantId,
            Guid.NewGuid(),
            "01",
            "Efectivo",
            inv.GrandTotal // ADR-053 §20: se cobra el total declarado
        );
        inv.ReplacePayments(new[] { payment }, _createdBy);

        inv.Authorize(_createdBy);

        db.SalesInvoices.Add(inv);
        await db.SaveChangesAsync();

        _seededLines[line.Id] = line;
        return (inv.Id, line.Id);
    }

    private SalesReturn BuildDraftReturn(
        Guid salesInvoiceId,
        string returnNumber,
        string reason = "Producto en mal estado"
    ) =>
        SalesReturn.CreateDraft(
            _tenantId,
            _companyId,
            salesInvoiceId,
            _customerId,
            returnNumber,
            reason,
            _createdBy
        );

    /// <summary>Líneas de factura sembradas (calculadas por el documento), origen de las devoluciones.</summary>
    private readonly Dictionary<Guid, SalesInvoiceDetail> _seededLines = new();

    /// <summary>Línea devuelta de la línea sembrada; el precio sale de la línea original.</summary>
    private SalesReturnDetail BuildLine(
        Guid returnId,
        Guid tenantId,
        Guid originalInvoiceDetailId,
        decimal quantity,
        decimal unitPrice = 10m
    )
    {
        var original = _seededLines[originalInvoiceDetailId];
        original.UnitPrice.Should().Be(unitPrice);
        return SalesTestReturnLines.Return(returnId, tenantId, original, quantity);
    }

    // ── CRUD / persistencia del agregado completo ────────────────────

    [Fact]
    public async Task AddAsync_persiste_el_agregado_completo_con_lineas_y_asignaciones()
    {
        var (invoiceId, lineId) = await SeedAuthorizedInvoiceAsync("RET-CRUD-001");

        await using var db = CreateContext();
        var repo = new SalesReturnRepository(db, new FixedCurrentCompany(_companyId));

        var salesReturn = BuildDraftReturn(invoiceId, "DEV-000001");
        var line = BuildLine(salesReturn.Id, _tenantId, lineId, quantity: 3m, unitPrice: 10m);
        salesReturn.AddLine(line, _createdBy);
        salesReturn.AddRefundAllocation(
            SalesReturnRefundAllocation.Create(
                salesReturn.Id,
                _tenantId,
                SalesReturnRefundMethod.Cash,
                30m
            ),
            _createdBy
        );
        salesReturn.Authorize(_createdBy);

        await repo.AddAsync(salesReturn);
        await repo.SaveChangesAsync();

        await using var verifyDb = CreateContext();
        var verifyRepo = new SalesReturnRepository(verifyDb, new FixedCurrentCompany(_companyId));
        var persisted = await verifyRepo.GetByIdAsync(_tenantId, salesReturn.Id);

        persisted.Should().NotBeNull();
        persisted!.Status.Should().Be(SalesReturnStatus.Authorized);
        persisted.SalesInvoiceId.Should().Be(invoiceId);
        persisted.CustomerId.Should().Be(_customerId);
        persisted.ReturnNumber.Should().Be("DEV-000001");
        persisted.AuthorizedGrandTotal.Should().Be(30m);

        persisted.Lines.Should().ContainSingle();
        persisted.Lines[0].OriginalInvoiceDetailId.Should().Be(lineId);
        persisted.Lines[0].Quantity.Should().Be(3m);
        persisted.Lines[0].IsFrozen.Should().BeTrue();

        persisted.RefundAllocations.Should().ContainSingle();
        persisted.RefundAllocations[0].Method.Should().Be(SalesReturnRefundMethod.Cash);
        persisted.RefundAllocations[0].Amount.Should().Be(30m);
    }

    [Fact]
    public async Task GetByIdAsync_con_id_inexistente_retorna_null()
    {
        await using var db = CreateContext();
        var repo = new SalesReturnRepository(db, new FixedCurrentCompany(_companyId));

        var result = await repo.GetByIdAsync(_tenantId, Guid.NewGuid());

        result.Should().BeNull();
    }

    [Fact]
    public async Task GetPagedAsync_filtra_por_estado()
    {
        var (invoiceId, lineId) = await SeedAuthorizedInvoiceAsync("RET-PAGED-001");

        await using var db = CreateContext();
        var repo = new SalesReturnRepository(db, new FixedCurrentCompany(_companyId));

        var authorized = BuildDraftReturn(invoiceId, "DEV-PAGED-001");
        authorized.AddLine(
            BuildLine(authorized.Id, _tenantId, lineId, quantity: 1m, unitPrice: 10m),
            _createdBy
        );
        authorized.AddRefundAllocation(
            SalesReturnRefundAllocation.Create(
                authorized.Id,
                _tenantId,
                SalesReturnRefundMethod.Cash,
                10m
            ),
            _createdBy
        );
        authorized.Authorize(_createdBy);

        var draft = BuildDraftReturn(invoiceId, "DEV-PAGED-002");

        await repo.AddAsync(authorized);
        await repo.AddAsync(draft);
        await repo.SaveChangesAsync();

        var (items, total) = await repo.GetPagedAsync(_tenantId, null, "Authorized", 1, 10);

        total.Should().Be(1);
        items.Should().ContainSingle().Which.Id.Should().Be(authorized.Id);
    }

    [Theory]
    [InlineData("DEV-SRCH-001", 1)] // número interno de devolución
    [InlineData("000000777", 1)] // secuencial SRI de la nota de crédito
    [InlineData("RET-SRCH-B", 1)] // número de la factura de origen
    [InlineData("Cliente Test", 2)] // nombre del cliente de la factura
    [InlineData("1710034065", 2)] // identificación del cliente
    [InlineData("sin-coincidencia", 0)]
    public async Task GetPagedAsync_busca_por_referencias_comerciales_y_fiscales(string search, int expected)
    {
        // ADR-053 — la búsqueda del listado identifica la devolución por sus referencias comerciales
        // y fiscales (traducción real en PostgreSQL del subquery sobre la factura y su cliente).
        var (invoiceA, _) = await SeedAuthorizedInvoiceAsync("RET-SRCH-A");
        var (invoiceB, _) = await SeedAuthorizedInvoiceAsync("RET-SRCH-B");

        await using var db = CreateContext();
        var repo = new SalesReturnRepository(db, new FixedCurrentCompany(_companyId));
        var withCreditNote = BuildDraftReturn(invoiceA, "DEV-SRCH-001");
        withCreditNote.SetCreditNoteDocumentNumber("001-001-000000777");
        await repo.AddAsync(withCreditNote);
        await repo.AddAsync(BuildDraftReturn(invoiceB, "DEV-SRCH-002"));
        await repo.SaveChangesAsync();

        var (items, total) = await repo.GetPagedAsync(_tenantId, search, null, 1, 10);

        total.Should().Be(expected);
        items.Should().HaveCount(expected);
        if (search == "RET-SRCH-B")
            items.Single().ReturnNumber.Should().Be("DEV-SRCH-002");
    }

    // ── GetReturnedQuantityByInvoiceDetailAsync ───────────────────────

    [Fact]
    public async Task GetReturnedBalanceByInvoiceDetailAsync_sin_devoluciones_retorna_cero()
    {
        var (_, lineId) = await SeedAuthorizedInvoiceAsync("RET-QTY-001");

        await using var db = CreateContext();
        var repo = new SalesReturnRepository(db, new FixedCurrentCompany(_companyId));

        var returned = await repo.GetReturnedBalanceByInvoiceDetailAsync(_tenantId, lineId);

        returned.HasSameAmounts(FiscalLineBalance.None).Should().BeTrue();
    }

    [Fact]
    public async Task GetReturnedBalanceByInvoiceDetailAsync_suma_solo_devoluciones_autorizadas()
    {
        var (invoiceId, lineId) = await SeedAuthorizedInvoiceAsync(
            "RET-QTY-002",
            quantity: 10m,
            unitPrice: 10m
        );

        await using var db = CreateContext();
        var repo = new SalesReturnRepository(db, new FixedCurrentCompany(_companyId));

        // Devolución autorizada por 2 unidades — sí debe contar.
        var authorized = BuildDraftReturn(invoiceId, "DEV-QTY-001");
        authorized.AddLine(
            BuildLine(authorized.Id, _tenantId, lineId, quantity: 2m, unitPrice: 10m),
            _createdBy
        );
        authorized.AddRefundAllocation(
            SalesReturnRefundAllocation.Create(
                authorized.Id,
                _tenantId,
                SalesReturnRefundMethod.Cash,
                20m
            ),
            _createdBy
        );
        authorized.Authorize(_createdBy);

        // Devolución en Draft por 5 unidades — no debe contar.
        var draft = BuildDraftReturn(invoiceId, "DEV-QTY-002");
        draft.AddLine(
            BuildLine(draft.Id, _tenantId, lineId, quantity: 5m, unitPrice: 10m),
            _createdBy
        );

        await repo.AddAsync(authorized);
        await repo.AddAsync(draft);
        await repo.SaveChangesAsync();

        var returned = await repo.GetReturnedBalanceByInvoiceDetailAsync(_tenantId, lineId);

        returned.Quantity.Should().Be(2m);
        returned.TaxableBase.Should().Be(20m);
        returned.DiscountAmount.Should().Be(0m);
        returned.Taxes.Should().ContainSingle(t => t.TaxCode == "2" && t.Amount == 0m);
    }

    [Fact]
    public async Task GetReturnedBalanceByInvoiceDetailAsync_conserva_la_base_persistida_y_liquida_el_saldo_exacto()
    {
        // ADR-053 §15/§20 — precio 0.333333 × 3 → base exacta 0.999999, declarada 1.00. Dos devoluciones autorizadas
        // persisten 0.33 y 0.34 (taxable_base numeric(18,2)); la tercera, calculada desde el saldo
        // leído de PostgreSQL, liquida exactamente 0.33 (Σ = 1.00, nunca 0.99).
        var (invoiceId, lineId) = await SeedAuthorizedInvoiceAsync(
            "RET-BAL-001",
            quantity: 3m,
            unitPrice: 0.333333m
        );
        var original = _seededLines[lineId];
        original.TaxableBase.Should().Be(0.999999m);
        SalesTestReturnLines.Declared(original).TaxableBase.Should().Be(1.00m);

        foreach (var (number, expectedBase) in new[] { ("DEV-BAL-001", 0.33m), ("DEV-BAL-002", 0.34m) })
        {
            await using var db = CreateContext();
            var repo = new SalesReturnRepository(db, new FixedCurrentCompany(_companyId));
            var alreadyReturned = await repo.GetReturnedBalanceByInvoiceDetailAsync(_tenantId, lineId);
            var salesReturn = BuildDraftReturn(invoiceId, number);
            var line = SalesReturnDetail.Create(
                salesReturn.Id,
                _tenantId,
                original,
                SalesTestReturnLines.Declared(original),
                alreadyReturned,
                1m
            );
            line.TaxableBase.Should().Be(expectedBase);
            salesReturn.AddLine(line, _createdBy);
            salesReturn.AddRefundAllocation(
                SalesReturnRefundAllocation.Create(
                    salesReturn.Id,
                    _tenantId,
                    SalesReturnRefundMethod.Cash,
                    salesReturn.GrandTotal
                ),
                _createdBy
            );
            salesReturn.Authorize(_createdBy);
            await repo.AddAsync(salesReturn);
            await repo.SaveChangesAsync();
        }

        await using var verifyDb = CreateContext();
        var verifyRepo = new SalesReturnRepository(verifyDb, new FixedCurrentCompany(_companyId));
        var returned = await verifyRepo.GetReturnedBalanceByInvoiceDetailAsync(_tenantId, lineId);
        returned.Quantity.Should().Be(2m);
        returned.TaxableBase.Should().Be(0.67m);

        var last = SalesReturnDetail.Create(
            Guid.NewGuid(),
            _tenantId,
            original,
            SalesTestReturnLines.Declared(original),
            returned,
            1m
        );
        last.TaxableBase.Should().Be(0.33m);
        returned.Plus(last.FiscalBalance).HasSameAmounts(SalesTestReturnLines.Declared(original)).Should().BeTrue();

        var persisted = await verifyDb
            .SalesReturnDetails.AsNoTracking()
            .Where(d => d.OriginalInvoiceDetailId == lineId)
            .Select(d => d.TaxableBase)
            .ToListAsync();
        persisted.Should().BeEquivalentTo(new[] { 0.33m, 0.34m });
    }

    [Fact]
    public async Task GetReturnedBalanceByInvoiceDetailAsync_ignora_devoluciones_canceladas()
    {
        var (invoiceId, lineId) = await SeedAuthorizedInvoiceAsync(
            "RET-QTY-003",
            quantity: 10m,
            unitPrice: 10m
        );

        await using var db = CreateContext();
        var repo = new SalesReturnRepository(db, new FixedCurrentCompany(_companyId));

        var cancelled = BuildDraftReturn(invoiceId, "DEV-QTY-003");
        cancelled.AddLine(
            BuildLine(cancelled.Id, _tenantId, lineId, quantity: 4m, unitPrice: 10m),
            _createdBy
        );
        cancelled.Cancel(_createdBy);

        await repo.AddAsync(cancelled);
        await repo.SaveChangesAsync();

        var returned = await repo.GetReturnedBalanceByInvoiceDetailAsync(_tenantId, lineId);

        returned.HasSameAmounts(FiscalLineBalance.None).Should().BeTrue();
    }

    [Fact]
    public async Task Devolucion_historica_conserva_sus_importes_persistidos_y_el_saldo_parte_de_ellos()
    {
        // Fixture controlado (solo en el PostgreSQL efímero): una devolución autorizada cuya base fue
        // persistida por un cálculo anterior (0.68 en vez de la asignación vigente 0.67). Se lee sin
        // recalcular y el saldo pendiente parte de lo persistido: la última devolución liquida 0.33.
        var (invoiceId, lineId) = await SeedAuthorizedInvoiceAsync(
            "RET-HIST-001",
            quantity: 3m,
            unitPrice: 0.335m
        );
        var original = _seededLines[lineId];
        original.TaxableBase.Should().Be(1.005m);
        SalesTestReturnLines.Declared(original).TaxableBase.Should().Be(1.01m);

        Guid historicalId;
        decimal authorizedGrandTotal;
        await using (var db = CreateContext())
        {
            var repo = new SalesReturnRepository(db, new FixedCurrentCompany(_companyId));
            var historical = BuildDraftReturn(invoiceId, "DEV-HIST-001");
            historical.AddLine(BuildLine(historical.Id, _tenantId, lineId, 2m, 0.335m), _createdBy);
            historical.AddRefundAllocation(
                SalesReturnRefundAllocation.Create(
                    historical.Id,
                    _tenantId,
                    SalesReturnRefundMethod.Cash,
                    historical.GrandTotal
                ),
                _createdBy
            );
            historical.Authorize(_createdBy);
            await repo.AddAsync(historical);
            await repo.SaveChangesAsync();
            historicalId = historical.Id;
            authorizedGrandTotal = historical.AuthorizedGrandTotal!.Value;
        }
        await using (var db = CreateContext())
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE sales_return_details SET taxable_base = 0.68 WHERE return_id = {historicalId}"
            );

        await using var verifyDb = CreateContext();
        var verifyRepo = new SalesReturnRepository(verifyDb, new FixedCurrentCompany(_companyId));
        var loaded = await verifyRepo.GetByIdAsync(_tenantId, historicalId);
        loaded!.Lines.Single().TaxableBase.Should().Be(0.68m, "lo persistido no se recalcula");
        loaded.GrandTotal.Should().Be(authorizedGrandTotal, "la cabecera autorizada conserva su foto");

        var returned = await verifyRepo.GetReturnedBalanceByInvoiceDetailAsync(_tenantId, lineId);
        returned.TaxableBase.Should().Be(0.68m);
        var last = SalesReturnDetail.Create(
            Guid.NewGuid(),
            _tenantId,
            original,
            SalesTestReturnLines.Declared(original),
            returned,
            1m
        );
        last.TaxableBase.Should().Be(0.33m);
    }

    [Fact]
    public async Task Descuento_exacto_de_seis_decimales_se_conserva_y_se_devuelve_lo_declarado()
    {
        // Fixture controlado (solo PostgreSQL efímero): línea cuyo descuento exacto persistido tiene 6
        // decimales. PostgreSQL lo conserva (numeric(28,20)); la Nota de Crédito reembolsa lo declarado:
        // descuento r2(Σ bruto 30.004567) − base 30.00 = 0.00, de modo que Σ devuelto = saldo declarado.
        var (invoiceId, lineId) = await SeedAuthorizedInvoiceAsync("RET-HIST-DISC", quantity: 3m, unitPrice: 10m);
        await using (var db = CreateContext())
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE sales_invoice_details SET discount_amount = 0.004567 WHERE id = {lineId}"
            );

        SalesInvoiceDetail original;
        await using (var db = CreateContext())
            original = await db.SalesInvoiceDetails.AsNoTracking().Include(d => d.Taxes).SingleAsync(d => d.Id == lineId);
        original.DiscountAmount.Should().Be(0.004567m);

        foreach (var number in new[] { "DEV-HD-1", "DEV-HD-2", "DEV-HD-3" })
        {
            await using var db = CreateContext();
            var repo = new SalesReturnRepository(db, new FixedCurrentCompany(_companyId));
            var returned = await repo.GetReturnedBalanceByInvoiceDetailAsync(_tenantId, lineId);
            var salesReturn = BuildDraftReturn(invoiceId, number);
            salesReturn.AddLine(
                SalesReturnDetail.Create(salesReturn.Id, _tenantId, original, SalesTestReturnLines.Declared(original), returned, 1m),
                _createdBy
            );
            salesReturn.AddRefundAllocation(
                SalesReturnRefundAllocation.Create(salesReturn.Id, _tenantId, SalesReturnRefundMethod.Cash, salesReturn.GrandTotal),
                _createdBy
            );
            salesReturn.Authorize(_createdBy);
            await repo.AddAsync(salesReturn);
            await repo.SaveChangesAsync();
        }

        await using var verifyDb = CreateContext();
        var discounts = await verifyDb.SalesReturnDetails.AsNoTracking()
            .Where(d => d.OriginalInvoiceDetailId == lineId)
            .OrderBy(d => d.DiscountAmount)
            .Select(d => d.DiscountAmount)
            .ToListAsync();
        discounts.Should().Equal(0m, 0m, 0m);
        var total = await new SalesReturnRepository(verifyDb, new FixedCurrentCompany(_companyId))
            .GetReturnedBalanceByInvoiceDetailAsync(_tenantId, lineId);
        total.HasSameAmounts(SalesTestReturnLines.Declared(original)).Should().BeTrue("lo devuelto reproduce exactamente la línea original");
    }

    // ── AcquireReturnLockAsync — advisory lock por factura ────────────

    [Fact]
    public async Task AcquireReturnLockAsync_serializa_transacciones_para_la_misma_factura()
    {
        var (invoiceId, _) = await SeedAuthorizedInvoiceAsync("RET-LOCK-001");

        await using var dbA = CreateContext();
        await using var txA = await dbA.Database.BeginTransactionAsync();
        var repoA = new SalesReturnRepository(dbA, new FixedCurrentCompany(_companyId));
        await repoA.AcquireReturnLockAsync(_tenantId, invoiceId);

        var taskB = Task.Run(async () =>
        {
            await using var dbB = CreateContext();
            await using var txB = await dbB.Database.BeginTransactionAsync();
            var repoB = new SalesReturnRepository(dbB, new FixedCurrentCompany(_companyId));
            await repoB.AcquireReturnLockAsync(_tenantId, invoiceId);
            await txB.CommitAsync();
        });

        // Mientras A mantiene la transacción abierta (sin comitear), B debe quedar bloqueada.
        await Task.Delay(TimeSpan.FromMilliseconds(500));
        taskB
            .IsCompleted.Should()
            .BeFalse(
                because: "el advisory lock debe bloquear a B mientras A mantiene la transacción abierta para la misma factura"
            );

        await txA.CommitAsync(); // libera el advisory lock

        var completedInTime = await Task.WhenAny(taskB, Task.Delay(TimeSpan.FromSeconds(5)));
        completedInTime
            .Should()
            .Be(taskB, because: "B debe desbloquearse y completar apenas A libera el lock");
        await taskB;
    }

    [Fact]
    public async Task AcquireReturnLockAsync_no_bloquea_facturas_distintas()
    {
        var (invoiceIdA, _) = await SeedAuthorizedInvoiceAsync("RET-LOCK-002");
        var (invoiceIdB, _) = await SeedAuthorizedInvoiceAsync("RET-LOCK-003");

        await using var dbA = CreateContext();
        await using var txA = await dbA.Database.BeginTransactionAsync();
        var repoA = new SalesReturnRepository(dbA, new FixedCurrentCompany(_companyId));
        await repoA.AcquireReturnLockAsync(_tenantId, invoiceIdA); // sin comitear todavía

        await using var dbB = CreateContext();
        await using var txB = await dbB.Database.BeginTransactionAsync();
        var repoB = new SalesReturnRepository(dbB, new FixedCurrentCompany(_companyId));
        var lockTaskB = repoB.AcquireReturnLockAsync(_tenantId, invoiceIdB);

        var winner = await Task.WhenAny(lockTaskB, Task.Delay(TimeSpan.FromSeconds(3)));
        winner
            .Should()
            .Be(
                lockTaskB,
                because: "el advisory lock de una factura distinta no debe bloquearse por el lock de otra factura"
            );
        await lockTaskB;

        await txB.CommitAsync();
        await txA.CommitAsync();
    }

    private sealed class FixedCurrentTenant(Guid tenantId) : ICurrentTenant
    {
        public Guid TenantId => tenantId;
        public string? Slug => null;
    }

    private sealed class FixedCurrentCompany(Guid companyId) : ICurrentCompany
    {
        public Guid CompanyId => companyId;
        public bool IsAuthenticated => true;
        public bool HasCompanyContext => companyId != Guid.Empty;
    }

    private sealed class NoOpPublisher : IPublisher
    {
        public Task Publish(object notification, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task Publish<TNotification>(
            TNotification notification,
            CancellationToken cancellationToken = default
        )
            where TNotification : INotification => Task.CompletedTask;
    }
}
