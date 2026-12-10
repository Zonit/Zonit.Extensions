using System.Text.Json;

namespace Zonit.Extensions.Tests.ValueObjects;

public class UrlTests
{
    // System.Uri reads "/payments" as the absolute file:///payments on Linux and macOS, and as a
    // relative reference on Windows. Url must give the Windows answer everywhere: these tests failed
    // on Linux before 11.0, where a navigation link "/payments" became "file:///payments".
    [Theory]
    [InlineData("/payments")]
    [InlineData("/payments?tab=open#top")]
    [InlineData("//cdn.example.com/lib.js")]
    [InlineData("/redirect?to=https://example.com")]
    public void A_leading_slash_is_a_relative_reference_on_every_OS(string input)
    {
        Assert.True(Url.TryCreate(input, out var url));

        Assert.Equal(input, url.Value);
        Assert.False(url.IsAbsolute);
        Assert.Null(url.Scheme);
        Assert.Null(url.Host);
        Assert.NotNull(url.Uri);
        Assert.False(url.Uri!.IsAbsoluteUri);
    }

    [Fact]
    public void A_leading_slash_reads_back_from_JSON_as_the_same_relative_reference()
    {
        var url = JsonSerializer.Deserialize<Url>("\"/payments\"");

        Assert.Equal("/payments", url.Value);
        Assert.False(url.IsAbsolute);
        Assert.Equal("\"/payments\"", JsonSerializer.Serialize(url));
    }

    // Implicit file paths (a rooted path on Unix, a drive or UNC path on Windows) are not absolute
    // URLs on any OS. Before 11.0 "C:\x" and "\\server\share" became file:// URLs on Windows.
    [Theory]
    [InlineData("/payments")]
    [InlineData("//cdn.example.com/lib.js")]
    [InlineData(@"C:\temp\report.pdf")]
    [InlineData("C:/temp/report.pdf")]
    [InlineData(@"\\server\share\report.pdf")]
    public void An_implicit_file_path_is_not_an_absolute_URL(string input)
    {
        Assert.False(Url.TryCreate(input, allowRelative: false, out var url));
        Assert.Equal(Url.Empty, url);
        Assert.Throws<UriFormatException>(() => new Url(input));
    }

    [Theory]
    [InlineData(@"C:\temp\report.pdf")]
    [InlineData(@"\\server\share\report.pdf")]
    public void An_implicit_file_path_is_kept_as_a_relative_reference_without_a_file_scheme(string input)
    {
        Assert.True(Url.TryCreate(input, out var url));

        Assert.Equal(input, url.Value);
        Assert.False(url.IsAbsolute);
        Assert.Null(url.Scheme);
    }

    [Fact]
    public void An_explicit_file_URL_is_still_absolute()
    {
        var url = new Url("file:///C:/temp/report.pdf");

        Assert.True(url.IsAbsolute);
        Assert.Equal("file", url.Scheme);
    }

    [Fact]
    public void Combine_resolves_a_leading_slash_against_the_host()
    {
        var url = new Url("https://example.com/shop/cart").Combine("/payments");

        Assert.Equal("https://example.com/payments", url.Value);
    }

    [Fact]
    public void Combine_resolves_a_relative_path_against_the_base()
    {
        var url = new Url("https://example.com/shop/").Combine("cart?id=1");

        Assert.Equal("https://example.com/shop/cart?id=1", url.Value);
    }
}
