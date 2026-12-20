namespace ERP.Application.Modules.Integration.Entitlements;

/// <summary>
/// ZH-PLATFORM-F3 — acciones SIN política <c>perm:*</c> que no pertenecen a ninguna capacidad
/// comercial: autenticación, sesión, instalación, plataforma técnica, integración y datos de referencia
/// comunes. Cada entrada (<c>Controlador</c> o <c>Controlador.Accion</c>) lleva su motivo. Solo se
/// consulta para acciones sin <c>perm:*</c>: las protegidas por permiso se clasifican siempre por el
/// catálogo F1. La prueba de cobertura exige que cada entrada exista y que toda acción sin
/// <c>perm:*</c> esté aquí o en un <c>SessionHandlersCsv</c> (nunca en ambos).
/// </summary>
public static class CommercialEnforcementExemptions
{
    public static readonly IReadOnlyDictionary<string, string> Entries = new Dictionary<string, string>(
        StringComparer.Ordinal
    )
    {
        ["Auth"] = "Autenticación y selección de empresa.",
        ["GlobalAuth"] = "Operación global de AdminGlobalCore.",
        ["Session"] = "Contexto de sesión (incluye el estado comercial).",
        ["AccessSession"] = "Permisos propios y cambio de contraseña del usuario.",
        ["AccessProfiles.GetProfiles"] = "Listado de perfiles (dependencia operativa de usuarios y perfiles).",
        ["Me"] = "Menú de la sesión, ya filtrado por derechos efectivos.",
        ["Setup"] = "Instalación inicial (first-run).",
        ["Public"] = "Información pública del despliegue.",
        ["DevCache"] = "Diagnóstico de desarrollo.",
        ["AdminCore"] = "Administración técnica global (PlatformAdmin), sin datos operativos de tenant.",
        ["SystemProviderSettings"] = "Configuración técnica global (PlatformAdmin).",
        ["Companies.Create"] = "Aprovisionamiento de empresas (CompanyProvisioning); límites cuantitativos en F4.",
        ["Integration"] = "API de integración (IntegrationBearer).",
        ["IntegrationToken"] = "Emisión de tokens técnicos.",
        ["IntegrationFinance"] = "Frontera financiera de integración (IntegrationBearer, identidad Financial; ZH-PLATFORM-F5-A).",
        ["SriServiceHealth"] = "Salud del servicio SRI (proceso interno de emisión).",
        ["ElectronicInvoicing.GetStatus"] = "Estado de la emisión electrónica (proceso interno).",
        ["CompanyPrecisionPolicy"] = "Precisión numérica de la empresa (infraestructura obligatoria).",
        ["SpaMenuCatalog"] = "Marcadores internos del catálogo de menú del SPA.",
        ["Catalog"] = "Catálogos tributarios SRI y tablas de referencia globales de solo lectura.",
        ["CatalogClassifications"] = "Clasificaciones de referencia del maestro de socios, de solo lectura.",
        ["PaymentMethods"] = "Consulta de formas de pago configuradas (referencia común de ventas, cobros y contabilidad).",
        ["Dashboard.GetKpis"] = "Indicadores: el handler omite los bloques de capacidades sin acceso.",
    };

    public static bool TryGet(string handler, out string reason)
    {
        if (Entries.TryGetValue(handler, out reason!))
            return true;
        var dot = handler.IndexOf('.', StringComparison.Ordinal);
        return Entries.TryGetValue(dot > 0 ? handler[..dot] : handler, out reason!);
    }
}
