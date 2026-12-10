using Zonit.Extensions.Website.Cookies.Models;

namespace Zonit.Extensions.Website;

public interface ICookieProvider
{
    CookieModel? Get(string key);
    List<CookieModel> GetCookies();

    /// <summary>
    /// Re-hydrates the in-memory cookie list from <c>document.cookie</c> via JSInterop.
    /// </summary>
    /// <remarks>
    /// <para>
    /// In Blazor Server the HTTP-request scope (where <c>CookieMiddleware</c> seeds the
    /// repository from <c>HttpContext.Request.Cookies</c>) is <b>not</b> the same DI
    /// scope as the interactive circuit — a fresh circuit starts with an empty repo
    /// and <see cref="Get"/> would always return <see langword="null"/> even though
    /// the browser has the cookies. Call this once on first interactive render
    /// (e.g. inside <c>OnAfterRenderAsync(firstRender: true)</c>) to bridge the
    /// gap. No-op during prerender / when JSInterop is not yet available.
    /// </para>
    /// <para>
    /// HttpOnly cookies are intentionally <em>not</em> visible to JavaScript and will
    /// therefore not appear in the refreshed list — that is a browser security
    /// guarantee, not a framework limitation.
    /// </para>
    /// </remarks>
    Task RefreshAsync();

    // ---- TimeSpan-based lifetime (preferred) ----
    CookieModel Set(string key, string value, TimeSpan lifetime);
    Task<CookieModel> SetAsync(string key, string value, TimeSpan lifetime);

    // ---- Absolute expiry ----
    CookieModel Set(string key, string value, DateTime expires);
    Task<CookieModel> SetAsync(string key, string value, DateTime expires);

    // ---- Full-control overloads ----
    CookieModel Set(CookieModel model);
    Task<CookieModel> SetAsync(CookieModel model);

    // ---- Sliding expiry ----

    /// <summary>
    /// Writes a cookie that renews itself while it is in use, within a limit counted from the first write;
    /// see <see cref="SlidingCookie"/>. Writes nothing when the stored cookie holds the same value and is
    /// still fresh, so calling it on every visit costs a write only about once per
    /// <paramref name="renewAfter"/>.
    /// </summary>
    /// <param name="key">Cookie name.</param>
    /// <param name="value">The value. Read it back with <see cref="GetSlidingValue"/>, not <see cref="Get"/>.</param>
    /// <param name="lifetime">How long the cookie lives after its last write.</param>
    /// <param name="renewAfter">Age after which it is renewed; a sixth of <paramref name="lifetime"/> when <see langword="null"/>.</param>
    /// <param name="maxAge">The limit on renewal, counted from the first write; <see langword="null"/> for none.</param>
    /// <returns>The cookie written, or <see langword="null"/> when nothing had to be written.</returns>
    /// <remarks>
    /// Like <c>Set</c>, this records the cookie in the request's snapshot only; use
    /// <see cref="SetSlidingAsync"/> for a cookie the browser must keep.
    /// </remarks>
    CookieModel? SetSliding(string key, string value, TimeSpan lifetime, TimeSpan? renewAfter = null, TimeSpan? maxAge = null)
        => SlidingCookie.Plan(Get(key)?.Value, value, lifetime, renewAfter, maxAge, DateTimeOffset.UtcNow) is { } write
            ? Set(new CookieModel { Name = key, Value = write.Text, Expires = write.Expires.UtcDateTime })
            : null;

    /// <inheritdoc cref="SetSliding" path="/*[not(self::remarks)]"/>
    /// <remarks>Writes the browser's cookie too, as <c>SetAsync</c> does.</remarks>
    async Task<CookieModel?> SetSlidingAsync(string key, string value, TimeSpan lifetime, TimeSpan? renewAfter = null, TimeSpan? maxAge = null)
        => SlidingCookie.Plan(Get(key)?.Value, value, lifetime, renewAfter, maxAge, DateTimeOffset.UtcNow) is { } write
            ? await SetAsync(new CookieModel { Name = key, Value = write.Text, Expires = write.Expires.UtcDateTime }).ConfigureAwait(false)
            : null;

    /// <summary>
    /// The value of a cookie written by <see cref="SetSliding"/>, without its stamps; the whole value of a
    /// cookie without stamps. <see langword="null"/> when the cookie is absent.
    /// </summary>
    string? GetSlidingValue(string key)
        => Get(key) is { } cookie ? SlidingCookie.ReadValue(cookie.Value) : null;

    // ---- Convenience: 1-year default ----
    CookieModel Set(string key, string value)
        => Set(key, value, TimeSpan.FromDays(365));
    Task<CookieModel> SetAsync(string key, string value)
        => SetAsync(key, value, TimeSpan.FromDays(365));
}
