using Zonit.Extensions.Text;

namespace Zonit.Extensions.Tests.Text;

public class TextAnalyzerTests
{
    [Theory]
    [InlineData("...")]
    [InlineData("!?")]
    public void Readability_of_text_without_words_is_zero(string text)
        => Assert.Equal(0, new TextAnalyzer(text).ReadabilityScore);

    [Fact]
    public void Polish_consonants_with_diacritics_are_not_syllables()
    {
        // "łść" has no vowel: one syllable (the minimum per word), like "ab". With ł, ś, ć counted
        // as vowels it scored lower than "ab".
        Assert.Equal(new TextAnalyzer("ab ab.").ReadabilityScore, new TextAnalyzer("łść ab.").ReadabilityScore);
    }
}
