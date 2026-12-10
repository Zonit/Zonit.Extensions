using System.ComponentModel;
using System.Net;
using System.Text.Json;

namespace Zonit.Extensions.Tests.ValueObjects;

public class IpAddressTests
{
    // ===== Parsing =====

    [Theory]
    [InlineData("10.0.0.1", "10.0.0.1")]
    [InlineData(" 192.168.1.20 ", "192.168.1.20")]
    [InlineData("0.0.0.0", "0.0.0.0")]
    [InlineData("255.255.255.255", "255.255.255.255")]
    [InlineData("2001:0db8:0000:0000:0000:0000:0000:0001", "2001:db8::1")]
    [InlineData("2001:DB8::1", "2001:db8::1")]
    [InlineData("::1", "::1")]
    [InlineData("::", "::")]
    [InlineData("::ffff:10.0.0.1", "10.0.0.1")]
    [InlineData("::FFFF:0A00:0001", "10.0.0.1")]
    [InlineData("fe80::1%12", "fe80::1")]
    [InlineData("fe80::1%eth0", "fe80::1")]
    [InlineData("\tfe80::abcd%en0\n", "fe80::abcd")]
    [InlineData("64:ff9b::192.0.2.33", "64:ff9b::c000:221")]
    public void TryCreate_accepts_and_normalizes(string input, string expected)
    {
        Assert.True(IpAddress.TryCreate(input, out var ip));
        Assert.True(ip.HasValue);
        Assert.Equal(expected, ip.Value);
        Assert.Equal(expected, ip.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("1")]
    [InlineData("1.2")]
    [InlineData("1.2.3")]
    [InlineData("1.2.3.")]
    [InlineData("1..2.3")]
    [InlineData(".1.2.3")]
    [InlineData("0x7f.0.0.1")]
    [InlineData("010.0.0.1")]        // IPAddress reads this as octal 8.0.0.1
    [InlineData("1.2.3.04")]
    [InlineData("0127.0.0.1")]
    [InlineData("256.1.1.1")]
    [InlineData("1.2.3.4.5")]
    [InlineData("1.2.3.4:8080")]
    [InlineData("[::1]")]
    [InlineData("[::1]:80")]          // IPAddress strips brackets and port; we do not
    [InlineData("1.2.3.4%1")]
    [InlineData("fe80::1%")]
    [InlineData("fe80::1%eth 0")]
    [InlineData("localhost")]
    [InlineData("::g")]
    [InlineData("1:2:3:4:5:6:7:8:9")]
    [InlineData("::ffff:010.0.0.1")]
    [InlineData("10.0.0.1, 10.0.0.2")]
    [InlineData("１.２.３.４")]        // full-width digits
    public void TryCreate_rejects_invalid_input(string? input)
    {
        Assert.False(IpAddress.TryCreate(input, out var ip));
        Assert.Equal(IpAddress.Empty, ip);
        Assert.False(ip.HasValue);
        Assert.False(IpAddress.IsValid(input));
    }

    [Fact]
    public void Overlong_input_is_rejected_before_parsing()
    {
        Assert.False(IpAddress.TryCreate("fe80::1%" + new string('a', 64), out _));
        Assert.False(IpAddress.TryCreate(new string('1', 1000), out _));
    }

    [Fact]
    public void Constructor_throws_on_invalid_input()
    {
        Assert.Throws<ArgumentException>(() => new IpAddress("1"));
        Assert.Throws<ArgumentException>(() => new IpAddress("   "));
        Assert.Throws<ArgumentNullException>(() => new IpAddress((string)null!));
        Assert.Throws<ArgumentNullException>(() => new IpAddress((IPAddress)null!));
    }

    [Fact]
    public void Default_is_Empty()
    {
        IpAddress ip = default;

        Assert.Equal(IpAddress.Empty, ip);
        Assert.False(ip.HasValue);
        Assert.Equal(string.Empty, ip.Value);
        Assert.Null(ip.ToIPAddress());
        Assert.False(ip.IsIPv4);
        Assert.False(ip.IsIPv6);
        Assert.False(ip.IsLoopback);
        Assert.False(ip.IsPrivate);
        Assert.Equal(IpAddress.Empty, ip.Anonymize());
    }

    [Fact]
    public void Empty_is_not_the_unspecified_IPv6_address()
    {
        var unspecified = new IpAddress("::");

        Assert.NotEqual(IpAddress.Empty, unspecified);
        Assert.True(unspecified.HasValue);
        Assert.True(IpAddress.Empty < unspecified);
    }

    // ===== Canonical form and System.Net interop =====

    [Fact]
    public void IPv4_and_mapped_IPv6_are_the_same_address()
    {
        Assert.Equal(new IpAddress("10.0.0.1"), new IpAddress("::ffff:10.0.0.1"));
        Assert.Equal("10.0.0.1", new IpAddress(IPAddress.Parse("10.0.0.1").MapToIPv6()).Value);
        Assert.True(new IpAddress("::ffff:10.0.0.1").IsIPv4);
    }

    [Fact]
    public void Wrapping_an_IPAddress_drops_the_scope_id()
    {
        var scoped = IPAddress.Parse("fe80::1%12");
        Assert.Equal(12L, scoped.ScopeId);

        var ip = new IpAddress(scoped);

        Assert.Equal("fe80::1", ip.Value);
        Assert.Equal(0L, ip.ToIPAddress()!.ScopeId);
    }

    [Fact]
    public void FromIPAddress_and_conversions()
    {
        Assert.Equal(IpAddress.Empty, IpAddress.FromIPAddress(null));
        Assert.Equal("127.0.0.1", IpAddress.FromIPAddress(IPAddress.Loopback).Value);

        IpAddress fromSystem = IPAddress.IPv6Loopback;
        Assert.Equal("::1", fromSystem.Value);

        Assert.Equal(IPAddress.Parse("10.0.0.1"), (IPAddress)new IpAddress("10.0.0.1"));
        Assert.Throws<InvalidOperationException>(() => (IPAddress)IpAddress.Empty);
    }

    [Fact]
    public void ToIPAddress_round_trips_and_returns_a_fresh_instance()
    {
        var ip = new IpAddress("2001:db8::1");

        var a = ip.ToIPAddress();
        var b = ip.ToIPAddress();

        Assert.Equal(IPAddress.Parse("2001:db8::1"), a);
        Assert.NotSame(a, b);
        Assert.Equal(System.Net.Sockets.AddressFamily.InterNetwork, new IpAddress("1.2.3.4").ToIPAddress()!.AddressFamily);
    }

    [Fact]
    public void String_conversions_are_lenient_like_Currency()
    {
        IpAddress valid = "10.0.0.1";
        IpAddress invalid = "not an ip";
        IpAddress blank = (string?)null;
        string text = new IpAddress("::1");

        Assert.Equal("10.0.0.1", valid.Value);
        Assert.Equal(IpAddress.Empty, invalid);
        Assert.Equal(IpAddress.Empty, blank);
        Assert.Equal("::1", text);
    }

    [Fact]
    public void Family_flags()
    {
        Assert.True(new IpAddress("10.0.0.1").IsIPv4);
        Assert.False(new IpAddress("10.0.0.1").IsIPv6);
        Assert.True(new IpAddress("2001:db8::1").IsIPv6);
        Assert.False(new IpAddress("2001:db8::1").IsIPv4);
        Assert.True(new IpAddress("::1.2.3.4").IsIPv6);   // IPv4-compatible (deprecated) is not IPv4-mapped
    }

    [Theory]
    [InlineData("1111:2222:3333:4444:5555:6666:255.255.255.255")]
    [InlineData("ffff:ffff:ffff:ffff:0:5efe:255.255.255.255")]
    [InlineData("ffff:ffff:ffff:ffff:ffff:ffff:ffff:ffff")]
    public void Longest_canonical_forms_fit_MaxLength(string input)
    {
        var ip = new IpAddress(input);

        Assert.True(ip.Value.Length <= IpAddress.MaxLength, ip.Value);
    }

    [Fact]
    public void Canonical_input_reuses_the_string_instance()
    {
        var v4 = "203.0.113.7";
        var v6 = "2001:db8::1";

        Assert.Same(v4, new IpAddress(v4).Value);
        Assert.Same(v6, new IpAddress(v6).Value);
    }

    // ===== Ordering =====

    [Fact]
    public void CompareTo_orders_by_address_with_IPv4_before_IPv6()
    {
        IpAddress[] sorted =
        [
            IpAddress.Empty,
            new("0.0.0.0"),
            new("9.0.0.1"),
            new("10.0.0.1"),
            new("10.0.0.2"),
            new("192.168.0.1"),
            new("255.255.255.255"),
            new("::"),
            new("::1"),
            new("2001:db8::1"),
            new("2001:db8::2"),
            new("fe80::1"),
        ];

        var shuffled = sorted.ToArray();
        Array.Reverse(shuffled);
        Array.Sort(shuffled);

        Assert.Equal(sorted, shuffled);
        Assert.True(new IpAddress("9.0.0.1") < new IpAddress("10.0.0.1"));   // string order says otherwise
        Assert.True(new IpAddress("255.255.255.255") < new IpAddress("::"));
        Assert.True(new IpAddress("::1") >= new IpAddress("::1"));
        Assert.Equal(0, new IpAddress("::ffff:1.2.3.4").CompareTo(new IpAddress("1.2.3.4")));
    }

    // ===== Classification =====

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("127.255.255.254", true)]
    [InlineData("::1", true)]
    [InlineData("::ffff:127.0.0.1", true)]
    [InlineData("128.0.0.1", false)]
    [InlineData("126.255.255.255", false)]
    [InlineData("::", false)]
    [InlineData("::2", false)]
    [InlineData("10.0.0.1", false)]
    public void IsLoopback(string input, bool expected)
        => Assert.Equal(expected, new IpAddress(input).IsLoopback);

