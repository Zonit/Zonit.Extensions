using System.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace Zonit.Extensions.Tests.Website;

/// <summary>
/// Registration methods consumers call themselves stay public when the Website's own wiring is
/// internal: 11.0.0-preview.3 briefly hid AddWebsiteLayout&lt;T&gt; with the class that holds it.
/// </summary>
public class PublicSurfaceTests
{
    [Fact]
    public void AddWebsiteLayout_is_callable_from_a_consumer()
    {
        var method = typeof(Zonit.Extensions.Website.ExtensionsBase).Assembly.GetExportedTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .SingleOrDefault(m => m.Name == "AddWebsiteLayout" && m.IsGenericMethodDefinition);

        Assert.NotNull(method);
    }

    [Theory]
    [InlineData("AddBreadcrumbsExtension")]
    [InlineData("AddCookiesExtension")]
    [InlineData("AddLayoutsExtension")]
    [InlineData("AddNavigationsExtension")]
    [InlineData("AddToastsExtension")]
    [InlineData("UseCookiesExtension")]
    public void The_kernels_own_wiring_is_not_public(string name)
        => Assert.DoesNotContain(
            typeof(Zonit.Extensions.Website.ExtensionsBase).Assembly.GetExportedTypes()
                .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static)),
            m => m.Name == name);
}
