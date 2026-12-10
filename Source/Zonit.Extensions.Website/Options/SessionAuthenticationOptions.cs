namespace Zonit.Extensions.Website;

/// <summary>
/// How the <c>"Zonit"</c> cookie scheme caches what a <c>Session</c> token resolves to, and how long
/// an authentication it issues is good for.
/// </summary>
/// <remarks>
/// <para>Bound from the <c>Auth:Session</c> configuration section and re-read on every lookup, so
/// an <c>appsettings.json</c> edit applies to the running process. Code configuration goes through
/// <c>services.Configure&lt;SessionAuthenticationOptions&gt;(…)</c>.</para>
///
/// <code>
/// "Auth": {
///   "Session": {
///     "CacheDuration": "00:01:00",
///     "UnknownTokenCacheDuration": "00:00:10",
///     "TicketLifetime": "00:10:00"
///   }
/// }
/// </code>
///
/// <para>A cached answer can be up to <see cref="CacheDuration"/> old. An auth plug-in shortens that
/// to zero for the cases that matter by calling <see cref="Auth.IAuthSessionCache"/> on sign-out
/// and on role/permission changes.</para>
///
/// <para><b>Validation.</b> Every value must lie between <c>00:00:00</c> and <c>1.00:00:00</c> (one
/// day); zero turns the feature off. Checked when the host starts (an invalid value stops it) and on
/// every reload: an invalid edit is rejected with a logged error (event 1101) and the previous
/// values stay in force.</para>
/// </remarks>
public sealed class SessionAuthenticationOptions
{
    /// <summary>Configuration section the options are bound from.</summary>
    public const string SectionName = "Auth:Session";

    private const string Off = "00:00:00";
    private const string OneDay = "1.00:00:00";

    /// <summary>
    /// How long a resolved identity is reused before <c>IAuthSource.GetByTokenAsync</c> is called
    /// again. Default 60 seconds. <see cref="TimeSpan.Zero"/> turns the cache off: every
    /// authenticated request queries the source, as before 11.0. At most one day.
    /// </summary>
    [TimeSpanRange(Off, OneDay)]
    public TimeSpan CacheDuration { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>
    /// How long an <b>unknown</b> token (the source returned <c>Identity.Empty</c>) is remembered.
    /// Default 10 seconds. <see cref="TimeSpan.Zero"/> turns negative caching off. Ignored while
    /// <see cref="CacheDuration"/> is off. At most one day.
    /// </summary>
    /// <remarks>
    /// A browser holding an expired or revoked cookie keeps sending it with every request until it
    /// signs in again; without negative caching each of those requests queries the database. The
    /// window is short because a token can start resolving later (a pre-authentication token
    /// upgraded after two-factor) — an auth plug-in that does that calls
    /// <see cref="Auth.IAuthSessionCache.InvalidateTokenAsync"/> and the entry is gone at once.
    /// </remarks>
    [TimeSpanRange(Off, OneDay)]
    public TimeSpan UnknownTokenCacheDuration { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How long an authentication issued by the scheme is valid: its ticket's
    /// <c>AuthenticationProperties.ExpiresUtc</c> is set to now + this. Default 10 minutes;
    /// <see cref="TimeSpan.Zero"/> issues tickets without an expiry. At most one day.
    /// </summary>
    /// <remarks>
    /// <para>The Session cookie itself is not affected — every request is authenticated afresh. What
    /// reads the lifetime is .NET 11's <b>circuit authentication refresh</b>: an interactive server
    /// circuit learns it when its connection opens and re-authenticates through the scheme halfway
    /// through (for 10 minutes: every 5). Changed roles or permissions re-render
    /// <c>&lt;AuthorizeView&gt;</c>; a revoked or unknown session, or a token that now belongs to
    /// someone else, signs the circuit out. A refresh that fails outright (the source throws) does
    /// not extend the connection, and the kernel maps the circuit hub with
    /// <c>CloseOnAuthenticationExpiration</c>: the connection closes when the lifetime runs out and
    /// Blazor reconnects, authenticating afresh.</para>
    /// <para>The refresh asks <c>IAuthSource</c> directly, never the token cache. Shorter means
    /// changes reach open tabs sooner, at one <c>IAuthSource</c> lookup per open circuit per
    /// half-lifetime. With no expiry, a circuit keeps the identity its connection opened with until
    /// it reconnects or the app pushes a change through <c>IAuthenticatedRepository.Initialize</c>.</para>
    /// <para>Read on every authentication (hot reload); a circuit picks up a new value at its next
    /// refresh or reconnect.</para>
    /// </remarks>
    [TimeSpanRange(Off, OneDay)]
    public TimeSpan TicketLifetime { get; set; } = TimeSpan.FromMinutes(10);
}