    [Theory]
    [InlineData("10.0.0.0", true)]
    [InlineData("10.255.255.255", true)]
    [InlineData("172.16.0.0", true)]
    [InlineData("172.31.255.255", true)]
    [InlineData("192.168.0.1", true)]
    [InlineData("192.168.255.255", true)]
    [InlineData("169.254.1.1", true)]
    [InlineData("::ffff:192.168.1.1", true)]
    [InlineData("fc00::1", true)]
    [InlineData("fd12:3456:789a::1", true)]
    [InlineData("fe80::1", true)]
    [InlineData("febf:ffff::1", true)]
    [InlineData("9.255.255.255", false)]
    [InlineData("11.0.0.0", false)]
    [InlineData("172.15.255.255", false)]
    [InlineData("172.32.0.0", false)]
    [InlineData("192.167.255.255", false)]
    [InlineData("192.169.0.0", false)]
    [InlineData("169.253.255.255", false)]
    [InlineData("100.64.0.1", false)]     // carrier-grade NAT is not counted
    [InlineData("127.0.0.1", false)]      // loopback is IsLoopback
    [InlineData("0.0.0.0", false)]
    [InlineData("8.8.8.8", false)]
    [InlineData("fbff::1", false)]
    [InlineData("fe00::1", false)]
    [InlineData("fec0::1", false)]        // deprecated site-local
    [InlineData("::1", false)]
    [InlineData("2001:db8::1", false)]
    public void IsPrivate(string input, bool expected)
        => Assert.Equal(expected, new IpAddress(input).IsPrivate);

