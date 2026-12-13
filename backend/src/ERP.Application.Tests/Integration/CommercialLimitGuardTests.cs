using System.Text.Json;
using ERP.Application.Common;
using ERP.Application.Modules.Integration.Entitlements;
using ERP.Domain.CommercialEntitlements;
using ERP.Domain.Kernel;
using FluentAssertions;

namespace ERP.Application.Tests.Integration;

/// <summary>
/// ZH-PLATFORM-F4-A — control cuantitativo único (<see cref="CommercialLimitGuard"/>) y validación,
/// forma canónica y hashes de los límites publicados. La concurrencia, el bloqueo y los conteos reales
/// se prueban sobre PostgreSQL en <c>CommercialLimitsHttpTests</c>.
/// </summary>
public sealed class CommercialLimitGuardTests
{
    private static readonly DateTime Now = new(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Tenant = Guid.NewGuid();

    // ── Dobles ────────────────────────────────────────────────────────────────────────────────

    private sealed class ModeProvider(DeploymentMode mode, params Guid[] exempt) : IDeploymentModeProvider
    {
        public DeploymentMode Mode { get; } = mode;
        public TimeSpan Contingency => TimeSpan.FromHours(72);
        public IReadOnlySet<Guid> ExemptTenantIds { get; } = exempt.ToHashSet();
    }

    private sealed class FixedClock(DateTime now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(now);
    }

    private sealed class Usage : ICommercialUsageStore
    {
        public TenantEntitlementProjection? Projection { get; set; }
        public CommercialUsage Current { get; set; } = new(0, 0, 0, 0);
        public bool UserSeat { get; set; } = true;
        public int Locks { get; private set; }
        public int Reads { get; private set; }

        public Task AcquireTenantLockAsync(Guid tenantId, CancellationToken cancellationToken = default)
        {
            Locks++;
            return Task.CompletedTask;
        }

        public Task<TenantEntitlementProjection?> GetProjectionAsync(Guid tenantId, CancellationToken cancellationToken = default)
        {
            Reads++;
            return Task.FromResult(Projection);
        }

        public Task<CommercialUsage> CountAsync(Guid tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Current);

        public Task<bool> WouldConsumeUserSeatAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken = default) =>
            Task.FromResult(UserSeat);
    }

    private sealed class UnitOfWork(bool active) : IUnitOfWork
    {
        public bool HasActiveTransaction { get; private set; } = active;
        public int Commits { get; private set; }
        public int Rollbacks { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);

        public void ClearChangeTracker() { }

        public Task BeginTransactionAsync(CancellationToken cancellationToken = default)
        {
            HasActiveTransaction = true;
            return Task.CompletedTask;
        }

        public Task CommitAsync(CancellationToken cancellationToken = default)
        {
            Commits++;
            HasActiveTransaction = false;
            return Task.CompletedTask;
        }

        public Task RollbackAsync(CancellationToken cancellationToken = default)
        {
            Rollbacks++;
            HasActiveTransaction = false;
            return Task.CompletedTask;
        }

        public Task ExecuteInTransactionAsync(Func<CancellationToken, Task> operation, CancellationToken cancellationToken = default) =>
            operation(cancellationToken);
    }

    private static TenantEntitlementProjection Projection(
        CommercialLimits limits,
        CommercialStatus status = CommercialStatus.Active,
        DateTime? expires = null
    ) =>
        TenantEntitlementProjection.Create(Tenant, 1, "1.0", "sha256:x", status, [], [], limits,
            Now.AddHours(-1), expires ?? Now.AddHours(47), Now, "sha256:c", "sha256:e", "platform", Guid.NewGuid(), null);

    private static CommercialLimitGuard Guard(Usage usage, DeploymentMode mode = DeploymentMode.ManagedSaaS, bool transaction = true, params Guid[] exempt) =>
        new(new ModeProvider(mode, exempt), usage, new UnitOfWork(transaction), new FixedClock(Now));

    private static async Task<string?> RejectionAsync(Func<Task> act)
    {
        try
        {
            await act();
            return null;
        }
        catch (CommercialLimitExceededException ex)
        {
            return ex.ApiCode;
        }
    }

    // ── Alcance ───────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Standalone_exento_y_tenant_global_no_se_controlan_ni_se_bloquean()
    {
        var usage = new Usage { Projection = null };

        await Guard(usage, DeploymentMode.Standalone, transaction: false).EnsureCanIncreaseAsync(Tenant, CommercialResource.Companies);
        await Guard(usage, exempt: Tenant, transaction: false).EnsureCanAddUserAsync(Tenant, Guid.NewGuid());
        await Guard(usage, transaction: false).EnsureCanIncreaseAsync(Guid.Empty, CommercialResource.Branches);

        usage.Locks.Should().Be(0);
        usage.Reads.Should().Be(0);
        Guard(usage, DeploymentMode.Standalone).IsEnforced(Tenant).Should().BeFalse();
        Guard(usage, exempt: Tenant).IsEnforced(Tenant).Should().BeFalse();
        Guard(usage).IsEnforced(Tenant).Should().BeTrue();
    }

