using System.Runtime.ExceptionServices;
using ERP.Application.Auth.UseCases.PasswordReset;
using ERP.Application.Common;
using ERP.Application.Common.Idempotency;
using ERP.Application.Common.Interfaces;
using ERP.Application.Modules.Integration.Entitlements;
using ERP.Application.Modules.Integration.Security;
using ERP.Application.Modules.Integration.UseCases;
using ERP.Domain.Access.Entities;
using ERP.Domain.Access.Interfaces;
using ERP.Domain.CommercialEntitlements;
using ERP.Domain.Exceptions;
using ERP.Domain.Kernel;
using ERP.Domain.Kernel.Security;
using ERP.Domain.Modules.Company.Interfaces;
using ERP.Domain.Provisioning;
using ERP.Domain.Tenants.Entities;
using ERP.Domain.Tenants.Interfaces;
using MediatR;
using Microsoft.Extensions.Logging;

namespace ERP.Application.Modules.Integration.Provisioning;

// ZH-PLATFORM-F4-B — aprovisionamiento automatizado de clientes ManagedSaaS (F0-D07, D13). Orquestador
// persistente por etapas: cada etapa es una transacción propia, idempotente y recuperable desde la etapa
// confirmada en tenant_provisionings (bloqueo de fila). No hay transacción global: ante un fallo se
// conservan solo las etapas confirmadas, el tenant sigue inactivo (bloqueo de acceso operativo) y nada se
// elimina. Reutiliza la creación de tenants, la publicación F3, CompanyProvisioningService (H-16, H-25,
// bootstrap, límites F4-A) y la identidad existente; no cambia los flujos manuales.

public sealed record StartTenantProvisioningCommand(TenantProvisioningRequest Request, string? CorrelationId)
    : IRequest<Result<TenantProvisioningStatusDto>>,
        IPlatformScopedRequest;

public sealed record GetTenantProvisioningQuery(Guid Id)
    : IRequest<Result<TenantProvisioningStatusDto>>,
        IPlatformScopedRequest;

public sealed record IssueTenantProvisioningInvitationCommand(Guid Id, string? CorrelationId)
    : IRequest<Result<TenantProvisioningInvitationDto>>,
        IPlatformScopedRequest;

public sealed record ActivateTenantProvisioningCommand(Guid Id, string? CorrelationId)
    : IRequest<Result<TenantProvisioningStatusDto>>,
        IPlatformScopedRequest;

internal static class TenantProvisioningMessages
{
    public const string NotFound = "Aprovisionamiento no encontrado.";
    public const string NotApplicable = "La instalación Standalone no admite aprovisionamiento automatizado.";
    public const string NotAllowed = "El cliente de integración no puede aprovisionar clientes.";
}

/// <summary>
/// F4B-02: el tenant asociado dejó de estar en el ámbito del cliente técnico (protegido, excluido o fuera de
/// su lista). Revierte la etapa en curso sin dejar evidencia en la fila y responde como inexistente (404).
/// </summary>
internal sealed class TenantProvisioningOutOfScopeException : Exception;

/// <summary>Rechazo controlado de una etapa: código estable + motivo cerrado; revierte la etapa en curso.</summary>
internal sealed class TenantProvisioningRejectedException(string code, string reason) : Exception(reason)
{
    public string Code { get; } = code;
    public string Reason { get; } = reason;
}

/// <summary>
/// Servicios comunes del aprovisionamiento: acceso con ámbito, auditoría persistente y registro de
/// fallos fuera de la transacción revertida.
/// </summary>
internal sealed class TenantProvisioningContext
{
    internal TenantProvisioningContext(
        ITenantProvisioningStore store,
        IUnitOfWork unitOfWork,
        IIntegrationCallerContext caller,
        TimeProvider clock,
        ILoggerFactory loggerFactory
    )
    {
        Store = store;
        UnitOfWork = unitOfWork;
        Caller = caller;
        Clock = clock;
        Audit = new IntegrationOperationAudit(loggerFactory, caller);
        Logger = loggerFactory.CreateLogger(IntegrationAuditLog.Category);
    }

    internal ITenantProvisioningStore Store { get; }
    internal IUnitOfWork UnitOfWork { get; }
    internal IIntegrationCallerContext Caller { get; }
    internal TimeProvider Clock { get; }
    internal IntegrationOperationAudit Audit { get; }
    internal ILogger Logger { get; }

    internal DateTime Now => Clock.GetUtcNow().UtcDateTime;

    internal static TenantProvisioningContext Create(
        ITenantProvisioningStore store,
        IUnitOfWork unitOfWork,
        IIntegrationCallerContext caller,
        TimeProvider clock,
        ILoggerFactory loggerFactory
    ) => new(store, unitOfWork, caller, clock, loggerFactory);

    /// <summary>
    /// Aprovisionamiento del MISMO cliente técnico y, si ya tiene tenant, dentro de su ámbito. Cualquier
    /// otro caso responde como inexistente (404 uniforme, sin enumeración).
    /// </summary>
    internal async Task<TenantProvisioning?> FindAsync(string operation, Guid id, CancellationToken ct)
    {
        if (!Caller.IsAuthenticated || !Caller.Scope.CanProvisionTenants)
        {
            Audit.Rejected(operation, null, null, IntegrationDenyReasons.OutOfScope);
            return null;
        }

        var provisioning = await Store.FindAsync(id, ct);
        if (provisioning is null)
        {
            Audit.Rejected(operation, null, null, IntegrationDenyReasons.NotFound);
            return null;
        }
        if (!IsInScope(provisioning))
        {
            Audit.Rejected(operation, provisioning.TenantId, null, IntegrationDenyReasons.OutOfScope);
            return null;
        }
        return provisioning;
    }

    /// <summary>
    /// F4B-02 — única regla de ámbito de un aprovisionamiento existente: mismo cliente técnico y, si ya tiene
    /// tenant, ese tenant en el ámbito F2/F3 vigente del cliente (los protegidos, los excluidos y el global nunca
    /// lo están). Se evalúa al cargar y de nuevo bajo el bloqueo de la fila en cada frontera de ejecución.
    /// </summary>
    internal bool IsInScope(TenantProvisioning provisioning) =>
        Caller.IsAuthenticated
        && Caller.Scope.CanProvisionTenants
        && string.Equals(provisioning.ClientId, Caller.ClientId, StringComparison.Ordinal)
        && (provisioning.TenantId is not { } tenantId || Caller.Scope.CanAccessTenant(tenantId));

