using System.Text.Json;

namespace Zonit.Extensions.Tests.ValueObjects;

public class TitleTests
{
    private const string Emoji = "\U0001F600"; // one grapheme, two UTF-16 code units

    [Fact]
    public void MaxLength_counts_UTF16_code_units()
    {
        var thirtyEmoji = string.Concat(Enumerable.Repeat(Emoji, 30));
        var title = new Title(thirtyEmoji);

        Assert.Equal(Title.MaxLength, title.Value.Length);
        Assert.Equal(30, title.Length);
    }

    [Fact]
    public void A_value_within_MaxLength_graphemes_but_over_MaxLength_code_units_is_rejected()
    {
        var value = string.Concat(Enumerable.Repeat(Emoji, 31)); // 31 graphemes, 62 code units

        Assert.Throws<ArgumentException>(() => new Title(value));
        Assert.False(Title.TryCreate(value, out var title));
        Assert.Equal(Title.Empty, title);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Title>(JsonSerializer.Serialize(value)));
    }

    [Fact]
    public void A_combining_mark_counts_toward_MaxLength()
    {
        var decomposed = string.Concat(Enumerable.Repeat("é", 31)); // 31 graphemes, 62 code units

        Assert.False(Title.TryCreate(decomposed, out _));
        Assert.True(Title.TryCreate(decomposed[..Title.MaxLength], out var title));
        Assert.Equal(30, title.Length);
    }

    [Theory]
    [InlineData(60, true)]
    [InlineData(61, false)]
    public void Plain_text_limit_is_unchanged(int length, bool accepted)
    {
        Assert.Equal(accepted, Title.TryCreate(new string('ż', length), out _));
    }

    [Fact]
    public void The_limit_applies_after_whitespace_is_collapsed()
    {
        var value = "  " + new string('a', 30) + "     " + new string('b', 29) + "  "; // 60 after normalizing

        Assert.True(Title.TryCreate(value, out var title));
        Assert.Equal(Title.MaxLength, title.Value.Length);
    }

    [Fact]
    public void Description_MaxLength_counts_UTF16_code_units()
    {
        var eighty = string.Concat(Enumerable.Repeat(Emoji, 80));
        var eightyOne = eighty + Emoji;

        Assert.True(Description.TryCreate(eighty, out var description));
        Assert.Equal(80, description.Length);
        Assert.False(Description.TryCreate(eightyOne, out _));
        Assert.Throws<ArgumentException>(() => new Description(eightyOne));
    }

    [Fact]
    public void CreateTruncated_cuts_on_a_grapheme_boundary()
    {
        var text = new string('a', Title.MaxLength - 1) + "\U0001F600tail"; // the emoji would straddle the limit

        var title = Title.CreateTruncated(text);

        Assert.Equal(new string('a', Title.MaxLength - 1), title.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void CreateTruncated_of_blank_is_empty(string? text)
        => Assert.Equal(Title.Empty, Title.CreateTruncated(text));

    [Fact]
    public void CreateTruncated_keeps_a_valid_title()
        => Assert.Equal("Acme  Inc".Replace("  ", " "), Title.CreateTruncated("  Acme   Inc ").Value);
}
