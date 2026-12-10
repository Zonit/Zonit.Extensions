using System.Globalization;
using System.Text.Json;

namespace Zonit.Extensions.Tests.ValueObjects;

public class PriceTests
{
    public static TheoryData<JsonSerializerOptions> JsonOptions => new()
    {
        JsonSerializerOptions.Default,
        new JsonSerializerOptions { Converters = { new ValueObjectJsonConverterFactory() } },
    };

    // ===== JSON: what Write produces reads back =====

    [Theory]
    [MemberData(nameof(JsonOptions))]
    public void Json_round_trips_every_price_Write_can_produce(JsonSerializerOptions options)
    {
        Price[] prices =
        [
            Price.Zero,
            new Price(19.99m),
            new Price(0.12345678m),
            new Price(79228162514264337593543950335m),
            Price.CreateAllowNegative(-5m),
            new Price(10m) - new Price(15.5m),
            new Price(3m).Negate(),
        ];

        foreach (var price in prices)
        {
            var json = JsonSerializer.Serialize(price, options);
            Assert.Equal(price, JsonSerializer.Deserialize<Price>(json, options));
        }
    }

    [Fact]
    public void Negative_price_is_written_and_read_as_a_negative_number()
    {
        var refund = Price.CreateAllowNegative(-5m);

        Assert.Equal("-5", JsonSerializer.Serialize(refund));
        Assert.Equal(-5m, JsonSerializer.Deserialize<Price>("-5").Value);
    }

    [Theory]
    [InlineData("19.99", "19.99")]
    [InlineData("\"19.99\"", "19.99")]
    [InlineData("\"19,99\"", "19.99")]
    [InlineData("\" 1 234,56 \"", "1234.56")]
    [InlineData("\"-5\"", "-5")]
    [InlineData("1e2", "100")]
    [InlineData("0", "0")]
    // The expected value is text: (decimal)19.99 from a double is exact since .NET 11 (19.98999…), not 19.99.
    public void Json_reads_numbers_and_numeric_text(string json, string expected)
        => Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), JsonSerializer.Deserialize<Price>(json).Value);

    // ===== JSON: invalid input throws =====

    [Theory]
    [InlineData("\"abc\"")]
    [InlineData("\"\"")]
    [InlineData("\"19.99 PLN\"")]
    [InlineData("1e40")]
    [InlineData("true")]
    [InlineData("false")]
    [InlineData("{}")]
    [InlineData("{\"value\":5}")]
    [InlineData("[]")]
    [InlineData("[5]")]
    public void Json_rejects_what_is_not_a_price(string json)
        => Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Price>(json));

    [Fact]
    public void Json_rejects_an_oversized_string_without_parsing_it()
        => Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Price>("\"" + new string('1', 400_000) + "\""));

    [Fact]
    public void Json_null_is_Zero_for_Price_and_null_for_Price_nullable()
    {
        Assert.Equal(Price.Zero, JsonSerializer.Deserialize<Price>("null"));
        Assert.Null(JsonSerializer.Deserialize<Price?>("null"));
        Assert.Equal(new Price(1.5m), JsonSerializer.Deserialize<Price?>("1.5"));
    }

    private sealed record Line(Price Amount, string Name);

    [Fact]
    public void Json_object_where_a_price_belongs_is_an_error_not_a_misread()
    {
        var error = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<Line>("""{"Amount":{"Name":"injected"},"Name":"x"}"""));

        Assert.Equal("$.Amount", error.Path);
    }
}
