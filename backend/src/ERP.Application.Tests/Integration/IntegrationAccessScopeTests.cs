using ERP.Application.Modules.Integration.Security;
using FluentAssertions;

namespace ERP.Application.Tests.Integration;

/// <summary>ZH-PLATFORM-F2 — reglas de ámbito tenant/empresa de una identidad técnica.</summary>
public sealed class IntegrationAccessScopeTests
{
    private static readonly Guid TenantA = Guid.NewGuid();
    private static readonly Guid TenantB = Guid.NewGuid();
    private static readonly Guid ZhTenant = Guid.NewGuid();
    private static readonly Guid CompanyA1 = Guid.NewGuid();
    private static readonly Guid CompanyA2 = Guid.NewGuid();

    [Fact]
    public void Comodin_alcanza_todo_salvo_global_protegidos_y_excluidos()
    {
        var scope = new IntegrationAccessScope(true, [], [TenantB], true, [], [ZhTenant]);

        scope.CanCreateTenants.Should().BeTrue();
        scope.CanAccessTenant(TenantA).Should().BeTrue();
        scope.CanAccessTenant(TenantB).Should().BeFalse("excluido");
        scope.CanAccessTenant(ZhTenant).Should().BeFalse("tenant protegido de ZH");
        scope.CanAccessTenant(Guid.Empty).Should().BeFalse("tenant global");
        scope.CanAccessCompany(ZhTenant, CompanyA1).Should().BeFalse("empresa de un tenant protegido");
        scope.CanCreateCompaniesIn(TenantA).Should().BeTrue();
        scope.CanCreateCompaniesIn(ZhTenant).Should().BeFalse();
    }

    [Fact]
    public void Lista_de_tenants_no_crea_tenants_y_solo_alcanza_los_listados()
    {
        var scope = new IntegrationAccessScope(false, [TenantA], [], true, [], [ZhTenant]);

        scope.CanCreateTenants.Should().BeFalse();
        scope.CanAccessTenant(TenantA).Should().BeTrue();
        scope.CanAccessTenant(TenantB).Should().BeFalse();
        scope.CanAccessCompany(TenantA, CompanyA1).Should().BeTrue();
        scope.CanAccessCompany(TenantB, CompanyA1).Should().BeFalse("el tenant real de la empresa manda");
    }

    [Fact]
    public void Lista_de_empresas_alcanza_solo_esas_y_no_permite_altas()
    {
        var scope = new IntegrationAccessScope(false, [TenantA], [], false, [CompanyA1], []);

        scope.CanAccessCompany(TenantA, CompanyA1).Should().BeTrue();
        scope.CanAccessCompany(TenantA, CompanyA2).Should().BeFalse();
        scope.CanAccessCompany(TenantB, CompanyA1).Should().BeFalse("pertenencia tenant/empresa inconsistente");
        scope.CanCreateCompaniesIn(TenantA).Should().BeFalse();
    }

    [Fact]
    public void Un_tenant_protegido_listado_explicitamente_sigue_denegado()
    {
        var scope = new IntegrationAccessScope(false, [ZhTenant], [], true, [], [ZhTenant]);
        scope.CanAccessTenant(ZhTenant).Should().BeFalse();
    }

    [Fact]
    public void None_deniega_todo()
    {
        var none = IntegrationAccessScope.None;
        none.CanCreateTenants.Should().BeFalse();
        none.CanAccessTenant(TenantA).Should().BeFalse();
        none.CanCreateCompaniesIn(TenantA).Should().BeFalse();
        none.CanAccessCompany(TenantA, CompanyA1).Should().BeFalse();
    }
}
