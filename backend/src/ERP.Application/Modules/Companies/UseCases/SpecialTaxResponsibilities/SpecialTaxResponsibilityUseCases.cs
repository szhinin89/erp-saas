using ERP.Application.Common;
using ERP.Domain.Configuration.Enums;
using ERP.Domain.Configuration.Interfaces;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Company.Interfaces;
using ERP.Domain.Modules.Purchases;
using FluentValidation;
using MediatR;

namespace ERP.Application.Modules.Companies.UseCases.SpecialTaxResponsibilities;

/// <summary>
/// ADR-032 / ADR-053 §18 — responsabilidad de la empresa activa de aplicar un impuesto especial en
/// sus propias ventas (fuente única <c>CompanySpecialTaxResponsibility</c>).
/// </summary>
/// <param name="SriTaxCategoryCode">Código SRI del impuesto: "3" ICE, "5" IRBPNR.</param>
/// <param name="Name">Nombre del impuesto.</param>
/// <param name="IsResponsibleOnSales">
/// La empresa es sujeto pasivo de este impuesto al vender (p. ej. fabricante o importador). Por defecto
/// no lo es: la venta solo aplica el impuesto configurado en el producto cuando esto es verdadero.
/// </param>
public sealed record CompanySpecialTaxResponsibilityDto(string SriTaxCategoryCode, string Name, bool IsResponsibleOnSales);

/// <param name="SriTaxCategoryCode">Código SRI del impuesto: "3" ICE, "5" IRBPNR.</param>
/// <param name="IsResponsibleOnSales">Nueva responsabilidad de la empresa para ese impuesto.</param>
public sealed record CompanySpecialTaxResponsibilityInput(string SriTaxCategoryCode, bool IsResponsibleOnSales);

/// <summary>Responsabilidades de ICE e IRBPNR de la empresa activa (sin fila = no responsable).</summary>
public sealed record GetCompanySpecialTaxResponsibilitiesQuery
    : IRequest<Result<IReadOnlyList<CompanySpecialTaxResponsibilityDto>>>,
        IRequiresCompanyContext;

/// <summary>
/// Fija la responsabilidad de la empresa activa para los impuestos indicados. Cada cambio real queda
/// en el registro oficial de cambios de configuración; afecta solo a las operaciones nuevas (los
/// documentos emitidos conservan sus impuestos).
/// </summary>
/// <param name="Responsibilities">Impuestos a configurar (ICE y/o IRBPNR), sin repetir.</param>
public sealed record UpdateCompanySpecialTaxResponsibilitiesCommand(
    IReadOnlyList<CompanySpecialTaxResponsibilityInput> Responsibilities
) : IRequest<Result<IReadOnlyList<CompanySpecialTaxResponsibilityDto>>>, IRequiresCompanyContext;

internal static class SpecialTaxCategories
{
    /// <summary>Impuestos especiales que una empresa puede aplicar en ventas (ADR-032).</summary>
    public static readonly (string Code, string Name)[] All =
    [
        (SriTaxCategoryCodes.Ice, "ICE"),
        (SriTaxCategoryCodes.Irbpnr, "IRBPNR"),
    ];

    public static IReadOnlyList<CompanySpecialTaxResponsibilityDto> ToDtos(
        IReadOnlyList<CompanySpecialTaxResponsibility> rows
    ) =>
        All.Select(c => new CompanySpecialTaxResponsibilityDto(
                c.Code,
                c.Name,
                rows.FirstOrDefault(r => r.SriTaxCategoryCode == c.Code)?.AppliesOnSales ?? false
            ))
            .ToList();
}

