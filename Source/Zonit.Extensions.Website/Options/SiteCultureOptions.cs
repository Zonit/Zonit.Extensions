namespace Zonit.Extensions.Website;

/// <summary>
/// Per-Site culture URL policy, reached through <c>SiteOptions.Cultures</c> and bindable from the
/// <c>Website</c> configuration section.
/// </summary>
/// <remarks>
/// <para>Everything here is a <b>web</b> concern — how a language is spelled in a path and which
/// languages search engines may index. The languages themselves, the translations and the
/// active-culture state stay in <c>Zonit.Extensions.Cultures</c>, which knows nothing about HTTP
/// and is shared with console hosts and workers. This type reads that allow-list; it never
/// redefines it.</para>
///
/// <para>The defaults change nothing: <see cref="Strategy"/> is
/// <see cref="CultureUrlStrategy.None"/>, so mounting a Site keeps the URLs it has today and a
/// panel or single-language site never pays for machinery it does not use.</para>
/// </remarks>
public sealed class SiteCultureOptions
{
    /// <summary>
    /// Whether the culture leads the path. <see cref="CultureUrlStrategy.None"/> by default —
    /// see <see cref="CultureUrlStrategy"/> for why this is a per-mount decision.
    /// </summary>
    public CultureUrlStrategy Strategy { get; set; } = CultureUrlStrategy.None;

    /// <summary>
    /// Canonical spelling of the culture segment. Ignored unless <see cref="Strategy"/> is
    /// <see cref="CultureUrlStrategy.Prefix"/>.
    /// </summary>
    public CultureUrlFormat Format { get; set; } = CultureUrlFormat.Short;

    /// <summary>
    /// Name of the cookie that keeps the visitor's language. <c>"lang"</c> by default.
    /// </summary>
    /// <remarks>
    /// Not <c>HttpOnly</c>, so a client-side switcher can read it. Since 11.0 its value carries two
    /// stamps, <c>pl-pl|1765390000|1765390000</c>: read the language with
    /// <see cref="SlidingCookie.ReadValue"/> in .NET, or in JavaScript as the text before the first
    /// <c>|</c> after <c>decodeURIComponent</c> (the server writes it URL-encoded).
    /// </remarks>
    public string CookieName
    {
        get => _cookieName;
        set
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);
            _cookieName = value;
        }
    }

    /// <summary>
    /// How long the language cookie lives after its last write. 180 days by default.
    /// </summary>
    /// <remarks>
    /// The period to declare in a privacy policy as the time the choice is kept after the last visit. The
    /// cookie renews itself while it is in use (see <see cref="CookieRenewAfter"/>), up to <see cref="CookieMaxAge"/>
    /// counted from the choice; see <see cref="SlidingCookie"/>. Up to 10.x it lived one year from the
    /// last change and never renewed. Sites that share a cookie name should declare the same timing.
    /// </remarks>
    public TimeSpan CookieLifetime
    {
        get => _cookieLifetime;
        set => _cookieLifetime = SlidingCookie.ValidateLifetime(value, nameof(CookieLifetime));
    }

    /// <summary>
    /// Age of the last write after which a request renews the cookie. <see langword="null"/>, the
    /// default, is a sixth of <see cref="CookieLifetime"/> (30 days for 180), so a regular visitor causes
    /// about one <c>Set-Cookie</c> a month and the pages stay cacheable.
    /// </summary>
    public TimeSpan? CookieRenewAfter
    {
        get => _cookieRenewAfter;
        set
        {
            if (value is { } v && (v <= TimeSpan.Zero))
                throw new ArgumentOutOfRangeException(nameof(CookieRenewAfter), v, "The renewal threshold must be positive.");
            _cookieRenewAfter = value;
        }
    }

    /// <summary>
    /// The limit on renewal, counted from the visitor's choice: the cookie never outlives it, and then
    /// the choice is made again. 395 days (13 months) by default; <see langword="null"/> renews without a
    /// limit.
    /// </summary>
    /// <remarks>
    /// Renewal without a limit would keep the cookie for as long as the visitor keeps returning, so the
    /// retention period a privacy policy declares would stop being true. 13 months is the longest
    /// period European regulators accept for a preference cookie (CNIL).
    /// </remarks>
    public TimeSpan? CookieMaxAge
    {
        get => _cookieMaxAge;
        set => _cookieMaxAge = SlidingCookie.ValidateMaxAge(value, nameof(CookieMaxAge));
    }

    private TimeSpan _cookieLifetime = TimeSpan.FromDays(180);
    private TimeSpan? _cookieRenewAfter;
    private TimeSpan? _cookieMaxAge = TimeSpan.FromDays(395);

    private string _cookieName = "lang";
}
