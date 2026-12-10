namespace Zonit.Extensions.Website;

/// <summary>
/// How the <c>"Zonit"</c> cookie scheme caches what a <c>Session</c> token resolves to.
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
///     "RevalidationInterval": "00:05:00"
///   }
/// }
/// </code>
///
/// <para>A cached answer can be up to <see cref="CacheDuration"/> old. An auth plug-in shortens that
/// to zero for the cases that matter by calling <see cref="Auth.IAuthSessionCache"/> on sign-out
/// and on role/permission changes.</para>
/// </remarks>
public sealed class SessionAuthenticationOptions
{
    /// <summary>Configuration section the options are bound from.</summary>
    public const string SectionName = "Auth:Session";

    /// <summary>
    /// How long a resolved identity is reused before <c>IAuthSource.GetByTokenAsync</c> is called
    /// again. Default 60 seconds. <see cref="TimeSpan.Zero"/> (or negative) turns the cache off:
    /// every authenticated request queries the source, as before 11.0.
    /// </summary>
    public TimeSpan CacheDuration { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>
    /// How long an <b>unknown</b> token (the source returned <c>Identity.Empty</c>) is remembered.
    /// Default 10 seconds, kept in local memory only (never written to a distributed cache).
    /// <see cref="TimeSpan.Zero"/> (or negative) turns negative caching off. Ignored while
    /// <see cref="CacheDuration"/> is off.
    /// </summary>
    /// <remarks>
    /// A browser holding an expired or revoked cookie keeps sending it with every request until it
    /// signs in again; without negative caching each of those requests queries the database. The
    /// window is short because a token can start resolving later (a pre-authentication token
    /// upgraded after two-factor) — an auth plug-in that does that calls
    /// <see cref="Auth.IAuthSessionCache.InvalidateTokenAsync"/> and the entry is gone at once.
    /// </remarks>
    public TimeSpan UnknownTokenCacheDuration { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How often an interactive server circuit re-checks its <c>Session</c> token against
    /// <c>IAuthSource</c> (bypassing the cache). Default 5 minutes; <see cref="TimeSpan.Zero"/>
    /// (or negative) turns revalidation off. A revoked session signs the circuit out, changed
    /// roles or permissions re-render <c>&lt;AuthorizeView&gt;</c>.
    /// </summary>
    /// <remarks>
    /// <see cref="Auth.IAuthSessionCache.InvalidateUserAsync"/> and
    /// <see cref="Auth.IAuthSessionCache.InvalidateTokenAsync"/> also re-check the matching circuits
    /// on the same node right away, without waiting for the interval.
    /// </remarks>
    public TimeSpan RevalidationInterval { get; set; } = TimeSpan.FromMinutes(5);
}
