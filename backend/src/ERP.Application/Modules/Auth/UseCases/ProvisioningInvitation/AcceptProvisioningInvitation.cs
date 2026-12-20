using ERP.Application.Auth.UseCases.PasswordReset;
using ERP.Application.Common;
using ERP.Application.Common.Interfaces;
using ERP.Application.Modules.Integration.Provisioning;
using ERP.Domain.Access.Interfaces;
using ERP.Domain.Provisioning;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;

namespace ERP.Application.Auth.UseCases.ProvisioningInvitation;

/// <summary>
/// ZH-PLATFORM-F4-B — el administrador inicial acepta la invitación y establece su contraseña (etapa 6).
/// Finalidad propia, distinta de la recuperación de contraseña. No emite sesión: el acceso operativo
/// sigue bloqueado hasta la activación (etapa 7).
/// </summary>
public sealed record AcceptProvisioningInvitationCommand(string Token, string NewPassword) : IRequest<Result<bool>>;

public sealed class AcceptProvisioningInvitationCommandValidator : AbstractValidator<AcceptProvisioningInvitationCommand>
{
    public AcceptProvisioningInvitationCommandValidator()
    {
        RuleFor(x => x.Token).NotEmpty().WithMessage("El token es obligatorio.");
        RuleFor(x => x.NewPassword)
            .NotEmpty()
            .WithMessage("La nueva contraseña es obligatoria.")
            .ApplyPasswordComplexity();
    }
}

/// <summary>
/// Consumo y establecimiento de credenciales en UNA transacción, con el orden de bloqueos de la emisión
/// (fila del aprovisionamiento → invitación): <c>UPDATE … WHERE consumed_at IS NULL AND revoked_at IS NULL
/// AND expires_at &gt; ahora</c> deja pasar a una sola aceptación concurrente. Toda invitación inexistente,
/// vencida, revocada o usada responde igual (sin enumeración). La auditoría nunca registra el token, su
/// hash ni la contraseña.
/// </summary>
public sealed class AcceptProvisioningInvitationHandler
    : IRequestHandler<AcceptProvisioningInvitationCommand, Result<bool>>
{
    public const string InvalidMessage = "La invitación no es válida, ya fue utilizada o ha expirado.";

    private readonly ITenantProvisioningStore _store;
    private readonly IAccessRepository _access;
    private readonly IPasswordHasher _hasher;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _clock;
    private readonly IValidator<AcceptProvisioningInvitationCommand> _validator;
    private readonly ILogger<AcceptProvisioningInvitationHandler> _logger;

    public AcceptProvisioningInvitationHandler(
        ITenantProvisioningStore store,
        IAccessRepository access,
        IPasswordHasher hasher,
        IUnitOfWork unitOfWork,
        TimeProvider clock,
        IValidator<AcceptProvisioningInvitationCommand> validator,
        ILogger<AcceptProvisioningInvitationHandler> logger
    )
    {
        _store = store;
        _access = access;
        _hasher = hasher;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _validator = validator;
        _logger = logger;
    }

    public async Task<Result<bool>> Handle(
        AcceptProvisioningInvitationCommand command,
        CancellationToken cancellationToken
    )
    {
        var vr = await _validator.ValidateAsync(command, cancellationToken);
        if (!vr.IsValid)
            return Result<bool>.Failure(string.Join(" ", vr.Errors.Select(e => e.ErrorMessage)));

        var now = _clock.GetUtcNow().UtcDateTime;
        var invitation = await _store.FindInvitationByHashAsync(
            PasswordResetTokenCrypto.Hash(command.Token.Trim()),
            cancellationToken
        );
        if (invitation is null)
        {
            _logger.LogWarning("provisioning.invitation_rejected reason=unknown");
            return Invalid();
        }

        TenantProvisioning? provisioning = null;
        var accepted = false;
        try
        {
            await _unitOfWork.ExecuteInTransactionAsync(
                async tx =>
                {
                    provisioning = await _store.LockAsync(invitation.ProvisioningId, tx);
                    if (
                        provisioning is null
                        || provisioning.HasReached(TenantProvisioningStage.CredentialsEstablished)
                        || !await _store.TryConsumeInvitationAsync(invitation.Id, now, tx)
                    )
                        return;

                    var user = await _access.GetUserByIdAsync(invitation.UserId, tx);
                    if (user is null || !user.IsActive || user.Id != provisioning.AdministratorUserId)
                        throw new InvitationUserUnavailableException();

                    user.SetPasswordHash(_hasher.HashPassword(command.NewPassword), updatedBy: user.Id);
                    user.ClearRequirePasswordReset(updatedBy: user.Id);
                    await _access.SaveChangesAsync(tx);

                    provisioning.Advance(TenantProvisioningStage.CredentialsEstablished, now);
                    await _store.SaveStageAsync(provisioning, tx);
                    await _store.AppendEventAsync(UserEvent(provisioning, TenantProvisioningEvents.InvitationAccepted, TenantProvisioningEvents.Success, null, now), tx);
                    accepted = true;
                },
                cancellationToken
            );
        }
        catch (InvitationUserUnavailableException)
        {
            // Revierte el consumo: la invitación sigue intacta y la respuesta es la uniforme.
            _unitOfWork.ClearChangeTracker();
        }

        if (accepted)
        {
            _logger.LogInformation(
                "provisioning.invitation_accepted provisioning_id={ProvisioningId} user_id={UserId}",
                invitation.ProvisioningId,
                invitation.UserId
            );
            return Result<bool>.Success(true);
        }

        // Evidencia del rechazo fuera de la transacción revertida (sobrevive al rollback).
        if (provisioning is not null)
            await _store.AppendEventAsync(
                UserEvent(provisioning, TenantProvisioningEvents.InvitationRejected, TenantProvisioningEvents.Failure, TenantProvisioningReasons.InvitationInvalid, now),
                CancellationToken.None
            );
        _logger.LogWarning(
            "provisioning.invitation_rejected provisioning_id={ProvisioningId}",
            invitation.ProvisioningId
        );
        return Invalid();
    }

    /// <summary>Administrador de la invitación inexistente o inactivo: revierte el consumo (rechazo uniforme).</summary>
    private sealed class InvitationUserUnavailableException : Exception;

    private static Result<bool> Invalid() =>
        Result<bool>.Failure(InvalidMessage, ApiResponseCodes.Provisioning.InvitationInvalid);

    private static TenantProvisioningEvent UserEvent(
        TenantProvisioning provisioning,
        string type,
        string outcome,
        string? reason,
        DateTime now
    ) =>
        TenantProvisioningEvent.Record(
            provisioning,
            type,
            outcome,
            reason,
            TenantProvisioningEvent.ActorUser,
            provisioning.AdministratorUserId ?? Guid.Empty,
            clientId: null,
            correlationId: null,
            now
        );
}
