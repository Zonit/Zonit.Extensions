using System.Globalization;

namespace Zonit.Extensions.Website;

/// <summary>
/// A cookie that renews itself while it is in use, within a fixed limit: the value carries the time
/// it was last written and the time it was first written, <c>value|last|first</c> (Unix seconds).
/// </summary>
/// <remarks>
/// <para><b>Why the stamps are in the value.</b> A browser sends a cookie back as <c>name=value</c>
/// only, without its expiry, so the server cannot tell how old a cookie is. Renewing on every
/// response instead would put a <c>Set-Cookie</c> on every page, which shared caches and CDNs treat as
/// uncacheable.</para>
///
/// <para><b>Why two stamps.</b> Renewal alone keeps a cookie for as long as the visitor keeps coming
/// back, so the retention period a privacy policy declares would stop being true. The time of the
/// first write bounds it: the cookie is renewed until <c>maxAge</c> after that, and then it expires
/// and the choice is made again.</para>
///
/// <para>The stamps are not signed. A visitor who edits them changes only when their own cookie is
/// renewed.</para>
///
/// <para>A value without stamps (<c>pl-pl</c>, as written before 11.0 or by code that sets the cookie
/// itself) reads as its whole text and is renewed on the next write, with its first write taken as
/// now.</para>
/// </remarks>
public static class SlidingCookie
{
    /// <summary>Separates the value from the two stamps.</summary>
    public const char Separator = '|';

    /// <summary>
    /// The value part of a cookie written by <see cref="Plan"/>: the text before the stamps, or the whole
    /// text when it carries none. An empty string for <see langword="null"/>.
    /// </summary>
    public static string ReadValue(string? raw) => Parse(raw).Value;

    /// <summary>The cookie text for <paramref name="value"/> with its two stamps.</summary>
    public static string Format(string value, DateTimeOffset lastWritten, DateTimeOffset firstWritten)
    {
        ArgumentNullException.ThrowIfNull(value);
        return string.Create(CultureInfo.InvariantCulture,
            $"{value}{Separator}{lastWritten.ToUnixTimeSeconds()}{Separator}{firstWritten.ToUnixTimeSeconds()}");
    }

    /// <summary>
    /// Decides whether the cookie has to be written, and with what text and expiry.
    /// </summary>
    /// <param name="raw">The cookie as the request carried it, or <see langword="null"/> when it is absent.</param>
    /// <param name="value">The value the cookie should hold.</param>
    /// <param name="lifetime">How long the cookie lives after its last write. Positive.</param>
    /// <param name="renewAfter">
    /// Age of the last write after which a request renews the cookie. <see langword="null"/> is a sixth of
    /// <paramref name="lifetime"/>; otherwise positive and not longer than <paramref name="lifetime"/>.
    /// </param>
    /// <param name="maxAge">
    /// The limit on renewal, counted from the first write: the cookie never outlives it.
    /// <see langword="null"/> renews without a limit. Positive.
    /// </param>
    /// <param name="now">The current time.</param>
    /// <param name="comparison">How a stored value is compared with <paramref name="value"/>.</param>
    /// <returns>
    /// The text and expiry to write, or <see langword="null"/> when the stored cookie is still fresh, or
    /// has reached <paramref name="maxAge"/> and is left to expire.
    /// </returns>
    /// <remarks>
    /// A new value, or a stored one without stamps, is written with both stamps set to
    /// <paramref name="now"/>. The same value is renewed once its last write is
    /// <paramref name="renewAfter"/> old, keeping its first stamp; the expiry is the earlier of
    /// <paramref name="now"/> + <paramref name="lifetime"/> and the first write + <paramref name="maxAge"/>.
    /// </remarks>
    public static SlidingCookieWrite? Plan(
        string? raw,
        string value,
        TimeSpan lifetime,
        TimeSpan? renewAfter,
        TimeSpan? maxAge,
        DateTimeOffset now,
        StringComparison comparison = StringComparison.Ordinal)
    {
        ArgumentNullException.ThrowIfNull(value);
        var renew = ValidateRenewAfter(renewAfter, lifetime);
        ValidateMaxAge(maxAge);

        var stored = Parse(raw);
        if (raw is null || !stored.IsStamped || !string.Equals(stored.Value, value, comparison))
            return Write(value, now, now, lifetime, maxAge);

        if (now - stored.LastWritten!.Value < renew)
            return null;

        return Write(value, now, stored.FirstWritten!.Value, lifetime, maxAge);
    }

