using ERP.Application.Common;
using ERP.Application.Common.Services;
using ERP.Application.MasterData.Services;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Companies.UseCases.PrecisionPolicy;
using ERP.Application.Modules.Pricing.DTOs;
using ERP.Application.Modules.Pricing.Services;
using ERP.Application.Modules.Sales.DTOs;
using ERP.Application.Modules.Sales.UseCases;
using ERP.Domain.Configuration.Interfaces;
using ERP.Domain.MasterData.Enums;
using ERP.Domain.MasterData.Interfaces;
using ERP.Domain.Modules.Company.Interfaces;
using ERP.Domain.Modules.Inventory.Interfaces;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.ValueObjects;

namespace ERP.Application.Modules.Sales.Services;

/// <summary>Datos comerciales del pedido que el usuario envía al crear o editar un borrador.</summary>
internal sealed record SalesOrderContent(
    DateOnly OrderDate,
    Guid CustomerId,
    Guid? PaymentTermId,
    string? Notes,
    IReadOnlyList<SalesOrderLineInput> Lines
);

/// <summary>Contenido validado, o el rechazo que debe devolver el comando.</summary>
internal sealed record SalesOrderBuildResult(
    SalesOrderHeader? Header,
    IReadOnlyList<SalesOrderLineData>? Lines,
    Result<SalesOrderDto>? Failure
)
{
    public static SalesOrderBuildResult Invalid(string error) =>
        new(null, null, Result<SalesOrderDto>.ValidationFailure(error));

    public static SalesOrderBuildResult Missing(string error) =>
        new(null, null, Result<SalesOrderDto>.NotFound(error));
}

/// <summary>Líneas calculadas, o el motivo por el que no pueden calcularse.</summary>
internal sealed record SalesOrderLinesResult(
    IReadOnlyList<SalesOrderLineData>? Lines,
    string? Error
);

