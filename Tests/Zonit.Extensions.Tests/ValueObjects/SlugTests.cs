using System.ComponentModel;
using System.Text.Json;

namespace Zonit.Extensions.Tests.ValueObjects;

public class SlugTests
{
    // ===== Validation =====

    [Theory]
    [InlineData("gold")]
    [InlineData("brent-crude")]
    [InlineData("sp-500")]
    [InlineData("a")]
    [InlineData("0")]
    [InlineData("2026-12-10-radar")]
    [InlineData("a-b-c-1-2-3")]
    public void Accepts_slugs_as_they_stand(string input)
    {
        Assert.True(Slug.TryCreate(input, out var slug));
        Assert.True(slug.HasValue);
        Assert.Same(input, slug.Value);   // wrapped, not copied or rewritten
        Assert.Equal(input, slug.ToString());
        Assert.True(Slug.IsValid(input));
        Assert.Equal(slug, new Slug(input));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("Gold")]           // never lower-cased
    [InlineData(" gold")]          // never trimmed
    [InlineData("gold ")]
    [InlineData("gold\n")]
    [InlineData("-gold")]
    [InlineData("gold-")]
    [InlineData("brent--crude")]
    [InlineData("-")]
    [InlineData("brent_crude")]
    [InlineData("brent.crude")]
    [InlineData("brent crude")]
    [InlineData("złoto")]          // never transliterated
    [InlineData("ｇｏｌｄ")]          // full-width letters
    [InlineData("gold/silver")]
    public void Rejects_anything_that_is_not_already_a_slug(string? input)
    {
        Assert.False(Slug.TryCreate(input, out var slug));
        Assert.Equal(Slug.Empty, slug);
        Assert.False(slug.HasValue);
        Assert.False(Slug.IsValid(input));
    }

    [Fact]
    public void Length_limit_is_MaxLength()
    {
        Assert.Equal(1, Slug.MinLength);
        Assert.Equal(120, Slug.MaxLength);

        var longest = new string('a', Slug.MaxLength);
        Assert.True(Slug.TryCreate(longest, out _));
        Assert.False(Slug.TryCreate(longest + "a", out _));
        Assert.False(Slug.TryCreate(new string('a', 100_000), out _));
    }

    [Fact]
    public void Constructor_throws_on_invalid_input()
    {
        Assert.Throws<ArgumentNullException>(() => new Slug(null!));
        Assert.Throws<ArgumentException>(() => new Slug(""));
        Assert.Throws<ArgumentException>(() => new Slug("Gold"));
        Assert.Throws<ArgumentException>(() => Slug.Create(new string('a', 121)));

        var ex = Assert.Throws<ArgumentException>(() => new Slug(new string('a', 10_000)));
        Assert.True(ex.Message.Length < 200, "the message must not echo a huge input");
    }

    // ===== Empty =====

    [Fact]
    public void Empty_is_default()
    {
        Assert.Equal(Slug.Empty, default);
        Assert.False(Slug.Empty.HasValue);
        Assert.Equal(string.Empty, Slug.Empty.Value);
        Assert.Equal(string.Empty, (string)Slug.Empty);
    }

    // ===== FromText =====

    [Theory]
    [InlineData("Gold", "gold")]
    [InlineData("Brent Crude Oil", "brent-crude-oil")]
    [InlineData("  --Hello--World--  ", "hello-world")]
    [InlineData("S&P 500", "sp-500")]
    [InlineData("Zażółć gęślą jaźń", "zazolc-gesla-jazn")]
    [InlineData("Crème brûlée", "creme-brulee")]
    [InlineData("a - b", "a-b")]
    [InlineData("v1.2", "v12")]          // punctuation is deleted, not hyphenated (UrlSlug's rule)
    [InlineData("foo_bar", "foobar")]
    [InlineData("a/b", "ab")]
    [InlineData("a\tb", "ab")]
    public void FromText_generates_like_UrlSlug(string text, string expected)
    {
        var slug = Slug.FromText(text);

        Assert.Equal(expected, slug.Value);
        Assert.Equal(new UrlSlug(text).Value, slug.Value);
        Assert.True(Slug.TryFromText(text, out var again));
        Assert.Equal(slug, again);
    }

