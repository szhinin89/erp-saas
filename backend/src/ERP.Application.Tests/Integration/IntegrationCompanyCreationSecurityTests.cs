using ERP.Application.Common;
using ERP.Application.Modules.Integration;
using ERP.Application.Modules.Integration.Security;
using ERP.Application.Modules.Integration.UseCases;
using ERP.Domain.Access.Entities;
using ERP.Domain.Access.Interfaces;
using ERP.Domain.Kernel.Security;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Company.Interfaces;
using ERP.Domain.Tenants.Entities;
using ERP.Domain.Tenants.Interfaces;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ERP.Application.Tests.Integration;

/// <summary>
/// Entorno del handler de alta de empresa por integración: tenant activo, creador activo con membresía
/// activa en una empresa del tenant y cliente técnico con ámbito comodín. Cada prueba altera un solo
/// aspecto.
/// </summary>
internal sealed class IntegrationCompanyHandlerHarness
{
    public const string ValidRuc = "1710034065001";

    public Tenant Tenant { get; } = Tenant.Create("Cliente", $"cliente-{Guid.NewGuid():N}", Guid.NewGuid());
    public IdentityUser Creator { get; } =
        IdentityUser.Create($"u{Guid.NewGuid():N}"[..12], "Ana", "Admin", null, "HASH", Guid.NewGuid());
    public Mock<ICompanyProvisioningService> Provisioning { get; } = new();
    public Mock<ITenantRepository> Tenants { get; } = new();
    public Mock<IAccessRepository> Access { get; } = new();
    public Mock<ICompanyRepository> Companies { get; } = new();
    public IntegrationAccessScope Scope { get; set; } = new(true, [], [], true, [], []);
    public Company CreatorCompany { get; }

