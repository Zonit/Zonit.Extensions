namespace Zonit.Extensions.Tests.ValueObjects;

public class DescriptionTests
{
    [Theory]
    [InlineData("Plain text", 10)]
    [InlineData("  Spaces   are   collapsed  ", 20)]
    [InlineData("Zażółć gęślą jaźń", 17)]
    [InlineData("e\u0301 is one grapheme", 17)]
    [InlineData("Family 👨‍👩‍👧 emoji", 14)]
    public void Length_counts_graphemes_of_the_normalized_value(string input, int graphemes)
    {
        var created = new Description(input);
        Assert.True(Description.TryCreate(input, out var tried));

        Assert.Equal(graphemes, created.Length);
        Assert.Equal(graphemes, tried.Length);
        Assert.Equal(created, tried);
    }

    [Fact]
    public void Empty_has_length_zero()
    {
        Assert.Equal(0, Description.Empty.Length);
        Assert.Equal(0, default(Description).Length);
    }

    [Fact]
    public void TryCreate_normalizes_like_the_constructor()
    {
        Assert.True(Description.TryCreate("  a \t b\n c  ", out var description));

        Assert.Equal("a b c", description.Value);
        Assert.Equal(5, description.Length);
    }
}
