using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Zonit.Extensions;

/// <summary>
/// Type converter for Asset (for model binding, Blazor, etc.).
/// Supports conversion from byte[], Stream, MemoryStream.
/// </summary>
/// <remarks>
/// A <c>byte[]</c> is kept, not copied, like <see cref="Asset(byte[], Asset.MimeType?)"/>: do not modify
/// or reuse it after converting.
/// </remarks>
public sealed class AssetTypeConverter : TypeConverter
{
    /// <inheritdoc />
    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) =>
        sourceType == typeof(byte[]) ||
        sourceType == typeof(Stream) ||
        sourceType == typeof(MemoryStream) ||
        base.CanConvertFrom(context, sourceType);

    /// <inheritdoc />
    public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType) =>
        destinationType == typeof(byte[]) ||
        destinationType == typeof(Stream) ||
        destinationType == typeof(MemoryStream) ||
        base.CanConvertTo(context, destinationType);

    /// <inheritdoc />
    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
    {
        return value switch
        {
            byte[] bytes => new Asset(bytes),
            MemoryStream ms => new Asset(ms),
            Stream stream => new Asset(stream),
            _ => base.ConvertFrom(context, culture, value)
        };
    }

    /// <inheritdoc />
    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
    {
        if (value is Asset asset)
        {
            if (destinationType == typeof(byte[]))
                return asset.ToArray();
            if (destinationType == typeof(Stream) || destinationType == typeof(MemoryStream))
                return asset.ToStream();
        }

        return base.ConvertTo(context, culture, value, destinationType);
    }
}

/// <summary>
/// JSON converter for Asset value object.
/// Supports both simple Base64 string and full object format.
/// </summary>
/// <remarks>
/// <para>The object form keeps <c>id</c> and <c>createdAt</c> (read with the invariant culture,
/// normalized to UTC); <c>sha256</c>, <c>md5</c> and the signature are always recomputed from
/// <c>data</c> — a hash that arrives with the payload is a claim, not a fact.</para>
/// <para>Invalid base64, an invalid file name or MIME type and a payload over
/// <see cref="Asset.MaxSize"/> throw <see cref="JsonException"/> (a 400 in ASP.NET Core).</para>
/// </remarks>
public sealed class AssetJsonConverter : JsonConverter<Asset>
{
    /// <inheritdoc />
    public override Asset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
            return Asset.Empty;

        // Handle simple base64 string
        if (reader.TokenType == JsonTokenType.String)
        {
            try
            {
                // Decode straight from the UTF-8 token, without the intermediate base64 string (4/3
                // of the payload). An empty, blank or invalid value takes the string path below,
                // which decides it exactly as before.
                if (reader.TryGetBytesFromBase64(out var decoded) && decoded.Length > 0)
                    return new Asset(decoded, (string?)null);

                var base64 = reader.GetString();
                if (string.IsNullOrEmpty(base64))
                    return Asset.Empty;

                return Asset.FromBase64(base64);
            }
            catch (Exception ex) when (ex is FormatException or ArgumentException)
            {
                throw new JsonException($"Invalid Asset: {ex.Message}", ex);
            }
        }

        // Handle object format
        if (reader.TokenType != JsonTokenType.StartObject)
            throw new JsonException("Expected null, string, or object.");

        Guid? id = null;
        string? originalName = null;
        string? mimeType = null;
        byte[]? decodedData = null;   // set when the token decoded straight from UTF-8
        string? data = null;          // otherwise the text, decoded (or rejected) after the loop
        DateTime? createdAt = null;

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
                break;

            if (reader.TokenType != JsonTokenType.PropertyName)
                throw new JsonException("Expected property name.");

            var propertyName = reader.GetString();
            reader.Read();

            switch (propertyName?.ToLowerInvariant())
            {
                case "id":
                    if (reader.TokenType == JsonTokenType.String && Guid.TryParse(reader.GetString(), out var parsedId))
                        id = parsedId;
                    break;
                case "name":
                case "originalname":
                    originalName = reader.GetString();
                    break;
                case "mimetype":
                case "mime":
                case "contenttype":
                    mimeType = reader.GetString();
                    break;
                case "data":
                case "content":
                case "bytes":
                    // As above: decode without the base64 string when the token is plain base64.
                    // Anything else keeps its text and goes through Convert.FromBase64String after
                    // the loop, so blank, invalid and repeated properties behave as before.
                    if (reader.TokenType == JsonTokenType.String
                        && reader.TryGetBytesFromBase64(out var bytesFromToken)
                        && bytesFromToken.Length > 0)
                    {
                        decodedData = bytesFromToken;
                        data = null;
                    }
                    else
                    {
                        decodedData = null;
                        data = reader.GetString();
                    }
                    break;
                case "createdat":
                case "created":
                    // Invariant culture: the writer emits ISO 8601 ("O"), which a culture-sensitive
                    // parse misreads or rejects under cultures with other date orders or calendars.
                    if (reader.TokenType == JsonTokenType.String
                        && DateTime.TryParse(reader.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsedDate))
                    {
                        createdAt = parsedDate.Kind switch
                        {
                            DateTimeKind.Local => parsedDate.ToUniversalTime(),
                            DateTimeKind.Unspecified => DateTime.SpecifyKind(parsedDate, DateTimeKind.Utc),
                            _ => parsedDate,
                        };
                    }
                    break;
                case "sha256":
                case "hash":
                case "md5":
                    // Not trusted: the hashes are recomputed from the payload.
                    reader.Skip();
                    break;
                default:
                    reader.Skip();
                    break;
            }
        }

        if (decodedData is null && string.IsNullOrEmpty(data))
            return Asset.Empty;

        try
        {
            var bytes = decodedData ?? Convert.FromBase64String(data!);
            var fileName = !string.IsNullOrWhiteSpace(originalName)
                ? new Asset.FileName(originalName)
                : new Asset.FileName($"{Guid.NewGuid():N}.bin");

            var mime = !string.IsNullOrWhiteSpace(mimeType)
                ? new Asset.MimeType(mimeType)
                : Asset.MimeType.OctetStream;

            // If we have all metadata, keep Id and CreatedAt (hashes and signature are recomputed)
            if (id.HasValue && createdAt.HasValue)
            {
                return new Asset(id.Value, createdAt.Value, bytes, fileName, mime);
            }

            // Otherwise create new Asset (generates new Id/CreatedAt, detects MimeType from signature)
            return new Asset(bytes, fileName, mime);
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException)
        {
            throw new JsonException($"Invalid Asset: {ex.Message}", ex);
        }
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, Asset value, JsonSerializerOptions options)
    {
        if (!value.HasValue)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteStartObject();
        writer.WriteString("id", value.Id);
        writer.WriteString("originalName", value.OriginalName.Value);
        writer.WriteString("uniqueName", value.UniqueName);
        writer.WriteString("mimeType", value.MediaType.Value);
        writer.WriteString("signature", value.Signature.ToString());
        writer.WriteString("extension", value.Extension);
        writer.WriteNumber("sizeBytes", value.Size.Bytes);
        writer.WriteString("size", value.Size.ToString());
        writer.WriteString("createdAt", value.CreatedAt.ToString("O"));
        writer.WriteString("sha256", value.Sha256);
        // Only when known: computing it would hash the whole payload for an obsolete field.
        if (value.Md5IfComputed is { Length: > 0 } md5)
            writer.WriteString("md5", md5);
        writer.WriteString("category", value.Category.ToString());
        // Encoded straight into the writer's buffer: no base64 string (4/3 of the payload) in between.
        writer.WriteBase64String("data", value.AsSpan());
        writer.WriteEndObject();
    }
}
