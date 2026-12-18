using System.Net;
using Zonit.Extensions.Tests.Infrastructure;
using Zonit.Extensions.Website;

namespace Zonit.Extensions.Tests.Website;

public class DocumentDirectionTests
{
    [Theory]
    [InlineData("/ar/test/public", true)]
    [InlineData("/pl/test/public", false)]
    public async Task A_right_to_left_culture_sets_dir_on_the_html_element(string path, bool rtl)
    {
        await using var host = await WebsiteTestHost.StartAsync(
            website: w => w.AddArea<TestPagesArea>(),
            site: o =>
            {
                o.AddArea<TestPagesArea>();
                o.Cultures.Strategy = CultureUrlStrategy.Prefix;
            });

        using var response = await host.GetAsync(path, configure: r => r.Headers.Add("Accept", "text/html"));
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(rtl, html.Contains("dir=\"rtl\"", StringComparison.Ordinal));
    }
}
