using System.Text.Json;

namespace Zonit.Extensions.Tests.Converters;

public class ValueObjectJsonConverterTests
{
    private static object? Read(Type type, string json) => JsonSerializer.Deserialize(json, type);

    // JSON input, then the JSON the value writes back.
    [Theory]
    [InlineData(typeof(Title), "\"  Hello   world \"", "\"Hello world\"")]
    [InlineData(typeof(Description), "\"A description\"", "\"A description\"")]
    [InlineData(typeof(Content), "\"Body\"", "\"Body\"")]
    [InlineData(typeof(Url), "\"https://Example.com/A\"", "\"https://example.com/A\"")]
    [InlineData(typeof(UrlPath), "\"/a/b\"", "\"/a/b\"")]
    [InlineData(typeof(UrlSlug), "\"Hello World\"", "\"hello-world\"")]
    [InlineData(typeof(Culture), "\"pl-pl\"", "\"pl-PL\"")]
    [InlineData(typeof(Zone), "\"UTC\"", "\"UTC\"")]
    [InlineData(typeof(Currency), "\"pln\"", "\"PLN\"")]
    [InlineData(typeof(Title), "\"\\u0048i\"", "\"Hi\"")]
    public void Reads_a_string_and_writes_the_canonical_value(Type type, string json, string expected)
    {
        var value = Read(type, json);

        Assert.IsType(type, value);
        Assert.Equal(expected, JsonSerializer.Serialize(value, type));
    }

    [Theory]
    [InlineData(typeof(Title))]
    [InlineData(typeof(Description))]
    [InlineData(typeof(Content))]
    [InlineData(typeof(Url))]
    [InlineData(typeof(UrlPath))]
    [InlineData(typeof(UrlSlug))]
    [InlineData(typeof(Culture))]
    [InlineData(typeof(Zone))]
    [InlineData(typeof(Currency))]
    public void Null_blank_and_unparsable_text_read_as_Empty(Type type)
    {
        var empty = Activator.CreateInstance(type);

        Assert.Equal(empty, Read(type, "null"));
        Assert.Equal(empty, Read(type, "\"\""));
        Assert.Equal(empty, Read(type, "\"   \""));
        Assert.Equal("\"\"", JsonSerializer.Serialize(empty, type));
    }

    [Theory]
    [InlineData(typeof(Title), "42")]
    [InlineData(typeof(Url), "true")]
    [InlineData(typeof(Currency), "{}")]
    [InlineData(typeof(Zone), "[]")]
    public void A_token_that_is_not_a_string_throws_JsonException(Type type, string json)
    {
        Assert.Throws<JsonException>(() => Read(type, json));
    }

    [Theory]
    [InlineData(typeof(Currency), "\"XYZ\"")]
    [InlineData(typeof(Culture), "\"not a culture\"")]
    [InlineData(typeof(Title), "\"" + "0123456789012345678901234567890123456789012345678901234567890" + "\"")]
    public void Rejected_text_throws_JsonException(Type type, string json)
        => Assert.Throws<JsonException>(() => Read(type, json));

    [Theory]
    [InlineData(typeof(Title), "\"\"")]
    [InlineData(typeof(Title), "\"   \"")]
    [InlineData(typeof(Culture), "null")]
    public void Blank_text_and_null_read_as_Empty(Type type, string json)
        => Assert.Equal(Activator.CreateInstance(type), Read(type, json));

    [Fact]
    public void Accepted_text_reads_as_the_value()
        => Assert.Equal(new Title("!"), Read(typeof(Title), "\"!\""));

    [Fact]
    public void A_string_longer_than_the_stack_buffer_is_read_whole()
    {
        var text = string.Concat(Enumerable.Repeat("Zażółć gęślą jaźń. ", 200)).Trim();

        var content = JsonSerializer.Deserialize<Content>(JsonSerializer.Serialize(text));

        Assert.Equal(text, content.Value);
    }

    [Fact]
    public void A_property_round_trips_inside_an_object()
    {
        var json = """{"Title":"Hi","Url":"/a","Currency":"EUR"}""";

        var dto = JsonSerializer.Deserialize<Dto>(json)!;

        Assert.Equal(new Title("Hi"), dto.Title);
        Assert.Equal(new Url("/a", allowRelative: true), dto.Url);
        Assert.Equal(Currency.EUR, dto.Currency);
        Assert.Equal(json, JsonSerializer.Serialize(dto));
    }

    private sealed class Dto
    {
        public Title Title { get; set; }
        public Url Url { get; set; }
        public Currency Currency { get; set; }
    }
}
