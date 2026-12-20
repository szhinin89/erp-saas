// CA1711: 'RejectedPermission' suffix matches business domain semantics.
#pragma warning disable CA1711
using ERP.Application.Access.DTOs;
using ERP.Application.Common;
using MediatR;

namespace ERP.Application.Access.UseCases.Permissions;

/// <summary>SEC-05: el perfil se resuelve en la empresa activa (<see cref="IRequiresCompanyContext"/>).</summary>
public record UpsertProfilePermissionsCommand(
    Guid ProfileId,
    IReadOnlyList<PermissionUpsertItem> Items
) : IRequest<Result<PermissionUpsertResultDto>>, IRequiresCompanyContext;

public record PermissionUpsertItem(string PermissionKey, bool IsAllowed);

/// <summary>
/// Explicit result showing which permissions were saved and which were rejected.
/// Backward compat: the <c>success</c> field in ApiResponse is <c>true</c> even when
/// some permissions are rejected — partial success is the norm (admin gets full feedback).
/// </summary>
public sealed record PermissionUpsertResultDto(
    IReadOnlyList<string> Saved,
    IReadOnlyList<RejectedPermission> Rejected
)
{
    /// <summary>True when every submitted permission was saved successfully.</summary>
    public bool AllSaved => Rejected.Count == 0;
}

public sealed record RejectedPermission(string PermissionKey, string Reason, string RejectionCode);

public static class RejectionCodes
{
    /// <summary>ZH-PLATFORM-F3: concesión nueva fuera del techo comercial del tenant (no se guarda).</summary>
    public const string CommercialCapabilityUnavailable = "commercial_capability_unavailable";
    public const string UnknownPrefix = "unknown_prefix";
    public const string InvalidKey = "invalid_key";
}

public record GetProfilePermissionsQuery(Guid ProfileId)
    : IRequest<Result<ProfilePermissionsDto>>,
        IRequiresCompanyContext;

public record GetMyPermissionsQuery : IRequest<Result<MyPermissionsDto>>;
