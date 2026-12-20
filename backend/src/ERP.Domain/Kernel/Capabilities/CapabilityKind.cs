namespace ERP.Domain.Kernel.Capabilities;

/// <summary>
/// ZH-PLATFORM-F1 — clasificación de una capacidad del catálogo funcional (F0-D05, decisión F1 D03).
/// Es metadata declarativa: ningún consumidor del ERP la usa para autorizar ni ocultar nada; el
/// cumplimiento comercial efectivo pertenece a F3.
/// </summary>
public enum CapabilityKind
{
    /// <summary>Funcionalidad comercializable: puede incluirse o no en una oferta (D02/D04).</summary>
    Commercial = 1,

    /// <summary>
    /// Configuración u operación imprescindible para que funcionen las capacidades comerciales
    /// (p. ej. configuración contable mínima, empresa, usuarios). Siempre disponible; sus pantallas
    /// conservan los permisos RBAC existentes.
    /// </summary>
    OperationalDependency = 2,

    /// <summary>
    /// Proceso automático interno sin pantalla propia (asientos, movimientos de inventario,
    /// comprobantes SRI, auditoría...). Nunca puede desactivarse (D04, F0-D05).
    /// </summary>
    InternalProcess = 3,
}
