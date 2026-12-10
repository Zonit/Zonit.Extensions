namespace Zonit.Extensions.Tests.ValueObjects;

/// <summary>
/// MimeType parses with span scans instead of Split; every value must still decide, and split into
/// Type and Subtype, as the Split-based code (kept here as the oracle) did.
/// </summary>
public class AssetMimeTypeParsingTests
{
    public static TheoryData<string> Values() => new()
    {
        "image/png",
        "IMAGE/PNG",
        " text/plain; charset=utf-8 ",
        "multipart/form-data; boundary=a/b",
        "application/vnd.api+json",
        "a/b/c",
        "a//b",
        "/b",
        "a/",
        "a/ ",
        "a/\t",
        " /b",
        "noslash",
        "a/b;c",
        "a/ b ;c",
        "a/;",
        "video/mp4 ; codecs=avc1",
        "image/" + new string('x', 249),
        "image/" + new string('x', 250),
        "ŻÓŁW/ĘĆ",
    };

    [Theory]
    [MemberData(nameof(Values))]
    public void Constructor_decides_as_before(string value)
    {
        var expected = Outcome(() => OldValidate(value));
        var actual = Outcome(() => new Asset.MimeType(value).Value);

        Assert.Equal(expected, actual);
        Assert.Equal(expected.StartsWith("ok:", StringComparison.Ordinal), Asset.MimeType.TryCreate(value, out _));
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Type_and_subtype_split_as_before(string value)
    {
        if (!Asset.MimeType.TryCreate(value, out var mime))
            return;

        Assert.Equal(OldType(mime.Value), mime.Type);
        Assert.Equal(OldSubtype(mime.Value), mime.Subtype);
        Assert.Equal(OldType(mime.Value).Equals("image", StringComparison.OrdinalIgnoreCase), mime.IsImage);
        Assert.Equal(OldType(mime.Value).Equals("text", StringComparison.OrdinalIgnoreCase), mime.IsText);
    }

    [Fact]
    public void Empty_has_no_type_or_subtype()
    {
        Assert.Equal(string.Empty, Asset.MimeType.Empty.Type);
        Assert.Equal(string.Empty, Asset.MimeType.Empty.Subtype);
        Assert.False(Asset.MimeType.Empty.IsImage);
    }

    private static string Outcome(Func<string> create)
    {
        try
        {
            return "ok:" + create();
        }
        catch (ArgumentException ex)
        {
            return $"{ex.GetType().Name}:{ex.ParamName}:{ex.Message}";
        }
    }

    // ---- the Split-based code before this change, unchanged ----

    private static string OldValidate(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, nameof(value));

        var normalizedValue = value.Trim().ToLowerInvariant();

        if (normalizedValue.Length > Asset.MimeType.MaxLength)
            throw new ArgumentException($"MIME type cannot exceed {Asset.MimeType.MaxLength} characters.", nameof(value));

        if (!normalizedValue.Contains('/'))
            throw new ArgumentException("MIME type must contain '/' separator (e.g., 'image/png').", nameof(value));

        var parts = normalizedValue.Split('/');
        if (parts.Length < 2 || string.IsNullOrWhiteSpace(parts[0]) || string.IsNullOrWhiteSpace(parts[1]))
            throw new ArgumentException("MIME type must have format 'type/subtype'.", nameof(value));

        return normalizedValue;
    }

    private static string OldType(string value)
        => value.Contains('/') ? value.Split('/')[0] : string.Empty;

    private static string OldSubtype(string value)
        => value.Contains('/') ? value.Split('/')[1].Split(';')[0].Trim() : string.Empty;
}
