using ERP.Application.Modules.Integration.Security;

namespace ERP.Infrastructure.Tests.TestData;

/// <summary>
/// ZH-PLATFORM-F2 — identidad técnica de prueba con ámbito comodín, para ejercer los handlers de
/// integración fuera de HTTP (la autenticación y los scopes se prueban en ERP.API.Tests).
/// </summary>
internal sealed class WildcardIntegrationCaller : IIntegrationCallerContext
{
    public static readonly Guid TestActorId = Guid.Parse("7a1f0c2e-0000-4000-8000-00000000c0de");

    public bool IsAuthenticated => true;
    public string ClientId => "tests-wildcard";
    public Guid ActorId => TestActorId;
    public IntegrationAccessScope Scope { get; } = new(true, [], [], true, [], []);
}
