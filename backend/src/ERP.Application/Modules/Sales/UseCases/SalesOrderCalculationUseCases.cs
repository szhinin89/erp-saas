using ERP.Application.Common;
using ERP.Application.Common.Services;
using ERP.Application.MasterData.Services;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Pricing.Services;
using ERP.Application.Modules.Sales.DTOs;
using ERP.Application.Modules.Sales.Services;
using ERP.Domain.Configuration.Interfaces;
using ERP.Domain.MasterData.Interfaces;
using ERP.Domain.Modules.Company.Interfaces;
using ERP.Domain.Modules.Inventory.Interfaces;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Sales.Entities;
using FluentValidation;
using MediatR;

namespace ERP.Application.Modules.Sales.UseCases;

/// <summary>
/// Calcula importes e impuestos de las líneas de un pedido sin guardar nada ni consumir numeración,
/// con las mismas reglas del guardado. La bodega no interviene en el cálculo.
/// </summary>
/// <param name="CustomerId">Cliente para resolver su lista de precios; opcional.</param>
/// <param name="Lines">Líneas a calcular.</param>
public sealed record CalculateSalesOrderQuery(
    Guid? CustomerId,
    IReadOnlyList<SalesOrderLineInput> Lines
) : IRequest<Result<SalesOrderCalculationDto>>, IBranchScopedRequest;

public sealed class CalculateSalesOrderValidator : AbstractValidator<CalculateSalesOrderQuery>
{
    public CalculateSalesOrderValidator()
    {
        RuleFor(x => x.Lines).NotEmpty();
        RuleForEach(x => x.Lines).SetValidator(new SalesOrderLineInputValidator());
    }
}

public sealed class CalculateSalesOrderHandler
    : IRequestHandler<CalculateSalesOrderQuery, Result<SalesOrderCalculationDto>>
{
    private readonly SalesOrderLineBuilder _builder;

    public CalculateSalesOrderHandler(
        IBusinessPartnerRepository partners,
        IBusinessPartnerRoleRepository roles,
        IPaymentTermDefaultResolver paymentTerms,
        IItemRepository items,
        IWarehouseRepository warehouses,
        IPricingResolver pricing,
        ISriTaxResolver taxes,
        IOperationalPreferencesResolver preferences,
        ICompanyPrecisionPolicyProvider precision,
        ICompanySpecialTaxResponsibilityRepository companyTaxes,
        ICurrentTenant t,
        ICurrentCompany c,
        ICurrentBranch b
    ) =>
        _builder = new(partners, roles, paymentTerms, items, warehouses, pricing, taxes,
            preferences, precision, companyTaxes, t, c, b);

    public async Task<Result<SalesOrderCalculationDto>> Handle(
        CalculateSalesOrderQuery q,
        CancellationToken ct
    )
    {
        var built = await _builder.BuildLinesAsync(q.CustomerId, q.Lines, false, ct);
        if (built.Error is not null)
            return Result<SalesOrderCalculationDto>.ValidationFailure(built.Error);

        var amounts = built.Lines!.Select(l => l.Amounts).ToList();
        return Result<SalesOrderCalculationDto>.Success(
            new SalesOrderCalculationDto(
                SalesOrderTotals.DeclaredLines(amounts)
                    .Select(a => new SalesOrderCalculatedLineDto(
                        a.DiscountAmount,
                        a.TaxableBase,
                        a.TaxInclusiveTotal,
                        a.Taxes
                    ))
                    .ToList(),
                SalesOrderTotals.From(amounts)
            )
        );
    }
}