    // ===== Anonymize =====

    [Theory]
    [InlineData("203.0.113.77", "203.0.113.0")]
    [InlineData("203.0.113.0", "203.0.113.0")]
    [InlineData("::ffff:203.0.113.77", "203.0.113.0")]
    [InlineData("2001:db8:abcd:12::1", "2001:db8:abcd::")]
    [InlineData("2001:db8:abcd:ffff:ffff:ffff:ffff:ffff", "2001:db8:abcd::")]
    [InlineData("::1", "::")]
    public void Anonymize_zeroes_the_host_part(string input, string expected)
    {
        var anonymized = new IpAddress(input).Anonymize();

        Assert.Equal(expected, anonymized.Value);
        Assert.Equal(new IpAddress(expected), anonymized);
        Assert.Equal(new IpAddress(input).IsIPv4, anonymized.IsIPv4);
    }

    // ===== Containment =====

    [Theory]
    [InlineData("10.1.2.3", "10.0.0.0/8", true)]
    [InlineData("11.1.2.3", "10.0.0.0/8", false)]
    [InlineData("192.168.1.1", "192.168.1.0/24", true)]
    [InlineData("192.168.2.1", "192.168.1.0/24", false)]
    [InlineData("192.168.1.1", "192.168.1.1/32", true)]
    [InlineData("192.168.1.2", "192.168.1.1/32", false)]
    [InlineData("8.8.8.8", "0.0.0.0/0", true)]
    [InlineData("::ffff:10.1.2.3", "10.0.0.0/8", true)]   // mapped input matches IPv4 rules
    [InlineData("2001:db8::1", "2001:db8::/32", true)]
    [InlineData("2001:db9::1", "2001:db8::/32", false)]
    [InlineData("2001:db8::1", "2001:db8::1/128", true)]
    [InlineData("2001:db8::2", "2001:db8::1/128", false)]
    [InlineData("2001:db8::1", "::/0", true)]
    [InlineData("10.0.0.1", "::/0", false)]               // families must match
    [InlineData("2001:db8::1", "0.0.0.0/0", false)]
    [InlineData("fe80::1%eth0", "fe80::/10", true)]
    public void IsIn(string address, string network, bool expected)
        => Assert.Equal(expected, new IpAddress(address).IsIn(IPNetwork.Parse(network)));