    /// <summary>Rechazo uniforme (404) sin registrar intentos ni eventos en la fila: solo el log técnico.</summary>
    internal Result<T> OutOfScope<T>(string operation, TenantProvisioning provisioning)
    {
        UnitOfWork.ClearChangeTracker();
        Audit.Rejected(operation, provisioning.TenantId, null, IntegrationDenyReasons.OutOfScope);
        return Result<T>.NotFound(TenantProvisioningMessages.NotFound);
    }

    internal TenantProvisioningEvent Event(
        TenantProvisioning provisioning,
        string type,
        string outcome,
        string? reason,
        string? correlationId
    ) =>
        TenantProvisioningEvent.Record(
            provisioning,
            type,
            outcome,
            reason,
            TenantProvisioningEvent.ActorIntegration,
            Caller.ActorId,
            Caller.ClientId,
            correlationId,
            Now
        );

    /// <summary>
    /// Evidencia de un fallo, escrita DESPUÉS del rollback (sin transacción ambiente): sobrevive a él.
    /// Nunca incluye secretos: solo la etapa, el código y el tipo de error.
    /// </summary>
    internal async Task RecordFailureAsync(
        TenantProvisioning provisioning,
        string operation,
        string eventType,
        string reason,
        string? correlationId,
        bool countsAsAttemptFailure = true
    )
    {
        UnitOfWork.ClearChangeTracker();
        try
        {
            if (countsAsAttemptFailure)
                await Store.RecordFailureAsync(provisioning.Id, reason, Now, CancellationToken.None);
            await Store.AppendEventAsync(
                Event(provisioning, eventType, TenantProvisioningEvents.Failure, reason, correlationId),
                CancellationToken.None
            );
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // La auditoría estructurada conserva el fallo aunque la persistencia no esté disponible.
            Logger.LogError(ex, "provisioning.failure_audit_unavailable provisioning_id={ProvisioningId}", provisioning.Id);
        }
        Audit.Rejected(operation, provisioning.TenantId, provisioning.CompanyId, reason);
    }

    internal static string FailureCode(Exception ex) =>
        ex switch
        {
            TenantProvisioningRejectedException rejected => rejected.Reason,
            IApiCodedDomainRule coded => coded.ApiCode,
            _ => "error:" + ex.GetType().Name,
        };

    internal static TenantProvisioningStatusDto ToDto(
        TenantProvisioning p,
        bool tenantActive,
        TenantProvisioningInvitation? invitation,
        DateTime nowUtc
    ) =>
        new(
            p.Id,
            TenantProvisioningNames.Stage(p.Stage),
            p.TenantId,
            p.CompanyId,
            p.AdministratorUserId,
            p.Stage == TenantProvisioningStage.Activated && tenantActive,
            TenantProvisioningNames.Invitation(invitation, nowUtc),
            invitation?.ExpiresAtUtc,
            p.AttemptCount,
            p.LastFailureCode,
            p.LastFailureAtUtc,
            p.CredentialsEstablishedAtUtc,
            p.ActivatedAtUtc,
            p.CreatedAtUtc,
            p.UpdatedAtUtc
        );

    internal async Task<TenantProvisioningStatusDto> StatusAsync(
        TenantProvisioning p,
        ITenantRepository tenants,
        CancellationToken ct
    )
    {
        var tenant = p.TenantId is { } id ? await tenants.GetByIdAsync(id, ct) : null;
        var invitation = await Store.GetLatestInvitationAsync(p.Id, ct);
        return ToDto(p, tenant?.IsActive == true, invitation, Now);
    }
}

/// <summary>
/// Representación canónica versionada de la solicitud (sin la clave idempotente): misma intención ⇒
/// mismo hash. Textos normalizados como se persisten; capacidades ordenadas; límites en su forma de
/// contrato; instantes en UTC.
/// </summary>
internal static class TenantProvisioningCanonical
{
    private sealed record CanonicalV1(
        string Version,
        string TenantName,
        string TenantSlug,
        string TenantLanguage,
        string TaxId,
        string LegalName,
        string MainAddress,
        string? TradeName,
        string? Email,
        string? Phone,
        string CountryCode,
        string Timezone,
        string CurrencyCode,
        string AdminUsername,
        string AdminEmail,
        string AdminFirstName,
        string AdminLastName,
        long EntitlementVersion,
        string CatalogContractVersion,
        string CatalogFingerprint,
        string CommercialStatus,
        string[] Capabilities,
        DateTime IssuedAtUtc,
        DateTime ExpiresAtUtc,
        string[] Limits
    );

    public static string NormalizeSlug(string slug) => slug.Trim().ToLowerInvariant();

    public static string Language(string? language) =>
        string.IsNullOrWhiteSpace(language) ? "es" : language.Trim().ToLowerInvariant();

    public static string Hash(TenantProvisioningRequest r)
    {
        var e = r.Entitlements!;
        var limits = e.Limits!;
        var canonical = new CanonicalV1(
            "v1",
            r.Tenant!.Name.Trim(),
            NormalizeSlug(r.Tenant.Slug),
            Language(r.Tenant.PreferredLanguage),
            r.Company!.TaxId,
            r.Company.LegalName.Trim(),
            r.Company.MainAddress.Trim(),
            CanonicalRequestFingerprint.NormalizeText(r.Company.TradeName),
            CanonicalRequestFingerprint.NormalizeText(r.Company.Email),
            CanonicalRequestFingerprint.NormalizeText(r.Company.Phone),
            r.Company.CountryCode,
            r.Company.Timezone,
            r.Company.CurrencyCode,
            r.Administrator!.Username.Trim().ToLowerInvariant(),
            r.Administrator.Email.Trim().ToLowerInvariant(),
            r.Administrator.FirstName.Trim(),
            r.Administrator.LastName.Trim(),
            e.Version,
            e.CatalogContractVersion,
            e.CatalogFingerprint,
            e.CommercialStatus.Trim().ToLowerInvariant(),
            e.Capabilities.Distinct(StringComparer.Ordinal).OrderBy(c => c, StringComparer.Ordinal).ToArray(),
            e.IssuedAtUtc.ToUniversalTime(),
            e.ExpiresAtUtc.ToUniversalTime(),
            [
                limits.Companies!.Value.ToString(),
                limits.Users!.Value.ToString(),
                limits.Branches!.Value.ToString(),
                limits.Warehouses!.Value.ToString(),
            ]
        );
        return "sha256:" + CanonicalRequestFingerprint.Compute(canonical).ToLowerInvariant();
    }
}

