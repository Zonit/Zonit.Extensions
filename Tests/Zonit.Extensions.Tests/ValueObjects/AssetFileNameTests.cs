using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace Zonit.Extensions.Tests.ValueObjects;

public class AssetFileNameTests
{
    [Theory]
    [InlineData("report.pdf")]
    [InlineData("a..b.txt")]          // dots inside a name are fine
    [InlineData(".gitignore")]
    [InlineData("..hidden")]
    [InlineData("zażółć gęślą.txt")]
    public void Accepts_ordinary_names(string value)
        => Assert.True(Asset.FileName.TryCreate(value, out _));

    [Theory]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("...")]
    [InlineData(" .. ")]
    public void Rejects_names_made_only_of_dots(string value)
    {
        Assert.False(Asset.FileName.TryCreate(value, out _));
        Assert.Throws<ArgumentException>(() => new Asset.FileName(value));
        Assert.Equal(Asset.FileName.Empty, (Asset.FileName)value);
    }

    [Theory]
    [InlineData("a\tb.txt")]
    [InlineData("a\nb.txt")]
    [InlineData("report\r\nSet-Cookie: x.pdf")]
    [InlineData("a\u001Bb.txt")]      // ESC
    [InlineData("a\u007Fb.txt")]      // DEL
    [InlineData("a\u0085b.txt")]      // NEL (C1)
    [InlineData("a\0b.txt")]
    public void Rejects_control_characters(string value)
    {
        Assert.False(Asset.FileName.TryCreate(value, out _));
        Assert.Throws<ArgumentException>(() => new Asset.FileName(value));
    }

    [Theory]
    [InlineData("CON")]
    [InlineData("con.txt")]
    [InlineData("Lpt9.log")]
    [InlineData("nul.tar.gz")]   // only the last extension is stripped: "nul.tar" is not reserved
    public void Reserved_device_names_are_matched_without_case(string value)
    {
        var expected = value != "nul.tar.gz";

        Assert.Equal(expected, !Asset.FileName.TryCreate(value, out _));
    }

    [Theory]
    [InlineData("CONSOLE.txt")]
    [InlineData("COM10")]
    [InlineData("ćon.txt")]
    public void Names_that_only_resemble_a_device_are_accepted(string value)
        => Assert.True(Asset.FileName.TryCreate(value, out _));

    [Theory]
    [InlineData("..", "file")]
    [InlineData("a\tb.txt", "a_b.txt")]
    [InlineData("bad\r\nname.txt", "bad__name.txt")]
    [InlineData("a/b:c.txt", "a_b_c.txt")]
    [InlineData("CON.txt", "_CON.txt")]
    [InlineData("  ", "file")]
    public void Sanitize_always_produces_a_valid_name(string input, string expected)
    {
        var sanitized = Asset.FileName.Sanitize(input);

        Assert.Equal(expected, sanitized.Value);
        Assert.True(Asset.FileName.TryCreate(sanitized.Value, out _));
    }

    [Fact]
    public void Asset_with_an_invalid_name_gets_a_generated_one()
    {
        var asset = new Asset(Encoding.UTF8.GetBytes("text"), "..");

        Assert.NotEqual("..", asset.OriginalName.Value);
        Assert.True(asset.OriginalName.HasValue);
    }

    [Fact]
    public void Stored_name_that_is_no_longer_valid_is_sanitized_on_read()
    {
        // A V4 blob whose stored name has a tab - valid before control characters were rejected.
        var asset = new Asset(Encoding.UTF8.GetBytes("text"), "aXb.txt");
        var blob = asset.ToStorageBytes();
        var mimeLength = BinaryPrimitives.ReadUInt16LittleEndian(blob.AsSpan(26));
        var nameOffset = 26 + 2 + mimeLength + 2;
        Assert.Equal((byte)'X', blob[nameOffset + 1]);
        blob[nameOffset + 1] = (byte)'\t';

        var back = Asset.FromStorageBytes(blob);

        Assert.Equal("a_b.txt", back.OriginalName.Value);
        Assert.Equal(asset.Id, back.Id);
    }

    [Fact]
    public void Json_with_a_control_character_in_the_name_is_rejected()
        => Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Asset>("""{"data":"aGVsbG8=","name":"a\tb.txt"}"""));

    [Theory]
    [InlineData(300)]
    [InlineData(254)]
    public void Sanitize_cuts_a_name_whose_extension_is_longer_than_the_limit(int extensionLength)
    {
        var sanitized = Asset.FileName.Sanitize("a." + new string('x', extensionLength));

        Assert.True(sanitized.Value.Length <= Asset.FileName.MaxLength);
        Assert.StartsWith("a.", sanitized.Value);
    }
}
