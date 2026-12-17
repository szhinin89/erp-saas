using ERP.Application.Access.Authorization;
using ERP.Application.Common;
using ERP.Application.Items.Commercial;
using ERP.Application.Modules.Sales.Commercial;
using ERP.Domain.Exceptions;
using ERP.Domain.Kernel.Permissions;
using ERP.Domain.Modules.Labels.ValueObjects;
namespace ERP.Application.Modules.Labels;

/// <summary>
/// Una fila solicitada: referencias comerciales y copias. <paramref name="SelectionId"/> identifica la fila
/// en avisos y errores; nunca se deduplica ni se reordena.
/// </summary>
public sealed record LabelCommercialSelection(Guid SelectionId, Guid ItemId, Guid? VariantId, Guid? PackagingLevelId, int Copies);

/// <summary>
/// Solicitud de datos comerciales para una definición ya validada. El cliente aporta solo referencias:
/// tenant, empresa, usuario, precios, barcodes y logotipo los resuelve el servidor.
/// </summary>
public sealed record LabelCommercialRequest(LabelContext Context, string DefinitionJson,
    IReadOnlyList<LabelCommercialSelection> Selections, Guid? PriceListId = null);

/// <summary>Filas listas para <see cref="LabelComposer"/>, en el orden solicitado.</summary>
public sealed record LabelCommercialData(IReadOnlyList<LabelRow> Rows, LabelLogo? Logo);

/// <summary>Logotipo autorizado de la empresa (marca oficial y almacenamiento autorizado); null si no hay.</summary>
public interface ILabelLogoSource
{
    Task<LabelLogo?> GetAsync(Guid tenantId, Guid companyId, CancellationToken ct);
}

/// <summary>Proveedor comercial de Labels para los contextos Central e Ítems.</summary>
public interface ILabelCommercialDataProvider
{
    Task<Result<LabelCommercialData>> ResolveAsync(LabelCommercialRequest request, CancellationToken ct);
}

