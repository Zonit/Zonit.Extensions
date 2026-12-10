using System.ComponentModel;
using System.Globalization;
using System.Text.Json;

namespace Zonit.Extensions.Tests.ValueObjects;

public class CountryTests
{
    // ===== Parsing =====

    [Theory]
    [InlineData("PL", "PL")]
    [InlineData("pl", "PL")]
    [InlineData("pL", "PL")]
    [InlineData(" de ", "DE")]
    [InlineData("\tus\n", "US")]
    [InlineData("XK", "XK")]
    [InlineData("ax", "AX")]
    [InlineData("zw", "ZW")]
    public void TryCreate_accepts_assigned_codes(string input, string expected)
    {
        Assert.True(Country.TryCreate(input, out var country));
        Assert.True(country.HasValue);
        Assert.Equal(expected, country.Code);
        Assert.Equal(expected, country.Value);
        Assert.Equal(expected, country.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("P")]
    [InlineData("POL")]       // alpha-3 is not accepted as input
    [InlineData("616")]
    [InlineData("P L")]
    [InlineData("P1")]
    [InlineData("XX")]        // Cloudflare: unknown
    [InlineData("T1")]        // Cloudflare: Tor
    [InlineData("ZZ")]
    [InlineData("UK")]        // not ISO — it is GB
    [InlineData("EU")]
    [InlineData("AA")]
    [InlineData("ÅX")]
    [InlineData("ｐｌ")]      // full-width letters
    public void TryCreate_rejects_everything_else(string? input)
    {
        Assert.False(Country.TryCreate(input, out var country));
        Assert.Equal(Country.Empty, country);
        Assert.False(country.HasValue);
        Assert.False(Country.IsValid(input));
    }

    [Fact]
    public void Constructor_throws_on_invalid_input()
    {
        Assert.Throws<ArgumentException>(() => new Country("XX"));
        Assert.Throws<ArgumentException>(() => new Country(" "));
        Assert.Throws<ArgumentNullException>(() => new Country(null!));
    }

    [Fact]
    public void Default_is_Empty_with_empty_metadata()
    {
        Country none = default;

        Assert.Equal(Country.Empty, none);
        Assert.False(none.HasValue);
        Assert.Equal(string.Empty, none.Code);
        Assert.Equal(string.Empty, none.Value);
        Assert.Equal(string.Empty, none.Alpha3);
        Assert.Equal(string.Empty, none.NumericCode);
        Assert.Equal(string.Empty, none.Name);
        Assert.Equal(Currency.Empty, none.Currency);
        Assert.Equal(string.Empty, none.CallingCode);
        Assert.False(none.IsEuMember);
        Assert.Equal(string.Empty, none.Flag);
    }

    // ===== Reference data =====

    [Theory]
    //          code  alpha3  numeric  name                     currency  calling  EU
    [InlineData("PL", "POL", "616", "Poland",                  "PLN", "+48",  true)]
    [InlineData("DE", "DEU", "276", "Germany",                 "EUR", "+49",  true)]
    [InlineData("US", "USA", "840", "United States",           "USD", "+1",   false)]
    [InlineData("GB", "GBR", "826", "United Kingdom",          "GBP", "+44",  false)]
    [InlineData("XK", "XKX", "",    "Kosovo",                  "EUR", "+383", false)]
    [InlineData("JP", "JPN", "392", "Japan",                   "JPY", "+81",  false)]
    [InlineData("BR", "BRA", "076", "Brazil",                  "BRL", "+55",  false)]
    [InlineData("CH", "CHE", "756", "Switzerland",             "CHF", "+41",  false)]
    [InlineData("NO", "NOR", "578", "Norway",                  "NOK", "+47",  false)]
    [InlineData("FR", "FRA", "250", "France",                  "EUR", "+33",  true)]
    [InlineData("UA", "UKR", "804", "Ukraine",                 "UAH", "+380", false)]
    [InlineData("CA", "CAN", "124", "Canada",                  "CAD", "+1",   false)]
    [InlineData("KZ", "KAZ", "398", "Kazakhstan",              "KZT", "+7",   false)]
    [InlineData("AF", "AFG", "004", "Afghanistan",             "AFN", "+93",  false)]
    [InlineData("KR", "KOR", "410", "South Korea",             "KRW", "+82",  false)]
    [InlineData("CN", "CHN", "156", "China",                   "CNY", "+86",  false)]
    [InlineData("IN", "IND", "356", "India",                   "INR", "+91",  false)]
    [InlineData("AU", "AUS", "036", "Australia",               "AUD", "+61",  false)]
    [InlineData("ZA", "ZAF", "710", "South Africa",            "ZAR", "+27",  false)]
    [InlineData("TR", "TUR", "792", "Türkiye",                 "TRY", "+90",  false)]
    [InlineData("CZ", "CZE", "203", "Czechia",                 "CZK", "+420", true)]
    [InlineData("BG", "BGR", "100", "Bulgaria",                "EUR", "+359", true)]   // euro since 2026
    [InlineData("HR", "HRV", "191", "Croatia",                 "EUR", "+385", true)]   // euro since 2023
    [InlineData("SD", "SDN", "729", "Sudan",                   "SDG", "+249", false)]  // 736 before 2011
    [InlineData("SS", "SSD", "728", "South Sudan",             "SSP", "+211", false)]
    [InlineData("CW", "CUW", "531", "Curaçao",                 "XCG", "+599", false)]  // ANG retired 2025
    [InlineData("ZW", "ZWE", "716", "Zimbabwe",                "ZWG", "+263", false)]
    [InlineData("EH", "ESH", "732", "Western Sahara",          "MAD", "+212", false)]
    [InlineData("VA", "VAT", "336", "Vatican City",            "EUR", "+39",  false)]
    [InlineData("AX", "ALA", "248", "Åland Islands",           "EUR", "+358", false)]  // EU territory, not a member state
    [InlineData("RE", "REU", "638", "Réunion",                 "EUR", "+262", false)]
    [InlineData("PR", "PRI", "630", "Puerto Rico",             "USD", "+1",   false)]
    [InlineData("HK", "HKG", "344", "Hong Kong SAR China",     "HKD", "+852", false)]
    [InlineData("TW", "TWN", "158", "Taiwan",                  "TWD", "+886", false)]
    [InlineData("PS", "PSE", "275", "Palestinian Territories", "ILS", "+970", false)]
    [InlineData("AQ", "ATA", "010", "Antarctica",              "",    "+672", false)]
    [InlineData("BV", "BVT", "074", "Bouvet Island",           "NOK", "",     false)]
    public void Known_rows(string code, string alpha3, string numeric, string name, string currency, string calling, bool eu)
    {
        var country = new Country(code);

        Assert.Equal(alpha3, country.Alpha3);
        Assert.Equal(numeric, country.NumericCode);
        Assert.Equal(name, country.Name);
        Assert.Equal(currency, country.Currency.Code);
        Assert.Equal(calling, country.CallingCode);
        Assert.Equal(eu, country.IsEuMember);
    }

    [Fact]
    public void Currency_is_a_Zonit_Currency()
    {
        Assert.Equal(Currency.PLN, new Country("PL").Currency);
        Assert.Equal(Currency.EUR, new Country("DE").Currency);
        Assert.Equal("zł", new Country("PL").Currency.Symbol);
    }

    [Fact]
    public void All_has_the_249_assigned_codes_plus_Kosovo_in_order()
    {
        var all = Country.All;

        Assert.Equal(250, all.Count);
        Assert.Contains(new Country("XK"), all);
        Assert.Equal(all.OrderBy(c => c.Code, StringComparer.Ordinal), all);
        Assert.Equal(all.Count, all.Distinct().Count());
        Assert.All(all, c => Assert.True(c.Code.Length == 2 && c.Code.All(char.IsAsciiLetterUpper), c.Code));
    }

    // The documented gaps — and nothing else may be missing.
    private static readonly HashSet<string> NoNumericCode = ["XK"];
    private static readonly HashSet<string> NoCurrency = ["AQ"];
    private static readonly HashSet<string> NoCallingCode = ["BV", "HM"];

    [Fact]
    public void Every_country_has_complete_metadata()
    {
        foreach (var c in Country.All)
        {
            Assert.True(c.Alpha3.Length == 3 && c.Alpha3.All(char.IsAsciiLetterUpper), $"{c} alpha-3 '{c.Alpha3}'");
            Assert.False(string.IsNullOrWhiteSpace(c.Name), $"{c} name");
            Assert.Equal(c.Name.Trim(), c.Name);

            if (NoNumericCode.Contains(c.Code))
                Assert.Equal(string.Empty, c.NumericCode);
            else
                Assert.True(c.NumericCode.Length == 3 && c.NumericCode.All(char.IsAsciiDigit), $"{c} numeric '{c.NumericCode}'");

            if (NoCurrency.Contains(c.Code))
                Assert.False(c.Currency.HasValue, $"{c} currency");
            else
                Assert.True(c.Currency.HasValue && c.Currency.Code.Length == 3 && Currency.IsValid(c.Currency.Code), $"{c} currency '{c.Currency}'");

            if (NoCallingCode.Contains(c.Code))
                Assert.Equal(string.Empty, c.CallingCode);
            else
                Assert.True(c.CallingCode.Length is >= 2 and <= 4 && c.CallingCode[0] == '+' && c.CallingCode[1..].All(char.IsAsciiDigit) && c.CallingCode[1] != '0',
                    $"{c} calling code '{c.CallingCode}'");

            Assert.Equal(4, c.Flag.Length);
        }
    }

    [Fact]
    public void Alpha3_and_numeric_codes_are_unique()
    {
        Assert.Equal(250, Country.All.Select(c => c.Alpha3).Distinct().Count());
        Assert.Equal(249, Country.All.Where(c => c.NumericCode.Length > 0).Select(c => c.NumericCode).Distinct().Count());
    }

    [Fact]
    public void Eu_has_27_members()
    {
        var eu = Country.All.Where(c => c.IsEuMember).Select(c => c.Code).ToArray();

        Assert.Equal(27, eu.Length);
        Assert.Equal(
            new[] { "AT", "BE", "BG", "CY", "CZ", "DE", "DK", "EE", "ES", "FI", "FR", "GR", "HR", "HU", "IE", "IT", "LT", "LU", "LV", "MT", "NL", "PL", "PT", "RO", "SE", "SI", "SK" },
            eu);
    }

    [Fact]
    public void Alpha3_agrees_with_the_platform_where_it_has_data()
    {
        // Independent cross-check of the table; the type itself never touches RegionInfo.
        if (CultureInfo.GetCultureInfo("en-US").EnglishName == CultureInfo.InvariantCulture.EnglishName)
            return;   // globalization-invariant host: no platform data to compare with

        foreach (var c in Country.All.Where(c => c.Code != "XK"))   // XK has no official alpha-3
        {
            RegionInfo region;
            try { region = new RegionInfo(c.Code); }
            catch (ArgumentException) { continue; }

            Assert.True(region.ThreeLetterISORegionName == c.Alpha3, $"{c}: table {c.Alpha3}, platform {region.ThreeLetterISORegionName}");
        }
    }

    // ===== Flag =====

    [Theory]
    [InlineData("PL", "🇵🇱")]
    [InlineData("DE", "🇩🇪")]
    [InlineData("US", "🇺🇸")]
    [InlineData("XK", "🇽🇰")]
    [InlineData("AZ", "🇦🇿")]
    [InlineData("ZW", "🇿🇼")]
    public void Flag_is_built_from_regional_indicators(string code, string flag)
        => Assert.Equal(flag, new Country(code).Flag);

    [Fact]
    public void Flag_is_two_regional_indicator_code_points()
    {
        var runes = new Country("PL").Flag.EnumerateRunes().Select(r => r.Value).ToArray();

        Assert.Equal(new[] { 0x1F1F5, 0x1F1F1 }, runes);   // P, L
    }

    // ===== Equality, ordering, conversions =====

    [Fact]
    public void Equality_and_ordering()
    {
        Assert.Equal(new Country("pl"), new Country("PL"));
        Assert.Equal(new Country("pl").GetHashCode(), new Country("PL").GetHashCode());
        Assert.NotEqual(new Country("PL"), new Country("DE"));
        Assert.True(new Country("DE") < new Country("PL"));
        Assert.True(Country.Empty < new Country("AD"));
        Assert.True(new Country("PL") >= new Country("PL"));
        Assert.Equal(0, new Country("PL").CompareTo(new Country("pl")));
    }

    [Fact]
    public void String_conversions_are_lenient_like_Currency()
    {
        Country valid = "pl";
        Country invalid = "UK";
        Country blank = (string?)null;
        string text = new Country("DE");

        Assert.Equal("PL", valid.Code);
        Assert.Equal(Country.Empty, invalid);
        Assert.Equal(Country.Empty, blank);
        Assert.Equal("DE", text);
    }

    // ===== JSON =====

    [Fact]
    public void Json_round_trip_and_lenient_read()
    {
        Assert.Equal("\"PL\"", JsonSerializer.Serialize(new Country("pl")));
        Assert.Equal("\"\"", JsonSerializer.Serialize(Country.Empty));

        Assert.Equal("DE", JsonSerializer.Deserialize<Country>("\"de\"").Code);
        Assert.Equal("DE", JsonSerializer.Deserialize<Country>("\"\\u0044E\"").Code);
        Assert.Equal(Country.Empty, JsonSerializer.Deserialize<Country>("\"XX\""));
        Assert.Equal(Country.Empty, JsonSerializer.Deserialize<Country>("null"));
        Assert.Equal(Country.Empty, JsonSerializer.Deserialize<Country>("616"));
        Assert.Equal(Country.Empty, JsonSerializer.Deserialize<Country>("\"" + new string('P', 500) + "\""));
    }

    private sealed record Address(Country Country, string City);

    [Fact]
    public void Json_lenient_read_inside_an_object_keeps_the_reader_in_step()
    {
        var address = JsonSerializer.Deserialize<Address>("""{"Country":["PL"],"City":"Kraków"}""")!;

        Assert.Equal(Country.Empty, address.Country);
        Assert.Equal("Kraków", address.City);

        var roundTripped = JsonSerializer.Deserialize<Address>(JsonSerializer.Serialize(new Address(new Country("PL"), "Kraków")))!;
        Assert.Equal(new Country("PL"), roundTripped.Country);
    }

    // ===== TypeConverter and IParsable =====

    [Fact]
    public void TypeConverter_round_trip()
    {
        var converter = TypeDescriptor.GetConverter(typeof(Country));

        Assert.Equal(new Country("FR"), converter.ConvertFromInvariantString("fr"));
        Assert.Equal("FR", converter.ConvertToInvariantString(new Country("FR")));

        var tooLong = Assert.Throws<FormatException>(() => converter.ConvertFromInvariantString("FRA"));
        Assert.Equal("Country cannot exceed 2 characters.", tooLong.Message);
        var unknown = Assert.Throws<FormatException>(() => converter.ConvertFromInvariantString("XX"));
        Assert.Equal("Country is invalid.", unknown.Message);
    }

    [Fact]
    public void Parsable_contract()
    {
        Assert.True(Country.TryParse("se", null, out var se));
        Assert.Equal("SE", se.Code);
        Assert.False(Country.TryParse((string?)null, null, out _));

        Assert.Equal(new Country("NO"), Country.Parse("no", null));
        Assert.Throws<FormatException>(() => Country.Parse("XX", null));
        Assert.Throws<ArgumentNullException>(() => Country.Parse((string)null!, null));
    }

    [Fact]
    public void Span_parsing()
    {
        var tag = "pl-PL".AsSpan();

        Assert.True(Country.TryParse(tag[3..], null, out var pl));
        Assert.Equal(new Country("PL"), pl);
        Assert.Equal(new Country("JP"), Country.Parse(" jp ".AsSpan(), null));
        Assert.False(Country.TryParse("x".AsSpan(), null, out _));
        Assert.False(Country.TryParse(ReadOnlySpan<char>.Empty, null, out _));
        Assert.Throws<FormatException>(() => Country.Parse("XX".AsSpan(), null));
    }

    private static T ParseGeneric<T>(string s) where T : ISpanParsable<T> => T.Parse(s.AsSpan(), null);

    [Fact]
    public void Works_through_the_generic_parsing_interfaces()
        => Assert.Equal(new Country("PL"), ParseGeneric<Country>("pl"));
}
