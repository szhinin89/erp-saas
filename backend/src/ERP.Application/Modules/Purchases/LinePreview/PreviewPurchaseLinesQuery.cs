using ERP.Application.Common;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Purchases.Services;
using ERP.Application.Modules.Purchases.UseCases;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Items.Interfaces;
using ERP.Domain.Modules.Purchases;
using ERP.Domain.Modules.Purchases.PurchaseReception.Interfaces;
using FluentValidation;
using MediatR;

namespace ERP.Application.Modules.Purchases.LinePreview;

/// <summary>
/// ADR-053 §21 — vista previa de las líneas del formulario de compra (sin guardar ni producir efectos):
/// aplica la acción de cada línea y devuelve lo que se registrará en unidad base y cómo se guardará.
/// </summary>
public sealed record PreviewPurchaseLinesQuery(IReadOnlyList<PurchaseLinePreviewInput> Lines)
    : IRequest<Result<IReadOnlyList<PurchaseLinePreviewResultDto>>>,
        ICompanyScopedRequest;

public sealed class PreviewPurchaseLinesValidator : AbstractValidator<PreviewPurchaseLinesQuery>
{
    public const int MaxLines = 500;

    public PreviewPurchaseLinesValidator()
    {
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Debe incluir al menos una línea.");
        RuleFor(x => x.Lines.Count)
            .LessThanOrEqualTo(MaxLines)
            .WithMessage($"Se admiten hasta {MaxLines} líneas.");
        RuleForEach(x => x.Lines)
            .ChildRules(line =>
            {
                line.RuleFor(l => l.Key).NotEmpty();
                line.RuleFor(l => l.Quantity).GreaterThanOrEqualTo(0);
                line.RuleFor(l => l.UnitPrice).GreaterThanOrEqualTo(0);
                line.RuleFor(l => l.DiscountPct).InclusiveBetween(0, 100);
                line.RuleFor(l => l.FreightAllocated).GreaterThanOrEqualTo(0);
                line.RuleFor(l => l.OtherCostsAllocated).GreaterThanOrEqualTo(0);
                line.RuleFor(l => l.AllocatedIceAmount).GreaterThanOrEqualTo(0);
                line.RuleFor(l => l.AllocatedIrbpnrAmount).GreaterThanOrEqualTo(0);
            });
    }
}

public sealed class PreviewPurchaseLinesHandler(
    IItemRepository items,
    ICompanyPrecisionPolicyProvider precisionPolicy,
    ICurrentTenant tenant,
    ICurrentCompany company,
    ISriTaxResolver tax,
    IPurchaseReceptionDocumentRepository receptions
) : IRequestHandler<PreviewPurchaseLinesQuery, Result<IReadOnlyList<PurchaseLinePreviewResultDto>>>
{
    public async Task<Result<IReadOnlyList<PurchaseLinePreviewResultDto>>> Handle(
        PreviewPurchaseLinesQuery query,
        CancellationToken ct
    )
    {
        var precision = await precisionPolicy.GetEffectiveAsync(ct);
        var loaded = new Dictionary<Guid, Item?>();
        var results = new List<PurchaseLinePreviewResultDto>(query.Lines.Count);
        foreach (var line in query.Lines)
        {
            Item? item = null;
            if (line.ItemId is { } itemId)
            {
                if (!loaded.TryGetValue(itemId, out item))
                {
                    item = await items.GetByIdAsync(itemId, tenant.TenantId, ct);
                    loaded[itemId] = item = item?.CompanyId == company.CompanyId ? item : null;
                }
                if (item is null)
                {
                    results.Add(new(line.Key, null, "El producto de la línea no existe."));
                    continue;
                }
            }

            var fiscal = await ResolveFiscalSourceAsync(line, item, ct);
            if (fiscal.Error is not null)
            {
                results.Add(new(line.Key, null, fiscal.Error));
                continue;
            }

            results.Add(
                PurchaseLinePackagingCalculator.Calculate(
                    line,
                    new PurchaseLinePackagingContext(
                        levelId => levelId is not { } id
                            ? 1m
                            : item?.PackagingLevels.FirstOrDefault(p => p.Id == id)?.BaseQuantity,
                        item?.PackagingLevels.FirstOrDefault(p => p.IsBaseUnit && p.BaseQuantity == 1m)?.Id,
                        precision.QuantityDecimals,
                        precision.PurchaseUnitPriceDecimals,
                        precision.UnitCostDecimals,
                        item?.ParticipatesInInventory == true,
                        fiscal.IcePercentage,
                        fiscal.Document
                    )
                )
            );
        }
        return Result<IReadOnlyList<PurchaseLinePreviewResultDto>>.Success(results);
    }

    private sealed record FiscalSource(decimal? IcePercentage, PurchaseLineXmlDocument? Document, string? Error);

    /// <summary>
    /// ADR-054 — origen fiscal de la línea con las mismas fuentes y validaciones del guardado del
    /// borrador: la línea del XML de Recepción (impuestos capturados validados contra el catálogo SRI) o,
    /// sin impuestos capturados, el ICE manual con su validación oficial. Un impuesto inválido no se omite:
    /// la vista previa de la línea se rechaza con el mismo mensaje que el guardado.
    /// </summary>
    private async Task<FiscalSource> ResolveFiscalSourceAsync(
        PurchaseLinePreviewInput line,
        Item? item,
        CancellationToken ct
    )
    {
        if (line.AllocatedSubtotal is not null)
            return new(null, null, null);

        PurchaseLineXmlDocument? document = null;
        if (line.PurchaseReceptionLineId is { } receptionLineId)
        {
            var reception = await receptions.GetByLineIdAsync(tenant.TenantId, receptionLineId, ct);
            var original = reception?.CompanyId == company.CompanyId
                ? reception.Lines.FirstOrDefault(l => l.Id == receptionLineId)
                : null;
            if (original is not null)
            {
                PurchaseLineXmlTaxes? taxes = null;
                if (original.Taxes.Count > 0)
                {
                    foreach (var t in original.Taxes)
                        if (ReceptionTaxHelper.LabelOf(t.TaxCode) is { } label
                            && await ReceptionTaxHelper.CatalogEntryAsync(t, tax, ct) is null)
                            return new(null, null, ReceptionTaxHelper.MissingCatalogMessage(label, t.TaxRateCode));
                    taxes = new(
                        original.Taxes.FirstOrDefault(t => t.TaxCode == SriTaxCategoryCodes.Vat)?.TaxableBase,
                        original.Taxes.Where(t => t.TaxCode == SriTaxCategoryCodes.Ice).Sum(t => t.TaxAmount),
                        original.Taxes.Where(t => t.TaxCode == SriTaxCategoryCodes.Irbpnr).Sum(t => t.TaxAmount)
                    );
                }
                document = new(original.Quantity, original.UnitPrice, original.DiscountPct, original.Discount, taxes);
                if (taxes is not null)
                    return new(null, document, null);
            }
        }

        if (string.IsNullOrWhiteSpace(line.IceCode))
            return new(null, document, null);
        var ice = await PurchaseTaxHelper.ResolveManualIceAsync(line.IceCode, item?.Code.ShortName ?? "", tax, ct);
        return ice.Error is not null
            ? new(null, null, ice.Error)
            : new(ice.Entry!.Percentage, document, null);
    }
}
