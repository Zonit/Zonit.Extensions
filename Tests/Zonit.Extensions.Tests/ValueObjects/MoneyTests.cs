using System.Globalization;
using System.Text.Json;

namespace Zonit.Extensions.Tests.ValueObjects;

public class MoneyTests
{
    public static TheoryData<JsonSerializerOptions> JsonOptions => new()
    {
        JsonSerializerOptions.Default,
        new JsonSerializerOptions { Converters = { new ValueObjectJsonConverterFactory() } },
    };

    // ===== JSON: what Write produces reads back =====

    [Theory]
    [MemberData(nameof(JsonOptions))]
    public void Json_round_trips(JsonSerializerOptions options)
    {
        Money[] amounts =
        [
            Money.Zero,
            new Money(19.99m),
            new Money(-250.5m),
            new Money(0.00000001m),
            new Money(decimal.MinValue),
            new Money(decimal.MaxValue),
        ];

        foreach (var money in amounts)
        {
            var json = JsonSerializer.Serialize(money, options);
            Assert.Equal(money, JsonSerializer.Deserialize<Money>(json, options));
        }
    }

    [Theory]
    [InlineData("-19.99", "-19.99")]
    [InlineData("\"-19,99\"", "-19.99")]
    [InlineData("\"1.234,56\"", "1234.56")]
    [InlineData("\"1,234.56\"", "1234.56")]
    // The expected value is text: (decimal)19.99 from a double is exact since .NET 11 (19.98999…), not 19.99.
    public void Json_reads_numbers_and_numeric_text(string json, string expected)
        => Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), JsonSerializer.Deserialize<Money>(json).Value);

    // ===== JSON: invalid input throws =====

    [Theory]
    [InlineData("\"abc\"")]
    [InlineData("\"   \"")]
    [InlineData("\"12abc\"")]
    [InlineData("-1e40")]
    [InlineData("true")]
    [InlineData("{}")]
    [InlineData("[1,2]")]
    public void Json_rejects_what_is_not_money(string json)
        => Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Money>(json));

    [Fact]
    public void Json_null_is_Zero_for_Money_and_null_for_Money_nullable()
    {
        Assert.Equal(Money.Zero, JsonSerializer.Deserialize<Money>("null"));
        Assert.Null(JsonSerializer.Deserialize<Money?>("null"));
    }

    private sealed record Wallet(Money Balance, Money? Limit);

    [Fact]
    public void Json_inside_an_object()
    {
        var wallet = new Wallet(new Money(-12.5m), null);
        var json = JsonSerializer.Serialize(wallet);

        Assert.Equal("""{"Balance":-12.5,"Limit":null}""", json);
        Assert.Equal(wallet, JsonSerializer.Deserialize<Wallet>(json));

        var error = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<Wallet>("""{"Balance":"lots","Limit":null}"""));
        Assert.Equal("$.Balance", error.Path);
    }
}
