using System.Reflection;
using System.Text.Json;
using ERP.API.Extensions;
using ERP.API.Middleware;
using ERP.Application.Common;
using ERP.Application.Common.Exceptions;
using ERP.Domain.Exceptions;
using FluentAssertions;
using FluentValidation;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;

namespace ERP.API.Tests.Extensions;

/// <summary>
/// ZH-API-ERROR-CONTRACT-HARDENING-01 — contrato único Error → HTTP del ERP (ADR-027 §8-9).
/// Un mismo código produce el mismo status y la misma forma de envelope venga de un fallo de
/// <c>Result&lt;T&gt;</c> (<see cref="ApiResultExtensions"/>) o de una excepción
/// (<see cref="ExceptionMiddleware"/>): ambos consultan <see cref="ApiErrorStatus"/>.
/// </summary>
public sealed class ApiErrorContractTests
{
    private sealed class StubWebHostEnvironment : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "ERP.API.Tests";
        public string WebRootPath { get; set; } = "";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class TestController : ControllerBase;

    /// <summary>
    /// Matriz canónica. Exhaustiva a propósito: un código nuevo en <see cref="ApiResponseCodes"/>
    /// rompe <see cref="La_matriz_cubre_todos_los_codigos_de_error"/> hasta que se decida aquí su status.
    /// </summary>
    private static readonly Dictionary<string, int> Matrix = new()
    {
        [ApiResponseCodes.Common.ValidationError] = 422,
        [ApiResponseCodes.Common.DomainRuleViolation] = 422,
        [ApiResponseCodes.Common.BadRequest] = 400,
        [ApiResponseCodes.MasterData.BpHasActiveEmployment] = 400,
        [ApiResponseCodes.SalesOrders.InvalidState] = 422,
        [ApiResponseCodes.SalesOrders.ReasonRequired] = 422,
        [ApiResponseCodes.SalesOrders.HasActiveInvoice] = 422,
        [ApiResponseCodes.SalesOrders.HasInvoiceHistory] = 422,
        [ApiResponseCodes.SalesOrders.AlreadyInvoiced] = 422,
        [ApiResponseCodes.SalesOrders.DifferencesUnconfirmed] = 422,
        [ApiResponseCodes.SalesOrders.LinkNotActive] = 422,
        [ApiResponseCodes.SalesOrders.InvoiceNotDraft] = 422,
        [ApiResponseCodes.SalesOrders.InvoiceReleased] = 422,
        [ApiResponseCodes.SalesOrders.CommercialDataLocked] = 422,
        [ApiResponseCodes.Employees.NotFound] = 404,
        [ApiResponseCodes.Employees.AlreadyExists] = 409,
        [ApiResponseCodes.Employees.BpInactive] = 400,
        [ApiResponseCodes.Employees.BpRoleMissing] = 400,
        [ApiResponseCodes.Employees.IdentificationNotAllowed] = 400,
        [ApiResponseCodes.Employees.PeriodOverlap] = 400,
        [ApiResponseCodes.Employees.InvalidDate] = 422,
        [ApiResponseCodes.Employees.CatalogInactive] = 400,
        [ApiResponseCodes.Employees.CatalogDuplicate] = 409,
        [ApiResponseCodes.Employees.AlreadyTerminated] = 400,
        [ApiResponseCodes.Employees.AlreadyActive] = 400,
        [ApiResponseCodes.Employees.TerminationBlockedByFutureAssignments] = 400,
        [ApiResponseCodes.Employees.AssignmentOverlap] = 400,
        [ApiResponseCodes.Employees.AssignmentOutsidePeriod] = 400,
        [ApiResponseCodes.Employees.BranchInvalid] = 422,
        [ApiResponseCodes.Employees.UserAlreadyLinked] = 409,
        [ApiResponseCodes.Employees.UserNoMembership] = 400,
        [ApiResponseCodes.Employees.UserNotLinked] = 400,
        [ApiResponseCodes.Purchases.CancellationSubsequentInventoryExit] = 400,
        [ApiResponseCodes.Purchases.CostDistributionStale] = 409,
        // ZH-LABEL-ENGINE-01 L3-C.2 — huella de preparación obsoleta.
        [ApiResponseCodes.Labels.PreparationStale] = 409,
        [ApiResponseCodes.Common.NotFound] = 404,
        [ApiResponseCodes.Common.Conflict] = 409,
        [ApiResponseCodes.Common.UniqueViolation] = 409,
        [ApiResponseCodes.Common.CompanyRucAlreadyExists] = 409,
        [ApiResponseCodes.Common.ConcurrencyConflict] = 409,
        [ApiResponseCodes.Common.Unauthorized] = 401,
        [ApiResponseCodes.Common.Forbidden] = 403,
        [ApiResponseCodes.Common.CompanyScopeForbidden] = 403,
        [ApiResponseCodes.Common.BranchScopeForbidden] = 403,
        [ApiResponseCodes.Common.DatabaseUnavailable] = 503,
        [ApiResponseCodes.Access.PermissionsInvalidationUnavailable] = 503,
        [ApiResponseCodes.Auth.LoginThrottleUnavailable] = 503,
        // ZH-PLATFORM-F2 — frontera de integración (CI #1308).
        [ApiResponseCodes.Integration.InvalidClient] = 401,
        [ApiResponseCodes.Integration.HttpsRequired] = 403,
        // ZH-PLATFORM-F3 — publicación de derechos y techo comercial.
        [ApiResponseCodes.Entitlements.Invalid] = 422,
        [ApiResponseCodes.Entitlements.VersionStale] = 409,
        [ApiResponseCodes.Entitlements.VersionConflict] = 409,
        [ApiResponseCodes.Entitlements.NotApplicable] = 409,
        [ApiResponseCodes.Commercial.CapabilityUnavailable] = 403,
        [ApiResponseCodes.Commercial.AccessRestricted] = 403,
        // ZH-PLATFORM-F4-A — límites comerciales cuantitativos.
        [ApiResponseCodes.Commercial.LimitExceeded] = 409,
        [ApiResponseCodes.Commercial.LimitUnavailable] = 403,
        // ZH-PLATFORM-F4-B — aprovisionamiento automatizado e invitación.
        [ApiResponseCodes.Provisioning.NotApplicable] = 409,
        [ApiResponseCodes.Provisioning.Invalid] = 422,
        [ApiResponseCodes.Provisioning.IdempotencyConflict] = 409,
        [ApiResponseCodes.Provisioning.ResourceConflict] = 409,
        [ApiResponseCodes.Provisioning.StageConflict] = 409,
        [ApiResponseCodes.Provisioning.ActivationRejected] = 409,
        [ApiResponseCodes.Provisioning.InvitationInvalid] = 400,
        // ZH-PLATFORM-F5-A — contexto facturador configurado incoherente con la persistencia.
        [ApiResponseCodes.Integration.FinanceContextInvalid] = 409,
        // ZH-PLATFORM-F5-B1 — ejecución financiera rechazada (fail-closed).
        [ApiResponseCodes.Integration.FinanceExecutionRejected] = 409,
        // ZH-PLATFORM-F5-B2 — facturación integrada.
        [ApiResponseCodes.Integration.FinanceInvoiceInvalid] = 422,
        [ApiResponseCodes.Integration.FinanceInvoiceConflict] = 409,
        [ApiResponseCodes.Integration.FinanceInvoiceInProgress] = 409,
        [ApiResponseCodes.Integration.FinanceInvoiceIssuerMismatch] = 409,
        [ApiResponseCodes.Integration.FinanceInvoiceRejected] = 422,
        // ZH-PLATFORM-F5-C — cobros integrados.
        [ApiResponseCodes.Integration.FinanceCollectionInvalid] = 422,
        [ApiResponseCodes.Integration.FinanceCollectionConflict] = 409,
        [ApiResponseCodes.Integration.FinanceCollectionIssuerMismatch] = 409,
        [ApiResponseCodes.Integration.FinanceCollectionRejected] = 422,
        [ApiResponseCodes.Access.PermissionsInvalidationIncomplete] = 503,
        [ApiResponseCodes.Common.SriCommunicationError] = 502,
        [ApiResponseCodes.Common.RateLimited] = 429,
        [ApiResponseCodes.Common.InternalError] = 500,
        [ApiResponseCodes.Common.InvalidDateTimeKind] = 500,
        // ZH-RETENTION-ELECTRONIC-LIFECYCLE-01A (ADR-036): reglas de ciclo electrónico → 422.
        [ApiResponseCodes.ElectronicDocuments.SourceNotProcessable] = 422,
        // SRI-TOGGLE-02 — emisión deshabilitada / reanudación explícita requerida → 422.
        [ApiResponseCodes.ElectronicDocuments.EmissionDisabled] = 422,
        [ApiResponseCodes.ElectronicDocuments.SourceCancellationInProcess] = 422,
        [ApiResponseCodes.ElectronicDocuments.SourceCancellationRequiresSriAnnulment] = 422,
        // ZH-RETENTION-SRI-ANNULMENT-01.
        [ApiResponseCodes.ElectronicDocuments.AnnulmentPending] = 422,
        [ApiResponseCodes.Retentions.AnnulmentPending] = 422,
        // R12 Fase B: retransmisión corregida no elegible / sin corrección / historial SRI → 422.
        [ApiResponseCodes.ElectronicDocuments.RetransmissionNotAllowed] = 422,
        [ApiResponseCodes.ElectronicDocuments.RetransmissionWithoutCorrection] = 422,
        [ApiResponseCodes.ElectronicDocuments.RetransmissionSriHistoryBlocked] = 422,
        // ZH-SRI-RETENTION-CATALOG-SSOT-01 (ADR-037 D7): configuración fiscal del catálogo → 422.
        [ApiResponseCodes.ElectronicDocuments.FiscalCatalogConfigurationError] = 422,
        // ZH-SRI-ANEXO26-PROVIDER-RUC-01 (ADR-038 D6/D7): infoAdicional / RUC Proveedor → 422.
        [ApiResponseCodes.ElectronicDocuments.AdditionalInfoInvalid] = 422,
        [ApiResponseCodes.ElectronicDocuments.SystemProviderRucNotConfigured] = 422,
        // READINESS-PREVENTIVE-1B: gate fiscal preventivo 01/04/07 → 422.
        [ApiResponseCodes.ElectronicDocuments.EmissionRequirementsMissing] = 422,
        // PHYSICAL-FISCAL-F1..F5: gate fiscal preventivo de la emisión física → 422.
        [ApiResponseCodes.PhysicalEmission.RequirementsMissing] = 422,
        [ApiResponseCodes.Communications.TemplateNotFound] = 422,
        [ApiResponseCodes.Communications.TemplateInvalid] = 422,
        [ApiResponseCodes.Communications.TemplateRenderFailed] = 422,
        [ApiResponseCodes.Communications.RecipientMissing] = 422,
        [ApiResponseCodes.Communications.SourceNotSupported] = 422,
        [ApiResponseCodes.Communications.SourceNotFound] = 422,
        [ApiResponseCodes.Communications.SourceNotEligible] = 422,
        [ApiResponseCodes.Communications.AttachmentUnavailable] = 422,
        // ZH-B-MSG (API-DOC F-10/F-33): rechazos de Contabilidad y Carga Inicial (ValidationFailure) → 422.
        [ApiResponseCodes.Accounting.PeriodNotOpen] = 422,
        [ApiResponseCodes.Accounting.ManualFutureDate] = 422,
        [ApiResponseCodes.Accounting.NotEnabled] = 422,
        // Excepción técnica al publicar un asiento manual: error interno, no validación.
        [ApiResponseCodes.Accounting.ManualPostInternal] = 500,
        [ApiResponseCodes.Accounting.OpeningReversalRequiresCorrectionFlow] = 422,
        [ApiResponseCodes.Accounting.FiscalYearPeriodsIncomplete] = 422,
        [ApiResponseCodes.Accounting.FiscalYearLastPeriodNotOpen] = 422,
        [ApiResponseCodes.Accounting.FiscalYearPreviousPeriodsOpen] = 422,
        [ApiResponseCodes.Accounting.FiscalYearNotEnded] = 422,
        [ApiResponseCodes.Accounting.FiscalYearAccountingIncomplete] = 422,
        [ApiResponseCodes.Accounting.FiscalYearDraftEntries] = 422,
        [ApiResponseCodes.Accounting.YearEndResultAccountInvalid] = 422,
        [ApiResponseCodes.Accounting.YearEndClosingDraftExists] = 422,
        [ApiResponseCodes.Accounting.YearEndClosingAlreadyPosted] = 422,
        [ApiResponseCodes.Accounting.YearEndClosingNothingToClose] = 422,
        [ApiResponseCodes.Accounting.YearEndClosingOutdated] = 422,
        [ApiResponseCodes.Accounting.YearEndClosingNotEditable] = 422,
        [ApiResponseCodes.Accounting.YearEndClosingReversalDate] = 422,
        [ApiResponseCodes.InitialLoad.Closed] = 422,
        [ApiResponseCodes.InitialLoad.CloseBlocked] = 422,
        [ApiResponseCodes.InitialLoad.OpeningSourceChanged] = 422,
        [ApiResponseCodes.InitialLoad.OpeningDateMissing] = 422,
        [ApiResponseCodes.InitialLoad.OpeningDateMismatch] = 422,
        [ApiResponseCodes.InitialLoad.OpeningAccountingNotApplicable] = 422,
        [ApiResponseCodes.InitialLoad.OpeningAsiRuleHasFixedLines] = 422,
        [ApiResponseCodes.InitialLoad.OpeningControlRuleMissing] = 422,
        [ApiResponseCodes.InitialLoad.OpeningBridgeAmbiguous] = 422,
        [ApiResponseCodes.InitialLoad.OpeningControlAccountBlocked] = 422,
        [ApiResponseCodes.InitialLoad.OpeningBridgeNotCleared] = 422,
        [ApiResponseCodes.InitialLoad.OpeningAsiNotCurrent] = 422,
        [ApiResponseCodes.InitialLoad.OpeningAsiNotPosted] = 422,
        [ApiResponseCodes.InitialLoad.OpeningAsiJournalMismatch] = 422,
        [ApiResponseCodes.InitialLoad.BatchNotAccountable] = 422,
        [ApiResponseCodes.InitialLoad.BatchNotCompleted] = 422,
        [ApiResponseCodes.InitialLoad.AlreadyPosted] = 422,
        [ApiResponseCodes.InitialLoad.SourceEmpty] = 422,
        [ApiResponseCodes.InitialLoad.SourceCostMissing] = 422,
        [ApiResponseCodes.InitialLoad.AmountNotPositive] = 422,
    };

