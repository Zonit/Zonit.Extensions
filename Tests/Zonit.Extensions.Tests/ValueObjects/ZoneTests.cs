namespace Zonit.Extensions.Tests.ValueObjects;

public class ZoneTests
{
    [Theory]
    [InlineData("Europe/Warsaw")]
    [InlineData("UTC")]
    [InlineData("UTC+2")]
    [InlineData("-05:00")]
    public void Accepts_ids_and_offsets(string value)
    {
        Assert.True(Zone.TryCreate(value, out var zone));
        Assert.True(zone.Value.Length <= Zone.MaxLength);
    }

    [Fact]
    public void The_longest_known_id_fits_MaxLength()
    {
        // A deprecated alias that only some tz databases still ship (Windows does; Ubuntu's tzdata does
        // not), so the check runs only where the id exists.
        const string longest = "America/Argentina/ComodRivadavia";
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(longest, out _))
            return;

        Assert.True(Zone.TryCreate(longest, out var zone));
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

    [Theory]
    [InlineData("Mars/Olympus_Mons")]
    [InlineData("Europe/Warszawa")]
    [InlineData("not a zone")]
    public void An_unknown_zone_id_is_rejected_without_throwing(string id)
    {
        Assert.False(Zone.TryCreate(id, out var zone));
        Assert.Equal(Zone.Empty, zone);
        Assert.Equal(Zone.Empty, (Zone)id);
        Assert.Throws<ArgumentException>(() => new Zone(id));
    }

    [Theory]
    [InlineData("Europe/Warsaw")]
    [InlineData("America/New_York")]
    public void A_known_zone_id_resolves_with_its_base_offset(string id)
    {
        Assert.True(Zone.TryCreate(id, out var zone));
        Assert.Equal(TimeZoneInfo.FindSystemTimeZoneById(id).BaseUtcOffset, zone.Offset);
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
