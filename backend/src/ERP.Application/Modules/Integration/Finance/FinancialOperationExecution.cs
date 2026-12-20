using ERP.Application.Common;
using ERP.Application.Modules.Caja.UseCases;
using ERP.Application.Modules.Integration.Security;
using MediatR;

namespace ERP.Application.Modules.Integration.Finance;

/// <summary>
/// ZH-PLATFORM-F5-B1 — resultado de inspeccionar la sesión de caja dedicada de la identidad operativa.
/// <see cref="PreparedOpening"/> existe solo con <see cref="FinancialCashSessionStatus.None"/>: la apertura
/// reutilizable (<see cref="OpenCashSessionCommand"/> sobre la caja configurada con importe cero). F5-B1 no
/// la ejecuta: su coordinación con operaciones reales corresponde a F5-B2.
/// </summary>
public sealed record FinancialCashSessionInspection(
    string Status,
    Guid? CashSessionId,
    OpenCashSessionCommand? PreparedOpening
);

/// <summary>
/// ZH-PLATFORM-F5-B1 — entrada de la lista cerrada de operaciones financieras automatizadas: tipo exacto de
/// solicitud MediatR, scope técnico <c>integration.finance.*</c> que debe conceder la identidad técnica
/// (F5B1-01: en el token y en la configuración vigente), permiso <c>perm:*</c> que debe tener la identidad
/// operativa y validación adicional contra el ámbito configurado (devuelve un motivo cerrado de rechazo o
/// null). Se registra en DI; una solicitud sin entrada nunca se ejecuta.
/// </summary>
public sealed record FinancialAutomationOperation(
    Type RequestType,
    string RequiredScope,
    string PermissionKey,
    Func<object, IntegrationFinancialScope, string?> Validate,
    bool RequiresFinancialCorrelation = false
);

/// <summary>Lista cerrada vigente (F5-B1): solo la apertura de la caja dedicada con importe cero.</summary>
public static class FinancialAutomationOperations
{
    public const string PhysicalCashNotAllowed = "physical_cash_not_allowed";
    public const string OutsideConfiguredScope = "outside_configured_scope";

    /// <summary>
    /// Apertura interna de la caja dedicada para facturar: escritura, exige el scope de emisión de facturas
    /// (F5B1-01); un cliente con solo <c>integration.finance.context.read</c> nunca la ejecuta.
    /// </summary>
    public static readonly FinancialAutomationOperation OpenDedicatedCashSession = new(
        typeof(OpenCashSessionCommand),
        IntegrationScopes.FinanceInvoicesCreate,
        ERP.Domain.Kernel.Permissions.CajaPermissions.Open,
        (request, scope) =>
        {
            var open = (OpenCashSessionCommand)request;
            if (open.CashRegisterId != scope.CashRegisterId)
                return OutsideConfiguredScope;
            // Sin efectivo físico en el contexto financiero automatizado: apertura siempre en cero.
            return open.OpeningAmount != 0m ? PhysicalCashNotAllowed : null;
        }
    );

    public const string NotCreditServiceSale = "not_credit_service_sale";

    /// <summary>
    /// ZH-PLATFORM-F5-B2 — cálculo del motor de Ventas (solo lectura) para fijar el saldo a crédito: solo
    /// líneas de ítems, sin bodega ni presentaciones (servicios; sin movimientos de inventario).
    /// </summary>
    public static readonly FinancialAutomationOperation CalculateServiceInvoice = new(
        typeof(Sales.UseCases.CalculateSalesInvoiceQuery),
        IntegrationScopes.FinanceInvoicesCreate,
        ERP.Domain.Kernel.Permissions.SalesPermissions.View,
        (request, _) => ServiceLinesOnly(((Sales.UseCases.CalculateSalesInvoiceQuery)request).Lines)
            ? null
            : NotCreditServiceSale
    );

    /// <summary>
    /// ZH-PLATFORM-F5-B2 — borrador de factura 01 de servicios a crédito: un único "pago" (la forma de cobro
    /// Crédito que resuelve el ERP) sin efectivo entregado ni detalles de tarjeta/transferencia/cheque, sin
    /// cronograma manual.
    /// </summary>
    public static readonly FinancialAutomationOperation CreateServiceInvoiceDraft = new(
        typeof(Sales.UseCases.CreateSalesDraftCommand),
        IntegrationScopes.FinanceInvoicesCreate,
        ERP.Domain.Kernel.Permissions.SalesPermissions.Create,
        (request, _) =>
        {
            var draft = (Sales.UseCases.CreateSalesDraftCommand)request;
            var payments = draft.Payments ?? [];
            var creditOnly = payments.Count == 1
                && payments[0] is { TenderedAmount: null, CardDetail: null, TransferDetail: null, ChequeDetail: null };
            return draft.DocTypeCode == ERP.Domain.Modules.SriCatalogs.Constants.SriDocumentTypeCodes.Invoice
                && draft.Schedule is null
                && creditOnly
                && ServiceLinesOnly(draft.Lines)
                ? null
                : NotCreditServiceSale;
        },
        // F5B2-01/02: el borrador nace vinculado (en su propio INSERT, índice único) a la correlación de la obligación.
        RequiresFinancialCorrelation: true
    );

    /// <summary>ZH-PLATFORM-F5-B2 — autorización interna (idempotente) del borrador de la empresa facturadora.</summary>
    public static readonly FinancialAutomationOperation AuthorizeInvoice = new(
        typeof(Sales.UseCases.AuthorizeSalesInvoiceCommand),
        IntegrationScopes.FinanceInvoicesCreate,
        ERP.Domain.Kernel.Permissions.SalesPermissions.Update,
        (_, _) => null
    );

