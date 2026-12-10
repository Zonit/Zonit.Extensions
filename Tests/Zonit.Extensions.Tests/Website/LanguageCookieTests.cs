using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Zonit.Extensions.Tests.Infrastructure;
using Zonit.Extensions.Website;

namespace Zonit.Extensions.Tests.Website;

/// <summary>
/// #28/#29: the <c>lang</c> cookie the culture middleware writes, through a real pipeline with a fixed clock.
/// </summary>
public class LanguageCookieTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private static Task<WebsiteTestHost> StartAsync(Action<SiteOptions>? site = null) => WebsiteTestHost.StartAsync(
        website: w => w.AddArea<TestPagesArea>(),
        services: s => s.AddSingleton<TimeProvider>(new FixedTime(Now)),
        site: o =>
        {
            o.AddArea<TestPagesArea>();
            site?.Invoke(o);
        });

    private static async Task<(string? Value, DateTimeOffset? Expires)> LangCookieAsync(
        WebsiteTestHost host, string? cookie, string name = "lang")
    {
        using var response = await host.GetAsync("/test/public", configure: r =>
        {
            r.Headers.Add("Accept", "text/html");
            r.Headers.Add("Accept-Language", "pl-PL");
            if (cookie is not null)
                r.Headers.Add("Cookie", cookie);
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var header = response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.SingleOrDefault(v => v.StartsWith(name + "=", StringComparison.Ordinal))
            : null;
        if (header is null)
            return (null, null);

        var parts = header.Split(';', StringSplitOptions.TrimEntries);
        var value = Uri.UnescapeDataString(parts[0][(name.Length + 1)..]);
        var expires = parts.FirstOrDefault(p => p.StartsWith("expires=", StringComparison.OrdinalIgnoreCase));
        return (value, expires is null ? null : DateTimeOffset.Parse(expires["expires=".Length..], System.Globalization.CultureInfo.InvariantCulture));
    }

    private static string Stamped(string value, TimeSpan lastAgo, TimeSpan firstAgo)
        => SlidingCookie.Format(value, Now - lastAgo, Now - firstAgo);

    [Fact]
    public async Task First_visit_writes_a_stamped_cookie_for_180_days()
    {
        await using var host = await StartAsync();

        var (value, expires) = await LangCookieAsync(host, cookie: null);

        Assert.Equal(SlidingCookie.Format("pl-pl", Now, Now), value);
        Assert.Equal(Now.AddDays(180), expires);
    }

    [Fact]
    public async Task A_cookie_from_10x_is_still_honoured_and_gets_stamped()
    {
        await using var host = await StartAsync();

        // Accept-Language says Polish; the old cookie says German and wins.
        var (value, _) = await LangCookieAsync(host, "lang=de-de");

        Assert.Equal(SlidingCookie.Format("de-de", Now, Now), value);
    }

    [Fact]
    public async Task A_fresh_cookie_is_not_rewritten()
    {
        await using var host = await StartAsync();

        var (value, _) = await LangCookieAsync(host, "lang=" + Stamped("de-de", TimeSpan.FromDays(3), TimeSpan.FromDays(50)));

        Assert.Null(value);
    }

    [Fact]
    public async Task An_old_cookie_is_renewed_keeping_the_first_write()
    {
        await using var host = await StartAsync();

        var (value, expires) = await LangCookieAsync(host, "lang=" + Stamped("de-de", TimeSpan.FromDays(31), TimeSpan.FromDays(100)));

        Assert.Equal(SlidingCookie.Format("de-de", Now, Now - TimeSpan.FromDays(100)), value);
        Assert.Equal(Now.AddDays(180), expires);
    }

    [Fact]
    public async Task Renewal_stops_at_the_limit()
    {
        await using var host = await StartAsync();

        var (near, nearExpires) = await LangCookieAsync(host, "lang=" + Stamped("de-de", TimeSpan.FromDays(31), TimeSpan.FromDays(390)));
        var (past, _) = await LangCookieAsync(host, "lang=" + Stamped("de-de", TimeSpan.FromDays(31), TimeSpan.FromDays(396)));

        Assert.NotNull(near);
        Assert.Equal(Now.AddDays(5), nearExpires);
        Assert.Null(past);
    }

    [Fact]
    public async Task Name_and_timing_come_from_the_Site()
    {
        await using var host = await StartAsync(o =>
        {
            o.Cultures.CookieName = "language";
            o.Cultures.CookieLifetime = TimeSpan.FromDays(30);
            o.Cultures.CookieRenewAfter = TimeSpan.FromDays(1);
            o.Cultures.CookieMaxAge = null;
        });

        var (value, expires) = await LangCookieAsync(host, "language=" + Stamped("de-de", TimeSpan.FromDays(2), TimeSpan.FromDays(4000)), "language");

        Assert.Equal(SlidingCookie.Format("de-de", Now, Now - TimeSpan.FromDays(4000)), value);
        Assert.Equal(Now.AddDays(30), expires);
    }

    [Fact]
    public async Task A_renewal_threshold_longer_than_the_lifetime_fails_the_mount()
        => await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => StartAsync(o =>
        {
            o.Cultures.CookieLifetime = TimeSpan.FromDays(10);
            o.Cultures.CookieRenewAfter = TimeSpan.FromDays(11);
        }));

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
