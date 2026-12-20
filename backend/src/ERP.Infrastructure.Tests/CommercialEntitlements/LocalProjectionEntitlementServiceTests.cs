using ERP.Application.Access.Caching;
using ERP.Application.Modules.Integration;
using ERP.Application.Modules.Integration.Entitlements;
using ERP.Domain.CommercialEntitlements;
using ERP.Infrastructure.Access.Caching;
using ERP.Infrastructure.CommercialEntitlements;
using FluentAssertions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using StackExchange.Redis;

namespace ERP.Infrastructure.Tests.CommercialEntitlements;

/// <summary>
/// ZH-PLATFORM-F3 — caché de la proyección local: una lectura por versión, recarga desde la fuente
/// persistente con invalidación en curso, con versión nueva o si el almacén de versiones (Redis) falla;
/// Standalone y tenants exentos sin leer datos; la vigencia se evalúa con el reloj en cada lectura.
/// </summary>
public sealed class LocalProjectionEntitlementServiceTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly DateTime Now = new(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);

    private sealed class FixedClock(DateTime now) : TimeProvider
    {
        public DateTime Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => new(Now);
    }

    private sealed class FixedMode(DeploymentMode mode, params Guid[] exempt) : IDeploymentModeProvider
    {
        public DeploymentMode Mode { get; } = mode;
        public TimeSpan Contingency => TimeSpan.FromHours(72);
        public IReadOnlySet<Guid> ExemptTenantIds { get; } = exempt.ToHashSet();
    }

    private sealed class CountingStore(TenantEntitlementProjection? projection) : ITenantEntitlementProjectionStore
    {
        public int Reads { get; private set; }
        public TenantEntitlementProjection? Projection { get; set; } = projection;

        public Task<TenantEntitlementProjection?> GetAsync(Guid tenantId, CancellationToken cancellationToken = default)
        {
            Reads++;
            return Task.FromResult(Projection);
        }

        public Task<EntitlementPublishOutcome> PublishAsync(TenantEntitlementProjection candidate, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private static TenantEntitlementProjection Projection(CommercialStatus status, DateTime expires) =>
        TenantEntitlementProjection.Create(Tenant, 1, "1.0", "sha256:x", status, ["products.catalog"], ["products.catalog"],
            new CommercialLimits(null, null, null, null), Now.AddHours(-1), expires, Now, "sha256:c", "sha256:e", "platform", Guid.NewGuid(), null);

    private static LocalProjectionEntitlementService Service(
        IDeploymentModeProvider mode,
        CountingStore store,
        PermissionsCacheVersionStore versions,
        TimeProvider clock
    ) =>
        new(mode, store, versions, new MemoryCache(new MemoryCacheOptions()), clock, NullLoggerFactory.Instance);

    [Fact]
    public async Task Una_lectura_por_version_y_recarga_con_invalidacion_en_curso_o_version_nueva()
    {
        var versions = new PermissionsCacheVersionStore();
        var store = new CountingStore(Projection(CommercialStatus.Active, Now.AddHours(47)));
        var service = Service(new FixedMode(DeploymentMode.ManagedSaaS), store, versions, new FixedClock(Now));

        (await service.GetSnapshotAsync(Tenant)).State.Should().Be(CommercialAccessState.Active);
        await service.GetSnapshotAsync(Tenant);
        store.Reads.Should().Be(1, "caché por versión");

        var scope = PermissionsCacheScope.Entitlements(Tenant).Key;
        await versions.BeginAsync(scope);
        store.Projection = Projection(CommercialStatus.Suspended, Now.AddHours(47));
        (await service.GetSnapshotAsync(Tenant)).State.Should().Be(CommercialAccessState.Suspended, "invalidación en curso: fuente persistente");
        (await service.GetSnapshotAsync(Tenant)).State.Should().Be(CommercialAccessState.Suspended);
        store.Reads.Should().Be(3, "sin confirmar la invalidación nunca se reutiliza la caché");

        await versions.CompleteAsync(scope);
        await service.GetSnapshotAsync(Tenant);
        await service.GetSnapshotAsync(Tenant);
        store.Reads.Should().Be(4, "versión nueva: una recarga y vuelve a cachear");
    }

    [Fact]
    public async Task Fallo_del_almacen_de_versiones_lee_siempre_la_fuente_persistente()
    {
        var redis = new Mock<IConnectionMultiplexer>();
        redis.Setup(r => r.GetDatabase(It.IsAny<int>(), It.IsAny<object?>()))
            .Throws(new RedisConnectionException(ConnectionFailureType.UnableToConnect, "down"));
        var store = new CountingStore(Projection(CommercialStatus.Active, Now.AddHours(47)));
        var service = Service(new FixedMode(DeploymentMode.ManagedSaaS), store, new PermissionsCacheVersionStore(redis.Object), new FixedClock(Now));

        await service.GetSnapshotAsync(Tenant);
        store.Projection = Projection(CommercialStatus.Suspended, Now.AddHours(47));
        (await service.GetSnapshotAsync(Tenant)).State.Should().Be(CommercialAccessState.Suspended);
        store.Reads.Should().Be(2);
    }

    [Fact]
    public async Task La_vigencia_se_evalua_con_el_reloj_aunque_la_proyeccion_este_en_cache()
    {
        var clock = new FixedClock(Now);
        var store = new CountingStore(Projection(CommercialStatus.Active, Now.AddHours(1)));
        var service = Service(new FixedMode(DeploymentMode.ManagedSaaS), store, new PermissionsCacheVersionStore(), clock);

        (await service.GetSnapshotAsync(Tenant)).State.Should().Be(CommercialAccessState.Active);
        clock.Now = Now.AddHours(2);
        (await service.GetSnapshotAsync(Tenant)).State.Should().Be(CommercialAccessState.Contingency);
        clock.Now = Now.AddHours(80);
        (await service.GetSnapshotAsync(Tenant)).State.Should().Be(CommercialAccessState.Expired);
        store.Reads.Should().Be(1);
    }

    [Fact]
    public async Task Standalone_y_tenant_exento_no_leen_datos_ni_restringen()
    {
        var store = new CountingStore(null);
        (await Service(new FixedMode(DeploymentMode.Standalone), store, new PermissionsCacheVersionStore(), TimeProvider.System)
                .GetSnapshotAsync(Tenant))
            .IsUnrestricted.Should().BeTrue();
        (await Service(new FixedMode(DeploymentMode.ManagedSaaS, Tenant), store, new PermissionsCacheVersionStore(), TimeProvider.System)
                .GetSnapshotAsync(Tenant))
            .IsUnrestricted.Should().BeTrue();
        store.Reads.Should().Be(0);

        (await Service(new FixedMode(DeploymentMode.ManagedSaaS), store, new PermissionsCacheVersionStore(), TimeProvider.System)
                .GetSnapshotAsync(Tenant))
            .State.Should().Be(CommercialAccessState.Missing);
    }
}
