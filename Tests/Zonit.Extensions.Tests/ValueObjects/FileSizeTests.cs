using System.Text.Json;

namespace Zonit.Extensions.Tests.ValueObjects;

public class FileSizeTests
{
    // ===== JSON =====

    [Theory]
    [InlineData(0L)]
    [InlineData(1L)]
    [InlineData(1_572_864L)]
    [InlineData(long.MaxValue)]
    public void Json_round_trips_as_a_byte_count(long bytes)
    {
        var size = new FileSize(bytes);

        var json = JsonSerializer.Serialize(size);

        Assert.Equal(bytes.ToString(System.Globalization.CultureInfo.InvariantCulture), json);
        Assert.Equal(size, JsonSerializer.Deserialize<FileSize>(json));
    }

    [Theory]
    [InlineData("\"1048576\"", 1_048_576L)]
    [InlineData("\"1.5 MB\"", 1_572_864L)]
    [InlineData("\"500 KB\"", 512_000L)]
    public void Json_reads_size_text(string json, long expected)
        => Assert.Equal(expected, JsonSerializer.Deserialize<FileSize>(json).Bytes);

    [Theory]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("1e30")]
    [InlineData("\"-5\"")]
    [InlineData("\"abc\"")]
    [InlineData("\"\"")]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("{}")]
    [InlineData("[]")]
    public void Json_rejects_what_is_not_a_size(string json)
        => Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<FileSize>(json));

    [Fact]
    public void Json_rejects_oversized_text()
        => Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<FileSize>("\"" + new string('1', 10_000) + "\""));

    [Fact]
    public void Json_nullable_reads_null()
        => Assert.Null(JsonSerializer.Deserialize<FileSize?>("null"));
}
