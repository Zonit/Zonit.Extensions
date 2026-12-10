using System.Globalization;
using System.Text.Json;

namespace Zonit.Extensions.Tests.ValueObjects;

public class CurrencyTests
{
    private static readonly CultureInfo EnUs = CultureInfo.GetCultureInfo("en-US");
    private static readonly CultureInfo PlPl = CultureInfo.GetCultureInfo("pl-PL");

    // ===== Known codes only =====

    [Theory]
    [InlineData("XYZ")]
    [InlineData("ABC")]
    [InlineData("USDX")]
    [InlineData("XTS")]
    [InlineData("XXX")]
    public void An_unlisted_code_is_rejected(string code)
    {
        var error = Assert.Throws<ArgumentException>(() => new Currency(code));
        Assert.Contains(code, error.Message);

        Assert.False(Currency.TryCreate(code, out var currency));
        Assert.Equal(Currency.Empty, currency);
        Assert.False(Currency.IsValid(code));
        Assert.False(Currency.TryParse(code, null, out _));
        Assert.Equal(Currency.Empty, (Currency)code);
        Assert.Equal(Currency.Empty, JsonSerializer.Deserialize<Currency>($"\"{code}\""));
    }

    [Theory]
    [InlineData("kwd", "KWD", 3)]   // ISO minor unit 3
    [InlineData("clf", "CLF", 4)]
    [InlineData("ISK", "ISK", 0)]
    [InlineData("XAU", "XAU", 2)]   // ISO gives none: 2
    [InlineData("CNH", "CNH", 2)]   // offshore yuan, not ISO
    [InlineData("HRK", "HRK", 2)]   // withdrawn 2023, still in stored data
    [InlineData("xlm", "XLM", 7)]
    [InlineData(" bch ", "BCH", 8)]
    public void Every_listed_code_is_accepted_with_its_minor_unit(string input, string code, int digits)
    {
        var currency = new Currency(input);

        Assert.Equal(code, currency.Code);
        Assert.Equal(digits, currency.DecimalDigits);
        Assert.True(currency.IsKnown);
        Assert.NotEqual(string.Empty, currency.Name);
    }

    [Fact]
    public void Every_predefined_currency_is_listed()
    {
        var known = Currency.GetKnownCurrencies();

        foreach (var field in typeof(Currency).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
        {
            if (field.FieldType == typeof(Currency) && field.Name != nameof(Currency.Empty))
                Assert.Contains((Currency)field.GetValue(null)!, known);
        }
    }

    [Fact]
    public void Every_listed_code_round_trips_through_the_constructor()
    {
        foreach (var currency in Currency.GetKnownCurrencies())
        {
            Assert.Equal(currency, new Currency(currency.Code.ToLowerInvariant()));
            Assert.InRange(currency.Code.Length, 3, Currency.MaxLength);
        }
    }

    // ===== Format =====

    // Amounts stay under 1 000 where the culture's group separator differs between ICU versions
    // (pl-PL groups with a no-break space).
    [Theory]
    [InlineData("USD", "en-US", "19.99", "$19.99")]
    [InlineData("USD", "en-US", "-5", "-$5.00")]
    [InlineData("EUR", "en-US", "19.99", "€19.99")]
    [InlineData("JPY", "en-US", "1999.5", "¥2,000")]
    [InlineData("BTC", "en-US", "0.5", "₿0.50000000")]
    [InlineData("PLN", "pl-PL", "19.99", "19,99 zł")]
    [InlineData("PLN", "pl-PL", "-5", "-5,00 zł")]
    [InlineData("USD", "pl-PL", "19.99", "19,99 $")]
    [InlineData("EUR", "pl-PL", "19.99", "19,99 €")]
    public void Format_uses_the_cultures_currency_pattern_with_the_currencys_symbol_and_digits(
        string code, string culture, string amount, string expected)
    {
        var text = new Currency(code).Format(decimal.Parse(amount, CultureInfo.InvariantCulture), CultureInfo.GetCultureInfo(culture));

        Assert.Equal(expected, text);
    }

    [Theory]
    [InlineData("CHF", "19.99", "CHF 19.99")]
    [InlineData("CHF", "-5", "-CHF 5.00")]
    [InlineData("SEK", "19.99", "kr 19.99")]
    [InlineData("PLN", "19.99", "zł 19.99")]
    [InlineData("USDT", "1", "USDT 1.000000")]
    [InlineData("ETH", "0.5", "Ξ 0.500000000000000000")]
    public void A_word_symbol_or_code_gets_a_space_where_the_pattern_has_none(string code, string amount, string expected)
    {
        var text = new Currency(code).Format(decimal.Parse(amount, CultureInfo.InvariantCulture), EnUs);

        Assert.Equal(expected, text);
    }

    [Fact]
    public void Format_takes_pattern_and_separators_from_a_NumberFormatInfo()
    {
        var info = (NumberFormatInfo)NumberFormatInfo.InvariantInfo.Clone();
        info.CurrencyPositivePattern = 3;   // n $
        info.CurrencyNegativePattern = 15;  // (n $)
        info.CurrencyGroupSeparator = ".";
        info.CurrencyDecimalSeparator = ",";
        info.CurrencySymbol = "X";          // the provider's own symbol is not used

        Assert.Equal("1.234,50 $", Currency.USD.Format(1234.5m, info));
        Assert.Equal("(5,00 $)", Currency.USD.Format(-5m, info));
        Assert.Equal("X", info.CurrencySymbol);
    }

    [Fact]
    public void Format_without_a_provider_uses_the_current_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = PlPl;
            Assert.Equal("19,99 zł", Currency.PLN.Format(19.99m));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Empty_formats_a_plain_number()
    {
        Assert.Equal("1,234.50", Currency.Empty.Format(1234.5m, EnUs));
    }
}
