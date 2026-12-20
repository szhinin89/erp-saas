using ERP.Application.Access.Authorization;
using ERP.Application.Common;
using ERP.Application.Modules.Integration.Finance;
using ERP.Application.Modules.Integration.Security;
using ERP.Infrastructure.Services;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ERP.Infrastructure.Integration;

/// <summary>
/// ZH-PLATFORM-F5-B1 — implementación de <see cref="IFinancialOperationExecutor"/>. Cada llamada revalida
/// identidad técnica, contexto F5-A e identidad operativa (<see cref="FinancialContextValidator"/>); solo
/// ejecuta operaciones registradas como <see cref="FinancialAutomationOperation"/>, con el permiso de la
/// identidad operativa evaluado por <see cref="IRuntimePermissionAuthorizer"/>, y envía la solicitud por
/// MediatR en un ámbito de DI propio con <see cref="FinancialExecutionContext"/> activo (guards de empresa y
/// sucursal incluidos). El contexto se cierra siempre al terminar. Falla cerrado ante cualquier
/// inconsistencia, sin revelar el motivo (queda en la auditoría 4318).
/// </summary>
internal sealed class FinancialOperationExecutor : IFinancialOperationExecutor
{
    internal const string RejectedMessage =
        "La operación financiera automatizada no puede ejecutarse en el contexto facturador actual.";

    private static readonly HashSet<string> CashSessionCodes =
    [
        FinancialContextCodes.CashSessionIncompatible,
        FinancialContextCodes.CashRegisterInUse,
    ];

    private readonly IIntegrationCallerContext _caller;
    private readonly FinancialContextValidator _validator;
    private readonly IFinancialInvoiceCorrelationStore _correlations;
    private readonly IServiceScopeFactory _scopes;
    private readonly IReadOnlyDictionary<Type, FinancialAutomationOperation> _operations;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;

    public FinancialOperationExecutor(
        IIntegrationCallerContext caller,
        FinancialContextValidator validator,
        IFinancialInvoiceCorrelationStore correlations,
        IServiceScopeFactory scopes,
        IEnumerable<FinancialAutomationOperation> operations,
        TimeProvider clock,
        ILoggerFactory loggerFactory
    )
    {
        _caller = caller;
        _validator = validator;
        _correlations = correlations;
        _scopes = scopes;
        _operations = operations.ToDictionary(o => o.RequestType);
        _clock = clock;
        _logger = loggerFactory.CreateLogger(IntegrationAuditLog.Category);
    }

    public async Task<Result<TResponse>> SendAsync<TResponse>(
        IRequest<Result<TResponse>> request,
        CancellationToken cancellationToken,
        FinancialCorrelationGuard? financialCorrelation = null
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        var operation = request.GetType().Name;

        var prepared = await PrepareAsync(operation, allowCashSessionCodes: false, cancellationToken);
        if (prepared.Failure is { } failure)
            return Result<TResponse>.Failure(failure.Message, failure.Code);
        var (scope, state) = (prepared.Scope!, prepared.State!);

        // Lista cerrada: el tipo exacto debe estar registrado y superar su validación de ámbito.
        if (!_operations.TryGetValue(request.GetType(), out var allowed))
            return Reject<TResponse>(operation, state, "operation_not_allowed");
        // F5B1-01 — autorización técnica por operación (además del permiso operativo): el scope de la
        // operación debe figurar en el token y seguir concedido en la configuración vigente.
        if (!_caller.HasScope(allowed.RequiredScope))
            return Reject<TResponse>(operation, state, "scope_denied:" + allowed.RequiredScope);
        if (allowed.Validate(request, scope) is { } reason)
            return Reject<TResponse>(operation, state, reason);

        // F5B2-01/02 — la correlación técnica solo viaja en operaciones que la exigen, la aporta el servidor y debe
        // existir para este emisor sin estar ya autorizada; nunca viene de la petición.
        if (allowed.RequiresFinancialCorrelation)
        {
            if (financialCorrelation is not { } guard)
                return Reject<TResponse>(operation, state, "financial_correlation_required");
            var correlationId = guard.CorrelationId;
            var correlation = await _correlations.FindByIdAsync(correlationId, cancellationToken);
            if (correlation is null || correlation.TenantId != scope.TenantId || correlation.CompanyId != scope.CompanyId
                || correlation.Status == ERP.Domain.FinancialIntegration.FinancialInvoiceCorrelationStatus.Authorized)
                return Reject<TResponse>(operation, state, "financial_correlation_invalid");
            state = state with { FinancialCorrelationId = correlationId };
        }
        else if (financialCorrelation is not null)
        {
            return Reject<TResponse>(operation, state, "financial_correlation_not_applicable");
        }

        await using var di = _scopes.CreateAsyncScope();
        using (FinancialExecutionContext.Begin(state))
        {
            var authorizer = di.ServiceProvider.GetRequiredService<IRuntimePermissionAuthorizer>();
            if (!await authorizer.IsAuthorizedAsync(
                    allowed.PermissionKey,
                    state.OperatorUserId,
                    state.OperatorRole,
                    cancellationToken))
                return Reject<TResponse>(operation, state, "permission_denied");

            if (financialCorrelation is { } correlationGuard)
                return await SendGuardedAsync(di.ServiceProvider, request, correlationGuard, operation, state, cancellationToken);

            var result = await di.ServiceProvider.GetRequiredService<IMediator>().Send(request, cancellationToken);
            Audit(operation, state, result.IsSuccess ? "success" : $"failed:{result.Code}");
            return result;
        }
    }

