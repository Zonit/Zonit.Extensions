using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Zonit.Extensions.Website;

namespace Zonit.Extensions.Tests.Infrastructure;

/// <summary>
/// Mounts every routable component in this test assembly on a Site:
/// <c>website: w =&gt; w.AddArea&lt;TestPagesArea&gt;(), site: o =&gt; o.AddArea&lt;TestPagesArea&gt;()</c>.
/// </summary>
public sealed class TestPagesArea : IWebsiteArea
{
    public string Key => "test-pages";
}

/// <summary>An anonymous page, for tests that need any page endpoint at all.</summary>
[Route(Path)]
public sealed class PublicPage : ComponentBase
{
    public const string Path = "/test/public";
    public const string Marker = "public-page";

    protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Marker);
}

/// <summary>A language switcher that prints every link's URL, one per line.</summary>
[Route(Path)]
public sealed class SwitcherPage : Zonit.Extensions.Website.Cultures.CultureSwitcherBase
{
    public const string Path = "/test/switcher";

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        foreach (var link in Links)
            builder.AddContent(0, $"[{link.Culture}]={link.Url};");
    }
}
