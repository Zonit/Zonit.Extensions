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

    // 11.0 checks the RFC 6838 name grammar: these passed the Split-based check but are not MIME types.
    private static readonly HashSet<string> RejectedSince11 = ["a/b/c", "a/;", "a/ b ;c", "ŻÓŁW/ĘĆ"];

    [Theory]
    [InlineData("text/plain\r\nX-Injected: yes")]
    [InlineData("text/plain\nx")]
    [InlineData("text/pl\u0000ain")]
    public void Control_characters_are_rejected(string value)
        => Assert.False(Asset.MimeType.TryCreate(value, out _));

    [Fact]
    public void Parameters_do_not_hide_the_extension_or_kind()
    {
        var mime = new Asset.MimeType("text/plain; charset=utf-8");

        Assert.Equal("text/plain", mime.Essence);
        Assert.Equal(".txt", mime.Extension);
        Assert.True(new Asset.MimeType("application/pdf; x=1").IsDocument);
        Assert.True(new Asset.MimeType("application/zip;x=1").IsArchive);
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Constructor_decides_as_before(string value)
    {
        if (RejectedSince11.Contains(value))
        {
            Assert.Throws<ArgumentException>(() => new Asset.MimeType(value));
            Assert.False(Asset.MimeType.TryCreate(value, out _));
            return;
        }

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

    [Fact]
    public void A_stored_MIME_type_that_fails_the_grammar_reads_as_octet_stream()
    {
        // A V1 blob from before the RFC 6838 check.
        var header = System.Text.Encoding.UTF8.GetBytes("""{"name":"a.bin","mimeType":"a/b/c"}""");
        var blob = new byte[4 + header.Length + 3];
        BitConverter.GetBytes(header.Length).CopyTo(blob, 0);
        header.CopyTo(blob, 4);

        var asset = Asset.FromStorageBytes(blob);

        Assert.True(asset.HasValue);
        Assert.Equal(Asset.MimeType.OctetStream, asset.MediaType);
    }
}
