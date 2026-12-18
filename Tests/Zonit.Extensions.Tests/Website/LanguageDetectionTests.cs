using System.Globalization;
using System.Net;
using Microsoft.Extensions.Primitives;
using Zonit.Extensions.Cultures.Options;
using Zonit.Extensions.Tests.Infrastructure;
using Zonit.Extensions.Website;
using Zonit.Extensions.Website.Middlewares;

namespace Zonit.Extensions.Tests.Website;

/// <summary>URL prefix &gt; cookie &gt; Accept-Language &gt; tenant language &gt; DefaultCulture.</summary>
public class LanguageDetectionTests
{
    private static readonly CultureOption Options = new() { DefaultCulture = "en-us", SupportedCultures = ["en-us", "pl-pl", "pt-br"] };

    [Theory]
    [InlineData("pl", "pl-pl")]                                   // Firefox in Polish sends the bare language
    [InlineData("pl-PL,pl;q=0.9,en-US;q=0.8", "pl-pl")]
    [InlineData("de-DE,de;q=0.9,pl;q=0.8,en;q=0.7", "pl-pl")]     // first supported, not first sent
    [InlineData("en;q=0.5,pl;q=0.9", "pl-pl")]                    // quality wins over order
    [InlineData("pt-PT", "pt-br")]                                // same language, other region
    [InlineData("en-GB", "en-us")]
    [InlineData("pl;q=0", null)]                                  // q=0 means "not this"
    [InlineData("ja,zh", null)]
    public void Accept_language_is_negotiated_against_the_supported_cultures(string header, string? expected)
    {
        var found = CultureMiddleware.TryNegotiate(new StringValues(header), Options, out var culture);

        Assert.Equal(expected is not null, found);
        if (expected is not null)
            Assert.Equal(expected, culture);
    }

    [Fact]
    public void Untrusted_text_is_matched_without_creating_cultures()
    {
        Assert.False(CultureMiddleware.TryMatchSupported("x-" + Guid.NewGuid().ToString("N")[..8], Options, out _));
        Assert.False(CultureMiddleware.TryMatchSupported(new string('a', 500), Options, out _));
    }

    private static Task<WebsiteTestHost> PrefixedHost(Action<SiteOptions>? more = null, Action<Microsoft.Extensions.DependencyInjection.IServiceCollection>? services = null)
        => WebsiteTestHost.StartAsync(
            website: w => w.AddArea<TestPagesArea>(),
            services: services,
            site: o =>
            {
                o.AddArea<TestPagesArea>();
                o.Cultures.Strategy = CultureUrlStrategy.Prefix;
                more?.Invoke(o);
            });

    [Theory]
    [InlineData("pl", "/pl/test/public")]
    [InlineData("pl-PL,pl;q=0.9", "/pl/test/public")]
    [InlineData("ja", "/en/test/public")]
    public async Task An_unprefixed_page_redirects_into_the_visitors_language(string acceptLanguage, string expected)
    {
        await using var host = await PrefixedHost();

        using var response = await host.GetAsync("/test/public", configure: r =>
        {
            r.Headers.Add("Accept", "text/html");
            r.Headers.Add("Accept-Language", acceptLanguage);
        });

        Assert.True(response.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.MovedPermanently or HttpStatusCode.Found,
            response.StatusCode.ToString());
        Assert.Equal(expected, response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task A_post_to_a_non_canonical_path_is_not_redirected()
    {
        await using var host = await PrefixedHost();

        using var request = new HttpRequestMessage(HttpMethod.Post, "/pl/test/public/");
        request.Content = new FormUrlEncodedContent([new("a", "1")]);
        using var response = await host.Client.SendAsync(request);

        Assert.NotEqual(HttpStatusCode.MovedPermanently, response.StatusCode);
    }

    [Theory]
    [InlineData(null, "/en/test/public")]
    [InlineData("pl-PL", "/pl/test/public")]
    public async Task Without_a_preference_the_tenant_language_then_DefaultCulture_applies(string? tenantLanguage, string expected)
    {
        await using var host = await WebsiteTestHost.StartAsync(
            website: w => w.AddArea<TestPagesArea>(),
            configuration: tenantLanguage is null ? null : [new("Tenants:site:Language", tenantLanguage)],
            site: o =>
            {
                o.AddArea<TestPagesArea>();
                o.Cultures.Strategy = CultureUrlStrategy.Prefix;
            });

        using var response = await host.GetAsync("/test/public", configure: r => r.Headers.Add("Accept", "text/html"));

        Assert.Equal(expected, response.Headers.Location?.OriginalString);
    }
}
