namespace ERP.Application.Modules.Integration.Security;

/// <summary>
/// ZH-PLATFORM-F2 — scopes de la identidad técnica de integración: uno por operación de
/// <c>/api/integration/v1</c>. Un scope no implica otro (leer no autoriza escribir; crear no autoriza
/// activar ni suspender). La familia financiera (<see cref="FinancePrefix"/>) solo la recibe una identidad
/// <c>Financial</c>; una identidad administrativa nunca puede recibirla (ZH-PLATFORM-F5-A).
/// </summary>
public static class IntegrationScopes
{
    public const string CatalogRead = "integration.catalog.read";
    public const string TenantsCreate = "integration.tenants.create";
    public const string TenantsRead = "integration.tenants.read";
    public const string TenantsActivate = "integration.tenants.activate";
    public const string TenantsSuspend = "integration.tenants.suspend";
    public const string CompaniesCreate = "integration.companies.create";
    public const string CompaniesRead = "integration.companies.read";
    public const string CompaniesActivate = "integration.companies.activate";
    public const string CompaniesSuspend = "integration.companies.suspend";

    /// <summary>ZH-PLATFORM-F3 — publicar la proyección de derechos comerciales de un tenant.</summary>
    public const string EntitlementsWrite = "integration.entitlements.write";

    /// <summary>ZH-PLATFORM-F3 — consultar la proyección de derechos comerciales de un tenant.</summary>
    public const string EntitlementsRead = "integration.entitlements.read";

    /// <summary>ZH-PLATFORM-F4-A — consultar el consumo de los recursos con límite comercial de un tenant.</summary>
    public const string UsageRead = "integration.usage.read";

    /// <summary>ZH-PLATFORM-F4-B — registrar, recuperar o continuar un aprovisionamiento automatizado.</summary>
    public const string ProvisioningCreate = "integration.provisioning.create";

    /// <summary>ZH-PLATFORM-F4-B — consultar el estado de un aprovisionamiento.</summary>
    public const string ProvisioningRead = "integration.provisioning.read";

    /// <summary>ZH-PLATFORM-F4-B — emitir o reemitir la invitación del administrador inicial.</summary>
    public const string ProvisioningInvite = "integration.provisioning.invite";

    /// <summary>ZH-PLATFORM-F4-B — validar y activar el acceso operativo del cliente aprovisionado.</summary>
    public const string ProvisioningActivate = "integration.provisioning.activate";

    /// <summary>Prefijo de la familia financiera (F5): exclusiva de la identidad <c>Financial</c>.</summary>
    public const string FinancePrefix = "integration.finance.";

    /// <summary>ZH-PLATFORM-F5-A — consultar el contexto facturador autorizado y sus precondiciones.</summary>
    public const string FinanceContextRead = FinancePrefix + "context.read";

    /// <summary>ZH-PLATFORM-F5-B2 — emitir facturas de ZH (POST finance/invoices y operaciones internas de emisión).</summary>
    public const string FinanceInvoicesCreate = FinancePrefix + "invoices.create";

    /// <summary>ZH-PLATFORM-F5-B2 — consultar facturas de ZH (GET finance/invoices/{id}).</summary>
    public const string FinanceInvoicesRead = FinancePrefix + "invoices.read";

    /// <summary>ZH-PLATFORM-F5-C — registrar cobros bancarios de ZH (POST finance/collections y su ejecución interna).</summary>
    public const string FinanceCollectionsCreate = FinancePrefix + "collections.create";

    /// <summary>ZH-PLATFORM-F5-C — consultar cobros de ZH (GET finance/collections/{id}).</summary>
    public const string FinanceCollectionsRead = FinancePrefix + "collections.read";

    /// <summary>Los dieciséis scopes administrativos vigentes, en el orden de las operaciones.</summary>
    public static readonly IReadOnlyList<string> Administrative =
    [
        CatalogRead,
        TenantsCreate,
        TenantsRead,
        TenantsActivate,
        TenantsSuspend,
        CompaniesCreate,
        CompaniesRead,
        CompaniesActivate,
        CompaniesSuspend,
        EntitlementsWrite,
        EntitlementsRead,
        UsageRead,
        ProvisioningCreate,
        ProvisioningRead,
        ProvisioningInvite,
        ProvisioningActivate,
    ];

    /// <summary>
    /// Los cinco scopes que admite una identidad <c>Financial</c>, todos con operación vigente
    /// (<see cref="FinancialWithOperation"/>): contexto (F5-A), facturas (F5-B2) y cobros (F5-C).
    /// </summary>
    public static readonly IReadOnlyList<string> Financial =
    [
        FinanceContextRead,
        FinanceInvoicesCreate,
        FinanceInvoicesRead,
        FinanceCollectionsCreate,
        FinanceCollectionsRead,
    ];

    /// <summary>Scopes financieros con operación vigente: contexto (F5-A), facturas (F5-B2) y cobros (F5-C).</summary>
    public static readonly IReadOnlyList<string> FinancialWithOperation =
        [FinanceContextRead, FinanceInvoicesCreate, FinanceInvoicesRead, FinanceCollectionsCreate, FinanceCollectionsRead];
}
