using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using Zonit.Extensions.Converters;

namespace Zonit.Extensions;

/// <summary>
/// Represents an in-site path component of a URL — the part after the host
/// (path + optional query + optional fragment), without a scheme or host.
/// </summary>
/// <remarks>
/// <para>This is the navigation counterpart to <see cref="Url"/>:</para>
/// <list type="bullet">
///   <item><see cref="Url"/> = absolute address (<c>https://acme.example/orders?id=1</c>).</item>
///   <item><see cref="UrlPath"/> = path within a host (<c>/orders?id=1</c>, <c>orders/42</c>).</item>
///   <item>(future) <c>FilePath</c> = OS filesystem locator. Distinct because of platform
///         separators (<c>\\</c> on Windows), drive letters, UNC, etc.</item>
/// </list>
///
/// <para><b>Normalization.</b> Input is trimmed; absolute-looking inputs (<c>http://...</c>,
/// <c>//cdn.example/...</c>) are rejected — use <see cref="Url"/> for those. A leading
/// <c>/</c> is preserved as part of <see cref="Value"/> if present, so renderers can
/// distinguish "rooted" (<c>/foo</c>) from "relative" (<c>foo</c>) paths.</para>
///
/// <para><b>What a browser would leave the site for is rejected</b>, judged the way a browser
/// parses an <c>href</c>: a scheme (<c>javascript:alert(1)</c>, <c>mailto:x</c>, <c>v1:foo</c> —
/// RFC 3986 makes any <c>letter *(letter / digit / + / - / .)</c> before the first <c>:</c> a
/// scheme), a protocol-relative start in which either of the first two characters is a backslash
/// (<c>/\evil.com</c>, <c>\\evil.com</c> — browsers read <c>\</c> as <c>/</c>), a leading
/// backslash at all, and control characters, which browsers delete before parsing
/// (<c>java&#9;script:</c> is <c>javascript:</c>). A relative path whose first segment needs a
/// colon is written <c>./v1:foo</c>.</para>
///
/// <para><b>Why a dedicated VO?</b> Same reasons as the other VOs in this assembly —
/// model binding, EF Core, JSON, validation — plus it documents intent at the
/// type level: a field typed <see cref="UrlPath"/> can never accidentally receive
/// a full external URL.</para>
/// </remarks>
[TypeConverter(typeof(ValueObjectTypeConverter<UrlPath>))]
[JsonConverter(typeof(UrlPathJsonConverter))]
public readonly struct UrlPath : IEquatable<UrlPath>, IComparable<UrlPath>, IParsable<UrlPath>, ISpanParsable<UrlPath>
{
    /// <summary>Empty path. Equivalent to <c>default(UrlPath)</c>.</summary>
    public static readonly UrlPath Empty = default;

    /// <summary>Root path (<c>"/"</c>).</summary>
    public static readonly UrlPath Root = new("/", validated: true);

    /// <summary>Maximum length (matches typical HTTP URI limits).</summary>
    public const int MaxLength = 2048;

    private readonly string? _value;

    /// <summary>Raw value, never null. <see cref="string.Empty"/> for <see cref="Empty"/>.</summary>
    public string Value => _value ?? string.Empty;

    /// <summary>Whether the path carries a non-empty value.</summary>
    public bool HasValue => !string.IsNullOrWhiteSpace(_value);

    /// <summary>True if the path begins with <c>/</c> (rooted).</summary>
    public bool IsRooted => HasValue && _value![0] == '/';

    // ─── ctors ───────────────────────────────────────────────────────────

    private UrlPath(string value, bool validated)
    {
        _value = value;
    }

    /// <summary>
    /// Constructs a <see cref="UrlPath"/> from a string. Validates and normalizes (trim).
    /// </summary>
    /// <param name="value">A path (e.g. <c>"/orders"</c>, <c>"orders?id=1"</c>) or <c>null</c>.</param>
    /// <exception cref="ArgumentException">When the value is too long or looks absolute.</exception>
    public UrlPath(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            _value = null;
            return;
        }

        if (!TryNormalize(value, out var normalized, out var error))
            throw new ArgumentException(error, nameof(value));

        _value = normalized;
    }

    // ─── factories ──────────────────────────────────────────────────────

    /// <summary>Strict factory; throws on invalid input.</summary>
    public static UrlPath Create(string? value) => new(value);

    /// <summary>
    /// Reads a value a persistence layer stored — an EF Core value converter, a repository mapping a
    /// column. Never throws: text that no longer passes the current rules reads as <see cref="Empty"/>
    /// instead of failing the whole query.
    /// </summary>
    /// <remarks>Use it only for reading what was stored, never for user input.</remarks>
    public static UrlPath FromStorage(string? value) => TryCreate(value, out var stored) ? stored : Empty;

    /// <summary>
    /// Non-throwing factory. False for null, blank, over-long or absolute input — blank text is
    /// "no path", which the constructor maps to <see cref="Empty"/> but this method reports as a
    /// failure, like every other value object's <c>TryCreate</c>.
    /// </summary>
    public static bool TryCreate(string? value, out UrlPath path)
    {
        if (string.IsNullOrWhiteSpace(value) || !TryNormalize(value, out var normalized, out _))
        {
            path = Empty;
            return false;
        }

        path = new UrlPath(normalized, validated: true);
        return true;
    }

    private static bool TryNormalize(string value, [NotNullWhen(true)] out string? normalized, out string? error)
    {
        normalized = null;
        error = null;

        var trimmed = value.Trim();
        if (trimmed.Length == 0) { error = "Path is empty after trim."; return false; }
        if (trimmed.Length > MaxLength) { error = $"Path exceeds {MaxLength} chars."; return false; }

        // Browsers delete tab and newline from anywhere in a URL before parsing it, so
        // "java\tscript:alert(1)" runs as "javascript:alert(1)" and "/\t/evil.com" goes off-site.
        // A path carries none of them unencoded.
        foreach (var ch in trimmed)
        {
            if (char.IsControl(ch))
            {
                error = "Path contains a control character.";
                return false;
            }
        }

        // Protocol-relative ("//cdn/...") is an absolute reference. Browsers read '\' as '/' in
        // http(s) URLs, so "/\evil.com", "\/evil.com" and "\\evil.com" are the same thing, and a
        // single leading '\' becomes one the moment ToAbsolutePath puts a '/' in front of it.
        if (trimmed[0] == '\\' || (trimmed.Length > 1 && trimmed[0] == '/' && trimmed[1] == '\\'))
        {
            error = "A path cannot start with a backslash; browsers read it as '/' and leave the site.";
            return false;
        }

        if (trimmed.StartsWith("//", StringComparison.Ordinal))
        {
            error = "Protocol-relative URLs are not paths. Use Url.";
            return false;
        }

        // Any scheme — "https://...", but also "javascript:alert(1)", "mailto:x", "data:..." —
        // is an absolute reference, with or without a '/' after the colon.
        var colon = trimmed.IndexOf(':');
        if (colon > 0 && IsScheme(trimmed.AsSpan(0, colon)))
        {
            error = $"Value looks like a '{trimmed[..colon]}:' URI. Use Url.";
            return false;
        }

        normalized = trimmed;
        return true;
    }

    /// <summary>
    /// RFC 3986 <c>scheme = ALPHA *( ALPHA / DIGIT / "+" / "-" / "." )</c> — what makes a browser
    /// read the text before the first colon as a scheme rather than a path segment. A '/', '?'
    /// or '#' before the colon fails it, so "/files/v1:foo" stays a path.
    /// </summary>
    private static bool IsScheme(ReadOnlySpan<char> candidate)
    {
        if (!char.IsAsciiLetter(candidate[0]))
            return false;

        foreach (var ch in candidate[1..])
        {
            if (!char.IsAsciiLetterOrDigit(ch) && ch != '+' && ch != '-' && ch != '.')
                return false;
        }

        return true;
    }

    // ─── parse contracts ────────────────────────────────────────────────

    /// <inheritdoc />
    public static UrlPath Parse(string s, IFormatProvider? provider) => new(s);

    /// <inheritdoc />
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out UrlPath result)
        => TryCreate(s, out result);

    /// <inheritdoc />
    public static UrlPath Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => new(s.ToString());

    /// <inheritdoc />
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out UrlPath result)
        => TryCreate(s.ToString(), out result);

    // ─── rendering helpers ──────────────────────────────────────────────

    /// <summary>
    /// Returns the path with a guaranteed leading <c>/</c>. Useful when rendering
    /// directly into <c>&lt;a href&gt;</c>.
    /// </summary>
    public string ToAbsolutePath()
    {
        if (!HasValue) return "/";
        return IsRooted ? _value! : "/" + _value!;
    }

    /// <summary>
    /// Joins this path with a path base (e.g. <c>HttpContext.Request.PathBase</c>).
    /// Both pieces are joined with exactly one <c>/</c>.
    /// </summary>
    public string ToString(string? pathBase)
    {
        if (string.IsNullOrEmpty(pathBase)) return ToAbsolutePath();
        var trimmedBase = pathBase.TrimEnd('/');
        var trimmedPath = IsRooted ? _value!.AsSpan(1).ToString() : _value ?? string.Empty;
        return trimmedPath.Length == 0
            ? trimmedBase + "/"
            : trimmedBase + "/" + trimmedPath;
    }

    // ─── conversions ────────────────────────────────────────────────────

    /// <summary>String → <see cref="UrlPath"/>; never throws — invalid input becomes <see cref="Empty"/>.</summary>
    public static implicit operator UrlPath(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return Empty;
        return TryCreate(value, out var path) ? path : Empty;
    }

    /// <summary><see cref="UrlPath"/> → string.</summary>
    public static implicit operator string(UrlPath path) => path.Value;

    // ─── equality / compare ─────────────────────────────────────────────

    public bool Equals(UrlPath other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

    public override bool Equals(object? obj) => obj is UrlPath other && Equals(other);

    public override int GetHashCode() => Value.GetHashCode(StringComparison.Ordinal);

    public int CompareTo(UrlPath other) => string.CompareOrdinal(Value, other.Value);

    public static bool operator <(UrlPath left, UrlPath right) => left.CompareTo(right) < 0;
    public static bool operator <=(UrlPath left, UrlPath right) => left.CompareTo(right) <= 0;
    public static bool operator >(UrlPath left, UrlPath right) => left.CompareTo(right) > 0;
    public static bool operator >=(UrlPath left, UrlPath right) => left.CompareTo(right) >= 0;

    public static bool operator ==(UrlPath left, UrlPath right) => left.Equals(right);
    public static bool operator !=(UrlPath left, UrlPath right) => !left.Equals(right);

    /// <inheritdoc />
    public override string ToString() => Value;
}
