using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Zonit.Extensions.Tests.Website;

public class ForwardedHeadersTests
{
    private static ForwardedHeadersOptions Options(Action<IServiceCollection>? more = null)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddWebsite();
        more?.Invoke(builder.Services);
        return builder.Build().Services.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value;
    }

    private static bool Trusted(ForwardedHeadersOptions options, string address)
    {
        var ip = IPAddress.Parse(address);
        return options.KnownProxies.Contains(ip) || options.KnownIPNetworks.Any(n => n.Contains(ip));
    }

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("10.1.2.3", true)]
    [InlineData("172.18.0.5", true)]
    [InlineData("192.168.1.10", true)]
    [InlineData("8.8.8.8", false)]
    [InlineData("203.0.113.7", false)]
    public void Forwarded_headers_are_trusted_only_from_local_and_private_networks(string address, bool trusted)
        => Assert.Equal(trusted, Trusted(Options(), address));

    [Fact]
    public void An_app_can_add_its_proxy()
        => Assert.True(Trusted(
            Options(s => s.Configure<ForwardedHeadersOptions>(o => o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("173.245.48.0/20")))),
            "173.245.48.1"));
}
