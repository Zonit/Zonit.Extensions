using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Zonit.Extensions.Converters;

namespace Zonit.Extensions.Tests.Converters;

/// <summary>
/// ValueObjectJsonConverterFactory was removed because it only repeated what the types' own
/// [JsonConverter] attributes already do. This pins that: every type it covered still picks its
/// converter up with no registration.
/// </summary>
public class JsonConverterAttributeTests
{
    public static TheoryData<Type, Type> Covered() => new()
    {
        { typeof(Title), typeof(TitleJsonConverter) },
        { typeof(Description), typeof(DescriptionJsonConverter) },
        { typeof(Content), typeof(ContentJsonConverter) },
        { typeof(Url), typeof(UrlJsonConverter) },
        { typeof(UrlPath), typeof(UrlPathJsonConverter) },
        { typeof(UrlSlug), typeof(UrlSlugJsonConverter) },
        { typeof(Culture), typeof(CultureJsonConverter) },
        { typeof(Zone), typeof(TimeZoneJsonConverter) },
        { typeof(Currency), typeof(CurrencyJsonConverter) },
        { typeof(Price), typeof(PriceJsonConverter) },
        { typeof(Money), typeof(MoneyJsonConverter) },
        { typeof(FileSize), typeof(FileSizeJsonConverter) },
        { typeof(Color), typeof(ColorJsonConverter) },
        { typeof(Schedule), typeof(ScheduleJsonConverter) },
        { typeof(Asset), typeof(AssetJsonConverter) },
        { typeof(IpAddress), typeof(IpAddressJsonConverter) },
        { typeof(Country), typeof(CountryJsonConverter) },
        { typeof(Percent), typeof(PercentJsonConverter) },
        { typeof(Slug), typeof(SlugJsonConverter) },
        { typeof(UserAgent), typeof(UserAgentJsonConverter) },
    };

    [Theory]
    [MemberData(nameof(Covered))]
    public void Type_carries_its_converter(Type valueObject, Type converter)
    {
        Assert.Equal(converter, valueObject.GetCustomAttribute<JsonConverterAttribute>()?.ConverterType);
        Assert.IsType(converter, JsonSerializerOptions.Default.GetConverter(valueObject));
    }

    [Fact]
    public void Factory_is_gone()
        => Assert.Null(typeof(Title).Assembly.GetType("Zonit.Extensions.ValueObjectJsonConverterFactory"));
}
