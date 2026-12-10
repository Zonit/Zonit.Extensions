using System.Text;
using System.Text.Json;

namespace Zonit.Extensions.Tests.ValueObjects;

/// <summary>
/// The JSON converter decodes base64 straight from the UTF-8 token and encodes it straight into the
/// writer; <see cref="Asset.DataUrl"/> is built in one allocation. Every input must still decide as
/// the string-based code did, which is kept here as the oracle.
/// </summary>
public class AssetBase64StreamingTests
{
    // JSON string literals (escapes included), as they appear on the wire.
    public static TheoryData<string> Values() => new()
    {
        "\"\"",
        "\"   \"",
        "\"AQID\"",
        "\" AQ ID \"",
        "\"AQ\\nID\"",
        "\"AQI\"",
        "\"AQI=\"",
        "\"+/8\\u002B\"",
        "\"!!!!\"",
        "\"AQID====\"",
        "\"aGVsbG8=\"",
        "null",
    };

    [Theory]
    [MemberData(nameof(Values))]
    public void Plain_string_form_decides_as_before(string literal)
    {
        var expected = Outcome(() => OldPlain(Text(literal)));
        var actual = Outcome(() => JsonSerializer.Deserialize<Asset>(literal));

        Assert.Equal(expected, actual);
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Object_form_decides_as_before(string literal)
    {
        var expected = Outcome(() => OldObject(Text(literal)));
        var actual = Outcome(() => JsonSerializer.Deserialize<Asset>($$"""{"name":"a.bin","data":{{literal}}}"""));

        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("""{"data":"!!!!","data":"AQID"}""", "010203")]   // the last property wins
    [InlineData("""{"data":"AQID","data":""}""", "empty")]
    [InlineData("""{"data":"AQID","data":null}""", "empty")]
    [InlineData("""{"content":"AQID"}""", "010203")]
    [InlineData("""{"bytes":"AQID"}""", "010203")]
    public void Repeated_and_aliased_properties_behave_as_before(string json, string expected)
        => Assert.Equal(expected, Outcome(() => JsonSerializer.Deserialize<Asset>(json)));

    [Fact]
    public void Number_token_still_fails()
        => Assert.ThrowsAny<Exception>(() => JsonSerializer.Deserialize<Asset>("""{"data":12}"""));

    [Fact]
    public void Large_payload_round_trips()
    {
        var payload = new byte[3 * 1024 * 1024 + 1];
        new Random(42).NextBytes(payload);
        var asset = new Asset(payload, "big.bin");

        var json = JsonSerializer.Serialize(asset);
        var back = JsonSerializer.Deserialize<Asset>(json);

        Assert.True(back.AsSpan().SequenceEqual(payload));
        Assert.Equal(asset.Id, back.Id);

        using var document = JsonDocument.Parse(json);
        Assert.Equal(Convert.ToBase64String(payload), document.RootElement.GetProperty("data").GetString());
    }

    [Fact]
    public void Written_base64_is_not_escaped()
    {
        var json = JsonSerializer.Serialize(new Asset(new byte[] { 0xfb, 0xff, 0xbf }, "a.bin"));

        Assert.Contains("\"data\":\"+/+/\"", json);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(1_000_003)]
    public void DataUrl_matches_the_interpolated_form(int length)
    {
        var payload = new byte[length];
        new Random(length).NextBytes(payload);
        var asset = new Asset(payload, "a.bin");

        Assert.Equal($"data:{asset.MediaType.Value};base64,{Convert.ToBase64String(payload)}", asset.DataUrl);
    }

    [Fact]
    public void DataUrl_of_an_empty_asset_is_empty()
        => Assert.Equal(string.Empty, default(Asset).DataUrl);

    private static string? Text(string literal) => JsonSerializer.Deserialize<string?>(literal);

    private static string Outcome(Func<Asset> read)
    {
        try
        {
            var asset = read();
            return asset.HasValue ? Convert.ToHexString(asset.AsSpan()) : "empty";
        }
        catch (JsonException)
        {
            return "JsonException";
        }
    }

    // The 11.0.0-preview.1 converter's decisions before streaming, on the JSON-decoded text.
    private static Asset OldPlain(string? base64)
    {
        if (string.IsNullOrEmpty(base64))
            return Asset.Empty;

        try
        {
            return Asset.FromBase64(base64);
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException)
        {
            throw new JsonException(ex.Message, ex);
        }
    }

    private static Asset OldObject(string? data)
    {
        if (string.IsNullOrEmpty(data))
            return Asset.Empty;

        try
        {
            return new Asset(Convert.FromBase64String(data), new Asset.FileName("a.bin"), Asset.MimeType.OctetStream);
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException)
        {
            throw new JsonException(ex.Message, ex);
        }
    }
}
