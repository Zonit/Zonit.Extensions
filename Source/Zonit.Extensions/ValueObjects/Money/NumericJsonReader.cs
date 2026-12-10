using System.Globalization;
using System.Text.Json;

namespace Zonit.Extensions;

/// <summary>
/// The shared read rule of the numeric value objects' JSON converters (<see cref="PriceJsonConverter"/>,
/// <see cref="MoneyJsonConverter"/>, <see cref="PercentJsonConverter"/>, <see cref="FileSizeJsonConverter"/>):
/// whatever <c>Write</c> produces reads back to the same value, and anything else throws
/// <see cref="JsonException"/> — which ASP.NET Core turns into a 400 with the property path, where a
/// silent <c>Zero</c> used to slip through as a real amount.
/// </summary>
internal static class NumericJsonReader
{
    /// <summary>
    /// Reads the current token as a <see cref="decimal"/>: a JSON number, or a string holding
    /// culture-free numeric text (<c>"19,99"</c>, <c>"-5"</c>) as <see cref="NumericInputNormalizer"/>
    /// reads it. The caller handles <see cref="JsonTokenType.Null"/> first.
    /// </summary>
    /// <exception cref="JsonException">Any other token, a number outside <see cref="decimal"/>, or text
    /// that is not a number.</exception>
    public static decimal ReadDecimal(ref Utf8JsonReader reader, string typeName)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.Number:
                if (reader.TryGetDecimal(out var number))
                    return number;

                throw new JsonException($"The JSON number is outside the range of {typeName}.");

            case JsonTokenType.String:
                if (TryGetBoundedString(ref reader, NumericInputNormalizer.MaxInputLength, out var text)
                    && NumericInputNormalizer.TryNormalize(text, out var normalized)
                    && decimal.TryParse(normalized, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed))
                {
                    return parsed;
                }

                throw new JsonException($"The JSON string is not a {typeName} number.");

            default:
                throw UnexpectedToken(reader.TokenType, typeName);
        }
    }

    /// <summary>
    /// The current string token as text, or false when its encoded form is too long to hold
    /// <paramref name="maxChars"/> characters — so an oversized payload is rejected before it is
    /// unescaped into a second copy.
    /// </summary>
    public static bool TryGetBoundedString(ref Utf8JsonReader reader, int maxChars, out string? text)
    {
        // A character is at most a 6-byte \uXXXX escape in the encoded form.
        var length = reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
        text = length > (long)maxChars * 6 ? null : reader.GetString();
        return text is not null;
    }

    /// <summary>The exception for a token the converter does not read (an object, an array, a boolean).</summary>
    public static JsonException UnexpectedToken(JsonTokenType token, string typeName)
        => new($"Cannot read {typeName} from a JSON {token}; expected a number.");
}
