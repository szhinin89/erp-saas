using ERP.Application.Common;
using ERP.Application.Modules.Integration.Security;
using MediatR;
using Microsoft.Extensions.Logging;

namespace ERP.Application.Modules.Integration.Finance;

// ZH-PLATFORM-F5-A — frontera financiera ERP ↔ Platform. Solo la consulta del contexto facturador de ZH:
// sin facturas, cobros, asientos, aperturas de caja ni consumo de secuenciales (F5-B/F5-C).

/// <summary>
/// Contexto facturador autorizado de la identidad <c>Financial</c> y sus precondiciones verificables.
/// <para>
/// <see cref="Availability"/>: <c>Available</c> si en el instante de la consulta se cumplen las
/// precondiciones que exigen hoy la apertura de caja y la autorización de ventas para ese punto (las de
/// <see cref="BlockingCodes"/> vacías); <c>Unavailable</c> si no. NO autoriza ninguna factura ni cobro:
/// F5-B/F5-C revalidan todo en su propia operación. Los códigos son cerrados: los de la empresa/sucursal/
/// caja/punto (<see cref="FinancialContextCodes"/>) y los del checklist de company-readiness
/// (<c>operationalReadiness.items.{code}</c>).
/// </para>
/// </summary>
public sealed record IntegrationFinancialContextDto(
    Guid TenantId,
    Guid CompanyId,
    string CompanyLegalName,
    string CompanyTaxId,
    Guid BranchId,
    string? BranchCode,
    string BranchName,
    Guid CashRegisterId,
    string CashRegisterCode,
    string CashRegisterName,
    Guid EmissionPointId,
    string EstablishmentCode,
    string EmissionPointCode,
    string EmissionType,
    string Availability,
    string FiscalStatus,
    IReadOnlyList<string> BlockingCodes,
    IReadOnlyList<string> WarningCodes,
    DateTime CheckedAtUtc,
    Guid OperatorUserId,
    string DedicatedCashSession
);

/// <summary>
/// ZH-PLATFORM-F5-B1 — estado de la sesión de caja dedicada de la identidad operativa (solo lectura).
/// </summary>
public static class FinancialCashSessionStatus
{
    /// <summary>Sin sesión abierta: F5-B2 podrá abrirla con importe cero (<see cref="FinancialCashSessionInspection.PreparedOpening"/>).</summary>
    public const string None = "None";

    /// <summary>Sesión abierta de la identidad operativa en la caja, sucursal y punto configurados.</summary>
    public const string OpenCompatible = "OpenCompatible";

    /// <summary>La identidad operativa tiene una sesión abierta en otra caja, sucursal o punto.</summary>
    public const string OpenIncompatible = "OpenIncompatible";

    /// <summary>La caja configurada está abierta por otro usuario: nunca se usa ni se apropia.</summary>
    public const string RegisterInUse = "RegisterInUse";
}

/// <summary>Valores de <see cref="IntegrationFinancialContextDto.Availability"/>.</summary>
public static class FinancialContextAvailability
{
    public const string Available = "Available";
    public const string Unavailable = "Unavailable";
}

/// <summary>
/// Códigos cerrados del propio contexto (además de los del checklist de company-readiness). Indisponibilidad
/// operativa: el contexto existe y es coherente, pero hoy no admite operar.
/// </summary>
public static class FinancialContextCodes
{
    public const string TenantInactive = "finance.tenantInactive";
    public const string CompanyInactive = "finance.companyInactive";
    public const string CompanyNotOperational = "finance.companyNotOperational";
    public const string BranchInactive = "finance.branchInactive";
    public const string CashRegisterInactive = "finance.cashRegisterInactive";
    public const string EmissionPointInactive = "finance.emissionPointInactive";
    public const string EstablishmentInactive = "finance.establishmentInactive";
    public const string CashRegisterNotReady = "finance.cashRegisterNotReady";

    // ZH-PLATFORM-F5-B1 — identidad operativa y caja dedicada.
    public const string OperatorInactive = "finance.operatorInactive";
    public const string OperatorMembershipInactive = "finance.operatorMembershipInactive";
    public const string OperatorProfileMissing = "finance.operatorProfileMissing";

    /// <summary>F5B1-02 — perfil inexistente o ajeno al tenant/empresa configurados.</summary>
    public const string OperatorProfileInvalid = "finance.operatorProfileInvalid";

    /// <summary>F5B1-02 — perfil de la membresía desactivado.</summary>
    public const string OperatorProfileInactive = "finance.operatorProfileInactive";
    public const string OperatorBranchNotAuthorized = "finance.operatorBranchNotAuthorized";
    public const string CashSessionIncompatible = "finance.cashSessionIncompatible";
    public const string CashRegisterInUse = "finance.cashRegisterInUse";
}