    [Theory]
    [InlineData("!!!")]
    [InlineData("日本語")]
    [InlineData("   ")]
    [InlineData("")]
    public void FromText_without_letters_or_digits_fails(string text)
    {
        Assert.False(Slug.TryFromText(text, out var slug));
        Assert.Equal(Slug.Empty, slug);
        Assert.Throws<ArgumentException>(() => Slug.FromText(text));
    }

    [Fact]
    public void FromText_null()
    {
        Assert.Throws<ArgumentNullException>(() => Slug.FromText(null!));
        Assert.False(Slug.TryFromText(null, out _));
    }

    [Fact]
    public void FromText_cuts_long_text_at_a_word_boundary()
    {
        var words = string.Join(' ', Enumerable.Repeat("market", 30));   // "market-market-…", 209 chars
        var slug = Slug.FromText(words);

        Assert.True(slug.Value.Length <= Slug.MaxLength);
        Assert.EndsWith("market", slug.Value);
        Assert.True(Slug.IsValid(slug.Value));
        Assert.Equal(Enumerable.Repeat("market", 17), slug.Value.Split('-'));   // 17 × 7 − 1 = 118

        // The cut falls exactly before a hyphen.
        var exact = new string('a', Slug.MaxLength) + " tail";
        Assert.Equal(new string('a', Slug.MaxLength), Slug.FromText(exact).Value);

        // One unbroken word: a hard cut.
        Assert.Equal(new string('b', Slug.MaxLength), Slug.FromText(new string('b', 500)).Value);

        // Never ends on a hyphen.
        var nearEdge = new string('c', Slug.MaxLength - 1) + " d";
        Assert.Equal(new string('c', Slug.MaxLength - 1), Slug.FromText(nearEdge).Value);
    }

    // ===== UrlSlug =====

    [Fact]
    public void Explicit_conversions_with_UrlSlug()
    {
        var urlSlug = new UrlSlug("Brent Crude");
        var slug = (Slug)urlSlug;

        Assert.Equal("brent-crude", slug.Value);
        Assert.Equal(urlSlug, (UrlSlug)slug);
        Assert.Equal("sp-500", ((UrlSlug)new Slug("sp-500")).Value);

        Assert.Equal(Slug.Empty, (Slug)UrlSlug.Empty);
        Assert.Equal(Slug.Empty, (Slug)new UrlSlug("!!!"));
        Assert.Equal(UrlSlug.Empty, (UrlSlug)Slug.Empty);

        // UrlSlug allows 200 characters (the column width) and Slug 120: a longer UrlSlug does not convert.
        Assert.Equal(Slug.MaxLength, ((Slug)new UrlSlug(new string('x', Slug.MaxLength))).Value.Length);
        Assert.Throws<ArgumentException>(() => (Slug)new UrlSlug(new string('x', Slug.MaxLength + 1)));
    }

    [Fact]
    public void UrlSlug_keeps_rewriting_its_input()
    {
        // The point of Slug: UrlSlug turns "Gold" into a match for "gold"; Slug refuses it.
        Assert.Equal("gold", new UrlSlug("Gold").Value);
        Assert.False(Slug.TryCreate("Gold", out _));
    }

    // ===== Equality and ordering =====

    [Fact]
    public void Equality_and_ordering_are_ordinal()
    {
        Assert.Equal(new Slug("gold"), new Slug("gold"));
        Assert.NotEqual(new Slug("gold"), new Slug("gold-1"));
        Assert.Equal(new Slug("gold").GetHashCode(), Slug.Create("gold").GetHashCode());

        Slug[] values = [new("silver"), Slug.Empty, new("gold-1"), new("gold"), new("10"), new("9")];
        Array.Sort(values);

        Assert.Equal(new[] { "", "10", "9", "gold", "gold-1", "silver" }, values.Select(x => x.Value));
        Assert.True(new Slug("a") < new Slug("b"));
        Assert.True(Slug.Empty < new Slug("0"));
        Assert.True(new Slug("b") >= new Slug("b"));
        Assert.True(new Slug("a") != new Slug("b"));
    }

