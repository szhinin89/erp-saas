namespace ERP.Application.Modules.Sales.Services;

/// <summary>
/// ZH-PLATFORM-F5-B2 (F5B2-01/02) — vínculo técnico de un borrador de venta con una correlación financiera de la
/// integración. Lo fija EXCLUSIVAMENTE el servidor (contexto de ejecución financiero validado); ninguna petición
/// HTTP puede aportarlo. Fuera de una ejecución financiera es siempre null y el alta ordinaria de borradores no cambia.
/// </summary>
public interface ISalesDraftIntegrationLink
{
    Guid? CurrentFinancialCorrelationId { get; }
}
