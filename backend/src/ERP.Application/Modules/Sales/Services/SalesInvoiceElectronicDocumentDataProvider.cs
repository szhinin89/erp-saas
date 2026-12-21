using System.Globalization;
using ERP.Application.Common;
using ERP.Application.Common.Services;
using ERP.Application.Modules.ElectronicDocuments.DTOs;
using ERP.Application.Modules.ElectronicDocuments.Services;
using ERP.Domain.Configuration.Interfaces;
using ERP.Domain.Modules.Company.Entities;
using ERP.Domain.Modules.Company.Enums;
using ERP.Domain.Modules.Company.Interfaces;
using ERP.Domain.Modules.ElectronicDocuments.Enums;
using ERP.Domain.Modules.Purchases;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Sales.Entities;
using ERP.Domain.Modules.Sales.Enums;
using ERP.Domain.Modules.Sales.Interfaces;

namespace ERP.Application.Modules.Sales.Services;

/// <summary>
/// Primer proveedor real de <see cref="IElectronicDocumentDataProvider"/> — traduce una
/// <see cref="SalesInvoice"/> autorizada al modelo común <see cref="ElectronicDocumentData"/>.
///
/// Toda la información proviene de su fuente única: la factura y sus líneas/pagos (Sales),
/// el establecimiento/punto de emisión de la factura y el establecimiento matriz (Company),
/// y el ambiente/tipo de emisión SRI configurado para la empresa (SriSettings). Nada se
/// recalcula ni se inventa: los totales, bases imponibles e impuestos ya vienen calculados
/// por el propio agregado <see cref="SalesInvoice"/>/<see cref="SalesInvoiceDetail"/>, y el
/// secuencial se extrae del <see cref="SalesInvoice.InvoiceNumber"/> ya asignado — nunca se
/// vuelve a capturar mediante <c>IDocumentSequenceRepository</c>.
/// </summary>
public sealed class SalesInvoiceElectronicDocumentDataProvider : IElectronicDocumentDataProvider
{
    private readonly ISalesInvoiceRepository _invoiceRepository;
    private readonly IEmissionPointRepository _emissionPointRepository;
    private readonly IEstablishmentRepository _establishmentRepository;
    private readonly ICompanyRepository _companyRepository;
    private readonly ISriSettingsRepository _sriSettingsRepository;
    private readonly ISriDocTypeCatalogResolver _docTypeCatalogResolver;
    private readonly IPaymentMethodRepository _paymentMethodRepository;

    public SalesInvoiceElectronicDocumentDataProvider(
        ISalesInvoiceRepository invoiceRepository,
        IEmissionPointRepository emissionPointRepository,
        IEstablishmentRepository establishmentRepository,
        ICompanyRepository companyRepository,
        ISriSettingsRepository sriSettingsRepository,
        ISriDocTypeCatalogResolver docTypeCatalogResolver,
        IPaymentMethodRepository paymentMethodRepository
    )
    {
        _invoiceRepository = invoiceRepository;
        _emissionPointRepository = emissionPointRepository;
        _establishmentRepository = establishmentRepository;
        _companyRepository = companyRepository;
        _sriSettingsRepository = sriSettingsRepository;
        _docTypeCatalogResolver = docTypeCatalogResolver;
        _paymentMethodRepository = paymentMethodRepository;
    }

    public ElectronicDocumentType DocumentType => ElectronicDocumentType.Invoice;

