using System.Buffers;
using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;
using Zonit.Extensions.Converters;

namespace Zonit.Extensions;

/// <summary>
/// An IPv4 or IPv6 address, held in one canonical text form (e.g. <c>"10.0.0.1"</c>, <c>"2001:db8::1"</c>).
/// </summary>
/// <remarks>
/// <para>Parsing is deliberately stricter than <see cref="IPAddress.TryParse(string, out IPAddress)"/>:</para>
/// <list type="bullet">
///   <item>IPv4 must be a full dotted quad of decimal octets without leading zeros. <c>"1"</c>,
///   <c>"0x7f.1"</c> and <c>"010.0.0.1"</c> are rejected — <see cref="IPAddress"/> reads the last one as
///   octal (<c>8.0.0.1</c>), a classic allow-list bypass.</item>
///   <item>IPv6 may carry an embedded IPv4 tail and a zone id (<c>"fe80::1%eth0"</c>); the zone is
///   dropped. Brackets and ports (<c>"[::1]:80"</c>, <c>"1.2.3.4:8080"</c>) are rejected.</item>
///   <item>IPv4-mapped IPv6 (<c>"::ffff:10.0.0.1"</c>) is normalized to IPv4, so one client always has
///   one form, whichever socket accepted it.</item>
/// </list>
/// <para>The canonical form is what <see cref="IPAddress.ToString"/> prints for IPv6 (lower-case,
/// longest zero run compressed) and is at most <see cref="MaxLength"/> characters — size a column
/// from that constant.</para>
/// <para>The address bits are kept next to the text, so <see cref="CompareTo"/>, <see cref="IsPrivate"/>,
/// <see cref="IsLoopback"/>, <see cref="Anonymize"/> and <see cref="IsIn(IPNetwork)"/> do not reparse
/// and do not allocate.</para>
/// </remarks>
[TypeConverter(typeof(ValueObjectTypeConverter<IpAddress>))]
[JsonConverter(typeof(IpAddressJsonConverter))]
public readonly struct IpAddress : IEquatable<IpAddress>, IComparable<IpAddress>, IParsable<IpAddress>, ISpanParsable<IpAddress>
{
    /// <summary>
    /// Longest canonical text form (an IPv6 address with an embedded IPv4 tail). The right
    /// <c>varchar</c> length for a column.
    /// </summary>
    public const int MaxLength = 45;

    /// <summary>Longest accepted input before trimming the zone: 45 characters of address plus a zone id.</summary>
    private const int MaxInputLength = 64;

    /// <summary>
    /// Empty address. Equivalent to <c>default(IpAddress)</c>.
    /// </summary>
    public static readonly IpAddress Empty = default;

    /// <summary>The <c>::ffff:0:0/96</c> prefix, in the low half: how an IPv4 address is held internally.</summary>
    private const ulong MappedPrefix = 0x0000_FFFF_0000_0000UL;

    private static readonly SearchValues<char> AddressCharacters = SearchValues.Create("0123456789abcdefABCDEF:.");

    // RFC 6874 "unreserved" — every zone id in practice (interface names, numeric indexes).
    private static readonly SearchValues<char> ZoneCharacters =
        SearchValues.Create("0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ-._~");

    private readonly string? _value;

    // The 128 address bits, big-endian halves. IPv4 is stored as its IPv4-mapped IPv6 form; that is
    // unambiguous because mapped input is normalized to IPv4 and so never reaches the IPv6 branch.
    private readonly ulong _high;
    private readonly ulong _low;

    /// <summary>
    /// Parses <paramref name="value"/>.
    /// </summary>
    /// <param name="value">An IPv4 or IPv6 address; surrounding whitespace is ignored.</param>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="value"/> is blank or not an IPv4 or IPv6 address.</exception>
    public IpAddress(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);

        if (!TryParseCore(value, value, out var parsed))
            throw new ArgumentException($"'{value}' is not a valid IPv4 or IPv6 address.", nameof(value));

        this = parsed;
    }

    /// <summary>
    /// Wraps an existing <see cref="IPAddress"/>, normalized exactly like parsed text: IPv4-mapped
    /// IPv6 becomes IPv4 and the scope id is dropped.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="address"/> is null.</exception>
    public IpAddress(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        this = FromSystemAddress(address);
    }

    private IpAddress(string value, ulong high, ulong low)
    {
        _value = value;
        _high = high;
        _low = low;
    }

    /// <summary>
    /// Canonical text form. Empty string for <see cref="Empty"/>, never null.
    /// </summary>
    public string Value => _value ?? string.Empty;

    /// <summary>
    /// True for any parsed address; false only for <see cref="Empty"/>.
    /// </summary>
    public bool HasValue => _value is not null;

    /// <summary>
    /// True for an IPv4 address, including one that arrived as IPv4-mapped IPv6.
    /// </summary>
    public bool IsIPv4 => HasValue && IsIPv4Bits;

    /// <summary>
    /// True for an IPv6 address (never for IPv4-mapped IPv6, which <see cref="IsIPv4"/> reports).
    /// </summary>
    public bool IsIPv6 => HasValue && !IsIPv4Bits;

    /// <summary>
    /// True for loopback: IPv4 <c>127.0.0.0/8</c> or IPv6 <c>::1</c>.
    /// </summary>
    public bool IsLoopback => HasValue && (IsIPv4Bits ? (V4 >> 24) == 127 : _high == 0 && _low == 1);

    /// <summary>
    /// True for an address that is not routable on the public internet because it is private or
    /// link-local. Exactly these ranges count:
    /// <list type="bullet">
    ///   <item>IPv4 private (RFC 1918): <c>10.0.0.0/8</c>, <c>172.16.0.0/12</c>, <c>192.168.0.0/16</c></item>
    ///   <item>IPv4 link-local (RFC 3927): <c>169.254.0.0/16</c></item>
    ///   <item>IPv6 unique local (RFC 4193): <c>fc00::/7</c></item>
    ///   <item>IPv6 link-local (RFC 4291): <c>fe80::/10</c></item>
    /// </list>
    /// </summary>
    /// <remarks>
    /// Loopback is reported by <see cref="IsLoopback"/>, not here. Also not counted: carrier-grade NAT
    /// <c>100.64.0.0/10</c>, the unspecified addresses <c>0.0.0.0</c>/<c>::</c>, documentation and
    /// benchmark ranges, multicast, and the deprecated site-local <c>fec0::/10</c>. Test those with
    /// <see cref="IsIn(IPNetwork)"/> when your policy needs them.
    /// </remarks>
    public bool IsPrivate
    {
        get
        {
            if (!HasValue)
                return false;

            if (IsIPv4Bits)
            {
                var v4 = V4;
                return (v4 >> 24) == 10            // 10.0.0.0/8
                    || (v4 >> 20) == 0xAC1         // 172.16.0.0/12
                    || (v4 >> 16) == 0xC0A8        // 192.168.0.0/16
                    || (v4 >> 16) == 0xA9FE;       // 169.254.0.0/16
            }

            return (_high >> 57) == 0x7E           // fc00::/7
                || (_high >> 54) == 0x3FA;         // fe80::/10
        }
    }

    private bool IsIPv4Bits => _high == 0 && (_low & 0xFFFF_FFFF_0000_0000UL) == MappedPrefix;

    private uint V4 => (uint)_low;

    /// <summary>
    /// Returns the address with its host part zeroed, for logging or analytics where the network is
    /// enough: IPv4 keeps its first 24 bits (<c>203.0.113.77</c> → <c>203.0.113.0</c>), IPv6 its first
    /// 48 (<c>2001:db8:abcd:12::1</c> → <c>2001:db8:abcd::</c>). <see cref="Empty"/> stays empty.
    /// </summary>
    /// <remarks>
    /// The /24 and /48 cut is the common analytics convention (it is what Google Analytics applied). It
    /// reduces precision; on its own it does not make the value anonymous in the GDPR sense.
    /// </remarks>
    public IpAddress Anonymize()
    {
        if (!HasValue)
            return Empty;

        var (high, low) = IsIPv4Bits
            ? (0UL, _low & 0xFFFF_FFFF_FFFF_FF00UL)
            : (_high & 0xFFFF_FFFF_FFFF_0000UL, 0UL);

        return high == _high && low == _low ? this : FromBits(high, low);
    }

    /// <summary>
    /// Whether this address lies inside <paramref name="network"/>, e.g.
    /// <c>ip.IsIn(IPNetwork.Parse("10.0.0.0/8"))</c>. Never allocates.
    /// </summary>
    /// <remarks>
    /// The address families must match, as in <see cref="IPNetwork.Contains(IPAddress)"/>: an IPv4
    /// address is only ever inside an IPv4 network. Because IPv4-mapped input is normalized to IPv4,
    /// write rules for IPv4 clients as IPv4 CIDRs — they also match clients that reached a dual-stack
    /// socket as <c>::ffff:a.b.c.d</c>. <see cref="Empty"/> is inside no network.
    /// </remarks>
    public bool IsIn(IPNetwork network)
    {
        if (!HasValue)
            return false;

        Span<byte> bytes = stackalloc byte[16];
        if (!network.BaseAddress.TryWriteBytes(bytes, out var written))
            return false;

        var prefix = network.PrefixLength;

        if (written == 4)
        {
            if (!IsIPv4Bits)
                return false;

            var mask = prefix == 0 ? 0u : uint.MaxValue << (32 - prefix);
            return ((V4 ^ BinaryPrimitives.ReadUInt32BigEndian(bytes)) & mask) == 0;
        }

        if (IsIPv4Bits)
            return false;

        var self = new UInt128(_high, _low);
        var net = new UInt128(BinaryPrimitives.ReadUInt64BigEndian(bytes), BinaryPrimitives.ReadUInt64BigEndian(bytes[8..]));
        var mask128 = prefix == 0 ? UInt128.Zero : UInt128.MaxValue << (128 - prefix);
        return ((self ^ net) & mask128) == UInt128.Zero;
    }

    /// <summary>
    /// Whether this address lies inside any of <paramref name="networks"/>, e.g.
    /// <c>ip.IsInAny(trustedProxies)</c> or <c>ip.IsInAny(netA, netB)</c>. Same rules as <see cref="IsIn(IPNetwork)"/>;
    /// false for an empty list.
    /// </summary>
    public bool IsInAny(params ReadOnlySpan<IPNetwork> networks)
    {
        foreach (var network in networks)
        {
            if (IsIn(network))
                return true;
        }

        return false;
    }

    /// <summary>
    /// The address as a new <see cref="IPAddress"/> (a fresh instance per call, without a scope id);
    /// null for <see cref="Empty"/>.
    /// </summary>
    public IPAddress? ToIPAddress()
    {
        if (!HasValue)
            return null;

        Span<byte> bytes = stackalloc byte[16];
        if (IsIPv4Bits)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes, V4);
            return new IPAddress(bytes[..4]);
        }

        BinaryPrimitives.WriteUInt64BigEndian(bytes, _high);
        BinaryPrimitives.WriteUInt64BigEndian(bytes[8..], _low);
        return new IPAddress(bytes);
    }

    // ===== Creation =====

    /// <summary>
    /// Parses <paramref name="value"/>. Throws on invalid input — use <see cref="TryCreate"/> for
    /// untrusted text.
    /// </summary>
    public static IpAddress Create(string value) => new(value);

    /// <summary>
    /// Reads a value a persistence layer stored — an EF Core value converter, a repository mapping a
    /// column. Never throws: text that no longer passes the current rules reads as <see cref="Empty"/>
    /// instead of failing the whole query.
    /// </summary>
    /// <remarks>Use it only for reading what was stored, never for user input.</remarks>
    public static IpAddress FromStorage(string? value) => TryCreate(value, out var stored) ? stored : Empty;

    /// <summary>
    /// Tries to parse <paramref name="value"/> without throwing.
    /// </summary>
    /// <param name="value">An IPv4 or IPv6 address; surrounding whitespace is ignored.</param>
    /// <param name="address">The parsed address, or <see cref="Empty"/>.</param>
    /// <returns>True if <paramref name="value"/> is a valid address.</returns>
    public static bool TryCreate(string? value, out IpAddress address)
    {
        if (value is null)
        {
            address = Empty;
            return false;
        }

        return TryParseCore(value, value, out address);
    }

    /// <summary>
    /// Validates that a string is an address <see cref="TryCreate"/> would accept.
    /// </summary>
    public static bool IsValid(string? value) => TryCreate(value, out _);

    /// <summary>
    /// Null-tolerant wrapper over <see cref="IpAddress(IPAddress)"/>: null becomes <see cref="Empty"/>.
    /// Convenient for <c>HttpContext.Connection.RemoteIpAddress</c>.
    /// </summary>
    public static IpAddress FromIPAddress(IPAddress? address) => address is null ? Empty : FromSystemAddress(address);

    /// <inheritdoc />
    public static IpAddress Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);

        if (TryParseCore(s, s, out var result))
            return result;

        throw new FormatException($"Cannot parse '{s}' as IpAddress.");
    }

    /// <inheritdoc />
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out IpAddress result)
        => TryCreate(s, out result);

    /// <inheritdoc />
    public static IpAddress Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (TryParseCore(s, source: null, out var result))
            return result;

        throw new FormatException("Cannot parse as IpAddress.");
    }

    /// <inheritdoc />
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out IpAddress result)
        => TryParseCore(s, source: null, out result);

    // ===== Equality and ordering =====

    /// <inheritdoc />
    public bool Equals(IpAddress other)
        => _high == other._high && _low == other._low && HasValue == other.HasValue;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is IpAddress other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HasValue ? HashCode.Combine(_high, _low) : 0;

    /// <summary>
    /// Orders by address value, not by text: <see cref="Empty"/> first, then every IPv4 address in
    /// numeric order, then every IPv6 address in numeric order. <c>9.0.0.1</c> sorts before
    /// <c>10.0.0.1</c>, and <c>10.0.0.1</c> before <c>::1</c>.
    /// </summary>
    public int CompareTo(IpAddress other)
    {
        var family = Rank.CompareTo(other.Rank);
        if (family != 0)
            return family;

        var high = _high.CompareTo(other._high);
        return high != 0 ? high : _low.CompareTo(other._low);
    }

    private int Rank => !HasValue ? 0 : IsIPv4Bits ? 1 : 2;

    /// <summary>Compares two addresses for equality.</summary>
    public static bool operator ==(IpAddress left, IpAddress right) => left.Equals(right);

    /// <summary>Compares two addresses for inequality.</summary>
    public static bool operator !=(IpAddress left, IpAddress right) => !left.Equals(right);

    /// <summary>Address order; see <see cref="CompareTo"/>.</summary>
    public static bool operator <(IpAddress left, IpAddress right) => left.CompareTo(right) < 0;

    /// <summary>Address order; see <see cref="CompareTo"/>.</summary>
    public static bool operator <=(IpAddress left, IpAddress right) => left.CompareTo(right) <= 0;

    /// <summary>Address order; see <see cref="CompareTo"/>.</summary>
    public static bool operator >(IpAddress left, IpAddress right) => left.CompareTo(right) > 0;

    /// <summary>Address order; see <see cref="CompareTo"/>.</summary>
    public static bool operator >=(IpAddress left, IpAddress right) => left.CompareTo(right) >= 0;

    // ===== Conversions =====

    /// <summary>
    /// Converts to the canonical text (<see cref="Value"/>).
    /// </summary>
    public static implicit operator string(IpAddress address) => address.Value;

    /// <summary>
    /// Converts text to an address. Returns <see cref="Empty"/> for null, blank or invalid input — no
    /// exception, like <see cref="Currency"/> and <see cref="Culture"/>.
    /// </summary>
    public static implicit operator IpAddress(string? value) => TryCreate(value, out var address) ? address : Empty;

    /// <summary>
    /// Wraps an <see cref="IPAddress"/> (see <see cref="FromIPAddress"/>); null becomes <see cref="Empty"/>.
    /// </summary>
    public static implicit operator IpAddress(IPAddress? address) => FromIPAddress(address);

    /// <summary>
    /// Converts to a new <see cref="IPAddress"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The address is <see cref="Empty"/>.</exception>
    public static explicit operator IPAddress(IpAddress address)
        => address.ToIPAddress() ?? throw new InvalidOperationException("Cannot convert an empty IpAddress to IPAddress.");

    /// <inheritdoc />
    public override string ToString() => Value;

    // ===== Parsing and formatting =====

    /// <param name="input">The text to parse.</param>
    /// <param name="source">The string <paramref name="input"/> spans, when there is one — reused as
    /// <see cref="Value"/> when it already is the canonical form, so the common path allocates nothing.</param>
    /// <param name="result">The parsed address, or <see cref="Empty"/>.</param>
    private static bool TryParseCore(ReadOnlySpan<char> input, string? source, out IpAddress result)
    {
        result = Empty;

        var text = input.Trim();
        if (text.IsEmpty || text.Length > MaxInputLength)
            return false;

        // Reusable only when nothing was trimmed off and the canonical text equals the input.
        var whole = source is not null && text.Length == source.Length ? source : null;

        return text.Contains(':')
            ? TryParseIPv6(text, whole, out result)
            : TryParseIPv4(text, whole, out result);
    }

    /// <summary>
    /// Exactly four decimal octets, 0–255, no leading zeros. Parsed by hand because
    /// <see cref="IPAddress.TryParse(ReadOnlySpan{char}, out IPAddress)"/> also accepts "1", "0x7f.1"
    /// and octal "010".
    /// </summary>
    private static bool TryParseIPv4(ReadOnlySpan<char> text, string? whole, out IpAddress result)
    {
        result = Empty;

        uint address = 0;
        var octets = 0;
        var i = 0;

        while (true)
        {
            var start = i;
            var octet = 0;

            while (i < text.Length && char.IsAsciiDigit(text[i]))
            {
                if (i - start == 3)
                    return false;

                octet = octet * 10 + (text[i] - '0');
                i++;
            }

            var length = i - start;
            if (length == 0 || octet > 255 || (length > 1 && text[start] == '0'))
                return false;

            address = (address << 8) | (uint)octet;
            octets++;

            if (i == text.Length)
                break;

            if (text[i] != '.' || octets == 4)
                return false;

            i++;
        }

        if (octets != 4)
            return false;

        // Decimal without leading zeros is already canonical.
        result = new IpAddress(whole ?? new string(text), 0, MappedPrefix | address);
        return true;
    }

    private static bool TryParseIPv6(ReadOnlySpan<char> text, string? whole, out IpAddress result)
    {
        result = Empty;

        var address = text;
        var zone = address.IndexOf('%');
        if (zone >= 0)
        {
            var id = address[(zone + 1)..];
            if (id.IsEmpty || id.ContainsAnyExcept(ZoneCharacters))
                return false;

            address = address[..zone];
            whole = null;
        }

        // Rejects brackets, ports and anything else IPAddress would quietly strip.
        if (address.Length > MaxLength || address.ContainsAnyExcept(AddressCharacters))
            return false;

        if (!IPAddress.TryParse(address, out var parsed) || parsed.AddressFamily != AddressFamily.InterNetworkV6)
            return false;

        Span<byte> bytes = stackalloc byte[16];
        if (!parsed.TryWriteBytes(bytes, out _))
            return false;

        var high = BinaryPrimitives.ReadUInt64BigEndian(bytes);
        var low = BinaryPrimitives.ReadUInt64BigEndian(bytes[8..]);

        Span<char> buffer = stackalloc char[MaxLength];
        if (!TryFormat(high, low, parsed, buffer, out var written))
            return false;

        var canonical = buffer[..written];
        var value = whole is not null && canonical.SequenceEqual(address) ? whole : new string(canonical);

        result = new IpAddress(value, high, low);
        return true;
    }

    private static IpAddress FromSystemAddress(IPAddress address)
    {
        Span<byte> bytes = stackalloc byte[16];
        if (!address.TryWriteBytes(bytes, out var written))
            throw new ArgumentException("Unsupported address.", nameof(address));

        // The scope id is not part of the address bytes, so it is dropped here.
        return written == 4
            ? FromBits(0, MappedPrefix | BinaryPrimitives.ReadUInt32BigEndian(bytes))
            : FromBits(BinaryPrimitives.ReadUInt64BigEndian(bytes), BinaryPrimitives.ReadUInt64BigEndian(bytes[8..]));
    }

    private static IpAddress FromBits(ulong high, ulong low)
    {
        Span<char> buffer = stackalloc char[MaxLength];
        if (!TryFormat(high, low, parsed: null, buffer, out var written))
            throw new InvalidOperationException("Address does not fit its canonical length.");

        return new IpAddress(new string(buffer[..written]), high, low);
    }

    /// <summary>Canonical text of the 128 bits: dotted quad for IPv4(-mapped), IPAddress's form for IPv6.</summary>
    private static bool TryFormat(ulong high, ulong low, IPAddress? parsed, Span<char> destination, out int written)
    {
        if (high == 0 && (low & 0xFFFF_FFFF_0000_0000UL) == MappedPrefix)
            return TryFormatIPv4((uint)low, destination, out written);

        if (parsed is null)
        {
            Span<byte> bytes = stackalloc byte[16];
            BinaryPrimitives.WriteUInt64BigEndian(bytes, high);
            BinaryPrimitives.WriteUInt64BigEndian(bytes[8..], low);
            parsed = new IPAddress(bytes);
        }

        return parsed.TryFormat(destination, out written);
    }

    private static bool TryFormatIPv4(uint address, Span<char> destination, out int written)
    {
        written = 0;
        for (var shift = 24; shift >= 0; shift -= 8)
        {
            if (shift != 24)
            {
                if (written == destination.Length)
                    return false;

                destination[written++] = '.';
            }

            if (!((byte)(address >> shift)).TryFormat(destination[written..], out var digits, provider: CultureInfo.InvariantCulture))
                return false;

            written += digits;
        }

        return true;
    }
}

