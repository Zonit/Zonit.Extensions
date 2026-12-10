using System.ComponentModel;
using System.Text.Json;
using Zonit.Extensions.Website;

namespace Zonit.Extensions.Tests.ValueObjects;

public class UrlPathTests
{
    // ===== Accepted paths =====

    [Theory]
    [InlineData("/")]
    [InlineData("/orders")]
    [InlineData("/orders?id=1")]
    [InlineData("/orders#top")]
    [InlineData("orders/42")]
    [InlineData("./v1:foo")]
    [InlineData("/files/v1:foo")]
    [InlineData("/redirect?to=https://example.com")]
    [InlineData("orders?at=12:30")]
    [InlineData("/javascript:alert(1)")]   // a rooted path; see ToHref for how it is rendered
    [InlineData("/files\\name")]            // a backslash past the start is only a character
    public void Accepts_in_site_paths(string input)
    {
        Assert.True(UrlPath.TryCreate(input, out var path));
        Assert.Equal(input, path.Value);
        Assert.Equal(path, new UrlPath(input));
    }

    [Fact]
    public void Trims_surrounding_whitespace()
    {
        Assert.True(UrlPath.TryCreate("  /orders  ", out var path));
        Assert.Equal("/orders", path.Value);
    }

    // ===== Rejected input =====

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("JavaScript:alert(1)")]
    [InlineData("  javascript:alert(1)")]
    [InlineData("javascript:/alert(1)")]
    [InlineData("data:text/html,<script>alert(1)</script>")]
    [InlineData("vbscript:msgbox(1)")]
    [InlineData("mailto:someone@example.com")]
    [InlineData("tel:+48123456789")]
    [InlineData("https://evil.com")]
    [InlineData("http://evil.com/x")]
    [InlineData("ftp://evil.com")]
    [InlineData("web+app:thing")]
    [InlineData("v1:foo")]                  // RFC 3986: a scheme may hold digits after the first letter
    [InlineData("orders:42")]
    public void Rejects_schemes(string input)
    {
        Assert.False(UrlPath.TryCreate(input, out var path));
        Assert.Equal(UrlPath.Empty, path);
        Assert.Throws<ArgumentException>(() => new UrlPath(input));
    }

    [Theory]
    [InlineData("//evil.com")]
    [InlineData("/\\evil.com")]
    [InlineData("\\/evil.com")]
    [InlineData("\\\\evil.com")]
    [InlineData("\\evil.com")]              // ToAbsolutePath would turn it into "/\evil.com"
    public void Rejects_protocol_relative_forms(string input)
    {
        Assert.False(UrlPath.TryCreate(input, out _));
        Assert.Throws<ArgumentException>(() => new UrlPath(input));
    }

    [Theory]
    [InlineData("java\tscript:alert(1)")]
    [InlineData("java\nscript:alert(1)")]
    [InlineData("/\t/evil.com")]
    [InlineData("/ord\r\ners")]             // trailing whitespace is trimmed, inner is not
    [InlineData("/orders\0")]
    [InlineData("/orders\u007F")]
    public void Rejects_control_characters(string input)
    {
        Assert.False(UrlPath.TryCreate(input, out _));
        Assert.Throws<ArgumentException>(() => new UrlPath(input));
    }

    [Fact]
    public void Rejects_over_long_paths()
    {
        Assert.True(UrlPath.TryCreate("/" + new string('a', UrlPath.MaxLength - 1), out _));
        Assert.False(UrlPath.TryCreate("/" + new string('a', UrlPath.MaxLength), out _));
    }

    // ===== Blank input =====

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void TryCreate_fails_on_blank_like_the_other_value_objects(string? input)
    {
        Assert.False(UrlPath.TryCreate(input, out var path));
        Assert.Equal(UrlPath.Empty, path);
        Assert.False(UrlPath.TryParse(input, null, out _));
        Assert.False(UrlPath.TryParse(input.AsSpan(), null, out _));
    }

    [Fact]
    public void Constructor_and_implicit_conversion_still_map_blank_to_Empty()
    {
        Assert.Equal(UrlPath.Empty, new UrlPath(null));
        Assert.Equal(UrlPath.Empty, new UrlPath("  "));
        UrlPath fromNull = (string?)null;
        Assert.Equal(UrlPath.Empty, fromNull);
    }

    [Fact]
    public void Implicit_conversion_turns_rejected_input_into_Empty()
    {
        UrlPath path = "javascript:alert(1)";
        Assert.Equal(UrlPath.Empty, path);
    }

    [Fact]
    public void TypeConverter_reports_blank_as_required()
    {
        var converter = TypeDescriptor.GetConverter(typeof(UrlPath));

        Assert.Equal(new UrlPath("/orders"), converter.ConvertFromInvariantString("/orders"));
        var blank = Assert.Throws<FormatException>(() => converter.ConvertFromInvariantString(""));
        Assert.Equal("UrlPath is required.", blank.Message);
        Assert.Throws<FormatException>(() => converter.ConvertFromInvariantString("javascript:alert(1)"));
    }

    // ===== JSON =====

    [Fact]
    public void Json_round_trips_and_reads_rejected_input_as_Empty()
    {
        var path = new UrlPath("/orders?id=1");

        Assert.Equal(path, JsonSerializer.Deserialize<UrlPath>(JsonSerializer.Serialize(path)));
        Assert.Equal(UrlPath.Empty, JsonSerializer.Deserialize<UrlPath>("\"\""));
        Assert.Equal(UrlPath.Empty, JsonSerializer.Deserialize<UrlPath>("null"));
        Assert.Equal(UrlPath.Empty, JsonSerializer.Deserialize<UrlPath>("\"javascript:alert(1)\""));
    }

    // ===== Rendering =====

    [Theory]
    [InlineData("/orders", "orders")]
    [InlineData("orders/42", "orders/42")]
    [InlineData("/", "./")]
    [InlineData("/javascript:alert(1)", "./javascript:alert(1)")]
    [InlineData("/files/v1:foo", "files/v1:foo")]
    [InlineData("/orders?at=12:30", "orders?at=12:30")]
    [InlineData("./v1:foo", "./v1:foo")]
    public void ToHref_never_turns_a_path_into_a_scheme(string input, string expected)
        => Assert.Equal(expected, new UrlPath(input).ToHref());

    [Fact]
    public void ToHref_of_Empty_stays_empty()
        => Assert.Equal(string.Empty, UrlPath.Empty.ToHref());
}
