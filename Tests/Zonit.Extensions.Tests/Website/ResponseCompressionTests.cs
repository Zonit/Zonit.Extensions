using System.IO.Compression;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Zonit.Extensions.Tests.Infrastructure;

namespace Zonit.Extensions.Tests.Website;

/// <summary>Zstandard joins brotli and gzip in the kernel's response compression.</summary>
public class ResponseCompressionTests
{
    private const string Path = "/api/text";
    private static readonly string Body = string.Concat(Enumerable.Repeat("Zonit response compression test line. ", 100));

    private static Task<WebsiteTestHost> StartAsync(bool compression = true) => WebsiteTestHost.StartAsync(site: o =>
    {
        o.Compression = compression;
        o.MapEndpoints(ep => ep.MapGet(Path, () => Results.Text(Body, "text/plain")));
    });

    private static Task<HttpResponseMessage> GetAsync(WebsiteTestHost host, string acceptEncoding)
        => host.GetAsync(Path, configure: r => r.Headers.TryAddWithoutValidation("Accept-Encoding", acceptEncoding));

    [Fact]
    public async Task Accept_Encoding_zstd_gets_a_zstd_response()
    {
        await using var host = await StartAsync();

        using var response = await GetAsync(host, "zstd");

        Assert.Equal(["zstd"], response.Content.Headers.ContentEncoding);
        await using var zstd = new ZstandardStream(await response.Content.ReadAsStreamAsync(), CompressionMode.Decompress);
        using var reader = new StreamReader(zstd, Encoding.UTF8);
        Assert.Equal(Body, await reader.ReadToEndAsync());
    }

    [Theory]
    [InlineData("gzip, deflate, br, zstd", "zstd")]   // what Chromium sends: equal q, provider order decides
    [InlineData("gzip, deflate, br", "br")]           // no zstd (Safari)
    [InlineData("gzip", "gzip")]
    [InlineData("zstd;q=0.5, br", "br")]              // the client's q wins over provider order
    public async Task Provider_order_breaks_ties_and_q_values_win(string acceptEncoding, string expected)
    {
        await using var host = await StartAsync();

        using var response = await GetAsync(host, acceptEncoding);

        Assert.Equal([expected], response.Content.Headers.ContentEncoding);
    }

    [Fact]
    public async Task Compression_off_on_the_Site_sends_identity()
    {
        await using var host = await StartAsync(compression: false);

        using var response = await GetAsync(host, "zstd, br, gzip");

        Assert.Empty(response.Content.Headers.ContentEncoding);
        Assert.Equal(Body, await response.Content.ReadAsStringAsync());
    }
}
