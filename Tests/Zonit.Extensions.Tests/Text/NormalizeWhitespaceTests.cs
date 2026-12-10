using System.Text.RegularExpressions;
using Zonit.Extensions.Text;

namespace Zonit.Extensions.Tests.Text;

public class NormalizeWhitespaceTests
{
    [Theory]
    [InlineData("a b c")]
    [InlineData(" leading and trailing ")]
    [InlineData("Zażółć gęślą jaźń")]
    [InlineData("no-whitespace")]
    [InlineData("👍 emoji")]
    public void Normalized_text_is_returned_as_is(string input)
        => Assert.Same(input, input.NormalizeWhitespace());

    [Theory]
    [InlineData("a  b", "a b")]
    [InlineData("a\tb", "a b")]
    [InlineData("a\r\nb", "a b")]
    [InlineData("a   b", "a b")]
    [InlineData("  a  ", " a ")]
    [InlineData("a　b", "a b")]
    public void Runs_of_whitespace_become_one_space(string input, string expected)
        => Assert.Equal(expected, input.NormalizeWhitespace());

    [Fact]
    public void Null_and_empty_pass_through()
    {
        Assert.Null(((string)null!).NormalizeWhitespace());
        Assert.Same(string.Empty, string.Empty.NormalizeWhitespace());
    }

    /// <summary>
    /// The fast path must skip the regex only when the regex would change nothing: every character
    /// <c>\s</c> matches, other than a lone space, has to send the text to the regex.
    /// </summary>
    [Fact]
    public void Fast_path_agrees_with_the_regex_for_every_char()
    {
        var whitespace = new Regex(@"\s+");

        for (var c = 0; c <= char.MaxValue; c++)
        {
            var single = $"a{(char)c}b";
            var doubled = $"a{(char)c}{(char)c}b";

            Assert.Equal(whitespace.Replace(single, " "), single.NormalizeWhitespace());
            Assert.Equal(whitespace.Replace(doubled, " "), doubled.NormalizeWhitespace());
        }
    }

    [Fact]
    public void Legacy_Whitespace_matches_the_extension()
        => Assert.Equal("a b", TextNormalizer.Whitespace("a \t b"));
}