/// <summary>
/// PEDIDOS-VENTA-V1 F1 — valida el contenido comercial de un pedido y lo traduce a datos de dominio
/// usando los mismos servicios que el borrador de factura (cliente, condición de pago, bodega,
/// presentación, precio, descuento, impuestos y precisión). No hay motor propio.
/// </summary>
internal sealed class SalesOrderLineBuilder(
    IBusinessPartnerRepository partners,
    IBusinessPartnerRoleRepository roles,
    IPaymentTermDefaultResolver paymentTerms,
    IItemRepository items,
    IWarehouseRepository warehouses,
    IPricingResolver pricing,
    ISriTaxResolver taxes,
    IOperationalPreferencesResolver preferences,
    ICompanyPrecisionPolicyProvider precisionPolicy,
    ICompanySpecialTaxResponsibilityRepository companyTaxes,
    ICurrentTenant tenant,
    ICurrentCompany company,
    ICurrentBranch branch
)
{
    private sealed record Context(
        EffectivePrecisionPolicyDto Precision,
        SalesPosPreferences SalesPos,
        bool RequireWarehouse,
        IReadOnlyDictionary<Guid, PricingResult> PricingByItemId,
        IReadOnlyCollection<string> CompanyTaxCategories,
        Dictionary<Guid, Item> Items,
        Dictionary<Guid, string?> WarehouseNames
    );

    /// <summary>
    /// Línea validada pendiente de importes: su solicitud tributaria y cómo completarla con los
    /// importes que el cálculo del pedido completo le asigne.
    /// </summary>
    private sealed record LineResult(
        SalesOrderTaxRequest? Request,
        Func<SalesOrderLineAmounts, SalesOrderLineData>? Complete,
        string? Error
    );

    public async Task<SalesOrderBuildResult> BuildAsync(
        SalesOrderContent content,
        CancellationToken ct
    )
    {
        var customer = await partners.GetByIdAsync(content.CustomerId, ct);
        if (customer is null || customer.TenantId != tenant.TenantId)
            return SalesOrderBuildResult.Missing("Cliente no encontrado.");
        if (!customer.IsActive)
            return SalesOrderBuildResult.Invalid("El cliente se encuentra inactivo.");
        if (!await roles.HasActiveRoleAsync(customer.Id, RoleType.Customer, ct))
            return SalesOrderBuildResult.Invalid("El socio de negocio no tiene rol de Cliente.");

        var term = await paymentTerms.ResolveForSaleAsync(customer.Id, content.PaymentTermId, ct);
        if (!term.IsSuccess)
            return SalesOrderBuildResult.Invalid(term.Error!);

        if (!await SalesWarehouseGuard.AreValidAsync(content.Lines.Select(l => l.WarehouseId),
                tenant.TenantId, company.CompanyId, branch.BranchId, warehouses, ct))
            return SalesOrderBuildResult.Invalid(SalesWarehouseGuard.Error);

        var built = await BuildLinesAsync(content.CustomerId, content.Lines, true, ct);
        if (built.Error is not null)
            return SalesOrderBuildResult.Invalid(built.Error);

        var paymentTerm = term.Value!;
        var header = new SalesOrderHeader(
            content.OrderDate,
            customer.Id,
            customer.Name.LegalName,
            customer.Identification.Number,
            PaymentTermSnapshot.Create(
                paymentTerm.Id,
                paymentTerm.Name,
                paymentTerm.Installments,
                paymentTerm.DaysBetweenInstallments
            ),
            content.Notes
        );
        return new SalesOrderBuildResult(header, built.Lines, null);
    }

    /// <summary>
    /// Cálculo único de las líneas (reglas comerciales e impuestos), usado al guardar y al calcular
    /// en pantalla. Sin <paramref name="requireWarehouse"/> no se exige ni consulta la bodega: no
    /// interviene en ningún importe.
    /// </summary>
    public async Task<SalesOrderLinesResult> BuildLinesAsync(
        Guid? customerId,
        IReadOnlyList<SalesOrderLineInput> inputs,
        bool requireWarehouse,
        CancellationToken ct
    )
    {
        var batch = await pricing.ResolveManyAsync(
            new PricingBatchContext(inputs.Select(l => l.ItemId).Distinct().ToList(), customerId),
            ct
        );
        // Sin precios resueltos no se pueden aplicar las reglas vigentes: no hay resultado.
        if (!batch.IsSuccess)
            return new(null, batch.Error);

        var resolved = await preferences.ResolveAsync(ct);
        var context = new Context(
            await precisionPolicy.GetEffectiveAsync(ct),
            resolved.SalesPos,
            requireWarehouse,
            batch.Value!,
            await companyTaxes.GetResponsibleSriTaxCategoryCodesAsync(
                company.CompanyId,
                tenant.TenantId,
                ct
            ),
            new(),
            new()
        );
        var pending = new List<LineResult>();
        foreach (var input in inputs)
        {
            var result = await BuildLineAsync(input, context, ct);
            if (result.Error is not null)
                return new(null, result.Error);
            pending.Add(result);
        }

        // ADR-053: el pedido se calcula completo (no línea por línea) con el motor común, en el
        // mismo orden de líneas que el borrador de factura que nace de él (DT-2).
        var (amounts, taxError) = await SalesOrderTaxCalculator.CalculateAsync(
            pending.Select(p => p.Request!).ToList(),
            taxes,
            SalesFiscalScale.From(context.Precision),
            ct
        );
        if (taxError is not null)
            return new(null, taxError);
        return new(pending.Select((p, index) => p.Complete!(amounts![index])).ToList(), null);
    }

    private async Task<LineResult> BuildLineAsync(
        SalesOrderLineInput input,
        Context context,
        CancellationToken ct
    )
    {
        var item = await LoadItemAsync(input.ItemId, context, ct);
        var label = string.IsNullOrWhiteSpace(input.Description)
            ? item?.Code.Description ?? "sin descripción"
            : input.Description.Trim();
        if (item is null)
            return new(null, null, $"Línea '{label}': el producto seleccionado ya no existe.");
        if (!item.IsActive || !item.SaleConfig.IsForSale)
            return new(
                null,
                null,
                $"Línea '{label}': el producto '{item.Code.Description}' está inactivo o no está habilitado para venta."
            );

        var (packaging, packagingError) = SalesLinePackagingResolver.Resolve(
            item,
            input.PackagingLevelId,
            label
        );
        if (packagingError is not null)
            return new(null, null, packagingError);

        var precision = context.Precision;
        var factor = Math.Round(
            packaging!.ConversionFactor,
            precision.ConversionFactorDecimals,
            MidpointRounding.AwayFromZero
        );
        if (factor <= 0m)
            return new(
                null,
                null,
                $"Línea '{label}': el factor de conversión de la presentación no es representable con {precision.ConversionFactorDecimals} decimales."
            );

        if (context.RequireWarehouse && item.ParticipatesInInventory && input.WarehouseId is null)
            return new(
                null,
                null,
                $"Línea '{label}': debe seleccionar la bodega de despacho para este producto."
            );
        if (!item.ParticipatesInInventory && input.WarehouseId is not null)
            return new(null, null, $"Línea '{label}': un servicio no admite bodega.");

        var scaleError =
            SalesLineCommercialRules.QuantityScaleError(
                label,
                input.Quantity,
                precision.QuantityDecimals
            )
            ?? SalesLineCommercialRules.PercentageScaleError(
                label,
                input.DiscountPct,
                precision.PercentageDecimals
            );
        if (scaleError is not null)
            return new(null, null, scaleError);

        var unitPrice = Math.Round(
            input.UnitPrice,
            precision.SalesUnitPriceDecimals,
            MidpointRounding.AwayFromZero
        );
        var discountError = SalesLineCommercialRules.ManualDiscountError(
            label,
            input.DiscountPct,
            context.SalesPos
        );
        if (discountError is not null)
            return new(null, null, discountError);

        context.PricingByItemId.TryGetValue(item.Id, out var price);
        if (price is not null)
        {
            var floorError = SalesLineCommercialRules.PriceFloorError(
                label,
                unitPrice,
                price.UnitPrice,
                factor,
                item.SaleConfig.MaxDiscountPercent
            );
            if (floorError is not null)
                return new(null, null, floorError);
        }

        var vatCode = item.TaxConfig.SaleVatCode;
        if (string.IsNullOrWhiteSpace(vatCode))
            return new(
                null,
                null,
                $"Línea '{label}': código IVA obligatorio. Seleccione un producto con tarifa IVA."
            );
        var (iceCode, irbpnrCode) = SalesItemSpecialTaxCodes.Resolve(
            item,
            context.CompanyTaxCategories
        );
        var request = new SalesOrderTaxRequest(
            tenant.TenantId,
            item.Id,
            label,
            input.Quantity,
            unitPrice,
            input.DiscountPct,
            vatCode,
            iceCode,
            irbpnrCode,
            packaging,
            factor,
            precision.QuantityDecimals
        );
        var warehouseName = context.RequireWarehouse
            ? await WarehouseNameAsync(input.WarehouseId, context, ct)
            : null;
        var listPrice = price is null
            ? (decimal?)null
            : Math.Round(
                price.BasePrice * factor,
                precision.SalesUnitPriceDecimals,
                MidpointRounding.AwayFromZero
            );
        return new(
            request,
            amounts => new SalesOrderLineData(
                input.Id,
                item.Id,
                item.Code.SKU,
                item.Code.Description,
                label,
                input.WarehouseId,
                warehouseName,
                packaging.PackagingLevelId,
                packaging.UomCode,
                packaging.BaseUomCode,
                factor,
                input.Quantity,
                unitPrice,
                input.DiscountPct,
                vatCode,
                amounts,
                listPrice,
                price?.PriceListId,
                price?.PriceListName,
                input.Notes,
                precision.QuantityDecimals
            ),
            null
        );
    }

    private async Task<Item?> LoadItemAsync(Guid itemId, Context context, CancellationToken ct)
    {
        if (context.Items.TryGetValue(itemId, out var cached))
            return cached;
        var item = await items.GetByIdAsync(itemId, tenant.TenantId, ct);
        if (item is null || item.CompanyId != company.CompanyId)
            return null;
        context.Items[itemId] = item;
        return item;
    }

    private async Task<string?> WarehouseNameAsync(
        Guid? warehouseId,
        Context context,
        CancellationToken ct
    )
    {
        if (warehouseId is not { } id)
            return null;
        if (!context.WarehouseNames.TryGetValue(id, out var name))
        {
            name = (await warehouses.GetByIdAsync(tenant.TenantId, id, ct))?.Name;
            context.WarehouseNames[id] = name;
        }
        return name;
    }
}
