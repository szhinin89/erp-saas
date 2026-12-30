using ERP.Application.Common;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Pricing.Services;
using ERP.Domain.Modules.Inventory.Interfaces;
using ERP.Domain.Modules.Items.Interfaces;
using MediatR;

namespace ERP.Application.Modules.Items.UseCases.Profitability;

// ── DTOs ────────────────────────────────────────────────────────────────

public sealed record ItemProfitabilityDto(
    Guid ItemId,
    string Sku,
    string ItemName,
    decimal TotalStockQuantity,
    decimal TotalStockValue,
    decimal AverageCost,
    decimal CurrentSalePrice,
    string? PriceListName,
    string? CurrencyCode,
    decimal MarginAmount,
    decimal MarginPercent,
    string MarginStatus
);

public sealed record PriceSimulationDto(
    Guid ItemId,
    decimal AverageCost,
    decimal CurrentSalePrice,
    string? CurrencyCode,
    decimal CurrentMarginAmount,
    decimal CurrentMarginPercent,
    decimal SimulatedPrice,
    decimal SimulatedMarginAmount,
    decimal SimulatedMarginPercent,
    decimal MarginDifference,
    string SimulatedMarginStatus
);

// ── Queries ─────────────────────────────────────────────────────────────

public sealed record GetItemProfitabilityQuery(Guid ItemId)
    : IRequest<Result<ItemProfitabilityDto>>,
        ICompanyScopedRequest;

public sealed record SimulateItemPricingQuery(Guid ItemId, decimal NewPvp)
    : IRequest<Result<PriceSimulationDto>>,
        ICompanyScopedRequest;

// ── Handlers ────────────────────────────────────────────────────────────

public sealed class GetItemProfitabilityHandler
    : IRequestHandler<GetItemProfitabilityQuery, Result<ItemProfitabilityDto>>
{
    private readonly IItemRepository _itemRepo;
    private readonly IStockRepository _stockRepo;
    private readonly IPricingResolver _pricingResolver;
    private readonly ICurrentTenant _t;
    private readonly ICurrentCompany _c;
    private readonly ICompanyPrecisionPolicyProvider _precisionPolicyProvider;

    public GetItemProfitabilityHandler(
        IItemRepository itemRepo,
        IStockRepository stockRepo,
        IPricingResolver pricingResolver,
        ICurrentTenant t,
        ICurrentCompany c,
        ICompanyPrecisionPolicyProvider precisionPolicyProvider
    )
    {
        _itemRepo = itemRepo;
        _stockRepo = stockRepo;
        _pricingResolver = pricingResolver;
        _t = t;
        _c = c;
        _precisionPolicyProvider = precisionPolicyProvider;
    }

    public async Task<Result<ItemProfitabilityDto>> Handle(
        GetItemProfitabilityQuery q,
        CancellationToken ct
    )
    {
        var tid = _t.TenantId;
        var item = await _itemRepo.GetByIdLightAsync(q.ItemId, tid, ct);
        if (item is null)
            return Result<ItemProfitabilityDto>.NotFound("Producto no encontrado.");

        // Política de precisión de la empresa (CompanyPrecisionPolicy).
        var precision = await _precisionPolicyProvider.GetEffectiveAsync(ct);
        var (totalQty, totalVal) = await _stockRepo.GetAggregatedStockAsync(tid, q.ItemId, ct);
        var avgCost = AverageCost(totalQty, totalVal, precision.AverageCostDecimals);

        var (salePrice, listName, currencyCode) = await ResolveDefaultPriceAsync(q.ItemId, ct);
        var (marginAmt, marginPct, status) = CalcMargin(
            avgCost,
            salePrice,
            precision.MoneyDecimals,
            precision.PercentageDecimals
        );

        return Result<ItemProfitabilityDto>.Success(
            new(
                q.ItemId,
                item.Code.SKU,
                item.Code.Description,
                totalQty,
                totalVal,
                avgCost,
                salePrice ?? 0m,
                listName,
                currencyCode,
                marginAmt,
                marginPct ?? 0m,
                status
            )
        );
    }

    /// <summary>SSOT vía PricingResolver. Sin lista predeterminada o sin precio base configurado, no hay precio que mostrar.</summary>
    internal async Task<(
        decimal? Price,
        string? ListName,
        string? CurrencyCode
    )> ResolveDefaultPriceAsync(Guid itemId, CancellationToken ct)
    {
        var result = await _pricingResolver.ResolveAsync(itemId, ct: ct);
        return result.IsSuccess
            ? (result.Value!.UnitPrice, result.Value!.PriceListName, result.Value!.CurrencyCode)
            : (null, null, null);
    }

    /// <summary>Costo promedio por unidad base; sin existencias, cero.</summary>
    internal static decimal AverageCost(decimal quantity, decimal value, int decimals) =>
        quantity > 0 ? Math.Round(value / quantity, decimals, MidpointRounding.AwayFromZero) : 0m;

    /// <summary>
    /// Utilidad y margen sobre el precio. Cero es un precio válido: la utilidad es el costo en negativo y el margen,
    /// que divide para el precio, no está definido (null). Precio null = sin precio configurado.
    /// </summary>
    internal static (decimal Amount, decimal? Percent, string Status) CalcMargin(
        decimal cost,
        decimal? configuredPrice,
        int amountDecimals,
        int percentDecimals
    )
    {
        if (configuredPrice is not { } price)
            return (0m, null, "SIN_PRECIO");
        var amount = Math.Round(price - cost, amountDecimals, MidpointRounding.AwayFromZero);
        decimal? percent =
            price == 0
                ? null
                : Math.Round(amount / price * 100m, percentDecimals, MidpointRounding.AwayFromZero);
        var status =
            amount < 0 ? "NEGATIVO"
            : amount == 0 ? "CERO"
            : percent < 10 ? "BAJO"
            : "SALUDABLE";
        return (amount, percent, status);
    }
}

