using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ERP.Application.Common;

/// <summary>
/// ADR-053 §20 — importe exacto (resultado matemático sin redondear) en un contrato de API; ADR-053 §21 —
/// también la cantidad exacta en unidad base (cantidad × factor). Viaja como
/// texto decimal canónico (<c>"0.36522"</c>, punto decimal, sin ceros finales de escala ni exponente) para
/// que el cliente no lo convierta a un número binario y pierda precisión; los importes monetarios siguen
/// siendo números JSON. Documentado en OpenAPI como <c>string</c> con formato <c>decimal</c>.
/// </summary>
[JsonConverter(typeof(ExactDecimalJsonConverter))]
public readonly record struct ExactDecimal(decimal Value)
{
    /// <summary>Texto canónico: InvariantCulture, sin ceros finales.</summary>
    public override string ToString() =>
        Value.ToString("0.############################", CultureInfo.InvariantCulture);

    public static implicit operator ExactDecimal(decimal value) => new(value);
}

public sealed class ExactDecimalJsonConverter : JsonConverter<ExactDecimal>
{
    public override ExactDecimal Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException("Un importe exacto se transporta como texto decimal.");
        var text = reader.GetString();
        if (
            !decimal.TryParse(
                text,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out var value
            )
        )
            throw new JsonException($"'{text}' no es un importe decimal válido.");
        return new ExactDecimal(value);
    }

    public override void Write(Utf8JsonWriter writer, ExactDecimal value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}
