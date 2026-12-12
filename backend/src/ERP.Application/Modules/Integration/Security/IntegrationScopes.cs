namespace ERP.Application.Modules.Integration.Security;

/// <summary>
/// ZH-PLATFORM-F2 — scopes de la identidad técnica de integración: uno por operación de
/// <c>/api/integration/v1</c>. Un scope no implica otro (leer no autoriza escribir; crear no autoriza
/// activar ni suspender). La familia financiera (<see cref="FinancePrefix"/>) queda reservada para F5:
/// en F2 no existe ningún scope financiero y una identidad administrativa nunca puede recibirlo.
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

    /// <summary>Prefijo reservado de los futuros scopes financieros (F5). Ninguno vigente en F2.</summary>
    public const string FinancePrefix = "integration.finance.";

    /// <summary>Los once scopes administrativos vigentes, en el orden de las operaciones.</summary>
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
    ];

    /// <summary>Scopes financieros vigentes: ninguno hasta F5.</summary>
    public static readonly IReadOnlyList<string> Financial = [];
}
