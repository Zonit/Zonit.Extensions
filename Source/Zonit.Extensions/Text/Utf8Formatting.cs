using System.Buffers;
using System.Text;
using System.Text.Unicode;

namespace Zonit.Extensions.Text;

/// <summary>
/// UTF-8 formatting for value objects whose text form is built as UTF-16: format into a char buffer,
/// then transcode, so the char and the byte form never disagree.
/// </summary>
internal static class Utf8Formatting
{
    private const int StackLimit = 128;

    /// <summary>
    /// <see cref="IUtf8SpanFormattable.TryFormat"/> through <see cref="ISpanFormattable.TryFormat"/>.
    /// Returns <see langword="false"/>, with nothing written, when <paramref name="utf8Destination"/> is too small.
    /// </summary>
    public static bool TryFormat<T>(in T value, Span<byte> utf8Destination, out int bytesWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
        where T : ISpanFormattable
    {
        Span<char> stack = stackalloc char[StackLimit];
        if (value.TryFormat(stack, out var charsWritten, format, provider))
            return Transcode(stack[..charsWritten], utf8Destination, out bytesWritten);

        for (var size = StackLimit * 4; ; size *= 2)
        {
            var rented = ArrayPool<char>.Shared.Rent(size);
            try
            {
                if (value.TryFormat(rented, out charsWritten, format, provider))
                    return Transcode(rented.AsSpan(0, charsWritten), utf8Destination, out bytesWritten);
            }
            finally
            {
                ArrayPool<char>.Shared.Return(rented);
            }
        }
    }

    /// <summary>
    /// <see cref="ISpanFormattable.TryFormat"/> of a value whose text is already a string: copy it, or
    /// return <see langword="false"/> with nothing written when it does not fit.
    /// </summary>
    public static bool TryCopy(string text, Span<char> destination, out int charsWritten)
    {
        if (text.TryCopyTo(destination))
        {
            charsWritten = text.Length;
            return true;
        }

        charsWritten = 0;
        return false;
    }

    /// <summary>
    /// The string form of <paramref name="value"/> through its <see cref="ISpanFormattable.TryFormat"/>.
    /// </summary>
    public static string ToString<T>(in T value, ReadOnlySpan<char> format, IFormatProvider? provider)
        where T : ISpanFormattable
    {
        Span<char> stack = stackalloc char[StackLimit];
        if (value.TryFormat(stack, out var charsWritten, format, provider))
            return new string(stack[..charsWritten]);

        // Only a NumberFormatInfo with very long symbols or separators gets here.
        for (var size = StackLimit * 4; ; size *= 2)
        {
            var larger = new char[size];
            if (value.TryFormat(larger, out charsWritten, format, provider))
                return new string(larger, 0, charsWritten);
        }
    }

    private static bool Transcode(ReadOnlySpan<char> text, Span<byte> utf8Destination, out int bytesWritten)
    {
        if (Utf8.FromUtf16(text, utf8Destination, out _, out bytesWritten) == OperationStatus.Done)
            return true;

        bytesWritten = 0;
        return false;
    }
}
