namespace ERP.Application.Modules.Integration.Security;

/// <summary>
/// ZH-PLATFORM-F2 — ámbito de tenants y empresas que una identidad técnica puede tocar. Se construye
/// a partir de la configuración vigente del cliente (nunca de datos de la petición) y se comprueba
/// contra la pertenencia real del recurso (el tenant de la empresa se lee de la base de datos).
/// <list type="bullet">
/// <item>El tenant global (<see cref="Guid.Empty"/>), los tenants protegidos de ZH y los excluidos del
/// cliente nunca entran en el ámbito, ni siquiera con comodín.</item>
/// <item>Crear tenants exige comodín de tenants; crear empresas exige el tenant en ámbito y comodín de
/// empresas (una empresa nueva no puede estar en una lista cerrada).</item>
/// </list>
/// <see cref="None"/> deniega todo: es el ámbito de cualquier petición sin identidad técnica válida.
/// </summary>
public sealed class IntegrationAccessScope
{
    public static readonly IntegrationAccessScope None = new(false, [], [], false, [], []);

    private readonly bool _allTenants;
    private readonly HashSet<Guid> _tenantIds;
    private readonly HashSet<Guid> _deniedTenantIds;
    private readonly bool _allCompanies;
    private readonly HashSet<Guid> _companyIds;

    public IntegrationAccessScope(
        bool allTenants,
        IEnumerable<Guid> tenantIds,
        IEnumerable<Guid> excludedTenantIds,
        bool allCompanies,
        IEnumerable<Guid> companyIds,
        IEnumerable<Guid> protectedTenantIds
    )
    {
        _allTenants = allTenants;
        _tenantIds = [.. tenantIds];
        _deniedTenantIds = [.. excludedTenantIds, .. protectedTenantIds, Guid.Empty];
        _allCompanies = allCompanies;
        _companyIds = [.. companyIds];
    }

    /// <summary>Alta de tenants: solo un cliente con comodín de tenants.</summary>
    public bool CanCreateTenants => _allTenants;

    /// <summary>
    /// ZH-PLATFORM-F4-B — aprovisionamiento integral (tenant nuevo y su primera empresa): exige comodín de
    /// tenants y de empresas, como crear un tenant y crear empresas en él.
    /// </summary>
    public bool CanProvisionTenants => _allTenants && _allCompanies;

    public bool CanAccessTenant(Guid tenantId) =>
        !_deniedTenantIds.Contains(tenantId) && (_allTenants || _tenantIds.Contains(tenantId));

    /// <summary>Alta de empresa en <paramref name="tenantId"/>.</summary>
    public bool CanCreateCompaniesIn(Guid tenantId) => CanAccessTenant(tenantId) && _allCompanies;

    /// <summary>
    /// <paramref name="tenantId"/> debe ser el tenant REAL de la empresa (leído de la base de datos),
    /// nunca uno enviado por el solicitante.
    /// </summary>
    public bool CanAccessCompany(Guid tenantId, Guid companyId) =>
        CanAccessTenant(tenantId) && (_allCompanies || _companyIds.Contains(companyId));
}
