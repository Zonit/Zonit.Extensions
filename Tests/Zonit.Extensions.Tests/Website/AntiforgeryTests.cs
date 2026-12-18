using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Rendering;
using Zonit.Extensions.Tests.Infrastructure;
using Zonit.Extensions.Website;

namespace Zonit.Extensions.Tests.Website;

/// <summary>
/// Static SSR form posts under .NET 11, where <c>WebApplication</c> also injects the header-based
/// CSRF middleware (<c>Sec-Fetch-Site</c> / <c>Origin</c>) and the Razor components endpoint enforces
/// whatever verdict the upstream middleware recorded instead of validating the token itself.
/// </summary>
public partial class AntiforgeryTests
{
    // The stale-post redirect is off here so a rejection is visible as the framework's 400; the
    // redirect has its own tests below.
    private static Task<WebsiteTestHost> StartAsync(bool antiForgery, string directory = "/", bool stalePostRedirect = false) => WebsiteTestHost.StartAsync(
        website: w => w.AddArea<TestPagesArea>(),
        directory: directory,
        site: o =>
        {
            o.AddArea<TestPagesArea>();
            o.AntiForgery = antiForgery;
            o.StalePostRedirect = stalePostRedirect;
        });

    // ── Stale tab: a refused post becomes 303 to the page ──

