using System.Globalization;
using ERP.Application.Common;
using ERP.Application.Common.Services;
using ERP.Application.Modules.Companies;
using ERP.Application.Modules.Ride.Branding;
using ERP.Application.Modules.Ride.DTOs;
using ERP.Application.Modules.Ride.Parsers;
using ERP.Application.Modules.Ride.Rendering;
using ERP.Application.Modules.Ride.Storage;
using ERP.Application.Modules.Ride.Templates;
using ERP.Domain.Modules.Company.Interfaces;
using ERP.Domain.Modules.Ride.Entities;
using ERP.Domain.Modules.Ride.Enums;
using ERP.Domain.Modules.Ride.Interfaces;
using ERP.Domain.Modules.SriCatalogs.Interfaces;

namespace ERP.Application.Modules.Ride.Services;

/// <summary>
/// Orquestador genérico del pipeline (ADR-025 §6): XML autorizado → Parser → RideModel →
/// Template → Renderer → Storage → resultado. Depende exclusivamente de interfaces — nunca
/// conoce un parser, una plantilla, un renderer ni un tipo de comprobante concretos. La ausencia
/// de un parser o plantilla registrados es un resultado esperado (<see cref="RideOutcome.Failed"/>
/// con <c>ReasonCode</c> explícito), nunca una excepción.
///
/// The template version includes company presentation scales to invalidate older PDFs.
/// Branding retains its neutral version; renderer revisions invalidate existing PDFs.
/// </summary>
public sealed class RidePipeline
{
    /// <summary>Versión de la forma de <see cref="ERP.Domain.Modules.Ride.ValueObjects.RideModel"/> — se incrementa si ese VO cambia.</summary>
    public const string RideSpecificationVersion = "1.1.0";

    private const string NeutralBrandingVersion = "unversioned";
    private const string CurrentRendererVersion = "commercial-layout-5";

    /// <summary>
    /// Versión de plantilla = escalas de precisión + huella de la metadata de autorización
    /// (<c>ElectronicDocument.AuthorizationDate</c> UTC + zona de <c>Company.Timezone</c>). Mantiene
    /// SourceXmlHash puro; como la versión ya forma parte del fingerprint único y de la ruta del PDF,
    /// un cambio de fecha/zona invalida el cache y excluye PDFs legacy generados sin fecha.
    /// </summary>
    public static string BuildTemplateVersion(
        RideLinePrecision precision,
        DateTime? authorizationDateUtc,
        TimeZoneInfo timeZone,
        IRideContentHasher contentHasher
    )
    {
        var authorizationFingerprint = contentHasher.Compute(
            $"authorization-v1|{authorizationDateUtc?.ToString("O", CultureInfo.InvariantCulture) ?? "null"}|{timeZone.Id}"
        );
        return $"{precision.TemplateVersion}-a1-{authorizationFingerprint.Value[..24]}";
    }

    /// <summary>Identidad física completa, separada de la versión de plantilla de metadata.</summary>
    public static string BuildStorageVersion(Guid companyId, string sourceXmlHash, string templateVersion,
        string brandingVersion, string rendererVersion, string specificationVersion, IRideContentHasher hasher) =>
        "fingerprint-2-" + hasher.Compute(string.Join("|", companyId.ToString("N"), sourceXmlHash,
            templateVersion, brandingVersion, rendererVersion, specificationVersion)).Value;

    private readonly IRideSourceXmlProvider _sourceXmlProvider;
    private readonly IRideXmlParserResolver _parserResolver;
    private readonly IRideTemplateResolver _templateResolver;
    private readonly IRideCacheStrategy _cacheStrategy;
    private readonly IRideContentHasher _contentHasher;
    private readonly IRideBrandingProvider _brandingProvider;
    private readonly IRideRenderer _renderer;
    private readonly IRidePdfStorageService _storageService;
    private readonly IRidePdfDocumentRepository _repository;
    private readonly ICurrentUser _currentUser;
    private readonly ICompanyPrecisionPolicyRepository _precisionPolicies;
    private readonly ICompanyRepository _companies;
    private readonly ISriCatalogLookupRepository _catalogs;

