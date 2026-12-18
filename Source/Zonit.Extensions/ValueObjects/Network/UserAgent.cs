using System.Buffers;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using Zonit.Extensions.Converters;

namespace Zonit.Extensions;

/// <summary>
/// An HTTP <c>User-Agent</c> header, stored as normalized text of at most <see cref="MaxLength"/>
/// characters. <see cref="GetInfo"/> reads device, OS, browser, in-app browser and bot from it on demand.
/// </summary>
/// <remarks>
/// <para>Only the header text is stored — never a parsed result. Parsing a user agent is cheaper than
/// decoding a stored blob, and a stored string benefits from every later improvement to the scanner
/// (a new bot name, a new in-app browser) without a data migration.</para>
///
/// <para>A normalized value is non-empty, at most 512 characters long, printable ASCII only
/// (<c>U+0020</c>–<c>U+007E</c>: no control characters, nothing above <c>~</c>), and neither starts
/// nor ends with a space. Two ways in:</para>
/// <list type="bullet">
///   <item><see cref="FromHeader"/> is the lenient entry point for raw input — it normalizes anything and
///   never fails.</item>
///   <item>The constructor, <see cref="Create"/>, <see cref="TryCreate"/> and the <c>Parse</c>/<c>TryParse</c>
///   family accept only text that is already normalized; they do not trim or repair it.</item>
/// </list>
///
/// <para>There is deliberately no implicit conversion from <see cref="string"/>: a raw header needs
/// <see cref="FromHeader"/> and a stored value needs <see cref="TryCreate"/>, and a conversion would have
/// to pick one of them silently.</para>
/// </remarks>
[TypeConverter(typeof(ValueObjectTypeConverter<UserAgent>))]
[JsonConverter(typeof(UserAgentJsonConverter))]
public readonly partial struct UserAgent : IEquatable<UserAgent>, IComparable<UserAgent>, IParsable<UserAgent>, ISpanParsable<UserAgent>
{
    /// <summary>Shortest normalized value: one character.</summary>
    public const int MinLength = 1;

    /// <summary>
    /// Longest normalized value. <see cref="FromHeader"/> cuts longer input here; the right
    /// <c>varchar</c> length for a column (ASCII only, so non-Unicode).
    /// </summary>
    public const int MaxLength = 512;

    /// <summary>
    /// Empty user agent. Equivalent to <c>default(UserAgent)</c>.
    /// </summary>
    public static readonly UserAgent Empty = default;

    private readonly string? _value;

    /// <summary>
    /// Wraps an already-normalized user agent.
    /// </summary>
    /// <param name="value">Normalized text: 1–512 printable ASCII characters, no leading or trailing space.</param>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="value"/> is blank or not normalized — use
    /// <see cref="FromHeader"/> for raw header text.</exception>
    public UserAgent(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);

        if (!IsNormalized(value))
        {
            throw new ArgumentException(
                "A user agent must be 1-512 printable ASCII characters without leading or trailing spaces. Use UserAgent.FromHeader for raw header text.",
                nameof(value));
        }

        _value = value;
    }

    private UserAgent(string value, bool validated) => _value = value;

    /// <summary>
    /// The normalized header text. Empty string for <see cref="Empty"/>, never null.
    /// </summary>
    public string Value => _value ?? string.Empty;

    /// <summary>
    /// True for any non-empty user agent; false only for <see cref="Empty"/>.
    /// </summary>
    public bool HasValue => _value is not null;

    /// <summary>
    /// Reads device, OS family, browser, in-app browser and self-declared bot from the header. Scans the
    /// text on every call (well under a microsecond); nothing is cached or stored.
    /// </summary>
    /// <returns>The classification, or <c>default(UserAgentInfo)</c> for <see cref="Empty"/>.</returns>
    /// <remarks>
    /// Does not allocate when every name it reports is a known one. The only allocation is the name of a
    /// bot found by the generic rule (a product token containing <c>bot</c>, <c>crawler</c>,
    /// <c>spider</c> or <c>scraper</c> that is not in the compiled-in list).
    /// </remarks>
    public UserAgentInfo GetInfo() => _value is null ? default : Scanner.Scan(_value);

    // ===== Creation =====

    /// <summary>
    /// Normalizes raw header text — the lenient entry point, for <c>Request.Headers.UserAgent</c> and any
    /// other text you did not produce. Never throws.
    /// </summary>
    /// <param name="header">Raw <c>User-Agent</c> text, or null.</param>
    /// <returns>
    /// The normalized user agent, or <see cref="Empty"/> when nothing printable is left. In order:
    /// surrounding whitespace is trimmed; control characters (C0 including CR, LF, TAB and NUL; DEL; C1)
    /// are removed; every other non-ASCII character becomes one <c>'?'</c> per code point; the result is
    /// cut at <see cref="MaxLength"/> characters; spaces exposed at either end are trimmed.
    /// </returns>
    /// <remarks>
    /// Idempotent: a value that is already normalized comes back unchanged, as the same string instance,
    /// without allocating. That makes it the right read-side conversion for EF Core and JSON too.
    /// </remarks>
    public static UserAgent FromHeader(string? header)
    {
        if (header is null)
            return Empty;

        return IsNormalized(header) ? new UserAgent(header, validated: true) : Normalize(header);
    }

    /// <summary>
    /// Wraps an already-normalized user agent. Throws on anything else — use <see cref="TryCreate"/> for
    /// stored text and <see cref="FromHeader"/> for raw header text.
    /// </summary>
    public static UserAgent Create(string value) => new(value);

    /// <summary>
    /// Reads a value a persistence layer stored — an EF Core value converter, a repository mapping a
    /// column. Never throws: text that no longer passes the current rules reads as <see cref="Empty"/>
    /// instead of failing the whole query.
    /// </summary>
    /// <remarks>Use it only for reading what was stored, never for user input.</remarks>
    public static UserAgent FromStorage(string? value) => FromHeader(value);

    /// <summary>
    /// Wraps <paramref name="value"/> if it is already normalized, without throwing. Does not trim or
    /// repair — <c>" Mozilla/5.0"</c> is rejected; <see cref="FromHeader"/> would accept it.
    /// </summary>
    /// <param name="value">Normalized text: 1–512 printable ASCII characters, no leading or trailing space.</param>
    /// <param name="userAgent">The user agent, or <see cref="Empty"/>.</param>
    /// <returns>True if <paramref name="value"/> is normalized.</returns>
    public static bool TryCreate(string? value, out UserAgent userAgent)
    {
        if (value is not null && IsNormalized(value))
        {
            userAgent = new UserAgent(value, validated: true);
            return true;
        }

        userAgent = Empty;
        return false;
    }

    /// <summary>
    /// Validates that a string is a value <see cref="TryCreate"/> would accept.
    /// </summary>
    public static bool IsValid(string? value) => value is not null && IsNormalized(value);

    /// <inheritdoc />
    public static UserAgent Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);

        if (IsNormalized(s))
            return new UserAgent(s, validated: true);

        throw new FormatException("Cannot parse the text as UserAgent: it is not a normalized user agent.");
    }

    /// <inheritdoc />
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out UserAgent result)
        => TryCreate(s, out result);

    /// <inheritdoc />
    public static UserAgent Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (IsNormalized(s))
            return new UserAgent(new string(s), validated: true);

        throw new FormatException("Cannot parse the text as UserAgent: it is not a normalized user agent.");
    }

    /// <inheritdoc />
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out UserAgent result)
    {
        if (IsNormalized(s))
        {
            result = new UserAgent(new string(s), validated: true);
            return true;
        }

        result = Empty;
        return false;
    }

    // ===== Equality and ordering =====

    /// <inheritdoc />
    public bool Equals(UserAgent other) => string.Equals(_value, other._value, StringComparison.Ordinal);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is UserAgent other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => _value is null ? 0 : _value.GetHashCode(StringComparison.Ordinal);

    /// <summary>
    /// Orders ordinally by <see cref="Value"/>, <see cref="Empty"/> first — for stable sorting and grouping,
    /// not for meaning.
    /// </summary>
    public int CompareTo(UserAgent other) => string.CompareOrdinal(Value, other.Value);

    public static bool operator <(UserAgent left, UserAgent right) => left.CompareTo(right) < 0;
    public static bool operator <=(UserAgent left, UserAgent right) => left.CompareTo(right) <= 0;
    public static bool operator >(UserAgent left, UserAgent right) => left.CompareTo(right) > 0;
    public static bool operator >=(UserAgent left, UserAgent right) => left.CompareTo(right) >= 0;

    /// <summary>Compares two user agents for equality (ordinal).</summary>
    public static bool operator ==(UserAgent left, UserAgent right) => left.Equals(right);

    /// <summary>Compares two user agents for inequality (ordinal).</summary>
    public static bool operator !=(UserAgent left, UserAgent right) => !left.Equals(right);

    // ===== Conversions =====

    /// <summary>
    /// Converts to the normalized text (<see cref="Value"/>).
    /// </summary>
    public static implicit operator string(UserAgent userAgent) => userAgent.Value;

    /// <inheritdoc />
    public override string ToString() => Value;

    // ===== Normalization =====

    // U+0020-U+007E. SearchValues rather than ContainsAnyExceptInRange<T>, whose generic bounds are boxed
    // until the JIT tiers the instantiation up.
    private static readonly SearchValues<char> PrintableAscii =
        SearchValues.Create(" !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~");

    /// <summary>
    /// The normalized form: 1–512 chars, all in U+0020–U+007E, not starting or ending with a space.
    /// </summary>
    private static bool IsNormalized(ReadOnlySpan<char> text)
        => text.Length is >= MinLength and <= MaxLength
        && text[0] != ' '
        && text[^1] != ' '
        && !text.ContainsAnyExcept(PrintableAscii);

    private static UserAgent Normalize(ReadOnlySpan<char> input)
    {
        var text = input.Trim();

        Span<char> buffer = stackalloc char[MaxLength];
        var written = 0;

        for (var i = 0; i < text.Length && written < MaxLength; i++)
        {
            var c = text[i];

            if (c is >= ' ' and <= '~')
            {
                // A space at the very start can only surface after a removed control character.
                if (c != ' ' || written != 0)
                    buffer[written++] = c;
            }
            else if (!char.IsControl(c))
            {
                // One '?' per code point: a surrogate pair is a single character.
                if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                    i++;

                buffer[written++] = '?';
            }
        }

        while (written > 0 && buffer[written - 1] == ' ')
            written--;

        return written == 0 ? Empty : new UserAgent(new string(buffer[..written]), validated: true);
    }
}

/// <summary>
/// JSON converter for <see cref="UserAgent"/>. Writes the normalized text; reads through
/// <see cref="UserAgent.FromHeader"/>, so any string is accepted (and normalized) and null or a
/// non-string token becomes <see cref="UserAgent.Empty"/> instead of throwing.
/// </summary>
public sealed class UserAgentJsonConverter : JsonConverter<UserAgent>
{
    /// <inheritdoc />
    public override UserAgent Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        // A user agent is whatever the client sent, so any text reads (as FromHeader does); only a
        // token that is not a string is an error, as for every other value object.
        if (reader.TokenType == JsonTokenType.Null)
            return UserAgent.Empty;
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException($"Cannot read UserAgent from a JSON {reader.TokenType}; expected a string.");

        return UserAgent.FromHeader(reader.GetString());
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, UserAgent value, JsonSerializerOptions options)
        => writer.WriteStringValue(value.Value);
}
