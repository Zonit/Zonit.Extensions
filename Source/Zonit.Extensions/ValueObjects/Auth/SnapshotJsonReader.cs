using System.Text.Json;

namespace Zonit.Extensions;

/// <summary>
/// Shared reads of the id-plus-snapshot JSON shape (<see cref="IdentityJsonConverter"/>,
/// <see cref="OrganizationJsonConverter"/>, <see cref="ProjectJsonConverter"/>). Every invalid value
/// throws <see cref="JsonException"/> — a 400 in ASP.NET Core — never the
/// <see cref="FormatException"/>/<see cref="ArgumentException"/> of the value objects, which surface as a 500.
/// </summary>
internal static class SnapshotJsonReader
{
    /// <summary>The id string form: blank is no value, otherwise a non-empty Guid.</summary>
    public static Guid ReadIdString(string? text, string typeName)
    {
        if (string.IsNullOrWhiteSpace(text))
            return Guid.Empty;

        return Guid.TryParse(text, out var id) && id != Guid.Empty
            ? id
            : throw new JsonException($"Invalid {typeName}: expected a non-empty Guid.");
    }

    /// <summary>The <c>id</c> property of the object form: a Guid string.</summary>
    public static Guid ReadIdProperty(ref Utf8JsonReader reader, string typeName)
        => reader.TokenType == JsonTokenType.String && reader.TryGetGuid(out var id)
            ? id
            : throw new JsonException($"Invalid {typeName} id: expected a Guid string.");

    /// <summary>A string property that may be <c>null</c>.</summary>
    public static string? ReadOptionalString(ref Utf8JsonReader reader, string typeName, string property)
        => reader.TokenType switch
        {
            JsonTokenType.Null => null,
            JsonTokenType.String => reader.GetString(),
            _ => throw new JsonException($"Invalid {typeName} {property}: expected a string, got a JSON {reader.TokenType}."),
        };

    /// <summary>The <c>name</c> snapshot: blank is no name, otherwise a valid <see cref="Title"/>.</summary>
    public static Title CreateName(string? name, string typeName)
    {
        if (string.IsNullOrWhiteSpace(name))
            return Title.Empty;

        try
        {
            return new Title(name);
        }
        catch (ArgumentException ex)
        {
            throw new JsonException($"Invalid {typeName} name: {ex.Message}", ex);
        }
    }
}
