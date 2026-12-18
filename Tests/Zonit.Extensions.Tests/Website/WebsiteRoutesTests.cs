using System.Reflection;
using Zonit.Extensions.Website;

namespace Zonit.Extensions.Tests.Website;

public class WebsiteRoutesTests
{
    private sealed class ForeignComponentsArea : IWebsiteArea
    {
        public string Key => "foreign";
        public Assembly ComponentsAssembly => typeof(Microsoft.AspNetCore.Components.ComponentBase).Assembly;
    }

    [Fact]
    public void The_router_scans_the_area_components_assembly_not_the_area_type_assembly()
    {
        var assemblies = WebsiteRoutes.ResolveAssemblies(app: null, [new ForeignComponentsArea()], additional: null);

        Assert.Contains(typeof(Microsoft.AspNetCore.Components.ComponentBase).Assembly, assemblies);
        Assert.DoesNotContain(typeof(WebsiteRoutesTests).Assembly, assemblies);
    }
}