    [Fact]
    public async Task Controlado_exige_la_transaccion_que_confirma_la_escritura()
    {
        var act = () => Guard(new Usage(), transaction: false).EnsureCanIncreaseAsync(Tenant, CommercialResource.Companies);
        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    // ── Estados y límites ─────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(CommercialStatus.Restricted)]
    [InlineData(CommercialStatus.Suspended)]
    public async Task Restringido_suspendido_o_sin_proyeccion_no_admite_incrementos(CommercialStatus status)
    {
        var unlimited = new CommercialLimits(null, null, null, null);
        (await RejectionAsync(() => Guard(new Usage { Projection = Projection(unlimited, status) })
            .EnsureCanIncreaseAsync(Tenant, CommercialResource.Branches)))
            .Should().Be(CommercialLimitExceededException.UnavailableCode);
        (await RejectionAsync(() => Guard(new Usage()).EnsureCanIncreaseAsync(Tenant, CommercialResource.Companies)))
            .Should().Be(CommercialLimitExceededException.UnavailableCode);
    }

    [Fact]
    public async Task Vencida_admite_incrementos_solo_dentro_de_la_contingencia()
    {
        var unlimited = new CommercialLimits(null, null, null, null);
        (await RejectionAsync(() => Guard(new Usage { Projection = Projection(unlimited, expires: Now.AddHours(-1)) })
            .EnsureCanIncreaseAsync(Tenant, CommercialResource.Warehouses))).Should().BeNull();
        (await RejectionAsync(() => Guard(new Usage { Projection = Projection(unlimited, expires: Now.AddHours(-73)) })
            .EnsureCanIncreaseAsync(Tenant, CommercialResource.Warehouses)))
            .Should().Be(CommercialLimitExceededException.UnavailableCode);
    }

    [Fact]
    public async Task Cero_limite_alcanzado_disponible_e_ilimitado()
    {
        var usage = new Usage { Current = new CommercialUsage(2, 3, 1, 0) };
        usage.Projection = Projection(new CommercialLimits(2, 4, null, 0));
        var guard = Guard(usage);

        (await RejectionAsync(() => guard.EnsureCanIncreaseAsync(Tenant, CommercialResource.Companies)))
            .Should().Be(CommercialLimitExceededException.LimitExceededCode, "2 + 1 > 2");
        (await RejectionAsync(() => guard.EnsureCanIncreaseAsync(Tenant, CommercialResource.Warehouses)))
            .Should().Be(CommercialLimitExceededException.LimitExceededCode, "límite cero");
        (await RejectionAsync(() => guard.EnsureCanIncreaseAsync(Tenant, CommercialResource.Branches))).Should().BeNull("ilimitado");
        (await RejectionAsync(() => guard.EnsureCanAddUserAsync(Tenant, Guid.NewGuid()))).Should().BeNull("3 + 1 ≤ 4");
        usage.Locks.Should().Be(4, "cada control toma el bloqueo por tenant");
    }

    [Fact]
    public async Task Usuario_que_no_incrementa_el_consumo_no_exige_cupo_ni_derechos()
    {
        // Global, técnico o ya con otra membresía activa en el tenant: permitido aun sin proyección.
        var usage = new Usage { UserSeat = false, Current = new CommercialUsage(1, 5, 0, 0) };
        (await RejectionAsync(() => Guard(usage).EnsureCanAddUserAsync(Tenant, Guid.NewGuid()))).Should().BeNull();
        usage.Reads.Should().Be(0);

        usage.UserSeat = true;
        usage.Projection = Projection(new CommercialLimits(null, 5, null, null));
        (await RejectionAsync(() => Guard(usage).EnsureCanAddUserAsync(Tenant, Guid.NewGuid())))
            .Should().Be(CommercialLimitExceededException.LimitExceededCode);
    }

    // ── Envoltura transaccional ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task IncreaseAsync_confirma_solo_en_exito_y_revierte_el_rechazo_o_el_fallo()
    {
        var usage = new Usage { Projection = Projection(new CommercialLimits(null, null, 1, null)) };
        var unitOfWork = new UnitOfWork(active: false);
        var guard = new CommercialLimitGuard(new ModeProvider(DeploymentMode.ManagedSaaS), usage, unitOfWork, new FixedClock(Now));

        (await guard.IncreaseAsync(unitOfWork, Tenant, CommercialResource.Branches, _ => Task.FromResult(Result<int>.Success(1)), default))
            .IsSuccess.Should().BeTrue();
        unitOfWork.Commits.Should().Be(1);

        (await guard.IncreaseAsync(unitOfWork, Tenant, CommercialResource.Branches, _ => Task.FromResult(Result<int>.Failure("x")), default))
            .IsSuccess.Should().BeFalse();
        unitOfWork.Rollbacks.Should().Be(1);

        usage.Current = new CommercialUsage(0, 0, 1, 0);
        var write = false;
        var act = () => guard.IncreaseAsync(unitOfWork, Tenant, CommercialResource.Branches, _ =>
        {
            write = true;
            return Task.FromResult(Result<int>.Success(1));
        }, default);
        await act.Should().ThrowAsync<CommercialLimitExceededException>();
        write.Should().BeFalse("el control precede a la escritura");
        unitOfWork.Rollbacks.Should().Be(2);
    }

    [Fact]
    public async Task IncreaseAsync_sin_control_no_abre_transaccion()
    {
        var unitOfWork = new UnitOfWork(active: false);
        var guard = new CommercialLimitGuard(new ModeProvider(DeploymentMode.Standalone), new Usage(), unitOfWork, new FixedClock(Now));

        (await guard.IncreaseAsync(unitOfWork, Tenant, CommercialResource.Companies, _ => Task.FromResult(Result<int>.Success(1)), default))
            .IsSuccess.Should().BeTrue();
        unitOfWork.Commits.Should().Be(0);
        unitOfWork.HasActiveTransaction.Should().BeFalse();
    }

    // ── Contrato de publicación ───────────────────────────────────────────────────────────────

    private static TenantEntitlementsPublishRequest Request(TenantEntitlementLimitsDto? limits) =>
        new(5, "1.0", "sha256:" + new string('b', 64), "active", [], Now, Now.AddHours(48), limits);

    private static TenantEntitlementLimitsDto Limits(string json) =>
        JsonSerializer.Deserialize<TenantEntitlementLimitsDto>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

    [Fact]
    public void Omision_nulo_o_valor_invalido_se_rechazan_y_nunca_equivalen_a_ilimitado()
    {
        static IReadOnlyList<string> Validate(TenantEntitlementLimitsDto? limits) =>
            TenantEntitlementProjectionFactory.Validate(Request(limits), KernelRegistry.Capabilities, Now);

        Validate(null).Should().Equal("missing_limit:companies", "missing_limit:users", "missing_limit:branches", "missing_limit:warehouses");
        Validate(Limits("""{"companies":1,"branches":0,"warehouses":"unlimited"}""")).Should().Equal("missing_limit:users");
        Validate(Limits("""{"companies":null,"users":1,"branches":0,"warehouses":"unlimited"}""")).Should().Equal("missing_limit:companies");
        Validate(Limits("""{"companies":-1,"users":1.5,"branches":"Unlimited","warehouses":{}}"""))
            .Should().Equal("invalid_limit:companies", "invalid_limit:users", "invalid_limit:branches", "invalid_limit:warehouses");
        Validate(Limits("""{"companies":0,"users":"unlimited","branches":2147483647,"warehouses":3}""")).Should().BeEmpty();
    }

    [Fact]
    public void Forma_canonica_ilimitado_explicito_y_hash_efectivo_con_limites()
    {
        var tenant = Guid.NewGuid();
        var a = TenantEntitlementProjectionFactory.Build(tenant, Request(Limits("""{"companies":1,"users":"unlimited","branches":0,"warehouses":2}""")), Now, "p", Guid.NewGuid(), null);
        a.Limits.Should().Be(new CommercialLimits(1, null, 0, 2));

        var same = TenantEntitlementProjectionFactory.Build(tenant, Request(Limits("""{"warehouses":2,"branches":0,"users":"unlimited","companies":1}""")), Now, "p", Guid.NewGuid(), null);
        same.ContentHash.Should().Be(a.ContentHash);
        same.EntitlementHash.Should().Be(a.EntitlementHash);

        // Cambiar solo un límite es un cambio efectivo (historial, invalidación).
        var changed = TenantEntitlementProjectionFactory.Build(tenant, Request(Limits("""{"companies":2,"users":"unlimited","branches":0,"warehouses":2}""")), Now, "p", Guid.NewGuid(), null);
        changed.ContentHash.Should().NotBe(a.ContentHash);
        changed.EntitlementHash.Should().NotBe(a.EntitlementHash);

        // Ilimitado explícito ≠ cero.
        var zero = TenantEntitlementProjectionFactory.Build(tenant, Request(Limits("""{"companies":1,"users":0,"branches":0,"warehouses":2}""")), Now, "p", Guid.NewGuid(), null);
        zero.EntitlementHash.Should().NotBe(a.EntitlementHash);

        // Serialización de vuelta: entero o "unlimited".
        JsonSerializer.Serialize(TenantEntitlementLimitsDto.From(a.Limits), new JsonSerializerOptions(JsonSerializerDefaults.Web))
            .Should().Be("""{"companies":1,"users":"unlimited","branches":0,"warehouses":2}""");
    }

    [Fact]
    public void Consumo_por_encima_de_un_limite_publicado_se_reporta_por_recurso()
    {
        new CommercialUsage(3, 2, 0, 5).ViolationsOf(new CommercialLimits(2, null, 0, 5))
            .Should().Equal(new CommercialUsageViolation(CommercialResource.Companies, 2, 3));
    }

    [Fact]
    public void Solo_los_cuatro_recursos_iniciales_tienen_limite_comercial()
    {
        CommercialLimits.Resources.Select(CommercialLimits.Name)
            .Should().Equal("companies", "users", "branches", "warehouses");
    }
}