    private static readonly string[] SuccessCodes =
    [
        ApiResponseCodes.Common.Ok,
        ApiResponseCodes.Common.Created,
        // ZH-RETENTION-SRI-ANNULMENT-01 — éxitos con mensaje propio (la operación se aceptó).
        ApiResponseCodes.Retentions.AnnulmentRequested,
        ApiResponseCodes.Retentions.AnnulmentFinalized,
        ApiResponseCodes.Retentions.AnnulmentFinalizationPending,
        // ZH-RETENTION-SRI-ANNULMENT-01B — la consulta a ConsultaComprobante se ejecutó (200); el código
        // describe lo que informó el SRI (o que no pudo verificarse), nunca un error del cliente.
        ApiResponseCodes.Retentions.SriStillAuthorized,
        ApiResponseCodes.Retentions.SriAnnulmentPending,
        ApiResponseCodes.Retentions.SriNotAuthorized,
        ApiResponseCodes.Retentions.SriVerificationFailed,
        // EMP-E6 — advertencia informativa dentro de una baja satisfactoria.
        ApiResponseCodes.Employees.ActiveMembership,
    ];

    private static IEnumerable<string> DeclaredCodes(Type type) =>
        type.GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .Concat(type.GetNestedTypes(BindingFlags.Public).SelectMany(DeclaredCodes));