    /// <summary>Throws unless <paramref name="lifetime"/> is positive.</summary>
    internal static TimeSpan ValidateLifetime(TimeSpan lifetime, string? name = null)
    {
        if (lifetime <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(name ?? nameof(lifetime), lifetime, "A cookie lifetime must be positive.");
        return lifetime;
    }

    /// <summary>
    /// The renewal threshold <paramref name="renewAfter"/> stands for: a sixth of the lifetime when
    /// <see langword="null"/>. Throws unless it is positive and not longer than the lifetime.
    /// </summary>
    internal static TimeSpan ValidateRenewAfter(TimeSpan? renewAfter, TimeSpan lifetime, string? name = null)
    {
        ValidateLifetime(lifetime);
        if (renewAfter is not { } value)
            return lifetime / 6;
        if (value <= TimeSpan.Zero || value > lifetime)
            throw new ArgumentOutOfRangeException(name ?? nameof(renewAfter), value,
                "The renewal threshold must be positive and not longer than the cookie lifetime.");
        return value;
    }

    /// <summary>Throws unless <paramref name="maxAge"/> is <see langword="null"/> or positive.</summary>
    internal static TimeSpan? ValidateMaxAge(TimeSpan? maxAge, string? name = null)
    {
        if (maxAge is { } value && value <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(name ?? nameof(maxAge), value, "The renewal limit must be positive.");
        return maxAge;
    }

    private static SlidingCookieWrite? Write(
        string value, DateTimeOffset now, DateTimeOffset firstWritten, TimeSpan lifetime, TimeSpan? maxAge)
    {
        var expires = now + lifetime;
        if (maxAge is { } limit)
        {
            var end = firstWritten + limit;
            if (end <= now)
                return null;
            if (end < expires)
                expires = end;
        }

        return new SlidingCookieWrite(Format(value, now, firstWritten), expires);
    }

    private static Stamped Parse(string? raw)
    {
        if (string.IsNullOrEmpty(raw))
            return new Stamped(string.Empty, null, null);

        var last = raw.LastIndexOf(Separator);
        var middle = last > 0 ? raw.LastIndexOf(Separator, last - 1) : -1;
        if (middle >= 0
            && TryReadStamp(raw.AsSpan(middle + 1, last - middle - 1), out var lastWritten)
            && TryReadStamp(raw.AsSpan(last + 1), out var firstWritten))
        {
            return new Stamped(raw[..middle], lastWritten, firstWritten);
        }

        return new Stamped(raw, null, null);
    }

    private static bool TryReadStamp(ReadOnlySpan<char> text, out DateTimeOffset stamp)
    {
        stamp = default;
        if (!long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            || seconds > DateTimeOffset.MaxValue.ToUnixTimeSeconds())
        {
            return false;
        }

        stamp = DateTimeOffset.FromUnixTimeSeconds(seconds);
        return true;
    }

    private readonly record struct Stamped(string Value, DateTimeOffset? LastWritten, DateTimeOffset? FirstWritten)
    {
        public bool IsStamped => LastWritten is not null && FirstWritten is not null;
    }
}

/// <summary>What <see cref="SlidingCookie.Plan"/> decided to write.</summary>
/// <param name="Text">The cookie text, the value with its two stamps.</param>
/// <param name="Expires">When the written cookie expires.</param>
public readonly record struct SlidingCookieWrite(string Text, DateTimeOffset Expires);
