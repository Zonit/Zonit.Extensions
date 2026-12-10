using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Zonit.Extensions.Converters;

namespace Zonit.Extensions;

/// <summary>
/// A percentage, held in percent units: <c>new Percent(23.5m)</c> is 23.5 % and its <see cref="Ratio"/>
/// is 0.235.
/// </summary>
/// <remarks>
/// <para>One type for shares (a VAT rate, a commission, progress: 0–100) and for changes (−3.2 %,
/// +250 %). The constructor accepts any value; a range such as 0–100 is the domain's rule, not this
/// type's.</para>
/// <para>The value is rounded to <see cref="Scale"/> decimal places, half away from zero — the scale of
/// the <c>decimal(18,4)</c> column it is stored in, so it survives a database round trip unchanged — and
/// trailing zeros are dropped, so 23.5, 23.50 and a column's 23.5000 are one value with one text.</para>
/// <para><see cref="Empty"/> (<c>default</c>) means "no value" and is not <see cref="Zero"/>: a 0 % VAT
/// rate is a rate, a missing rate is not. <see cref="Change"/> and <see cref="Share"/> return
/// <see cref="Empty"/> instead of dividing by zero.</para>
/// <para>Formatting follows the culture's percent pattern, but never multiplies by 100 the way the
/// standard <c>"P"</c> format of a <see cref="decimal"/> does — see <see cref="ToString(string?, IFormatProvider?)"/>.</para>
/// </remarks>
[TypeConverter(typeof(PercentTypeConverter))]
[JsonConverter(typeof(PercentJsonConverter))]
public readonly struct Percent : IEquatable<Percent>, IComparable<Percent>, IParsable<Percent>, ISpanParsable<Percent>, ISpanFormattable
{
    /// <summary>
    /// Total digits of the storage column: <c>decimal(18,4)</c>, i.e. up to 14 integer digits. Use with
    /// <see cref="Scale"/> in <c>HasPrecision(Percent.Precision, Percent.Scale)</c>.
    /// </summary>
    public const int Precision = 18;

    /// <summary>
    /// Decimal places kept (of the percent, so 6 of the <see cref="Ratio"/>): 0.0001 %, a hundredth of a
    /// basis point. Values are rounded to it on creation.
    /// </summary>
    public const int Scale = 4;

    /// <summary>Longest text <see cref="TryCreate"/> looks at; a percentage never needs more.</summary>
    private const int MaxInputLength = 64;

    /// <summary>Most decimals a format string may ask for — the most a <see cref="decimal"/> has.</summary>
    private const int MaxFormatDecimals = 28;

    /// <summary>
    /// No value. Equivalent to <c>default(Percent)</c>; not equal to <see cref="Zero"/>.
    /// </summary>
    public static readonly Percent Empty = default;

    /// <summary>
    /// 0 %. Has a value, unlike <see cref="Empty"/>.
    /// </summary>
    public static readonly Percent Zero = new(0m);

    // There is deliberately no conversion from or to decimal: `Percent p = 0.23m` would silently be
    // 0.23 % where the caller meant 23 %, and `amount * (decimal)p` 100 times too much. Callers say
    // which unit they mean: the constructor or FromRatio in, Value or Ratio out.
    private readonly decimal _value;
    private readonly bool _hasValue;

    /// <summary>
    /// Creates a percentage from a value in percent units (<c>23.5m</c> is 23.5 %), rounded to
    /// <see cref="Scale"/> decimal places. Any value is accepted, negative and above 100 included.
    /// </summary>
    /// <param name="value">The percentage, in percent units. For a ratio (0.235) use <see cref="FromRatio"/>.</param>
    public Percent(decimal value)
    {
        _value = Normalize(value);
        _hasValue = true;
    }

    /// <summary>
    /// The percentage in percent units (<c>23.5</c> for 23.5 %), at most <see cref="Scale"/> decimal
    /// places, no trailing zeros. 0 for <see cref="Empty"/> — check <see cref="HasValue"/>.
    /// </summary>
    public decimal Value => _value;

    /// <summary>
    /// True for any created percentage, <see cref="Zero"/> included; false only for <see cref="Empty"/>.
    /// </summary>
    public bool HasValue => _hasValue;

    /// <summary>
    /// The fraction: 23.5 % → 0.235. Exact (a division by 100). 0 for <see cref="Empty"/>.
    /// </summary>
    public decimal Ratio => _value / 100m;

    /// <summary>
    /// Per mille: 23.5 % → 235 ‰. 0 for <see cref="Empty"/>.
    /// </summary>
    public decimal PerMille => StripTrailingZeros(_value * 10m);

    /// <summary>
    /// Basis points: 23.5 % → 2350 bp, 0.25 % → 25 bp. 0 for <see cref="Empty"/>.
    /// </summary>
    public decimal BasisPoints => StripTrailingZeros(_value * 100m);

    // ===== Creation =====

    /// <summary>
    /// Creates a percentage from a value in percent units — same as the constructor.
    /// </summary>
    public static Percent Create(decimal value) => new(value);

    /// <summary>
    /// Creates a percentage from a fraction: <c>0.235m</c> → 23.5 %. Rounded to 6 decimal places of the
    /// ratio (<see cref="Scale"/> of the percentage).
    /// </summary>
    public static Percent FromRatio(decimal ratio) => new(ratio * 100m);

    /// <summary>
    /// Creates a percentage from per mille: <c>5m</c> ‰ → 0.5 %.
    /// </summary>
    public static Percent FromPerMille(decimal perMille) => new(perMille / 10m);

    /// <summary>
    /// Creates a percentage from basis points: <c>25m</c> bp → 0.25 %.
    /// </summary>
    public static Percent FromBasisPoints(decimal basisPoints) => new(basisPoints / 100m);

    /// <summary>
    /// The relative change from <paramref name="from"/> to <paramref name="to"/>: 80 → 100 is +25 %,
    /// 100 → 80 is −20 %. <see cref="Empty"/> when <paramref name="from"/> is 0 — a change from nothing
    /// has no percentage, and it is not 0 % either.
    /// </summary>
    /// <remarks>
    /// The base is <c>|from|</c>, so a rise is positive even from a negative start: −10 → −5 is +50 %.
    /// </remarks>
    public static Percent Change(decimal from, decimal to)
        => from == 0m ? Empty : new((to - from) / Math.Abs(from) * 100m);

    /// <summary>
    /// What part <paramref name="part"/> is of <paramref name="whole"/>: 25 of 200 is 12.5 %.
    /// <see cref="Empty"/> when <paramref name="whole"/> is 0 — a share of nothing has no percentage.
    /// </summary>
    public static Percent Share(decimal part, decimal whole)
        => whole == 0m ? Empty : new(part / whole * 100m);

    // ===== Applying it =====

    /// <summary>
    /// This percentage of <paramref name="amount"/>: 23 % of 100 is 23. Not rounded.
    /// </summary>
    /// <remarks>Pass a <see cref="decimal"/>: an <see cref="int"/> argument is ambiguous between this
    /// overload and <see cref="Of(Price)"/>, because <see cref="Price"/> converts implicitly both ways.</remarks>
    /// <exception cref="InvalidOperationException">This is <see cref="Empty"/>.</exception>
    public decimal Of(decimal amount) => amount * RequiredRatio;

    /// <summary>
    /// <paramref name="amount"/> increased by this percentage: 100 plus 23 % is 123 — gross from net.
    /// A negative percentage decreases it: 100 plus −20 % is 80. Not rounded.
    /// </summary>
    /// <exception cref="InvalidOperationException">This is <see cref="Empty"/>.</exception>
    public decimal AddTo(decimal amount) => amount + amount * RequiredRatio;

    /// <summary>
    /// This percentage of a price, as a <see cref="Price"/>. A <see cref="Price"/> is never negative, so
    /// this throws instead of returning one below zero — a negative percentage of a positive price.
    /// Convert the price to <see cref="Money"/> for a signed result.
    /// </summary>
    /// <exception cref="InvalidOperationException">This is <see cref="Empty"/>, or the result is below zero.</exception>
    public Price Of(Price price) => ToPrice(Of(price.Value), "of", price);

    /// <summary>
    /// A price increased by this percentage, as a <see cref="Price"/>: a discount is a negative
    /// percentage (−20 % of 100 leaves 80). Below −100 % the result would be negative, which a
    /// <see cref="Price"/> cannot hold, so this throws; use <see cref="AddTo(Money)"/> for that.
    /// </summary>
    /// <exception cref="InvalidOperationException">This is <see cref="Empty"/>, or the result is below zero.</exception>
    public Price AddTo(Price price) => ToPrice(AddTo(price.Value), "added to", price);

    /// <summary>
    /// This percentage of an amount of money. Signed: a negative percentage gives a negative amount.
    /// </summary>
    /// <exception cref="InvalidOperationException">This is <see cref="Empty"/>.</exception>
    public Money Of(Money money) => new(Of(money.Value));

    /// <summary>
    /// An amount of money increased by this percentage. Signed: any percentage, any result.
    /// </summary>
    /// <exception cref="InvalidOperationException">This is <see cref="Empty"/>.</exception>
    public Money AddTo(Money money) => new(AddTo(money.Value));

    private decimal RequiredRatio => _hasValue
        ? _value / 100m
        : throw new InvalidOperationException("The percentage is empty: there is no rate to apply. Check HasValue first.");

    private Price ToPrice(decimal result, string operation, Price price)
    {
        if (result < 0m)
        {
            var inv = CultureInfo.InvariantCulture;
            throw new InvalidOperationException(
                $"{_value.ToString(inv)} % {operation} {price.Value.ToString(inv)} is {result.ToString(inv)}, below zero, " +
                "which a Price cannot hold. Use the Money overload for a signed result.");
        }

        return new Price(result);
    }

    // ===== Text =====

    /// <summary>
    /// Parses text such as <c>"23.5"</c>, <c>"23,5 %"</c>, <c>"-3.2%"</c> or <c>"+250 %"</c>. Throws on
    /// invalid input — use <see cref="TryCreate"/> for untrusted text.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is null.</exception>
    /// <exception cref="FormatException"><paramref name="s"/> is not a percentage.</exception>
    public static Percent Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);

        if (TryCreate(s, out var result))
            return result;

        throw new FormatException($"Cannot parse '{(s.Length > MaxInputLength ? s[..MaxInputLength] + "…" : s)}' as Percent.");
    }

    /// <summary>
    /// Tries to parse text in percent units without throwing. Culture-free, like <see cref="Price"/>:
    /// <c>","</c> and <c>"."</c> are both read as the decimal separator, so <c>"23,5"</c> and
    /// <c>"23.5"</c> are the same 23.5 %. Also accepted: surrounding whitespace, a sign, one <c>%</c> at
    /// either end, group separators (<c>"1 234,5 %"</c>) and the Unicode minus sign.
    /// </summary>
    /// <param name="value">The text; <c>"0.235"</c> is 0.235 %, not 23.5 %.</param>
    /// <param name="percent">The percentage, or <see cref="Empty"/>.</param>
    /// <returns>True if <paramref name="value"/> is a percentage.</returns>
    public static bool TryCreate(string? value, out Percent percent)
    {
        if (value is not null && TryParseCore(value, out var parsed))
        {
            percent = new Percent(parsed);
            return true;
        }

        percent = Empty;
        return false;
    }

    /// <summary>
    /// Validates that a string is text <see cref="TryCreate"/> would accept.
    /// </summary>
    public static bool IsValid(string? value) => TryCreate(value, out _);

    /// <inheritdoc cref="TryCreate"/>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Percent result)
        => TryCreate(s, out result);

    /// <inheritdoc cref="Parse(string, IFormatProvider?)"/>
    public static Percent Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (TryParseCore(s, out var value))
            return new Percent(value);

        throw new FormatException("Cannot parse as Percent.");
    }

    /// <inheritdoc cref="TryCreate"/>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Percent result)
    {
        if (TryParseCore(s, out var value))
        {
            result = new Percent(value);
            return true;
        }

        result = Empty;
        return false;
    }

    private static bool TryParseCore(ReadOnlySpan<char> input, out decimal value)
    {
        value = 0m;

        var text = input.Trim();
        if (text.IsEmpty || text.Length > MaxInputLength)
            return false;

        if (text[^1] == '%')
            text = text[..^1].TrimEnd();
        else if (text[0] == '%')
            text = text[1..].TrimStart();

        if (text.IsEmpty)
            return false;

        // What some cultures format with: U+2212 MINUS SIGN (sv-SE, nb-NO, fi-FI) and directional
        // marks around the sign (he-IL, ar, fa). Group and decimal separators are the normalizer's job.
        Span<char> buffer = stackalloc char[MaxInputLength];
        var length = 0;
        foreach (var c in text)
        {
            if (c is '‎' or '‏' or '؜')
                continue;

            buffer[length++] = c == '−' ? '-' : c;
        }

        return NumericInputNormalizer.TryNormalize(new string(buffer[..length]), out var normalized)
            && decimal.TryParse(normalized, NumberStyles.Number, CultureInfo.InvariantCulture, out value);
    }

    private static readonly string[] NumberFormats =
        [.. Enumerable.Range(0, MaxFormatDecimals + 1).Select(static d => "N" + d.ToString(CultureInfo.InvariantCulture))];

    // NumberFormatInfo.PercentPositivePattern / PercentNegativePattern, in the order .NET documents them.
    // 'n' is the number, '%' the percent symbol, '-' the sign, ' ' a no-break space.
    private static readonly string[] PositivePatterns = ["n %", "n%", "%n", "% n"];

    private static readonly string[] NegativePatterns =
        ["-n %", "-n%", "-%n", "%-n", "%n-", "n-%", "n%-", "-% n", "n %-", "% n-", "% -n", "n- %"];

    /// <summary>
    /// Formats with the current culture and the <c>"G"</c> format: <c>"23,5%"</c> in pl-PL,
    /// <c>"23.5%"</c> in en-US, <c>"23,5 %"</c> in de-DE. Empty string for <see cref="Empty"/>.
    /// </summary>
    public override string ToString() => ToString(null, null);

    /// <summary>
    /// Formats with the current culture; see <see cref="ToString(string?, IFormatProvider?)"/> for the formats.
    /// </summary>
    public string ToString(string? format) => ToString(format, null);

    /// <summary>
    /// Formats with the <c>"G"</c> format; see <see cref="ToString(string?, IFormatProvider?)"/>.
    /// </summary>
    public string ToString(IFormatProvider? provider) => ToString(null, provider);

    /// <summary>
    /// Formats the percentage with the culture's percent pattern, percent symbol, signs and separators
    /// (<see cref="NumberFormatInfo.PercentPositivePattern"/>, <see cref="NumberFormatInfo.PercentNegativePattern"/>,
    /// <see cref="NumberFormatInfo.PercentSymbol"/>, <see cref="NumberFormatInfo.NegativeSign"/>). The value is
    /// already in percent units, so it is <b>not</b> multiplied by 100 the way <c>decimal.ToString("P")</c> does.
    /// Where the pattern has a space, it is a no-break space (U+00A0), so the symbol never wraps.
    /// </summary>
    /// <param name="format">
    /// <list type="table">
    ///   <item><term><c>null</c>, <c>""</c>, <c>"G"</c></term><description>The value as stored — up to 4 decimals, no trailing zeros, grouped: <c>"23%"</c>, <c>"12,345.5%"</c> (en-US).</description></item>
    ///   <item><term><c>"P"</c>, <c>"P0"</c>–<c>"P28"</c></term><description>Fixed decimals, rounded half away from zero; plain <c>"P"</c> uses <see cref="NumberFormatInfo.PercentDecimalDigits"/>: <c>"23.50%"</c> for <c>"P2"</c>.</description></item>
    ///   <item><term><c>"S"</c>, <c>"S0"</c>–<c>"S28"</c></term><description>Signed, for changes: like <c>"G"</c> / <c>"Pn"</c>, but a positive value gets <see cref="NumberFormatInfo.PositiveSign"/> where the negative pattern puts the minus: <c>"+3.2%"</c> (en-US). Zero, after rounding, has no sign.</description></item>
    /// </list>
    /// Letters are case-insensitive. A value that rounds to zero never shows a minus sign.
    /// </param>
    /// <param name="formatProvider">Culture or <see cref="NumberFormatInfo"/>; null means the current culture.</param>
    /// <returns>The text; empty string for <see cref="Empty"/>.</returns>
    /// <exception cref="FormatException"><paramref name="format"/> is not one of the above.</exception>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        Span<char> buffer = stackalloc char[128];
        if (TryFormat(buffer, out var written, format, formatProvider))
            return new string(buffer[..written]);

        // Only a NumberFormatInfo with very long symbols or separators gets here.
        for (var size = 512; ; size *= 2)
        {
            var larger = new char[size];
            if (TryFormat(larger, out written, format, formatProvider))
                return new string(larger, 0, written);
        }
    }

    /// <inheritdoc cref="ToString(string?, IFormatProvider?)"/>
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        charsWritten = 0;

        var info = NumberFormatInfo.GetInstance(provider);
        ParseFormat(format, info, out var decimals, out var signed);

        if (!_hasValue)
            return true;

        decimal value;
        if (decimals < 0)
        {
            value = _value;
            decimals = _value.Scale;
        }
        else
        {
            value = Math.Round(_value, decimals, MidpointRounding.AwayFromZero);
        }

        var sign = value.CompareTo(0m);
        var magnitude = Math.Abs(value);

        Span<char> numberBuffer = stackalloc char[128];
        var numberInfo = WithPercentSeparators(info);
        ReadOnlySpan<char> number = magnitude.TryFormat(numberBuffer, out var numberLength, NumberFormats[decimals], numberInfo)
            ? numberBuffer[..numberLength]
            : magnitude.ToString(NumberFormats[decimals], numberInfo);

        var pattern = sign < 0 || (sign > 0 && signed)
            ? NegativePatterns[info.PercentNegativePattern]
            : PositivePatterns[info.PercentPositivePattern];

        var signText = sign < 0 ? info.NegativeSign : info.PositiveSign;

        var written = 0;
        foreach (var token in pattern)
        {
            var fits = token switch
            {
                'n' => TryAppend(destination, ref written, number),
                '%' => TryAppend(destination, ref written, info.PercentSymbol),
                '-' => TryAppend(destination, ref written, signText),
                _ => TryAppend(destination, ref written, " "),
            };

            if (!fits)
                return false;
        }

        charsWritten = written;
        return true;
    }

    private static bool TryAppend(Span<char> destination, ref int written, ReadOnlySpan<char> text)
    {
        if (!text.TryCopyTo(destination[written..]))
            return false;

        written += text.Length;
        return true;
    }

    /// <param name="format">The format string.</param>
    /// <param name="info">The culture's number format.</param>
    /// <param name="decimals">Fixed decimals, or -1 for the value as stored.</param>
    /// <param name="signed">Whether a positive value gets a plus sign.</param>
    private static void ParseFormat(ReadOnlySpan<char> format, NumberFormatInfo info, out int decimals, out bool signed)
    {
        decimals = -1;
        signed = false;

        if (format.IsEmpty)
            return;

        var kind = char.ToUpperInvariant(format[0]);
        var digits = format[1..];
        var precision = -1;

        if (!digits.IsEmpty)
        {
            if (digits.Length > 2
                || !int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out precision)
                || precision > MaxFormatDecimals)
            {
                throw InvalidFormat(format);
            }
        }

        switch (kind)
        {
            case 'G' when precision < 0:
                return;
            case 'P':
                decimals = precision >= 0 ? precision : Math.Min(info.PercentDecimalDigits, MaxFormatDecimals);
                return;
            case 'S':
                decimals = precision;
                signed = true;
                return;
            default:
                throw InvalidFormat(format);
        }
    }

    private static FormatException InvalidFormat(ReadOnlySpan<char> format)
        => new($"Format '{format}' is not supported by Percent. Use G, P, P0–P28, S or S0–S28.");

    /// <summary>
    /// The "N" format writes with the Number separators; a percentage uses the Percent ones. They are the
    /// same in every culture's data, so this only copies for a NumberFormatInfo someone changed.
    /// </summary>
    private static NumberFormatInfo WithPercentSeparators(NumberFormatInfo info)
    {
        if (info.PercentDecimalSeparator == info.NumberDecimalSeparator
            && info.PercentGroupSeparator == info.NumberGroupSeparator)
        {
            return info;
        }

        var copy = (NumberFormatInfo)info.Clone();
        copy.NumberDecimalSeparator = info.PercentDecimalSeparator;
        copy.NumberGroupSeparator = info.PercentGroupSeparator;
        copy.NumberGroupSizes = info.PercentGroupSizes;
        return copy;
    }

    // ===== Equality and ordering =====

    /// <inheritdoc />
    public bool Equals(Percent other) => _hasValue == other._hasValue && _value == other._value;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Percent other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => _hasValue ? _value.GetHashCode() : -1;

    /// <summary>
    /// Orders by value, with <see cref="Empty"/> first (before any negative percentage).
    /// </summary>
    public int CompareTo(Percent other)
        => _hasValue == other._hasValue ? _value.CompareTo(other._value) : _hasValue ? 1 : -1;

    /// <summary>Compares two percentages for equality. <see cref="Empty"/> equals only itself.</summary>
    public static bool operator ==(Percent left, Percent right) => left.Equals(right);

    /// <summary>Compares two percentages for inequality.</summary>
    public static bool operator !=(Percent left, Percent right) => !left.Equals(right);

    /// <summary>Value order; see <see cref="CompareTo"/>.</summary>
    public static bool operator <(Percent left, Percent right) => left.CompareTo(right) < 0;

    /// <summary>Value order; see <see cref="CompareTo"/>.</summary>
    public static bool operator <=(Percent left, Percent right) => left.CompareTo(right) <= 0;

    /// <summary>Value order; see <see cref="CompareTo"/>.</summary>
    public static bool operator >(Percent left, Percent right) => left.CompareTo(right) > 0;

    /// <summary>Value order; see <see cref="CompareTo"/>.</summary>
    public static bool operator >=(Percent left, Percent right) => left.CompareTo(right) >= 0;

    // ===== Arithmetic, in percentage points =====

    /// <summary>
    /// Adds percentage points: 23 % + 2 % is 25 % (not compounded). <see cref="Empty"/> if either side
    /// is empty, like a lifted <c>decimal?</c>.
    /// </summary>
    public static Percent operator +(Percent left, Percent right)
        => left._hasValue && right._hasValue ? new(left._value + right._value) : Empty;

    /// <summary>
    /// Subtracts percentage points: 23 % − 22 % is 1 %. <see cref="Empty"/> if either side is empty.
    /// </summary>
    public static Percent operator -(Percent left, Percent right)
        => left._hasValue && right._hasValue ? new(left._value - right._value) : Empty;

    /// <summary>
    /// Negates: 3.2 % → −3.2 %. <see cref="Empty"/> stays empty.
    /// </summary>
    public static Percent operator -(Percent percent) => percent._hasValue ? new(-percent._value) : Empty;

    // ===== Helpers =====

    private static decimal Normalize(decimal value)
    {
        var rounded = StripTrailingZeros(Math.Round(value, Scale, MidpointRounding.AwayFromZero));
        return rounded == 0m ? 0m : rounded;   // no negative zero
    }

    private static decimal StripTrailingZeros(decimal value)
    {
        while (value.Scale > 0)
        {
            var shorter = decimal.Round(value, value.Scale - 1);
            if (shorter != value)
                break;

            value = shorter;
        }

        return value;
    }
}

