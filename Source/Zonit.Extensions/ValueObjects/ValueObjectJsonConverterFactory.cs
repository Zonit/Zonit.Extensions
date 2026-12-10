using System.Text.Json;
using System.Text.Json.Serialization;
using Zonit.Extensions.Converters;

namespace Zonit.Extensions;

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
