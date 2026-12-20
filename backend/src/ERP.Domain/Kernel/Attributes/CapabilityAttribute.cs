using ERP.Domain.Kernel.Capabilities;

namespace ERP.Domain.Kernel.Attributes;

/// <summary>
/// ZH-PLATFORM-F1 — marca una constante <c>const string</c> de
/// <see cref="ErpCapabilities"/> como capacidad del catálogo funcional. El valor de la constante es
/// la clave estable (<c>modulo.area</c>); <see cref="Kernel.KernelRegistry"/> la resuelve por
/// reflexión, igual que módulos, permisos y navegación.
/// <para>
/// Las pantallas se vinculan a la capacidad desde su <see cref="NavItemAttribute.FeatureKey"/>, y
/// los permisos operativos se derivan de esas pantallas (acceso + acciones relacionadas): no se
/// repiten aquí. <see cref="OperationPermissionsCsv"/> solo existe para permisos reales que un
/// endpoint exige sin estar expuestos en ninguna pantalla.
/// </para>
/// <para>
/// <see cref="RequiresCsv"/>: dependencias obligatorias siempre. <see cref="ConditionalCsv"/>:
/// dependencias que solo aplican a una modalidad de la operación (p. ej. cobro en efectivo →
/// Caja). <see cref="EvidenceTypesCsv"/>: nombres de tipos reales de ERP.Domain/ERP.Application que
/// implementan un proceso interno (trazabilidad verificada por pruebas).
/// </para>
/// <para>
/// <see cref="HandlersCsv"/>: acciones HTTP que pertenecen funcionalmente a la capacidad, como
/// <c>Controlador</c> (todas sus acciones) o <c>Controlador.Accion</c> (una acción; prevalece sobre
/// el controlador). Evidencia de F1.1 para resolver operaciones cuyos permisos son compartidos o
/// múltiples; solo resuelve si la capacidad ya es candidata por los permisos de la operación. No es
/// una regla de autorización ni un inventario de endpoints.
/// </para>
/// <para>
/// <see cref="SharedHandlersCsv"/>: acciones o controladores genuinamente compartidos (p. ej. el
/// maestro único de socios comerciales): se declaran en cada capacidad que los utiliza, nunca en una
/// sola, y nunca también en <see cref="HandlersCsv"/>. La operación queda como compartida, sin
/// asignarla arbitrariamente a una de ellas.
/// </para>
/// Las propiedades anteriores son metadata declarativa del catálogo F1: no conceden ni restringen
/// permisos ni acceso.
/// <para>
/// ZH-PLATFORM-F3 — excepciones de cumplimiento comercial (solo capacidades comerciales). Se aplican
/// cuando la capacidad está <i>limitada</i> (dejó de contratarse o el tenant está restringido o
/// suspendido) y nunca sustituyen el RBAC ni las validaciones funcionales del caso de uso:
/// <see cref="HistoryHandlersCsv"/> (consulta y exportación de información histórica real, nunca
/// consultas que preparan operaciones nuevas), <see cref="ContinuityHandlersCsv"/> (concluir o anular
/// procesos ya iniciados, sin crear documentos) y <see cref="CorrectionHandlersCsv"/> (correcciones
/// vinculadas a un documento original legítimo: devoluciones, notas de crédito y reversos).
/// <see cref="SessionHandlersCsv"/>: acciones sin política <c>perm:</c> (solo sesión) que pertenecen
/// funcionalmente a la capacidad; varias capacidades pueden declarar la misma (cualquiera la habilita).
/// Mismo formato que <see cref="HandlersCsv"/>.
/// </para>
/// </summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class CapabilityAttribute(string label, CapabilityKind kind) : Attribute
{
    public string Label { get; } = label;
    public CapabilityKind Kind { get; } = kind;
    public string Description { get; init; } = string.Empty;
    public int SortOrder { get; init; }
    public string? RequiresCsv { get; init; }
    public string? ConditionalCsv { get; init; }
    public string? OperationPermissionsCsv { get; init; }
    public string? EvidenceTypesCsv { get; init; }
    public string? HandlersCsv { get; init; }
    public string? SharedHandlersCsv { get; init; }
    public string? SessionHandlersCsv { get; init; }
    public string? HistoryHandlersCsv { get; init; }
    public string? ContinuityHandlersCsv { get; init; }
    public string? CorrectionHandlersCsv { get; init; }
}