    [Fact]
    public void IsIn_agrees_with_IPNetwork_Contains()
    {
        string[] addresses = ["0.0.0.0", "10.0.0.1", "10.255.255.255", "172.16.5.4", "192.168.1.1", "255.255.255.255", "::", "::1", "2001:db8::1", "fe80::1", "ffff::1"];
        string[] networks = ["0.0.0.0/0", "10.0.0.0/8", "10.0.0.0/31", "172.16.0.0/12", "192.168.1.0/24", "255.255.255.255/32", "::/0", "::/127", "2001:db8::/32", "fe80::/10", "ff00::/8"];

        foreach (var a in addresses)
        foreach (var n in networks)
        {
            var network = IPNetwork.Parse(n);
            Assert.True(network.Contains(IPAddress.Parse(a)) == new IpAddress(a).IsIn(network), $"{a} in {n}");
        }
    }

    [Fact]
    public void IsInAny()
    {
        var ip = new IpAddress("172.20.1.1");
        IPNetwork[] privateRanges = [IPNetwork.Parse("10.0.0.0/8"), IPNetwork.Parse("172.16.0.0/12")];

        Assert.True(ip.IsInAny(privateRanges));
        Assert.True(ip.IsInAny(IPNetwork.Parse("1.0.0.0/8"), IPNetwork.Parse("172.16.0.0/12")));
        Assert.False(ip.IsInAny(IPNetwork.Parse("10.0.0.0/8")));
        Assert.False(ip.IsInAny());
        Assert.False(IpAddress.Empty.IsIn(IPNetwork.Parse("0.0.0.0/0")));
        Assert.False(IpAddress.Empty.IsInAny(privateRanges));
    }

    // ===== JSON =====

