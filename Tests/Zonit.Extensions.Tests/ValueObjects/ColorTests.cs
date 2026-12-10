using System.ComponentModel;
using System.Text.Json;

namespace Zonit.Extensions.Tests.ValueObjects;

public class ColorTests
{
    // ===== OKLCH parsing =====

    [Fact]
    public void Oklch_with_percentage_lightness_reads_the_percentage()
    {
        var color = Color.Parse("oklch(65.31% 0.1347 242.69)", null);

        Assert.Equal(0.6531, color.L, 6);
        Assert.Equal(0.1347, color.C, 6);
        Assert.Equal(242.69, color.H, 6);
        Assert.Equal(1, color.Alpha);
        Assert.Equal("#3498DB", color.Hex);
    }

    [Fact]
    public void Oklch_with_unit_lightness_still_reads_a_fraction()
    {
        var color = Color.Parse("oklch(0.6531 0.1347 242.69)", null);

        Assert.Equal(0.6531, color.L, 6);
        Assert.Equal("#3498DB", color.Hex);
    }

    [Theory]
    [InlineData("oklch(50% 0.1 200 / 0.5)", 0.5, 0.5)]
    [InlineData("OKLCH( 50%   0.1   200 )", 0.5, 1.0)]
    [InlineData("oklch(0% 0 0)", 0.0, 1.0)]
    [InlineData("oklch(100% 0 0)", 1.0, 1.0)]
    public void Oklch_variants_parse(string input, double lightness, double alpha)
    {
        Assert.True(Color.TryParse(input, null, out var color));
        Assert.Equal(lightness, color.L, 6);
        Assert.Equal(alpha, color.Alpha, 6);
    }

    [Theory]
    [InlineData("#3498DB")]
    [InlineData("#E74C3C")]
    [InlineData("#000000")]
    [InlineData("#FFFFFF")]
    [InlineData("#3498DB80")]
    [InlineData("#12345678")]
    public void CssOklch_round_trips(string hex)
    {
        var color = Color.FromHex(hex);

        var parsed = Color.Parse(color.CssOklch, null);

        Assert.Equal(color, parsed);
        Assert.Equal(color.GetHashCode(), parsed.GetHashCode());
        Assert.Equal(color.Hex, parsed.Hex);
    }

    [Fact]
    public void Json_round_trips()
    {
        var color = Color.FromHex("#3498DB");

        var json = JsonSerializer.Serialize(color);
        var back = JsonSerializer.Deserialize<Color>(json);

        Assert.Equal("\"oklch(65.31% 0.1347 242.69)\"", json);
        Assert.Equal(color, back);
        Assert.Equal("#3498DB", back.Hex);
    }

    [Fact]
    public void TypeConverter_round_trips()
    {
        var converter = TypeDescriptor.GetConverter(typeof(Color));
        var color = Color.FromHex("#3498DB80");

        var text = converter.ConvertToInvariantString(color);
        var back = (Color)converter.ConvertFromInvariantString(text!)!;

        Assert.Equal(color, back);
        Assert.Equal("#3498DB80", back.Hex);
    }

    // ===== Equality and hashing =====

    [Fact]
    public void Colors_within_the_quantum_are_equal_and_hash_alike()
    {
        var a = new Color(0.5, 0.1, 200);
        var b = new Color(0.50000001, 0.10000001, 200.000001);

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void Colors_a_quantum_apart_are_not_equal()
    {
        Assert.NotEqual(new Color(0.5, 0.1, 200), new Color(0.5002, 0.1, 200));
        Assert.NotEqual(new Color(0.5, 0.1, 200), new Color(0.5, 0.1002, 200));
        Assert.NotEqual(new Color(0.5, 0.1, 200), new Color(0.5, 0.1, 200.02));
        Assert.NotEqual(new Color(0.5, 0.1, 200), new Color(0.5, 0.1, 200, 0.9998));
    }

    [Theory]
    [InlineData(359.999)]
    [InlineData(359.996)]
    [InlineData(-0.001)]
    [InlineData(360)]
    [InlineData(720.001)]
    public void Hue_wraps_around_a_full_turn(double hue)
    {
        var red = new Color(0.6, 0.2, 0);
        var almost = new Color(0.6, 0.2, hue);

        Assert.Equal(red, almost);
        Assert.Equal(red.GetHashCode(), almost.GetHashCode());
    }

    [Fact]
    public void Hue_of_an_achromatic_color_is_ignored()
    {
        var white = Color.FromHex("#FFFFFF");

        Assert.Equal(Color.White, white);
        Assert.Equal(Color.White.GetHashCode(), white.GetHashCode());
        Assert.Equal(new Color(0.5, 0, 10), new Color(0.5, 0, 250));
        Assert.Equal(Color.Black, Color.FromHex("#000"));
    }

    [Fact]
    public void Equal_colors_collapse_in_a_hash_set()
    {
        var set = new HashSet<Color>
        {
            Color.FromHex("#3498DB"),
            Color.Parse("oklch(65.31% 0.1347 242.69)", null),
            Color.Parse(Color.FromHex("#3498DB").CssOklch, null),
            new Color(0.6, 0.2, 359.999),
            new Color(0.6, 0.2, 0),
        };

        Assert.Equal(2, set.Count);
    }
}