/// <summary>
/// Motivo cerrado (solo auditoría, nunca en la respuesta) por el que el contexto configurado no coincide
/// con la persistencia: error de configuración del despliegue.
/// </summary>
public static class FinancialContextInvalidReasons
{
    public const string TenantMissing = "tenant_missing";
    public const string CompanyNotInTenant = "company_not_in_tenant";
    public const string BranchNotInCompany = "branch_not_in_company";
    public const string CashRegisterNotInBranch = "cash_register_not_in_branch";
    public const string EmissionPointNotAssociated = "emission_point_not_associated_to_cash_register";
    public const string EmissionPointNotInCompany = "emission_point_not_in_company";
    public const string EstablishmentNotInBranch = "establishment_not_in_branch";

    // ZH-PLATFORM-F5-B1 — identidad operativa configurada.
    public const string OperatorMissing = "operator_missing";
    public const string OperatorNotService = "operator_not_service_identity";
    public const string OperatorGlobal = "operator_has_global_role";
    public const string OperatorMembershipMissing = "operator_membership_missing";
    public const string OperatorMembershipNotExclusive = "operator_membership_not_exclusive";
    public const string OperatorAdministrativeRole = "operator_administrative_role";
}

/// <summary>Resultado de resolver el contexto: válido (con su DTO) o inválido (con su motivo cerrado).</summary>
public sealed record FinancialIntegrationContextResolution(
    IntegrationFinancialContextDto? Context,
    string? InvalidReason
)
{
    public static FinancialIntegrationContextResolution Valid(IntegrationFinancialContextDto context) =>
        new(context, null);

    public static FinancialIntegrationContextResolution Invalid(string reason) => new(null, reason);
}

/// <summary>
/// Resuelve el contexto facturador configurado contra la persistencia y evalúa sus precondiciones con los
/// mecanismos existentes de company-readiness, fijando tenant y empresa explícitos del ámbito (nunca de la
/// petición). Solo lectura: no abre cajas, no crea sesiones, no consume secuenciales ni escribe.
/// </summary>
public interface IFinancialIntegrationContextResolver
{
    Task<FinancialIntegrationContextResolution> ResolveAsync(
        IntegrationFinancialScope scope,
        CancellationToken cancellationToken
    );
}

/// <summary>
/// <c>GET /api/integration/v1/finance/context</c>. Sin contexto ambiente de tenant/empresa: el único
/// ámbito es el de la identidad financiera vigente (<see cref="IPlatformScopedRequest"/>).
/// </summary>
public sealed record GetFinancialIntegrationContextQuery
    : IRequest<Result<IntegrationFinancialContextDto>>,
        IPlatformScopedRequest;

public sealed class GetFinancialIntegrationContextHandler
    : IRequestHandler<GetFinancialIntegrationContextQuery, Result<IntegrationFinancialContextDto>>
{
    public const string NotFoundMessage = "Contexto financiero no encontrado.";
    public const string InvalidMessage =
        "El contexto facturador configurado para la integración financiera no es válido.";

    private readonly IIntegrationCallerContext _caller;
    private readonly IFinancialIntegrationContextResolver _resolver;
    private readonly IntegrationOperationAudit _audit;

    public GetFinancialIntegrationContextHandler(
        IIntegrationCallerContext caller,
        IFinancialIntegrationContextResolver resolver,
        ILoggerFactory loggerFactory
    )
    {
        _caller = caller;
        _resolver = resolver;
        _audit = new IntegrationOperationAudit(loggerFactory, caller);
    }

    public async Task<Result<IntegrationFinancialContextDto>> Handle(
        GetFinancialIntegrationContextQuery request,
        CancellationToken cancellationToken
    )
    {
        const string operation = IntegrationOperations.FinanceContextRead;

        // Defensa en profundidad: la política ya exige identidad Financial; sin ella no se consulta nada.
        var scope = _caller.IsAuthenticated ? _caller.Financial : null;
        if (scope is null)
        {
            _audit.Rejected(operation, null, null, IntegrationDenyReasons.NotFinancialIdentity);
            return Result<IntegrationFinancialContextDto>.NotFound(NotFoundMessage);
        }

        var resolution = await _resolver.ResolveAsync(scope, cancellationToken);
        if (resolution.Context is null)
        {
            _audit.Rejected(
                operation,
                scope.TenantId,
                scope.CompanyId,
                $"{IntegrationDenyReasons.FinanceContextInvalid}:{resolution.InvalidReason}"
            );
            return Result<IntegrationFinancialContextDto>.Failure(
                InvalidMessage,
                ApiResponseCodes.Integration.FinanceContextInvalid
            );
        }

        _audit.Completed(operation, scope.TenantId, scope.CompanyId);
        return Result<IntegrationFinancialContextDto>.Success(resolution.Context);
    }
}
