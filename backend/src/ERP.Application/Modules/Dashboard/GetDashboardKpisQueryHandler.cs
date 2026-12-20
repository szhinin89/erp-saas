using ERP.Application.Common;
using ERP.Application.Common.Services;
using ERP.Application.Modules.Integration;
using ERP.Application.Modules.Integration.Entitlements;
using ERP.Domain.Kernel.Capabilities;
using MediatR;

namespace ERP.Application.Modules.Dashboard;

public sealed class GetDashboardKpisQueryHandler
    : IRequestHandler<GetDashboardKpisQuery, Result<DashboardKpisDto>>
{
    private readonly IDashboardKpiReader _reader;
    private readonly ICurrentTenant _currentTenant;
    private readonly ICurrentCompany _currentCompany;
    private readonly ICompanyClock _companyClock;
    private readonly ICommercialAccessEvaluator _commercial;

    public GetDashboardKpisQueryHandler(
        IDashboardKpiReader reader,
        ICurrentTenant tenant,
        ICurrentCompany currentCompany,
        ICompanyClock companyClock,
        ICommercialAccessEvaluator commercial
    )
    {
        _commercial = commercial;
        _reader = reader;
        _currentTenant = tenant;
        _currentCompany = currentCompany;
        _companyClock = companyClock;
    }

    public async Task<Result<DashboardKpisDto>> Handle(
        GetDashboardKpisQuery query,
        CancellationToken cancellationToken
    )
    {
        var asOf =
            query.AsOf
            ?? await _companyClock.TodayAsync(
                _currentCompany.CompanyId,
                _currentTenant.TenantId,
                cancellationToken
            );

        var dto = await _reader.ReadAsync(
            _currentTenant.TenantId,
            _currentCompany.CompanyId,
            asOf,
            cancellationToken
        );
        return Result<DashboardKpisDto>.Success(await ApplyCommercialCeilingAsync(dto, cancellationToken));
    }

    /// <summary>
    /// ZH-PLATFORM-F3 — un bloque de indicadores solo se informa si el tenant tiene (o tuvo) acceso a la
    /// capacidad que lo origina; en otro caso se omite y sus valores van en cero (sin filtrar datos).
    /// </summary>
    private async Task<DashboardKpisDto> ApplyCommercialCeilingAsync(DashboardKpisDto dto, CancellationToken ct)
    {
        var snapshot = await _commercial.GetSnapshotAsync(_currentTenant.TenantId, ct);
        if (snapshot.IsUnrestricted)
            return dto;

        bool Hidden(string capability) =>
            _commercial.Policy.CapabilityAccessFor(capability, snapshot) == CapabilityAccess.None;

        var hidden = new List<string>();
        if (Hidden(ErpCapabilities.SalesInvoicing))
        {
            hidden.Add("sales");
            dto = dto with { SalesMtd = 0m, InvoicesMtd = 0, SalesYtd = 0m };
        }
        if (Hidden(ErpCapabilities.CustomersReceivables))
        {
            hidden.Add("receivables");
            dto = dto with { PendingArTotal = 0m, PendingArCount = 0, OverdueArTotal = 0m, OverdueArCount = 0 };
        }
        if (Hidden(ErpCapabilities.SuppliersPayables))
        {
            hidden.Add("payables");
            dto = dto with { PendingApTotal = 0m, PendingApCount = 0, OverdueApTotal = 0m, OverdueApCount = 0 };
        }
        if (Hidden(ErpCapabilities.InventoryStock))
        {
            hidden.Add("inventory");
            dto = dto with { LowStockSkuCount = 0, OutOfStockSkuCount = 0 };
        }
        return dto with { HiddenSections = hidden };
    }
}
