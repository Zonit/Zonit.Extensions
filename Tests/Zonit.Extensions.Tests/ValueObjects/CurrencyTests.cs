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
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Currency>($"\"{code}\""));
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
    public void GetKnownCurrencies_lists_each_code_once_in_table_order()
    {
        var first = Currency.GetKnownCurrencies().Select(c => c.Code).ToArray();
        var second = Currency.GetKnownCurrencies().Select(c => c.Code).ToArray();

        Assert.Equal(first.Length, first.Distinct().Count());
        Assert.Equal(first, second);
        Assert.Equal("AED", first[0]);        // the ISO 4217 block comes first, A to Z
        Assert.Equal("WBTC", first[^1]);      // the crypto block last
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

    // ===== FromStorage =====

    // Codes 10.x accepted (any 2-10 letters and digits) that are not listed now.
    [Theory]
    [InlineData("ABC1")]
    [InlineData("XYZ")]
    [InlineData("GBX")]       // pence sterling in some market feeds
    [InlineData("XTS")]
    [InlineData("TOKEN12345")]
    public void An_unlisted_stored_code_reads_back_unchanged(string stored)
    {
        var currency = Currency.FromStorage(stored);

        Assert.Equal(stored, currency.Code);
        Assert.True(currency.HasValue);
        Assert.False(currency.IsKnown);
        Assert.Equal(string.Empty, currency.Name);
        Assert.Equal(string.Empty, currency.Symbol);
        Assert.Equal(2, currency.DecimalDigits);
        Assert.False(currency.IsCrypto);
        Assert.Equal(stored, (string)currency);   // writes back the same code
        Assert.Equal(currency, Currency.FromStorage(stored));
    }

    [Theory]
    [InlineData("ABC1")]
    [InlineData("GBX")]
    public void An_unlisted_code_is_still_rejected_as_input(string code)
    {
        Assert.Throws<ArgumentException>(() => new Currency(code));
        Assert.False(Currency.TryCreate(code, out _));
        Assert.False(Currency.IsValid(code));
        Assert.False(Currency.TryParse(code, null, out _));
        Assert.Throws<FormatException>(() => Currency.Parse(code, null));
        Assert.Equal(Currency.Empty, (Currency)code);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Currency>($"\"{code}\""));
    }

    [Fact]
    public void A_stored_code_from_storage_serializes_to_JSON_as_its_code()
    {
        Assert.Equal("\"ABC1\"", JsonSerializer.Serialize(Currency.FromStorage("ABC1")));
    }

    [Theory]
    [InlineData("PLN")]
    [InlineData(" usd ")]
    [InlineData("btc")]
    public void A_listed_stored_code_equals_the_strict_currency(string stored)
    {
        var fromStorage = Currency.FromStorage(stored);

        Assert.Equal(new Currency(stored), fromStorage);
        Assert.True(fromStorage.IsKnown);
        Assert.Equal(new Currency(stored).Name, fromStorage.Name);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_blank_stored_code_is_Empty(string? stored)
    {
        Assert.Equal(Currency.Empty, Currency.FromStorage(stored));
    }

    [Fact]
    public void An_unlisted_stored_code_formats_with_its_code()
    {
        Assert.Equal("ABC1 5.00", Currency.FromStorage("ABC1").Format(5m, EnUs));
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
