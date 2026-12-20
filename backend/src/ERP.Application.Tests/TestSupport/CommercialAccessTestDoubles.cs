using ERP.Application.Modules.Integration;
using ERP.Application.Modules.Integration.Catalog;
using ERP.Application.Modules.Integration.Entitlements;

namespace ERP.Application.Tests.TestSupport;

/// <summary>
/// ZH-PLATFORM-F3 — evaluador comercial de pruebas. <see cref="Standalone"/>: sin techo comercial (el
/// comportamiento previo de los handlers). <see cref="With"/>: snapshot fijo sobre la política real del
/// catálogo F1 con las operaciones indicadas.
/// </summary>
public static class CommercialAccessTestDoubles
{
    public static ICommercialAccessEvaluator Standalone { get; } = new CommercialAccessEvaluator(
        new StandaloneEntitlementService(),
        new CommercialOperationPolicyProvider(new FixedOperations([], []))
    );

    public static ICommercialAccessEvaluator With(
        CommercialEntitlementSnapshot snapshot,
        IReadOnlyList<IntegrationOperationDescriptor>? operations = null,
        IReadOnlyList<EndpointActionDescriptor>? actions = null
    ) =>
        new CommercialAccessEvaluator(
            new FixedEntitlements(snapshot),
            new CommercialOperationPolicyProvider(new FixedOperations(operations ?? [], actions ?? []))
        );

    private sealed class FixedEntitlements(CommercialEntitlementSnapshot snapshot) : IExternalEntitlementService
    {
        public ValueTask<CommercialEntitlementSnapshot> GetSnapshotAsync(
            Guid tenantId,
            CancellationToken cancellationToken = default
        ) => ValueTask.FromResult(snapshot);
    }

    /// <summary>
    /// ZH-PLATFORM-F4-A — control de límites de un tenant no controlado (Standalone o exento): no exige
    /// cupo ni transacción; los casos de uso conservan su comportamiento previo.
    /// </summary>
    public static ICommercialLimitGuard UnenforcedLimits { get; } = new UnenforcedLimitGuard();

    private sealed class UnenforcedLimitGuard : ICommercialLimitGuard
    {
        public bool IsEnforced(Guid tenantId) => false;

        public Task EnsureCanIncreaseAsync(
            Guid tenantId,
            ERP.Domain.CommercialEntitlements.CommercialResource resource,
            CancellationToken cancellationToken = default
        ) => Task.CompletedTask;

        public Task EnsureCanAddUserAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    public sealed class FixedOperations(
        IReadOnlyList<IntegrationOperationDescriptor> operations,
        IReadOnlyList<EndpointActionDescriptor> actions
    ) : IIntegrationOperationSource
    {
        public IReadOnlyList<IntegrationOperationDescriptor> GetOperations() => operations;

        public IReadOnlyList<EndpointActionDescriptor> GetActions() => actions;
    }
}