    public RidePipeline(
        IRideSourceXmlProvider sourceXmlProvider,
        IRideXmlParserResolver parserResolver,
        IRideTemplateResolver templateResolver,
        IRideCacheStrategy cacheStrategy,
        IRideContentHasher contentHasher,
        IRideBrandingProvider brandingProvider,
        IRideRenderer renderer,
        IRidePdfStorageService storageService,
        IRidePdfDocumentRepository repository,
        ICurrentUser currentUser,
        ICompanyPrecisionPolicyRepository precisionPolicies,
        ICompanyRepository companies,
        ISriCatalogLookupRepository catalogs
    )
    {
        _sourceXmlProvider = sourceXmlProvider;
        _parserResolver = parserResolver;
        _templateResolver = templateResolver;
        _cacheStrategy = cacheStrategy;
        _contentHasher = contentHasher;
        _brandingProvider = brandingProvider;
        _renderer = renderer;
        _storageService = storageService;
        _repository = repository;
        _currentUser = currentUser;
        _precisionPolicies = precisionPolicies;
        _companies = companies;
        _catalogs = catalogs;
    }

    public async Task<Result<RideGenerationResultDto>> ExecuteAsync(
        Guid tenantId,
        Guid companyId,
        string sourceModule,
        Guid sourceEntityId,
        bool forceRegenerate,
        CancellationToken ct
    )
    {
        // 1. Obtener XML autorizado.
        var sourceResult = await _sourceXmlProvider.GetAuthorizedXmlAsync(
            tenantId,
            companyId,
            sourceModule,
            sourceEntityId,
            ct
        );
        if (!sourceResult.IsSuccess)
            return Result<RideGenerationResultDto>.Failure(
                sourceResult.Error ?? "No se pudo consultar el documento electrónico de origen."
            );

        var lookup = sourceResult.Value!;
        if (lookup.Status == RideSourceXmlStatus.PendingSource)
            return Success(
                RideOutcome.PendingSource,
                storagePath: null,
                metadata: null,
                "source_xml_pending"
            );
        if (lookup.Status == RideSourceXmlStatus.NotApplicable)
            return Success(
                RideOutcome.NotApplicable,
                storagePath: null,
                metadata: null,
                "source_not_applicable"
            );

        var authorizedXml = lookup.AuthorizedXml!;
        var electronicDocumentId = lookup.ElectronicDocumentId;
        var documentType = lookup.DocumentType;

        // 2. Resolver parser (Strategy — ADR-025 §9).
        var parser = _parserResolver.Resolve(documentType);
        if (parser is null)
            return Success(
                RideOutcome.Failed,
                storagePath: null,
                metadata: null,
                "parser_not_registered"
            );

        // 3. Resolver plantilla (Strategy — ADR-025 §9).
        var selector = new RideTemplateSelector(
            tenantId,
            companyId,
            BranchId: null,
            EmissionPointId: null,
            documentType
        );
        var template = _templateResolver.Resolve(selector);
        if (template is null)
            return Success(
                RideOutcome.Failed,
                storagePath: null,
                metadata: null,
                "template_not_registered"
            );

        var policy = await _precisionPolicies.FindAsync(tenantId, companyId, ct);
        if (policy is null)
            return Result<RideGenerationResultDto>.Failure(
                "La empresa no tiene configuracion de precision."
            );
        var precision = new RideLinePrecision(
            policy.QuantityDecimals,
            policy.SalesUnitPriceDecimals
        );
        var company = await _companies.GetByIdForTenantAsync(companyId, tenantId, ct);
        if (company is null)
            return Result<RideGenerationResultDto>.NotFound("La empresa del RIDE no existe.");

        var timeZone = CompanyTimeZone.Resolve(company.Timezone);
        var authorizationDate = lookup.AuthorizationDateUtc is DateTime utc
            ? CompanyTimeZone.ToLocal(utc, timeZone)
            : (DateTime?)null;
        var templateVersion = BuildTemplateVersion(
            precision,
            lookup.AuthorizationDateUtc,
            timeZone,
            _contentHasher
        );

        // 4. Consultar estrategia de cache — huella completa (ADR-025 §14).
        var sourceXmlHash = _contentHasher.Compute(authorizedXml);
        var templateId = documentType.ToString();

        var cacheResult = await _cacheStrategy.TryGetCachedAsync(
            tenantId,
            electronicDocumentId,
            sourceXmlHash,
            templateId,
            templateVersion,
            NeutralBrandingVersion,
            CurrentRendererVersion,
            RideSpecificationVersion,
            ct
        );
        if (!cacheResult.IsSuccess)
            return Result<RideGenerationResultDto>.Failure(
                cacheResult.Error ?? "No se pudo consultar el cache de RIDE."
            );

        if (!forceRegenerate && cacheResult.Value is { } cachedMetadata)
        {
            var cachedDocument = await _repository.GetByFingerprintAsync(
                tenantId,
                electronicDocumentId,
                sourceXmlHash,
                templateVersion,
                NeutralBrandingVersion,
                CurrentRendererVersion,
                RideSpecificationVersion,
                ct
            );
            return Success(
                RideOutcome.Cached,
                cachedDocument?.StoragePath,
                cachedMetadata,
                reasonCode: null
            );
        }

        // 5. Renderizar (solo si corresponde: cache-miss o regeneración forzada).
        string storagePath;
        try
        {
            var parseResult = parser.Parse(authorizedXml);
            if (!parseResult.IsSuccess)
                return Success(
                    RideOutcome.Failed,
                    storagePath: null,
                    metadata: null,
                    "xml_parse_failed"
                );

            var brandingResult = await _brandingProvider.GetAsync(
                tenantId,
                companyId,
                branchId: null,
                emissionPointId: null,
                ct
            );
            if (!brandingResult.IsSuccess)
                return Success(
                    RideOutcome.Failed,
                    storagePath: null,
                    metadata: null,
                    "branding_resolution_failed"
                );

            var model = parseResult.Value!.WithAuthorizationDate(authorizationDate);
            if (model.Payments.Count > 0)
            {
                var methods = await _catalogs.GetActivePaymentMethodsAsync(ct);
                model = model.WithPaymentMethodNames(methods.ToDictionary(m => m.Code, m => m.Name));
            }
            var layout = template.Compose(model, brandingResult.Value!, precision);
            var pdfBytes = await _renderer.RenderAsync(layout, ct);

            var storeResult = await _storageService.StoreAsync(
                tenantId,
                documentType,
                electronicDocumentId,
                BuildStorageVersion(companyId, sourceXmlHash.Value, templateVersion, NeutralBrandingVersion, CurrentRendererVersion, RideSpecificationVersion, _contentHasher),
                pdfBytes,
                ct
            );
            if (!storeResult.IsSuccess)
                return Result<RideGenerationResultDto>.Failure(
                    storeResult.Error ?? "No se pudo almacenar el PDF generado."
                );

            storagePath = storeResult.Value!;
        }
        catch (Exception ex)
        {
            // Ningún contrato de render/plantilla expone un canal de error tipado (IRideRenderer/
            // IRideTemplate no devuelven Result<T>) — este boundary evita que una falla real de
            // un futuro renderer/plantilla concretos escape como excepción no manejada del pipeline.
            return Success(
                RideOutcome.Failed,
                storagePath: null,
                metadata: null,
                $"render_pipeline_error:{ex.GetType().Name}"
            );
        }

        // 6. Persistir.
        var generatedAtUtc = DateTime.UtcNow;
        var userId = _currentUser.UserId;

        var existing = await _repository.GetByFingerprintAsync(
            tenantId,
            electronicDocumentId,
            sourceXmlHash,
            templateVersion,
            NeutralBrandingVersion,
            CurrentRendererVersion,
            RideSpecificationVersion,
            ct
        );

        RidePdfDocument document;
        if (existing is null)
        {
            document = RidePdfDocument.Create(
                tenantId,
                companyId,
                electronicDocumentId,
                documentType,
                sourceXmlHash,
                templateId,
                templateVersion,
                NeutralBrandingVersion,
                CurrentRendererVersion,
                RideSpecificationVersion,
                userId
            );
            document.MarkGenerated(storagePath, generatedAtUtc, userId);
            await _repository.AddAsync(document, ct);
        }
        else if (existing.State == RidePdfState.Generated)
        {
            existing.MarkRegenerated(storagePath, generatedAtUtc, userId);
            document = existing;
        }
        else
        {
            existing.MarkGenerated(storagePath, generatedAtUtc, userId);
            document = existing;
        }

        await _repository.SaveChangesAsync(ct);

        var metadata = new RidePdfMetadataDto(
            templateId,
            templateVersion,
            NeutralBrandingVersion,
            CurrentRendererVersion,
            sourceXmlHash.Value,
            generatedAtUtc,
            WasCached: false
        );

        return Success(RideOutcome.Generated, storagePath, metadata, reasonCode: null);
    }

    private static Result<RideGenerationResultDto> Success(
        RideOutcome outcome,
        string? storagePath,
        RidePdfMetadataDto? metadata,
        string? reasonCode
    ) =>
        Result<RideGenerationResultDto>.Success(
            new RideGenerationResultDto(outcome, storagePath, metadata, reasonCode)
        );
}