/// <summary>
/// JSON converter for <see cref="IpAddress"/>. Writes the canonical text; reads leniently — null,
/// non-string tokens and unparsable text become <see cref="IpAddress.Empty"/> instead of throwing.
/// </summary>
public sealed class IpAddressJsonConverter : JsonConverter<IpAddress>
{
    // An address is at most 64 characters of input; even fully \u-escaped that is 384 bytes.
    private const int MaxEncodedLength = 64 * 6;

    /// <inheritdoc />
    public override IpAddress Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        // One policy for every value object: null and blank text are Empty, anything else that is
        // not a valid value is a JsonException (a 400), never a silent Empty.
        if (reader.TokenType == JsonTokenType.Null)
            return IpAddress.Empty;
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException($"Cannot read IpAddress from a JSON {reader.TokenType}; expected a string.");

        var length = reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
        if (length > MaxEncodedLength)
            throw new JsonException("Invalid IpAddress: the text is too long.");

        // Unescaped text is never longer (in chars) than its encoded form (in bytes).
        Span<char> buffer = stackalloc char[(int)length];
        var written = reader.CopyString(buffer);
        var text = buffer[..written];
        if (text.IsWhiteSpace())
            return IpAddress.Empty;

        return IpAddress.TryParse(text, null, out var address) ? address : throw new JsonException("Invalid IpAddress.");
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, IpAddress value, JsonSerializerOptions options)
        => writer.WriteStringValue(value.Value);
}
