using ERP.Application.Common;
using ERP.Application.Modules.Integration.Finance;
using ERP.Application.Modules.Integration.Security;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ERP.Application.Tests.Integration;

/// <summary>
/// ZH-PLATFORM-F5-A — el handler de la consulta del contexto financiero: sin identidad Financial no
/// consulta nada (defensa en profundidad tras la política); un contexto incoherente con la persistencia se
/// rechaza con el código uniforme, sin propagar el motivo; un contexto coherente se devuelve tal cual.
/// </summary>
public sealed class FinancialIntegrationContextHandlerTests
{
    private static readonly IntegrationFinancialScope Scope = new(
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

    private static Mock<IIntegrationCallerContext> Caller(bool authenticated, IntegrationFinancialScope? financial)
    {
        var caller = new Mock<IIntegrationCallerContext>();
        caller.SetupGet(c => c.IsAuthenticated).Returns(authenticated);
        caller.SetupGet(c => c.ClientId).Returns("zh-finance");
        caller.SetupGet(c => c.ActorId).Returns(Guid.NewGuid());
        caller.SetupGet(c => c.Scope).Returns(IntegrationAccessScope.None);
        caller.SetupGet(c => c.Financial).Returns(financial);
        return caller;
    }

    private static GetFinancialIntegrationContextHandler Handler(
        Mock<IIntegrationCallerContext> caller,
        Mock<IFinancialIntegrationContextResolver> resolver
    ) => new(caller.Object, resolver.Object, NullLoggerFactory.Instance);

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task Sin_identidad_financiera_vigente_no_consulta_nada(bool authenticated, bool hasFinancial)
    {
        var resolver = new Mock<IFinancialIntegrationContextResolver>(MockBehavior.Strict);
        var handler = Handler(Caller(authenticated, hasFinancial ? Scope : null), resolver);

        var result = await handler.Handle(new GetFinancialIntegrationContextQuery(), CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Code.Should().Be(ApiResponseCodes.Common.NotFound);
        resolver.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Contexto_incoherente_responde_codigo_uniforme_sin_el_motivo()
    {
        var resolver = new Mock<IFinancialIntegrationContextResolver>();
        resolver.Setup(r => r.ResolveAsync(Scope, It.IsAny<CancellationToken>()))
            .ReturnsAsync(FinancialIntegrationContextResolution.Invalid(FinancialContextInvalidReasons.CompanyNotInTenant));

        var result = await Handler(Caller(true, Scope), resolver)
            .Handle(new GetFinancialIntegrationContextQuery(), CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Code.Should().Be(ApiResponseCodes.Integration.FinanceContextInvalid);
        result.Error.Should().NotContain(FinancialContextInvalidReasons.CompanyNotInTenant);
    }

    [Fact]
    public async Task Contexto_coherente_se_devuelve_con_el_ambito_configurado()
    {
        var dto = new IntegrationFinancialContextDto(
            Scope.TenantId, Scope.CompanyId, "ZH", "1790000000001", Scope.BranchId, "M", "Matriz",
            Scope.CashRegisterId, "C1", "Caja", Scope.EmissionPointId, "001", "001", "Physical",
            FinancialContextAvailability.Unavailable, "NotVerified", ["accounting.operationalMode"], [],
            DateTime.UtcNow, Scope.OperatorUserId, FinancialCashSessionStatus.None);
        var resolver = new Mock<IFinancialIntegrationContextResolver>();
        resolver.Setup(r => r.ResolveAsync(Scope, It.IsAny<CancellationToken>()))
            .ReturnsAsync(FinancialIntegrationContextResolution.Valid(dto));

        var result = await Handler(Caller(true, Scope), resolver)
            .Handle(new GetFinancialIntegrationContextQuery(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeSameAs(dto);
    }
}
