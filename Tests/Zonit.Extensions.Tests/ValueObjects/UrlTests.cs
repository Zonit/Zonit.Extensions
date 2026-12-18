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

    // ===== Equality =====

    [Theory]
    [InlineData("https://Example.COM/a", "https://example.com/a")]
    [InlineData("HTTPS://example.com/a?b=1", "https://example.com/a?b=1")]
    [InlineData("https://example.com:8080/a", "https://EXAMPLE.com:8080/a")]
    [InlineData("//CDN.example.com/lib.js", "//cdn.example.com/lib.js")]
    public void Scheme_and_host_compare_without_case(string left, string right)
    {
        Url a = left, b = right;

        Assert.True(a == b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.Equal(0, a.CompareTo(b));
    }

    [Theory]
    [InlineData("https://example.com/Reports", "https://example.com/reports")]
    [InlineData("https://example.com/a?Id=1", "https://example.com/a?id=1")]
    [InlineData("https://example.com/a#Top", "https://example.com/a#top")]
    [InlineData("https://User@example.com/", "https://user@example.com/")]
    [InlineData("/Payments", "/payments")]
    [InlineData("//cdn.example.com/Lib.js", "//cdn.example.com/lib.js")]
    public void Path_query_fragment_and_user_info_compare_exactly(string left, string right)
    {
        Url a = left, b = right;

        Assert.True(a != b);
        Assert.NotEqual(0, a.CompareTo(b));
        Assert.Equal(Math.Sign(a.CompareTo(b)), -Math.Sign(b.CompareTo(a)));
    }

    [Fact]
    public void Urls_differing_only_in_path_case_are_two_entries_in_a_set()
    {
        var set = new HashSet<Url> { "https://example.com/A", "https://example.com/a", "https://EXAMPLE.com/a" };

        Assert.Equal(2, set.Count);
    }

    // ===== MaxLength =====

    private const string Origin = "https://example.com/";

    [Fact]
    public void A_URL_of_MaxLength_characters_is_accepted()
    {
        var input = Origin + new string('a', Url.MaxLength - Origin.Length);

        Assert.True(Url.TryCreate(input, out var url));
        Assert.Equal(Url.MaxLength, url.Value.Length);
        Assert.Equal(input, new Url(input).Value);
    }

    [Fact]
    public void A_URL_longer_than_MaxLength_is_rejected()
    {
        var input = Origin + new string('a', Url.MaxLength - Origin.Length + 1);

        Assert.False(Url.TryCreate(input, out var url));
        Assert.Equal(Url.Empty, url);
        Assert.Throws<UriFormatException>(() => new Url(input));
        Assert.Throws<UriFormatException>(() => new Url(new Uri(input)));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Url>("\"" + input + "\""));
    }

    [Fact]
    public void MaxLength_counts_the_stored_form_after_percent_encoding()
    {
        // 1 000 "ł" are 1 000 characters as written and 6 000 once percent-encoded.
        var input = Origin + new string('ł', 1000);

        Assert.True(input.Length < Url.MaxLength);
        Assert.False(Url.TryCreate(input, out _));
    }

    [Fact]
    public void A_relative_URL_longer_than_MaxLength_is_rejected()
    {
        Assert.True(Url.TryCreate("/" + new string('a', Url.MaxLength - 1), out _));
        Assert.False(Url.TryCreate("/" + new string('a', Url.MaxLength), out _));
    }

    [Fact]
    public void WithQueryParameter_past_MaxLength_throws()
    {
        var url = new Url(Origin + new string('a', Url.MaxLength - Origin.Length - 4));

        Assert.Throws<UriFormatException>(() => url.WithQueryParameter("key", "value"));
    }

    [Fact]
    public void WithQueryParameter_keeps_the_other_pairs_byte_for_byte()
    {
        var signed = new Url("https://bucket.s3.amazonaws.com/a.pdf?X-Amz-Credential=AKIA%2F20261218&q=a%20b&X-Amz-Signature=abc");

        var result = signed.WithQueryParameter("download", "1");

        Assert.Equal("https://bucket.s3.amazonaws.com/a.pdf?X-Amz-Credential=AKIA%2F20261218&q=a%20b&X-Amz-Signature=abc&download=1", result.Value);
    }

    [Fact]
    public void WithQueryParameter_replaces_an_existing_key_in_place()
        => Assert.Equal("https://x.test/?a=1&b=new%20value&c=3#top",
            new Url("https://x.test/?a=1&b=2&c=3#top").WithQueryParameter("b", "new value").Value);

    [Fact]
    public void WithoutQueryParameter_removes_only_that_key()
        => Assert.Equal("https://x.test/p?q=a%20b", new Url("https://x.test/p?q=a%20b&page=2").WithoutQueryParameter("page").Value);

    [Fact]
    public void Query_parameters_work_on_a_relative_url()
        => Assert.Equal("/search?q=x&page=2", Url.Create("/search?q=x", allowRelative: true).WithQueryParameter("page", "2").Value);

    [Theory]
    [InlineData("not a url %%")]
    [InlineData("a b")]
    [InlineData("100%")]
    public void Text_that_is_not_a_relative_reference_is_rejected(string input)
    {
        Assert.False(Url.TryCreate(input, out _));
        Assert.False(((Url)input).HasValue);
    }

    [Fact]
    public void FromStorage_still_reads_a_lenient_relative_value()
        => Assert.True(Url.FromStorage("old value with spaces").HasValue);
}
