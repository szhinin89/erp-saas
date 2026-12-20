using Microsoft.Extensions.Logging;

namespace ERP.Application.Modules.Integration.Security;

/// <summary>
/// ZH-PLATFORM-F2 — registro uniforme del resultado de cada operación de integración con la identidad
/// técnica que la ejecutó. Los handlers solo pasan identificadores y un motivo cerrado.
/// </summary>
public sealed class IntegrationOperationAudit
{
    private readonly ILogger _logger;
    private readonly IIntegrationCallerContext _caller;

    public IntegrationOperationAudit(ILoggerFactory loggerFactory, IIntegrationCallerContext caller)
    {
        _logger = loggerFactory.CreateLogger(IntegrationAuditLog.Category);
        _caller = caller;
    }

    public void Completed(string operation, Guid? tenantId, Guid? companyId) =>
        IntegrationAuditLog.OperationCompleted(
            _logger,
            operation,
            ClientId,
            _caller.ActorId,
            tenantId,
            companyId,
            "success",
            DateTime.UtcNow
        );

    public void Rejected(string operation, Guid? tenantId, Guid? companyId, string reason) =>
        IntegrationAuditLog.OperationRejected(
            _logger,
            operation,
            ClientId,
            _caller.ActorId,
            tenantId,
            companyId,
            reason,
            DateTime.UtcNow
        );

    private string ClientId => _caller.IsAuthenticated ? _caller.ClientId : "-";
}

/// <summary>Nombres estables de las operaciones de integración en la auditoría.</summary>
public static class IntegrationOperations
{
    public const string TenantsCreate = "tenants.create";
    public const string TenantsRead = "tenants.read";
    public const string TenantsActivate = "tenants.activate";
    public const string TenantsSuspend = "tenants.suspend";
    public const string CompaniesCreate = "companies.create";
    public const string CompaniesRead = "companies.read";
    public const string CompaniesActivate = "companies.activate";
    public const string CompaniesSuspend = "companies.suspend";
    public const string EntitlementsPublish = "entitlements.publish";
    public const string EntitlementsRead = "entitlements.read";
    public const string UsageRead = "usage.read";
    public const string ProvisioningCreate = "provisioning.create";
    public const string ProvisioningRead = "provisioning.read";
    public const string ProvisioningInvite = "provisioning.invite";
    public const string ProvisioningActivate = "provisioning.activate";
    public const string FinanceContextRead = "finance.context.read";
    public const string FinanceInvoicesCreate = "finance.invoices.create";
    public const string FinanceInvoicesRead = "finance.invoices.read";
    public const string FinanceCollectionsCreate = "finance.collections.create";
    public const string FinanceCollectionsRead = "finance.collections.read";
}
