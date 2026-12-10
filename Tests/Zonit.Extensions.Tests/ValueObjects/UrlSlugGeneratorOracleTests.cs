using System.Text;
using System.Text.RegularExpressions;
using Diacritics.Extensions;

namespace Zonit.Extensions.Tests.ValueObjects;

/// <summary>
/// The one-pass slug generator must produce byte-identical slugs to the regex pipeline it replaced
/// (kept here verbatim as the oracle), so a slug generated again from a stored title still matches
/// the stored one.
/// </summary>
public partial class UrlSlugGeneratorOracleTests
{
    public static IEnumerable<object[]> Corpus()
    {
        string[] titles =
        [
            "Zażółć gęślą jaźń",
            "ZAŻÓŁĆ GĘŚLĄ JAŹŃ — wielkie litery",
            "Łódź, Kraków i Gdańsk: przewodnik 2026",
            "Świętokrzyskie / Podkarpackie & Małopolskie",
            "Ćma, żaba, źrebię — ŹDŹBŁO",
            "Jak zarobić 1 000 zł? Poradnik (2026)",
            "Hello, World!",
            "  leading and trailing  ",
            "multiple   spaces\tand\ttabs\r\nand lines",
            "a!b a ! b a-!-b a - b a--b --a-- ",
            "already-a-slug",
            "---",
            "!!!",
            "",
            "   ",
            "C# & .NET 11: what's new?",
            "Café crème brûlée à la française",
            "Straße, Größe, Übermaß",
            "Ærøskøbing og Ørsted",
            "İstanbul ılık şişe",
            "Москва и Санкт-Петербург",
            "東京 タワー",
            "emoji 👍 in 🎉 title",
            "non\u00A0breaking\u2003spaces\u3000here",
            "zero\u200Bwidth",
            "combining e\u0301 marks",
            "ﬁ ligature and Ⅻ numerals and ½ fraction",
            "K\u212A kelvin",
            "under_score and dot.separated and slash/separated",
            "123 456 789",
            "a",
            "A-B-C",
        ];

        foreach (var title in titles)
            yield return [title];

        // Over MaxLength (200), so Shorten's cut points are compared too.
        var words = new[] { "Zażółć", "gęślą", "jaźń", "Łódź", "źdźbło", "ćma", "żółw", "x", "supercalifragilistic" };
        var random = new Random(2026);
        for (var i = 0; i < 40; i++)
        {
            var builder = new StringBuilder();
            var target = random.Next(150, 420);
            while (builder.Length < target)
            {
                builder.Append(words[random.Next(words.Length)]);
                builder.Append(random.Next(6) switch { 0 => " - ", 1 => "  ", 2 => ", ", 3 => "!", _ => " " });
            }

            yield return [builder.ToString()];
        }

        yield return [new string('a', 250)];                     // one word longer than MaxLength
        yield return [new string('a', 200) + " b"];              // cut exactly at a word boundary
        yield return [new string('a', 199) + " bc"];
        yield return [string.Join(" ", Enumerable.Repeat("ąę", 120))];
    }

    [Theory]
    [MemberData(nameof(Corpus))]
    public void One_pass_generator_matches_the_regex_pipeline(string title)
    {
        var expected = OldGenerate(title, UrlSlug.MaxLength);

        Assert.Equal(expected, new UrlSlug(title).Value);
    }

    [Fact]
    public void Every_bmp_char_between_two_words_matches()
    {
        for (var c = 0; c <= char.MaxValue; c++)
        {
            if (char.IsSurrogate((char)c))
                continue;

            var title = $"Ab{(char)c}Cd {(char)c} e";
            Assert.Equal(OldGenerate(title, UrlSlug.MaxLength), new UrlSlug(title).Value);
        }
    }

    // ---- 11.0.0-preview.1 generator before the one-pass rewrite, unchanged ----

    private static string OldGenerate(string value, int maxLength) => OldShorten(OldCreateSlug(value), maxLength);

    private static string OldCreateSlug(string value)
    {
        string result = value.Trim().RemoveDiacritics();
        result = NonAlphanumericRegex().Replace(result, "");
        result = WhitespaceRegex().Replace(result, "-");
        result = MultipleHyphensRegex().Replace(result, "-");
        return result.ToLowerInvariant().Trim('-');
    }

    private static string OldShorten(string slug, int maxLength)
    {
        if (slug.Length <= maxLength)
            return slug;

        if (slug[maxLength] == '-')
            return slug[..maxLength];

        var head = slug.AsSpan(0, maxLength);
        var hyphen = head.LastIndexOf('-');
        return hyphen > 0 ? new string(head[..hyphen]) : new string(head);
    }

    [GeneratedRegex("[^A-Za-z0-9 -]+")]
    private static partial Regex NonAlphanumericRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@"-{2,}")]
    private static partial Regex MultipleHyphensRegex();
}
