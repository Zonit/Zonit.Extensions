using System.Text.RegularExpressions;

namespace Zonit.Extensions.Text;

public sealed partial class TextAnalyzer(string text) : TextBase<TextAnalyzer>(text)
{
    private readonly string Text = text;

    /// <inheritdoc />
    protected override TextAnalyzer Create(string text) => new(text);

    /// <summary>
    /// Approximate reading time, at 200 words per minute plus half a second per punctuation mark.
    /// </summary>
    public TimeSpan ReadingTime
    {
        get {
            const int wordsPerMinute = 200;

            if (string.IsNullOrWhiteSpace(Text) || wordsPerMinute <= 0)
                return TimeSpan.Zero;

            int wordCount = Text.Split(Separators, SplitOptions).Length;
            double minutes = wordCount / (double)wordsPerMinute;

            // Punctuation slows reading down.
            int punctuationMarks = Text.Count(c => c == '.' || c == ',' || c == ';' || c == ':' || c == '!' || c == '?');
            double additionalSeconds = punctuationMarks * 0.5;

            return TimeSpan.FromSeconds(minutes * 60 + additionalSeconds);
        }
    }

    public Dictionary<string, int> CountWordOccurrences(bool caseSensitive = false)
    {
        if (string.IsNullOrWhiteSpace(Text))
            return [];

        string processedText = caseSensitive ? Text : Text.ToLowerInvariant();
        string[] words = processedText.Split(Separators, SplitOptions);

        var wordOccurrences = new Dictionary<string, int>();

        foreach (string word in words)
        {
            if (wordOccurrences.TryGetValue(word, out int value))
                wordOccurrences[word] = value + 1;
            else
                wordOccurrences[word] = 1;
        }

        return wordOccurrences;
    }



    private int EstimateSyllables()
    {
        var words = Text.Split(Separators, SplitOptions);
        int total = 0;

        // Each run of vowels is one syllable. Polish ą, ę and ó are vowels; ł, ś, ź, ć and ń are not.
        foreach (var word in words)
        {
            int count = VowelRunRegex().Count(word);
            total += Math.Max(1, count);
        }

        return total;
    }



    #region Advanced Analysis

    /// <summary>
    /// Flesch reading-ease score from 0 to 100: higher is easier to read. Text without words scores 0.
    /// </summary>
    public double ReadabilityScore
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Text))
                return 0;

            int totalWords = Text.Split(Separators, SplitOptions).Length;
            if (totalWords == 0)
                return 0; // "..." has no words: the formula would divide by zero and return NaN.

            int totalSentences = Math.Max(1, SentenceRegex().Count(Text));
            int totalSyllables = EstimateSyllables();

            // Flesch reading ease.
            double score = 206.835 - 1.015 * (totalWords / (double)totalSentences) - 84.6 * (totalSyllables / (double)totalWords);

            // Clamp to 0-100.
            return Math.Max(0, Math.Min(100, score));
        }
    }

    /// <summary>
    /// Vocabulary complexity from 0 to 100, from the unique-word ratio and word lengths.
    /// </summary>
    public double VocabularyComplexity
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Text))
                return 0;

            var words = Text.Split(Separators, SplitOptions);
            if (words.Length == 0)
                return 0;

            var uniqueWords = new HashSet<string>(
                words.Select(w => w.ToLowerInvariant().Trim()),
                StringComparer.OrdinalIgnoreCase
            );

            // Unique words over all words.
            double uniqueRatio = uniqueWords.Count / (double)words.Length;

            // Average word length.
            double avgWordLength = words.Average(w => w.Length);

            // Share of long words (over 6 characters).
            double longWordsPercent = words.Count(w => w.Length > 6) / (double)words.Length;

            // Combined score, 0-100.
            return Math.Min(100, (uniqueRatio * 33) + (avgWordLength * 3) + (longWordsPercent * 40));
        }
    }

    #endregion

    [GeneratedRegex(@"[.!?]+(?=\s+|$)")]
    private static partial Regex SentenceRegex();

    [GeneratedRegex("[aeiouyąęóAEIOUYĄĘÓ]+")]
    private static partial Regex VowelRunRegex();
}
