using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using Zonit.Extensions.Converters;

namespace Zonit.Extensions;

/// <summary>
/// A validated slug: lower-case ASCII letters and digits in runs joined by single hyphens
/// (<c>"gold"</c>, <c>"brent-crude"</c>, <c>"sp-500"</c>), at most <see cref="MaxLength"/> characters.
/// For keys and references that must match exactly.
/// </summary>
/// <remarks>
/// <para>Validate-only. The input must already match <c>^[a-z0-9]+(-[a-z0-9]+)*$</c>; nothing is
/// trimmed, lower-cased or transliterated, so <c>"Gold"</c>, <c>" gold"</c>, <c>"gold-"</c> and
/// <c>"złoto"</c> are rejected, not repaired. That is the difference from <see cref="UrlSlug"/>, which
/// rewrites any text into a slug — right for building an address from a title, wrong for a stored
/// reference to another module's key, where a silently rewritten value would look like a match.</para>
/// <para><b>Slug or UrlSlug.</b> Use <see cref="Slug"/> for a value stored and compared exactly as it
/// stands — a key, a reference to a key another module owns, a route value you look up. Use
/// <see cref="UrlSlug"/> to generate the address of a page from its title; it transforms whatever it is
/// given, and making the result unique is the caller's job.</para>
/// <para>To generate one from free text, use <see cref="FromText"/>: UrlSlug's transliteration, then
/// this type's rules.</para>
/// <para>Checked with a character loop, not a regular expression.</para>
/// </remarks>
[TypeConverter(typeof(ValueObjectTypeConverter<Slug>))]
[JsonConverter(typeof(SlugJsonConverter))]
public readonly struct Slug : IEquatable<Slug>, IComparable<Slug>, IParsable<Slug>, ISpanParsable<Slug>
{
    /// <summary>Shortest slug: one letter or digit.</summary>
    public const int MinLength = 1;

    /// <summary>
    /// Longest slug, in characters — every one of them ASCII, so also bytes. The right
    /// <c>varchar</c> length for a column.
    /// </summary>
    public const int MaxLength = 120;

    /// <summary>
    /// Empty slug. Equivalent to <c>default(Slug)</c>.
    /// </summary>
    public static readonly Slug Empty = default;

    private readonly string? _value;

    /// <summary>
    /// Validates <paramref name="value"/> as a slug and wraps it unchanged.
    /// </summary>
    /// <param name="value">Lower-case ASCII letters and digits joined by single hyphens, 1–120 characters.</param>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="value"/> is not a slug.</exception>
    public Slug(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (!IsSlug(value))
            throw new ArgumentException(Describe(value), nameof(value));

        _value = value;
    }

    // For values IsSlug has already accepted; the flag only tells this overload apart.
    private Slug(string value, bool validated) => _value = value;

    /// <summary>
    /// The slug. Empty string for <see cref="Empty"/>, never null.
    /// </summary>
    public string Value => _value ?? string.Empty;

    /// <summary>
    /// True for any valid slug; false only for <see cref="Empty"/>.
    /// </summary>
    public bool HasValue => _value is not null;

    // ===== Creation =====

    /// <summary>
    /// Validates <paramref name="value"/>. Throws on invalid input — use <see cref="TryCreate"/> for
    /// untrusted text.
    /// </summary>
    public static Slug Create(string value) => new(value);

    /// <summary>
    /// Reads a value a persistence layer stored — an EF Core value converter, a repository mapping a
    /// column. Never throws: text that no longer passes the current rules reads as <see cref="Empty"/>
    /// instead of failing the whole query.
    /// </summary>
    /// <remarks>Use it only for reading what was stored, never for user input.</remarks>
    public static Slug FromStorage(string? value) => TryCreate(value, out var stored) ? stored : Empty;

    /// <summary>
    /// Validates <paramref name="value"/> as a slug without throwing. Nothing is trimmed or changed.
    /// </summary>
    /// <param name="value">The candidate slug.</param>
    /// <param name="slug">The slug, or <see cref="Empty"/>.</param>
    /// <returns>True if <paramref name="value"/> is a slug as it stands.</returns>
    public static bool TryCreate(string? value, out Slug slug)
    {
        if (value is not null && IsSlug(value))
        {
            slug = new Slug(value, validated: true);
            return true;
        }

        slug = Empty;
        return false;
    }

    /// <summary>
    /// Whether <paramref name="value"/> is a slug as it stands — what <see cref="TryCreate"/> accepts.
    /// </summary>
    public static bool IsValid([NotNullWhen(true)] string? value) => value is not null && IsSlug(value);

    /// <summary>
    /// Generates a slug from free text — a title, a name — with the same transliteration
    /// <see cref="UrlSlug"/> uses: accents folded (<c>"Zażółć gęślą"</c> → <c>"zazolc-gesla"</c>), letters
    /// lower-cased, runs of spaces and hyphens become one hyphen, everything else is dropped.
    /// Text longer than <see cref="MaxLength"/> is cut at the last hyphen that fits.
    /// </summary>
    /// <remarks>
    /// Use it to <em>create</em> a key, then store and compare the result. Never use it to read a key
    /// someone else made: <c>FromText("Gold")</c> is <c>"gold"</c>, which is exactly the silent rewrite
    /// <see cref="Slug(string)"/> refuses.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException">No letter or digit survives (<c>"!!!"</c>, <c>"日本"</c>).</exception>
    public static Slug FromText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        if (!TryFromText(text, out var slug))
            throw new ArgumentException("The text contains no letter or digit a slug can be made from.", nameof(text));

        return slug;
    }

    /// <summary>
    /// Generates a slug from free text like <see cref="FromText"/>, without throwing.
    /// </summary>
    /// <returns>False for null or blank text, or when no letter or digit survives.</returns>
    public static bool TryFromText(string? text, out Slug slug)
    {
        slug = Empty;

        if (string.IsNullOrWhiteSpace(text))
            return false;

        var generated = UrlSlug.Generate(text, MaxLength);
        if (!IsSlug(generated))
            return false;

        slug = new Slug(generated, validated: true);
        return true;
    }

    /// <inheritdoc />
    public static Slug Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);

        if (TryCreate(s, out var result))
            return result;

        throw new FormatException($"Cannot parse '{(s.Length > MaxLength ? s[..MaxLength] + "…" : s)}' as Slug.");
    }

    /// <inheritdoc />
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Slug result)
        => TryCreate(s, out result);

    /// <inheritdoc />
    public static Slug Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (TryParse(s, provider, out var result))
            return result;

        throw new FormatException("Cannot parse as Slug.");
    }

    /// <summary>
    /// Validates a span; allocates the string only when it is a slug.
    /// </summary>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Slug result)
    {
        if (IsSlug(s))
        {
            result = new Slug(new string(s), validated: true);
            return true;
        }

        result = Empty;
        return false;
    }

    // ===== Equality and ordering =====

    /// <inheritdoc />
    public bool Equals(Slug other) => string.Equals(_value, other._value, StringComparison.Ordinal);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Slug other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => Value.GetHashCode(StringComparison.Ordinal);

    /// <summary>
    /// Ordinal order, <see cref="Empty"/> first.
    /// </summary>
    public int CompareTo(Slug other) => string.CompareOrdinal(Value, other.Value);

    /// <summary>Compares two slugs for equality (ordinal).</summary>
    public static bool operator ==(Slug left, Slug right) => left.Equals(right);

    /// <summary>Compares two slugs for inequality.</summary>
    public static bool operator !=(Slug left, Slug right) => !left.Equals(right);

    /// <summary>Ordinal order; see <see cref="CompareTo"/>.</summary>
    public static bool operator <(Slug left, Slug right) => left.CompareTo(right) < 0;

    /// <summary>Ordinal order; see <see cref="CompareTo"/>.</summary>
    public static bool operator <=(Slug left, Slug right) => left.CompareTo(right) <= 0;

    /// <summary>Ordinal order; see <see cref="CompareTo"/>.</summary>
    public static bool operator >(Slug left, Slug right) => left.CompareTo(right) > 0;

    /// <summary>Ordinal order; see <see cref="CompareTo"/>.</summary>
    public static bool operator >=(Slug left, Slug right) => left.CompareTo(right) >= 0;

    // ===== Conversions =====

    /// <summary>
    /// Converts to the slug text (<see cref="Value"/>).
    /// </summary>
    public static implicit operator string(Slug slug) => slug.Value;

    /// <summary>
    /// Takes a <see cref="UrlSlug"/>'s value as a slug. A UrlSlug's value is always in slug form, but it can
    /// be up to <see cref="UrlSlug.MaxLength"/> (200) characters. <see cref="UrlSlug.Empty"/> becomes
    /// <see cref="Empty"/>.
    /// </summary>
    /// <exception cref="ArgumentException">The UrlSlug is longer than <see cref="MaxLength"/>.</exception>
    public static explicit operator Slug(UrlSlug slug) => slug.HasValue ? new Slug(slug.Value) : Empty;

    /// <summary>
    /// Converts to a <see cref="UrlSlug"/>. A valid slug is already what UrlSlug produces, so the value
    /// is unchanged. <see cref="Empty"/> becomes <see cref="UrlSlug.Empty"/>.
    /// </summary>
    public static explicit operator UrlSlug(Slug slug) => slug.HasValue ? new UrlSlug(slug.Value) : UrlSlug.Empty;

    /// <inheritdoc />
    public override string ToString() => Value;

    // ===== Rules =====

    /// <summary><c>^[a-z0-9]+(-[a-z0-9]+)*$</c>, 1–<see cref="MaxLength"/> characters.</summary>
    private static bool IsSlug(ReadOnlySpan<char> value)
    {
        if (value.IsEmpty || value.Length > MaxLength)
            return false;

        // Starts "after a hyphen", so a leading hyphen fails like a doubled one.
        var afterHyphen = true;
        foreach (var c in value)
        {
            if (c == '-')
            {
                if (afterHyphen)
                    return false;

                afterHyphen = true;
            }
            else if (char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c))
            {
                afterHyphen = false;
            }
            else
            {
                return false;
            }
        }

        return !afterHyphen;
    }

    private static string Describe(string value)
    {
        if (value.Length == 0)
            return "A slug cannot be empty.";

        if (value.Length > MaxLength)
            return $"A slug cannot exceed {MaxLength} characters; this one has {value.Length}.";

        return $"'{value}' is not a slug: use lower-case ASCII letters and digits joined by single hyphens " +
               "(\"brent-crude\"), with nothing to trim. Slug.FromText generates one from free text.";
    }
}