    /// <summary>
    /// F5B2-01/03 — persistencia del borrador financiero en una transacción corta (sin SRI): bloquea la
    /// correlación con el arrendamiento y la huella vigentes, ejecuta el caso de uso (que reutiliza la transacción
    /// ambiente) y marca el borrador en la correlación antes de confirmar. Un ejecutor rezagado (arrendamiento
    /// perdido u obligación reabierta con otra huella) no escribe nada.
    /// </summary>
    private async Task<Result<TResponse>> SendGuardedAsync<TResponse>(
        IServiceProvider services,
        IRequest<Result<TResponse>> request,
        FinancialCorrelationGuard guard,
        string operation,
        FinancialExecutionState state,
        CancellationToken cancellationToken
    )
    {
        var db = services.GetRequiredService<ERP.Infrastructure.Persistence.ErpDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
        var now = _clock.GetUtcNow().UtcDateTime;
        if (!await FinancialInvoiceCorrelationStore.TryLockForDraftAsync(
                db, guard.CorrelationId, guard.LeaseId, guard.Fingerprint, now, cancellationToken))
        {
            Audit(operation, state, "rejected:financial_correlation_lease_lost");
            return Result<TResponse>.Failure(RejectedMessage, ApiResponseCodes.Integration.FinanceInvoiceInProgress);
        }

        var result = await services.GetRequiredService<IMediator>().Send(request, cancellationToken);
        if (!result.IsSuccess)
        {
            await tx.RollbackAsync(CancellationToken.None);
            Audit(operation, state, $"failed:{result.Code}");
            return result;
        }

        if (!await FinancialInvoiceCorrelationStore.BindLockedDraftAsync(
                db, guard.CorrelationId, guard.LeaseId, _clock.GetUtcNow().UtcDateTime, cancellationToken))
        {
            await tx.RollbackAsync(CancellationToken.None);
            Audit(operation, state, "rejected:financial_correlation_bind_failed");
            return Result<TResponse>.Failure(RejectedMessage, ApiResponseCodes.Integration.FinanceExecutionRejected);
        }

        await tx.CommitAsync(cancellationToken);
        Audit(operation, state, "success");
        return result;
    }

