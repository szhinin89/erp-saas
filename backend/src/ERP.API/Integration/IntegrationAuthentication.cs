using ERP.Application.Modules.Integration.Security;
using ERP.Infrastructure.Integration;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;

namespace ERP.API.Integration;

/// <summary>
/// ZH-PLATFORM-F2 — nombres de las políticas de integración. <see cref="Api"/> solo exige una identidad
/// técnica válida y nunca basta por sí sola: cada acción declara además su política de scope.
/// </summary>
public static class IntegrationPolicies
{
    public const string Api = "IntegrationApi";
    private const string Prefix = "integration-scope:";

    public const string CatalogRead = Prefix + IntegrationScopes.CatalogRead;
    public const string TenantsCreate = Prefix + IntegrationScopes.TenantsCreate;
    public const string TenantsRead = Prefix + IntegrationScopes.TenantsRead;
    public const string TenantsActivate = Prefix + IntegrationScopes.TenantsActivate;
    public const string TenantsSuspend = Prefix + IntegrationScopes.TenantsSuspend;
    public const string CompaniesCreate = Prefix + IntegrationScopes.CompaniesCreate;
    public const string CompaniesRead = Prefix + IntegrationScopes.CompaniesRead;
    public const string CompaniesActivate = Prefix + IntegrationScopes.CompaniesActivate;
    public const string CompaniesSuspend = Prefix + IntegrationScopes.CompaniesSuspend;
    public const string EntitlementsWrite = Prefix + IntegrationScopes.EntitlementsWrite;
    public const string EntitlementsRead = Prefix + IntegrationScopes.EntitlementsRead;
    public const string UsageRead = Prefix + IntegrationScopes.UsageRead;
    public const string ProvisioningCreate = Prefix + IntegrationScopes.ProvisioningCreate;
    public const string ProvisioningRead = Prefix + IntegrationScopes.ProvisioningRead;
    public const string ProvisioningInvite = Prefix + IntegrationScopes.ProvisioningInvite;
    public const string ProvisioningActivate = Prefix + IntegrationScopes.ProvisioningActivate;

    /// <summary>ZH-PLATFORM-F5-A — exige además una identidad <c>Financial</c> con contexto facturador.</summary>
    public const string FinanceContextRead = Prefix + IntegrationScopes.FinanceContextRead;

    /// <summary>ZH-PLATFORM-F5-B2 — emitir facturas (identidad Financial + scope).</summary>
    public const string FinanceInvoicesCreate = Prefix + IntegrationScopes.FinanceInvoicesCreate;

    /// <summary>ZH-PLATFORM-F5-B2 — consultar facturas (identidad Financial + scope).</summary>
    public const string FinanceInvoicesRead = Prefix + IntegrationScopes.FinanceInvoicesRead;

    /// <summary>ZH-PLATFORM-F5-C — registrar cobros bancarios (identidad Financial + scope).</summary>
    public const string FinanceCollectionsCreate = Prefix + IntegrationScopes.FinanceCollectionsCreate;

    /// <summary>ZH-PLATFORM-F5-C — consultar cobros (identidad Financial + scope).</summary>
    public const string FinanceCollectionsRead = Prefix + IntegrationScopes.FinanceCollectionsRead;

    public static string For(string scope) => Prefix + scope;

    /// <summary>Política de limitación por IP del endpoint de emisión de tokens.</summary>
    public const string TokenIpRateLimit = "integration-token-ip";
}

/// <summary>Requisito: el token técnico vigente concede <see cref="Scope"/>.</summary>
public sealed class IntegrationScopeRequirement(string scope) : IAuthorizationRequirement
{
    public string Scope { get; } = scope;
}

/// <summary>
/// Concede el requisito solo si el scope figura en el token y sigue concedido en la configuración
/// vigente del cliente (habilitado y con la misma versión de credencial). Registra cada denegación.
/// </summary>
public sealed class IntegrationScopeAuthorizationHandler : AuthorizationHandler<IntegrationScopeRequirement>
{
    private readonly IntegrationClientRegistry _registry;
    private readonly ILogger _logger;

