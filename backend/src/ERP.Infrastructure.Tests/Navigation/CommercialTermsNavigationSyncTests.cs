using ERP.Application.Common;
using ERP.Domain.Navigation.Entities;
using ERP.Infrastructure.Persistence;
using ERP.Infrastructure.Persistence.Navigation;
using FluentAssertions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Testcontainers.PostgreSql;

namespace ERP.Infrastructure.Tests.Navigation;

[Trait("Category", "PostgreSql")]
public sealed class CommercialTermsNavigationSyncTests
{
    [Fact]
    public async Task Official_sync_moves_stable_id_deactivates_retired_items_and_is_idempotent()
    {
        await using var postgres = new PostgreSqlBuilder().WithImage("postgres:16-alpine")
            .WithDatabase("navigation_test").WithUsername("erp").WithPassword("isolated_test_secret").Build();
        await postgres.StartAsync();
        var options = new DbContextOptionsBuilder<ErpDbContext>().UseNpgsql(postgres.GetConnectionString()).Options;
        await using var db = new ErpDbContext(options, new TestTenant(), new NoOpPublisher(), new TestCompany());
        await db.Database.MigrateAsync();
        var sync = new NavigationSyncService(db, NullLogger<NavigationSyncService>.Instance);
        await sync.SyncAsync();
        var paymentId = Guid.Parse("a1000000-0000-4000-9000-000000000103");
        var payment = await db.UiNavItems.SingleAsync(n => n.Id == paymentId);
        var suppliers = await db.UiNavGroups.SingleAsync(g => g.Code == "suppliers");
        var categoryId = Guid.Parse("3ac9c729-c29b-4e88-a1eb-b0d8073828c2");
        var creditId = Guid.Parse("b2000000-0000-4000-9000-000000000001");
        db.UiNavItems.Add(UiNavItem.Create(categoryId, suppliers.Id, "/suppliers/commercial-terms-group",
            "app.nav.item.settings.commercialTermsGroup", 40, "suppliers", null, null, null));
        db.UiNavItems.Add(UiNavItem.Create(creditId, suppliers.Id, "/suppliers/credit-terms",
            "app.nav.item.finance.creditTerms", 20, "suppliers", "finance.view", null, null, parentItemId: categoryId));
        payment.SyncFrom(suppliers.Id, "/suppliers/payment-terms", payment.LabelKey, 10,
            "suppliers", payment.PermissionKey, payment.PermissionKeysAnyJson, categoryId);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        await sync.SyncAsync();
        db.ChangeTracker.Clear();
        var resolvedFavorite = await db.UiNavItems.SingleAsync(n => n.Id == paymentId);
        resolvedFavorite.RoutePath.Should().Be("/settings/catalogs/payment-terms");
        resolvedFavorite.IsActive.Should().BeTrue();
        resolvedFavorite.ParentItemId.Should().Be(Guid.Parse("9c7a1e20-0000-4000-8000-000000000001"));
        (await db.UiNavItems.Where(n => n.Id == creditId || n.Id == categoryId).ToListAsync())
            .Should().OnlyContain(n => !n.IsActive);
        (await db.UiNavItems.CountAsync(n => n.IsActive && n.LabelKey == resolvedFavorite.LabelKey)).Should().Be(1);
        await sync.SyncAsync();
        db.ChangeTracker.HasChanges().Should().BeFalse();
    }
    private sealed class TestTenant : ICurrentTenant { public Guid TenantId => Guid.Empty; public string? Slug => null; }
    private sealed class TestCompany : ICurrentCompany
    {
        public Guid CompanyId => Guid.Empty;
        public bool IsAuthenticated => false;
        public bool HasCompanyContext => false;
    }
    private sealed class NoOpPublisher : IPublisher
    {
        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
            where TNotification : INotification => Task.CompletedTask;
    }
}