    public static TheoryData<string, int> MatrixRows()
    {
        var data = new TheoryData<string, int>();
        foreach (var (code, status) in Matrix)
            data.Add(code, status);
        return data;
    }

    [Fact]
    public void La_matriz_cubre_todos_los_codigos_de_error()
    {
        var errorCodes = DeclaredCodes(typeof(ApiResponseCodes)).Except(SuccessCodes);

        errorCodes.Should().BeEquivalentTo(Matrix.Keys);
    }

    [Fact]
    public void Todo_codigo_de_error_declara_categoria_y_los_de_exito_no()
    {
        foreach (var code in DeclaredCodes(typeof(ApiResponseCodes)))
        {
            var category = MessageCatalog.Resolve(code).Category;
            if (SuccessCodes.Contains(code))
                category.Should().BeNull(code);
            else
                category.Should().NotBeNull(code);
        }
    }

    [Theory]
    [MemberData(nameof(MatrixRows))]
    public void Cada_codigo_tiene_un_solo_status(string code, int status) =>
        ApiErrorStatus.For(code).Should().Be(status);

    [Theory]
    [MemberData(nameof(MatrixRows))]
    public void Fallo_de_Result_responde_status_code_y_data_errors(string code, int status)
    {
        var result = Controller().ToOkOrBadRequest(Result<string>.Failure("detalle", code));

        var obj = result.Should().BeAssignableTo<ObjectResult>().Subject;
        obj.StatusCode.Should().Be(status);
        var json = JsonSerializer.SerializeToElement(obj.Value);
        json.GetProperty("Code").GetString().Should().Be(code);
        if (ApiErrorStatus.ExposesDetail(code))
            json.GetProperty("Data").GetProperty("errors")[0].GetString().Should().Be("detalle");
        else
            json.GetProperty("Data")
                .ValueKind.Should()
                .Be(JsonValueKind.Null, "500/503 no exponen detalle");
    }

