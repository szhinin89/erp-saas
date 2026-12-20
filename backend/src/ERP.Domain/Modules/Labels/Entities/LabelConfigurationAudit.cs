using ERP.Domain.Audit;
using ERP.Domain.Common;
namespace ERP.Domain.Modules.Labels.Entities;

public sealed class LabelConfigurationAudit : AuditRecordBase, ICompanyOperationalEntity
{
    public Guid CompanyId { get; private set; }
    public string Resource { get; private set; } = null!;
    private LabelConfigurationAudit() { }
    public static LabelConfigurationAudit Create(AuditActor actor, Guid companyId, Guid id, string resource, string action)
    {
        if (companyId == Guid.Empty) throw new ArgumentException("Empresa requerida.");
        var audit = new LabelConfigurationAudit { CompanyId = companyId, Resource = resource };
        audit.SetCommon(actor, id, action, null);
        return audit;
    }
}
