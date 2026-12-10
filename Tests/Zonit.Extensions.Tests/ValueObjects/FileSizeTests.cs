using System.ComponentModel;
using System.Globalization;
using System.Text.Json;

namespace Zonit.Extensions.Tests.ValueObjects;

public class FileSizeTests
{
    private static readonly CultureInfo[] Cultures =
        new[] { "en-US", "pl-PL", "de-DE", "fr-FR", "fa-IR", "" }.Select(CultureInfo.GetCultureInfo).ToArray();

    // ===== TypeConverter =====

    [Theory]
    [InlineData(0L)]
    [InlineData(1L)]
    [InlineData(1023L)]
    [InlineData(1536L)]
    [InlineData(1_234_567L)]
    [InlineData(1_572_865L)]
    [InlineData(long.MaxValue)]
    public void TypeConverter_round_trips_the_exact_byte_count_in_every_culture(long bytes)
    {
        var converter = TypeDescriptor.GetConverter(typeof(FileSize));
        var size = new FileSize(bytes);

        foreach (var culture in Cultures)
        {
            var text = (string)converter.ConvertTo(null, culture, size, typeof(string))!;

            Assert.Equal(bytes.ToString(CultureInfo.InvariantCulture), text);
            Assert.Equal(size, converter.ConvertFrom(null, culture, text));
        }
    }

    [Fact]
    public void TypeConverter_still_reads_display_forms()
    {
        var converter = TypeDescriptor.GetConverter(typeof(FileSize));

        Assert.Equal(new FileSize(1_572_864), converter.ConvertFromInvariantString("1.5 MB"));
        Assert.Equal(new FileSize(512_000), converter.ConvertFromInvariantString("500 KB"));
        Assert.Equal(new FileSize(1_572_864), converter.ConvertFrom(null, CultureInfo.GetCultureInfo("pl-PL"), "1,5 MB"));
    }

    // ===== Formatting =====

    [Fact]
    public void B_format_honours_the_format_provider()
    {
        var size = new FileSize(1_234_567);
        var original = CultureInfo.CurrentCulture;

        try
        {
            // The current culture must not leak into a format that was given a provider.
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

            foreach (var culture in Cultures)
                Assert.Equal(1_234_567L.ToString("N0", culture) + " B", size.ToString("B", culture));

            Assert.Equal("1.234.567 B", size.ToString("B", CultureInfo.GetCultureInfo("de-DE")));
            Assert.Equal("1,234,567 B", size.ToString("B", CultureInfo.InvariantCulture));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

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
