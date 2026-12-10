using System.Buffers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Zonit.Extensions.Converters;

/// <summary>
/// JSON converter for a value object written as a JSON string: reads with
/// <see cref="ISpanParsable{TSelf}.TryParse(ReadOnlySpan{char}, IFormatProvider?, out TSelf)"/>, writes
/// <see cref="object.ToString"/>.
/// </summary>
/// <typeparam name="T">The value object. Its <c>default</c> is its empty value.</typeparam>
/// <remarks>
/// <list type="bullet">
///   <item>A string is unescaped into a stack or pooled buffer and parsed from the span; text that does not
///   parse reads as <c>default(T)</c> (the type's <c>Empty</c>), never an exception.</item>
///   <item><c>null</c> is parsed as a <see langword="null"/> string, so it also reads as <c>default(T)</c>.</item>
///   <item>A number, a boolean, an object or an array throws <see cref="JsonException"/>, as
///   <see cref="Utf8JsonReader.GetString"/> does.</item>
/// </list>
/// The built-in converters for <see cref="Title"/>, <see cref="Description"/>, <see cref="Content"/>,
/// <see cref="Url"/>, <see cref="UrlPath"/>, <see cref="UrlSlug"/>, <see cref="Culture"/>, <see cref="Zone"/>
/// and <see cref="Currency"/> are this class under their own names.
/// </remarks>
public class ValueObjectJsonConverter<T> : JsonConverter<T>
    where T : struct, ISpanParsable<T>
{
    // Strings up to this many UTF-8 bytes are unescaped on the stack; longer ones use a pooled array.
    private const int StackLimit = 256;

    /// <inheritdoc />
    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            // null for a JSON null; throws for any other token, exactly as reading a string does.
            return T.TryParse(reader.GetString(), provider: null, out var fromNull) ? fromNull : default;
        }

        var length = checked((int)(reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length));

        // Unescaped text is never longer (in chars) than its encoded form (in bytes).
        char[]? rented = null;
        var buffer = length <= StackLimit
            ? stackalloc char[StackLimit]
            : (rented = ArrayPool<char>.Shared.Rent(length));

        try
        {
            var written = reader.CopyString(buffer);
            return T.TryParse(buffer[..written], provider: null, out var result) ? result : default;
        }
        finally
        {
            if (rented is not null)
            {
                rented.AsSpan(0, length).Clear(); // a URL's query can carry a token
                ArrayPool<char>.Shared.Return(rented);
            }
        }
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
        => writer.WriteStringValue(value.ToString());
}
