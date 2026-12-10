using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Zonit.Extensions.Tests.Infrastructure;
using Zonit.Extensions.Website;
using Zonit.Extensions.Website.Authentication;

namespace Zonit.Extensions.Tests.Website;

/// <summary>
/// [RequirePermission] / [RequireRole] on page components under .NET 11, where
/// <c>AuthorizeRouteView</c> also honours <see cref="IAuthorizationRequirementData"/> — and why the
/// synthetic <c>zonit:permission:</c> / <c>zonit:role:</c> policy names stay.
/// </summary>
public class AuthorizationMetadataTests
{
    // ── Route level, through the whole kernel (endpoint metadata → AuthorizationMiddleware) ──

    private static Task<WebsiteTestHost> StartWithPagesAsync() => WebsiteTestHost.StartAsync(
        website: w => w.AddArea<AuthorizationTestArea>(),
        site: o => o.AddArea<AuthorizationTestArea>());

    [Theory]
    [InlineData("orders.read", HttpStatusCode.OK)]
    [InlineData("orders.*", HttpStatusCode.OK)]
    [InlineData("billing.read", HttpStatusCode.Forbidden)]
    public async Task Route_level_RequirePermission_is_enforced(string granted, HttpStatusCode expected)
    {
        await using var host = await StartWithPagesAsync();
        host.Auth.Add("token-1", CountingAuthSource.User(permissions: [granted]));

        using var response = await host.GetAsync(PermissionPage.Path, "token-1");

        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.OK)
            Assert.Contains(PermissionPage.Marker, await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("admin", HttpStatusCode.OK)]
    [InlineData("editor", HttpStatusCode.Forbidden)]
    public async Task Route_level_RequireRole_is_enforced(string role, HttpStatusCode expected)
    {
        // Threw "The AuthorizationPolicy named: 'zonit:role:admin' was not found" before 11.0.
        await using var host = await StartWithPagesAsync();
        host.Auth.Add("token-1", CountingAuthSource.User(roles: [role]));

        using var response = await host.GetAsync(RolePage.Path, "token-1");

        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.OK)
            Assert.Contains(RolePage.Marker, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Route_level_attribute_challenges_an_anonymous_request()
    {
        await using var host = await StartWithPagesAsync();

        using var response = await host.GetAsync(PermissionPage.Path);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ── AuthorizeRouteView / AuthorizeView, rendered directly (the interactive-navigation path) ──

    [Theory]
    [InlineData(typeof(PermissionPage), "orders.read", null, true)]
    [InlineData(typeof(PermissionPage), "billing.read", null, false)]
    [InlineData(typeof(RolePage), null, "admin", true)]
    [InlineData(typeof(RolePage), null, "editor", false)]
    [InlineData(typeof(RequirementOnlyPage), "orders.read", null, true)]
    [InlineData(typeof(RequirementOnlyPage), "billing.read", null, false)]
    public async Task AuthorizeRouteView_enforces_the_page_attribute(Type page, string? permission, string? role, bool allowed)
    {
        var html = await RenderAsync(User(permission, role), b =>
        {
            b.OpenComponent<AuthorizeRouteView>(0);
            b.AddComponentParameter(1, nameof(AuthorizeRouteView.RouteData), new RouteData(page, new Dictionary<string, object?>()));
            b.AddComponentParameter(2, nameof(AuthorizeRouteView.NotAuthorized),
                (RenderFragment<AuthenticationState>)(_ => n => n.AddContent(0, "denied")));
            b.CloseComponent();
        });

        Assert.Equal(allowed ? Marker(page) : "denied", html);
    }

    [Theory]
    [InlineData("orders.read", "orders.read", true)]
    [InlineData("zonit:permission:orders.read", "orders.*", true)]
    [InlineData("orders.read", "billing.read", false)]
    [InlineData("zonit:role:admin", null, false)]
    public async Task AuthorizeView_Policy_resolves_permission_and_role_names(string policy, string? permission, bool allowed)
    {
        var html = await RenderAsync(User(permission, role: null), b =>
        {
            b.OpenComponent<AuthorizeView>(0);
            b.AddComponentParameter(1, nameof(AuthorizeView.Policy), policy);
            b.AddComponentParameter(2, nameof(AuthorizeView.Authorized), (RenderFragment<AuthenticationState>)(_ => n => n.AddContent(0, "yes")));
            b.AddComponentParameter(3, nameof(AuthorizeView.NotAuthorized), (RenderFragment<AuthenticationState>)(_ => n => n.AddContent(0, "no")));
            b.CloseComponent();
        });

        Assert.Equal(allowed ? "yes" : "no", html);
    }

    [Fact]
    public async Task AuthorizeView_Policy_resolves_the_synthetic_role_name()
    {
        var html = await RenderAsync(User(permission: null, role: "admin"), b =>
        {
            b.OpenComponent<AuthorizeView>(0);
            b.AddComponentParameter(1, nameof(AuthorizeView.Policy), "zonit:role:admin");
            b.AddComponentParameter(2, nameof(AuthorizeView.Authorized), (RenderFragment<AuthenticationState>)(_ => n => n.AddContent(0, "yes")));
            b.CloseComponent();
        });

        Assert.Equal("yes", html);
    }

    // ── Why the synthetic policy stays ──

    [Fact]
    public async Task Code_that_reads_only_IAuthorizeData_keeps_enforcing_the_permission()
    {
        // The pre-.NET 11 overload, still what third-party code and hand-written menu filters call.
        // With the synthetic Policy the permission survives; a requirement-only attribute degrades
        // to "any signed-in user" — fail-open. That is the reason the Policy is not removed.
        using var services = AuthorizationServices(User(permission: null, role: null));
        var provider = services.GetRequiredService<IAuthorizationPolicyProvider>();

        var withPolicy = await AuthorizationPolicy.CombineAsync(provider, (IEnumerable<IAuthorizeData>)[new RequirePermissionAttribute("orders.read")]);
        var requirementOnly = await AuthorizationPolicy.CombineAsync(provider, (IEnumerable<IAuthorizeData>)[new RequirementOnlyPermissionAttribute("orders.read")]);

        Assert.Contains(withPolicy!.Requirements, r => r is RequirePermissionAttribute);
        Assert.DoesNotContain(requirementOnly!.Requirements, r => r is RequirePermissionAttribute);
    }

    [Fact]
    public async Task Both_metadata_paths_of_one_attribute_agree()
    {
        // .NET 11 CombineAsync(provider, metadata): an attribute that is IAuthorizeData AND
        // IAuthorizationRequirementData contributes to both buckets, so the permission is checked
        // twice — redundant, never contradictory.
        using var services = AuthorizationServices(User(permission: "orders.read", role: null));
        var provider = services.GetRequiredService<IAuthorizationPolicyProvider>();

        var policy = await AuthorizationPolicy.CombineAsync(provider, (IEnumerable<object>)[new RequirePermissionAttribute("orders.read")]);

        Assert.Equal(2, policy!.Requirements.OfType<RequirePermissionAttribute>().Count());
        var result = await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(User(permission: "orders.read", role: null), policy);
        Assert.True(result.Succeeded);
    }

    // ── helpers ──

    private static ClaimsPrincipal User(string? permission, string? role)
        => IdentityClaimsBuilder.BuildPrincipal(CountingAuthSource.User(
            roles: role is null ? null : [role],
            permissions: permission is null ? null : [permission]));

    private static string Marker(Type page) => (string)page.GetField("Marker")!.GetValue(null)!;

    private static ServiceProvider AuthorizationServices(ClaimsPrincipal user)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddAuthorizationCore();
        // The same three registrations AddWebsite makes.
        services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();
        services.AddSingleton<IAuthorizationHandler, RoleAuthorizationHandler>();
        services.AddSingleton<AuthenticationStateProvider>(new FixedAuthenticationStateProvider(user));
        services.AddSingleton<NavigationManager, TestNavigationManager>();
        return services.BuildServiceProvider();
    }

    private static async Task<string> RenderAsync(ClaimsPrincipal user, RenderFragment content)
    {
        await using var services = AuthorizationServices(user);
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);

        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await renderer.RenderComponentAsync<CascadingAuthenticationState>(ParameterView.FromDictionary(
                new Dictionary<string, object?> { [nameof(CascadingAuthenticationState.ChildContent)] = content }));
            await output.QuiescenceTask;
            return output.ToHtmlString();
        });
    }

    private sealed class FixedAuthenticationStateProvider(ClaimsPrincipal user) : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(user));
    }

    private sealed class TestNavigationManager : NavigationManager
    {
        public TestNavigationManager() => Initialize("http://localhost/", "http://localhost/");
    }
}

