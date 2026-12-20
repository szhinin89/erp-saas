using System.Globalization;
using ERP.Domain.Common;
using ERP.Domain.Exceptions;

namespace ERP.Domain.Modules.Sales.Entities;

/// <summary>
/// Correlativo interno de la Orden de Pedido: uno por (tenant, empresa), sin punto de emisión ni
/// reinicio por sucursal o año. No es una secuencia fiscal (ADR-019 no interviene). La captura
/// atómica es responsabilidad de <c>ISalesOrderSequenceRepository</c>.
/// </summary>
public sealed class SalesOrderSequence : BaseEntity, ITenantScopedEntity, ICompanyOperationalEntity
{
    public const string Prefix = "PED-";
    public const int MaxValue = 99_999_999;

    public Guid CompanyId { get; private set; }

    /// <summary>Próximo número a emitir. Empieza en 1: el primer pedido es "PED-00000001".</summary>
    public int NextOrderNumber { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    private SalesOrderSequence() { }

    public static SalesOrderSequence Create(Guid tenantId, Guid companyId)
    {
        if (companyId == Guid.Empty)
            throw new ArgumentException("La empresa es obligatoria.", nameof(companyId));

        var now = DateTime.UtcNow;
        return new SalesOrderSequence
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            CompanyId = companyId,
            NextOrderNumber = 1,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    /// <summary>Devuelve el número vigente formateado e incrementa el contador.</summary>
    public string CaptureNextOrderNumber()
    {
        if (NextOrderNumber < 1 || NextOrderNumber > MaxValue)
            throw new DomainRuleViolationException(
                "La numeración de pedidos de la empresa está agotada o es inválida."
            );

        var formatted = Prefix + NextOrderNumber.ToString("D8", CultureInfo.InvariantCulture);
        NextOrderNumber++;
        UpdatedAt = DateTime.UtcNow;
        return formatted;
    }
}