/// <summary>
/// JSON converter for <see cref="Slug"/>. Writes the slug as a string (<c>""</c> for
/// <see cref="Slug.Empty"/>); reads leniently — null, non-string tokens and text that is not a slug as
/// it stands become <see cref="Slug.Empty"/> instead of throwing. Nothing is repaired on the way in.
/// </summary>
public sealed class SlugJsonConverter : JsonConverter<Slug>
{
    // A slug is at most 120 ASCII characters; even fully \u-escaped that is 720 bytes.
    private const int MaxEncodedLength = Slug.MaxLength * 6;

    /// <inheritdoc />
    public override Slug Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        // One policy for every value object: null and blank text are Empty, anything else that is
        // not a valid value is a JsonException (a 400), never a silent Empty.
        if (reader.TokenType == JsonTokenType.Null)
            return Slug.Empty;
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException($"Cannot read Slug from a JSON {reader.TokenType}; expected a string.");

        var length = reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
        if (length > MaxEncodedLength)
            throw new JsonException("Invalid Slug: the text is too long.");

        // Unescaped text is never longer (in chars) than its encoded form (in bytes).
        Span<char> buffer = stackalloc char[(int)length];
        var written = reader.CopyString(buffer);
        var text = buffer[..written];
        if (text.IsWhiteSpace())
            return Slug.Empty;

        return Slug.TryParse(text, null, out var slug) ? slug : throw new JsonException("Invalid Slug.");
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, Slug value, JsonSerializerOptions options)
        => writer.WriteStringValue(value.Value);
}