    /// <summary>ZH-PLATFORM-F5-B2 — lectura del resultado de una obligación (solo lectura).</summary>
    public static readonly FinancialAutomationOperation ReadInvoiceResult = new(
        typeof(ReadFinancialInvoiceResultQuery),
        IntegrationScopes.FinanceInvoicesRead,
        ERP.Domain.Kernel.Permissions.SalesPermissions.View,
        (_, _) => null
    );

    public const string NotBankCollection = "not_bank_collection";

    /// <summary>
    /// ZH-PLATFORM-F5-C — cobro BANCARIO del motor de Finanzas (<c>RegisterCollectionCommand</c>): forma de pago y
    /// cuenta bancaria explícitas, nunca caja (sin efectivo físico ni cajas humanas) y con la intención estable
    /// (<c>ClientRequestId</c>) fijada por el servidor. La forma de pago no física y la cuenta de la empresa se
    /// validan antes contra la persistencia (<c>IFinancialCollectionReader</c>) y el motor las revalida.
    /// </summary>
    public static readonly FinancialAutomationOperation RegisterBankCollection = new(
        typeof(ERP.Application.Modules.Finance.UseCases.Payments.RegisterCollectionCommand),
        IntegrationScopes.FinanceCollectionsCreate,
        ERP.Domain.Kernel.Permissions.FinancePermissions.Create,
        (request, _) =>
        {
            var collection = (ERP.Application.Modules.Finance.UseCases.Payments.RegisterCollectionCommand)request;
            if (collection.CashRegisterId is not null)
                return PhysicalCashNotAllowed;
            return collection.CompanyBankAccountId is null
                || collection.PaymentMethodId is null
                || collection.ClientRequestId == Guid.Empty
                ? NotBankCollection
                : null;
        }
    );

    /// <summary>ZH-PLATFORM-F5-C — lectura del resultado de una operación de cobro (solo lectura).</summary>
    public static readonly FinancialAutomationOperation ReadCollectionResult = new(
        typeof(ReadFinancialCollectionResultQuery),
        IntegrationScopes.FinanceCollectionsRead,
        ERP.Domain.Kernel.Permissions.FinancePermissions.View,
        (_, _) => null
    );

    private static bool ServiceLinesOnly(IEnumerable<Sales.UseCases.SalesLineInput> lines) =>
        lines.All(l => l.ItemId is not null && l.WarehouseId is null && l.PackagingLevelId is null);

    /// <summary>Apertura reutilizable de la caja dedicada (no se ejecuta en F5-B1).</summary>
    public static OpenCashSessionCommand ZeroOpening(IntegrationFinancialScope scope) =>
        new(scope.CashRegisterId, 0m, "ZH-PLATFORM: sesión de la identidad de servicio financiera");
}

/// <summary>
/// ZH-PLATFORM-F5-B1 — único punto de ejecución de operaciones financieras automatizadas. En cada llamada:
/// <list type="number">
/// <item>exige la identidad técnica <c>Financial</c> vigente de la petición (configuración, credencial y
/// scopes ya revalidados por <c>IntegrationBearer</c>);</item>
/// <item>revalida contra la persistencia el contexto F5-A y la identidad operativa de servicio (existente,
/// activa, de tipo servicio, sin rol global, membresía activa, exclusiva y no administrativa en la empresa
/// facturadora, sucursal autorizada); cualquier inconsistencia falla cerrado;</item>
/// <item>solo admite solicitudes de la lista cerrada de operaciones financieras, cada una con su scope técnico
/// (token y configuración vigente, misma validación que F2/F5-A) y su permiso <c>perm:*</c> evaluado con
/// <c>IRuntimePermissionAuthorizer</c> para la identidad operativa (sin bypass Admin);</item>
/// <item>envía la solicitud por el pipeline MediatR existente (CompanyScope/BranchScope con
/// <c>CompanyAccessGuard</c>/<c>BranchAccessGuard</c>) en un ámbito de DI propio con el contexto financiero
/// activo, que se cierra al terminar.</item>
/// </list>
/// No emite JWT humanos ni crea <c>UserSession</c>. En F5-B1 no hay endpoints que lo usen; F5-B2/F5-C
/// ampliarán la lista cerrada con sus operaciones.
/// </summary>
/// <summary>
/// F5B2-01/03 — correlación técnica de una operación que persiste el borrador financiero: el ejecutor solo
/// escribe si, en la misma transacción corta, la fila de la correlación sigue con este arrendamiento vigente y
/// esta huella, y la marca con el borrador creado antes de confirmar (bloqueo de fila que serializa la escritura
/// contra la reapertura de una obligación rechazada).
/// </summary>
public sealed record FinancialCorrelationGuard(Guid CorrelationId, Guid LeaseId, string Fingerprint);

public interface IFinancialOperationExecutor
{
    Task<Result<TResponse>> SendAsync<TResponse>(
        IRequest<Result<TResponse>> request,
        CancellationToken cancellationToken,
        FinancialCorrelationGuard? financialCorrelation = null
    );

    /// <summary>Estado de la sesión de caja dedicada (solo lectura, mismo ámbito validado).</summary>
    Task<Result<FinancialCashSessionInspection>> InspectDedicatedCashSessionAsync(
        CancellationToken cancellationToken
    );
}
