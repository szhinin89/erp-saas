using ERP.Application.Modules.Integration.Catalog;
using ERP.Domain.Kernel;

namespace ERP.Application.Modules.Integration.Entitlements;

/// <summary>
/// ZH-PLATFORM-F3 — política comercial del proceso: se construye una sola vez (perezosamente, cuando
/// las rutas MVC ya están cargadas) a partir del catálogo F1 y del registro del Kernel.
/// </summary>
public sealed class CommercialOperationPolicyProvider
{
    private readonly Lazy<(CommercialOperationPolicy Policy, string Fingerprint)> _state;

    public CommercialOperationPolicyProvider(IIntegrationOperationSource operations)
    {
        _state = new Lazy<(CommercialOperationPolicy, string)>(
            () =>
            {
                var catalog = IntegrationCatalogBuilder.Build(
                    KernelRegistry.Modules,
                    KernelRegistry.Navigation,
                    KernelRegistry.Capabilities,
                    operations.GetOperations()
                );
                var policy = CommercialOperationPolicy.Build(
                    catalog,
                    KernelRegistry.Capabilities,
                    KernelRegistry.Navigation,
                    KernelRegistry.Permissions,
                    operations.GetActions()
                );
                return (policy, catalog.Fingerprint);
            },
            LazyThreadSafetyMode.ExecutionAndPublication
        );
    }

    public CommercialOperationPolicy Policy => _state.Value.Policy;

    /// <summary>Fingerprint del catálogo F1 de este proceso (el mismo que publica <c>GET catalog</c>).</summary>
    public string CatalogFingerprint => _state.Value.Fingerprint;
}

/// <summary>
/// ZH-PLATFORM-F3 — acceso único de los consumidores (cumplimiento HTTP, autorización runtime,
/// navegación, sesión, perfiles e indicadores) a los derechos comerciales efectivos. Memoriza el
/// snapshot por tenant durante la petición: una sola lectura por petición, nunca una por permiso,
/// pantalla o capacidad.
/// </summary>
public interface ICommercialAccessEvaluator
{
    CommercialOperationPolicy Policy { get; }

    ValueTask<CommercialEntitlementSnapshot> GetSnapshotAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default
    );
}

public sealed class CommercialAccessEvaluator : ICommercialAccessEvaluator
{
    private readonly IExternalEntitlementService _entitlements;
    private readonly CommercialOperationPolicyProvider _policy;
    private readonly Dictionary<Guid, CommercialEntitlementSnapshot> _memo = [];

    public CommercialAccessEvaluator(
        IExternalEntitlementService entitlements,
        CommercialOperationPolicyProvider policy
    )
    {
        _entitlements = entitlements;
        _policy = policy;
    }

    public CommercialOperationPolicy Policy => _policy.Policy;

    public async ValueTask<CommercialEntitlementSnapshot> GetSnapshotAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default
    )
    {
        if (_memo.TryGetValue(tenantId, out var cached))
            return cached;

        var snapshot = await _entitlements.GetSnapshotAsync(tenantId, cancellationToken);
        _memo[tenantId] = snapshot;
        return snapshot;
    }
}
