using ERP.Domain.MasterData.Entities;
using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.SriCatalogs.Entities;
using ERP.Domain.Modules.SriCatalogs.Enums;

namespace ERP.Domain.Modules.SriCatalogs.Interfaces;

/// <summary>
/// Lecturas de catálogos globales de solo lectura (schema <c>global</c>, sin tenant/company scope)
/// consumidos por <c>CatalogController</c>. Sigue el mismo patrón de <see cref="SriUom"/> et al.:
/// tablas sin <c>TenantId</c>/<c>CompanyId</c>, PK=Code (o Id para algunos catálogos), seed vía HasData.
/// </summary>
public interface ISriCatalogLookupRepository
{
    Task<IReadOnlyList<SriUom>> GetActiveUomsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SriVatRate>> GetActiveVatRatesAsync(
        DateOnly asOfDate,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<SriIceRate>> GetActiveIceRatesAsync(
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<SriIrbpnrRate>> GetActiveIrbpnrRatesAsync(
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<SriRetentionCode>> GetActiveRetentionCodesAsync(
        string? taxType,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Lee un código de retención por Id sin filtrar por IsActive — usado por la administración de
    /// SupplierRetentionDefault (RETENTIONS-SUPPLIER-DEFAULTS-DYNAMIC-01) para mostrar también
    /// filas cuyo código quedó inactivo en catálogo después de configurarse (nunca se ocultan,
    /// el operador debe poder verlas y desactivarlas).
    /// </summary>
    Task<SriRetentionCode?> GetRetentionCodeByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<SriTaxSupport>> GetActiveTaxSupportCodesAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>Existe y está activo en global.sri_tax_support. Usado por validación de defaults de proveedor.</summary>
    Task<bool> TaxSupportCodeExistsActiveAsync(
        string code,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<SriDocType>> GetActiveDocTypesAsync(
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<SriPaymentMethod>> GetActivePaymentMethodsAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>Existe y está activo en global.sri_payment_method. Usado por validación de defaults de proveedor.</summary>
    Task<bool> PaymentMethodCodeExistsActiveAsync(
        string code,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<SriSupplierType>> GetActiveSupplierTypesAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>Existe y está activo en global.sri_supplier_type. Usado por validación de defaults de proveedor.</summary>
    Task<bool> SupplierTypeCodeExistsActiveAsync(
        string code,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<SriTaxRegime>> GetActiveTaxRegimesAsync(
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<LegalEntityTypeCatalog>> GetLegalEntityTypesAsync(
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<BarcodeTypeDefinition>> GetActiveBarcodeTypesAsync(
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<ItemMarginStatusDefinition>> GetItemMarginStatusesAsync(
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<SriIdType>> GetSriIdTypesAsync(
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<SriIdType>> GetSriIdTypesByUsageAsync(
        IdentificationUsageType usage,
        CancellationToken cancellationToken = default
    );
}
