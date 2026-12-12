using System.IdentityModel.Tokens.Jwt;
using ERP.Application.Common;
using ERP.Application.Modules.Integration.Security;
using ERP.Infrastructure.Integration;
using FluentAssertions;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.IdentityModel.Tokens;
using static ERP.Infrastructure.Tests.Security.IntegrationSecurityTestData;

namespace ERP.Infrastructure.Tests.Security;

/// <summary>
/// ZH-PLATFORM-F2 — emisión de tokens técnicos: claims, vigencia de 10 minutos, firma exclusiva,
/// respuesta uniforme ante cualquier credencial rechazada, rotación del secreto, límite por identidad
/// técnica y ausencia de secretos y tokens en la auditoría.
/// </summary>
public sealed class IntegrationTokenServiceTests
{
    private const string LegitIp = "198.51.100.10";
    private const string AttackerIp = "203.0.113.66";

    private static (IntegrationTokenService Service, IntegrationClientRegistry Registry, MutableConfigurationProvider Monitor, CapturingLoggerFactory Logs)
        Create(IntegrationOptions options)
    {
        var (registry, monitor, logs) = Registry(options);
        var cache = new MemoryDistributedCache(Microsoft.Extensions.Options.Options.Create(new MemoryDistributedCacheOptions()));
        return (new IntegrationTokenService(registry, cache, logs), registry, monitor, logs);
    }

