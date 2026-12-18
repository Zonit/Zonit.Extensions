using System.Net;
using Zonit.Extensions.Tests.Infrastructure;
using Zonit.Extensions.Website;
using Zonit.Extensions.Website.Cultures;

namespace Zonit.Extensions.Tests.Website;

public class CultureSwitcherTests
{
    [Theory]
    [InlineData("/", "/en/test/switcher?returnUrl=%2Faccount", "[pl-pl]=/pl/test/switcher?returnUrl=%2Faccount;")]
    [InlineData("/admin", "/admin/en/test/switcher?a=1&b=2", "[pl-pl]=/admin/pl/test/switcher?a=1&amp;b=2;")]
    public async Task Links_keep_the_query_string(string directory, string page, string expected)
    {
        await using var host = await WebsiteTestHost.StartAsync(
            website: w => w.AddArea<TestPagesArea>(),
            directory: directory,
            site: o =>
            {
                o.AddArea<TestPagesArea>();
                o.Cultures.Strategy = CultureUrlStrategy.Prefix;
            });

        using var response = await host.GetAsync(page, configure: r => r.Headers.Add("Accept", "text/html"));
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(expected, html);
    }
}
