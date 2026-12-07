using ERP.Application.Common;
using ERP.Domain.Branches.Entities;
using ERP.Domain.Common;
using ERP.Domain.MasterData.Entities;
using ERP.Domain.Modules.Caja.Entities;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Company.Enums;
using ERP.Domain.Modules.Sales.Entities;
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
/// Suite de integración (PostgreSQL 16 real vía Testcontainers) — regresión del bug de impuestos
/// duplicados en <c>sales_invoice_detail_taxes</c> (Lote 1, Fase 1). Causa raíz confirmada:
/// <see cref="SalesInvoiceRepository.GetByIdAsync"/> incluía <c>Lines</c> pero NO
/// <c>Lines.Taxes</c> — cuando <c>AuthorizeSalesInvoiceHandler</c> recargaba la factura y volvía a
/// llamar <see cref="SalesInvoiceDetail.ApplyTaxes"/> sobre una línea ya persistida (para
/// "recalcular impuestos con nombres actualizados"), EF Core no tenía trackeada la fila de impuesto
/// ya existente en BD: <c>UpsertTaxRow</c> hacía <c>_taxes.RemoveAll(...)</c> sobre una colección
/// vacía (nunca cargada) y luego <c>_taxes.Add(...)</c> con un Id nuevo — SaveChanges insertaba una
/// segunda fila sin borrar la primera. El fix agrega <c>.ThenInclude(l =&gt; l.Taxes)</c> a
/// <c>GetByIdAsync</c>, para que la colección quede trackeada y <c>RemoveAll</c> marque la fila vieja
/// para DELETE antes del INSERT de la nueva.
/// </summary>
[Trait("Category", "PostgreSql")]
public sealed class SalesInvoiceDetailTaxDuplicationIntegrationTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("erp_sales_tax_dup_test")
        .WithUsername("erp")
        .WithPassword("erp_test_secret")
        .Build();

    private Guid _tenantId;
    private Guid _companyId;
    private Guid _branchId;
    private Guid _customerId;
    private Guid _cashSessionId;
    private Guid _createdBy;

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
            // Mismo interceptor que la DI de producción (ERP.Infrastructure/DependencyInjection.cs):
            // sin él, un hijo NUEVO (aquí, la fila de SalesInvoiceDetailTax que ApplyTaxes agrega vía
            // UpsertTaxRow) añadido a un agregado YA TRACKEADO (SalesInvoice recargado por
            // GetByIdAsync) queda mal clasificado como Modified en vez de Added — con Guid como PK
            // (client-generated, no database-generated), EF no puede distinguir "nuevo" de
            // "existente" solo por el valor de la clave, y termina emitiendo un UPDATE que falla con
            // DbUpdateConcurrencyException contra el xmin del agregado raíz. No relacionado con el
            // bug de impuestos duplicados que este archivo prueba — es infraestructura de tracking
            // ya existente que el test necesita replicar para reflejar el comportamiento real de
            // AuthorizeSalesInvoiceHandler (que sí resuelve ErpDbContext con este interceptor).
            .AddInterceptors(
                new ERP.Infrastructure.Persistence.Interceptors.NewChildEntityTrackingInterceptor()
            )
            .Options;

        return new ErpDbContext(
            options,
            new FixedCurrentTenant(_tenantId),
            new NoOpPublisher(),
            new FixedCurrentCompany(_companyId)
        );
    }

    /// <summary>Crea y persiste un Draft con una línea con IVA &gt; 0% (15%, tasa real — no el 0%
    /// que ocultaba el bug en dev) ya con impuestos aplicados una vez, igual que
    /// <c>SalesLineBuilder</c> lo hace al crear el borrador.</summary>
    private async Task<Guid> SeedDraftWithVatLineAsync(
        string invoiceNumber,
        decimal unitPrice = 100m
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
            emissionType: EmissionType.Physical
        );

        var line = SalesInvoiceDetail.Create(
            inv.Id,
            _tenantId,
            "Producto con IVA real",
            quantity: 1,
            unitPrice: unitPrice,
            vatCode: "4",
            uomCode: "UNIT"
        );
        // Simula lo que SalesLineBuilder hace al crear el Draft: primera aplicación de impuestos.
        line.ApplyTaxes("4", 15m, "IVA 15%", null, 0m, null);
        inv.ReplaceLines(new[] { line }, SalesTestFiscalScale.Maximum, _createdBy);

        var payment = SalesInvoicePayment.Create(
            inv.Id,
            _tenantId,
            Guid.NewGuid(),
            "01",
            "Efectivo",
            inv.Lines.Single().TaxInclusiveTotal
        );
        inv.ReplacePayments(new[] { payment }, _createdBy);

        db.SalesInvoices.Add(inv);
        await db.SaveChangesAsync();

        return inv.Id;
    }

    /// <summary>Cuenta filas de <c>sales_invoice_detail_taxes</c> agrupadas por
    /// (sales_invoice_detail_id, tax_code) para la línea dada — el SQL de verificación post-fix
    /// pedido en el ticket (máximo 1 fila por grupo).</summary>
    private async Task<int> CountVatRowsForLineAsync(Guid lineId)
    {
        await using var db = CreateContext();
        return await db
            .Database.SqlQuery<int>(
                $"SELECT COUNT(*)::int AS \"Value\" FROM sales_invoice_detail_taxes WHERE sales_invoice_detail_id = {lineId} AND tax_code = '2'"
            )
            .SingleAsync();
    }

    [Fact]
    public async Task Recargar_la_linea_y_reaplicar_ApplyTaxes_una_segunda_vez_no_duplica_la_fila_de_IVA()
    {
        // Reproduce exactamente el escenario del bug: Draft ya persistido con 1 fila de IVA (creada
        // arriba, simulando SalesLineBuilder), luego Authorize recarga la factura y vuelve a llamar
        // ApplyTaxes (AuthorizeSalesUseCases.cs "recalcular impuestos con nombres actualizados").
        var invoiceId = await SeedDraftWithVatLineAsync("TAX-DUP-001");

        await using var db1 = CreateContext();
        var repo1 = new SalesInvoiceRepository(db1, new FixedCurrentCompany(_companyId));
        var reloaded = await repo1.GetByIdAsync(_tenantId, invoiceId);
        reloaded.Should().NotBeNull();
        var lineId = reloaded!.Lines.Single().Id;

        // Precondición: tras el primer guardado, ya hay exactamente 1 fila de IVA.
        (await CountVatRowsForLineAsync(lineId))
            .Should()
            .Be(1);

        // Segunda invocación de ApplyTaxes sobre la línea recargada y recálculo del documento —
        // mismo patrón que AuthorizeSalesInvoiceHandler (ADR-053).
        reloaded.Lines.Single().ApplyTaxes("4", 15m, "IVA 15% (recalculado)", null, 0m, null);
        reloaded.RecalculateFiscalAmounts(SalesTestFiscalScale.Maximum);
        await repo1.SaveChangesAsync();

        // Verificación a nivel de dominio (tras SaveChanges, en el mismo contexto).
        reloaded.Lines.Single().Taxes.Should().ContainSingle(t => t.TaxCode == "2");

        // Verificación a nivel de BD — SQL de verificación post-fix del ticket: máximo 1 fila por
        // grupo (sales_invoice_detail_id, tax_code).
        (await CountVatRowsForLineAsync(lineId))
            .Should()
            .Be(1);

        // Recargar en un contexto completamente nuevo confirma la cardinalidad persistida.
        await using var db2 = CreateContext();
        var repo2 = new SalesInvoiceRepository(db2, new FixedCurrentCompany(_companyId));
        var reReloaded = await repo2.GetByIdAsync(_tenantId, invoiceId);
        reReloaded!.Lines.Single().Taxes.Should().ContainSingle(t => t.TaxCode == "2");
        reReloaded.Lines.Single().VatAmount.Should().Be(15m);
    }

    [Fact]
    public async Task Autorizar_via_SalesInvoice_Authorize_deja_exactamente_una_fila_de_IVA_por_linea()
    {
        // Cubre el flujo completo de dominio (Create draft → Authorize), no solo ApplyTaxes suelto.
        var invoiceId = await SeedDraftWithVatLineAsync("TAX-DUP-002");

        await using var db = CreateContext();
        var repo = new SalesInvoiceRepository(db, new FixedCurrentCompany(_companyId));
        var inv = await repo.GetByIdAsync(_tenantId, invoiceId);
        inv.Should().NotBeNull();
        var lineId = inv!.Lines.Single().Id;

        // Mismos pasos que AuthorizeSalesInvoiceHandler antes de Authorize(): re-aplica la
        // configuración del catálogo y recalcula el documento (ADR-053).
        inv.Lines.Single().ApplyTaxes("4", 15m, "IVA 15%", null, 0m, null);
        inv.RecalculateFiscalAmounts(SalesTestFiscalScale.Maximum);
        inv.Authorize(_createdBy, cashApplied: inv.Lines.Single().TaxInclusiveTotal);
        await repo.SaveChangesAsync();

        (await CountVatRowsForLineAsync(lineId)).Should().Be(1);
    }

    // ── ADR-053: persistencia y recuperación de importes ────────────────────────────────

    [Fact]
    public async Task Borrador_calculado_por_documento_se_recupera_igual_y_su_recalculo_es_determinista()
    {
        Guid invoiceId;
        await using (var db = CreateContext())
        {
            var inv = SalesInvoice.CreateDraft(
                _tenantId,
                _companyId,
                _branchId,
                _customerId,
                CustomerSnapshot.Create("Cliente Test", "1710034065", "05"),
                invoiceNumber: "EH-DOC-001",
                issueDate: new DateOnly(2026, 11, 30),
                createdBy: _createdBy,
                paymentTerm: PaymentTermSnapshot.Create(Guid.NewGuid(), "Contado", 1, 0),
                cashSessionId: _cashSessionId,
                emissionType: EmissionType.Physical
            );
            var lines = new[] { 0.10m, 0.10m, 2.4348m }
                .Select(price =>
                {
                    var line = SalesInvoiceDetail.Create(inv.Id, _tenantId, "Producto", 1, price, "4", "UNIT");
                    line.ApplyTaxes("4", 15m, "IVA 15%", null, 0m, null);
                    return line;
                })
                .ToList();
            inv.ReplaceLines(lines, SalesTestFiscalScale.Maximum, _createdBy);
            db.SalesInvoices.Add(inv);
            await db.SaveChangesAsync();
            invoiceId = inv.Id;
        }

        await using var reloadDb = CreateContext();
        var repo = new SalesInvoiceRepository(reloadDb, new FixedCurrentCompany(_companyId));
        var reloaded = (await repo.GetByIdAsync(_tenantId, invoiceId))!;
        var ordered = reloaded.Lines.OrderBy(l => l.SortOrder).ToList();

        // ADR-053 §20: PostgreSQL (numeric(28,20)) devuelve exactamente los importes exactos de cada línea;
        // la proyección declarada reparte r2(Σ IVA exacto 0.39522) = 0.40 como 0.02 / 0.01 / 0.37.
        ordered.Select(l => (l.TaxableBase, l.VatAmount)).Should()
            .Equal((0.10m, 0.015m), (0.10m, 0.015m), (2.4348m, 0.36522m));
        reloaded.FiscalDocument().Lines.Select(l => (l.TaxableBase, l.TotalTax)).Should()
            .Equal((0.10m, 0.02m), (0.10m, 0.01m), (2.43m, 0.37m));
        (reloaded.Subtotal, reloaded.TotalVat, reloaded.GrandTotal).Should().Be((2.63m, 0.40m, 3.03m));
        ordered.Should().OnlyContain(l => l.Taxes.All(t => t.TaxableBase == l.TaxableBase));

        reloaded.RecalculateFiscalAmounts(SalesTestFiscalScale.Maximum);
        ordered.Select(l => (l.TaxableBase, l.VatAmount)).Should()
            .Equal((0.10m, 0.015m), (0.10m, 0.015m), (2.4348m, 0.36522m));
        (reloaded.Subtotal, reloaded.TotalVat, reloaded.GrandTotal).Should().Be((2.63m, 0.40m, 3.03m));
    }

    [Fact]
    public async Task Importes_exactos_en_el_limite_de_capacidad_se_guardan_y_leen_sin_perdida()
    {
        // ADR-053 §20 — máximo admitido por la política (precio 6, cantidad 6, descuento 2) con una tarifa
        // de 2 decimales: el IVA exacto usa los 20 decimales de numeric(28,20) y supera 10^6.
        var scale = new FiscalOperationalScale(6, 6, 2);
        Guid invoiceId;
        (decimal Discount, decimal Base, decimal Vat, decimal Total) expected;
        await using (var db = CreateContext())
        {
            var inv = SalesInvoice.CreateDraft(
                _tenantId,
                _companyId,
                _branchId,
                _customerId,
                CustomerSnapshot.Create("Cliente Test", "1710034065", "05"),
                invoiceNumber: "EH-EXACT-001",
                issueDate: new DateOnly(2026, 12, 4),
                createdBy: _createdBy,
                paymentTerm: PaymentTermSnapshot.Create(Guid.NewGuid(), "Contado", 1, 0),
                cashSessionId: _cashSessionId,
                emissionType: EmissionType.Physical
            );
            var line = SalesInvoiceDetail.Create(inv.Id, _tenantId, "Producto", 999.999999m, 9999.999999m, "4", "UNIT", discountPct: 12.37m);
            line.ApplyTaxes("4", 14.37m, "IVA 14.37%", null, 0m, null);
            inv.ReplaceLines([line], scale, _createdBy);
            DecimalScale.Decimals(line.VatAmount).Should().Be(FiscalPrecision.ExactAmount);
            expected = (line.DiscountAmount, line.TaxableBase, line.VatAmount, line.TaxInclusiveTotal);
            db.SalesInvoices.Add(inv);
            await db.SaveChangesAsync();
            invoiceId = inv.Id;
        }

        await using var reloadDb = CreateContext();
        var reloaded = (await new SalesInvoiceRepository(reloadDb, new FixedCurrentCompany(_companyId))
            .GetByIdAsync(_tenantId, invoiceId))!;
        var persisted = reloaded.Lines.Single();

        (persisted.DiscountAmount, persisted.TaxableBase, persisted.VatAmount, persisted.TaxInclusiveTotal)
            .Should().Be(expected, "PostgreSQL devuelve exactamente el importe exacto calculado");
        reloaded.GrandTotal.Should().Be(
            Math.Round(expected.Base, FiscalPrecision.TaxAmount, MidpointRounding.AwayFromZero)
                + Math.Round(expected.Vat, FiscalPrecision.TaxAmount, MidpointRounding.AwayFromZero)
        );
    }

    [Fact]
    public async Task Factura_historica_conserva_exactamente_sus_importes_persistidos_sin_recalcular()
    {
        var invoiceId = await SeedDraftWithVatLineAsync("EH-HIST-001", unitPrice: 0.30m);
        await using (var db = CreateContext())
        {
            var repo = new SalesInvoiceRepository(db, new FixedCurrentCompany(_companyId));
            var inv = (await repo.GetByIdAsync(_tenantId, invoiceId))!;
            inv.Authorize(_createdBy, cashApplied: inv.GrandTotal);
            await repo.SaveChangesAsync();
        }

        // Documento emitido con el cálculo anterior a ADR-053 (descuento con 6 decimales e IVA por
        // línea sobre la base redondeada): se fijan en PostgreSQL exactamente esos valores persistidos.
        await using (var legacy = CreateContext())
        {
            var lineId = await legacy.SalesInvoiceDetails
                .Where(l => l.InvoiceId == invoiceId).Select(l => l.Id).SingleAsync();
            await legacy.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE sales_invoice_details SET discount_amount = 0.003450, discount_pct = 1.15, vat_amount = 0.05 WHERE id = {lineId}"
            );
            await legacy.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE sales_invoice_detail_taxes SET taxable_base = 0.30, tax_amount = 0.05 WHERE sales_invoice_detail_id = {lineId} AND tax_code = '2'"
            );
            await legacy.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE sales_invoices SET authorized_subtotal = 0.30, authorized_total_discount = 0.00, authorized_total_tax = 0.05, authorized_grand_total = 0.35 WHERE id = {invoiceId}"
            );
        }

        await using var readDb = CreateContext();
        var reader = new SalesInvoiceRepository(readDb, new FixedCurrentCompany(_companyId));
        var historic = (await reader.GetByIdAsync(_tenantId, invoiceId))!;
        var line = historic.Lines.Single();

        line.DiscountAmount.Should().Be(0.003450m);
        line.TaxableBase.Should().Be(0.30m, "la base sale de la fila de IVA persistida, no de un recálculo");
        line.VatAmount.Should().Be(0.05m);
        (line.TaxableBase + line.DiscountAmount).Should().Be(0.303450m);
        line.TaxInclusiveTotal.Should().Be(0.35m);
        (historic.Subtotal, historic.TotalDiscount, historic.TotalTax, historic.GrandTotal)
            .Should().Be((0.30m, 0.00m, 0.05m, 0.35m));
        readDb.ChangeTracker.HasChanges().Should().BeFalse("consultar un documento histórico no lo modifica");
        var recalculate = () => historic.RecalculateFiscalAmounts(SalesTestFiscalScale.Maximum);
        recalculate.Should().Throw<ERP.Domain.Exceptions.DomainRuleViolationException>();
    }

    /// <summary>
    /// ADR-053 — regresión del HTTP 500 del historial (GET /api/v1/sales): el listado y el reporte
    /// diario cargaban <c>Lines</c> sin <c>Lines.Taxes</c>; un borrador (sin totales autorizados)
    /// proyecta su total desde las filas de impuestos persistidas y fallaba con la invariante de IVA.
    /// La factura autorizada conserva su total congelado (Authorized*), sin recalcular.
    /// </summary>
    [Fact]
    public async Task Listado_y_reporte_diario_cargan_impuestos_de_linea_para_borradores_y_autorizadas()
    {
        var draftId = await SeedDraftWithVatLineAsync("LIST-DRAFT-001", unitPrice: 2.4348m);
        var authorizedId = await SeedDraftWithVatLineAsync("LIST-AUTH-001", unitPrice: 0.30m);
        await using (var db = CreateContext())
        {
            var repo = new SalesInvoiceRepository(db, new FixedCurrentCompany(_companyId));
            var inv = (await repo.GetByIdAsync(_tenantId, authorizedId))!;
            inv.Authorize(_createdBy, cashApplied: inv.GrandTotal);
            await repo.SaveChangesAsync();
        }

        await using var detailDb = CreateContext();
        var detailRepo = new SalesInvoiceRepository(detailDb, new FixedCurrentCompany(_companyId));
        var draftTotal = (await detailRepo.GetByIdAsync(_tenantId, draftId))!.GrandTotal;
        var authorizedTotal = (await detailRepo.GetByIdAsync(_tenantId, authorizedId))!.GrandTotal;

        await using var listDb = CreateContext();
        var listRepo = new SalesInvoiceRepository(listDb, new FixedCurrentCompany(_companyId));
        var (items, total) = await listRepo.GetPagedAsync(_tenantId, null, null, 1, 25);
        total.Should().Be(2);
        items.Single(i => i.Id == draftId).GrandTotal.Should().Be(draftTotal).And.Be(2.80m);
        items.Single(i => i.Id == authorizedId).GrandTotal.Should().Be(authorizedTotal);

        await using var reportDb = CreateContext();
        var report = await new SalesInvoiceRepository(reportDb, new FixedCurrentCompany(_companyId))
            .GetForDailyReportAsync(_tenantId, new DateOnly(2026, 7, 25), new DateOnly(2026, 7, 25));
        report.Select(i => (i.Id, i.Subtotal, i.TotalVat, i.GrandTotal)).Should().BeEquivalentTo(
            items.Select(i => (i.Id, i.Subtotal, i.TotalVat, i.GrandTotal))
        );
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