    [Fact]
    public async Task Emision_valida_firma_con_la_clave_de_integracion_y_dura_10_minutos()
    {
        var (service, _, _, _) = Create(ValidOptions(c => c.Scopes = [IntegrationScopes.CatalogRead, IntegrationScopes.TenantsRead]));

        var result = await service.IssueAsync(ClientId, Secret, LegitIp, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var dto = result.Value!;
        dto.TokenType.Should().Be("Bearer");
        dto.ExpiresIn.Should().Be(600);
        dto.Scopes.Should().Equal(IntegrationScopes.CatalogRead, IntegrationScopes.TenantsRead);
        dto.AccessToken.Should().NotContain(Secret);

        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        var principal = handler.ValidateToken(
            dto.AccessToken,
            new TokenValidationParameters
            {
                ValidIssuer = "zh-erp-integration",
                ValidAudience = "zh-erp-integration-api",
                IssuerSigningKey = new SymmetricSecurityKey(SigningKeyBytes),
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                ClockSkew = TimeSpan.Zero,
            },
            out var validated
        );
        principal.FindFirst("sub")!.Value.Should().Be(ActorId.ToString());
        principal.FindFirst("client_id")!.Value.Should().Be(ClientId);
        principal.FindFirst("cver")!.Value.Should().Be("1");
        principal.FindAll("scp").Select(c => c.Value).Should().BeEquivalentTo(dto.Scopes);
        principal.FindFirst("tenant_id").Should().BeNull("un token técnico no lleva contexto humano");
        principal.FindFirst("role").Should().BeNull();
        (validated.ValidTo - validated.ValidFrom).Should().Be(TimeSpan.FromMinutes(10));
    }

    [Fact]
    public async Task Cualquier_credencial_rechazada_responde_igual()
    {
        var options = ValidOptions();
        options.Clients.Add(Client("zh-disabled", Guid.NewGuid(), "zhis_disabled-secret-0123456789abcdefghijklmno"));
        options.Clients[1].Enabled = "false";
        var (service, _, _, _) = Create(options);

        var wrongSecret = await service.IssueAsync(ClientId, Secret + "x", LegitIp, CancellationToken.None);
        var unknown = await service.IssueAsync("zh-unknown", Secret, LegitIp, CancellationToken.None);
        var disabled = await service.IssueAsync("zh-disabled", "zhis_disabled-secret-0123456789abcdefghijklmno", LegitIp, CancellationToken.None);
        var empty = await service.IssueAsync(null, null, LegitIp, CancellationToken.None);

        foreach (var result in new[] { wrongSecret, unknown, disabled, empty })
        {
            result.IsSuccess.Should().BeFalse();
            result.Code.Should().Be(ApiResponseCodes.Integration.InvalidClient);
            result.Error.Should().Be(wrongSecret.Error, "el mensaje no revela la causa");
        }
    }

    [Fact]
    public async Task Integracion_deshabilitada_no_emite_tokens()
    {
        var options = ValidOptions();
        options.Enabled = "false";
        var (service, _, _, _) = Create(options);

        (await service.IssueAsync(ClientId, Secret, LegitIp, CancellationToken.None)).Code
            .Should().Be(ApiResponseCodes.Integration.InvalidClient);
    }

    [Fact]
    public async Task Rotacion_del_secreto_acepta_el_nuevo_y_el_anterior_hasta_su_limite()
    {
        const string newSecret = "zhis_rotated-secret-0123456789abcdefghijklmnopqrstu";
        var options = ValidOptions(c =>
        {
            c.SecretHashes[0].NotAfterUtc = DateTime.UtcNow.AddMinutes(-1); // anterior ya retirado
            c.SecretHashes.Add(new() { Sha256 = IntegrationCredentialGenerator.ComputeVerifier(newSecret) });
        });
        var (service, _, _, _) = Create(options);

        (await service.IssueAsync(ClientId, Secret, LegitIp, CancellationToken.None)).IsSuccess.Should().BeFalse();
        (await service.IssueAsync(ClientId, newSecret, LegitIp, CancellationToken.None)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Credenciales_incorrectas_de_un_tercero_no_agotan_la_cuota_de_la_identidad_legitima()
    {
        var options = ValidOptions();
        options.TokenFailuresPerClientAndIpPerWindow = "3";
        options.TokenRequestsPerClientPerWindow = "5";
        var (service, _, _, _) = Create(options);

        // Ataque sostenido con el clientId real desde otra IP (muy por encima de ambos límites).
        for (var i = 0; i < 20; i++)
            await service.IssueAsync(ClientId, "zhis_guess-" + i, AttackerIp, CancellationToken.None);

        var legit = await service.IssueAsync(ClientId, Secret, LegitIp, CancellationToken.None);
        legit.IsSuccess.Should().BeTrue("los intentos fallidos ajenos no consumen la cuota de emisión");
    }

    [Fact]
    public async Task Intentos_fallidos_reiterados_bloquean_el_par_identidad_IP_incluso_con_el_secreto_correcto()
    {
        var options = ValidOptions();
        options.TokenFailuresPerClientAndIpPerWindow = "3";
        var (service, _, _, logs) = Create(options);

        for (var i = 0; i < 3; i++)
            (await service.IssueAsync(ClientId, "zhis_guess-" + i, AttackerIp, CancellationToken.None)).Code
                .Should().Be(ApiResponseCodes.Integration.InvalidClient);

        // Agotado el par, ni siquiera el secreto correcto se verifica desde esa IP (fuerza bruta acotada).
        (await service.IssueAsync(ClientId, Secret, AttackerIp, CancellationToken.None)).Code
            .Should().Be(ApiResponseCodes.Common.RateLimited);
        logs.All.Should().Contain("integration.token.denied client_id=zh-platform-admin reason=rate_limited")
            .And.NotContain("zhis_guess-");
    }

    [Fact]
    public async Task Las_emisiones_validas_no_cuentan_como_fallos_y_tienen_su_propio_limite()
    {
        var options = ValidOptions();
        options.TokenFailuresPerClientAndIpPerWindow = "1";
        options.TokenRequestsPerClientPerWindow = "3";
        var (service, _, _, _) = Create(options);

        // Con un único fallo permitido, tres emisiones válidas seguidas no se bloquean: la reserva se devuelve.
        for (var i = 0; i < 3; i++)
            (await service.IssueAsync(ClientId, Secret, LegitIp, CancellationToken.None)).IsSuccess
                .Should().BeTrue($"emisión {i + 1}");

        // La cuarta excede el límite de emisiones de la identidad (solo alcanzable con el secreto).
        (await service.IssueAsync(ClientId, Secret, LegitIp, CancellationToken.None)).Code
            .Should().Be(ApiResponseCodes.Common.RateLimited);
    }

    [Fact]
    public async Task Clientes_inexistentes_y_existentes_se_limitan_igual_sin_revelar_cuales_existen()
    {
        var options = ValidOptions();
        options.TokenFailuresPerClientAndIpPerWindow = "2";
        var (service, _, _, _) = Create(options);

        var known = new List<string?>();
        var unknown = new List<string?>();
        for (var i = 0; i < 3; i++)
        {
            known.Add((await service.IssueAsync(ClientId, "wrong", AttackerIp, CancellationToken.None)).Code);
            unknown.Add((await service.IssueAsync("zh-ghost", "wrong", AttackerIp, CancellationToken.None)).Code);
        }

        known.Should().Equal(unknown);
        known.Should().Equal(
            ApiResponseCodes.Integration.InvalidClient,
            ApiResponseCodes.Integration.InvalidClient,
            ApiResponseCodes.Common.RateLimited
        );
    }

    [Fact]
    public async Task La_auditoria_registra_emision_y_rechazo_sin_secretos_ni_tokens()
    {
        var (service, _, _, logs) = Create(ValidOptions());

        var issued = await service.IssueAsync(ClientId, Secret, LegitIp, CancellationToken.None);
        await service.IssueAsync(ClientId, "zhis_wrong-secret-value", LegitIp, CancellationToken.None);

        logs.All.Should().Contain("integration.token.issued client_id=zh-platform-admin")
            .And.Contain($"actor_id={ActorId}")
            .And.Contain("integration.token.denied client_id=zh-platform-admin reason=invalid_secret");
        logs.All.Should()
            .NotContain(Secret)
            .And.NotContain("zhis_wrong-secret-value")
            .And.NotContain(issued.Value!.AccessToken)
            .And.NotContain(IntegrationCredentialGenerator.ComputeVerifier(Secret));
    }

    [Fact]
    public void El_generador_produce_secretos_de_256_bits_y_su_verificador()
    {
        var (secret, verifier) = IntegrationCredentialGenerator.NewClientSecret();
        var (other, _) = IntegrationCredentialGenerator.NewClientSecret();

        secret.Should().StartWith("zhis_").And.HaveLength(5 + 43).And.NotBe(other);
        verifier.Should().MatchRegex("^[0-9a-f]{64}$").And.Be(IntegrationCredentialGenerator.ComputeVerifier(secret));
        Convert.FromBase64String(IntegrationCredentialGenerator.NewSigningKey()).Should().HaveCount(32);
    }
}