    public IntegrationScopeAuthorizationHandler(
        IntegrationClientRegistry registry,
        ILoggerFactory loggerFactory
    )
    {
        _registry = registry;
        _logger = loggerFactory.CreateLogger(IntegrationAuditLog.Category);
    }

    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        IntegrationScopeRequirement requirement
    )
    {
        if (_registry.HasScope(context.User, requirement.Scope))
        {
            context.Succeed(requirement);
            return Task.CompletedTask;
        }

        var clientId = context.User.FindFirst(IntegrationTokenConstants.ClientIdClaim)?.Value;
        if (clientId is not null)
        {
            var actorId = Guid.TryParse(
                context.User.FindFirst(IntegrationTokenConstants.SubjectClaim)?.Value,
                out var parsed
            )
                ? parsed
                : Guid.Empty;
            var path = (context.Resource as HttpContext)?.Request.Path.Value ?? "-";
            IntegrationAuditLog.ScopeDenied(
                _logger,
                clientId,
                actorId,
                requirement.Scope,
                path,
                DateTime.UtcNow
            );
        }
        return Task.CompletedTask;
    }
}

/// <summary>
/// ZH-PLATFORM-F5-A — requisito: la identidad técnica vigente es <c>Financial</c> y conserva su contexto
/// facturador. Separa las políticas financieras de las administrativas además de la familia de scopes.
/// </summary>
public sealed class IntegrationFinancialIdentityRequirement : IAuthorizationRequirement;

/// <summary>Revalida en cada petición que la identidad sea financiera; registra cada denegación.</summary>
public sealed class IntegrationFinancialIdentityAuthorizationHandler
    : AuthorizationHandler<IntegrationFinancialIdentityRequirement>
{
    private readonly IntegrationClientRegistry _registry;
    private readonly ILogger _logger;

    public IntegrationFinancialIdentityAuthorizationHandler(
        IntegrationClientRegistry registry,
        ILoggerFactory loggerFactory
    )
    {
        _registry = registry;
        _logger = loggerFactory.CreateLogger(IntegrationAuditLog.Category);
    }

    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        IntegrationFinancialIdentityRequirement requirement
    )
    {
        if (_registry.FinancialScope(context.User) is not null)
        {
            context.Succeed(requirement);
            return Task.CompletedTask;
        }

        var clientId = context.User.FindFirst(IntegrationTokenConstants.ClientIdClaim)?.Value;
        if (clientId is not null)
        {
            var actorId = Guid.TryParse(
                context.User.FindFirst(IntegrationTokenConstants.SubjectClaim)?.Value,
                out var parsed
            )
                ? parsed
                : Guid.Empty;
            var path = (context.Resource as HttpContext)?.Request.Path.Value ?? "-";
            IntegrationAuditLog.FinancialIdentityDenied(
                _logger,
                clientId,
                actorId,
                IntegrationDenyReasons.NotFinancialIdentity,
                path,
                DateTime.UtcNow
            );
        }
        return Task.CompletedTask;
    }
}

