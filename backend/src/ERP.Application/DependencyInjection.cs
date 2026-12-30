using System.Reflection;
using ERP.Application.Access;
using ERP.Application.Access.Authorization;
using ERP.Application.Access.Caching;
using ERP.Application.Behaviors;
using ERP.Application.Modules.Accounting.Continuity;
using ERP.Application.Modules.Communications.Services;
using ERP.Application.Modules.ElectronicDocuments.XmlBuilders;
using ERP.Application.Modules.InitialLoad.Interfaces;
using ERP.Application.Modules.InitialLoad.Processors;
using ERP.Application.Modules.Integration;
using ERP.Application.Modules.Retentions.Services;
using ERP.Application.Common;
using ERP.Application.Modules.Sales.Behaviors;
using ERP.Application.Modules.Sales.DTOs;
using ERP.Application.Modules.Sales.UseCases;
using ERP.Domain.Modules.InitialLoad.Enums;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = Assembly.GetExecutingAssembly();

        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(assembly));
        services.AddScoped<Modules.Purchases.UseCases.PurchaseCreditNoteReprocessingGuard>();
        services.AddScoped<Modules.Purchases.UseCases.AuthorizePurchaseReturnHandler>();
        services.AddScoped<Modules.Purchases.UseCases.CancelPurchaseReturnHandler>();
        services.AddScoped<Modules.Purchases.UseCases.IPurchaseCreditNoteReturnMotor,
            Modules.Purchases.UseCases.PurchaseCreditNoteReturnMotor>();
        // ACCOUNTING-CONTINUITY-01 — obligación contable durable: decisión operativa, registro en
        // la transacción del núcleo, intento tras el commit (único ejecutor) y anulación común.
        services.AddScoped<AccountingOperationalDecision>();
        services.AddScoped<AccountingModeChangePreconditions>();
        services.AddScoped<OpeningAccountingCompleteness>();
        services.AddScoped<AccountingCompletenessService>();
        services.AddScoped<IAccountingCompletenessEvaluator>(sp => sp.GetRequiredService<AccountingCompletenessService>());
        // ACCOUNTING-12D — precondiciones y cálculo del cierre anual (generación y publicación).
        services.AddScoped<ERP.Application.Modules.Accounting.UseCases.AccountingPeriods.FiscalYearClosingService>();
        services.AddScoped<AccountingPostingDispatchQueue>();
        services.AddScoped<AccountingPostingRecorder>();
        services.AddScoped<ERP.Application.Modules.Accounting.Posting.Translators.SaleCostPostingRecorder>();
        services.AddScoped<AccountingPostingFactBuilder>();
        services.AddScoped<AccountingPostingExecutor>();
        services.AddScoped<IAccountingPostingDispatcher>(sp =>
            sp.GetRequiredService<AccountingPostingExecutor>()
        );
        services.AddScoped<AccountingPostingCancellation>();
        services.AddScoped<AccountingReversalRecorder>();
        services.AddScoped<IAccountingReversalRecorder>(sp => sp.GetRequiredService<AccountingReversalRecorder>());
        services.AddScoped<ERP.Application.Modules.Accounting.UseCases.JournalEntries.JournalEntryReversal>();
        services.AddScoped<ERP.Application.Modules.Accounting.UseCases.Continuity.AccountingOperationalPolicyReader>();
        services.AddScoped<IEffectivePermissionKeysProvider, EffectivePermissionKeysProvider>();
        services.AddScoped<ICompanyContextProvider, CompanyContextProvider>();
        services.AddScoped<ICommunicationQueue, CommunicationQueue>();
        services.AddScoped<
            ERP.Application.Modules.Communications.Templates.ICommunicationTemplateResolver,
            ERP.Application.Modules.Communications.Templates.CommunicationTemplateResolver
        >();
        // ZH-EDOC-COMMUNICATIONS-01 — comprobante autorizado → comunicación: un servicio genérico,
        // contributors por módulo dueño (registro explícito, sin reflexión) y adjuntos resueltos al
        // enviar por el módulo dueño de cada recurso.
        services.AddScoped<
            ERP.Application.Modules.Communications.ElectronicDocuments.IElectronicDocumentCommunicationService,
            ERP.Application.Modules.Communications.ElectronicDocuments.ElectronicDocumentCommunicationService
        >();
        services.AddScoped<
            ERP.Application.Modules.Communications.ElectronicDocuments.IElectronicDocumentCommunicationContributorResolver,
            ERP.Application.Modules.Communications.ElectronicDocuments.ElectronicDocumentCommunicationContributorResolver
        >();
        services.AddScoped<
            ERP.Application.Modules.Communications.ElectronicDocuments.IElectronicDocumentCommunicationContributor,
            ERP.Application.Modules.Sales.Communications.SalesElectronicDocumentCommunicationContributor
        >();
        services.AddScoped<
            ERP.Application.Modules.Communications.ElectronicDocuments.IElectronicDocumentCommunicationContributor,
            ERP.Application.Modules.Retentions.Communications.RetentionElectronicDocumentCommunicationContributor
        >();
        services.AddScoped<ICommunicationAttachmentResolver, CommunicationAttachmentResolver>();
        services.AddScoped<ERP.Application.Modules.Ride.Services.IRideBackgroundDocumentService,
            ERP.Application.Modules.Ride.Services.RideBackgroundDocumentService>();
        services.AddScoped<ERP.Application.Modules.ElectronicDocuments.Services.IElectronicDocumentInternalReader,
            ERP.Application.Modules.ElectronicDocuments.Services.ElectronicDocumentInternalReader>();
        services.AddScoped<
            ICommunicationAttachmentContentProvider,
            ERP.Application.Modules.ElectronicDocuments.Communications.ElectronicDocumentAuthorizedXmlAttachmentProvider
        >();
        services.AddScoped<
            ICommunicationAttachmentContentProvider,
            ERP.Application.Modules.Ride.Communications.RidePdfCommunicationAttachmentProvider
        >();
        services.AddScoped<IRuntimePermissionAuthorizer, RuntimePermissionAuthorizer>();
        // LABELS-L3-C.1 — superficies de lectura de Ítems y Sales consumidas por Labels; implementaciones internas.
        services.AddScoped<ERP.Application.Items.Commercial.IItemCommercialIdentityReader,
            ERP.Application.Items.Commercial.ItemCommercialIdentityReader>();
        services.AddScoped<ERP.Application.Modules.Sales.Commercial.ISalesPresentationPriceReader,
            ERP.Application.Modules.Sales.Commercial.SalesPresentationPriceReader>();
        services.AddScoped<ERP.Application.Modules.Pricing.UseCases.ItemPricingSimulation.IPresentationPriceSimulator,
            ERP.Application.Modules.Pricing.UseCases.ItemPricingSimulation.PresentationPriceSimulator>();
        // ZH-PLATFORM-F3 — puerto comercial único: Standalone por defecto (sin restricciones ni Platform);
        // Infrastructure (registrada antes) aporta el adaptador de la proyección local, que resuelve la
        // modalidad efectiva; TryAdd conserva ese registro.
        Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddScoped<
            IExternalEntitlementService,
            StandaloneEntitlementService
        >(services);
        services.AddSingleton<ERP.Application.Modules.Integration.Entitlements.CommercialOperationPolicyProvider>();
        // ZH-PLATFORM-F4-A — único control cuantitativo (persistencia y bloqueo en Infrastructure).
        services.AddScoped<
            ERP.Application.Modules.Integration.Entitlements.ICommercialLimitGuard,
            ERP.Application.Modules.Integration.Entitlements.CommercialLimitGuard
        >();
        services.AddScoped<
            ERP.Application.Modules.Integration.Entitlements.ICommercialAccessEvaluator,
            ERP.Application.Modules.Integration.Entitlements.CommercialAccessEvaluator
        >();
        // RETENTIONS-ELIGIBILITY-01 — solo orquesta repos ya registrados (Company, BusinessPartnerRole,
        // IRetentionCodeResolver), sin EF directo, por eso vive/registra en Application, no Infrastructure.
        services.AddScoped<IRetentionEligibilityService, RetentionEligibilityService>();
        // RETENTIONS-EXPENSES-INTEGRATION-01D-1 — operación interna reutilizable de emisión de
        // RetentionDocument, consumida solo dentro de la confirmación transaccional del documento
        // origen: ConfirmExpenseDocumentHandler/CreateConfirmedExpenseHandler y ConfirmPurchaseHandler
        // (ZH-PURCHASE-RETENTION-CONFIRM-01).
        services.AddScoped<IRetentionIssuer, RetentionIssuer>();
        // READINESS-PREVENTIVE-1B — gate fiscal preventivo único de 01/04/07 (solo repos/resolvers
        // ya registrados, sin EF directo ni SOAP).
        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.Readiness.IElectronicEmissionRequirementsValidator,
            ERP.Application.Modules.ElectronicDocuments.Readiness.ElectronicEmissionRequirementsValidator
        >();
        // PHYSICAL-FISCAL-F1..F5 — política fiscal propietaria de la emisión física (Company); la
        // consume la estrategia física de Ventas, y con ella la apertura de caja y Readiness.
        services.AddScoped<
            ERP.Application.Modules.Company.PhysicalEmission.IPhysicalEmissionRequirementsValidator,
            ERP.Application.Modules.Company.PhysicalEmission.PhysicalEmissionRequirementsValidator
        >();
        // READINESS-2B-3 — habilitación preventiva de cajas: delega en la estrategia de emisión de
        // Ventas (sin reglas fiscales propias); la consumen OpenCashSession y su diagnóstico previo.
        services.AddScoped<
            ERP.Application.Modules.Caja.ICashRegisterOpeningReadinessChecker,
            ERP.Application.Modules.Caja.CashRegisterOpeningReadinessChecker
        >();
        services.AddScoped<
            ERP.Application.Modules.Payables.Services.ISupplierPaymentRegistrar,
            ERP.Application.Modules.Payables.Services.SupplierPaymentRegistrar
        >();
        // RETENTIONS-EXPENSES-INTEGRATION-01D-3 — operación interna reutilizable de anulación de
        // RetentionDocument (+ reversa de AP si corresponde), consumida SOLO por la anulación del
        // documento origen: CancelExpenseDocumentHandler y CancelPurchaseHandler
        // (ZH-RETENTION-CANCELLATION-LIFECYCLE-01 — no existe anulación aislada de la retención).
        services.AddScoped<IRetentionCanceller, RetentionCanceller>();
        // ZH-RETENTION-ELECTRONIC-LIFECYCLE-01A (ADR-036) — gate de ciclo de vida del origen
        // "Retentions" (solo Issued procesa), única entrada de transmisión electrónica (confirmación,
        // recuperación y acción manual) y autorización derivada del documento origen.
        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.Services.IElectronicDocumentSourceLifecycleGuard,
            RetentionElectronicSourceLifecycleGuard
        >();
        // R12 Fase A — gate del origen "Sales" (Factura 01 y Nota de Crédito 04): revalidación bajo el
        // lock de la factura/devolución en el reclamo de envío y decisión de anulación de la factura
        // según el estado fiscal. Sin protocolo Dispatching: el pipeline v1.0 de Ventas no cambia.
        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.Services.IElectronicDocumentSourceLifecycleGuard,
            ERP.Application.Modules.Sales.Services.SalesElectronicSourceLifecycleGuard
        >();
        services.AddScoped<IRetentionElectronicTransmission, RetentionElectronicTransmission>();
        services.AddScoped<IRetentionSourceAccess, RetentionSourceAccess>();
        // PURCHASES-RECEPTION-WRITE-PERMISSIONS-01 (H3) — permiso contextual de la conciliación de recepción.
        services.AddScoped<
            ERP.Application.Modules.Inventory.ItemMatching.Services.IReceptionMatchingAccess,
            ERP.Application.Modules.Inventory.ItemMatching.Services.ReceptionMatchingAccess
        >();
        // ZH-RETENTION-SRI-ANNULMENT-01/01B — anulación ante el SRI de retenciones autorizadas (solicitud
        // asistida; verificación automática vía ISriDocumentStatusQuery / ConsultaComprobante, registrado en
        // Infrastructure). La finalización reutiliza el flujo oficial de anulación de
        // cada origen vía IRetentionOriginCancellation (los handlers se resuelven por tipo concreto).
        services.AddScoped<IRetentionAnnulmentRequester, RetentionAnnulmentRequester>();
        services.AddScoped<IRetentionAnnulmentService, RetentionAnnulmentService>();
        services.AddScoped<ERP.Application.Modules.Retentions.UseCases.RetentionAnnulmentAccess>();
        services.AddScoped<
            ERP.Application.Modules.ElectronicDocuments.Services.IElectronicDocumentSriAnnulment,
            ERP.Application.Modules.ElectronicDocuments.Services.ElectronicDocumentSriAnnulment
        >();
        services.AddTransient<ERP.Application.Modules.Purchases.UseCases.CancelPurchaseHandler>();
        services.AddTransient<ERP.Application.Modules.Expenses.UseCases.Documents.CancelExpenseDocumentHandler>();
        services.AddScoped<
            IRetentionOriginCancellation,
            ERP.Application.Modules.Purchases.Services.PurchaseRetentionOriginCancellation
        >();
        services.AddScoped<
            IRetentionOriginCancellation,
            ERP.Application.Modules.Expenses.Services.ExpenseRetentionOriginCancellation
        >();
        // RETENTIONS-ELECTRONIC-DOCUMENT-MODEL-03A — construye el modelo canónico
        // RetentionElectronicDocumentData desde un RetentionDocument ya Issued. Deliberadamente
        // NO forma parte del registro genérico de IElectronicDocumentDataProvider (motor de
        // ElectronicDocuments) en esta fase — ver comentario de tipo del provider.
        services.AddScoped<
            IRetentionElectronicDocumentDataProvider,
            RetentionElectronicDocumentDataProvider
        >();
        // RETENTIONS-SRI-XML-MAPPER-03B — construye el XML desde RetentionElectronicDocumentData.
        // Registrado con su propio contrato (IRetentionXmlBuilder), deliberadamente NO agregado a
        // IElectronicDocumentXmlBuilderResolver (motor genérico) — el wiring final queda pendiente.
        services.AddScoped<IRetentionXmlBuilder, RetentionXmlBuilder>();
        // RETENTIONS-ELECTRONIC-WIRING-03E — orquesta IRetentionElectronicDocumentDataProvider +
        // IRetentionXmlBuilder (ambos ya registrados arriba) en un único punto de entrada. Pipeline
        // paralelo pequeño y explícito para Retención — deliberadamente NO se registra en ningún
        // resolver genérico de ElectronicDocuments.
        services.AddScoped<
            IRetentionElectronicDocumentXmlService,
            RetentionElectronicDocumentXmlService
        >();
        services.AddValidatorsFromAssembly(assembly);
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(CompanyScopeBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(BranchScopeBehavior<,>));
        // ZH-DOMAIN-RULE-ERROR-SSOT-01: antes de Caching (más externo) para que un fallo por regla
        // de negocio nunca se guarde en caché. Solo se aplica a respuestas IDomainRuleResult (Result<T>).
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(DomainRuleBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(CachingBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(AccountingPostingDispatchBehavior<,>));
        // PEDIDOS-VENTA-V1 F1-B: controles solo para facturas originadas en un pedido. Registrados al
        // final para correr dentro de los controles de empresa y sucursal.
        services.AddTransient<
            IPipelineBehavior<UpdateSalesDraftCommand, Result<SalesInvoiceDto>>,
            SalesOrderInvoiceUpdateGuardBehavior
        >();
        services.AddTransient<
            IPipelineBehavior<CalculateSalesInvoiceQuery, Result<SalesOrderCalculationDto>>,
            SalesOrderInvoiceCalculationBehavior
        >();
        services.AddTransient<
            IPipelineBehavior<ApplySalesDiscountCommand, Result<SalesInvoiceDto>>,
            SalesOrderInvoiceDiscountGuardBehavior
        >();
        services.AddTransient<
            IPipelineBehavior<AuthorizeSalesInvoiceCommand, Result<SalesInvoiceDto>>,
            SalesOrderInvoiceAuthorizationGuardBehavior
        >();

        // Carga Inicial (INITIAL-LOAD-ARCH-01): un IImportProcessor por ImportType, resuelto
        // como diccionario. Agregar un import type nuevo es agregar una implementación aquí —
        // el motor genérico (entidades, casos de uso, controller) no cambia.
        services.AddScoped<IImportProcessor, CustomerImportProcessor>();
        services.AddScoped<IImportProcessor, SupplierImportProcessor>();
        services.AddScoped<IImportProcessor, ItemImportProcessor>();
        services.AddScoped<IImportProcessor, InitialStockImportProcessor>();
        services.AddScoped<IImportProcessor, InitialReceivableImportProcessor>();
        services.AddScoped<IImportProcessor, InitialPayableImportProcessor>();
        services.AddScoped<IReadOnlyDictionary<ImportType, IImportProcessor>>(sp =>
            sp.GetServices<IImportProcessor>().ToDictionary(p => p.ImportType, p => p)
        );

        var handlerTypes = assembly
            .GetTypes()
            .Where(t =>
                t.IsClass
                && !t.IsAbstract
                && t.Name.EndsWith("Handler", StringComparison.Ordinal)
                && t.Namespace?.Contains("UseCases") == true
            );

        foreach (var handlerType in handlerTypes)
            services.AddScoped(handlerType);

        return services;
    }
}
