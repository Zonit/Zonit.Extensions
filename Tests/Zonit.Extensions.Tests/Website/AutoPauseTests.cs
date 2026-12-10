using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Endpoints;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Zonit.Extensions.Tests.Infrastructure;
using Zonit.Extensions.Website;

namespace Zonit.Extensions.Tests.Website;

/// <summary><c>SiteOptions.AutoPause</c> → .NET 11 <c>AddAutoPause</c> on the Site's Razor components endpoint.</summary>
public partial class AutoPauseTests
{
    private static Task<WebsiteTestHost> StartAsync(WebsiteMode mode, Action<AutoPauseOptions>? pause = null)
        => WebsiteTestHost.StartAsync(
            website: w => w.AddArea<TestPagesArea>(),
            site: o =>
            {
                o.AddArea<TestPagesArea>();
                o.Mode = mode;
                pause?.Invoke(o.AutoPause);
            });

    private static BrowserOptions? PageBrowserOptions(WebsiteTestHost host)
    {
        var page = host.App.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .Single(e => e.Metadata.GetMetadata<ComponentTypeMetadata>()?.Type == typeof(PublicPage));
        return page.Metadata.GetMetadata<BrowserOptions>();
    }

    [Fact]
    public async Task Off_by_default_adds_nothing()
    {
        await using var host = await StartAsync(WebsiteMode.Server);

        Assert.Null(PageBrowserOptions(host));
        Assert.DoesNotContain("autoPause", await BrowserConfigurationAsync(host));
    }

    [Fact]
    public async Task Enabled_adds_AddAutoPause_with_the_framework_default_delay()
    {
        await using var host = await StartAsync(WebsiteMode.Server, p => p.Enabled = true);

        var extensions = PageBrowserOptions(host)!.InteractiveServer.Extensions;
        Assert.True(extensions["autoPauseEnabled"].GetBoolean());
        Assert.Equal(120_000, extensions["autoPauseHiddenDelayMilliseconds"].GetInt64());
    }

    [Fact]
    public async Task HiddenDelay_reaches_the_browser_configuration()
    {
        await using var host = await StartAsync(WebsiteMode.Server, p =>
        {
            p.Enabled = true;
            p.HiddenDelay = TimeSpan.FromSeconds(30);
        });

        // Extensions are flattened into "server" (JsonExtensionData), where the initializer reads them.
        using var config = JsonDocument.Parse(await BrowserConfigurationAsync(host));
        var server = config.RootElement.GetProperty("server");
        Assert.True(server.GetProperty("autoPauseEnabled").GetBoolean());
        Assert.Equal(30_000, server.GetProperty("autoPauseHiddenDelayMilliseconds").GetInt64());
    }

    [Fact]
    public async Task Auto_mode_is_wired_too()
    {
        await using var host = await StartAsync(WebsiteMode.Auto, p => p.Enabled = true);

        Assert.True(PageBrowserOptions(host)!.InteractiveServer.Extensions["autoPauseEnabled"].GetBoolean());
    }

    [Fact]
    public async Task Static_mode_has_no_circuit_and_ignores_the_switch()
    {
        await using var host = await StartAsync(WebsiteMode.Static, p => p.Enabled = true);

        Assert.Null(PageBrowserOptions(host));
    }

    [Fact]
    public async Task Non_positive_HiddenDelay_fails_when_the_Site_is_mapped()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => StartAsync(WebsiteMode.Server, p =>
        {
            p.Enabled = true;
            p.HiddenDelay = TimeSpan.Zero;
        }));
    }

    /// <summary>The JSON inside the page's <c>&lt;!--Blazor-Configuration:base64--&gt;</c> comment, or "" when absent.</summary>
    private static async Task<string> BrowserConfigurationAsync(WebsiteTestHost host)
    {
        using var response = await host.GetAsync(PublicPage.Path, configure: r => r.Headers.Add("Accept", "text/html"));
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains(PublicPage.Marker, html);

        var match = BlazorConfiguration().Match(html);
        return match.Success ? Encoding.UTF8.GetString(Convert.FromBase64String(match.Groups[1].Value)) : "";
    }

    [GeneratedRegex("<!--Blazor-Configuration:([A-Za-z0-9+/=]+)-->")]
    private static partial Regex BlazorConfiguration();
}
