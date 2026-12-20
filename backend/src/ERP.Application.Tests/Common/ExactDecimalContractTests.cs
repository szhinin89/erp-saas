using System.Text.Json;
using ERP.Application.Common;
using FluentAssertions;

namespace ERP.Application.Tests.Common;

/// <summary>
/// ADR-053 §20 — contrato de transporte de importes exactos: texto decimal canónico, sin ceros de
/// escala ni exponente, que se lee sin pasar por un número binario.
/// </summary>
public sealed class ExactDecimalContractTests
{
    private sealed record Line(ExactDecimal VatAmount, decimal Total);

    [Theory]
    [InlineData("0.36522", "\"0.36522\"")]
    [InlineData("0.36522000000000000000", "\"0.36522\"")] // escala de numeric(28,20)
    [InlineData("5.60004", "\"5.60004\"")]
    [InlineData("-0.0315", "\"-0.0315\"")]
    [InlineData("1065861.17035640265304748529", "\"1065861.17035640265304748529\"")]
    [InlineData("0", "\"0\"")]
    public void Se_serializa_como_texto_decimal_canonico(string value, string expected)
    {
        var json = JsonSerializer.Serialize(new ExactDecimal(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture)));

        json.Should().Be(expected);
    }

    [Fact]
    public void Ida_y_vuelta_conserva_el_valor_exacto_y_los_monetarios_siguen_siendo_numeros()
    {
        var line = new Line(1065861.17035640265304748529m, 5.60m);

        var json = JsonSerializer.Serialize(line);
        var back = JsonSerializer.Deserialize<Line>(json)!;

        json.Should().Be("{\"VatAmount\":\"1065861.17035640265304748529\",\"Total\":5.60}");
        back.VatAmount.Value.Should().Be(1065861.17035640265304748529m);
    }

    [Theory]
    [InlineData("0.36522")]
    [InlineData("\"1e-5\"")]
    [InlineData("\"0,36522\"")]
    public void Un_numero_binario_o_un_texto_no_canonico_se_rechaza(string json)
    {
        var act = () => JsonSerializer.Deserialize<ExactDecimal>(json);

        act.Should().Throw<JsonException>();
    }
}
