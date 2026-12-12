namespace ERP.Domain.CommercialEntitlements;

/// <summary>
/// ZH-PLATFORM-F3 (F0-D01) — modalidad de despliegue del ERP. <see cref="Standalone"/> conserva el
/// comportamiento sin Platform; <see cref="ManagedSaaS"/> aplica los derechos comerciales por tenant.
/// </summary>
public enum DeploymentMode
{
    Standalone = 1,
    ManagedSaaS = 2,
}

/// <summary>
/// ZH-PLATFORM-F3 — marca persistente de un solo sentido (fila única, <see cref="SingletonId"/>): una
/// base que arrancó alguna vez en <see cref="DeploymentMode.ManagedSaaS"/> no vuelve a
/// <see cref="DeploymentMode.Standalone"/> por un error o ausencia de configuración. Solo la libera la
/// operación explícita fuera de línea <c>deployment-mode-release</c> del propietario de infraestructura,
/// que conserva la fila con <see cref="Mode"/> = Standalone, quién y cuándo (nunca se borra).
/// </summary>
public sealed class DeploymentModeState
{
    public const short SingletonId = 1;

    public short Id { get; private set; } = SingletonId;
    public DeploymentMode Mode { get; private set; }
    public DateTime LockedAtUtc { get; private set; }
    public string LockedBy { get; private set; } = null!;

    private DeploymentModeState() { }

    public static DeploymentModeState LockManagedSaaS(DateTime lockedAtUtc, string lockedBy) =>
        new()
        {
            Mode = DeploymentMode.ManagedSaaS,
            LockedAtUtc = lockedAtUtc,
            LockedBy = lockedBy,
        };
}
