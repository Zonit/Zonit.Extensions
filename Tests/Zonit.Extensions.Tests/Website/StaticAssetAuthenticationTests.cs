using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Zonit.Extensions.Tests.Infrastructure;
using Zonit.Extensions.Website;

namespace Zonit.Extensions.Tests.Website;

/// <summary>
/// A signed-in user's static-asset requests must not reach <c>IAuthSource</c>; everything else
/// still authenticates.
/// </summary>
public class StaticAssetAuthenticationTests
{
    [Fact]
    public async Task Static_asset_request_does_not_call_IAuthSource()
    {
        await using var host = await WebsiteTestHost.StartAsync();
        host.Auth.Add("token-1", CountingAuthSource.User());

        using var response = await host.GetAsync(WebsiteTestHost.AssetPath, "token-1");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(WebsiteTestHost.AssetBody, await response.Content.ReadAsStringAsync());
        Assert.Equal(0, host.Auth.Lookups);
    }

    [Fact]
    public async Task Endpoint_request_still_authenticates()
    {
        await using var host = await WebsiteTestHost.StartAsync();
        host.Auth.Add("token-1", CountingAuthSource.User(name: "Alice"));

        using var response = await host.GetAsync("/api/whoami", "token-1");

        Assert.Equal("Alice", await response.Content.ReadAsStringAsync());
        Assert.Equal(1, host.Auth.Lookups);
    }

    [Fact]
    public async Task Sub_mount_static_asset_does_not_call_IAuthSource()
    {
        // Sub-mount first, root last — the order UseWebsite enforces. The asset is matched
        // inside the /admin branch after UsePathBase strips the prefix.
        await using var host = await WebsiteTestHost.StartAsync(mountFirst: app => app.UseWebsite("/admin", o =>
        {
            o.HttpsRedirection = false;
            o.ExceptionHandlerPath = null;
            o.Mode = WebsiteMode.Static;
        }));
        host.Auth.Add("token-1", CountingAuthSource.User());

        using var response = await host.GetAsync("/admin" + WebsiteTestHost.AssetPath, "token-1");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, host.Auth.Lookups);
    }

    [Fact]
    public async Task Static_asset_authenticates_when_a_fallback_policy_applies_to_it()
    {
        // FallbackPolicy covers every endpoint without authorization metadata, static assets
        // included — the principal is needed, so the lookup must happen.
        await using var host = await WebsiteTestHost.StartAsync(services: s =>
            s.Configure<AuthorizationOptions>(o =>
                o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build()));
        host.Auth.Add("token-1", CountingAuthSource.User());

        using var response = await host.GetAsync(WebsiteTestHost.AssetPath, "token-1");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, host.Auth.Lookups);
    }

    [Fact]
    public async Task Anonymous_request_never_calls_IAuthSource()
    {
        await using var host = await WebsiteTestHost.StartAsync();

        using var asset = await host.GetAsync(WebsiteTestHost.AssetPath);
        using var api = await host.GetAsync("/api/whoami");

        Assert.Equal("anonymous", await api.Content.ReadAsStringAsync());
        Assert.Equal(0, host.Auth.Lookups);
    }
}
