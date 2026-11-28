namespace ERP.Domain.Modules.Sales.Interfaces;

public interface ISalesOrderSequenceRepository
{
    /// <summary>
    /// Reserva el siguiente número de pedido de la empresa. Exige la transacción ambiente del
    /// alta: el lock se retiene hasta su fin y el incremento se persiste con el pedido, de modo
    /// que un rollback no consume número.
    /// </summary>
    Task<string> CaptureNextAsync(Guid tenantId, Guid companyId, CancellationToken ct = default);
}
