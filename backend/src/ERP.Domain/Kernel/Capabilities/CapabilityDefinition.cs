namespace ERP.Domain.Kernel.Capabilities;

/// <summary>
/// ZH-PLATFORM-F1 — capacidad resuelta desde <see cref="Attributes.CapabilityAttribute"/>.
/// <see cref="ModuleCode"/> es el primer segmento de <see cref="Key"/> (convención
/// <c>modulo.area</c>). Las listas vienen ordenadas (ordinal) para un catálogo determinista.
/// <see cref="Handlers"/>/<see cref="SharedHandlers"/>: ver
/// <see cref="Attributes.CapabilityAttribute.HandlersCsv"/> y
/// <see cref="Attributes.CapabilityAttribute.SharedHandlersCsv"/>.
/// </summary>
public sealed record CapabilityDefinition(
    string Key,
    string ModuleCode,
    CapabilityKind Kind,
    string Label,
    string Description,
    int SortOrder,
    IReadOnlyList<string> Requires,
    IReadOnlyList<string> Conditional,
    IReadOnlyList<string> OperationPermissionKeys,
    IReadOnlyList<string> EvidenceTypes,
    IReadOnlyList<string> Handlers,
    IReadOnlyList<string> SharedHandlers
)
{
    /// <summary>ZH-PLATFORM-F3 — ver <see cref="Attributes.CapabilityAttribute.SessionHandlersCsv"/>.</summary>
    public IReadOnlyList<string> SessionHandlers { get; init; } = [];

    /// <summary>ZH-PLATFORM-F3 — consulta y exportación histórica.</summary>
    public IReadOnlyList<string> HistoryHandlers { get; init; } = [];

    /// <summary>ZH-PLATFORM-F3 — conclusión de procesos ya iniciados.</summary>
    public IReadOnlyList<string> ContinuityHandlers { get; init; } = [];

    /// <summary>ZH-PLATFORM-F3 — correcciones vinculadas a un documento original.</summary>
    public IReadOnlyList<string> CorrectionHandlers { get; init; } = [];

    /// <summary>Acciones permitidas con la capacidad limitada (histórico + continuidad + corrección).</summary>
    public IEnumerable<string> LimitedAccessHandlers =>
        HistoryHandlers.Concat(ContinuityHandlers).Concat(CorrectionHandlers);
}
