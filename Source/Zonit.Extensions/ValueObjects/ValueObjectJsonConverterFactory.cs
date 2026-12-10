using System.Text.Json;
using System.Text.Json.Serialization;
using Zonit.Extensions.Converters;

namespace Zonit.Extensions;

/// <summary>
/// JSON converter factory for value objects.
/// Automatically handles serialization/deserialization of all Zonit value objects:
/// Title, Description, Content, Url, UrlSlug, Culture, Zone, Currency, Price, Money, FileSize, Color, Schedule, Asset, IpAddress, Country, Percent, Slug, UserAgent.
/// </summary>
public sealed class ValueObjectJsonConverterFactory : JsonConverterFactory
{
    /// <inheritdoc />
    public override bool CanConvert(Type typeToConvert)
    {
        return typeToConvert == typeof(Title) ||
               typeToConvert == typeof(Description) ||
               typeToConvert == typeof(Content) ||
               typeToConvert == typeof(Url) ||
               typeToConvert == typeof(UrlSlug) ||
               typeToConvert == typeof(Culture) ||
               typeToConvert == typeof(Zone) ||
               typeToConvert == typeof(Currency) ||
               typeToConvert == typeof(Price) ||
               typeToConvert == typeof(Money) ||
               typeToConvert == typeof(FileSize) ||
               typeToConvert == typeof(Color) ||
               typeToConvert == typeof(Schedule) ||
               typeToConvert == typeof(Asset) ||
               typeToConvert == typeof(IpAddress) ||
               typeToConvert == typeof(Country) ||
               typeToConvert == typeof(Percent) ||
               typeToConvert == typeof(Slug) ||
               typeToConvert == typeof(UserAgent);
    }

    /// <inheritdoc />
    public override JsonConverter? CreateConverter(Type typeToConvert, JsonSerializerOptions options)
    {
        if (typeToConvert == typeof(Title))
            return new TitleJsonConverter();
        if (typeToConvert == typeof(Description))
            return new DescriptionJsonConverter();
        if (typeToConvert == typeof(Content))
            return new ContentJsonConverter();
        if (typeToConvert == typeof(Url))
            return new UrlJsonConverter();
        if (typeToConvert == typeof(UrlSlug))
            return new UrlSlugJsonConverter();
        if (typeToConvert == typeof(Culture))
            return new CultureJsonConverter();
        if (typeToConvert == typeof(Zone))
            return new TimeZoneJsonConverter();
        if (typeToConvert == typeof(Currency))
            return new CurrencyJsonConverter();
        if (typeToConvert == typeof(Price))
            return new PriceJsonConverter();
        if (typeToConvert == typeof(Money))
            return new MoneyJsonConverter();
        if (typeToConvert == typeof(FileSize))
            return new FileSizeJsonConverter();
        if (typeToConvert == typeof(Color))
            return new ColorJsonConverter();
        if (typeToConvert == typeof(Schedule))
            return new ScheduleJsonConverter();
        if (typeToConvert == typeof(Asset))
            return new AssetJsonConverter();
        if (typeToConvert == typeof(IpAddress))
            return new IpAddressJsonConverter();
        if (typeToConvert == typeof(Country))
            return new CountryJsonConverter();
        if (typeToConvert == typeof(Percent))
            return new PercentJsonConverter();
        if (typeToConvert == typeof(Slug))
            return new SlugJsonConverter();
        if (typeToConvert == typeof(UserAgent))
            return new UserAgentJsonConverter();

        throw new NotSupportedException($"Cannot create converter for {typeToConvert}");
    }
}

/// <summary>
/// JSON converter for <see cref="Title"/>: a JSON string, read through <see cref="Title.TryCreate(string?, out Title)"/>
/// (<see cref="Title.Empty"/> when it does not parse). See <see cref="ValueObjectJsonConverter{T}"/>.
/// </summary>
public sealed class TitleJsonConverter : ValueObjectJsonConverter<Title>;

/// <summary>
/// JSON converter for <see cref="Description"/>: a JSON string, read through <see cref="Description.TryCreate(string?, out Description)"/>
/// (<see cref="Description.Empty"/> when it does not parse). See <see cref="ValueObjectJsonConverter{T}"/>.
/// </summary>
public sealed class DescriptionJsonConverter : ValueObjectJsonConverter<Description>;

/// <summary>
/// JSON converter for <see cref="Url"/>: a JSON string, read through <see cref="Url.TryCreate(string?, out Url)"/>
/// (<see cref="Url.Empty"/> when it does not parse). See <see cref="ValueObjectJsonConverter{T}"/>.
/// </summary>
public sealed class UrlJsonConverter : ValueObjectJsonConverter<Url>;

/// <summary>
/// JSON converter for <see cref="UrlPath"/>: a JSON string, read through <see cref="UrlPath.TryCreate(string?, out UrlPath)"/>
/// (<see cref="UrlPath.Empty"/> when it does not parse). See <see cref="ValueObjectJsonConverter{T}"/>.
/// </summary>
public sealed class UrlPathJsonConverter : ValueObjectJsonConverter<UrlPath>;

/// <summary>
/// JSON converter for <see cref="UrlSlug"/>: a JSON string, read through <see cref="UrlSlug.TryCreate(string?, out UrlSlug)"/>
/// (<see cref="UrlSlug.Empty"/> when it does not parse). See <see cref="ValueObjectJsonConverter{T}"/>.
/// </summary>
public sealed class UrlSlugJsonConverter : ValueObjectJsonConverter<UrlSlug>;

/// <summary>
/// JSON converter for <see cref="Culture"/>: a JSON string, read through <see cref="Culture.TryCreate(string?, out Culture)"/>
/// (<see cref="Culture.Empty"/> when it does not parse). See <see cref="ValueObjectJsonConverter{T}"/>.
/// </summary>
public sealed class CultureJsonConverter : ValueObjectJsonConverter<Culture>;

/// <summary>
/// JSON converter for <see cref="Content"/>: a JSON string, read through <see cref="Content.TryCreate(string?, out Content)"/>
/// (<see cref="Content.Empty"/> when it does not parse). See <see cref="ValueObjectJsonConverter{T}"/>.
/// </summary>
public sealed class ContentJsonConverter : ValueObjectJsonConverter<Content>;
