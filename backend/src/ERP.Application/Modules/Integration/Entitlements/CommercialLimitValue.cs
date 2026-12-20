using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ERP.Application.Modules.Integration.Entitlements;

/// <summary>
/// ZH-PLATFORM-F4-A — valor de un límite comercial en el contrato de integración: un entero no negativo
/// o la cadena literal <c>"unlimited"</c> (ilimitado explícito). Cualquier otro JSON (decimal, negativo,
/// otra cadena, booleano, objeto) se conserva como <see cref="IsInvalid"/> para rechazarlo con un motivo
/// cerrado (422) en lugar de un error de deserialización; un campo omitido o <c>null</c> llega como
/// <c>null</c> y también se rechaza: una omisión nunca equivale a ilimitado.
/// </summary>
[JsonConverter(typeof(CommercialLimitValueJsonConverter))]
public readonly record struct CommercialLimitValue
{
    public const string UnlimitedToken = "unlimited";

    private CommercialLimitValue(int? value, bool unlimited, bool invalid)
    {
        Value = value;
        IsUnlimited = unlimited;
        IsInvalid = invalid;
    }

    /// <summary>Límite numérico; <c>null</c> si es ilimitado o inválido.</summary>
    public int? Value { get; }
    public bool IsUnlimited { get; }
    public bool IsInvalid { get; }

    public static CommercialLimitValue Of(int value) =>
        value < 0 ? new(null, false, true) : new(value, false, false);

    public static readonly CommercialLimitValue Unlimited = new(null, true, false);
    public static readonly CommercialLimitValue Invalid = new(null, false, true);

    /// <summary>Forma de dominio: <c>null</c> = ilimitado. Solo para valores válidos.</summary>
    public int? ToDomain() =>
        IsInvalid ? throw new InvalidOperationException("Límite comercial inválido.") : Value;

    public static CommercialLimitValue FromDomain(int? value) => value is { } v ? Of(v) : Unlimited;

    public override string ToString() =>
        IsUnlimited ? UnlimitedToken
        : Value is { } v ? v.ToString(CultureInfo.InvariantCulture)
        : "invalid";
}

public sealed class CommercialLimitValueJsonConverter : JsonConverter<CommercialLimitValue>
{
    public override CommercialLimitValue Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options
    )
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.Number:
                return reader.TryGetInt32(out var number)
                    ? CommercialLimitValue.Of(number)
                    : CommercialLimitValue.Invalid;
            case JsonTokenType.String:
                return string.Equals(reader.GetString(), CommercialLimitValue.UnlimitedToken, StringComparison.Ordinal)
                    ? CommercialLimitValue.Unlimited
                    : CommercialLimitValue.Invalid;
            case JsonTokenType.StartObject or JsonTokenType.StartArray:
                reader.Skip();
                return CommercialLimitValue.Invalid;
            default:
                return CommercialLimitValue.Invalid;
        }
    }

    public override void Write(Utf8JsonWriter writer, CommercialLimitValue value, JsonSerializerOptions options)
    {
        if (value.IsUnlimited)
            writer.WriteStringValue(CommercialLimitValue.UnlimitedToken);
        else if (value.Value is { } number)
            writer.WriteNumberValue(number);
        else
            writer.WriteNullValue();
    }
}