/// <summary>
/// <c>POST /provisioning</c>: registra la solicitud idempotente y ejecuta (o continúa) las etapas 2–4:
/// tenant bloqueado, proyección comercial F3, primera empresa con bootstrap y administrador. La
/// invitación (5), las credenciales (6) y la activación (7) tienen sus propios contratos.
/// </summary>
public sealed class StartTenantProvisioningHandler
    : IRequestHandler<StartTenantProvisioningCommand, Result<TenantProvisioningStatusDto>>
{
    private const string Operation = IntegrationOperations.ProvisioningCreate;

    private readonly TenantProvisioningContext _ctx;
    private readonly IDeploymentModeProvider _mode;
    private readonly ITenantRepository _tenants;
    private readonly IAccessRepository _access;
    private readonly ICompanyProvisioningService _companies;
    private readonly IPasswordHasher _hasher;
    private readonly ISender _sender;
    private readonly ICommercialUsageStore _usage;

    public StartTenantProvisioningHandler(
        ITenantProvisioningStore store,
        IUnitOfWork unitOfWork,
        IIntegrationCallerContext caller,
        TimeProvider clock,
        ILoggerFactory loggerFactory,
        IDeploymentModeProvider mode,
        ITenantRepository tenants,
        IAccessRepository access,
        ICompanyProvisioningService companies,
        IPasswordHasher hasher,
        ISender sender,
        ICommercialUsageStore usage
    )
    {
        _ctx = TenantProvisioningContext.Create(store, unitOfWork, caller, clock, loggerFactory);
        _mode = mode;
        _tenants = tenants;
        _access = access;
        _companies = companies;
        _hasher = hasher;
        _sender = sender;
        _usage = usage;
    }

    public async Task<Result<TenantProvisioningStatusDto>> Handle(
        StartTenantProvisioningCommand command,
        CancellationToken cancellationToken
    )
    {
        var request = command.Request;
        if (_mode.Mode != DeploymentMode.ManagedSaaS)
        {
            _ctx.Audit.Rejected(Operation, null, null, EntitlementRejectReasons.NotApplicable);
            return Result<TenantProvisioningStatusDto>.Failure(
                TenantProvisioningMessages.NotApplicable,
                ApiResponseCodes.Provisioning.NotApplicable
            );
        }
        if (!_ctx.Caller.IsAuthenticated || !_ctx.Caller.Scope.CanProvisionTenants)
        {
            _ctx.Audit.Rejected(Operation, null, null, IntegrationDenyReasons.TenantCreationNotAllowed);
            return Result<TenantProvisioningStatusDto>.Forbidden(TenantProvisioningMessages.NotAllowed);
        }

        // F4B-01: validación estructural y canónica, independiente del reloj. La vigencia de los derechos
        // de la solicitud solo se exige al registrar una solicitud nueva o al publicar su proyección.
        var errors = TenantProvisioningRequestValidator.ValidateStructure(request);
        if (errors.Count > 0)
            return Invalid(errors);

        var hash = TenantProvisioningCanonical.Hash(request);
        var clientId = _ctx.Caller.ClientId;
        var provisioning = await _ctx.Store.FindByKeyAsync(clientId, request.IdempotencyKey, cancellationToken);
        var registeredNow = false;
        if (provisioning is null)
        {
            var temporal = TenantProvisioningRequestValidator.ValidateEntitlementsValidity(request, _ctx.Now);
            if (temporal.Count > 0)
                return Invalid(temporal);
            (provisioning, registeredNow) = await RegisterAsync(request.IdempotencyKey, hash, command.CorrelationId, cancellationToken);
        }

        // F4B-02: identidad del cliente (clave por cliente) y ámbito del tenant asociado ANTES de responder,
        // registrar reintentos o ejecutar etapas. Fuera de ámbito = inexistente (404 uniforme, sin efectos).
        if (!_ctx.IsInScope(provisioning))
            return _ctx.OutOfScope<TenantProvisioningStatusDto>(Operation, provisioning);

        if (!string.Equals(provisioning.RequestHash, hash, StringComparison.Ordinal))
        {
            await _ctx.RecordFailureAsync(
                provisioning,
                Operation,
                TenantProvisioningEvents.IdempotencyConflict,
                TenantProvisioningReasons.IdempotencyConflict,
                command.CorrelationId,
                countsAsAttemptFailure: false
            );
            return Result<TenantProvisioningStatusDto>.Failure(
                TenantProvisioningReasons.IdempotencyConflict,
                ApiResponseCodes.Provisioning.IdempotencyConflict
            );
        }

        if (!registeredNow)
            await RecordResumedAsync(provisioning, command.CorrelationId, cancellationToken);

        Result<TenantProvisioningStatusDto>? failure;
        try
        {
            failure = await EnsureTenantAsync(provisioning, request, command.CorrelationId, cancellationToken)
                ?? await EnsureEntitlementsAsync(provisioning, request, command.CorrelationId, cancellationToken)
                ?? await EnsureAdministratorAsync(provisioning, request, command.CorrelationId, cancellationToken);
        }
        catch (TenantProvisioningOutOfScopeException)
        {
            return _ctx.OutOfScope<TenantProvisioningStatusDto>(Operation, provisioning);
        }
        if (failure is not null)
            return failure;

        // Solicitud completada (etapa 4 o posterior): resultado idempotente, sin tocar recursos ni el tenant.
        var current = await _ctx.Store.FindAsync(provisioning.Id, cancellationToken) ?? provisioning;
        if (!_ctx.IsInScope(current))
            return _ctx.OutOfScope<TenantProvisioningStatusDto>(Operation, current);
        _ctx.Audit.Completed(Operation, current.TenantId, current.CompanyId);
        return Result<TenantProvisioningStatusDto>.Success(await _ctx.StatusAsync(current, _tenants, cancellationToken));
    }

    private Result<TenantProvisioningStatusDto> Invalid(IReadOnlyList<string> errors)
    {
        _ctx.Audit.Rejected(Operation, null, null, "invalid:" + string.Join(";", errors));
        return Result<TenantProvisioningStatusDto>.Failure(string.Join("; ", errors), ApiResponseCodes.Provisioning.Invalid);
    }

    // Etapa 1 — solicitud idempotente: INSERT … ON CONFLICT DO NOTHING sobre (cliente, clave). Quien pierde
    // la carrera lee la fila ganadora y sigue el camino de una solicitud existente (ámbito, hash, reanudación).
    private async Task<(TenantProvisioning Provisioning, bool Registered)> RegisterAsync(
        Guid key,
        string hash,
        string? correlationId,
        CancellationToken ct
    )
    {
        var clientId = _ctx.Caller.ClientId;
        var candidate = TenantProvisioning.Register(clientId, key, hash, _ctx.Caller.ActorId, correlationId, _ctx.Now);
        var inserted = false;
        await _ctx.UnitOfWork.ExecuteInTransactionAsync(
            async tx =>
            {
                inserted = await _ctx.Store.TryRegisterAsync(candidate, tx);
                if (inserted)
                    await _ctx.Store.AppendEventAsync(
                        _ctx.Event(candidate, TenantProvisioningEvents.Requested, TenantProvisioningEvents.Success, null, correlationId),
                        tx
                    );
            },
            ct
        );
        if (inserted)
            return (candidate, true);
        var winner = await _ctx.Store.FindByKeyAsync(clientId, key, ct)
            ?? throw new InvalidOperationException("La solicitud concurrente no es visible tras el conflicto.");
        return (winner, false);
    }

    private async Task RecordResumedAsync(TenantProvisioning existing, string? correlationId, CancellationToken ct)
    {
        await _ctx.Store.RecordAttemptAsync(existing.Id, _ctx.Now, ct);
        await _ctx.Store.AppendEventAsync(
            _ctx.Event(existing, TenantProvisioningEvents.Resumed, TenantProvisioningEvents.Success, null, correlationId),
            ct
        );
    }

    // Etapa 2 — tenant nuevo, creado INACTIVO en la misma transacción: el estado administrativo existente
    // bloquea login, refresh, reautenticación, modo operador, recuperación de contraseña y altas de
    // empresa hasta la activación (etapa 7). Nunca se adopta un tenant existente por su slug.
    private async Task<Result<TenantProvisioningStatusDto>?> EnsureTenantAsync(
        TenantProvisioning provisioning,
        TenantProvisioningRequest request,
        string? correlationId,
        CancellationToken ct
    ) =>
        await RunStageAsync(
            provisioning,
            TenantProvisioningStage.TenantCreated,
            correlationId,
            async (locked, tx) =>
            {
                var slug = TenantProvisioningCanonical.NormalizeSlug(request.Tenant!.Slug);
                if (await _tenants.GetBySlugAsync(slug, tx) is not null)
                    throw new TenantProvisioningRejectedException(
                        ApiResponseCodes.Provisioning.ResourceConflict,
                        TenantProvisioningReasons.SlugUnavailable
                    );

                var actor = _ctx.Caller.ActorId;
                var tenant = Tenant.Create(
                    request.Tenant.Name.Trim(),
                    slug,
                    actor,
                    TenantProvisioningCanonical.Language(request.Tenant.PreferredLanguage)
                );
                tenant.Deactivate(actor);
                await _tenants.AddAsync(tenant, tx);
                await _tenants.SaveChangesAsync(tx);
                locked.Advance(TenantProvisioningStage.TenantCreated, _ctx.Now, tenantId: tenant.Id);
            },
            ct
        );

    // Etapa 3 — proyección comercial por el caso de uso F3 existente (validación, ámbito, SEC-06, guarda de
    // versión, historial y auditoría): applied o duplicate la satisfacen; stale indica que Platform ya
    // publicó una versión posterior para este tenant. La etapa se confirma después.
    private async Task<Result<TenantProvisioningStatusDto>?> EnsureEntitlementsAsync(
        TenantProvisioning provisioning,
        TenantProvisioningRequest request,
        string? correlationId,
        CancellationToken ct
    )
    {
        if (provisioning.HasReached(TenantProvisioningStage.EntitlementsPublished))
            return null;
        var current = await _ctx.Store.FindAsync(provisioning.Id, ct) ?? provisioning;
        if (current.HasReached(TenantProvisioningStage.EntitlementsPublished))
            return null;
        // F4B-02: frontera de ejecución — el tenant asociado sigue en el ámbito del cliente.
        if (!_ctx.IsInScope(current))
            throw new TenantProvisioningOutOfScopeException();

        // F4B-01: la proyección de la solicitud solo se publica si sigue vigente. Si venció, la etapa se
        // satisface únicamente con una proyección posterior ya publicada por F3 (PUT …/entitlements, SEC-06)
        // que no esté vencida; nunca se aceptan derechos vencidos ni se cambia el hash de la solicitud.
        var temporal = TenantProvisioningRequestValidator.ValidateEntitlementsValidity(request, _ctx.Now);
        if (temporal.Count > 0)
        {
            // ADR-057 §5: solo una proyección persistente POSTERIOR (versión mayor que la de la solicitud) con
            // vigencia ordinaria no vencida; la contingencia no basta para satisfacer la etapa.
            var stored = await _usage.GetProjectionAsync(current.TenantId!.Value, ct);
            if (
                stored is null
                || stored.Version <= request.Entitlements!.Version
                || stored.ExpiresAtUtc <= _ctx.Now
            )
            {
                var reason = $"{TenantProvisioningReasons.EntitlementsExpired};" + string.Join(";", temporal);
                await _ctx.RecordFailureAsync(
                    current,
                    Operation,
                    TenantProvisioningEvents.StageFailed,
                    $"{TenantProvisioningNames.Stage(TenantProvisioningStage.EntitlementsPublished)}:{TenantProvisioningReasons.EntitlementsExpired}",
                    correlationId
                );
                return Result<TenantProvisioningStatusDto>.Failure(
                    reason.Replace(";", "; ", StringComparison.Ordinal),
                    ApiResponseCodes.Provisioning.StageConflict
                );
            }
            return await AdvanceEntitlementsAsync(current, correlationId, ct);
        }

        var published = await _sender.Send(
            new PublishTenantEntitlementsCommand(current.TenantId!.Value, request.Entitlements!, correlationId),
            ct
        );
        if (!published.IsSuccess && published.Code != ApiResponseCodes.Entitlements.VersionStale)
        {
            await _ctx.RecordFailureAsync(
                current,
                Operation,
                TenantProvisioningEvents.StageFailed,
                $"{TenantProvisioningNames.Stage(TenantProvisioningStage.EntitlementsPublished)}:{published.Code}",
                correlationId
            );
            return Result<TenantProvisioningStatusDto>.Failure(published.Error ?? published.Code ?? "", published.Code);
        }

        return await AdvanceEntitlementsAsync(current, correlationId, ct);
    }

    private Task<Result<TenantProvisioningStatusDto>?> AdvanceEntitlementsAsync(
        TenantProvisioning current,
        string? correlationId,
        CancellationToken ct
    ) =>
        RunStageAsync(
            current,
            TenantProvisioningStage.EntitlementsPublished,
            correlationId,
            (locked, _) =>
            {
                locked.Advance(TenantProvisioningStage.EntitlementsPublished, _ctx.Now);
                return Task.CompletedTask;
            },
            ct
        );

    // Etapa 4 — identidad nueva del administrador (sin contraseña utilizable: la establece con la
    // invitación) y primera empresa por CompanyProvisioningService, con el administrador como creador:
    // membresía Admin, bootstrap oficial, acceso a la sucursal principal (H-25) y límites F4-A, todo en
    // la transacción de la etapa (H-16). Un rechazo (p. ej. sin cupo) revierte empresa, bootstrap y
    // administrador. Nunca se adopta una identidad ni un RUC existentes.
    private async Task<Result<TenantProvisioningStatusDto>?> EnsureAdministratorAsync(
        TenantProvisioning provisioning,
        TenantProvisioningRequest request,
        string? correlationId,
        CancellationToken ct
    ) =>
        await RunStageAsync(
            provisioning,
            TenantProvisioningStage.AdministratorReady,
            correlationId,
            async (locked, tx) =>
            {
                var admin = request.Administrator!;
                var username = admin.Username.Trim().ToLowerInvariant();
                var email = admin.Email.Trim().ToLowerInvariant();
                if (
                    await _access.AnyUserWithUsernameAsync(username, tx)
                    || await _access.AnyUserWithEmailAsync(email, tx)
                )
                    throw new TenantProvisioningRejectedException(
                        ApiResponseCodes.Provisioning.ResourceConflict,
                        TenantProvisioningReasons.AdministratorIdentityUnavailable
                    );

                // Secreto aleatorio descartado de inmediato: ninguna contraseña conocida hasta la invitación.
                var unusableHash = _hasher.HashPassword(PasswordResetTokenCrypto.CreateRawToken());
                var user = IdentityUser.Create(
                    username,
                    admin.FirstName.Trim(),
                    admin.LastName.Trim(),
                    email,
                    unusableHash,
                    _ctx.Caller.ActorId
                );
                await _access.AddUserAsync(user, tx);
                await _access.SaveChangesAsync(tx);

                var c = request.Company!;
                var company = await _companies.CreateManagedCompanyAsync(
                    locked.TenantId!.Value,
                    c.TaxId,
                    c.LegalName.Trim(),
                    c.MainAddress.Trim(),
                    user.Id,
                    SecurityRoles.Admin,
                    CanonicalRequestFingerprint.NormalizeText(c.TradeName),
                    CanonicalRequestFingerprint.NormalizeText(c.Email),
                    CanonicalRequestFingerprint.NormalizeText(c.Phone),
                    c.CountryCode,
                    c.Timezone,
                    c.CurrencyCode,
                    cancellationToken: tx
                );
                locked.Advance(
                    TenantProvisioningStage.AdministratorReady,
                    _ctx.Now,
                    companyId: company.Id,
                    administratorUserId: user.Id
                );
            },
            ct
        );

    /// <summary>
    /// Ejecuta una etapa en su propia transacción bajo el bloqueo de la fila del aprovisionamiento
    /// (serializa solicitudes simultáneas; la segunda encuentra la etapa ya confirmada). La etapa, su
    /// evento y sus recursos se confirman juntos; un fallo lo revierte todo y deja evidencia persistente.
    /// </summary>
    private async Task<Result<TenantProvisioningStatusDto>?> RunStageAsync(
        TenantProvisioning provisioning,
        TenantProvisioningStage stage,
        string? correlationId,
        Func<TenantProvisioning, CancellationToken, Task> work,
        CancellationToken ct
    )
    {
        if (provisioning.HasReached(stage))
            return null;
        try
        {
            await _ctx.UnitOfWork.ExecuteInTransactionAsync(
                async tx =>
                {
                    var locked = await _ctx.Store.LockAsync(provisioning.Id, tx)
                        ?? throw new InvalidOperationException("El aprovisionamiento no existe.");
                    if (locked.HasReached(stage))
                        return;
                    // F4B-02: frontera de ejecución — el ámbito se revalida bajo el bloqueo de la fila.
                    if (!_ctx.IsInScope(locked))
                        throw new TenantProvisioningOutOfScopeException();
                    await work(locked, tx);
                    await _ctx.Store.SaveStageAsync(locked, tx);
                    await _ctx.Store.AppendEventAsync(
                        _ctx.Event(
                            locked,
                            TenantProvisioningEvents.StageCompleted,
                            TenantProvisioningEvents.Success,
                            TenantProvisioningNames.Stage(stage),
                            correlationId
                        ),
                        tx
                    );
                },
                ct
            );
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not TenantProvisioningOutOfScopeException)
        {
            // El estado confirmado (tenant creado, etc.) se relee para que la evidencia lo refleje.
            _ctx.UnitOfWork.ClearChangeTracker();
            var confirmed = await _ctx.Store.FindAsync(provisioning.Id, CancellationToken.None) ?? provisioning;
            await _ctx.RecordFailureAsync(
                confirmed,
                Operation,
                TenantProvisioningEvents.StageFailed,
                $"{TenantProvisioningNames.Stage(stage)}:{TenantProvisioningContext.FailureCode(ex)}",
                correlationId
            );
            if (ex is TenantProvisioningRejectedException rejected)
                return Result<TenantProvisioningStatusDto>.Failure(rejected.Reason, rejected.Code);
            ExceptionDispatchInfo.Capture(ex).Throw();
            throw;
        }
    }
}