    /// <summary>Misma condición lógica por excepción o por Result → mismo status y mismo code.</summary>
    public static TheoryData<Exception, string> ExceptionCodes =>
        new()
        {
            { new ValidationException("x"), ApiResponseCodes.Common.ValidationError },
            { new DbUpdateConcurrencyException("x"), ApiResponseCodes.Common.ConcurrencyConflict },
            {
                new UnspecifiedDateTimeKindException("Entity", "At", DateTimeKind.Local),
                ApiResponseCodes.Common.InvalidDateTimeKind
            },
            {
                new DbUpdateException(
                    "x",
                    new Npgsql.NpgsqlException("x", new System.Net.Sockets.SocketException(10061))
                ),
                ApiResponseCodes.Common.DatabaseUnavailable
            },
            { new ArgumentException("x"), ApiResponseCodes.Common.BadRequest },
            { DomainRuleException(), ApiResponseCodes.Common.DomainRuleViolation },
            // ZH-RETENTION-SRI-ANNULMENT-01 — regla de dominio con código público propio (IApiCodedDomainRule).
            {
                new ERP.Domain.Modules.Payables.Exceptions.RetentionAnnulmentPendingException(),
                ApiResponseCodes.Retentions.AnnulmentPending
            },
            {
                new ERP.Domain.Modules.Purchases.Exceptions.PurchaseCostDistributionStaleException(),
                ApiResponseCodes.Purchases.CostDistributionStale
            },
            { new SriCommunicationException("x"), ApiResponseCodes.Common.SriCommunicationError },
            { CompanyScopeException.AccessDenied(), ApiResponseCodes.Common.CompanyScopeForbidden },
            { BranchScopeException.AccessDenied(), ApiResponseCodes.Common.BranchScopeForbidden },
            {
                new CompanyRucAlreadyExistsException("x"),
                ApiResponseCodes.Common.CompanyRucAlreadyExists
            },
            { new UnauthorizedAccessException("x"), ApiResponseCodes.Common.Unauthorized },
            { new NotSupportedException("x"), ApiResponseCodes.Common.InternalError },
        };

