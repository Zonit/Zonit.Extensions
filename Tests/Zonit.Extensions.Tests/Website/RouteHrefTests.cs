using Zonit.Extensions.Website;

namespace Zonit.Extensions.Tests.Website;

public class RouteHrefTests
{
    [Theory]
    [InlineData("/terms", "terms")]
    [InlineData("/", "./")]
    [InlineData("", "")]
    [InlineData("/javascript:alert(1)", "./javascript:alert(1)")]
    public void A_route_string_renders_like_its_UrlPath(string route, string expected)
    {
        Assert.Equal(expected, route.ToHref());
        Assert.Equal(((UrlPath)route).ToHref(), route.ToHref());
    }
}
