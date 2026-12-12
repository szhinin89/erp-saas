using ERP.Application.Common;
using MediatR;

namespace ERP.Application.Modules.Integration.Security;

/// <summary>
/// Solicitud de emisión: credenciales del cliente técnico. El secreto nunca se registra:
/// <see cref="ToString"/> lo oculta (los records imprimen todos sus miembros por defecto).
/// </summary>
public sealed record IntegrationTokenRequest(string? ClientId, string? ClientSecret)
{
    public override string ToString() =>
        $"{nameof(IntegrationTokenRequest)} {{ ClientId = {ClientId}, ClientSecret = *** }}";
}

/// <summary>Token técnico emitido: JWT <c>IntegrationBearer</c> de vigencia fija (10 minutos).</summary>
public sealed record IntegrationTokenDto(
    string AccessToken,
    string TokenType,
    int ExpiresIn,
    DateTime ExpiresAtUtc,
    IReadOnlyList<string> Scopes
);

/// <summary>
/// ZH-PLATFORM-F2 — emisión de un token técnico con las credenciales del cliente. Es de sistema
/// (<see cref="IPlatformScopedRequest"/>): no hay tenant ni empresa en contexto. Cualquier fallo de
/// credenciales responde el mismo <c>INTEGRATION_INVALID_CLIENT</c>, sin revelar la causa. <c>RemoteIp</c>
/// (la del transporte, con proxies declarados) solo particiona el límite de intentos fallidos.
/// </summary>
public sealed record IssueIntegrationTokenCommand(IntegrationTokenRequest Request, string? RemoteIp)
    : IRequest<Result<IntegrationTokenDto>>,
        IPlatformScopedRequest;

/// <summary>Emisor de tokens técnicos (Infrastructure): verifica credenciales, límites y firma.</summary>
public interface IIntegrationTokenService
{
    Task<Result<IntegrationTokenDto>> IssueAsync(
        string? clientId,
        string? clientSecret,
        string? remoteIp,
        CancellationToken cancellationToken
    );
}

public sealed class IssueIntegrationTokenHandler
    : IRequestHandler<IssueIntegrationTokenCommand, Result<IntegrationTokenDto>>
{
    private readonly IIntegrationTokenService _tokens;

    public IssueIntegrationTokenHandler(IIntegrationTokenService tokens) => _tokens = tokens;

    public Task<Result<IntegrationTokenDto>> Handle(
        IssueIntegrationTokenCommand command,
        CancellationToken cancellationToken
    ) => _tokens.IssueAsync(
        command.Request.ClientId,
        command.Request.ClientSecret,
        command.RemoteIp,
        cancellationToken
    );
}
