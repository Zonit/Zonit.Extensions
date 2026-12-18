using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using Zonit.Extensions.Converters;

namespace Zonit.Extensions;

/// <summary>
/// Represents a valid URL address.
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
[TypeConverter(typeof(ValueObjectTypeConverter<Url>))]
[JsonConverter(typeof(UrlJsonConverter))]
public readonly struct Url : IEquatable<Url>, IComparable<Url>, IParsable<Url>, ISpanParsable<Url>
{
    /// <summary>
    /// Empty URL instance. Equivalent to default(Url).
    /// </summary>
    public static readonly Url Empty = default;

    /// <summary>
    /// Longest <see cref="Value"/>, in characters: 2048, the column width <c>Zonit.Database</c>
    /// (and <c>Zonit.Extensions.Databases</c> before it) maps a <see cref="Url"/> to. Counted on the stored form — percent-encoding can make it
    /// longer than the input (<c>"ł"</c> is <c>"%C5%82"</c>).
    /// </summary>
    /// <remarks>
    /// Every way in enforces it: the constructors and <see cref="Combine"/> or
    /// <see cref="WithQueryParameter"/> throw <see cref="UriFormatException"/>, <see cref="TryCreate(string?, out Url)"/>
    /// returns <see langword="false"/>, so the implicit conversion, JSON and model binding give
    /// <see cref="Empty"/>. A row read from such a column always fits.
    /// </remarks>
    public const int MaxLength = 2048;

    private readonly string? _value;

    /// <summary>
    /// The URL value. Never null - returns empty string for default/Empty.
    /// </summary>
    /// <remarks>
    /// This ensures that <c>default(Url).Value</c> returns <see cref="string.Empty"/> instead of null,
    /// making it safe to use in EF Core and other scenarios without null checks.
    /// </remarks>
    public string Value => _value ?? string.Empty;

    /// <summary>
    /// Indicates whether the URL has a meaningful value (not empty or whitespace).
    /// </summary>
    public bool HasValue => !string.IsNullOrWhiteSpace(_value);

    /// <summary>
    /// Gets the <see cref="System.Uri"/> representation of this URL, or <see langword="null"/> for
    /// <see cref="Empty"/>.
    /// </summary>
    /// <remarks>
    /// Parsed on every access (a <see cref="Url"/> holds only its string), and so is every property that
    /// reads it: <see cref="Scheme"/>, <see cref="Host"/>, <see cref="Port"/>, <see cref="Path"/>,
    /// <see cref="Query"/>, <see cref="IsHttps"/>, <see cref="IsAbsolute"/>. Keep the <see cref="System.Uri"/>
    /// in a local when you read several of its parts.
    /// </remarks>
    public Uri? Uri => HasValue && TryParseUri(_value!, allowRelative: true, out var uri)
        ? uri
        : null;

    /// <summary>
    /// Gets the URL scheme (http, https, ftp, etc.).
    /// </summary>
    public string? Scheme => Uri is { IsAbsoluteUri: true } u ? u.Scheme : null;

    /// <summary>
    /// Gets the URL host.
    /// </summary>
    public string? Host => Uri is { IsAbsoluteUri: true } u ? u.Host : null;

    /// <summary>
    /// Gets the URL port.
    /// </summary>
    public int Port => Uri is { IsAbsoluteUri: true } u ? u.Port : 0;

    /// <summary>
    /// Gets the URL path.
    /// </summary>
    public string? Path => Uri is { IsAbsoluteUri: true } u ? u.AbsolutePath : null;

    /// <summary>
    /// Gets the URL query string.
    /// </summary>
    public string? Query => Uri is { IsAbsoluteUri: true } u ? u.Query : null;

    /// <summary>
    /// Checks if the URL uses HTTPS.
    /// </summary>
    public bool IsHttps => Uri is { IsAbsoluteUri: true } u
        && u.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Checks if the URL is absolute.
    /// </summary>
    public bool IsAbsolute => Uri?.IsAbsoluteUri ?? false;

    /// <summary>
    /// Creates a new URL based on the specified address.
    /// </summary>
    /// <param name="value">URL address.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="value"/> is null.</exception>
    /// <exception cref="UriFormatException">Thrown when <paramref name="value"/> is not a valid URL, or its stored form is longer than <see cref="MaxLength"/>.</exception>
    public Url(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, nameof(value));

        var trimmedValue = value.Trim();

        if (!TryParseUri(trimmedValue, allowRelative: false, out var uri))
        {
            throw new UriFormatException($"'{trimmedValue}' is not a valid absolute URL.");
        }

        _value = Canonical(uri);
    }

    /// <summary>
    /// Creates a new URL with option to accept relative addresses.
    /// </summary>
    /// <param name="value">URL address.</param>
    /// <param name="allowRelative">Whether to accept relative URLs.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="value"/> is null.</exception>
    /// <exception cref="UriFormatException">Thrown when <paramref name="value"/> is not a valid URL, or its stored form is longer than <see cref="MaxLength"/>.</exception>
    public Url(string value, bool allowRelative)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, nameof(value));

        var trimmedValue = value.Trim();

        if (!TryParseUri(trimmedValue, allowRelative, out var uri))
        {
            throw new UriFormatException($"'{trimmedValue}' is not a valid URL.");
        }

        _value = Canonical(uri);
    }

    /// <summary>The stored form of <paramref name="uri"/>; <see cref="UriFormatException"/> past <see cref="MaxLength"/>.</summary>
    private static string Canonical(Uri uri)
    {
        var value = CanonicalOrNull(uri);
        return value ?? throw new UriFormatException(
            $"A URL cannot be longer than {MaxLength} characters; this one is {Form(uri).Length}.");
    }

    /// <summary>The stored form of <paramref name="uri"/>, or <see langword="null"/> past <see cref="MaxLength"/>.</summary>
    private static string? CanonicalOrNull(Uri uri)
    {
        var value = Form(uri);
        return value.Length <= MaxLength ? value : null;
    }

    private static string Form(Uri uri) => uri.IsAbsoluteUri ? uri.AbsoluteUri : uri.OriginalString;

    /// <summary>For <see cref="FromStorage"/>: the stored form of <paramref name="uri"/>, past <see cref="MaxLength"/> too.</summary>
    private Url(Uri uri, bool _) => _value = Form(uri);

    /// <summary>
    /// The single place a string becomes a <see cref="System.Uri"/>: the constructors throw on
    /// <see langword="false"/>, <see cref="TryCreate(string?, bool, out Url)"/> returns it.
    /// </summary>
    /// <remarks>
    /// <see cref="System.Uri"/> reads some strings as an implicit file path, and which ones depends on the
    /// operating system: on Linux and macOS <c>"/payments"</c> is <c>file:///payments</c>, on Windows
    /// <c>"C:\x"</c> is <c>file:///C:/x</c> and <c>"\\host\share"</c> a UNC path. None of them is a web
    /// address, so here they are relative references on every OS — accepted only when relative URLs are,
    /// and never given a <c>file</c> scheme. <c>file:///…</c> written out is still an absolute URL.
    /// </remarks>
    private static bool TryParseUri(string trimmedValue, bool allowRelative, [NotNullWhen(true)] out Uri? uri, bool stored = false)
    {
        if (IsImplicitFilePath(trimmedValue))
        {
            uri = null;
            return allowRelative && (stored || IsPlausibleRelative(trimmedValue)) && Uri.TryCreate(trimmedValue, UriKind.Relative, out uri);
        }

        if (Uri.TryCreate(trimmedValue, UriKind.Absolute, out uri))
            return true;

        // System.Uri accepts almost any text as a relative reference ("not a url %%"). A relative URL here is
        // a path, query or fragment: no whitespace or control characters, and every '%' starts an escape.
        // Stored values keep the old, lenient reading.
        return allowRelative && (stored || IsPlausibleRelative(trimmedValue)) && Uri.TryCreate(trimmedValue, UriKind.Relative, out uri);
    }

    private static bool IsPlausibleRelative(ReadOnlySpan<char> value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (char.IsWhiteSpace(c) || char.IsControl(c))
                return false;
            if (c == '%' && (i + 2 >= value.Length || !char.IsAsciiHexDigit(value[i + 1]) || !char.IsAsciiHexDigit(value[i + 2])))
                return false;
        }
        return true;
    }

    /// <summary>
    /// A leading <c>/</c> or <c>\</c> (a rooted path, <c>//host</c>, <c>\\host</c>) or a DOS drive
    /// (<c>C:\</c>, <c>C:/</c>): what <see cref="System.Uri"/> may turn into a <c>file</c> URI on some OS.
    /// </summary>
    private static bool IsImplicitFilePath(ReadOnlySpan<char> value)
        => value.Length > 0
           && (value[0] is '/' or '\\'
               || (value.Length >= 3 && char.IsAsciiLetter(value[0]) && value[1] is ':' or '|' && value[2] is '/' or '\\'));

    /// <summary>
    /// Creates a URL from a Uri object.
    /// </summary>
    /// <param name="uri">Uri object.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="uri"/> is null.</exception>
    /// <exception cref="UriFormatException">Thrown when the URL is longer than <see cref="MaxLength"/>.</exception>
    public Url(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri, nameof(uri));
        _value = Canonical(uri);
    }

    /// <summary>
    /// Combines the current URL with a relative path.
    /// </summary>
    /// <param name="relativePath">Relative path to combine. A leading <c>/</c> resolves against the host,
    /// on every OS (see <see cref="TryCreate(string?, bool, out Url)"/>).</param>
    /// <returns>New URL that is the combination.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the URL has no value.</exception>
    /// <exception cref="UriFormatException">Thrown when <paramref name="relativePath"/> is not a valid URL.</exception>
    public Url Combine(string relativePath)
    {
        ArgumentNullException.ThrowIfNull(relativePath);

        if (Uri is null)
            throw new InvalidOperationException("Cannot combine paths on an empty URL.");

        // Parsed here rather than by new Uri(Uri, string), which may read "/x" as a file path on Linux.
        if (!TryParseUri(relativePath.Trim(), allowRelative: true, out var relative))
            throw new UriFormatException($"'{relativePath}' is not a valid URL.");

        var combinedUri = new Uri(Uri, relative);
        return new Url(combinedUri);
    }

    /// <summary>
    /// Adds or updates a query string parameter.
    /// </summary>
    /// <param name="key">Parameter key.</param>
    /// <param name="value">Parameter value.</param>
    /// <returns>New URL with the added parameter.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the URL has no value.</exception>
    /// <exception cref="UriFormatException">Thrown when the result is longer than <see cref="MaxLength"/>.</exception>
    public Url WithQueryParameter(string key, string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(value);
        if (Uri is null)
            throw new InvalidOperationException("Cannot add query parameter to an empty URL.");

        return RewriteQuery(key, $"{Uri.EscapeDataString(key)}={Uri.EscapeDataString(value)}");
    }

    /// <summary>
    /// Removes a parameter from the query string.
    /// </summary>
    /// <param name="key">Parameter key to remove.</param>
    /// <returns>New URL without the parameter.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the URL has no value.</exception>
    public Url WithoutQueryParameter(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        if (Uri is null)
            throw new InvalidOperationException("Cannot remove query parameter from an empty URL.");

        return RewriteQuery(key, replacement: null);
    }

    /// <summary>
    /// Drops every <paramref name="key"/> pair from the query and, when <paramref name="replacement"/> is given,
    /// puts it where the first one was (or at the end). Every other pair is kept byte for byte: re-encoding them
    /// (<c>%20</c> to <c>+</c>) breaks signed URLs such as S3 pre-signed links.
    /// </summary>
    private Url RewriteQuery(string key, string? replacement)
    {
        var text = Value;
        var hash = text.IndexOf('#');
        var fragment = hash < 0 ? string.Empty : text[hash..];
        var beforeFragment = hash < 0 ? text : text[..hash];
        var mark = beforeFragment.IndexOf('?');
        var path = mark < 0 ? beforeFragment : beforeFragment[..mark];
        var query = mark < 0 ? string.Empty : beforeFragment[(mark + 1)..];

        var pairs = new List<string>();
        var replaced = false;
        foreach (var pair in query.Split('&'))
        {
            if (pair.Length == 0)
                continue;

            var equals = pair.IndexOf('=');
            var name = Uri.UnescapeDataString((equals < 0 ? pair : pair[..equals]).Replace('+', ' '));
            if (!string.Equals(name, key, StringComparison.Ordinal))
            {
                pairs.Add(pair);
                continue;
            }

            if (replacement is not null && !replaced)
            {
                pairs.Add(replacement);
                replaced = true;
            }
        }

        if (replacement is not null && !replaced)
            pairs.Add(replacement);

        var rebuilt = pairs.Count == 0
            ? path + fragment
            : $"{path}?{string.Join('&', pairs)}{fragment}";
        return new Url(rebuilt, allowRelative: !IsAbsolute);
    }

    /// <summary>
    /// Converts Url to string. Returns empty string for <see cref="Empty"/>.
    /// </summary>
    public static implicit operator string(Url url) => url.Value;

    /// <summary>
    /// Converts string to Url. Returns Empty for null/whitespace or invalid URLs.
    /// </summary>
    public static implicit operator Url(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return Empty;

        return TryCreate(value, out var url) ? url : Empty;
    }

    /// <summary>
    /// Converts Uri to Url.
    /// </summary>
    public static implicit operator Url(Uri uri) => new(uri);

    /// <summary>
    /// Converts Url to Uri.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when the URL has no value.</exception>
    public static implicit operator Uri(Url url) => 
        url.Uri ?? throw new InvalidOperationException("Cannot convert empty Url to Uri.");

    /// <inheritdoc />
    /// <remarks>
    /// The scheme and the host (with its port) compare without regard to case, as RFC 3986 says they
    /// are; the user info, path, query and fragment compare exactly: <c>https://Example.com/a</c> equals
    /// <c>https://example.com/a</c>, but not <c>https://example.com/A</c>. A relative URL has no host,
    /// so all of it compares exactly — except the host of a protocol-relative one (<c>//cdn.example.com/x</c>).
    /// </remarks>
    public bool Equals(Url other) => Compare(Value, other.Value) == 0;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Url other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var value = Value;
        var parts = Parts.Of(value);

        return HashCode.Combine(
            string.GetHashCode(parts.Scheme(value), StringComparison.OrdinalIgnoreCase),
            string.GetHashCode(parts.UserInfo(value), StringComparison.Ordinal),
            string.GetHashCode(parts.Host(value), StringComparison.OrdinalIgnoreCase),
            string.GetHashCode(parts.Rest(value), StringComparison.Ordinal));
    }

    /// <summary>
    /// Orders by scheme, user info, host and the rest in turn, each with the case rule of
    /// <see cref="Equals(Url)"/>, so <c>Compare(x, y) == 0</c> exactly when <c>x</c> equals <c>y</c>.
    /// </summary>
    private static int Compare(string x, string y)
    {
        if (ReferenceEquals(x, y))
            return 0;

        var px = Parts.Of(x);
        var py = Parts.Of(y);

        var result = px.Scheme(x).CompareTo(py.Scheme(y), StringComparison.OrdinalIgnoreCase);
        if (result == 0)
            result = px.UserInfo(x).CompareTo(py.UserInfo(y), StringComparison.Ordinal);
        if (result == 0)
            result = px.Host(x).CompareTo(py.Host(y), StringComparison.OrdinalIgnoreCase);
        if (result == 0)
            result = px.Rest(x).CompareTo(py.Rest(y), StringComparison.Ordinal);

        return result;
    }

    /// <summary>
    /// Where the stored form splits: <c>scheme:</c> | <c>//user@</c> | <c>host:port</c> | <c>/path?query#fragment</c>.
    /// Each boundary is found by a delimiter (<c>:</c>, <c>/</c>, <c>?</c>, <c>#</c>, <c>@</c>), never by a
    /// letter, so two values that differ only in case always split at the same places.
    /// </summary>
    private readonly record struct Parts(int SchemeEnd, int HostStart, int HostEnd)
    {
        public ReadOnlySpan<char> Scheme(string value) => value.AsSpan(0, SchemeEnd);

        public ReadOnlySpan<char> UserInfo(string value) => value.AsSpan(SchemeEnd, HostStart - SchemeEnd);

        public ReadOnlySpan<char> Host(string value) => value.AsSpan(HostStart, HostEnd - HostStart);

        public ReadOnlySpan<char> Rest(string value) => value.AsSpan(HostEnd);

        public static Parts Of(string value)
        {
            var schemeEnd = SchemeLength(value);

            if (!value.AsSpan(schemeEnd).StartsWith("//", StringComparison.Ordinal))
                return new Parts(schemeEnd, schemeEnd, schemeEnd); // no authority: everything after the scheme is exact

            var authorityStart = schemeEnd + 2;
            var authorityLength = value.AsSpan(authorityStart).IndexOfAny('/', '?', '#');
            var authorityEnd = authorityLength < 0 ? value.Length : authorityStart + authorityLength;

            // "//" and the user info ("user:password@") compare exactly; the host and port without case.
            var at = value.AsSpan(authorityStart, authorityEnd - authorityStart).LastIndexOf('@');
            var hostStart = at < 0 ? authorityStart : authorityStart + at + 1;

            return new Parts(schemeEnd, hostStart, authorityEnd);
        }

        /// <summary>Length of a leading RFC 3986 scheme with its colon (<c>"https:"</c> = 6), or 0.</summary>
        private static int SchemeLength(string value)
        {
            if (value.Length == 0 || !char.IsAsciiLetter(value[0]))
                return 0;

            for (var i = 1; i < value.Length; i++)
            {
                var c = value[i];
                if (c == ':')
                    return i + 1;

                if (!char.IsAsciiLetterOrDigit(c) && c is not ('+' or '-' or '.'))
                    return 0;
            }

            return 0;
        }
    }

    /// <summary>
    /// Compares two URLs for equality.
    /// </summary>
    public static bool operator ==(Url left, Url right) => left.Equals(right);

    /// <summary>
    /// Compares two URLs for inequality.
    /// </summary>
    public static bool operator !=(Url left, Url right) => !left.Equals(right);

    /// <inheritdoc />
    /// <remarks>Uses the case rules of <see cref="Equals(Url)"/>: zero exactly when the two are equal.</remarks>
    public int CompareTo(Url other) => Compare(Value, other.Value);

    /// <summary>
    /// Compares two URLs for less than.
    /// </summary>
    public static bool operator <(Url left, Url right) => left.CompareTo(right) < 0;

    /// <summary>
    /// Compares two URLs for less than or equal.
    /// </summary>
    public static bool operator <=(Url left, Url right) => left.CompareTo(right) <= 0;

    /// <summary>
    /// Compares two URLs for greater than.
    /// </summary>
    public static bool operator >(Url left, Url right) => left.CompareTo(right) > 0;

    /// <summary>
    /// Compares two URLs for greater than or equal.
    /// </summary>
    public static bool operator >=(Url left, Url right) => left.CompareTo(right) >= 0;

    /// <inheritdoc />
    public override string ToString() => Value;

    /// <summary>
    /// Creates a URL from the specified address.
    /// </summary>
    public static Url Create(string value) => new(value);

    /// <summary>
    /// Creates a URL from the specified address with option to accept relative addresses.
    /// </summary>
    public static Url Create(string value, bool allowRelative) => new(value, allowRelative);

    /// <summary>
    /// Tries to create a URL from the specified address.
    /// Accepts both absolute (<c>https://example.com</c>) and relative (<c>/path</c>) URLs.
    /// </summary>
    /// <remarks>
    /// Unlike <see cref="Url(string)"/>, which requires an absolute URL, this and the implicit conversion accept
    /// a relative one, as navigation and breadcrumbs need. A relative URL is a path, query or fragment without
    /// whitespace or control characters, whose every <c>%</c> starts an escape.
    /// </remarks>
    /// <param name="value">URL address.</param>
    /// <param name="url">Created URL or default if value is invalid.</param>
    /// <returns>True if URL was created, false otherwise.</returns>
    public static bool TryCreate(string? value, out Url url)
        // Accept relative URLs (e.g. "/payments", "catalog/123") used by nav/breadcrumbs.
        => TryCreate(value, allowRelative: true, out url);

    /// <summary>
    /// Tries to create a URL from the specified address with option to accept relative addresses.
    /// </summary>
    /// <param name="value">URL address.</param>
    /// <param name="allowRelative">Whether to accept relative URLs.</param>
    /// <param name="url">Created URL or default if value is invalid.</param>
    /// <returns>True if URL was created, false otherwise.</returns>
    public static bool TryCreate(string? value, bool allowRelative, out Url url)
    {
        if (string.IsNullOrWhiteSpace(value)
            || !TryParseUri(value.Trim(), allowRelative, out var uri)
            || CanonicalOrNull(uri) is null)
        {
            url = Empty;
            return false;
        }

        url = new Url(uri);
        return true;
    }

    /// <summary>
    /// Reads a URL that a persistence layer stored — an EF Core value converter, a repository mapping a
    /// column. Never throws, and never rejects what an earlier version wrote.
    /// </summary>
    /// <param name="value">The stored URL, absolute or relative.</param>
    /// <returns>
    /// <see cref="Empty"/> for <see langword="null"/>, blank or text that is not a URL at all; otherwise the URL in
    /// its stored form, without the <see cref="MaxLength"/> check.
    /// </returns>
    /// <remarks>
    /// <para>Stored records are an archive: a URL that was valid when it was written must read back even after a
    /// later rule rejects it. Up to 10.x a URL had no length limit, so a column wider than the default 2048 or a
    /// JSON column can hold a longer one (a long <c>data:</c> URL, a signed link). It reads back unchanged, and
    /// <see cref="Value"/> writes it back unchanged, so loading and re-saving a row neither throws nor rewrites it.
    /// Relative URLs are accepted, as the <c>Zonit.Database</c> converter always did.</para>
    /// <para>Use it only for reading what was stored, <b>never for user input</b>: forms, APIs, JSON and configuration
    /// go through the constructors, <see cref="TryCreate(string?, bool, out Url)"/> or the implicit conversion, which
    /// enforce <see cref="MaxLength"/>.</para>
    /// </remarks>
    public static Url FromStorage(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || !TryParseUri(value.Trim(), allowRelative: true, out var uri, stored: true))
            return Empty;

        return new Url(uri, _: true);
    }

    /// <summary>
    /// Parses a string to a Url.
    /// </summary>
    /// <param name="s">The string to parse.</param>
    /// <param name="provider">Format provider (not used).</param>
    /// <returns>Parsed Url.</returns>
    /// <exception cref="FormatException">Thrown when parsing fails.</exception>
    public static Url Parse(string s, IFormatProvider? provider)
    {
        if (TryParse(s, provider, out var result))
            return result;

        throw new FormatException($"Cannot parse '{s}' as Url.");
    }

    /// <summary>
    /// Tries to parse a string to a Url.
    /// </summary>
    /// <param name="s">The string to parse.</param>
    /// <param name="provider">Format provider (not used).</param>
    /// <param name="result">Parsed Url or default if parsing fails.</param>
    /// <returns>True if parsing succeeded, false otherwise.</returns>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Url result)
        => TryCreate(s, out result);

    /// <summary>
    /// Parses a span of characters to a Url.
    /// </summary>
    /// <param name="s">The span of characters to parse.</param>
    /// <param name="provider">Format provider (not used).</param>
    /// <returns>Parsed Url.</returns>
    /// <exception cref="FormatException">Thrown when parsing fails.</exception>
    public static Url Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (TryParse(s, provider, out var result))
            return result;

        throw new FormatException("Cannot parse as Url.");
    }

    /// <summary>
    /// Tries to parse a span of characters to a Url.
    /// </summary>
    /// <param name="s">The span of characters to parse.</param>
    /// <param name="provider">Format provider (not used).</param>
    /// <param name="result">Parsed Url or <see cref="Empty"/> if parsing fails.</param>
    /// <returns>True if parsing succeeded, false otherwise.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Url result)
        => TryCreate(s.ToString(), out result);
}
