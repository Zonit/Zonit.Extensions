namespace Zonit.Extensions.Tests.ValueObjects;

/// <summary>
/// Stored records are an archive: <c>FromStorage</c> reads back what an earlier version wrote even when a
/// later rule (Title/Description counted in UTF-16 chars, Url capped at 2048) rejects it as input.
/// </summary>
public class StorageReadTests
{
    private const string Emoji = "\U0001F600"; // one grapheme, two UTF-16 code units

    private static string Repeat(string s, int count) => string.Concat(Enumerable.Repeat(s, count));

    // ===== Title =====

    [Fact]
    public void A_title_valid_by_graphemes_reads_back_unchanged()
    {
        var stored = Repeat(Emoji, 31);                      // 31 graphemes (≤ 60 in 10.x), 62 chars (> 60 now)

        var title = Title.FromStorage(stored);

        Assert.True(title.HasValue);
        Assert.Equal(stored, title.Value);                   // written back unchanged
        Assert.Equal(31, title.Length);
        Assert.Equal(title, Title.FromStorage(title.Value));
    }

    [Fact]
    public void A_title_over_the_limit_is_still_rejected_as_input()
    {
        var input = Repeat(Emoji, 31);

        Assert.Throws<ArgumentException>(() => new Title(input));
        Assert.False(Title.TryCreate(input, out var title));
        Assert.False(title.HasValue);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_blank_stored_title_is_empty(string? stored)
        => Assert.Equal(Title.Empty, Title.FromStorage(stored));

    [Fact]
    public void A_stored_title_within_the_limit_equals_the_strict_one()
    {
        Assert.Equal(new Title("Zażółć  gęślą jaźń "), Title.FromStorage("Zażółć  gęślą jaźń "));
        Assert.Equal("Zażółć gęślą jaźń", Title.FromStorage("Zażółć gęślą jaźń").Value);
    }

    // ===== Description =====

    [Fact]
    public void A_description_valid_by_graphemes_reads_back_unchanged()
    {
        var stored = Repeat(Emoji, 100);                     // 100 graphemes (≤ 160 in 10.x), 200 chars (> 160 now)

        var description = Description.FromStorage(stored);

        Assert.True(description.HasValue);
        Assert.Equal(stored, description.Value);
        Assert.Equal(100, description.Length);
        Assert.Throws<ArgumentException>(() => new Description(stored));
        Assert.False(Description.TryCreate(stored, out _));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void A_blank_stored_description_is_empty(string? stored)
        => Assert.Equal(Description.Empty, Description.FromStorage(stored));

    [Fact]
    public void A_stored_description_within_the_limit_equals_the_strict_one()
        => Assert.Equal(new Description("A short text."), Description.FromStorage("A short text."));

    // ===== Url =====

    [Fact]
    public void A_url_longer_than_the_limit_reads_back_unchanged()
    {
        var stored = "https://example.com/report?token=" + Repeat("a", 3000);   // no limit in 10.x

        var url = Url.FromStorage(stored);

        Assert.True(url.HasValue);
        Assert.Equal(stored, url.Value);                     // written back unchanged
        Assert.True(url.IsAbsolute);
        Assert.Equal("example.com", url.Host);
        Assert.Equal(url, Url.FromStorage(url.Value));
    }

    [Fact]
    public void A_url_longer_than_the_limit_is_still_rejected_as_input()
    {
        var input = "https://example.com/report?token=" + Repeat("a", 3000);

        Assert.Throws<UriFormatException>(() => new Url(input));
        Assert.Throws<UriFormatException>(() => new Url(input, allowRelative: true));
        Assert.False(Url.TryCreate(input, out var url));
        Assert.False(url.HasValue);
    }

    [Theory]
    [InlineData("https://example.com/a?b=c")]
    [InlineData("https://EXAMPLE.com/Path")]
    [InlineData("/payments")]
    [InlineData("catalog/123")]
    public void A_stored_url_within_the_limit_equals_the_strict_one(string stored)
    {
        Assert.True(Url.TryCreate(stored, allowRelative: true, out var strict));

        Assert.Equal(strict, Url.FromStorage(stored));
        Assert.Equal(strict.Value, Url.FromStorage(stored).Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void A_blank_stored_url_is_empty(string? stored)
        => Assert.Equal(Url.Empty, Url.FromStorage(stored));
}