/// <summary>
/// Autoriza y resuelve en lote solo los campos que la plantilla usa, mediante las fachadas de Ítems y Sales.
/// Cualquier fila inválida rechaza la solicitud completa, identificando todas las filas afectadas.
/// </summary>
public sealed class LabelCommercialDataProvider(
    IOperationalContext context,
    IRuntimePermissionAuthorizer authorizer,
    ILabelFontCatalog fonts,
    IItemCommercialIdentityReader items,
    ISalesPresentationPriceReader prices,
    ILabelLogoSource logos,
    ILabelBarcodeEncoder barcodes
) : ILabelCommercialDataProvider
{
    public async Task<Result<LabelCommercialData>> ResolveAsync(LabelCommercialRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ct.ThrowIfCancellationRequested();
        if (!context.IsAuthenticated || !context.HasTenant || !context.HasCompany || context.UserId == Guid.Empty)
            return Result<LabelCommercialData>.Forbidden("Seleccione una empresa operativa autorizada.");
        if (request.Context is not (LabelContext.Central or LabelContext.Items))
            return Result<LabelCommercialData>.ValidationFailure("El contexto de etiquetas no admite selección comercial directa.");
        if (Validate(request.Selections) is { } invalid)
            return Result<LabelCommercialData>.ValidationFailure(invalid);
        var fields = Required(LabelTemplateDefinition.Parse(request.DefinitionJson, fonts.Families));

        // Autorización antes de cualquier lectura comercial.
        var permissions = new List<string> { LabelsPermissions.Generate, InventoryPermissions.ItemsView };
        if (fields.Price)
            permissions.Add(PricingPermissions.View);
        foreach (var permission in permissions)
            if (!await authorizer.IsAuthorizedAsync(permission, context.UserId, context.Role, ct))
                return Result<LabelCommercialData>.Forbidden("No tiene permiso para generar etiquetas con estos datos.");

        var selections = request.Selections;
        var identities = await items.ReadAsync(
            selections.Select(s => new ItemSelectionReference(s.ItemId, s.VariantId, s.PackagingLevelId)).ToArray(),
            fields.Brand, ct);
        var quotes = fields.Price
            ? await prices.ReadAsync(
                selections.Select(s => new SalesPresentationPriceReference(s.ItemId, s.PackagingLevelId)).ToArray(),
                request.PriceListId, ct)
            : null;

        var errors = new List<string>();
        var rows = new List<LabelRow>(selections.Count);
        for (var i = 0; i < selections.Count; i++)
        {
            var identity = identities[i];
            var quote = quotes?[i];
            var rowErrors = new[]
            {
                identity.Error,
                fields.Barcode ? BarcodeError(identity.Identity) : null,
                identity.Error is null ? quote?.Error : null,
            }.OfType<string>().ToArray();
            if (rowErrors.Length > 0)
            {
                errors.Add($"Fila {i + 1}: {string.Join(" ", rowErrors)}");
                continue;
            }
            rows.Add(new(selections[i].SelectionId, selections[i].Copies, Data(identity.Identity!, quote?.Price, fields)));
        }
        if (errors.Count > 0)
            return Result<LabelCommercialData>.ValidationFailure(string.Join(Environment.NewLine, errors));

        var logo = fields.Logo ? await logos.GetAsync(context.TenantId, context.CompanyId, ct) : null;
        ct.ThrowIfCancellationRequested();
        return Result<LabelCommercialData>.Success(new(rows, logo));
    }

    /// <summary>
    /// Barcode exigido por la plantilla: ausente o incompatible con Labels V1 rechaza la fila. Tipo y
    /// contenido los decide el codificador; la geometría sigue en el compositor.
    /// </summary>
    private string? BarcodeError(ItemCommercialIdentity? identity)
    {
        if (identity is null)
            return null;
        if (identity.Barcode is not { } barcode)
            return identity.BarcodeIssue;
        try
        {
            barcodes.Validate(new LabelBarcodeData(barcode.Value, barcode.TypeCode));
            return null;
        }
        catch (DomainRuleViolationException ex)
        {
            return $"Código de barras incompatible con etiquetas: {ex.Message}";
        }
    }

    /// <summary>Límites del compositor y unicidad de la identidad, antes de consultar datos.</summary>
    private static string? Validate(IReadOnlyList<LabelCommercialSelection>? selections)
    {
        if (selections is null || selections.Count is 0 or > LabelComposer.MaxRows)
            return $"Seleccione entre 1 y {LabelComposer.MaxRows} filas de etiquetas.";
        if (selections.Any(s => s.SelectionId == Guid.Empty || s.ItemId == Guid.Empty
                || s.VariantId == Guid.Empty || s.PackagingLevelId == Guid.Empty))
            return "Cada fila requiere identificadores válidos.";
        if (selections.Select(s => s.SelectionId).Distinct().Count() != selections.Count)
            return "Cada fila requiere un identificador de selección propio.";
        if (selections.Any(s => s.Copies < 1))
            return "Cada fila requiere al menos una copia.";
        if (selections.Sum(s => (long)s.Copies) > LabelComposer.MaxCopies)
            return $"El trabajo supera el máximo de {LabelComposer.MaxCopies} etiquetas.";
        return null;
    }

    private static LabelProductData Data(ItemCommercialIdentity identity, SalesPresentationPrice? price, RequiredFields fields) => new(
        fields.Name ? identity.Name : null,
        fields.Sku ? identity.Sku : null,
        fields.Brand ? identity.Brand : null,
        fields.PresentationName ? identity.PresentationName : null,
        fields.BaseQuantity ? new ExactDecimal(identity.BaseQuantity) : null,
        // Código ISO de la moneda resuelta: el ERP no tiene catálogo oficial de símbolos.
        fields.Price ? new LabelPrice(price!.Total, price.CurrencyCode + " ") : null,
        fields.Barcode ? new LabelBarcodeData(identity.Barcode!.Value, identity.Barcode.TypeCode) : null);

    private static RequiredFields Required(LabelTemplateDefinition definition)
    {
        var elements = LabelElement.Read(definition);
        var keys = elements.OfType<LabelTextElement>().Select(e => e.Field).OfType<string>().ToHashSet(StringComparer.Ordinal);
        return new(keys.Contains("product.name"), keys.Contains("product.sku"), keys.Contains("product.brand"),
            keys.Contains("presentation.name"), keys.Contains("presentation.baseQuantity"), keys.Contains("price.final"),
            elements.OfType<LabelBarcodeElement>().Any(), elements.OfType<LabelLogoElement>().Any());
    }

    private sealed record RequiredFields(bool Name, bool Sku, bool Brand, bool PresentationName, bool BaseQuantity,
        bool Price, bool Barcode, bool Logo);
}