    public async Task<Result<ElectronicDocumentData>> GetDataAsync(
        ElectronicDocumentSourceReference reference,
        CancellationToken ct = default
    )
    {
        var invoice = await _invoiceRepository.GetByIdAsync(
            reference.TenantId,
            reference.SourceEntityId,
            ct
        );
        if (invoice is null)
            return Result<ElectronicDocumentData>.NotFound("La factura de venta no existe.");

        var errors = new List<string>();

        if (invoice.Status != SalesInvoiceStatus.Authorized)
            errors.Add("La factura debe estar autorizada para emitirse electrónicamente.");

        if (invoice.EmissionType != EmissionType.Electronic)
            errors.Add("La factura no está configurada como emisión electrónica.");

        if (string.IsNullOrWhiteSpace(invoice.SriPaymentMethodCode))
            errors.Add("La factura no tiene una forma de pago SRI asignada.");

        // B04: una factura cubierta por completo con anticipos no tiene cobros reales.
        if (invoice.Payments.Count == 0 && invoice.AdvanceApplications.Count == 0)
            errors.Add("La factura no tiene formas de cobro registradas.");

        // SALES-PAYMENT-METHOD-SRI-MAPPING-SSOT-01: cada línea de cobro deriva su propio formaPago
        // SRI desde el mapeo configurado en PaymentMethod.SriPaymentMethodCode (fuente única) — el
        // header invoice.SriPaymentMethodCode (default de empresa) es solo el fallback cuando la
        // forma de cobro usada no tiene mapeo propio. Nunca se fuerza el mismo código a todas las
        // líneas como antes: eso emitía un XML con formaPago inconsistente con el cobro real.
        var paymentMethodsById = new Dictionary<Guid, PaymentMethod>();
        var resolvedPaymentSriCodes = new Dictionary<Guid, string>();
        if (invoice.Payments.Count > 0)
        {
            var paymentMethods = await _paymentMethodRepository.ListAsync(
                reference.TenantId,
                onlyActive: false,
                ct
            );
            paymentMethodsById = paymentMethods.ToDictionary(pm => pm.Id);

            foreach (var payment in invoice.Payments)
            {
                var sriCode = paymentMethodsById.TryGetValue(
                    payment.PaymentMethodId,
                    out var paymentMethod
                )
                    ? paymentMethod.SriPaymentMethodCode
                    : null;
                sriCode ??= invoice.SriPaymentMethodCode;

                if (string.IsNullOrWhiteSpace(sriCode))
                    errors.Add(
                        $"La forma de cobro '{payment.PaymentMethodName}' no tiene una forma de pago SRI mapeada ni existe un default de empresa configurado."
                    );
                else
                    resolvedPaymentSriCodes[payment.Id] = sriCode;
            }
        }

        foreach (var line in invoice.Lines)
        {
            if (string.IsNullOrWhiteSpace(line.SnapshotSku))
                errors.Add($"La línea '{line.Description}' no tiene código de producto (SKU).");
        }

        EmissionPoint? emissionPoint = null;
        if (invoice.EmissionPointId is { } emissionPointId)
        {
            emissionPoint = await _emissionPointRepository.GetByIdAsync(
                emissionPointId,
                reference.TenantId,
                ct
            );
            if (emissionPoint is null)
                errors.Add("El punto de emisión de la factura ya no existe o está inactivo.");
        }
        else
        {
            errors.Add("La factura no tiene un punto de emisión asignado.");
        }

        var company = await _companyRepository.GetByIdForTenantAsync(
            reference.CompanyId,
            reference.TenantId,
            ct
        );
        if (company is null)
            errors.Add("La empresa emisora no existe.");

        var mainEstablishment = await _establishmentRepository.GetMainByCompanyAsync(
            reference.TenantId,
            reference.CompanyId,
            ct
        );
        if (mainEstablishment is null)
            errors.Add("La empresa no tiene un establecimiento matriz configurado.");

        var sriSettings = await _sriSettingsRepository.GetByCompanyIdAsync(reference.CompanyId, ct);
        if (sriSettings is null)
            errors.Add(
                "La empresa no tiene configuración SRI (ambiente / tipo de emisión) definida."
            );

        // Única fuente de verdad del código de tipo de comprobante: el catálogo sri_doc_types.
        // Nunca se asume que invoice.DocTypeCode ("01" por defecto) sigue vigente sin validarlo.
        if (!await _docTypeCatalogResolver.IsActiveElectronicDocTypeAsync(invoice.DocTypeCode, ct))
            errors.Add(
                $"El tipo de comprobante SRI '{invoice.DocTypeCode}' no está activo o habilitado para emisión electrónica en el catálogo."
            );

        if (errors.Count > 0)
            return Result<ElectronicDocumentData>.ValidationFailure(string.Join(" ", errors));

        // ADR-053 — importes declarados: proyección de las líneas exactas persistidas; el resumen y
        // los totales cuadran por construcción (SalesElectronicDocumentProjection).
        SalesElectronicDocumentProjection.Projection projection;
        try
        {
            var declared = invoice.FiscalDocument();
            projection = SalesElectronicDocumentProjection.Project(
                invoice
                    .Lines.Select(line => new SalesElectronicDocumentProjection.DocumentLine(
                        line.SnapshotSku!,
                        line.Description,
                        line.Quantity,
                        line.UnitPrice,
                        invoice.FiscalLineNumber(line),
                        line.UomCode,
                        line.BaseUomCode,
                        line.ConversionFactor
                    ))
                    .ToList(),
                declared,
                invoice.TotalWithoutTaxes,
                invoice.TotalDiscount,
                invoice.GrandTotal,
                invoice.CurrencyCode
            );
        }
        catch (DomainRuleViolationException ex)
        {
            return Result<ElectronicDocumentData>.FromDomainRule(ex);
        }

        var paymentProjection = SalesElectronicPaymentProjection.Project(invoice, paymentMethodsById, resolvedPaymentSriCodes);
        if (!paymentProjection.IsSuccess)
            return Result<ElectronicDocumentData>.ValidationFailure(paymentProjection.Error!);

        var data = new ElectronicDocumentData(
            Emission: new ElectronicDocumentEmissionContext(
                Environment: sriSettings!.Environment.ToString(CultureInfo.InvariantCulture),
                EmissionType: sriSettings.EmissionType.ToString(CultureInfo.InvariantCulture),
                DocTypeCode: invoice.DocTypeCode,
                Establishment: emissionPoint!.Establishment.Code,
                EstablishmentAddress: emissionPoint.Establishment.Address,
                EmissionPoint: emissionPoint.Code,
                Sequential: ExtractSequential(invoice.InvoiceNumber),
                IssueDate: invoice.IssueDate
            ),
            Issuer: ElectronicDocumentIssuerProjection.From(
                company!,
                mainEstablishment!.Address,
                invoice.IssueDate
            ),
            Counterparty: new ElectronicDocumentCounterpartyData(
                IdentificationType: invoice.Customer.IdentificationType,
                IdentificationNumber: invoice.Customer.TaxId,
                LegalName: invoice.Customer.Name,
                Address: invoice.Customer.Address,
                Email: invoice.Customer.Email
            ),
            Details: projection.Details,
            TaxSummary: projection.TaxSummary,
            Totals: projection.Totals,
            Payments: paymentProjection.Value!,
            AdditionalInfo: string.IsNullOrWhiteSpace(invoice.Notes)
                ? []
                : [new ElectronicDocumentAdditionalField("Observación", invoice.Notes)]
        );

        return Result<ElectronicDocumentData>.Success(data);
    }

    /// <summary>
    /// El secuencial ya fue capturado y congelado en <see cref="SalesInvoice.InvoiceNumber"/>
    /// (formato "EST-PTO-SECUENCIAL", ver AuthorizeSalesUseCases) — se extrae, nunca se vuelve
    /// a solicitar a <c>IDocumentSequenceRepository</c> (eso emitiría un número nuevo).
    /// </summary>
    private static string ExtractSequential(string invoiceNumber) => invoiceNumber.Split('-')[^1];
}