    [Fact]
    public void Json_round_trip_and_lenient_read()
    {
        Assert.Equal("\"10.0.0.1\"", JsonSerializer.Serialize(new IpAddress("10.0.0.1")));
        Assert.Equal("\"2001:db8::1\"", JsonSerializer.Serialize(new IpAddress("2001:DB8::1")));
        Assert.Equal("\"\"", JsonSerializer.Serialize(IpAddress.Empty));

        Assert.Equal("2001:db8::1", JsonSerializer.Deserialize<IpAddress>("\"2001:DB8::1\"").Value);
        Assert.Equal("10.0.0.1", JsonSerializer.Deserialize<IpAddress>("\"\\u0031\\u0030.0.0.1\"").Value);
        Assert.Equal(IpAddress.Empty, JsonSerializer.Deserialize<IpAddress>("\"not an ip\""));
        Assert.Equal(IpAddress.Empty, JsonSerializer.Deserialize<IpAddress>("null"));
        Assert.Equal(IpAddress.Empty, JsonSerializer.Deserialize<IpAddress>("42"));
        Assert.Equal(IpAddress.Empty, JsonSerializer.Deserialize<IpAddress>("\"" + new string('1', 5000) + "\""));
    }

    private sealed record Session(IpAddress Ip, string Agent);

    [Fact]
    public void Json_lenient_read_inside_an_object_keeps_the_reader_in_step()
    {
        var session = JsonSerializer.Deserialize<Session>("""{"Ip":{"nested":[1,2]},"Agent":"x"}""")!;

        Assert.Equal(IpAddress.Empty, session.Ip);
        Assert.Equal("x", session.Agent);

        var roundTripped = JsonSerializer.Deserialize<Session>(JsonSerializer.Serialize(new Session(new IpAddress("::1"), "y")))!;
        Assert.Equal(new IpAddress("::1"), roundTripped.Ip);
    }

    // ===== TypeConverter and IParsable =====

    [Fact]
    public void TypeConverter_round_trip()
    {
        var converter = TypeDescriptor.GetConverter(typeof(IpAddress));

        Assert.Equal(new IpAddress("10.0.0.1"), converter.ConvertFromInvariantString("10.0.0.1"));
        Assert.Equal("::1", converter.ConvertToInvariantString(new IpAddress("::1")));
        Assert.Throws<FormatException>(() => converter.ConvertFromInvariantString("nope"));
    }

    [Fact]
    public void Parsable_contract()
    {
        Assert.True(IpAddress.TryParse("10.0.0.1", null, out var a));
        Assert.Equal("10.0.0.1", a.Value);
        Assert.False(IpAddress.TryParse((string?)null, null, out _));

        Assert.Equal(new IpAddress("::1"), IpAddress.Parse("::1", null));
        Assert.Throws<FormatException>(() => IpAddress.Parse("x", null));
        Assert.Throws<ArgumentNullException>(() => IpAddress.Parse((string)null!, null));
    }

    [Fact]
    public void Span_parsing()
    {
        var header = "203.0.113.7, 10.0.0.1".AsSpan();
        var first = header[..header.IndexOf(',')];

        Assert.True(IpAddress.TryParse(first, null, out var ip));
        Assert.Equal("203.0.113.7", ip.Value);
        Assert.Equal(new IpAddress("fe80::1"), IpAddress.Parse(" fe80::1%eth0 ".AsSpan(), null));
        Assert.False(IpAddress.TryParse("x".AsSpan(), null, out _));
        Assert.False(IpAddress.TryParse(ReadOnlySpan<char>.Empty, null, out _));
        Assert.Throws<FormatException>(() => IpAddress.Parse("x".AsSpan(), null));
    }

    private static T ParseGeneric<T>(string s) where T : ISpanParsable<T> => T.Parse(s.AsSpan(), null);

    [Fact]
    public void Works_through_the_generic_parsing_interfaces()
        => Assert.Equal(new IpAddress("10.0.0.1"), ParseGeneric<IpAddress>("10.0.0.1"));
}
