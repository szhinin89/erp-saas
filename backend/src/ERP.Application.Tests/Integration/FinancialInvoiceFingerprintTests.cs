using ERP.Application.Modules.Integration.Finance;
using FluentAssertions;

namespace ERP.Application.Tests.Integration;

/// <summary>
/// ZH-PLATFORM-F5-B2 — huella canónica de la solicitud de facturación: estable ante representaciones decimales
/// equivalentes y espacios de borde; distinta ante cualquier cambio de contenido.
/// </summary>
public sealed class FinancialInvoiceFingerprintTests
{
    private static readonly Guid Customer = Guid.Parse("11111111-0000-4000-8000-000000000001");
    private static readonly Guid Item = Guid.Parse("11111111-0000-4000-8000-000000000002");
    private static readonly Guid Term = Guid.Parse("11111111-0000-4000-8000-000000000003");

    private static IntegrationFinancialInvoiceRequest Request(decimal price = 49.90m, string reference = "Plan Pro") => new(
        "OBL-2026-12-0001", Customer, new DateOnly(2026, 12, 13), reference,
        new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), Term,
        [new IntegrationFinancialInvoiceLine(Item, 1m, price, 0m)]);

    [Fact]
    public void Misma_solicitud_con_decimales_equivalentes_produce_la_misma_huella()
    {
        var a = FinancialInvoiceFingerprint.Compute(Request(49.90m));
        var b = FinancialInvoiceFingerprint.Compute(Request(49.9000m) with { CommercialReference = " Plan Pro " });

        a.Should().Be(b).And.StartWith("sha256:").And.HaveLength(71);
    }

    [Fact]
    public void Cualquier_cambio_de_contenido_cambia_la_huella()
    {
        var baseline = FinancialInvoiceFingerprint.Compute(Request());

        FinancialInvoiceFingerprint.Compute(Request(49.91m)).Should().NotBe(baseline);
        FinancialInvoiceFingerprint.Compute(Request(reference: "Plan Básico")).Should().NotBe(baseline);
        FinancialInvoiceFingerprint.Compute(Request() with { DueDate = new DateOnly(2027, 1, 12) }).Should().NotBe(baseline);
        FinancialInvoiceFingerprint.Compute(Request() with { PaymentTermId = Guid.NewGuid() }).Should().NotBe(baseline);
    }
}
