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
);