/// <summary>
/// Registro del esquema <c>IntegrationBearer</c> y de sus políticas. El esquema por defecto sigue siendo
/// el de sesión humana: un token técnico no autentica en endpoints ordinarios (clave, emisor y audiencia
/// distintos) y un token humano no autentica en la integración. Las opciones se resuelven en tiempo de
/// petición desde <see cref="IntegrationClientRegistry"/>: integración deshabilitada o configuración
/// inválida = ninguna clave de validación = todo token técnico rechazado, sin afectar el arranque.
/// </summary>
public static class IntegrationAuthenticationExtensions
{
    public static IServiceCollection AddIntegrationAuthentication(this IServiceCollection services)
    {
        services
            .AddAuthentication()
            .AddJwtBearer(IntegrationTokenConstants.AuthenticationScheme, _ => { });

        services
            .AddOptions<JwtBearerOptions>(IntegrationTokenConstants.AuthenticationScheme)
            .Configure<IntegrationClientRegistry, ILoggerFactory>(
                (options, registry, loggerFactory) =>
                {
                    var logger = loggerFactory.CreateLogger(IntegrationAuditLog.Category);
                    options.MapInboundClaims = false;
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidIssuer = IntegrationTokenConstants.Issuer,
                        ValidateAudience = true,
                        ValidAudience = IntegrationTokenConstants.Audience,
                        ValidateLifetime = true,
                        RequireExpirationTime = true,
                        RequireSignedTokens = true,
                        ValidateIssuerSigningKey = true,
                        ValidAlgorithms = [IntegrationTokenConstants.Algorithm],
                        ClockSkew = IntegrationTokenConstants.ClockSkew,
                        NameClaimType = IntegrationTokenConstants.ClientIdClaim,
                        AuthenticationType = IntegrationTokenConstants.AuthenticationScheme,
                        IssuerSigningKeyResolver = (_, _, _, _) =>
                            registry.Current.ValidationKeys(DateTime.UtcNow),
                    };
                    options.Events = new JwtBearerEvents
                    {
                        OnTokenValidated = context =>
                        {
                            var check = registry.Check(context.Principal!);
                            if (!check.IsValid)
                            {
                                IntegrationAuditLog.AuthenticationRejected(
                                    logger,
                                    context.Principal!.FindFirst(IntegrationTokenConstants.ClientIdClaim)?.Value ?? "-",
                                    check.DenyReason!,
                                    context.Request.Path.Value ?? "-",
                                    DateTime.UtcNow
                                );
                                context.Fail(check.DenyReason!);
                            }
                            return Task.CompletedTask;
                        },
                        OnAuthenticationFailed = context =>
                        {
                            // Firma, emisor, audiencia, algoritmo o vigencia: nunca se registra el token.
                            IntegrationAuditLog.AuthenticationRejected(
                                logger,
                                "-",
                                IntegrationDenyReasons.InvalidToken,
                                context.Request.Path.Value ?? "-",
                                DateTime.UtcNow
                            );
                            return Task.CompletedTask;
                        },
                    };
                }
            );

        services.AddSingleton<IAuthorizationHandler, IntegrationScopeAuthorizationHandler>();
        services.AddSingleton<IAuthorizationHandler, IntegrationFinancialIdentityAuthorizationHandler>();
        services.AddScoped<IIntegrationCallerContext, HttpIntegrationCallerContext>();
        return services;
    }

    /// <summary>Política base y las nueve políticas de scope, todas restringidas a <c>IntegrationBearer</c>.</summary>
    public static void AddIntegrationPolicies(this AuthorizationOptions options)
    {
        options.AddPolicy(
            IntegrationPolicies.Api,
            policy =>
                policy
                    .AddAuthenticationSchemes(IntegrationTokenConstants.AuthenticationScheme)
                    .RequireAuthenticatedUser()
                    .RequireClaim(IntegrationTokenConstants.ClientIdClaim)
        );

        foreach (var scope in IntegrationScopes.Administrative)
            options.AddPolicy(
                IntegrationPolicies.For(scope),
                policy =>
                    policy
                        .AddAuthenticationSchemes(IntegrationTokenConstants.AuthenticationScheme)
                        .RequireAuthenticatedUser()
                        .AddRequirements(new IntegrationScopeRequirement(scope))
            );

        // ZH-PLATFORM-F5-A/B2/C — cada scope financiero con operación vigente (contexto, facturas y cobros) tiene
        // su política: exige el scope y una identidad Financial; ninguna política administrativa admite scopes
        // financieros.
        foreach (var scope in IntegrationScopes.FinancialWithOperation)
            options.AddPolicy(
                IntegrationPolicies.For(scope),
                policy =>
                    policy
                        .AddAuthenticationSchemes(IntegrationTokenConstants.AuthenticationScheme)
                        .RequireAuthenticatedUser()
                        .AddRequirements(
                            new IntegrationFinancialIdentityRequirement(),
                            new IntegrationScopeRequirement(scope)
                        )
            );
    }
}
