using System.Globalization;

namespace Zonit.Extensions.Tests.ValueObjects;

public class CultureCountryTests
{
    [Theory]
    [InlineData("pl-PL", "PL")]
    [InlineData("en-US", "US")]
    [InlineData("en-GB", "GB")]
    [InlineData("de-CH", "CH")]
    [InlineData("pt-br", "BR")]            // canonicalised to pt-BR first
    [InlineData("zh-Hans-CN", "CN")]       // script before the region
    [InlineData("sr-Latn-RS", "RS")]
    [InlineData("zh-TW", "TW")]
    [InlineData("fil-PH", "PH")]           // three-letter language
    [InlineData("ca-ES-valencia", "ES")]   // variant after the region
    [InlineData("en-US-POSIX", "US")]
    [InlineData("sq-XK", "XK")]
    public void Country_is_the_region_subtag(string culture, string expected)
        => Assert.Equal(new Country(expected), new Culture(culture).Country);

    [Theory]
    [InlineData("en")]          // no region
    [InlineData("zh-Hant")]     // script only
    [InlineData("es-419")]      // numeric UN M.49 region (Latin America)
    [InlineData("en-001")]      // "World"
    [InlineData("en-ZZ")]       // known language, region not in ISO 3166-1
    public void Country_is_Empty_without_an_ISO_region(string culture)
    {
        var parsed = new Culture(culture);

        Assert.True(parsed.HasValue);
        Assert.Equal(Country.Empty, parsed.Country);
    }

    [Fact]
    public void Country_is_Empty_for_a_synthetic_region()
    {
        // new Culture("zz-ZZ") is rejected (unknown language), but a CultureInfo the runtime
        // fabricated still converts; "ZZ" is not an ISO 3166-1 code.
        var parsed = new Culture(new CultureInfo("zz-ZZ"));

        Assert.True(parsed.HasValue);
        Assert.Equal(Country.Empty, parsed.Country);
    }

    [Fact]
    public void Country_of_Empty_culture_is_Empty()
    {
        Assert.Equal(Country.Empty, Culture.Empty.Country);
        Assert.Equal(Country.Empty, default(Culture).Country);
        Assert.Equal(Country.Empty, new Culture(CultureInfo.InvariantCulture).Country);
    }

    [Fact]
    public void Underscore_separates_subtags_too()
    {
        // CultureInfo keeps a POSIX-style "en_US" verbatim; the region is still recognised.
        var posix = new Culture(new CultureInfo("en_US"));

        Assert.Equal(new Country("US"), posix.Country);
    }

    [Fact]
    public void Default_culture_is_in_the_United_States()
    {
        Assert.Equal(new Country("US"), Culture.Default.Country);
        Assert.Equal("USD", Culture.Default.Country.Currency.Code);
    }
}
