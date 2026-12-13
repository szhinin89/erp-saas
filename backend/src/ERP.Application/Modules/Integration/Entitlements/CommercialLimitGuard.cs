using ERP.Application.Common;
using ERP.Domain.CommercialEntitlements;

namespace ERP.Application.Modules.Integration.Entitlements;

/// <summary>
/// ZH-PLATFORM-F4-A — único control cuantitativo de los límites comerciales (F0-D06). Los casos de uso lo
/// invocan justo antes de escribir algo que INCREMENTA el consumo (crear o reactivar); editar sin
/// incrementar no lo invoca. Rechaza lanzando <see cref="CommercialLimitExceededException"/>, que revierte
/// la transacción en curso y llega al cliente con su código estable.
/// </summary>
public interface ICommercialLimitGuard
{
    /// <summary>¿Se controlan límites para este tenant? (ManagedSaaS, tenant real y no exento.)</summary>
    bool IsEnforced(Guid tenantId);

    /// <summary>Exige cupo para UNA unidad más de <paramref name="resource"/> (empresas, sucursales, bodegas).</summary>
    Task EnsureCanIncreaseAsync(Guid tenantId, CommercialResource resource, CancellationToken cancellationToken = default);

    /// <summary>
    /// Exige cupo de usuarios si una membresía activa nueva de <paramref name="userId"/> incrementaría el
    /// consumo (identidad no global ni técnica, sin otra membresía activa en el tenant); si no, no exige nada.
    /// </summary>
    Task EnsureCanAddUserAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Implementación: Standalone, tenant global (<see cref="Guid.Empty"/>) y tenants comercialmente exentos
/// (decisión D de F3) no se controlan ni se bloquean. En ManagedSaaS, dentro de la transacción ambiente
/// (obligatoria: el bloqueo y la escritura deben confirmarse juntos):
/// <list type="number">
/// <item>bloqueo por tenant (<see cref="ICommercialUsageStore.AcquireTenantLockAsync"/>, el mismo de la
/// publicación y del aprovisionamiento);</item>
/// <item>proyección PERSISTENTE (nunca el snapshot cacheado) evaluada con el reloj: solo
/// <c>active</c>/<c>contingency</c> admiten incrementos; ausente, restringida, suspendida o vencida →
/// <see cref="CommercialLimitExceededException.UnavailableCode"/>;</item>
/// <item>límite ilimitado → permitido; si no, consumo real (que ya incluye lo escrito en esta transacción)
/// + 1 ≤ límite, o <see cref="CommercialLimitExceededException.LimitExceededCode"/>.</item>
/// </list>
/// </summary>
public sealed class CommercialLimitGuard : ICommercialLimitGuard
{
    private readonly IDeploymentModeProvider _mode;
    private readonly ICommercialUsageStore _usage;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _clock;

    public CommercialLimitGuard(
        IDeploymentModeProvider mode,
        ICommercialUsageStore usage,
        IUnitOfWork unitOfWork,
        TimeProvider clock
    )
    {
        _mode = mode;
        _usage = usage;
        _unitOfWork = unitOfWork;
        _clock = clock;
    }

    public async Task EnsureCanIncreaseAsync(
        Guid tenantId,
        CommercialResource resource,
        CancellationToken cancellationToken = default
    )
    {
        if (!await BeginAsync(tenantId, cancellationToken))
            return;
        await EnsureAvailableAsync(tenantId, resource, cancellationToken);
    }

    public async Task EnsureCanAddUserAsync(
        Guid tenantId,
        Guid userId,
        CancellationToken cancellationToken = default
    )
    {
        if (!await BeginAsync(tenantId, cancellationToken))
            return;
        if (!await _usage.WouldConsumeUserSeatAsync(tenantId, userId, cancellationToken))
            return;
        await EnsureAvailableAsync(tenantId, CommercialResource.Users, cancellationToken);
    }

    public bool IsEnforced(Guid tenantId) =>
        _mode.Mode == DeploymentMode.ManagedSaaS && tenantId != Guid.Empty && !_mode.ExemptTenantIds.Contains(tenantId);

    /// <summary>¿Se controla este tenant? Si sí, deja tomado el bloqueo por tenant.</summary>
    private async Task<bool> BeginAsync(Guid tenantId, CancellationToken ct)
    {
        if (!IsEnforced(tenantId))
            return false;
        if (!_unitOfWork.HasActiveTransaction)
            throw new InvalidOperationException(
                "El control de límites comerciales exige la transacción que confirma la escritura."
            );

        await _usage.AcquireTenantLockAsync(tenantId, ct);
        return true;
    }

    private async Task EnsureAvailableAsync(Guid tenantId, CommercialResource resource, CancellationToken ct)
    {
        var projection = await _usage.GetProjectionAsync(tenantId, ct);
        var snapshot = CommercialEntitlementSnapshot.Evaluate(projection, _clock.GetUtcNow().UtcDateTime, _mode.Contingency);
        if (projection is null || !snapshot.AllowsNewOperations)
            throw CommercialLimitExceededException.Unavailable(resource);

        if (projection.Limits.For(resource) is not { } limit)
            return;

        var used = (await _usage.CountAsync(tenantId, ct)).For(resource);
        if (used + 1 > limit)
            throw CommercialLimitExceededException.Exceeded(resource, limit);
    }
}

/// <summary>
/// ZH-PLATFORM-F4-A — envoltura de los casos de uso que incrementan el consumo con una única escritura
/// (crear o reactivar empresa, sucursal o bodega). Tenant no controlado: ejecuta la escritura tal cual
/// (Standalone y exentos sin cambios, ni transacción adicional). Controlado: control + escritura en UNA
/// transacción (la ambiente si existe); se confirma solo si la escritura tiene éxito; un fallo de la
/// escritura o del control lo revierte todo.
/// </summary>
public static class CommercialLimitGuardExtensions
{
    public static async Task<Result<T>> IncreaseAsync<T>(
        this ICommercialLimitGuard guard,
        IUnitOfWork unitOfWork,
        Guid tenantId,
        CommercialResource resource,
        Func<CancellationToken, Task<Result<T>>> write,
        CancellationToken cancellationToken
    )
    {
        if (!guard.IsEnforced(tenantId))
            return await write(cancellationToken);

        if (unitOfWork.HasActiveTransaction)
        {
            await guard.EnsureCanIncreaseAsync(tenantId, resource, cancellationToken);
            return await write(cancellationToken);
        }

        await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            await guard.EnsureCanIncreaseAsync(tenantId, resource, cancellationToken);
            var result = await write(cancellationToken);
            if (result.IsSuccess)
                await unitOfWork.CommitAsync(cancellationToken);
            else
                await unitOfWork.RollbackAsync(cancellationToken);
            return result;
        }
        catch
        {
            await unitOfWork.RollbackAsync(cancellationToken);
            unitOfWork.ClearChangeTracker();
            throw;
        }
    }
}
