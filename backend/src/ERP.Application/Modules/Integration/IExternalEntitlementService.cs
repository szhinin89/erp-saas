namespace ERP.Application.Modules.Integration;

/// <summary>
/// ZH-PLATFORM-F3 — ÚNICO punto de entrada de las restricciones comerciales del ERP (invariante 2 de
/// ADR-ERP-001; sustituye a la referencia histórica <c>ITenantCapabilities</c>, que nunca existió en
/// el código). Devuelve los derechos comerciales efectivos de un tenant a partir de la proyección
/// técnica LOCAL publicada por ZH Platform (F0-D02, D15): nunca consulta a Platform, ni en cada
/// operación ni en contingencia, y no modela planes, precios, complementos ni renovaciones (ver
/// <c>ERP.Architecture.Tests.PlatformControlPlaneGuardTests</c>).
/// <list type="bullet">
/// <item><see cref="StandaloneEntitlementService"/> (por defecto, modalidad Standalone): sin
/// restricciones ni dependencia de Platform; el comportamiento del ERP no cambia.</item>
/// <item>Modalidad ManagedSaaS: Infrastructure registra el adaptador que lee la última proyección
/// válida (con caché versionada), aplica la vigencia, la contingencia y la exención explícita de los
/// tenants propios de ZH.</item>
/// </list>
/// Lo consumen el cumplimiento HTTP, <c>RuntimePermissionAuthorizer</c>, la navegación, la sesión y la
/// asignación de permisos a través de <c>ICommercialAccessEvaluator</c>; ningún consumidor decide por
/// sí mismo.
/// </summary>
public interface IExternalEntitlementService
{
    ValueTask<CommercialEntitlementSnapshot> GetSnapshotAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default
    );
}

/// <summary>
/// Modalidad Standalone (y valor por defecto sin Infrastructure): todo tenant sin restricciones
/// comerciales. No lee datos ni requiere configuración de Platform.
/// </summary>
public sealed class StandaloneEntitlementService : IExternalEntitlementService
{
    public ValueTask<CommercialEntitlementSnapshot> GetSnapshotAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default
    ) => ValueTask.FromResult(CommercialEntitlementSnapshot.Unrestricted);
}