/// <summary>
/// Type converter for <see cref="Percent"/> (model binding, Blazor <c>@bind</c>, configuration). Reads
/// through <see cref="Percent.TryCreate"/> — either separator, optional <c>%</c>. Writes the bare number
/// in a form that reads back in any culture (<c>"23,5"</c> where the culture's decimal separator is a
/// comma, <c>"23.5"</c> otherwise), and an empty string for <see cref="Percent.Empty"/>, so an unset
/// field does not come back as 0 %.
/// </summary>
public sealed class PercentTypeConverter : ValueObjectTypeConverter<Percent>
{
    /// <inheritdoc />
    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
    {
        if (destinationType == typeof(string) && value is Percent percent)
        {
            if (!percent.HasValue)
                return string.Empty;

            var text = percent.Value.ToString(CultureInfo.InvariantCulture);
            return (culture ?? CultureInfo.CurrentCulture).NumberFormat.NumberDecimalSeparator == ","
                ? text.Replace('.', ',')
                : text;
        }

        return base.ConvertTo(context, culture, value, destinationType);
    }
}

/// <summary>
/// JSON converter for <see cref="Percent"/>. Writes a number in percent units (<c>23.5</c>), and
/// <c>null</c> for <see cref="Percent.Empty"/>. Reads leniently: a number, or a string
/// <see cref="Percent.TryCreate"/> accepts (<c>"23,5 %"</c>); null, other tokens, out-of-range numbers and
/// unparsable text become <see cref="Percent.Empty"/> instead of throwing.
/// </summary>
public sealed class PercentJsonConverter : JsonConverter<Percent>
{
    // A percentage is at most 64 characters of text; even fully \u-escaped that is 384 bytes.
    private const int MaxEncodedLength = 64 * 6;

    /// <inheritdoc />
    public override Percent Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.Number:
                return reader.TryGetDecimal(out var number) ? new Percent(number) : Percent.Empty;

            case JsonTokenType.String:
            {
                var length = reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
                if (length > MaxEncodedLength)
                    return Percent.Empty;

                // Unescaped text is never longer (in chars) than its encoded form (in bytes).
                Span<char> buffer = stackalloc char[(int)length];
                var written = reader.CopyString(buffer);

                return Percent.TryParse(buffer[..written], null, out var percent) ? percent : Percent.Empty;
            }

            case JsonTokenType.Null:
                return Percent.Empty;

            default:
                reader.Skip();
                return Percent.Empty;
        }
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, Percent value, JsonSerializerOptions options)
    {
        if (value.HasValue)
            writer.WriteNumberValue(value.Value);
        else
            writer.WriteNullValue();
    }
}
