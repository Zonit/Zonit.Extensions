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
///   <item>A string is unescaped into a stack or pooled buffer and parsed from the span.</item>
///   <item><c>null</c>, <c>""</c> and blank text read as <c>default(T)</c> (the type's <c>Empty</c>).</item>
///   <item>Text that does not parse throws <see cref="JsonException"/> — a 400 in ASP.NET Core — instead of
///   reading as <c>Empty</c>: a 70-character title in an API body is a validation error, not a silent
///   blank. A value stored with <c>FromStorage</c> past today's rules is read back from the database
///   that way, not through JSON.</item>
///   <item>A number, a boolean, an object or an array throws <see cref="JsonException"/>.</item>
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
        if (reader.TokenType == JsonTokenType.Null)
            return default;
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException($"Cannot read {typeof(T).Name} from a JSON {reader.TokenType}; expected a string.");

        var length = checked((int)(reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length));

        // Unescaped text is never longer (in chars) than its encoded form (in bytes).
        char[]? rented = null;
        var buffer = length <= StackLimit
            ? stackalloc char[StackLimit]
            : (rented = ArrayPool<char>.Shared.Rent(length));

        try
        {
            var written = reader.CopyString(buffer);
            var text = buffer[..written];
            if (text.IsWhiteSpace())
                return default;

            return T.TryParse(text, provider: null, out var result)
                ? result
                : throw new JsonException($"Invalid {typeof(T).Name}.");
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
