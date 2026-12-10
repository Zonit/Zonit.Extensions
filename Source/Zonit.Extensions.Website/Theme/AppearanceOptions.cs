namespace Zonit.Extensions.Website;

/// <summary>
/// How the document exposes the active colour scheme to CSS. Structural, so it is declared in
/// code and fixed for the lifetime of the process.
/// </summary>
/// <remarks>
/// <para><b>The theme never reaches the server.</b> A blocking inline script stamps the scheme
/// onto the root element before the first paint, reading the cookie and falling back to
/// <c>prefers-color-scheme</c>. Nothing about the rendered HTML depends on it.</para>
///
/// <para>That is a deliberate architectural choice, not a shortcut. Rendering the theme
/// server-side would make every HTML response vary by cookie, which costs the entire site its
/// shared-cache hit rate — a far larger loss than the feature is worth. It would also mean the
/// theme could not change without a round trip, which on a statically rendered page means a full
/// reload. Toggling an attribute is a CSS recalculation: instant, identical in static and
/// interactive rendering, and free of a flash of the wrong scheme.</para>
///
/// <para>Any styling system consumes it — this is a plain attribute selector, not a Tailwind
/// feature:</para>
/// <code>
/// /* Tailwind v4 */
/// @custom-variant dark (&amp;:where([data-theme="dark"], [data-theme="dark"] *));
///
/// /* Tailwind v3 */
/// darkMode: ['selector', '[data-theme="dark"]']
///
/// /* plain CSS */
/// :root { --bg: #fff } [data-theme="dark"] { --bg: #111 }
/// </code>
///
/// <para><b>Which scheme is the default is not here</b> — that is a branding decision and lives
/// with the rest of them, in the tenant's Theme setting. Everything on this type is the plumbing:
/// names and identifiers that a deployment cannot sensibly retune and that a page's markup and
/// CSS are written against.</para>
///
/// <para>The defaults carry no product or framework name. Cookie names and global identifiers are
/// visible to anyone who opens developer tools, and a recognisable one advertises exactly which
/// open-source stack and version to go looking for advisories against.</para>
/// </remarks>
public sealed class AppearanceOptions
{
    /// <summary>
    /// Whether the document shell emits the theme bootstrap script at all. Disable for a Site
    /// that ships a single fixed scheme.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Root-element attribute carrying the scheme — <c>&lt;html data-theme="dark"&gt;</c>.
    /// Change it to <c>"class"</c> to drive Tailwind's stock <c>darkMode: 'class'</c> instead.
    /// </summary>
    public string Attribute { get; set; } = "data-theme";

    /// <summary>Cookie persisting an explicit choice. Absent means follow the tenant's default.</summary>
    /// <remarks>
    /// Written and renewed by the bootstrap script in the browser; the server never needs it. Since 11.0
    /// its value carries two stamps, <c>dark|1765390000|1765390000</c>: the scheme is the text before
    /// the first <c>|</c> (<see cref="SlidingCookie.ReadValue"/> in .NET).
    /// </remarks>
    public string CookieName { get; set; } = "theme";

    /// <summary>
    /// How long the theme cookie lives after its last write. 180 days by default.
    /// </summary>
    /// <remarks>
    /// The period to declare in a privacy policy as the time the choice is kept after the last visit. The
    /// cookie renews itself while it is in use (see <see cref="CookieRenewAfter"/>), up to <see cref="CookieMaxAge"/>
    /// counted from the choice; see <see cref="SlidingCookie"/>. Up to 10.x it lived one year from the
    /// last change and never renewed. The bootstrap script renews it in the browser, so it costs no response a <c>Set-Cookie</c>.
    /// </remarks>
    public TimeSpan CookieLifetime
    {
        get => _cookieLifetime;
        set => _cookieLifetime = SlidingCookie.ValidateLifetime(value, nameof(CookieLifetime));
    }

    /// <summary>
    /// Age of the last write after which a request renews the cookie. <see langword="null"/>, the
    /// default, is a sixth of <see cref="CookieLifetime"/> (30 days for 180), so a regular visitor's cookie is
    /// rewritten about once a month.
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

    /// <summary>
    /// Name of the global object the bootstrap script installs, exposing <c>toggle()</c>,
    /// <c>set(mode)</c> and <c>get()</c>. This is what a switcher's <c>onclick</c> calls.
    /// </summary>
    public string GlobalName { get; set; } = "__theme";
}
