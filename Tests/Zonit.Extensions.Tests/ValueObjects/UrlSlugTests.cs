using System.ComponentModel;
using System.Text.Json;

namespace Zonit.Extensions.Tests.ValueObjects;

public class UrlSlugTests
{
    // 30 words of 4 letters: 149 characters once joined by hyphens.
    private static readonly string LongTitle = string.Join(" ", Enumerable.Repeat("word", 50));

    // ===== Generation =====

    [Theory]
    [InlineData("Hello World!", "hello-world")]
    [InlineData("Zażółć gęślą jaźń", "zazolc-gesla-jazn")]
    [InlineData("  --Hello--World--  ", "hello-world")]
    [InlineData("Gold", "gold")]
    [InlineData("S&P 500", "sp-500")]
    public void Generates_a_slug_from_text(string text, string expected)
    {
        Assert.Equal(expected, new UrlSlug(text).Value);
        Assert.True(UrlSlug.TryCreate(text, out var slug));
        Assert.Equal(expected, slug.Value);
        Assert.Equal(expected, ((UrlSlug)text).Value);
    }

    // ===== Nothing survives =====

    [Theory]
    [InlineData("!!!")]
    [InlineData("日本語")]
    [InlineData("---")]
    [InlineData(" - ")]
    public void TryCreate_is_false_when_no_letter_or_digit_survives(string text)
    {
        Assert.False(UrlSlug.TryCreate(text, out var slug));
        Assert.Equal(UrlSlug.Empty, slug);
        Assert.False(UrlSlug.TryParse(text, null, out _));
        Assert.False(UrlSlug.TryParse(text.AsSpan(), null, out _));
        Assert.Throws<FormatException>(() => UrlSlug.Parse(text, null));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void TryCreate_is_false_for_blank_text(string? text)
    {
        Assert.False(UrlSlug.TryCreate(text, out var slug));
        Assert.Equal(UrlSlug.Empty, slug);
    }

    [Fact]
    public void Constructor_and_implicit_conversion_still_never_fail()
    {
        var constructed = new UrlSlug("!!!");
        UrlSlug converted = "!!!";

        Assert.Equal(UrlSlug.Empty, constructed);
        Assert.False(constructed.HasValue);
        Assert.Equal("", constructed.Value);
        Assert.Equal(UrlSlug.Empty, converted);
    }

    // ===== MaxLength =====

    [Fact]
    public void MaxLength_is_the_database_column_width()
        => Assert.Equal(200, UrlSlug.MaxLength);

    [Fact]
    public void Long_text_is_cut_at_the_last_hyphen_that_fits()
    {
        var slug = new UrlSlug(LongTitle);

        Assert.Equal(199, slug.Value.Length);            // 40 whole words; the 41st does not fit
        Assert.EndsWith("-word", slug.Value);
        Assert.True(UrlSlug.TryCreate(LongTitle, out var created));
        Assert.Equal(slug, created);

        // Slug.FromText runs the same generation, cut at its own, shorter limit.
        var key = Slug.FromText(LongTitle).Value;
        Assert.Equal(119, key.Length);
        Assert.StartsWith(key + "-", slug.Value, StringComparison.Ordinal);
    }

    [Fact]
    public void A_stored_slug_longer_than_Slug_MaxLength_reads_back_unchanged()
    {
        // What a column of an earlier version can hold: reading it runs the generation again, which must not cut it.
        var stored = string.Join("-", Enumerable.Repeat("abcd", 30));   // 149 characters

        Assert.Equal(stored, new UrlSlug(stored).Value);
        Assert.Equal(stored, ((UrlSlug)stored).Value);
        Assert.True(UrlSlug.TryCreate(stored, out var created));
        Assert.Equal(stored, created.Value);
    }

    [Fact]
    public void A_single_word_longer_than_MaxLength_is_cut_hard()
    {
        var slug = new UrlSlug(new string('x', 300));

        Assert.Equal(new string('x', UrlSlug.MaxLength), slug.Value);
    }

    [Fact]
    public void A_cut_slug_is_still_in_slug_form()
    {
        var slug = new UrlSlug(LongTitle + " " + new string('y', 500));

        Assert.True(slug.Value.Length <= UrlSlug.MaxLength);
        Assert.Matches("^[a-z0-9]+(-[a-z0-9]+)*$", slug.Value);   // slug form, whole words
    }

    // ===== Uniqueness =====

    [Fact]
    public void Unique_constructor_appends_the_first_free_suffix()
    {
        var taken = new List<string> { "hello-world", "hello-world-1" };

        var slug = new UrlSlug("Hello World", _ => taken);

        Assert.Equal("hello-world-2", slug.Value);
    }

    [Fact]
    public void Unique_constructor_keeps_a_free_slug()
        => Assert.Equal("hello-world", new UrlSlug("Hello World", _ => new List<string> { "other" }).Value);

    [Fact]
    public void Unique_suffix_stays_within_MaxLength()
    {
        var baseSlug = new UrlSlug(LongTitle).Value;     // 199 characters
        var asked = new List<string>();
        var taken = new List<string> { baseSlug };

        var slug = new UrlSlug(LongTitle, b => { asked.Add(b); return taken; });

        Assert.True(slug.Value.Length <= UrlSlug.MaxLength);
        Assert.EndsWith("-word-1", slug.Value);          // the base lost a whole word, not part of one
        Assert.Matches("^[a-z0-9]+(-[a-z0-9]+)*$", slug.Value);   // slug form, whole words

        // Asked for the full base, then for the shorter base the suffix forced.
        Assert.Equal(2, asked.Count);
        Assert.Equal(baseSlug, asked[0]);
        Assert.Equal(slug.Value[..^2], asked[1]);
    }

    [Fact]
    public void Unique_constructor_does_not_ask_for_an_empty_base()
    {
        var asked = 0;

        var slug = new UrlSlug("!!!", _ => { asked++; return new List<string> { "" }; });

        Assert.Equal(UrlSlug.Empty, slug);
        Assert.Equal(0, asked);
    }

    // ===== Binding and JSON =====

    [Fact]
    public void TypeConverter_reports_text_with_nothing_to_keep()
    {
        var converter = TypeDescriptor.GetConverter(typeof(UrlSlug));

        Assert.Equal(new UrlSlug("hello-world"), converter.ConvertFromInvariantString("Hello World"));
        var error = Assert.Throws<FormatException>(() => converter.ConvertFromInvariantString("!!!"));
        Assert.Equal("UrlSlug is invalid.", error.Message);
        Assert.Equal("hello-world", converter.ConvertToInvariantString(new UrlSlug("Hello World")));
    }

    [Fact]
    public void Json_round_trips_and_rejects_text_with_nothing_to_keep()
    {
        var slug = new UrlSlug("Hello World");

        Assert.Equal("\"hello-world\"", JsonSerializer.Serialize(slug));
        Assert.Equal(slug, JsonSerializer.Deserialize<UrlSlug>("\"hello-world\""));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<UrlSlug>("\"!!!\""));
    }
}
