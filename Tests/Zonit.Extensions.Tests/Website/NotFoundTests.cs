using System.Net;
using Zonit.Extensions.Tests.Infrastructure;

namespace Zonit.Extensions.Tests.Website;

/// <summary>Issue #37: a page answers 404 with the Site's not-found page.</summary>
public class NotFoundTests
{
    private static Task<WebsiteTestHost> Host() => WebsiteTestHost.StartAsync(
        website: w => w.AddArea<TestPagesArea>(),
        site: o =>
        {
            o.AddArea<TestPagesArea>();
            o.UseNotFoundPage<NotFoundTestPage>();
        });

    [Fact]
    public async Task NotFound_in_a_page_answers_404_with_the_sites_page()
    {
        await using var host = await Host();

        using var response = await host.GetAsync("/test/items/2", configure: r => r.Headers.Add("Accept", "text/html"));
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains(NotFoundTestPage.Marker, html);
    }

    [Fact]
    public async Task A_found_item_renders_normally()
    {
        await using var host = await Host();

        using var response = await host.GetAsync("/test/items/1", configure: r => r.Headers.Add("Accept", "text/html"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("item 1", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task An_unknown_route_renders_the_sites_page()
    {
        await using var host = await Host();

        using var response = await host.GetAsync("/test/nowhere", configure: r => r.Headers.Add("Accept", "text/html"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains(NotFoundTestPage.Marker, await response.Content.ReadAsStringAsync());
    }
}
