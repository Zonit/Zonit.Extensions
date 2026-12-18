using System.Globalization;
using System.Text.Json;

namespace Zonit.Extensions.Tests.ValueObjects;

/// <summary>
/// The shared rule Money, Price and Percent use to read human-typed numbers.
/// </summary>
public class NumericInputTests
{
    [Theory]
    [InlineData("1,000,000", "1000000")]
    [InlineData("1.000.000", "1000000")]
    [InlineData("1 000 000", "1000000")]
    [InlineData("1,234,567.89", "1234567.89")]
    [InlineData("1.234.567,89", "1234567.89")]
    [InlineData("19,99", "19.99")]
    [InlineData("19.99", "19.99")]
    [InlineData("1.234", "1.234")]
    [InlineData("0,5", "0.5")]
    public void Separators_are_read_as_grouping_or_decimal(string input, string expected)
    {
        var value = decimal.Parse(expected, CultureInfo.InvariantCulture);

        Assert.True(Price.TryParse(input, null, out var price));
        Assert.Equal(value, price.Value);
        Assert.True(Money.TryParse(input, null, out var money));
        Assert.Equal(value, money.Value);
    }

    [Theory]
    [InlineData("1.5.")]
    [InlineData("12,")]
    [InlineData("1.5.2")]
    [InlineData("1,00,000")]
    [InlineData("1.000,000.5")]
    [InlineData("1234,567,890")]
    public void Malformed_grouping_is_rejected(string input)
    {
        Assert.False(Price.TryParse(input, null, out _));
        Assert.False(Money.TryParse(input, null, out _));
    }

    [Fact]
    public void A_signed_grouped_number_is_read_by_Money()
    {
        Assert.True(Money.TryParse("-1,000,000", null, out var money));
        Assert.Equal(-1_000_000m, money.Value);
    }

    [Fact]
    public void Json_text_uses_the_same_rule()
        => Assert.Equal(1_000_000m, JsonSerializer.Deserialize<Price>("\"1,000,000\"").Value);
}
