using System.Globalization;
using System.Text;

namespace Zonit.Extensions.Tests.ValueObjects;

/// <summary>
/// <see cref="ISpanFormattable"/> and <see cref="IUtf8SpanFormattable"/> write exactly what
/// <see cref="IFormattable.ToString(string?, IFormatProvider?)"/> returns.
/// </summary>
public class SpanFormattingTests
{
    private static readonly CultureInfo PlPl = CultureInfo.GetCultureInfo("pl-PL");
    private static readonly CultureInfo EnUs = CultureInfo.GetCultureInfo("en-US");

    public static TheoryData<object, string?, CultureInfo> Cases() => new()
    {
        { new Money(-1234.5m), null, EnUs },
        { new Money(-1234.5m), "N2", PlPl },
        { new Money(0.125m), "C", EnUs },
        { new Price(19.99m), null, PlPl },
        { new Price(1234567.891m), "N3", EnUs },
        { FileSize.FromBytes(1234567), null, EnUs },
        { FileSize.FromBytes(1234567), "B", PlPl },
        { FileSize.FromBytes(1234567), "kb", PlPl },
        { FileSize.FromBytes(512), "A", EnUs },
        { FileSize.FromBytes(5L * 1024 * 1024 * 1024 * 1024), null, PlPl },
        { Color.FromRgb(255, 0, 128), null, EnUs },
        { Color.FromRgb(255, 0, 128), "HEX", EnUs },
        { Color.FromRgb(255, 0, 128), "rgb", EnUs },
        { Color.FromRgb(255, 0, 128), "hsl", EnUs },
        { Color.FromRgb(255, 0, 128), "unknown", EnUs },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void TryFormat_writes_what_ToString_returns(object value, string? format, CultureInfo culture)
    {
        var expected = ((IFormattable)value).ToString(format, culture);

        Span<char> chars = stackalloc char[256];
        Assert.True(((ISpanFormattable)value).TryFormat(chars, out var charsWritten, format, culture));
        Assert.Equal(expected, chars[..charsWritten].ToString());

        Span<byte> bytes = stackalloc byte[512];
        Assert.True(((IUtf8SpanFormattable)value).TryFormat(bytes, out var bytesWritten, format, culture));
        Assert.Equal(expected, Encoding.UTF8.GetString(bytes[..bytesWritten]));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void TryFormat_into_a_short_buffer_returns_false(object value, string? format, CultureInfo culture)
    {
        var expected = ((IFormattable)value).ToString(format, culture);

        Span<char> chars = stackalloc char[expected.Length - 1];
        Assert.False(((ISpanFormattable)value).TryFormat(chars, out _, format, culture));

        Span<byte> bytes = stackalloc byte[Encoding.UTF8.GetByteCount(expected) - 1];
        Assert.False(((IUtf8SpanFormattable)value).TryFormat(bytes, out var bytesWritten, format, culture));
        Assert.Equal(0, bytesWritten);
    }

    [Fact]
    public void Interpolation_uses_the_same_text()
    {
        var money = new Money(-5m);
        var size = FileSize.FromBytes(2048);

        Assert.Equal($"{money.ToString("N2", EnUs)} / {size.ToString(null, EnUs)}",
            string.Create(EnUs, $"{money:N2} / {size}"));
    }
}