    public IntegrationCompanyHandlerHarness()
    {
        CreatorCompany = Company.CreateManaged(Tenant.Id, "1790012345001", "Empresa del creador", createdBy: Guid.NewGuid());
        Tenants.Setup(t => t.GetByIdAsync(Tenant.Id, It.IsAny<CancellationToken>())).ReturnsAsync(Tenant);
        Access.Setup(a => a.GetUserByIdAsync(Creator.Id, It.IsAny<CancellationToken>())).ReturnsAsync(Creator);
        Access
            .Setup(a => a.GetActiveGlobalUserIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        MemberOf(CreatorCompany);
        Provisioning
            .Setup(p => p.CreateManagedCompanyAsync(
                It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>(), It.IsAny<InitialCompanyAdministrator?>()))
            .ReturnsAsync(() => Company.CreateManaged(Tenant.Id, ValidRuc, "ACME", createdBy: Creator.Id));
    }

    public void MemberOf(Company company)
    {
        Access
            .Setup(a => a.GetActiveCompanyUserMembershipsForUserSystemAsync(Creator.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([CompanyUserMembership.Create(company.Id, Creator.Id, SecurityRoles.Admin, null, Guid.NewGuid())]);
        Companies
            .Setup(c => c.GetTrackedByIdForIntegrationAsync(company.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(company);
    }

    public CreateIntegrationCompanyCommand Command(Guid? tenantId = null, Guid? creatorId = null, string? branding = null) =>
        new(new IntegrationCompanyCreateRequest(
            tenantId ?? Tenant.Id, ValidRuc, "ACME", "Dir", creatorId ?? Creator.Id, BrandingJson: branding));

    public Task<Result<IntegrationCompanyStatusDto>> SendAsync(CreateIntegrationCompanyCommand command)
    {
        var caller = new Mock<IIntegrationCallerContext>();
        caller.SetupGet(c => c.IsAuthenticated).Returns(true);
        caller.SetupGet(c => c.ClientId).Returns("tests");
        caller.SetupGet(c => c.ActorId).Returns(Guid.NewGuid());
        caller.SetupGet(c => c.Scope).Returns(() => Scope);
        return new CreateIntegrationCompanyHandler(
            Provisioning.Object,
            Tenants.Object,
            Access.Object,
            Companies.Object,
            caller.Object,
            NullLoggerFactory.Instance
        ).Handle(command, CancellationToken.None);
    }

    public void ProvisioningNeverCalled() => Provisioning.Invocations.Should().BeEmpty("un rechazo no aprovisiona nada");
}

/// <summary>
/// ZH-PLATFORM-F2 (D2) — <c>POST /api/integration/v1/companies</c>: el creador y el contexto de creación
/// se validan antes de aprovisionar; cualquier rechazo deja el aprovisionamiento sin invocar.
/// </summary>
public sealed class IntegrationCompanyCreationSecurityTests
{
    private static readonly CreateIntegrationCompanyCommandValidator Validator = new();

    [Fact]
    public async Task Creador_valido_en_el_ambito_aprovisiona_con_rol_Admin()
    {
        var h = new IntegrationCompanyHandlerHarness();

        var result = await h.SendAsync(h.Command());

        result.IsSuccess.Should().BeTrue(result.Error);
        var args = h.Provisioning.Invocations.Single().Arguments;
        args[0].Should().Be(h.Tenant.Id);
        args[4].Should().Be(h.Creator.Id);
        args[5].Should().Be(SecurityRoles.Admin);
    }

    [Fact]
    public async Task Creador_de_otro_tenant_se_rechaza_sin_efectos()
    {
        var h = new IntegrationCompanyHandlerHarness();
        h.MemberOf(Company.CreateManaged(Guid.NewGuid(), "1790012345001", "Ajena", createdBy: Guid.NewGuid()));

        var result = await h.SendAsync(h.Command());

        result.Code.Should().Be(ApiResponseCodes.Common.ValidationError);
        h.ProvisioningNeverCalled();
    }

    [Fact]
    public async Task Creador_sin_membresia_activa_se_rechaza_sin_efectos()
    {
        var h = new IntegrationCompanyHandlerHarness();
        h.Access
            .Setup(a => a.GetActiveCompanyUserMembershipsForUserSystemAsync(h.Creator.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        (await h.SendAsync(h.Command())).Code.Should().Be(ApiResponseCodes.Common.ValidationError);
        h.ProvisioningNeverCalled();
    }

    [Fact]
    public async Task Creador_inactivo_se_rechaza_sin_efectos()
    {
        var h = new IntegrationCompanyHandlerHarness();
        h.Creator.Deactivate(Guid.NewGuid());

        (await h.SendAsync(h.Command())).Code.Should().Be(ApiResponseCodes.Common.ValidationError);
        h.ProvisioningNeverCalled();
    }

    [Fact]
    public async Task AdminGlobalCore_no_puede_ser_el_administrador_de_la_empresa_creada()
    {
        var h = new IntegrationCompanyHandlerHarness();
        h.Access
            .Setup(a => a.GetActiveGlobalUserIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([h.Creator.Id]);

        (await h.SendAsync(h.Command())).Code.Should().Be(ApiResponseCodes.Common.ValidationError);
        h.ProvisioningNeverCalled();
    }

    [Fact]
    public async Task Creador_inexistente_y_vacio_se_rechazan_con_el_mismo_mensaje()
    {
        var h = new IntegrationCompanyHandlerHarness();
        var unknown = await h.SendAsync(h.Command(creatorId: Guid.NewGuid()));
        var empty = await h.SendAsync(h.Command(creatorId: Guid.Empty));
        h.Creator.Deactivate(Guid.NewGuid());
        var inactive = await h.SendAsync(h.Command());

        unknown.Error.Should().Be(empty.Error).And.Be(inactive.Error, "no se revela la causa del rechazo");
        h.ProvisioningNeverCalled();
    }

    [Fact]
    public async Task Tenant_fuera_del_ambito_responde_como_inexistente()
    {
        var h = new IntegrationCompanyHandlerHarness
        {
            Scope = new IntegrationAccessScope(false, [Guid.NewGuid()], [], true, [], []),
        };

        var outOfScope = await h.SendAsync(h.Command());
        var missing = await h.SendAsync(h.Command(tenantId: Guid.NewGuid()));

        outOfScope.Code.Should().Be(ApiResponseCodes.Common.NotFound);
        missing.Code.Should().Be(ApiResponseCodes.Common.NotFound);
        outOfScope.Error.Should().Be(missing.Error);
        h.Tenants.Verify(t => t.GetByIdAsync(h.Tenant.Id, It.IsAny<CancellationToken>()), Times.Never,
            "fuera de ámbito no se consulta el tenant");
        h.ProvisioningNeverCalled();
    }

    [Fact]
    public async Task Tenant_protegido_o_excluido_no_admite_altas_ni_con_comodin()
    {
        var h = new IntegrationCompanyHandlerHarness();
        h.Scope = new IntegrationAccessScope(true, [], [], true, [], [h.Tenant.Id]);
        (await h.SendAsync(h.Command())).Code.Should().Be(ApiResponseCodes.Common.NotFound);

        h.Scope = new IntegrationAccessScope(true, [], [h.Tenant.Id], true, [], []);
        (await h.SendAsync(h.Command())).Code.Should().Be(ApiResponseCodes.Common.NotFound);
        h.ProvisioningNeverCalled();
    }

    [Fact]
    public async Task Lista_cerrada_de_empresas_no_puede_crear_empresas()
    {
        var h = new IntegrationCompanyHandlerHarness
        {
            Scope = new IntegrationAccessScope(true, [], [], false, [Guid.NewGuid()], []),
        };

        (await h.SendAsync(h.Command())).Code.Should().Be(ApiResponseCodes.Common.NotFound);
        h.ProvisioningNeverCalled();
    }

    [Fact]
    public async Task Tenant_inactivo_se_rechaza_sin_efectos()
    {
        var h = new IntegrationCompanyHandlerHarness();
        h.Tenant.Deactivate(Guid.NewGuid());

        (await h.SendAsync(h.Command())).Code.Should().Be(ApiResponseCodes.Common.ValidationError);
        h.ProvisioningNeverCalled();
    }

    [Theory]
    [InlineData("User")]
    [InlineData("admin")]
    [InlineData("ADMIN")]
    [InlineData("SuperAdmin")]
    [InlineData("GlobalAdmin")]
    [InlineData("")]
    public void Rol_de_creador_distinto_de_Admin_exacto_se_rechaza(string role)
    {
        var command = new CreateIntegrationCompanyCommand(new IntegrationCompanyCreateRequest(
            Guid.NewGuid(), IntegrationCompanyHandlerHarness.ValidRuc, "ACME", "Dir", Guid.NewGuid(), CreatorRole: role));

        var result = Validator.Validate(command);

        result.Errors.Should().ContainSingle(e => e.PropertyName == "Request.CreatorRole")
            .Which.ErrorMessage.Should().Be(CreateIntegrationCompanyCommandValidator.UnsupportedCreatorRoleMessage);
    }

    [Fact]
    public void Rol_Admin_por_defecto_es_valido() =>
        Validator.Validate(new IntegrationCompanyHandlerHarness().Command()).IsValid.Should().BeTrue();
}
