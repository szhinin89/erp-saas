using ERP.Domain.Modules.Purchases.Entities;
using ERP.Domain.Modules.Purchases.Enums;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.SriCatalogs.Enums;
using ERP.Infrastructure.Persistence.Repositories.Purchases;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Tests.Modules.Purchases;

public sealed partial class PurchaseRetentionConfirmIntegrationTests
{
    [Theory]
    [InlineData("service", 20)]
    [InlineData("manual", 20)]
    [InlineData("external", 23)]
    [InlineData("ice", 1)]
    [InlineData("irbpnr", 1)]
    public async Task Inventory_posting_guard_preserves_draft_and_all_economic_tables(string scenario, decimal difference)
    {
        var (invoiceId, _, serviceLineId) = scenario is "ice" or "irbpnr"
            ? await SeedXmlTransportDraftAsync()
            : await SeedProductAndServiceWithGlobalWarehouseAsync(20m);
        string original;
        string description;
        await using (var db = CreateContext())
        {
            var invoice = (await new PurchaseInvoiceRepository(db, new FixedCurrentCompany(_companyId))
                .GetByIdAsync(_tenantId, invoiceId))!;
            var service = invoice.Lines.Single(l => l.Id == serviceLineId);
            description = service.Description;
            if (scenario == "manual")
                typeof(PurchaseInvoiceDetail).GetProperty(nameof(PurchaseInvoiceDetail.ItemId))!.SetValue(service, null);
            if (scenario == "external")
            {
                var natures = (await db.Set<Item>().ToListAsync()).ToDictionary(i => i.Id, i => i.Nature);
                invoice.ReplaceCostDistribution(new PurchaseCostDistributionChange(Guid.NewGuid(), 0,
                    PurchaseCostType.OtherCost, 3m, [serviceLineId], null), natures, _userId);
            }
            if (scenario is "ice" or "irbpnr")
            {
                service.ReconcileXmlTaxes([
                    PurchaseInvoiceDetailTax.Create(service.Id, _tenantId, "2", "4", "IVA", 15m,
                        SriTaxCalculationType.Percentage, scenario == "ice" ? 11m : 10m, 1.5m, PurchaseTaxSource.Xml),
                    PurchaseInvoiceDetailTax.Create(service.Id, _tenantId, scenario == "ice" ? "3" : "5",
                        scenario == "ice" ? "3054" : "5001", scenario, 10m,
                        SriTaxCalculationType.Percentage, 10m, 1m, PurchaseTaxSource.Xml)
                ]);
                db.Set<PurchaseInvoiceDetailTax>().AddRange(service.Taxes);
            }
            invoice.ReplaceDraftPaymentSchedule([(1, IssueDate, invoice.GrandTotal, "Conservar")]);
            db.Set<PurchasePaymentSchedule>().AddRange(invoice.PaymentSchedules);
            await db.SaveChangesAsync();
        }
        original = await PostingGuardDraftSnapshotAsync(invoiceId);

        await using var confirmation = CreateWiredContext();
        var result = await IvaZeroConfirmHandler(confirmation).Handle(
            new ERP.Application.Modules.Purchases.UseCases.ConfirmPurchaseCommand(invoiceId, Retention: VatIntent()),
            CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain(description).And.Contain($"{difference:F2}");
        ShouldBeUntouchedDraft(await ReadAsync(invoiceId));
        await using var verify = CreateContext();
        (await PostingGuardDraftSnapshotAsync(invoiceId)).Should().Be(original);
        (await verify.AccountingPostings.CountAsync(p => p.SourceEventId == invoiceId)).Should().Be(0);
    }

    private async Task<string> PostingGuardDraftSnapshotAsync(Guid invoiceId)
    {
        await using var db = CreateContext();
        await new PurchaseInvoiceRepository(db, new FixedCurrentCompany(_companyId))
            .GetByIdAsync(_tenantId, invoiceId);
        // Todas las columnas persistidas del grafo; sin propiedades calculadas ni navegaciones cíclicas.
        return System.Text.Json.JsonSerializer.Serialize(db.ChangeTracker.Entries()
            .OrderBy(e => e.Metadata.Name).ThenBy(e => string.Join("/", e.Metadata.FindPrimaryKey()!.Properties
                .Select(p => e.Property(p.Name).CurrentValue!.ToString())))
            .Select(e => new { Table = e.Metadata.Name, Values = e.Properties.OrderBy(p => p.Metadata.Name)
                .ToDictionary(p => p.Metadata.Name, p => p.CurrentValue) }));
    }
}
