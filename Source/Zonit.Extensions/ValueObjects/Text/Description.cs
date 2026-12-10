using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json.Serialization;
using Zonit.Extensions.Converters;
using Zonit.Extensions.Text;

namespace Zonit.Extensions;

/// <summary>
/// Represents a description for content (articles, products, categories, etc.).
/// Maximum length of 160 UTF-16 code units, the width of its database column.
/// </summary>
/// <remarks>
/// This is a DDD value object designed for:
/// <list type="bullet">
///   <item>Entity Framework Core (value object mapping)</item>
///   <item>Blazor form validation (via TypeConverter)</item>
///   <item>JSON serialization (via JsonConverter)</item>
///   <item>Model binding in ASP.NET Core</item>
/// </list>
/// </remarks>
[TypeConverter(typeof(ValueObjectTypeConverter<Description>))]
[JsonConverter(typeof(DescriptionJsonConverter))]
public readonly struct Description : IEquatable<Description>, IComparable<Description>, IParsable<Description>, ISpanParsable<Description>
{
    /// <summary>
    /// Maximum allowed length for a description, in UTF-16 code units (<see cref="string.Length"/> of
    /// <see cref="Value"/>) — the unit of a SQL Server <c>nvarchar(160)</c> column, of HTML
    /// <c>maxlength</c> and of a text-field counter.
    /// </summary>
    /// <remarks>
    /// Before 11.0 the limit counted graphemes (<see cref="Length"/>), so a value with emoji or combining
    /// marks could pass and then not fit the column. Text of letters, digits and punctuation counts the
    /// same either way; an emoji counts 2 or more.
    /// </remarks>
    public const int MaxLength = 160;

    /// <summary>
    /// Minimum required length for a valid description.
    /// </summary>
    public const int MinLength = 1;

    /// <summary>
    /// Empty description instance. Equivalent to default(Description).
    /// </summary>
    public static readonly Description Empty = default;

    private readonly string? _value;

    // Precomputed grapheme count, as in Title: Length is read by validators and UI counters many
    // times for the same instance, and a StringInfo walk per read is wasted work. default(Description)
    // leaves it 0; Length checks _value first.
    private readonly int _length;

    /// <summary>
    /// The description value. Never null - returns empty string for default/Empty.
    /// </summary>
    /// <remarks>
    /// This ensures that <c>default(Description).Value</c> returns <see cref="string.Empty"/> instead of null,
    /// making it safe to use in EF Core and other scenarios without null checks.
    /// </remarks>
    public string Value => _value ?? string.Empty;

    /// <summary>
    /// Indicates whether the description has a meaningful value (not empty or whitespace).
    /// </summary>
    public bool HasValue => !string.IsNullOrWhiteSpace(_value);

    /// <summary>
    /// Gets the length of the description in text elements (graphemes), correctly handling Unicode — what a
    /// reader counts. <see cref="MaxLength"/> limits <c>Value.Length</c> instead, which is equal or larger.
    /// </summary>
    /// <remarks>Precomputed in the constructor — O(1) per call.</remarks>
    public int Length => _value is null ? 0 : _length;

    /// <summary>
    /// Creates a new description with the specified value.
    /// </summary>
    /// <param name="value">Description text. Will be trimmed and have whitespace normalized.</param>
    /// <exception cref="ArgumentException">
    /// Thrown when value is null, empty, whitespace only, or exceeds <see cref="MaxLength"/> characters.
    /// </exception>
    public Description(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, nameof(value));

        var normalizedValue = Normalize(value);

        if (normalizedValue.Length < MinLength)
            throw new ArgumentException($"Description must be at least {MinLength} character long.", nameof(value));

        if (normalizedValue.Length > MaxLength)
            throw new ArgumentException($"Description cannot exceed {MaxLength} characters. Current length: {normalizedValue.Length}.", nameof(value));

        _value = normalizedValue;
        _length = new StringInfo(normalizedValue).LengthInTextElements;
    }

    // Trusted-input ctor for TryCreate, which has already normalized the value, checked its length
    // and counted its graphemes — skips the second Normalize + StringInfo walk of the public ctor —
    // and for FromStorage, which keeps stored text past MaxLength.
    private Description(string normalizedValue, int graphemeLength, bool _)
    {
        _value = normalizedValue;
        _length = graphemeLength;
    }

    /// <summary>
    /// Normalizes the input string: trims and collapses multiple whitespace characters into single spaces.
    /// </summary>
    private static string Normalize(string value)
        => value.Trim().NormalizeWhitespace();

    /// <summary>
    /// Converts Description to string. Returns empty string for <see cref="Empty"/>.
    /// </summary>
    public static implicit operator string(Description description) => description.Value;

    /// <summary>
    /// Converts string to Description.
    /// </summary>
    /// <param name="value">String value to convert.</param>
    /// <returns><see cref="Empty"/> for null/whitespace, otherwise a new Description instance.</returns>
    /// <exception cref="ArgumentException">Thrown when value exceeds <see cref="MaxLength"/> characters.</exception>
    public static implicit operator Description(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return Empty;

        return new Description(value);
    }

    /// <inheritdoc />
    public bool Equals(Description other)
    {
        return string.Equals(Value, other.Value, StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Description other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => Value.GetHashCode(StringComparison.Ordinal);

    /// <summary>
    /// Compares two descriptions for equality.
    /// </summary>
    public static bool operator ==(Description left, Description right) =>
        left.Equals(right);

    /// <summary>
    /// Compares two descriptions for inequality.
    /// </summary>
    public static bool operator !=(Description left, Description right) => !(left == right);

    /// <inheritdoc />
    public int CompareTo(Description other) => string.Compare(Value, other.Value, StringComparison.Ordinal);

    /// <summary>
    /// Compares two descriptions for less than.
    /// </summary>
    public static bool operator <(Description left, Description right) => left.CompareTo(right) < 0;

    /// <summary>
    /// Compares two descriptions for less than or equal.
    /// </summary>
    public static bool operator <=(Description left, Description right) => left.CompareTo(right) <= 0;

    /// <summary>
    /// Compares two descriptions for greater than.
    /// </summary>
    public static bool operator >(Description left, Description right) => left.CompareTo(right) > 0;

    /// <summary>
    /// Compares two descriptions for greater than or equal.
    /// </summary>
    public static bool operator >=(Description left, Description right) => left.CompareTo(right) >= 0;

    /// <inheritdoc />
    public override string ToString() => Value;

    /// <summary>
    /// Creates a new description from the specified value.
    /// </summary>
    /// <param name="value">Description text.</param>
    /// <returns>A new Description instance.</returns>
    /// <exception cref="ArgumentException">Thrown when value is invalid.</exception>
    public static Description Create(string value) => new(value);

    /// <summary>
    /// Reads a description that a persistence layer stored — an EF Core value converter, a repository mapping a
    /// column. Never throws, and never rejects what an earlier version wrote.
    /// </summary>
    /// <param name="value">The stored text.</param>
    /// <returns>
    /// <see cref="Empty"/> for <see langword="null"/> or blank; otherwise the text, normalized as the constructor
    /// normalizes it, without the <see cref="MaxLength"/> check.
    /// </returns>
    /// <remarks>
    /// <para>Stored records are an archive: a value that was valid when it was written must read back even after a
    /// later rule rejects it. Up to 10.x <see cref="MaxLength"/> (160) counted graphemes, so a column wider than
    /// the default or a JSON column can hold text that is longer in UTF-16 chars. It reads back unchanged, and
    /// <see cref="Value"/> writes it back unchanged, so loading and re-saving a row neither throws nor rewrites it.
    /// A row of the default <c>nvarchar(160)</c> column always fits either way.</para>
    /// <para>Use it only for reading what was stored, <b>never for user input</b>: forms, APIs, JSON and configuration
    /// go through the constructor, <see cref="TryCreate"/> or the implicit conversion, which enforce
    /// <see cref="MaxLength"/>.</para>
    /// </remarks>
    public static Description FromStorage(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return Empty;

        var normalizedValue = Normalize(value);
        return new Description(normalizedValue, new StringInfo(normalizedValue).LengthInTextElements, _: false);
    }

    /// <summary>
    /// Tries to create a description from the specified value without throwing exceptions.
    /// </summary>
    /// <param name="value">Description text.</param>
    /// <param name="description">Created description or <see cref="Empty"/> if value is invalid.</param>
    /// <returns>True if description was created successfully, false otherwise.</returns>
    public static bool TryCreate(string? value, out Description description)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            description = Empty;
            return false;
        }

        var normalizedValue = Normalize(value);

        if (normalizedValue.Length < MinLength || normalizedValue.Length > MaxLength)
        {
            description = Empty;
            return false;
        }

        // Trusted-input ctor — value is already normalized and length-checked.
        description = new Description(normalizedValue, new StringInfo(normalizedValue).LengthInTextElements, _: false);
        return true;
    }

    /// <summary>
    /// Parses a string to a Description.
    /// </summary>
    /// <param name="s">The string to parse.</param>
    /// <param name="provider">Format provider (not used).</param>
    /// <returns>Parsed Description.</returns>
    /// <exception cref="FormatException">Thrown when parsing fails.</exception>
    public static Description Parse(string s, IFormatProvider? provider)
    {
        if (TryParse(s, provider, out var result))
            return result;

        throw new FormatException($"Cannot parse '{s}' as Description. Must be between {MinLength} and {MaxLength} characters.");
    }

    /// <summary>
    /// Tries to parse a string to a Description.
    /// </summary>
    /// <param name="s">The string to parse.</param>
    /// <param name="provider">Format provider (not used).</param>
    /// <param name="result">Parsed Description or <see cref="Empty"/> if parsing fails.</param>
    /// <returns>True if parsing succeeded, false otherwise.</returns>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Description result)
        => TryCreate(s, out result);

    /// <summary>
    /// Parses a span of characters to a Description.
    /// </summary>
    /// <param name="s">The span of characters to parse.</param>
    /// <param name="provider">Format provider (not used).</param>
    /// <returns>Parsed Description.</returns>
    /// <exception cref="FormatException">Thrown when parsing fails.</exception>
    public static Description Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (TryParse(s, provider, out var result))
            return result;

        throw new FormatException($"Cannot parse as Description. Must be between {MinLength} and {MaxLength} characters.");
    }

    /// <summary>
    /// Tries to parse a span of characters to a Description.
    /// </summary>
    /// <param name="s">The span of characters to parse.</param>
    /// <param name="provider">Format provider (not used).</param>
    /// <param name="result">Parsed Description or <see cref="Empty"/> if parsing fails.</param>
    /// <returns>True if parsing succeeded, false otherwise.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Description result)
        => TryCreate(s.ToString(), out result);
}