    // ===== JSON =====

    [Fact]
    public void Json_round_trip_and_lenient_read()
    {
        Assert.Equal("\"brent-crude\"", JsonSerializer.Serialize(new Slug("brent-crude")));
        Assert.Equal("\"\"", JsonSerializer.Serialize(Slug.Empty));

        Assert.Equal(new Slug("gold"), JsonSerializer.Deserialize<Slug>("\"gold\""));
        Assert.Equal(new Slug("gold"), JsonSerializer.Deserialize<Slug>("\"\\u0067old\""));
        Assert.Equal(Slug.Empty, JsonSerializer.Deserialize<Slug>("\"Gold\""));   // not repaired
        Assert.Equal(Slug.Empty, JsonSerializer.Deserialize<Slug>("\"\""));
        Assert.Equal(Slug.Empty, JsonSerializer.Deserialize<Slug>("null"));
        Assert.Equal(Slug.Empty, JsonSerializer.Deserialize<Slug>("42"));
        Assert.Equal(Slug.Empty, JsonSerializer.Deserialize<Slug>("\"" + new string('a', 5000) + "\""));
    }

    private sealed record Observation(Slug Instrument, string Note);

    [Fact]
    public void Json_lenient_read_inside_an_object_keeps_the_reader_in_step()
    {
        var observation = JsonSerializer.Deserialize<Observation>("""{"Instrument":{"nested":[1,2]},"Note":"x"}""")!;

        Assert.Equal(Slug.Empty, observation.Instrument);
        Assert.Equal("x", observation.Note);

        var roundTripped = JsonSerializer.Deserialize<Observation>(JsonSerializer.Serialize(new Observation(new Slug("gold"), "y")))!;
        Assert.Equal(new Slug("gold"), roundTripped.Instrument);
    }

    // ===== TypeConverter and IParsable =====

    [Fact]
    public void TypeConverter_round_trip_and_messages()
    {
        var converter = TypeDescriptor.GetConverter(typeof(Slug));

        Assert.Equal(new Slug("gold"), converter.ConvertFromInvariantString("gold"));
        Assert.Equal("gold", converter.ConvertToInvariantString(new Slug("gold")));

        Assert.Equal("Slug is required.", Assert.Throws<FormatException>(() => converter.ConvertFromInvariantString("")).Message);
        Assert.Equal("Slug is invalid.", Assert.Throws<FormatException>(() => converter.ConvertFromInvariantString("Gold")).Message);
        Assert.Equal("Slug cannot exceed 120 characters.",
            Assert.Throws<FormatException>(() => converter.ConvertFromInvariantString(new string('a', 121))).Message);
    }

    [Fact]
    public void Parsable_contract()
    {
        Assert.True(Slug.TryParse("gold", null, out var gold));
        Assert.Equal("gold", gold.Value);
        Assert.False(Slug.TryParse((string?)null, null, out _));

        Assert.Equal(new Slug("gold"), Slug.Parse("gold", null));
        Assert.Throws<FormatException>(() => Slug.Parse("Gold", null));
        Assert.Throws<ArgumentNullException>(() => Slug.Parse((string)null!, null));
    }

    [Fact]
    public void Span_parsing()
    {
        var path = "/market/brent-crude/chart".AsSpan();

        Assert.True(Slug.TryParse(path[8..19], null, out var slug));
        Assert.Equal("brent-crude", slug.Value);
        Assert.False(Slug.TryParse(path[..8], null, out _));
        Assert.False(Slug.TryParse(ReadOnlySpan<char>.Empty, null, out _));
        Assert.Throws<FormatException>(() => Slug.Parse("x y".AsSpan(), null));
    }

    private static T ParseGeneric<T>(string s) where T : ISpanParsable<T> => T.Parse(s.AsSpan(), null);

    [Fact]
    public void Works_through_the_generic_parsing_interfaces()
        => Assert.Equal(new Slug("gold"), ParseGeneric<Slug>("gold"));
}