    /// <summary>Regla de negocio lanzada por el dominio real (DomainRuleViolationException, mensaje curado).</summary>
    internal static Exception DomainRuleException()
    {
        var warehouse = ERP.Domain.Modules.Inventory.Entities.Warehouse.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Bodega",
            "B1",
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            Guid.NewGuid(),
            Guid.NewGuid()
        );
        warehouse.Disable(Guid.NewGuid());
        try
        {
            warehouse.Disable(Guid.NewGuid());
        }
        catch (ERP.Domain.Exceptions.DomainRuleViolationException ex)
        {
            return ex;
        }
        throw new InvalidOperationException("El dominio debía rechazar la doble deshabilitación.");
    }

    [Theory]
    [MemberData(nameof(ExceptionCodes))]
    public async Task Excepcion_y_Result_producen_el_mismo_status_y_code(
        Exception exception,
        string code
    )
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        var middleware = new ExceptionMiddleware(
            _ => ExceptionClassificationTests.Rethrow(exception),
            NullLogger<ExceptionMiddleware>.Instance,
            new StubWebHostEnvironment(),
            new ERP.Infrastructure.Persistence.PostgresDatabaseExceptionTranslator()
        );

        await middleware.InvokeAsync(context);

        context.Response.Body.Position = 0;
        using var doc = await JsonDocument.ParseAsync(context.Response.Body);
        doc.RootElement.GetProperty("code").GetString().Should().Be(code);
        context.Response.StatusCode.Should().Be(Matrix[code]);

        var viaResult = (ObjectResult)
            Controller().ToOkOrBadRequest(Result<string>.Failure("x", code));
        viaResult.StatusCode.Should().Be(context.Response.StatusCode);
    }

    // ── ZH-SCOPE-ERROR-SEMANTICS-01: 500/503 nunca exponen detalle técnico ──

    private const string Secret =
        "Npgsql: Host=db.internal;Password=s3cr3t; SELECT * FROM identity_users WHERE id = @p0";

    [Theory]
    [InlineData(ApiResponseCodes.Common.InternalError, 500, "Production")]
    [InlineData(ApiResponseCodes.Common.InternalError, 500, "Development")]
    [InlineData(ApiResponseCodes.Common.DatabaseUnavailable, 503, "Production")]
    [InlineData(ApiResponseCodes.Common.DatabaseUnavailable, 503, "Development")]
    [InlineData(ApiResponseCodes.Common.InvalidDateTimeKind, 500, "Development")]
    public void Result_500_503_no_filtra_el_detalle_tecnico(
        string code,
        int status,
        string environment
    )
    {
        var result = Controller(environment).ApiFailure(Result<string>.Failure(Secret, code));

        var obj = result.Should().BeAssignableTo<ObjectResult>().Subject;
        obj.StatusCode.Should().Be(status);
        var json = JsonSerializer.Serialize(obj.Value);
        json.Should().Contain(code);
        json.Should().NotContain("Password").And.NotContain("SELECT").And.NotContain("db.internal");
    }

    [Fact]
    public void Solo_InternalError_e_Infrastructure_ocultan_el_detalle()
    {
        foreach (var (code, _) in Matrix)
            ApiErrorStatus
                .ExposesDetail(code)
                .Should()
                .Be(
                    code
                        is not (
                            ApiResponseCodes.Common.InternalError
                            or ApiResponseCodes.Common.InvalidDateTimeKind
                            or ApiResponseCodes.Common.DatabaseUnavailable
                            or ApiResponseCodes.Access.PermissionsInvalidationUnavailable
                            or ApiResponseCodes.Access.PermissionsInvalidationIncomplete
                            or ApiResponseCodes.Auth.LoginThrottleUnavailable
                            or ApiResponseCodes.Accounting.ManualPostInternal
                        ),
                    code
                );
    }

    public static TheoryData<Exception, int, string> TechnicalExceptions =>
        new()
        {
            { new Exception(Secret), 500, "Production" },
            { new Exception(Secret), 500, "Development" },
            { new TimeoutException(Secret), 500, "Development" },
            {
                new DbUpdateException(
                    "An error occurred while saving the entity changes.",
                    new Npgsql.NpgsqlException(Secret, new TimeoutException(Secret))
                ),
                503,
                "Production"
            },
            {
                new DbUpdateException(
                    Secret,
                    new Npgsql.NpgsqlException(
                        Secret,
                        new System.Net.Sockets.SocketException(10061)
                    )
                ),
                503,
                "Development"
            },
            { new DbUpdateException(Secret), 500, "Development" },
            { new InvalidOperationException(Secret), 500, "Development" },
        };

    [Theory]
    [MemberData(nameof(TechnicalExceptions))]
    public async Task Excepcion_500_503_no_filtra_detalle_ni_stack_trace(
        Exception exception,
        int status,
        string environment
    )
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        var middleware = new ExceptionMiddleware(
            _ => ExceptionClassificationTests.Rethrow(exception),
            NullLogger<ExceptionMiddleware>.Instance,
            new StubWebHostEnvironment { EnvironmentName = environment },
            new ERP.Infrastructure.Persistence.PostgresDatabaseExceptionTranslator()
        );

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(status);
        context.Response.Body.Position = 0;
        var body = await new StreamReader(context.Response.Body).ReadToEndAsync();
        body.Should()
            .NotContain("Password")
            .And.NotContain("SELECT")
            .And.NotContain("db.internal")
            .And.NotContain(" at ")
            .And.NotContain("Exception");
        using var doc = JsonDocument.Parse(body);
        doc.RootElement.TryGetProperty("data", out var data).Should().BeTrue();
        data.ValueKind.Should().Be(JsonValueKind.Null);
    }

    private static TestController Controller(string environment = "Production")
    {
        var services = new ServiceCollection();
        services.AddSingleton<IWebHostEnvironment>(
            new StubWebHostEnvironment { EnvironmentName = environment }
        );
        return new TestController
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    RequestServices = services.BuildServiceProvider(),
                },
            },
        };
    }

    [Fact]
    public void Regla_de_dominio_con_codigo_propio_viaja_con_ese_codigo_por_Result()
    {
        var result = Result<string>.FromDomainRule(
            new ERP.Domain.Modules.Payables.Exceptions.RetentionAnnulmentPendingException()
        );

        result.Code.Should().Be(ApiResponseCodes.Retentions.AnnulmentPending);
        ((ObjectResult)Controller().ToOkOrBadRequest(result)).StatusCode.Should().Be(422);
        Result<string>
            .FromDomainRule(new ERP.Domain.Exceptions.DomainRuleViolationException("x"))
            .Code.Should()
            .Be(ApiResponseCodes.Common.DomainRuleViolation, "las demás reglas no cambian");
    }
}
