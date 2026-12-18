using Diacritics.Extensions;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json.Serialization;
using Zonit.Extensions.Converters;

namespace Zonit.Extensions;

/// <summary>
/// A URL slug <b>generated</b> from text — a title, a name: accents folded, lower-cased, words joined
/// by single hyphens, at most <see cref="MaxLength"/> characters (<c>"Zażółć gęślą!"</c> →
/// <c>"zazolc-gesla"</c>). For building an address; for a key that must match exactly, use
/// <see cref="Slug"/>.
/// </summary>
/// <remarks>
/// <para><b>Transforms, never validates.</b> The constructors, the implicit conversion,
/// <see cref="TryCreate"/>, JSON and model binding all rewrite what they are given: <c>"Gold"</c>
/// becomes <c>"gold"</c>, punctuation is dropped, text longer than <see cref="MaxLength"/> is cut at the
/// last hyphen that fits. Only text from which no letter or digit survives (<c>"!!!"</c>,
/// <c>"日本語"</c>) yields <see cref="Empty"/>, and <see cref="TryCreate"/> reports it as
/// <see langword="false"/>.</para>
/// <para><b>UrlSlug or <see cref="Slug"/>.</b> Use <see cref="UrlSlug"/> to make the address of a page
/// from its title. Use <see cref="Slug"/> for a value that is stored and compared as it stands — a key,
/// a reference to another module's key, a route value you look up: <see cref="Slug"/> validates and
/// never transforms, so <c>"Gold"</c> is an error instead of a silent match for <c>"gold"</c>.
/// <see cref="Slug.FromText"/> runs this type's transliteration when such a key has to be created.</para>
/// <para><b>Uniqueness is the caller's job.</b> Two titles can produce the same slug. The
/// <see cref="UrlSlug(string, Func{string, List{string}})"/> constructor appends <c>-1</c>,
/// <c>-2</c>, … against the slugs you pass it; keep a unique index in the store as the final guard.</para>
/// </remarks>
[TypeConverter(typeof(ValueObjectTypeConverter<UrlSlug>))]
[JsonConverter(typeof(UrlSlugJsonConverter))]
public readonly struct UrlSlug : IEquatable<UrlSlug>, IComparable<UrlSlug>, IParsable<UrlSlug>, ISpanParsable<UrlSlug>
{
    /// <summary>
    /// Empty UrlSlug instance. Equivalent to default(UrlSlug).
    /// </summary>
    public static readonly UrlSlug Empty = default;

    /// <summary>
    /// Longest slug, in characters (all ASCII, so also bytes): 200, the column width
    /// <c>Zonit.Database</c> (and <c>Zonit.Extensions.Databases</c> before it) maps a <see cref="UrlSlug"/> to. Longer text is cut at
    /// the last hyphen that fits (a single longer word is cut hard); a uniqueness suffix stays within it too.
    /// </summary>
    /// <remarks>
    /// The limit is the column width, not <see cref="Slug.MaxLength"/> (120), because a read runs the same
    /// generation as a write: a lower limit would cut a slug an earlier version stored, so the page would no
    /// longer be found by its own address, and an update that writes every column would store the cut value.
    /// A <see cref="UrlSlug"/> longer than <see cref="Slug.MaxLength"/> does not convert to a <see cref="Slug"/>.
    /// </remarks>
    public const int MaxLength = 200;

    private readonly string? _value;

    /// <summary>
    /// The slug value. Never null - returns empty string for default/Empty.
    /// </summary>
    /// <remarks>
    /// This ensures that <c>default(UrlSlug).Value</c> returns <see cref="string.Empty"/> instead of null,
    /// making it safe to use in EF Core and other scenarios without null checks.
    /// </remarks>
    public string Value => _value ?? string.Empty;

    /// <summary>
    /// Indicates whether the slug has a meaningful value (not empty or whitespace).
    /// </summary>
    public bool HasValue => !string.IsNullOrWhiteSpace(_value);

    /// <summary>
    /// Generates a slug from <paramref name="value"/>. Never fails for non-null input: when no letter
    /// or digit survives (<c>"!!!"</c>) the result is <see cref="Empty"/> — use <see cref="TryCreate"/>
    /// to have that reported.
    /// </summary>
    /// <param name="value">Text to transform into a slug.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="value"/> is null.</exception>
    public UrlSlug(string value)
    {
        ArgumentNullException.ThrowIfNull(value, nameof(value));

        var generated = Generate(value);
        _value = generated.Length == 0 ? null : generated;
    }

    /// <summary>
    /// Generates a slug from <paramref name="value"/> and makes it unique against the slugs
    /// <paramref name="getExistingUrls"/> returns, by appending <c>-1</c>, <c>-2</c>, … The suffixed slug
    /// stays within <see cref="MaxLength"/>: when it would not fit, the base is cut at a hyphen first.
    /// </summary>
    /// <param name="value">Text to transform into a slug.</param>
    /// <param name="getExistingUrls">Given a base slug, returns the existing slugs that start with it.
    /// Called with the generated slug; called again with a shorter base only when a suffix forces the
    /// base to be cut; not called when nothing survives (the result is then <see cref="Empty"/>).</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="value"/> or <paramref name="getExistingUrls"/> is null.</exception>
    public UrlSlug(string value, Func<string, List<string>> getExistingUrls)
    {
        ArgumentNullException.ThrowIfNull(value, nameof(value));
        ArgumentNullException.ThrowIfNull(getExistingUrls, nameof(getExistingUrls));

        var unique = EnsureUniqueSlug(Generate(value), getExistingUrls);
        _value = unique.Length == 0 ? null : unique;
    }

    /// <summary>
    /// The full generation: transliteration, then cut to <paramref name="maxLength"/>. Also what
    /// <see cref="Slug.FromText"/> runs (with <see cref="Slug.MaxLength"/>), so the two produce the same slug
    /// for text that fits both.
    /// </summary>
    internal static string Generate(string value, int maxLength = MaxLength) => Shorten(CreateSlug(value), maxLength);

    /// <summary>
    /// Transliterates text into slug form, without a length limit.
    /// </summary>
    /// <remarks>
    /// One pass over the folded text. It applies the rules the earlier pipeline of three regexes, a
    /// lower-casing and a trim applied, with the same result: ASCII letters (lower-cased) and digits are
    /// kept; a run of spaces and hyphens becomes one hyphen between words and nothing at either end;
    /// every other character is dropped without separating words (<c>"a!b"</c> → <c>"ab"</c>, but
    /// <c>"a ! b"</c> → <c>"a-b"</c>). Tabs and line breaks are "other" characters here, as they were:
    /// the regexes removed them before looking for whitespace.
    /// </remarks>
    private static string CreateSlug(string value)
    {
        var text = value.Trim().RemoveDiacritics();

        // Never longer than the text: every hyphen written stands for at least one space or hyphen read.
        var buffer = text.Length <= 256 ? stackalloc char[256] : new char[text.Length];
        var length = 0;
        var separator = false;

        foreach (var c in text)
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                if (separator && length > 0)
                    buffer[length++] = '-';

                separator = false;
                buffer[length++] = char.IsAsciiLetterUpper(c) ? (char)(c | 0x20) : c;
            }
            else if (c is ' ' or '-')
            {
                separator = true;
            }
        }

        return new string(buffer[..length]);
    }

    /// <summary>
    /// Cuts a slug to <paramref name="maxLength"/> at the last hyphen that fits; a single word longer
    /// than that is cut hard. The input is already in slug form (no leading, trailing or doubled hyphen).
    /// </summary>
    private static string Shorten(string slug, int maxLength)
    {
        if (slug.Length <= maxLength)
            return slug;

        // A hyphen right after the cut means the cut already falls between words.
        if (slug[maxLength] == '-')
            return slug[..maxLength];

        var head = slug.AsSpan(0, maxLength);
        var hyphen = head.LastIndexOf('-');
        return hyphen > 0 ? new string(head[..hyphen]) : new string(head);
    }

    /// <summary>
    /// Ensures uniqueness of the slug in the context of existing slugs.
    /// </summary>
    private static string EnsureUniqueSlug(string baseSlug, Func<string, List<string>> getExistingUrls)
    {
        // Nothing survived: there is no address to make unique, and asking the store for the slugs
        // that start with "" would fetch all of them.
        if (baseSlug.Length == 0)
            return baseSlug;

        var existingUrls = getExistingUrls(baseSlug);

        if (existingUrls.Count == 0 || !existingUrls.Contains(baseSlug))
        {
            return baseSlug;
        }

        var queriedBase = baseSlug;

        for (var suffix = 1; ; suffix++)
        {
            var tail = "-" + suffix.ToString(CultureInfo.InvariantCulture);
            var head = Shorten(baseSlug, MaxLength - tail.Length);

            if (!string.Equals(head, queriedBase, StringComparison.Ordinal))
            {
                // The suffix forced a shorter base, which has its own taken slugs.
                existingUrls = getExistingUrls(head);
                queriedBase = head;
            }

            var uniqueSlug = head + tail;
            if (!existingUrls.Contains(uniqueSlug))
                return uniqueSlug;
        }
    }

    /// <summary>
    /// Converts UrlSlug to string. Returns empty string for <see cref="Empty"/>.
    /// </summary>
    public static implicit operator string(UrlSlug slug) => slug.Value;

    /// <summary>
    /// Generates a UrlSlug from text. Never throws: <see cref="Empty"/> for null, whitespace, or text
    /// from which nothing survives.
    /// </summary>
    public static implicit operator UrlSlug(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return Empty;

        return new UrlSlug(value);
    }

    /// <inheritdoc />
    public bool Equals(UrlSlug other)
    {
        return string.Equals(Value, other.Value, StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is UrlSlug other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => Value.GetHashCode(StringComparison.Ordinal);

    /// <summary>
    /// Compares two slugs for equality.
    /// </summary>
    public static bool operator ==(UrlSlug left, UrlSlug right) => left.Equals(right);

    /// <summary>
    /// Compares two slugs for inequality.
    /// </summary>
    public static bool operator !=(UrlSlug left, UrlSlug right) => !(left == right);

    /// <inheritdoc />
    public int CompareTo(UrlSlug other) => string.Compare(Value, other.Value, StringComparison.Ordinal);

    /// <summary>
    /// Compares two slugs for less than.
    /// </summary>
    public static bool operator <(UrlSlug left, UrlSlug right) => left.CompareTo(right) < 0;

    /// <summary>
    /// Compares two slugs for less than or equal.
    /// </summary>
    public static bool operator <=(UrlSlug left, UrlSlug right) => left.CompareTo(right) <= 0;

    /// <summary>
    /// Compares two slugs for greater than.
    /// </summary>
    public static bool operator >(UrlSlug left, UrlSlug right) => left.CompareTo(right) > 0;

    /// <summary>
    /// Compares two slugs for greater than or equal.
    /// </summary>
    public static bool operator >=(UrlSlug left, UrlSlug right) => left.CompareTo(right) >= 0;

    /// <inheritdoc />
    public override string ToString() => Value;

    /// <summary>
    /// Generates a slug from the specified text, like the constructor.
    /// </summary>
    public static UrlSlug Create(string value) => new(value);

    /// <summary>
    /// Reads a value a persistence layer stored — an EF Core value converter, a repository mapping a
    /// column. Never throws: text that no longer passes the current rules reads as <see cref="Empty"/>
    /// instead of failing the whole query.
    /// </summary>
    /// <remarks>Use it only for reading what was stored, never for user input.</remarks>
    public static UrlSlug FromStorage(string? value) => TryCreate(value, out var stored) ? stored : Empty;

    /// <summary>
    /// Generates a slug from the specified text, reporting whether one could be made.
    /// </summary>
    /// <param name="value">Text to transform into a slug.</param>
    /// <param name="slug">The generated slug, or <see cref="Empty"/>.</param>
    /// <returns><see langword="false"/> for null or blank text and for text from which no letter or
    /// digit survives (<c>"!!!"</c>); otherwise <see langword="true"/>, with a non-empty
    /// <paramref name="slug"/>.</returns>
    public static bool TryCreate(string? value, out UrlSlug slug)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            slug = Empty;
            return false;
        }

        slug = new UrlSlug(value);
        if (!slug.HasValue)
        {
            slug = Empty;
            return false;
        }

        return true;
    }

    /// <summary>
    /// Parses a string to a UrlSlug.
    /// </summary>
    /// <param name="s">The string to parse.</param>
    /// <param name="provider">Format provider (not used).</param>
    /// <returns>Parsed UrlSlug.</returns>
    /// <exception cref="FormatException">No slug can be generated from <paramref name="s"/>.</exception>
    public static UrlSlug Parse(string s, IFormatProvider? provider)
    {
        if (TryParse(s, provider, out var result))
            return result;

        throw new FormatException($"Cannot parse '{s}' as UrlSlug.");
    }

    /// <summary>
    /// Tries to parse a string to a UrlSlug.
    /// </summary>
    /// <param name="s">The string to parse.</param>
    /// <param name="provider">Format provider (not used).</param>
    /// <param name="result">Parsed UrlSlug or default if parsing fails.</param>
    /// <returns>True if parsing succeeded, false otherwise.</returns>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out UrlSlug result)
        => TryCreate(s, out result);

    /// <summary>
    /// Parses a span of characters to a UrlSlug.
    /// </summary>
    /// <param name="s">The span of characters to parse.</param>
    /// <param name="provider">Format provider (not used).</param>
    /// <returns>Parsed UrlSlug.</returns>
    /// <exception cref="FormatException">Thrown when parsing fails.</exception>
    public static UrlSlug Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (TryParse(s, provider, out var result))
            return result;

        throw new FormatException("Cannot parse as UrlSlug.");
    }

    /// <summary>
    /// Tries to parse a span of characters to a UrlSlug.
    /// </summary>
    /// <param name="s">The span of characters to parse.</param>
    /// <param name="provider">Format provider (not used).</param>
    /// <param name="result">Parsed UrlSlug or <see cref="Empty"/> if parsing fails.</param>
    /// <returns>True if parsing succeeded, false otherwise.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out UrlSlug result)
        => TryCreate(s.ToString(), out result);
}