/// <summary>
/// Validación de la solicitud (antes de registrar nada). F4B-01: la forma y el contenido canónico
/// (<see cref="ValidateStructure"/>) no dependen del reloj; la vigencia de los derechos de la solicitud
/// (<see cref="ValidateEntitlementsValidity"/>) solo se exige al registrar una solicitud nueva y al publicar
/// su proyección, de modo que una solicitud existente sigue siendo identificable después del vencimiento.
/// </summary>
internal static class TenantProvisioningRequestValidator
{
    /// <summary>Motivos F3 que dependen del instante de la validación.</summary>
    private static readonly HashSet<string> TemporalReasons =
    [
        EntitlementRejectReasons.IssuedInFuture,
        EntitlementRejectReasons.AlreadyExpired,
    ];

    public static IReadOnlyList<string> ValidateEntitlementsValidity(TenantProvisioningRequest r, DateTime nowUtc) =>
        TenantEntitlementProjectionFactory
            .Validate(r.Entitlements!, KernelRegistry.Capabilities, nowUtc)
            .Where(TemporalReasons.Contains)
            .Select(e => "entitlements:" + e)
            .ToList();

    public static IReadOnlyList<string> ValidateStructure(TenantProvisioningRequest r)
    {
        var errors = new List<string>();
        if (r.IdempotencyKey == Guid.Empty)
            errors.Add("missing_idempotency_key");
        if (r.Tenant is null || string.IsNullOrWhiteSpace(r.Tenant.Name) || string.IsNullOrWhiteSpace(r.Tenant.Slug))
            errors.Add("invalid_tenant");
        else if (r.Tenant.Name.Trim().Length > 200 || r.Tenant.Slug.Trim().Length > 100)
            errors.Add("invalid_tenant");

        if (
            r.Company is null
            || string.IsNullOrWhiteSpace(r.Company.LegalName)
            || string.IsNullOrWhiteSpace(r.Company.MainAddress)
        )
            errors.Add("invalid_company");
        else if (!CreateIntegrationCompanyCommandValidator.IsAcceptedTaxId(r.Company.TaxId))
            errors.Add("invalid_company_tax_id");

        if (
            r.Administrator is null
            || string.IsNullOrWhiteSpace(r.Administrator.Username)
            || string.IsNullOrWhiteSpace(r.Administrator.Email)
            || string.IsNullOrWhiteSpace(r.Administrator.FirstName)
            || string.IsNullOrWhiteSpace(r.Administrator.LastName)
            || !IsValidIdentity(r.Administrator)
        )
            errors.Add("invalid_administrator");

        if (r.Entitlements is null)
            errors.Add("missing_entitlements");
        else
            errors.AddRange(
                TenantEntitlementProjectionFactory
                    // Referencia fija (la emisión): las comprobaciones temporales se excluyen aquí.
                    .Validate(r.Entitlements, KernelRegistry.Capabilities, r.Entitlements.IssuedAtUtc)
                    .Where(e => !TemporalReasons.Contains(e))
                    .Select(e => "entitlements:" + e)
            );
        return errors;
    }

