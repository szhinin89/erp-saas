using ERP.Application.Common;
using ERP.Application.Common.Interfaces;
using ERP.Application.Modules.Integration.Entitlements;
using ERP.Application.Modules.Integration.Provisioning;
using ERP.Application.Modules.Integration.Security;
using ERP.Domain.Access.Interfaces;
using ERP.Domain.CommercialEntitlements;
using ERP.Domain.Tenants.Interfaces;
using FluentAssertions;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ERP.Application.Tests.Integration;

/// <summary>
/// ZH-PLATFORM-F4-B — en Standalone el aprovisionamiento automatizado no aplica: responde
/// <c>PROVISIONING_NOT_APPLICABLE</c> sin tocar la persistencia, los tenants, la identidad ni la
/// publicación comercial (First Run y el aprovisionamiento manual no cambian).
/// </summary>
public sealed class TenantProvisioningStandaloneTests
{
    private static Mock<IDeploymentModeProvider> Standalone()
    {
        var mode = new Mock<IDeploymentModeProvider>();
        mode.SetupGet(m => m.Mode).Returns(DeploymentMode.Standalone);
        return mode;
    }

    private static Mock<IIntegrationCallerContext> Caller()
    {
        var caller = new Mock<IIntegrationCallerContext>();
        caller.SetupGet(c => c.IsAuthenticated).Returns(true);
        caller.SetupGet(c => c.ClientId).Returns("zh-platform-admin");
        caller.SetupGet(c => c.ActorId).Returns(Guid.NewGuid());
        caller.SetupGet(c => c.Scope).Returns(new IntegrationAccessScope(true, [], [], true, [], []));
        return caller;
    }

    [Fact]
    public async Task Standalone_rechaza_el_aprovisionamiento_sin_efectos()
    {
        var store = new Mock<ITenantProvisioningStore>(MockBehavior.Strict);
        var unitOfWork = new Mock<IUnitOfWork>(MockBehavior.Strict);
        var tenants = new Mock<ITenantRepository>(MockBehavior.Strict);
        var access = new Mock<IAccessRepository>(MockBehavior.Strict);
        var companies = new Mock<ICompanyProvisioningService>(MockBehavior.Strict);
        var sender = new Mock<ISender>(MockBehavior.Strict);
        var handler = new StartTenantProvisioningHandler(
            store.Object,
            unitOfWork.Object,
            Caller().Object,
            TimeProvider.System,
            NullLoggerFactory.Instance,
            Standalone().Object,
            tenants.Object,
            access.Object,
            companies.Object,
            new Mock<IPasswordHasher>(MockBehavior.Strict).Object,
            sender.Object,
            new Mock<ICommercialUsageStore>(MockBehavior.Strict).Object
        );

        var result = await handler.Handle(
            new StartTenantProvisioningCommand(new TenantProvisioningRequest(Guid.NewGuid(), null, null, null, null), null),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeFalse();
        result.Code.Should().Be(ApiResponseCodes.Provisioning.NotApplicable);
        store.VerifyNoOtherCalls();
        tenants.VerifyNoOtherCalls();
        access.VerifyNoOtherCalls();
        companies.VerifyNoOtherCalls();
        sender.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Standalone_rechaza_la_activacion_sin_tocar_el_tenant()
    {
        var store = new Mock<ITenantProvisioningStore>();
        var provisioning = ERP.Domain.Provisioning.TenantProvisioning.Register(
            "zh-platform-admin", Guid.NewGuid(), "sha256:x", Guid.NewGuid(), null, DateTime.UtcNow);
        store.Setup(s => s.FindAsync(provisioning.Id, It.IsAny<CancellationToken>())).ReturnsAsync(provisioning);
        var tenants = new Mock<ITenantRepository>(MockBehavior.Strict);
        var handler = new ActivateTenantProvisioningHandler(
            store.Object,
            new Mock<IUnitOfWork>(MockBehavior.Strict).Object,
            Caller().Object,
            TimeProvider.System,
            NullLoggerFactory.Instance,
            Standalone().Object,
            tenants.Object,
            new Mock<IAccessRepository>(MockBehavior.Strict).Object,
            new Mock<ERP.Domain.Modules.Company.Interfaces.ICompanyRepository>(MockBehavior.Strict).Object,
            new Mock<ICommercialUsageStore>(MockBehavior.Strict).Object,
            new Mock<ICommercialLimitGuard>(MockBehavior.Strict).Object
        );

        var result = await handler.Handle(new ActivateTenantProvisioningCommand(provisioning.Id, null), CancellationToken.None);

        result.Code.Should().Be(ApiResponseCodes.Provisioning.NotApplicable);
        tenants.VerifyNoOtherCalls();
    }
}
