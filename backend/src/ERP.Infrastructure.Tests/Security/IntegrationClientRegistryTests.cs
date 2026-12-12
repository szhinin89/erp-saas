using System.Security.Claims;
using System.Text;
using ERP.Application.Modules.Integration.Security;
using ERP.Infrastructure.Integration;
using FluentAssertions;
using static ERP.Infrastructure.Tests.Security.IntegrationSecurityTestData;

namespace ERP.Infrastructure.Tests.Security;

/// <summary>
/// ZH-PLATFORM-F2 — validación fail-closed de la configuración de integración, separación de claves,
/// rotación acotada, revocación por versión/estado del cliente y ausencia de secretos en los logs.
/// </summary>
public sealed class IntegrationClientRegistryTests
{
    private static ClaimsPrincipal Principal(
        string clientId = ClientId,
        int cver = 1,
        Guid? actor = null,
        params string[] scopes
    )
    {
        var claims = new List<Claim>
        {
            new("client_id", clientId),
            new("cver", cver.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new("sub", (actor ?? ActorId).ToString()),
        };
        claims.AddRange(scopes.Select(s => new Claim("scp", s)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, IntegrationTokenConstants.AuthenticationScheme));
    }

    [Fact]
    public void Sin_seccion_o_deshabilitada_la_integracion_queda_cerrada()
    {
        var (registry, _, _) = Registry(new IntegrationOptions());

        registry.Current.Enabled.Should().BeFalse();
        registry.Current.Clients.Should().BeEmpty();
        registry.Current.ValidationKeys(DateTime.UtcNow).Should().BeEmpty();
        registry.Check(Principal()).DenyReason.Should().Be(IntegrationDenyReasons.Disabled);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("no-es-base64!!")]
    [InlineData("c2hvcnQ=")] // 5 bytes
    public void Clave_de_firma_ausente_invalida_o_corta_deshabilita_sin_lanzar(string? key)
    {
        var options = ValidOptions();
        options.SigningKey = key;

        var (registry, _, logs) = Registry(options);

        registry.Current.Enabled.Should().BeFalse();
        logs.All.Should().Contain("integration.config.invalid setting=Integration:SigningKey");
    }

    [Fact]
    public void Clave_de_firma_igual_a_la_humana_deshabilita()
    {
        var options = ValidOptions();
        options.SigningKey = Convert.ToBase64String(Encoding.UTF8.GetBytes(HumanJwtKey));

        var (registry, _, logs) = Registry(options);

        registry.Current.Enabled.Should().BeFalse();
        logs.All.Should().Contain("equal_to_human_jwt_key").And.NotContain(HumanJwtKey);
    }

    [Fact]
    public void Rotacion_la_clave_anterior_valida_solo_hasta_su_limite()
    {
        var options = ValidOptions();
        options.PreviousSigningKey = Convert.ToBase64String(PreviousKeyBytes);
        options.PreviousSigningKeyNotAfterUtc = DateTime.UtcNow.AddMinutes(15);

        var (registry, _, _) = Registry(options);

        registry.Current.ValidationKeys(DateTime.UtcNow).Should().HaveCount(2);
        registry.Current.ValidationKeys(DateTime.UtcNow.AddMinutes(16)).Should().ContainSingle();
        registry.Current.SigningKey!.Key.Should().Equal(SigningKeyBytes, "solo la vigente firma");
    }

    [Fact]
    public void Limite_de_transicion_con_desplazamiento_se_normaliza_a_UTC()
    {
        var options = ValidOptions();
        options.PreviousSigningKey = Convert.ToBase64String(PreviousKeyBytes);
        // Mismo instante expresado en UTC-05:00 (el binder lo entrega como hora local).
        var settings = Flatten(options);
        settings["Integration:PreviousSigningKeyNotAfterUtc"] = new DateTimeOffset(DateTime.UtcNow.AddMinutes(15))
            .ToOffset(TimeSpan.FromHours(-5))
            .ToString("O", System.Globalization.CultureInfo.InvariantCulture);

        var (registry, _, _) = RealRegistry(settings);

        registry.Current.PreviousSigningKeyNotAfterUtc!.Value.Kind.Should().Be(DateTimeKind.Utc);
        registry.Current.ValidationKeys(DateTime.UtcNow).Should().HaveCount(2);
        registry.Current.ValidationKeys(DateTime.UtcNow.AddMinutes(16)).Should().ContainSingle();
    }

    [Theory]
    [InlineData("no-es-fecha")]
    [InlineData("31/31/2030")]
    public void Instantes_no_convertibles_cierran_la_integracion_sin_lanzar_ni_registrar_el_valor(string instant)
    {
        var transition = Settings(s =>
        {
            s["Integration:PreviousSigningKey"] = Convert.ToBase64String(PreviousKeyBytes);
            s["Integration:PreviousSigningKeyNotAfterUtc"] = instant;
        });
        var (registry, _, logs) = RealRegistry(transition);
        registry.Current.Enabled.Should().BeFalse("la transición inválida se rechaza");
        logs.All.Should().Contain("setting=Integration:PreviousSigningKeyNotAfterUtc problem=invalid_utc_instant")
            .And.NotContain(instant);

        // Dentro de la lista el binder descarta el verificador sin lanzar: el cliente queda inválido y el
        // motivo real se registra (no un genérico «sin verificadores»).
        var secret = Settings(s => s["Integration:Clients:0:SecretHashes:0:NotAfterUtc"] = instant);
        var (secretRegistry, _, secretLogs) = RealRegistry(secret);
        secretRegistry.Current.Clients.Should().BeEmpty();
        secretLogs.All.Should().Contain("setting=Integration:Clients:0:SecretHashes problem=invalid_utc_instant")
            .And.NotContain(instant);
    }

    [Fact]
    public void Instantes_sin_zona_son_ambiguos_y_se_rechazan()
    {
        const string unzoned = "2030-01-01T00:00:00";
        var transition = Settings(s =>
        {
            s["Integration:PreviousSigningKey"] = Convert.ToBase64String(PreviousKeyBytes);
            s["Integration:PreviousSigningKeyNotAfterUtc"] = unzoned;
        });
        RealRegistry(transition).Registry.Current.Enabled.Should().BeFalse();

        var (registry, _, logs) = RealRegistry(Settings(s => s["Integration:Clients:0:SecretHashes:0:NotAfterUtc"] = unzoned));
        registry.Current.Clients.Should().BeEmpty("solo ese cliente queda invalidado");
        logs.All.Should().Contain("secret_not_after_invalid_utc_instant");
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("")]
    public void Version_de_credencial_no_convertible_invalida_el_cliente_y_queda_registrado(string version)
    {
        var (registry, _, logs) = Registry(ValidOptions(c => c.CredentialVersion = version));

        registry.Current.Enabled.Should().BeTrue("el problema es del cliente, no de la integración");
        registry.Current.Clients.Should().BeEmpty();
        logs.All.Should().Contain("problem=credential_version");
    }

    [Theory]
    [InlineData("maybe")]
    [InlineData("1")]
    public void Indicadores_no_booleanos_deshabilitan_sin_lanzar(string flag)
    {
        var global = ValidOptions();
        global.Enabled = flag;
        Registry(global).Registry.Current.Enabled.Should().BeFalse();

        var (registry, _, logs) = Registry(ValidOptions(c => c.Enabled = flag));
        registry.Current.Clients.Should().BeEmpty("un cliente con Enabled inválido nunca queda habilitado");
        logs.All.Should().Contain("invalid_boolean");
    }

    [Theory]
    [InlineData("diez")]
    [InlineData("0")]
    [InlineData("-3")]
    public void Limites_no_convertibles_deshabilitan_la_integracion(string limit)
    {
        var options = ValidOptions();
        options.TokenFailuresPerClientAndIpPerWindow = limit;

        var (registry, _, logs) = Registry(options);

        registry.Current.Enabled.Should().BeFalse();
        logs.All.Should().Contain("Integration:TokenFailuresPerClientAndIpPerWindow problem=invalid_positive_integer");
    }

    // ── OBS-01: binder e IOptionsMonitor reales ───────────────────────────────────────────────

    [Fact]
    public void Arranque_con_valores_no_convertibles_no_lanza_y_cierra_lo_afectado()
    {
        var invalidVersion = Settings(s => s["Integration:Clients:0:CredentialVersion"] = "abc");
        RealRegistry(invalidVersion).Registry.Current.Clients.Should().BeEmpty();

        var invalidFlag = Settings(s => s["Integration:Enabled"] = "maybe");
        RealRegistry(invalidFlag).Registry.Current.Enabled.Should().BeFalse();

        var invalidDate = Settings(s =>
        {
            s["Integration:PreviousSigningKey"] = Convert.ToBase64String(PreviousKeyBytes);
            s["Integration:PreviousSigningKeyNotAfterUtc"] = "not-a-date";
        });
        RealRegistry(invalidDate).Registry.Current.Enabled.Should().BeFalse();
    }

    [Fact]
    public void Recarga_con_configuracion_invalida_revoca_lo_anterior_y_una_valida_la_restablece()
    {
        var (registry, provider, logs) = RealRegistry(Settings());
        registry.Check(Principal()).IsValid.Should().BeTrue();

        // Cada recarga inválida sustituye la instantánea: el token válido antes queda rechazado.
        var invalidReloads = new[]
        {
            Settings(s => s["Integration:Enabled"] = "maybe"),
            Settings(s => s["Integration:Clients:0:CredentialVersion"] = "abc"),
            Settings(s => s["Integration:Clients:0:SecretHashes:0:NotAfterUtc"] = "31/31/2030"),
            Settings(s => s["Integration:TokenClientWindowMinutes"] = "diez"),
            Settings(s => s.Remove("Integration:ProtectedTenantIds:0")),
        };
        foreach (var settings in invalidReloads)
        {
            var reload = () => provider.Replace(settings);
            reload.Should().NotThrow("un error de configuración nunca escapa de la recarga");
            registry.Check(Principal()).IsValid.Should().BeFalse("la credencial anterior no sigue habilitada");

            provider.Replace(Settings());
            registry.Check(Principal()).IsValid.Should().BeTrue("una configuración válida se recupera");
        }

        logs.All.Should().Contain("integration.config.invalid").And.NotContain(Secret);
    }

    [Fact]
    public void Clave_anterior_sin_limite_de_transicion_deshabilita()
    {
        var options = ValidOptions();
        options.PreviousSigningKey = Convert.ToBase64String(PreviousKeyBytes);

        Registry(options).Registry.Current.Enabled.Should().BeFalse();
    }

    [Fact]
    public void Scope_desconocido_invalida_solo_ese_cliente()
    {
        var options = ValidOptions(c => c.Scopes.Add("integration.everything"));
        options.Clients.Add(Client("zh-platform-reader", Guid.NewGuid(), "zhis_other-secret-0123456789abcdefghijklmnopqrstuv"));

        var (registry, _, logs) = Registry(options);

        registry.Current.Enabled.Should().BeTrue();
        registry.Current.Clients.Keys.Should().Equal("zh-platform-reader");
        logs.All.Should().Contain("scope_not_allowed_for_kind");
    }

    [Fact]
    public void Sin_tenants_protegidos_declarados_la_integracion_no_se_habilita_ni_con_listas_explicitas()
    {
        var wildcard = ValidOptions();
        wildcard.ProtectedTenantIds = [];
        var (registry, _, logs) = Registry(wildcard);
        registry.Current.Enabled.Should().BeFalse();
        logs.All.Should().Contain("Integration:ProtectedTenantIds problem=required");

        var explicitList = ValidOptions(c =>
        {
            c.TenantScope = [Guid.NewGuid().ToString()];
            c.CompanyScope = [Guid.NewGuid().ToString()];
        });
        explicitList.ProtectedTenantIds = [];
        Registry(explicitList).Registry.Current.Enabled.Should().BeFalse("una lista explícita podría nombrar al tenant de ZH");
    }

    [Fact]
    public void Lista_administrativa_no_puede_incluir_un_tenant_protegido()
    {
        var options = ValidOptions(c => c.TenantScope = [ProtectedTenant.ToString()]);
        var mixed = ValidOptions(c => c.TenantScope = [Guid.NewGuid().ToString(), ProtectedTenant.ToString()]);

        Registry(options).Registry.Current.Clients.Should().BeEmpty();
        var (registry, _, logs) = Registry(mixed);
        registry.Current.Clients.Should().BeEmpty("basta un tenant protegido en la lista");
        logs.All.Should().Contain("protected_tenant_in_administrative_scope");
    }

    [Fact]
    public void Tenant_permitido_y_excluido_a_la_vez_es_configuracion_contradictoria()
    {
        var tenant = Guid.NewGuid().ToString();
        var options = ValidOptions(c =>
        {
            c.TenantScope = [tenant];
            c.ExcludedTenantIds = [tenant];
        });

        var (registry, _, logs) = Registry(options);

        registry.Current.Clients.Should().BeEmpty();
        logs.All.Should().Contain("tenant_both_allowed_and_excluded");
    }

    [Fact]
    public void Ambito_administrativo_explicito_nunca_alcanza_tenants_protegidos_ni_sus_empresas()
    {
        var tenantA = Guid.NewGuid();
        var companyA = Guid.NewGuid();
        var zhCompany = Guid.NewGuid();
        // La lista de empresas no se puede contrastar con la base al cargar: nombrar una empresa de ZH
        // es válido como configuración, pero en ejecución manda el tenant real de la empresa.
        var options = ValidOptions(c =>
        {
            c.TenantScope = [tenantA.ToString()];
            c.CompanyScope = [companyA.ToString(), zhCompany.ToString()];
        });

        var scope = Registry(options).Registry.Current.Clients[ClientId].AccessScope;

        scope.CanAccessCompany(tenantA, companyA).Should().BeTrue();
        scope.CanAccessCompany(ProtectedTenant, zhCompany).Should().BeFalse();
        scope.CanAccessTenant(ProtectedTenant).Should().BeFalse();
        scope.CanCreateTenants.Should().BeFalse();
        scope.CanCreateCompaniesIn(ProtectedTenant).Should().BeFalse();
    }

    [Fact]
    public void Comodin_administrativo_con_varios_protegidos_los_excluye_a_todos()
    {
        var secondZh = Guid.NewGuid();
        var options = ValidOptions();
        options.ProtectedTenantIds.Add(secondZh.ToString());

        var scope = Registry(options).Registry.Current.Clients[ClientId].AccessScope;

        scope.CanAccessTenant(ProtectedTenant).Should().BeFalse();
        scope.CanAccessTenant(secondZh).Should().BeFalse();
        scope.CanAccessTenant(Guid.NewGuid()).Should().BeTrue();
    }

    [Theory]
    [InlineData("0")]
    [InlineData("administrative")]
    [InlineData("Billing")]
    [InlineData(null)]
    public void Kind_debe_ser_un_nombre_exacto(string? kind)
    {
        Registry(ValidOptions(c => c.Kind = kind)).Registry.Current.Clients.Should().BeEmpty();
    }

    [Fact]
    public void Identidad_financiera_no_admite_scopes_administrativos_ni_comodines()
    {
        var withAdminScope = ValidOptions(c =>
        {
            c.Kind = "Financial";
            c.TenantScope = [ProtectedTenant.ToString()];
            c.CompanyScope = [Guid.NewGuid().ToString()];
        });
        Registry(withAdminScope).Registry.Current.Clients.Should().BeEmpty();

        var wildcard = ValidOptions(c =>
        {
            c.Kind = "Financial";
            c.Scopes = [];
        });
        Registry(wildcard).Registry.Current.Clients.Should().BeEmpty();

        var subscriberTenant = ValidOptions(c =>
        {
            c.Kind = "Financial";
            c.Scopes = [];
            c.TenantScope = [Guid.NewGuid().ToString()];
            c.CompanyScope = [Guid.NewGuid().ToString()];
        });
        Registry(subscriberTenant).Registry.Current.Clients.Should().BeEmpty(
            "la identidad financiera solo puede apuntar a la empresa emisora de ZH");
    }

    [Fact]
    public void Identidad_financiera_valida_no_tiene_ambito_administrativo()
    {
        var issuerCompany = Guid.NewGuid();
        var options = ValidOptions(c =>
        {
            c.Kind = "Financial";
            c.Scopes = [];
            c.TenantScope = [ProtectedTenant.ToString()];
            c.CompanyScope = [issuerCompany.ToString()];
        });

        var client = Registry(options).Registry.Current.Clients[ClientId];

        client.Kind.Should().Be(IntegrationClientKind.Financial);
        client.Scopes.Should().BeEmpty();
        client.AccessScope.CanAccessCompany(ProtectedTenant, issuerCompany).Should().BeFalse();
        client.AccessScope.CanAccessTenant(Guid.NewGuid()).Should().BeFalse();
    }

    [Fact]
    public void ClientId_o_actor_duplicados_invalidan_a_todos_los_implicados()
    {
        var options = ValidOptions();
        options.Clients.Add(Client(ClientId, Guid.NewGuid(), "zhis_dup-secret-0123456789abcdefghijklmnopqrstuvwx"));
        options.Clients.Add(Client("zh-other", ActorId, "zhis_dup-actor-0123456789abcdefghijklmnopqrstuvwx"));

        Registry(options).Registry.Current.Clients.Should().BeEmpty();
    }

    [Fact]
    public void Check_exige_cliente_habilitado_misma_version_y_mismo_actor()
    {
        var (registry, monitor, _) = Registry(ValidOptions());

        registry.Check(Principal()).IsValid.Should().BeTrue();
        registry.Check(Principal(cver: 2)).DenyReason.Should().Be(IntegrationDenyReasons.CredentialRevoked);
        registry.Check(Principal(actor: Guid.NewGuid())).DenyReason.Should().Be(IntegrationDenyReasons.InvalidToken);
        registry.Check(Principal(clientId: "zh-unknown")).DenyReason.Should().Be(IntegrationDenyReasons.InvalidClient);

        // Revocación por versión: la configuración recargada invalida los tokens ya emitidos.
        monitor.Set(ValidOptions(c => c.CredentialVersion = "2"));
        registry.Check(Principal(cver: 1)).DenyReason.Should().Be(IntegrationDenyReasons.CredentialRevoked);
        registry.Check(Principal(cver: 2)).IsValid.Should().BeTrue();

        // Deshabilitar el cliente.
        monitor.Set(ValidOptions(c => c.Enabled = "false"));
        registry.Check(Principal()).DenyReason.Should().Be(IntegrationDenyReasons.ClientDisabled);
    }

    [Fact]
    public void HasScope_exige_el_scope_en_el_token_y_en_la_configuracion_vigente()
    {
        var (registry, monitor, _) = Registry(ValidOptions());

        registry.HasScope(Principal(scopes: IntegrationScopes.TenantsRead), IntegrationScopes.TenantsRead).Should().BeTrue();
        registry.HasScope(Principal(scopes: IntegrationScopes.TenantsRead), IntegrationScopes.TenantsActivate)
            .Should().BeFalse("leer no autoriza escribir");

        monitor.Set(ValidOptions(c => c.Scopes = [IntegrationScopes.CatalogRead]));
        registry.HasScope(Principal(scopes: IntegrationScopes.TenantsRead), IntegrationScopes.TenantsRead)
            .Should().BeFalse("retirar un scope surte efecto sin esperar al vencimiento");
    }

    [Fact]
    public void Los_logs_de_configuracion_no_contienen_claves_ni_verificadores()
    {
        var options = ValidOptions();
        options.PreviousSigningKey = Convert.ToBase64String(PreviousKeyBytes);
        options.PreviousSigningKeyNotAfterUtc = null; // fuerza un error de configuración

        var (_, _, logs) = Registry(options);

        logs.Messages.Should().NotBeEmpty();
        logs.All.Should()
            .NotContain(options.SigningKey!)
            .And.NotContain(options.PreviousSigningKey)
            .And.NotContain(IntegrationCredentialGenerator.ComputeVerifier(Secret))
            .And.NotContain(Secret);
    }
}