/// <summary>Mounts the test pages below on a Site.</summary>
public sealed class AuthorizationTestArea : IWebsiteArea
{
    public string Key => "authorization-tests";
}

[Route(Path)]
[RequirePermission("orders.read")]
public sealed class PermissionPage : ComponentBase
{
    public const string Path = "/authz/permission";
    public const string Marker = "permission-page";

    protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Marker);
}

[Route(Path)]
[RequireRole("admin")]
public sealed class RolePage : ComponentBase
{
    public const string Path = "/authz/role";
    public const string Marker = "role-page";

    protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Marker);
}

/// <summary>What [RequirePermission] would be without its synthetic Policy.</summary>
[Route(Path)]
[RequirementOnlyPermission("orders.read")]
public sealed class RequirementOnlyPage : ComponentBase
{
    public const string Path = "/authz/requirement-only";
    public const string Marker = "requirement-only-page";

    protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Marker);
}

/// <summary>An [Authorize] that carries the permission only as requirement data, with no Policy name.</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class RequirementOnlyPermissionAttribute(string permission) : AuthorizeAttribute, IAuthorizationRequirementData
{
    public IEnumerable<IAuthorizationRequirement> GetRequirements()
    {
        var requirement = new RequirePermissionAttribute(permission);
        return [requirement];
    }
}
