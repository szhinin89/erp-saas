using ERP.Application.Common;
using ERP.Application.Common.Services;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Sales.DTOs;
using ERP.Application.Modules.Sales.Services;
using ERP.Domain.Configuration.Interfaces;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.Interfaces;
using MediatR;

namespace ERP.Application.Modules.Sales.UseCases;

public sealed record ApplySalesDiscountCommand(Guid InvoiceId, decimal DiscountPct)
    : IRequest<Result<SalesInvoiceDto>>,
        IBranchScopedRequest;

public sealed class ApplySalesDiscountHandler
    : IRequestHandler<ApplySalesDiscountCommand, Result<SalesInvoiceDto>>
{
    private readonly ISalesInvoiceRepository _repo;
    private readonly ICurrentTenant _t;
    private readonly ICurrentBranch _b;
    private readonly ICurrentUser _u;
    private readonly IOperationalPreferencesResolver _preferences;
    private readonly ICompanyPrecisionPolicyProvider _precision;
    private readonly ISriTaxResolver _tax;

    public ApplySalesDiscountHandler(
        ISalesInvoiceRepository repo,
        ICurrentTenant t,
        ICurrentBranch b,
        ICurrentUser u,
        IOperationalPreferencesResolver preferences,
        ICompanyPrecisionPolicyProvider precision,
        ISriTaxResolver tax
    )
    {
        _repo = repo;
        _t = t;
        _b = b;
        _u = u;
        _preferences = preferences;
        _precision = precision;
        _tax = tax;
    }

    public async Task<Result<SalesInvoiceDto>> Handle(
        ApplySalesDiscountCommand cmd,
        CancellationToken ct
    )
    {
        var inv = await _repo.GetByIdAsync(_t.TenantId, cmd.InvoiceId, ct);
        if (inv is null || inv.BranchId != _b.BranchId)
            return Result<SalesInvoiceDto>.NotFound("Factura no encontrada.");

        // SALES-OPERATIONAL-PRECISION-01: el porcentaje global respeta PercentageDecimals de la
        // política de la empresa (misma regla que el descuento de línea) — se rechaza, no se redondea.
        var precision = await _precision.GetEffectiveAsync(ct);
        var percentageDecimals = precision.PercentageDecimals;
        var scaleError = SalesLineCommercialRules.PercentageScaleError(
            null,
            cmd.DiscountPct,
            percentageDecimals
        );
        if (scaleError is not null)
            return Result<SalesInvoiceDto>.ValidationFailure(scaleError);

        // CONFIG-DYNAMIC-OPERATIONS-01 (sales.pos.allow_manual_discount / max_discount_percent):
        // este endpoint es la acción explícita de "aplicar descuento manual" del cajero — punto de
        // enforcement principal, distinto de descuentos ya resueltos por pricing automático.
        var preferences = await _preferences.ResolveAsync(ct);
        if (!preferences.SalesPos.AllowManualDiscount && cmd.DiscountPct != 0m)
        {
            return Result<SalesInvoiceDto>.ValidationFailure(
                "Esta empresa no permite aplicar descuentos manuales."
            );
        }

        if (
            preferences.SalesPos.MaxDiscountPercent > 0m
            && cmd.DiscountPct > preferences.SalesPos.MaxDiscountPercent
        )
        {
            return Result<SalesInvoiceDto>.ValidationFailure(
                $"El descuento máximo permitido es {preferences.SalesPos.MaxDiscountPercent}%."
            );
        }

        // ADR-053: todo recálculo del borrador parte de la configuración tributaria vigente del
        // catálogo (misma resolución que el borrador y la emisión). Un documento que ya no es
        // borrador no se toca: ApplyGlobalDiscount lo rechaza con su regla de dominio.
        if (inv.Status == SalesInvoiceStatus.Draft)
        {
            foreach (var line in inv.Lines)
            {
                var taxError = await SalesLineTaxResolver.ResolveTaxesAsync(
                    line,
                    _tax,
                    line.IrbpnrCode,
                    ct
                );
                if (taxError is not null)
                    return Result<SalesInvoiceDto>.ValidationFailure(taxError);
            }
        }

        inv.ApplyGlobalDiscount(cmd.DiscountPct, SalesFiscalScale.From(precision), _u.UserId);

        await _repo.SaveChangesAsync(ct);
        return Result<SalesInvoiceDto>.Success(SalesMapper.ToDto(inv));
    }
}