    public async Task<Result<FinancialCashSessionInspection>> InspectDedicatedCashSessionAsync(
        CancellationToken cancellationToken
    )
    {
        const string operation = "InspectDedicatedCashSession";
        var prepared = await PrepareAsync(operation, allowCashSessionCodes: true, cancellationToken);
        if (prepared.Failure is { } failure)
            return Result<FinancialCashSessionInspection>.Failure(failure.Message, failure.Code);
        var (scope, state, snapshot) = (prepared.Scope!, prepared.State!, prepared.Snapshot!);

        var status = snapshot.CashSessionStatus;
        if (status == FinancialCashSessionStatus.OpenCompatible)
        {
            // Reutiliza CurrentCashSessionService (sesión del usuario operativo en la sucursal activa) en el
            // ámbito validado: debe ser exactamente la sesión dedicada; si no, falla cerrado.
            await using var di = _scopes.CreateAsyncScope();
            using (FinancialExecutionContext.Begin(state))
            {
                var current = di.ServiceProvider.GetRequiredService<ICurrentCashSession>();
                if (current.CashSessionId != snapshot.CashSessionId
                    || current.CashRegisterId != scope.CashRegisterId
                    || current.EmissionPointId != scope.EmissionPointId)
                    return Reject<FinancialCashSessionInspection>(operation, state, "cash_session_mismatch");
            }
        }

        Audit(operation, state, $"status:{status}");
        return Result<FinancialCashSessionInspection>.Success(
            new FinancialCashSessionInspection(
                status,
                status == FinancialCashSessionStatus.OpenCompatible ? snapshot.CashSessionId : null,
                status == FinancialCashSessionStatus.None ? FinancialAutomationOperations.ZeroOpening(scope) : null
            )
        );
    }

    private async Task<Prepared> PrepareAsync(
        string operation,
        bool allowCashSessionCodes,
        CancellationToken cancellationToken
    )
    {
        if (FinancialExecutionContext.Current is not null)
            return Fail(operation, null, null, "nested_execution", ApiResponseCodes.Integration.FinanceExecutionRejected);

        // Identidad técnica Financial vigente de esta petición (revalidada contra la configuración).
        var scope = _caller.IsAuthenticated ? _caller.Financial : null;
        if (scope is null)
            return Fail(operation, null, null, IntegrationDenyReasons.NotFinancialIdentity,
                ApiResponseCodes.Integration.FinanceExecutionRejected);

        var validation = await _validator.ValidateAsync(scope, cancellationToken);
        if (validation.Snapshot is not { } snapshot)
            return Fail(operation, scope, null,
                $"{IntegrationDenyReasons.FinanceContextInvalid}:{validation.InvalidReason}",
                ApiResponseCodes.Integration.FinanceContextInvalid);

        var blocking = snapshot.BlockingCodes
            .Where(c => !allowCashSessionCodes || !CashSessionCodes.Contains(c))
            .ToList();
        if (blocking.Count > 0)
            return Fail(operation, scope, snapshot.Operator.Id, "unavailable:" + string.Join(',', blocking),
                ApiResponseCodes.Integration.FinanceExecutionRejected);

        var state = new FinancialExecutionState(
            scope.TenantId,
            scope.CompanyId,
            scope.BranchId,
            snapshot.Operator.Id,
            snapshot.Operator.Username,
            snapshot.Operator.FullName,
            snapshot.Membership.Role,
            _caller.ClientId,
            _caller.ActorId
        );
        return new Prepared(scope, state, snapshot, null);
    }

    private Prepared Fail(string operation, IntegrationFinancialScope? scope, Guid? operatorUserId, string reason, string code)
    {
        IntegrationAuditLog.FinancialExecution(
            _logger, operation, _caller.IsAuthenticated ? _caller.ClientId : "-", _caller.ActorId,
            operatorUserId, scope?.TenantId, scope?.CompanyId, "rejected:" + reason, _clock.GetUtcNow().UtcDateTime);
        var message = code == ApiResponseCodes.Integration.FinanceContextInvalid
            ? GetFinancialIntegrationContextHandler.InvalidMessage
            : RejectedMessage;
        return new Prepared(null, null, null, new Failure(message, code));
    }

    private Result<T> Reject<T>(string operation, FinancialExecutionState state, string reason)
    {
        Audit(operation, state, "rejected:" + reason);
        return Result<T>.Failure(RejectedMessage, ApiResponseCodes.Integration.FinanceExecutionRejected);
    }

    private void Audit(string operation, FinancialExecutionState state, string result) =>
        IntegrationAuditLog.FinancialExecution(
            _logger, operation, state.TechnicalClientId, state.TechnicalActorId, state.OperatorUserId,
            state.TenantId, state.CompanyId, result, _clock.GetUtcNow().UtcDateTime);

    private sealed record Failure(string Message, string Code);

    private sealed record Prepared(
        IntegrationFinancialScope? Scope,
        FinancialExecutionState? State,
        FinancialContextSnapshot? Snapshot,
        Failure? Failure
    );
}
