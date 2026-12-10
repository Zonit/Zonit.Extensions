using Zonit.Extensions.Tenants.Settings;
using Zonit.Extensions.Website;
using Zonit.Extensions.Website.Schema;

namespace Zonit.Extensions.Tests.Website;

/// <summary>
/// #36: a relative share image or logo is rooted at the Site's mount, as assets are. It used to be joined to the origin
/// alone, so a Site mounted at <c>/docs</c> advertised <c>https://example.com/img/share.png</c>, which does not exist.
/// </summary>
public class SeoUrlTests
{
    private const string Origin = "https://example.com";

    [Theory]
    [InlineData("img/share.png", "", "https://example.com/img/share.png")]
    [InlineData("img/share.png", "/docs", "https://example.com/docs/img/share.png")]
    [InlineData("img/share.png", "/docs/", "https://example.com/docs/img/share.png")]
    [InlineData("  img/share.png ", "/docs", "https://example.com/docs/img/share.png")]
    [InlineData("/img/share.png", "/docs", "https://example.com/img/share.png")]
    [InlineData("https://cdn.example.net/share.png", "/docs", "https://cdn.example.net/share.png")]
    [InlineData("HTTP://cdn.example.net/share.png", "/docs", "HTTP://cdn.example.net/share.png")]
    [InlineData("//cdn.example.net/share.png", "/docs", "//cdn.example.net/share.png")]
    public void File_RootsARelativePathAtTheMount(string value, string mount, string expected)
        => Assert.Equal(expected, SeoUrls.File(value, Origin, mount));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void File_NothingSet_IsNull(string? value)
        => Assert.Null(SeoUrls.File(value, Origin, "/docs"));

    [Fact]
    public void File_OriginWithATrailingSlash_DoesNotDoubleIt()
        => Assert.Equal("https://example.com/docs/img/share.png", SeoUrls.File("img/share.png", Origin + "/", "/docs"));

    [Fact]
    public void Organization_RelativeLogo_IsRootedAtTheMount()
    {
        var context = new SchemaContext(
            Site: new SiteSettingsModel { Title = "Acme", LogoUrl = "img/logo.png" },
            Title: null,
            Description: null,
            Social: null,
            Breadcrumbs: [],
            Origin: Origin,
            Canonical: Origin + "/docs/",
            Image: null,
            IsHome: true,
            SitePathBase: "/docs");

        var organization = Assert.Single(SchemaComposer.Compose(null, context).OfType<SchemaOrganization>());

        Assert.Equal("https://example.com/docs/img/logo.png", organization.Logo);
    }
}