public sealed class UpdateCompanySpecialTaxResponsibilitiesValidator
    : AbstractValidator<UpdateCompanySpecialTaxResponsibilitiesCommand>
{
    public UpdateCompanySpecialTaxResponsibilitiesValidator()
    {
        RuleFor(x => x.Responsibilities)
            .NotEmpty()
            .WithMessage("Indique al menos un impuesto especial.")
            .Must(list => list.Select(r => r.SriTaxCategoryCode).Distinct().Count() == list.Count)
            .WithMessage("Un impuesto especial no puede repetirse.");
        RuleForEach(x => x.Responsibilities)
            .Must(r => SpecialTaxCategories.All.Any(c => c.Code == r.SriTaxCategoryCode))
            .WithMessage("Solo se puede configurar la responsabilidad de ICE (3) o IRBPNR (5).");
    }
}

public sealed class GetCompanySpecialTaxResponsibilitiesHandler(
    ICompanySpecialTaxResponsibilityRepository repository,
    ICurrentTenant tenant,
    ICurrentCompany company
) : IRequestHandler<GetCompanySpecialTaxResponsibilitiesQuery, Result<IReadOnlyList<CompanySpecialTaxResponsibilityDto>>>
{
    public async Task<Result<IReadOnlyList<CompanySpecialTaxResponsibilityDto>>> Handle(
        GetCompanySpecialTaxResponsibilitiesQuery request,
        CancellationToken ct
    ) =>
        Result<IReadOnlyList<CompanySpecialTaxResponsibilityDto>>.Success(
            SpecialTaxCategories.ToDtos(await repository.GetByCompanyAsync(company.CompanyId, tenant.TenantId, ct))
        );
}

public sealed class UpdateCompanySpecialTaxResponsibilitiesHandler(
    ICompanySpecialTaxResponsibilityRepository repository,
    IConfigurationChangeLogger changeLogger,
    ICurrentTenant tenant,
    ICurrentCompany company,
    ICurrentUser user
) : IRequestHandler<UpdateCompanySpecialTaxResponsibilitiesCommand, Result<IReadOnlyList<CompanySpecialTaxResponsibilityDto>>>
{
    public async Task<Result<IReadOnlyList<CompanySpecialTaxResponsibilityDto>>> Handle(
        UpdateCompanySpecialTaxResponsibilitiesCommand command,
        CancellationToken ct
    )
    {
        var rows = (await repository.GetByCompanyAsync(company.CompanyId, tenant.TenantId, ct)).ToList();
        foreach (var input in command.Responsibilities)
        {
            var row = rows.FirstOrDefault(r => r.SriTaxCategoryCode == input.SriTaxCategoryCode);
            var previous = row?.AppliesOnSales ?? false;
            if (previous == input.IsResponsibleOnSales)
                continue;
            if (row is null)
            {
                // Solo una decisión explícita crea la fila: nunca se habilita por defecto.
                row = CompanySpecialTaxResponsibility.Create(
                    company.CompanyId, tenant.TenantId, input.SriTaxCategoryCode, input.IsResponsibleOnSales, user.UserId);
                repository.Add(row);
                rows.Add(row);
            }
            else
                row.SetResponsibility(input.IsResponsibleOnSales, user.UserId);

            await changeLogger.LogAsync(
                new ConfigurationChangeLogEntry(
                    TenantId: tenant.TenantId,
                    CompanyId: company.CompanyId,
                    Scope: OrgScope.Company,
                    ScopeId: company.CompanyId,
                    Key: null,
                    EntityType: nameof(CompanySpecialTaxResponsibility),
                    EntityId: row.Id,
                    FieldName: $"{nameof(CompanySpecialTaxResponsibility.IsResponsibleOnSales)}:{SpecialTaxCategories.All.First(c => c.Code == input.SriTaxCategoryCode).Name}",
                    OldValue: previous ? "true" : "false",
                    NewValue: input.IsResponsibleOnSales ? "true" : "false",
                    ValueType: ConfigurationChangeValueType.Bool,
                    ChangedBy: user.UserId,
                    Source: ConfigurationChangeSource.AdminUI
                ),
                ct
            );
        }
        await repository.SaveChangesAsync(ct);
        return Result<IReadOnlyList<CompanySpecialTaxResponsibilityDto>>.Success(SpecialTaxCategories.ToDtos(rows));
    }
}
