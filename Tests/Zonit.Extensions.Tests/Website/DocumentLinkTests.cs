using System.Net;
using System.Text.RegularExpressions;
using Zonit.Extensions.Tests.Infrastructure;
using Zonit.Extensions.Website;

namespace Zonit.Extensions.Tests.Website;

/// <summary>
/// #32: <c>Document.AddLink</c> writes a <c>&lt;link&gt;</c> rooted at the Site's mount, and a repeated
/// <c>AddMeta</c> name replaces the earlier tag instead of emitting a second one.
/// </summary>
public partial class DocumentLinkTests
{
    [Fact]
    public async Task Links_are_rendered_and_a_relative_href_is_rooted_at_the_mount()
    {
        var head = await HeadAsync(document => document
            .AddLink("alternate", "feed.xml", type: "application/rss+xml", title: "News")
            .AddLink("me", "https://mastodon.social/@acme")
            .AddLink("apple-touch-icon", "/icons/touch.png", sizes: "180x180"));

        // The renderer encodes '+' in an attribute as &#x2B;, which browsers decode.
        var links = Links().Matches(head).Select(m => WebUtility.HtmlDecode(m.Value)).ToList();

        Assert.Contains(links, l => l.Contains("rel=\"alternate\"") && l.Contains("href=\"/admin/feed.xml\"")
            && l.Contains("type=\"application/rss+xml\"") && l.Contains("title=\"News\""));
        Assert.Contains(links, l => l.Contains("rel=\"me\"") && l.Contains("href=\"https://mastodon.social/@acme\""));
        Assert.Contains(links, l => l.Contains("rel=\"apple-touch-icon\"") && l.Contains("href=\"/icons/touch.png\"")
            && l.Contains("sizes=\"180x180\""));
    }

    [Fact]
    public async Task The_same_link_twice_is_one_tag()
    {
        var head = await HeadAsync(document => document
            .AddLink("me", "https://mastodon.social/@acme")
            .AddLink("ME", "https://mastodon.social/@acme"));

        Assert.Single(Links().Matches(head), m => m.Value.Contains("mastodon.social", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_repeated_meta_name_replaces_the_earlier_one()
    {
        var head = await HeadAsync(document => document
            .AddMeta("theme-color", "#111111")
            .AddMeta("Theme-Color", "#222222")
            .AddMeta("og:site_name", "Acme", isProperty: true));

        var themeColors = Metas().Matches(head).Where(m => m.Value.Contains("theme-color", StringComparison.OrdinalIgnoreCase)).ToList();

        var only = Assert.Single(themeColors);
        Assert.Contains("#222222", only.Value, StringComparison.Ordinal);
        Assert.Contains(Metas().Matches(head), m => m.Value.Contains("property=\"og:site_name\"", StringComparison.Ordinal));
    }

    private static async Task<string> HeadAsync(Action<DocumentOptions> document)
    {
        await using var host = await WebsiteTestHost.StartAsync(
            website: w => w.AddArea<TestPagesArea>(),
            directory: "/admin",
            site: o =>
            {
                o.AddArea<TestPagesArea>();
                o.Cultures.Strategy = CultureUrlStrategy.Prefix;
                document(o.Document);
            });

        using var response = await host.GetAsync("/admin/en/test/public", configure: r => r.Headers.Add("Accept", "text/html"));
        var html = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{(int)response.StatusCode}");

        return html[..html.IndexOf("</head>", StringComparison.Ordinal)];
    }

    [GeneratedRegex("<link [^>]*>")]
    private static partial Regex Links();

    [GeneratedRegex("<meta [^>]*>")]
    private static partial Regex Metas();
}
