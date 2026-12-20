using ERP.Application.Modules.Finance.DTOs;
using ERP.Application.Modules.Finance.UseCases.Payments;
using ERP.Application.Modules.Integration.Finance;
using ERP.Application.Modules.Integration.Security;
using ERP.Domain.Kernel.Permissions;
using FluentAssertions;

namespace ERP.Application.Tests.Integration;

/// <summary>
/// ZH-PLATFORM-F5-C — contrato de la solicitud de cobro integrada: huella canónica estable (decimales, espacios y
/// orden de cuotas), validación sin excedentes ni anticipos, y entradas de la lista cerrada del ejecutor (solo cobro
/// bancario con intención fijada por el servidor; nunca caja ni efectivo).
/// </summary>
public sealed class FinancialCollectionIntegrationTests
{
    private static readonly Guid Method = Guid.Parse("22222222-0000-4000-8000-000000000001");
    private static readonly Guid Bank = Guid.Parse("22222222-0000-4000-8000-000000000002");
    private static readonly Guid Customer = Guid.Parse("22222222-0000-4000-8000-000000000003");
    private static readonly Guid Receivable = Guid.Parse("22222222-0000-4000-8000-000000000004");
    private static readonly IntegrationFinancialScope Scope = new(
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

    private static IntegrationFinancialCollectionRequest Request(
        decimal amount = 115m,
        string reference = "TRF-1",
        IReadOnlyList<IntegrationFinancialCollectionInstallment>? installments = null
    ) => new("COB-2026-12-0001", "OBL-2026-12-0001", amount, new DateOnly(2026, 12, 13), Method, Bank, reference,
        installments);

    [Fact]
    public void Misma_solicitud_con_decimales_espacios_u_orden_de_cuotas_equivalentes_produce_la_misma_huella()
    {
        var a = FinancialCollectionFingerprint.Compute(Request(100m, installments:
            [new(1, 60m), new(2, 40m)]));
        var b = FinancialCollectionFingerprint.Compute(Request(100.00m, " TRF-1 ",
            [new(2, 40.0m), new(1, 60.000m)]));

        a.Should().Be(b).And.StartWith("sha256:").And.HaveLength(71);
    }

    [Fact]
    public void Cualquier_cambio_de_contenido_cambia_la_huella()
    {
        var baseline = FinancialCollectionFingerprint.Compute(Request());

        FinancialCollectionFingerprint.Compute(Request(115.01m)).Should().NotBe(baseline);
        FinancialCollectionFingerprint.Compute(Request(reference: "TRF-2")).Should().NotBe(baseline);
        FinancialCollectionFingerprint.Compute(Request() with { CompanyBankAccountId = Guid.NewGuid() }).Should().NotBe(baseline);
        FinancialCollectionFingerprint.Compute(Request() with { PaymentMethodId = Guid.NewGuid() }).Should().NotBe(baseline);
        FinancialCollectionFingerprint.Compute(Request() with { PaymentDate = new DateOnly(2026, 12, 14) }).Should().NotBe(baseline);
        FinancialCollectionFingerprint.Compute(Request() with { InvoiceExternalOperationId = "OBL-OTRA" }).Should().NotBe(baseline);
        FinancialCollectionFingerprint.Compute(Request(installments: [new(1, 115m)])).Should().NotBe(baseline);
    }

    [Fact]
    public void Validador_rechaza_cuotas_que_no_suman_el_importe_duplicadas_o_fuera_de_precision()
    {
        var validator = new IntegrationFinancialCollectionRequestValidator();

        validator.Validate(Request()).IsValid.Should().BeTrue();
        validator.Validate(Request(100m, installments: [new(1, 60m), new(2, 40m)])).IsValid.Should().BeTrue();
        validator.Validate(Request(100m, installments: [new(1, 60m)])).IsValid.Should().BeFalse("sin excedentes ni anticipos");
        validator.Validate(Request(100m, installments: [new(1, 50m), new(1, 50m)])).IsValid.Should().BeFalse();
        validator.Validate(Request(100m, installments: [])).IsValid.Should().BeFalse();
        validator.Validate(Request(10.001m)).IsValid.Should().BeFalse("precisión monetaria vigente");
        validator.Validate(Request(0m)).IsValid.Should().BeFalse();
        validator.Validate(Request(reference: " ")).IsValid.Should().BeFalse();
        validator.Validate(Request() with { CompanyBankAccountId = Guid.Empty }).IsValid.Should().BeFalse();
        validator.Validate(Request() with { ExternalOperationId = "con espacio" }).IsValid.Should().BeFalse();
    }

    private static RegisterCollectionCommand Collection(Guid? bank = null, Guid? cash = null, Guid? method = null,
        Guid? clientRequestId = null) => new(
        Customer, 10m, new DateOnly(2026, 12, 13), method ?? Method, "TRF-1",
        [new PaymentApplicationLineInput(Receivable, null, 10m)],
        CompanyBankAccountId: bank, CashRegisterId: cash, ClientRequestId: clientRequestId ?? Guid.NewGuid());

    [Fact]
    public void Lista_cerrada_solo_admite_cobros_bancarios_con_intencion_del_servidor()
    {
        var operation = FinancialAutomationOperations.RegisterBankCollection;

        operation.RequestType.Should().Be(typeof(RegisterCollectionCommand));
        operation.RequiredScope.Should().Be(IntegrationScopes.FinanceCollectionsCreate);
        operation.PermissionKey.Should().Be(FinancePermissions.Create);
        operation.RequiresFinancialCorrelation.Should().BeFalse();

        operation.Validate(Collection(bank: Bank), Scope).Should().BeNull();
        operation.Validate(Collection(cash: Guid.NewGuid()), Scope)
            .Should().Be(FinancialAutomationOperations.PhysicalCashNotAllowed);
        operation.Validate(Collection(), Scope).Should().Be(FinancialAutomationOperations.NotBankCollection);
        operation.Validate(Collection(bank: Bank, clientRequestId: Guid.Empty), Scope)
            .Should().Be(FinancialAutomationOperations.NotBankCollection);
        operation.Validate(Collection(bank: Bank) with { PaymentMethodId = null }, Scope)
            .Should().Be(FinancialAutomationOperations.NotBankCollection);
    }

    [Fact]
    public void Lectura_del_resultado_exige_scope_de_consulta_y_permiso_de_lectura()
    {
        var operation = FinancialAutomationOperations.ReadCollectionResult;

        operation.RequestType.Should().Be(typeof(ReadFinancialCollectionResultQuery));
        operation.RequiredScope.Should().Be(IntegrationScopes.FinanceCollectionsRead);
        operation.PermissionKey.Should().Be(FinancePermissions.View);
        IntegrationScopes.FinancialWithOperation.Should().BeEquivalentTo(IntegrationScopes.Financial);
    }
}