    [Fact]
    public async Task A_post_with_a_stale_token_is_redirected_to_the_page()
    {
        await using var host = await StartAsync(antiForgery: true, stalePostRedirect: true);
        var form = await GetFormAsync(host, FormPage.Path);

        using var response = await PostAsync(host, FormPage.Path + "?tab=1", form with { Token = null }, fetchSite: "same-origin");

        Assert.Equal(HttpStatusCode.SeeOther, response.StatusCode);
        Assert.Equal(FormPage.Path + "?tab=1", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task A_post_naming_a_form_the_page_no_longer_renders_is_redirected()
    {
        await using var host = await StartAsync(antiForgery: true, stalePostRedirect: true);
        var form = await GetFormAsync(host, FormPage.Path);

        var request = new HttpRequestMessage(HttpMethod.Post, FormPage.Path)
        {
            Content = new FormUrlEncodedContent([new("_handler", "gone"), new("__RequestVerificationToken", form.Token!)]),
        };
        request.Headers.Add("Cookie", form.Cookie!);
        request.Headers.Add("Sec-Fetch-Site", "same-origin");
        request.Headers.Add("Origin", "http://localhost");
        using var response = await host.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.SeeOther, response.StatusCode);
    }

    [Fact]
    public async Task A_valid_post_is_untouched()
    {
        await using var host = await StartAsync(antiForgery: true, stalePostRedirect: true);
        var form = await GetFormAsync(host, FormPage.Path);

        using var response = await PostAsync(host, FormPage.Path, form, fetchSite: "same-origin");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // ── SiteOptions.AntiForgery = true (the default): the token decides ──

    [Fact]
    public async Task Post_with_the_token_succeeds()
    {
        await using var host = await StartAsync(antiForgery: true);
        var form = await GetFormAsync(host, FormPage.Path);

        using var response = await PostAsync(host, FormPage.Path, form, fetchSite: "same-origin");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(FormPage.Submitted + "Bob", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Post_without_the_token_is_rejected_even_from_the_same_origin()
    {
        await using var host = await StartAsync(antiForgery: true);
        var form = await GetFormAsync(host, FormPage.Path);

        using var response = await PostAsync(host, FormPage.Path, form with { Token = null }, fetchSite: "same-origin");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Token_validation_overrides_the_header_verdict()
    {
        // UseAntiforgery runs after the auto-injected CSRF middleware and its token result is
        // authoritative: a valid token wins over Sec-Fetch-Site: cross-site. Proves the kernel's
        // UseAntiforgery sits after the framework's CSRF middleware, not before it.
        await using var host = await StartAsync(antiForgery: true);
        var form = await GetFormAsync(host, FormPage.Path);

        using var response = await PostAsync(host, FormPage.Path, form, fetchSite: "cross-site");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Sub_mounted_Site_validates_the_token_too()
    {
        await using var host = await StartAsync(antiForgery: true, directory: "/admin");
        var form = await GetFormAsync(host, "/admin" + FormPage.Path);

        using var ok = await PostAsync(host, "/admin" + FormPage.Path, form, fetchSite: "same-origin");
        using var rejected = await PostAsync(host, "/admin" + FormPage.Path, form with { Token = null }, fetchSite: "same-origin");

        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
    }

    // ── SiteOptions.AntiForgery = false: .NET 11 header-based protection only ──

    [Theory]
    [InlineData("same-origin", HttpStatusCode.OK)]
    [InlineData("cross-site", HttpStatusCode.BadRequest)]
    [InlineData("same-site", HttpStatusCode.BadRequest)]
    [InlineData(null, HttpStatusCode.OK)]   // neither Sec-Fetch-Site nor Origin: a non-browser client
    public async Task Without_UseAntiforgery_the_CSRF_middleware_decides(string? fetchSite, HttpStatusCode expected)
    {
        await using var host = await StartAsync(antiForgery: false);
        var form = await GetFormAsync(host, FormPage.Path);

        using var response = await PostAsync(host, FormPage.Path, form, fetchSite);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Without_UseAntiforgery_no_token_is_emitted()
    {
        await using var host = await StartAsync(antiForgery: false);

        var form = await GetFormAsync(host, FormPage.Path);

        Assert.Null(form.Token);
    }

    // ── helpers ──

    private sealed record Form(string? Token, string? Cookie);

    private static async Task<Form> GetFormAsync(WebsiteTestHost host, string path)
    {
        using var response = await host.GetAsync(path, configure: r => r.Headers.Add("Accept", "text/html"));
        var html = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{(int)response.StatusCode}: {html}");
        Assert.Contains(FormPage.Unsubmitted, html);

        var token = TokenField().Match(html);
        var cookie = response.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? cookies.FirstOrDefault(c => c.StartsWith(".AspNetCore.Antiforgery.", StringComparison.Ordinal))?.Split(';')[0]
            : null;
        return new Form(token.Success ? WebUtility.HtmlDecode(token.Groups[1].Value) : null, cookie);
    }

    private static Task<HttpResponseMessage> PostAsync(WebsiteTestHost host, string path, Form form, string? fetchSite)
    {
        var fields = new List<KeyValuePair<string, string>>
        {
            new("_handler", FormPage.FormName),
            new("Name", "Bob"),
        };
        if (form.Token is not null)
            fields.Add(new("__RequestVerificationToken", form.Token));

        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new FormUrlEncodedContent(fields) };
        if (form.Cookie is not null)
            request.Headers.Add("Cookie", form.Cookie);
        if (fetchSite is not null)
        {
            request.Headers.Add("Sec-Fetch-Site", fetchSite);
            request.Headers.Add("Origin", fetchSite == "same-origin" ? "http://localhost" : "https://attacker.example");
        }
        return host.Client.SendAsync(request);
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex TokenField();
}

/// <summary>A static SSR form: <c>@formname</c>, <c>&lt;AntiforgeryToken /&gt;</c>, <c>[SupplyParameterFromForm]</c>.</summary>
[Route(Path)]
public sealed class FormPage : ComponentBase
{
    public const string Path = "/test/form";
    public const string FormName = "contact";
    public const string Unsubmitted = "form-ready";
    public const string Submitted = "submitted:";

    [SupplyParameterFromForm]
    public string? Name { get; set; }

    private bool _submitted;

    private void Submit() => _submitted = true;

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "form");
        builder.AddAttribute(1, "method", "post");
        builder.AddAttribute(2, "onsubmit", EventCallback.Factory.Create(this, Submit));
        builder.AddNamedEvent("onsubmit", FormName);
        builder.OpenComponent<AntiforgeryToken>(3);
        builder.CloseComponent();
        builder.OpenElement(4, "input");
        builder.AddAttribute(5, "name", "Name");
        builder.CloseElement();
        builder.CloseElement();
        builder.AddContent(6, _submitted ? Submitted + Name : Unsubmitted);
    }
}
