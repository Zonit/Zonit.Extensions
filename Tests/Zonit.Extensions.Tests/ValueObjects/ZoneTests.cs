namespace Zonit.Extensions.Tests.ValueObjects;

public class ZoneTests
{
    [Theory]
    [InlineData("Europe/Warsaw")]
    [InlineData("UTC")]
    [InlineData("UTC+2")]
    [InlineData("-05:00")]
    [InlineData("America/Argentina/ComodRivadavia")]
    public void Accepts_ids_and_offsets(string value)
    {
        Assert.True(Zone.TryCreate(value, out var zone));
        Assert.True(zone.Value.Length <= Zone.MaxLength);
    }

    [Fact]
    public void MaxLength_is_measured_after_trimming()
    {
        var padded = new string(' ', 40) + "Europe/Warsaw" + new string(' ', 40);

        Assert.True(Zone.TryCreate(padded, out var zone));
        Assert.Equal(new Zone("Europe/Warsaw"), zone);
    }

    [Theory]
    [InlineData(Zone.MaxLength + 1)]
    [InlineData(10_000)]
    public void TryCreate_rejects_input_over_MaxLength(int length)
    {
        Assert.False(Zone.TryCreate(new string('a', length), out var zone));
        Assert.Equal(Zone.Empty, zone);
    }

    [Fact]
    public void An_offset_padded_past_MaxLength_is_rejected()
    {
        // Parseable as an offset, but no stored value may exceed the column it is sized for.
        var longOffset = "+" + new string('0', Zone.MaxLength) + "2";

        Assert.False(Zone.TryCreate(longOffset, out _));
    }

    [Fact]
    public void Constructor_names_MaxLength()
    {
        var error = Assert.Throws<ArgumentException>(() => new Zone(new string('a', Zone.MaxLength + 1)));

        Assert.Contains(Zone.MaxLength.ToString(), error.Message);
    }
}
