using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json.Serialization;
using Zonit.Extensions.Converters;
using Zonit.Extensions.Text;

namespace Zonit.Extensions;

/// <summary>
/// Represents a title for content (articles, products, categories, etc.).
/// Maximum length of 60 UTF-16 code units, the width of its database column.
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
[TypeConverter(typeof(ValueObjectTypeConverter<Title>))]
[JsonConverter(typeof(TitleJsonConverter))]
public readonly struct Title : IEquatable<Title>, IComparable<Title>, IParsable<Title>, ISpanParsable<Title>
{
    /// <summary>
    /// Maximum allowed length for a title, in UTF-16 code units (<see cref="string.Length"/> of
    /// <see cref="Value"/>) — the unit of a SQL Server <c>nvarchar(60)</c> column, of HTML
    /// <c>maxlength</c> and of a text-field counter.
    /// </summary>
    /// <remarks>
    /// Before 11.0 the limit counted graphemes (<see cref="Length"/>), so a value with emoji or combining
    /// marks could pass and then not fit the column. Text of letters, digits and punctuation counts the
    /// same either way; an emoji counts 2 or more.
    /// </remarks>
    public const int MaxLength = 60;

    /// <summary>
    /// Minimum required length for a valid title.
    /// </summary>
    public const int MinLength = 1;

    /// <summary>
    /// Empty title instance. Equivalent to default(Title).
    /// </summary>
    public static readonly Title Empty = default;

    private readonly string? _value;

    // Precomputed grapheme count. Caching avoids a fresh `new StringInfo(_value)` walk on
    // every Length access — relevant because Length is read by validators / UI counters
    // many times for the same Title instance.
    //
    // For default(Title) this field stays 0 (no ctor runs); Length checks _value first
    // and short-circuits to 0 to keep behaviour identical to the pre-cache version.
    private readonly int _length;

    /// <summary>
    /// The title value. Never null - returns empty string for default/Empty.
    /// </summary>
    /// <remarks>
    /// This ensures that <c>default(Title).Value</c> returns <see cref="string.Empty"/> instead of null,
    /// making it safe to use in EF Core and other scenarios without null checks.
    /// </remarks>
    public string Value => _value ?? string.Empty;

    /// <summary>
    /// Indicates whether the title has a meaningful value (not empty or whitespace).
    /// </summary>
    public bool HasValue => !string.IsNullOrWhiteSpace(_value);

    /// <summary>
    /// Gets the length of the title in text elements (graphemes), correctly handling Unicode — what a
    /// reader counts. <see cref="MaxLength"/> limits <c>Value.Length</c> instead, which is equal or larger.
    /// </summary>
    /// <remarks>Precomputed in the constructor — O(1) per call.</remarks>
    public int Length => _value is null ? 0 : _length;

    /// <summary>
    /// Creates a new title with the specified value.
    /// </summary>
    /// <param name="value">Title text. Will be trimmed and have whitespace normalized.</param>
    /// <exception cref="ArgumentException">
    /// Thrown when value is null, empty, whitespace only, or exceeds <see cref="MaxLength"/> characters.
    /// </exception>
    public Title(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, nameof(value));

        var normalizedValue = Normalize(value);

        if (normalizedValue.Length < MinLength)
            throw new ArgumentException($"Title must be at least {MinLength} character long.", nameof(value));

        if (normalizedValue.Length > MaxLength)
            throw new ArgumentException($"Title cannot exceed {MaxLength} characters. Current length: {normalizedValue.Length}.", nameof(value));

        _value = normalizedValue;
        _length = new StringInfo(normalizedValue).LengthInTextElements;
    }

    // Internal trusted-input ctor used by TryCreate / parsing paths that already
    // produced a normalized value and counted its graphemes — bypasses the
    // re-normalize + StringInfo walk in the public ctor. Caller MUST guarantee
    // that the value is already trimmed/normalized and within Min/Max bounds —
    // except FromStorage, which keeps stored text past MaxLength.
    private Title(string normalizedValue, int graphemeLength, bool _)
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
    /// Converts Title to string. Returns empty string for <see cref="Empty"/>.
    /// </summary>
    public static implicit operator string(Title title) => title.Value;

    /// <summary>
    /// Converts string to Title.
    /// </summary>
    /// <param name="value">String value to convert.</param>
    /// <returns><see cref="Empty"/> for null/whitespace, otherwise a new Title instance.</returns>
    /// <exception cref="ArgumentException">Thrown when value exceeds <see cref="MaxLength"/> characters.</exception>
    public static implicit operator Title(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return Empty;

        return new Title(value);
    }

    /// <inheritdoc />
    public bool Equals(Title other)
    {
        return string.Equals(Value, other.Value, StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Title other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => Value.GetHashCode(StringComparison.Ordinal);

    /// <summary>
    /// Compares two titles for equality.
    /// </summary>
    public static bool operator ==(Title left, Title right) =>
        left.Equals(right);

    /// <summary>
    /// Compares two titles for inequality.
    /// </summary>
    public static bool operator !=(Title left, Title right) => !(left == right);

    /// <inheritdoc />
    public int CompareTo(Title other) => string.Compare(Value, other.Value, StringComparison.Ordinal);

    /// <summary>
    /// Compares two titles for less than.
    /// </summary>
    public static bool operator <(Title left, Title right) => left.CompareTo(right) < 0;

    /// <summary>
    /// Compares two titles for less than or equal.
    /// </summary>
    public static bool operator <=(Title left, Title right) => left.CompareTo(right) <= 0;

    /// <summary>
    /// Compares two titles for greater than.
    /// </summary>
    public static bool operator >(Title left, Title right) => left.CompareTo(right) > 0;

    /// <summary>
    /// Compares two titles for greater than or equal.
    /// </summary>
    public static bool operator >=(Title left, Title right) => left.CompareTo(right) >= 0;

    /// <inheritdoc />
    public override string ToString() => Value;

    /// <summary>
    /// Creates a new title from the specified value.
    /// </summary>
    /// <param name="value">Title text.</param>
    /// <returns>A new Title instance.</returns>
    /// <exception cref="ArgumentException">Thrown when value is invalid.</exception>
    public static Title Create(string value) => new(value);

    /// <summary>
    /// Reads a title that a persistence layer stored — an EF Core value converter, a repository mapping a
    /// column. Never throws, and never rejects what an earlier version wrote.
    /// </summary>
    /// <param name="value">The stored text.</param>
    /// <returns>
    /// <see cref="Empty"/> for <see langword="null"/> or blank; otherwise the text, normalized as the constructor
    /// normalizes it, without the <see cref="MaxLength"/> check.
    /// </returns>
    /// <remarks>
    /// <para>Stored records are an archive: a value that was valid when it was written must read back even after a
    /// later rule rejects it. Up to 10.x <see cref="MaxLength"/> (60) counted graphemes, so a column wider than
    /// the default or a JSON column can hold text that is longer in UTF-16 chars. It reads back unchanged, and
    /// <see cref="Value"/> writes it back unchanged, so loading and re-saving a row neither throws nor rewrites it.
    /// A row of the default <c>nvarchar(60)</c> column always fits either way.</para>
    /// <para>Use it only for reading what was stored, <b>never for user input</b>: forms, APIs, JSON and configuration
    /// go through the constructor, <see cref="TryCreate"/> or the implicit conversion, which enforce
    /// <see cref="MaxLength"/>.</para>
    /// </remarks>
    public static Title FromStorage(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return Empty;

        var normalizedValue = Normalize(value);
        return new Title(normalizedValue, new StringInfo(normalizedValue).LengthInTextElements, _: false);
    }

    /// <summary>
    /// A title for display that never fails: blank text is <see cref="Empty"/>, and text over
    /// <see cref="MaxLength"/> is cut at the last grapheme boundary that fits, so an emoji or a letter
    /// with its combining mark is never split.
    /// </summary>
    /// <remarks>
    /// For labels built from data someone else controls — an organization name in a switcher — where a
    /// shortened label still identifies the thing and an exception would cost the page. Not for input
    /// that should be rejected: use the constructor or <see cref="TryCreate(string?, out Title)"/>.
    /// </remarks>
    public static Title CreateTruncated(string? value)
    {
        if (TryCreate(value, out var title))
            return title;

        if (string.IsNullOrWhiteSpace(value))
            return Empty;

        // Normalize first so the budget is spent on characters that survive normalization.
        var normalized = Normalize(value);
        if (normalized.Length > MaxLength)
        {
            var end = 0;
            while (end < normalized.Length)
            {
                var next = end + StringInfo.GetNextTextElementLength(normalized, end);
                if (next > MaxLength)
                    break;
                end = next;
            }
            normalized = normalized[..end];
        }

        return TryCreate(normalized, out title) ? title : Empty;
    }

    /// <summary>
    /// Tries to create a title from the specified value without throwing exceptions.
    /// </summary>
    /// <param name="value">Title text.</param>
    /// <param name="title">Created title or <see cref="Empty"/> if value is invalid.</param>
    /// <returns>True if title was created successfully, false otherwise.</returns>
    public static bool TryCreate(string? value, out Title title)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            title = Empty;
            return false;
        }

        var normalizedValue = Normalize(value);

        if (normalizedValue.Length < MinLength || normalizedValue.Length > MaxLength)
        {
            title = Empty;
            return false;
        }

        // Trusted-input ctor — value is already normalized and length-checked.
        title = new Title(normalizedValue, new StringInfo(normalizedValue).LengthInTextElements, _: false);
        return true;
    }

    /// <summary>
    /// Parses a string to a Title.
    /// </summary>
    /// <param name="s">The string to parse.</param>
    /// <param name="provider">Format provider (not used).</param>
    /// <returns>Parsed Title.</returns>
    /// <exception cref="FormatException">Thrown when parsing fails.</exception>
    public static Title Parse(string s, IFormatProvider? provider)
    {
        if (TryParse(s, provider, out var result))
            return result;

        throw new FormatException($"Cannot parse '{s}' as Title. Must be between {MinLength} and {MaxLength} characters.");
    }

    /// <summary>
    /// Tries to parse a string to a Title.
    /// </summary>
    /// <param name="s">The string to parse.</param>
    /// <param name="provider">Format provider (not used).</param>
    /// <param name="result">Parsed Title or <see cref="Empty"/> if parsing fails.</param>
    /// <returns>True if parsing succeeded, false otherwise.</returns>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Title result)
        => TryCreate(s, out result);

    /// <summary>
    /// Parses a span of characters to a Title.
    /// </summary>
    /// <param name="s">The span of characters to parse.</param>
    /// <param name="provider">Format provider (not used).</param>
    /// <returns>Parsed Title.</returns>
    /// <exception cref="FormatException">Thrown when parsing fails.</exception>
    public static Title Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (TryParse(s, provider, out var result))
            return result;

        throw new FormatException($"Cannot parse as Title. Must be between {MinLength} and {MaxLength} characters.");
    }

    /// <summary>
    /// Tries to parse a span of characters to a Title.
    /// </summary>
    /// <param name="s">The span of characters to parse.</param>
    /// <param name="provider">Format provider (not used).</param>
    /// <param name="result">Parsed Title or <see cref="Empty"/> if parsing fails.</param>
    /// <returns>True if parsing succeeded, false otherwise.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Title result)
        => TryCreate(s.ToString(), out result);
}