public sealed class SimulateItemPricingHandler
    : IRequestHandler<SimulateItemPricingQuery, Result<PriceSimulationDto>>
{
    private readonly IItemRepository _itemRepo;
    private readonly IStockRepository _stockRepo;
    private readonly IPricingResolver _pricingResolver;
    private readonly ICurrentTenant _t;
    private readonly ICurrentCompany _c;
    private readonly ICompanyPrecisionPolicyProvider _precisionPolicyProvider;

    public SimulateItemPricingHandler(
        IItemRepository itemRepo,
        IStockRepository stockRepo,
        IPricingResolver pricingResolver,
        ICurrentTenant t,
        ICurrentCompany c,
        ICompanyPrecisionPolicyProvider precisionPolicyProvider
    )
    {
        _itemRepo = itemRepo;
        _stockRepo = stockRepo;
        _pricingResolver = pricingResolver;
        _t = t;
        _c = c;
        _precisionPolicyProvider = precisionPolicyProvider;
    }

    public async Task<Result<PriceSimulationDto>> Handle(
        SimulateItemPricingQuery q,
        CancellationToken ct
    )
    {
        if (q.NewPvp < 0)
            return Result<PriceSimulationDto>.ValidationFailure(
                "El precio simulado no puede ser negativo."
            );

        var tid = _t.TenantId;
        var item = await _itemRepo.GetByIdLightAsync(q.ItemId, tid, ct);
        if (item is null)
            return Result<PriceSimulationDto>.NotFound("Producto no encontrado.");

        // Política de precisión de la empresa (CompanyPrecisionPolicy).
        var precision = await _precisionPolicyProvider.GetEffectiveAsync(ct);
        var (totalQty, totalVal) = await _stockRepo.GetAggregatedStockAsync(tid, q.ItemId, ct);
        var avgCost = GetItemProfitabilityHandler.AverageCost(totalQty, totalVal, precision.AverageCostDecimals);

        var pricingResult = await _pricingResolver.ResolveAsync(q.ItemId, ct: ct);
        decimal? currentPrice = pricingResult.IsSuccess ? pricingResult.Value!.UnitPrice : null;
        var currencyCode = pricingResult.IsSuccess ? pricingResult.Value!.CurrencyCode : null;

        var (curAmt, curPct, _) = GetItemProfitabilityHandler.CalcMargin(
            avgCost,
            currentPrice,
            precision.MoneyDecimals,
            precision.PercentageDecimals
        );
        var (simAmt, simPct, simStatus) = GetItemProfitabilityHandler.CalcMargin(
            avgCost,
            q.NewPvp,
            precision.MoneyDecimals,
            precision.PercentageDecimals
        );

        return Result<PriceSimulationDto>.Success(
            new(
                q.ItemId,
                avgCost,
                currentPrice ?? 0m,
                currencyCode,
                curAmt,
                curPct ?? 0m,
                q.NewPvp,
                simAmt,
                simPct ?? 0m,
                Math.Round(simAmt - curAmt, precision.MoneyDecimals, MidpointRounding.AwayFromZero),
                simStatus
            )
        );
    }
}
