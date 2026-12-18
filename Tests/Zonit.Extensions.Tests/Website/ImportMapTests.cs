using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Zonit.Extensions.Tests.Infrastructure;
using Zonit.Extensions.Website;

namespace Zonit.Extensions.Tests.Website;

/// <summary>
/// JS initializers (<c>*.lib.module.js</c>) are imported by blazor.web.js by their fingerprinted path
/// relative to <c>document.baseURI</c>; the rooted import map must catch that spelling on a prefixed Site.
/// </summary>
public partial class ImportMapTests
{
    private static Task<WebsiteTestHost> StartAsync(bool prefixed, string directory = "/") => WebsiteTestHost.StartAsync(
        website: w => w.AddArea<TestPagesArea>(),
        directory: directory,
        site: o =>
        {
            o.AddArea<TestPagesArea>();
            if (prefixed)
                o.Cultures.Strategy = CultureUrlStrategy.Prefix;
        });

    [Theory]
    [InlineData(true, "/", "/en/test/public", "/_content/Lib/Lib.fp0123abcd.lib.module.js")]
    [InlineData(false, "/", "/test/public", "/_content/Lib/Lib.fp0123abcd.lib.module.js")]
    [InlineData(true, "/admin", "/admin/en/test/public", "/admin/_content/Lib/Lib.fp0123abcd.lib.module.js")]
    public async Task Initializer_is_mapped_under_its_fingerprinted_relative_path(bool prefixed, string directory, string page, string expected)
    {
        await using var host = await StartAsync(prefixed, directory);

        var imports = await ImportsAsync(host, page);

        Assert.Equal(expected, imports["./" + WebsiteTestHost.InitializerPath]);
        // The label keys stay as they were.
        Assert.Equal(expected, imports["./" + WebsiteTestHost.InitializerLabel]);
    }

    [Fact]
    public async Task Prefixed_spelling_404s_and_the_mapped_target_serves()
    {
        // Why the map entry is needed at all: the URL blazor.web.js would otherwise import does not exist.
        await using var host = await StartAsync(prefixed: true);

        using var prefixed = await host.GetAsync("/en/" + WebsiteTestHost.InitializerPath);
        using var rooted = await host.GetAsync("/" + WebsiteTestHost.InitializerPath);

        Assert.Equal(HttpStatusCode.NotFound, prefixed.StatusCode);
        Assert.Equal(HttpStatusCode.OK, rooted.StatusCode);
        Assert.Equal(WebsiteTestHost.InitializerBody, await rooted.Content.ReadAsStringAsync());
    }

    private static async Task<Dictionary<string, string>> ImportsAsync(WebsiteTestHost host, string page)
    {
        using var response = await host.GetAsync(page, configure: r => r.Headers.Add("Accept", "text/html"));
        var html = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{(int)response.StatusCode} for {page}");

        var json = ImportMap().Match(html).Groups[1].Value;
        using var map = JsonDocument.Parse(json);
        return map.RootElement.GetProperty("imports").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!);
    }

    [Theory]
    [InlineData("")]
    [InlineData("/admin")]
    public void Integrity_keys_are_rooted_and_values_stay_hash_expressions(string @base)
    {
        var rooted = Zonit.Extensions.Website.AppBase.RootIntegrity(
            new Dictionary<string, string> { ["./_content/Lib/lib.abc123.js"] = "sha256-pHQf0123" }, @base)!;

        var (key, value) = Assert.Single(rooted);
        Assert.Equal(@base + "/_content/Lib/lib.abc123.js", key);
        Assert.Equal("sha256-pHQf0123", value);
    }

    [GeneratedRegex("<script type=\"importmap\">(.*?)</script>", RegexOptions.Singleline)]
    private static partial Regex ImportMap();
}