    // Reglas de la propia identidad (formato de usuario y correo): el dominio es la única fuente.
    private static bool IsValidIdentity(TenantProvisioningAdministratorDto admin)
    {
        try
        {
            _ = IdentityUser.Create(admin.Username, admin.FirstName, admin.LastName, admin.Email, "-", Guid.Empty);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}

/// <summary>
/// <c>GET /provisioning/{id}</c>: etapa confirmada, recursos asociados y estado de la invitación (nunca
/// el token ni su hash).
/// </summary>
public sealed class GetTenantProvisioningHandler
    : IRequestHandler<GetTenantProvisioningQuery, Result<TenantProvisioningStatusDto>>
{
    private readonly TenantProvisioningContext _ctx;
    private readonly ITenantRepository _tenants;

    public GetTenantProvisioningHandler(
        ITenantProvisioningStore store,
        IUnitOfWork unitOfWork,
        IIntegrationCallerContext caller,
        TimeProvider clock,
        ILoggerFactory loggerFactory,
        ITenantRepository tenants
    )
    {
        _ctx = TenantProvisioningContext.Create(store, unitOfWork, caller, clock, loggerFactory);
        _tenants = tenants;
    }

    public async Task<Result<TenantProvisioningStatusDto>> Handle(
        GetTenantProvisioningQuery query,
        CancellationToken cancellationToken
    )
    {
        const string operation = IntegrationOperations.ProvisioningRead;
        var provisioning = await _ctx.FindAsync(operation, query.Id, cancellationToken);
        if (provisioning is null)
            return Result<TenantProvisioningStatusDto>.NotFound(TenantProvisioningMessages.NotFound);

        _ctx.Audit.Completed(operation, provisioning.TenantId, provisioning.CompanyId);
        return Result<TenantProvisioningStatusDto>.Success(
            await _ctx.StatusAsync(provisioning, _tenants, cancellationToken)
        );
    }
}

/// <summary>
/// <c>POST /provisioning/{id}/invitation</c> (etapa 5): emite una invitación nueva y revoca la anterior en
/// la misma transacción. El token (256 bits, <see cref="PasswordResetTokenCrypto"/>) solo viaja en esta
/// respuesta; se persiste su hash. Requiere el administrador preparado y credenciales aún sin establecer.
/// </summary>
public sealed class IssueTenantProvisioningInvitationHandler
    : IRequestHandler<IssueTenantProvisioningInvitationCommand, Result<TenantProvisioningInvitationDto>>
{
    private const string Operation = IntegrationOperations.ProvisioningInvite;
    private readonly TenantProvisioningContext _ctx;

    public IssueTenantProvisioningInvitationHandler(
        ITenantProvisioningStore store,
        IUnitOfWork unitOfWork,
        IIntegrationCallerContext caller,
        TimeProvider clock,
        ILoggerFactory loggerFactory
    ) => _ctx = TenantProvisioningContext.Create(store, unitOfWork, caller, clock, loggerFactory);

    public async Task<Result<TenantProvisioningInvitationDto>> Handle(
        IssueTenantProvisioningInvitationCommand command,
        CancellationToken cancellationToken
    )
    {
        var provisioning = await _ctx.FindAsync(Operation, command.Id, cancellationToken);
        if (provisioning is null)
            return Result<TenantProvisioningInvitationDto>.NotFound(TenantProvisioningMessages.NotFound);

        TenantProvisioningInvitationDto? issued = null;
        try
        {
            await _ctx.UnitOfWork.ExecuteInTransactionAsync(
                async tx =>
                {
                    var locked = await _ctx.Store.LockAsync(provisioning.Id, tx)
                        ?? throw new InvalidOperationException("El aprovisionamiento no existe.");
                    if (!_ctx.IsInScope(locked))
                        throw new TenantProvisioningOutOfScopeException();
                    if (!locked.HasReached(TenantProvisioningStage.AdministratorReady))
                        throw new TenantProvisioningRejectedException(
                            ApiResponseCodes.Provisioning.StageConflict,
                            TenantProvisioningReasons.AdministratorNotReady
                        );
                    if (locked.HasReached(TenantProvisioningStage.CredentialsEstablished))
                        throw new TenantProvisioningRejectedException(
                            ApiResponseCodes.Provisioning.StageConflict,
                            TenantProvisioningReasons.CredentialsAlreadyEstablished
                        );

                    var now = _ctx.Now;
                    if (await _ctx.Store.RevokeLiveInvitationsAsync(locked.Id, now, tx) > 0)
                        await _ctx.Store.AppendEventAsync(
                            _ctx.Event(locked, TenantProvisioningEvents.InvitationRevoked, TenantProvisioningEvents.Success, "reissued", command.CorrelationId),
                            tx
                        );

                    var raw = PasswordResetTokenCrypto.CreateRawToken();
                    var invitation = TenantProvisioningInvitation.Issue(
                        locked.Id,
                        locked.AdministratorUserId!.Value,
                        PasswordResetTokenCrypto.Hash(raw),
                        _ctx.Caller.ClientId,
                        _ctx.Caller.ActorId,
                        now
                    );
                    await _ctx.Store.AddInvitationAsync(invitation, tx);
                    if (!locked.HasReached(TenantProvisioningStage.InvitationIssued))
                    {
                        locked.Advance(TenantProvisioningStage.InvitationIssued, now);
                        await _ctx.Store.SaveStageAsync(locked, tx);
                    }
                    await _ctx.Store.AppendEventAsync(
                        _ctx.Event(locked, TenantProvisioningEvents.InvitationIssued, TenantProvisioningEvents.Success, null, command.CorrelationId),
                        tx
                    );
                    issued = new TenantProvisioningInvitationDto(
                        locked.Id,
                        invitation.Id,
                        invitation.UserId,
                        raw,
                        invitation.ExpiresAtUtc
                    );
                },
                cancellationToken
            );
        }
        catch (TenantProvisioningOutOfScopeException)
        {
            return _ctx.OutOfScope<TenantProvisioningInvitationDto>(Operation, provisioning);
        }
        catch (TenantProvisioningRejectedException rejected)
        {
            await _ctx.RecordFailureAsync(
                provisioning,
                Operation,
                TenantProvisioningEvents.InvitationRejected,
                rejected.Reason,
                command.CorrelationId,
                countsAsAttemptFailure: false
            );
            return Result<TenantProvisioningInvitationDto>.Failure(rejected.Reason, rejected.Code);
        }

        _ctx.Audit.Completed(Operation, provisioning.TenantId, provisioning.CompanyId);
        return Result<TenantProvisioningInvitationDto>.Success(issued!);
    }
}

/// <summary>
/// <c>POST /provisioning/{id}/activate</c> (etapa 7). Bajo el bloqueo de la fila y el bloqueo comercial por
/// tenant de F4-A (el mismo de la publicación y de cada incremento), verifica: credenciales establecidas,
/// administrador activo y no global con membresía Admin activa en la empresa, empresa activa del tenant,
/// derechos que admiten operaciones nuevas (PostgreSQL, nunca la caché) y consumo dentro de los límites.
/// Solo entonces activa el tenant (estado administrativo existente). Repetir una activación exitosa
/// devuelve el estado sin tocar el tenant: nunca rehabilita un tenant suspendido después.
/// </summary>
public sealed class ActivateTenantProvisioningHandler
    : IRequestHandler<ActivateTenantProvisioningCommand, Result<TenantProvisioningStatusDto>>
{
    private const string Operation = IntegrationOperations.ProvisioningActivate;
    private readonly TenantProvisioningContext _ctx;
    private readonly IDeploymentModeProvider _mode;
    private readonly ITenantRepository _tenants;
    private readonly IAccessRepository _access;
    private readonly ICompanyRepository _companies;
    private readonly ICommercialUsageStore _usage;
    private readonly ICommercialLimitGuard _limits;

    public ActivateTenantProvisioningHandler(
        ITenantProvisioningStore store,
        IUnitOfWork unitOfWork,
        IIntegrationCallerContext caller,
        TimeProvider clock,
        ILoggerFactory loggerFactory,
        IDeploymentModeProvider mode,
        ITenantRepository tenants,
        IAccessRepository access,
        ICompanyRepository companies,
        ICommercialUsageStore usage,
        ICommercialLimitGuard limits
    )
    {
        _ctx = TenantProvisioningContext.Create(store, unitOfWork, caller, clock, loggerFactory);
        _mode = mode;
        _tenants = tenants;
        _access = access;
        _companies = companies;
        _usage = usage;
        _limits = limits;
    }

    public async Task<Result<TenantProvisioningStatusDto>> Handle(
        ActivateTenantProvisioningCommand command,
        CancellationToken cancellationToken
    )
    {
        var provisioning = await _ctx.FindAsync(Operation, command.Id, cancellationToken);
        if (provisioning is null)
            return Result<TenantProvisioningStatusDto>.NotFound(TenantProvisioningMessages.NotFound);
        if (_mode.Mode != DeploymentMode.ManagedSaaS)
        {
            _ctx.Audit.Rejected(Operation, provisioning.TenantId, null, EntitlementRejectReasons.NotApplicable);
            return Result<TenantProvisioningStatusDto>.Failure(
                TenantProvisioningMessages.NotApplicable,
                ApiResponseCodes.Provisioning.NotApplicable
            );
        }

        var replay = false;
        try
        {
            await _ctx.UnitOfWork.ExecuteInTransactionAsync(
                async tx =>
                {
                    var locked = await _ctx.Store.LockAsync(provisioning.Id, tx)
                        ?? throw new InvalidOperationException("El aprovisionamiento no existe.");
                    if (!_ctx.IsInScope(locked))
                        throw new TenantProvisioningOutOfScopeException();
                    if (locked.Stage == TenantProvisioningStage.Activated)
                    {
                        replay = true;
                        await _ctx.Store.AppendEventAsync(
                            _ctx.Event(locked, TenantProvisioningEvents.ActivationReplayed, TenantProvisioningEvents.Success, null, command.CorrelationId),
                            tx
                        );
                        return;
                    }
                    if (!locked.HasReached(TenantProvisioningStage.CredentialsEstablished) || locked.CredentialsEstablishedAtUtc is null)
                        throw Rejected(TenantProvisioningReasons.CredentialsPending, ApiResponseCodes.Provisioning.StageConflict);

                    var tenantId = locked.TenantId!.Value;
                    // Bloqueo comercial F4-A por tenant: serializa estas comprobaciones con publicaciones e incrementos.
                    await _usage.AcquireTenantLockAsync(tenantId, tx);
                    var tenant = await _tenants.GetByIdAsync(tenantId, tx)
                        ?? throw Rejected(TenantProvisioningReasons.TenantMissing);
                    await VerifyAdministratorAsync(locked, tenantId, tx);
                    await VerifyCommercialAsync(tenantId, tx);

                    tenant.Activate(_ctx.Caller.ActorId);
                    await _tenants.SaveChangesAsync(tx);
                    locked.Advance(TenantProvisioningStage.Activated, _ctx.Now);
                    await _ctx.Store.SaveStageAsync(locked, tx);
                    await _ctx.Store.AppendEventAsync(
                        _ctx.Event(locked, TenantProvisioningEvents.Activated, TenantProvisioningEvents.Success, null, command.CorrelationId),
                        tx
                    );
                },
                cancellationToken
            );
        }
        catch (TenantProvisioningOutOfScopeException)
        {
            return _ctx.OutOfScope<TenantProvisioningStatusDto>(Operation, provisioning);
        }
        catch (TenantProvisioningRejectedException rejected)
        {
            await _ctx.RecordFailureAsync(
                provisioning,
                Operation,
                TenantProvisioningEvents.ActivationRejected,
                rejected.Reason,
                command.CorrelationId,
                countsAsAttemptFailure: false
            );
            return Result<TenantProvisioningStatusDto>.Failure(rejected.Reason, rejected.Code);
        }

        var current = await _ctx.Store.FindAsync(provisioning.Id, cancellationToken) ?? provisioning;
        _ctx.Audit.Completed(Operation, current.TenantId, current.CompanyId);
        if (replay)
            _ctx.Logger.LogInformation(
                "provisioning.activation_replayed provisioning_id={ProvisioningId} tenant_id={TenantId}",
                current.Id,
                current.TenantId
            );
        return Result<TenantProvisioningStatusDto>.Success(await _ctx.StatusAsync(current, _tenants, cancellationToken));
    }

    private static TenantProvisioningRejectedException Rejected(
        string reason,
        string code = ApiResponseCodes.Provisioning.ActivationRejected
    ) => new(code, reason);

    private async Task VerifyAdministratorAsync(TenantProvisioning p, Guid tenantId, CancellationToken ct)
    {
        var userId = p.AdministratorUserId!.Value;
        var user = await _access.GetUserByIdAsync(userId, ct);
        if (user is null || !user.IsActive)
            throw Rejected(TenantProvisioningReasons.AdministratorInactive);
        if ((await _access.GetActiveGlobalUserIdsAsync([userId], ct)).Count > 0)
            throw Rejected(TenantProvisioningReasons.MembershipInvalid);

        var memberships = await _access.GetActiveCompanyUserMembershipsForUserSystemAsync(userId, ct);
        if (!memberships.Any(m => m.CompanyId == p.CompanyId && m.Role == SecurityRoles.Admin))
            throw Rejected(TenantProvisioningReasons.MembershipInvalid);

        var company = await _companies.GetTrackedByIdForIntegrationAsync(p.CompanyId!.Value, ct);
        if (company is null || company.TenantId != tenantId || !company.IsActive)
            throw Rejected(TenantProvisioningReasons.CompanyInactive);
    }

    // Derechos y consumo leídos de PostgreSQL bajo el bloqueo comercial (nunca el snapshot cacheado).
    private async Task VerifyCommercialAsync(Guid tenantId, CancellationToken ct)
    {
        if (!_limits.IsEnforced(tenantId))
            throw Rejected(TenantProvisioningReasons.EntitlementsUnavailable);
        var projection = await _usage.GetProjectionAsync(tenantId, ct);
        var snapshot = CommercialEntitlementSnapshot.Evaluate(projection, _ctx.Now, _mode.Contingency);
        if (projection is null || !snapshot.AllowsNewOperations)
            throw Rejected(TenantProvisioningReasons.EntitlementsUnavailable);

        var violations = (await _usage.CountAsync(tenantId, ct)).ViolationsOf(projection.Limits);
        if (violations.Count > 0)
            throw Rejected(
                string.Join(
                    ";",
                    violations.Select(v => $"{TenantProvisioningReasons.LimitBelowUsage}:{CommercialLimits.Name(v.Resource)}")
                )
            );
    }
}
