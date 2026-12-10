using System.ComponentModel;
using System.Text.Json;

namespace Zonit.Extensions.Tests.ValueObjects;

public class UserAgentTests
{
    private const string Chrome = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    // ===== FromHeader: the lenient entry point =====

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\r\n\t")]
    [InlineData("\0\u0001\u007F")]
    [InlineData(" 　")]           // Unicode whitespace is trimmed
    [InlineData("\u0001 \u0002")]          // a space exposed by removed controls is trimmed too
    public void FromHeader_gives_Empty_when_nothing_printable_is_left(string? header)
    {
        var ua = UserAgent.FromHeader(header);

        Assert.Equal(UserAgent.Empty, ua);
        Assert.False(ua.HasValue);
        Assert.Equal(string.Empty, ua.Value);
    }

    [Theory]
    [InlineData("  Mozilla/5.0  ", "Mozilla/5.0")]
    [InlineData("\tMozilla/5.0\r\n", "Mozilla/5.0")]
    [InlineData("a\r\nb\0c\td\u007Fe\u0085f", "abcdef")]           // C0, DEL and C1 controls are removed
    [InlineData("Mozilla/5.0\r\nX-Injected: 1", "Mozilla/5.0X-Injected: 1")]
    [InlineData("Zażółć", "Za????")]                                  // non-ASCII: one '?' per character
    [InlineData("\u0001 abc", "abc")]                                // leading space surfaced by a removed control
    [InlineData("abc \u0001", "abc")]                                 // trailing space surfaced by a removed control
    [InlineData("a  b", "a  b")]                                      // interior spaces are kept as they are
    [InlineData("​abc", "?abc")]                                 // zero-width space is not whitespace
    public void FromHeader_normalizes(string header, string expected)
    {
        var ua = UserAgent.FromHeader(header);

        Assert.Equal(expected, ua.Value);
        Assert.True(UserAgent.IsValid(ua.Value));
    }

    // Not InlineData: xUnit's theory serialization does not round-trip surrogates.
    [Fact]
    public void FromHeader_replaces_a_code_point_not_a_UTF16_unit()
    {
        Assert.Equal("a?b", UserAgent.FromHeader("a\U0001F600b").Value);   // a surrogate pair is one '?'
        Assert.Equal("a?b", UserAgent.FromHeader("a\uD800b").Value);       // a lone high surrogate
        Assert.Equal("a?b", UserAgent.FromHeader("a\uDC00b").Value);       // a lone low surrogate
        Assert.Equal("??", UserAgent.FromHeader("\uD800\uD800").Value);    // two high surrogates are two characters
    }

    [Fact]
    public void FromHeader_cuts_at_MaxLength()
    {
        var ua = UserAgent.FromHeader(new string('a', 5000));

        Assert.Equal(UserAgent.MaxLength, ua.Value.Length);
        Assert.Equal(512, UserAgent.MaxLength);
    }

    [Fact]
    public void FromHeader_trims_a_space_left_at_the_cut()
    {
        var header = new string('a', 511) + "  b";

        Assert.Equal(new string('a', 511), UserAgent.FromHeader(header).Value);
    }

    [Fact]
    public void FromHeader_trims_before_cutting()
    {
        var header = new string(' ', 100) + new string('a', 512);

        Assert.Equal(new string('a', 512), UserAgent.FromHeader(header).Value);
    }

    [Fact]
    public void FromHeader_returns_normalized_input_as_the_same_instance()
    {
        var header = Chrome;

        Assert.Same(header, UserAgent.FromHeader(header).Value);
    }

    [Theory]
    [InlineData(Chrome)]
    [InlineData("  x\r\n y \t")]
    [InlineData("Zażółć 😀 gęślą")]
    [InlineData("\u0001 a \u0001")]
    public void FromHeader_is_idempotent(string header)
    {
        var once = UserAgent.FromHeader(header);
        var twice = UserAgent.FromHeader(once.Value);

        Assert.Equal(once, twice);
        Assert.Same(once.Value, twice.Value);
    }

    [Fact]
    public void FromHeader_of_a_normalized_value_does_not_allocate()
    {
        var header = Chrome;
        UserAgent.FromHeader(header);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
            UserAgent.FromHeader(header);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }

    // ===== The strict path =====

    [Theory]
    [InlineData("a")]
    [InlineData("~")]
    [InlineData("a  b")]
    [InlineData(Chrome)]
    public void TryCreate_accepts_normalized_text_and_keeps_the_instance(string value)
    {
        Assert.True(UserAgent.TryCreate(value, out var ua));
        Assert.Same(value, ua.Value);
        Assert.True(UserAgent.IsValid(value));
        Assert.Equal(ua, new UserAgent(value));
        Assert.Equal(ua, UserAgent.Create(value));
    }

    [Fact]
    public void Every_printable_ASCII_character_is_accepted_and_nothing_else()
    {
        for (var c = '\0'; c < 0x100; c++)
        {
            var text = "a" + c + "b";
            var printable = c is >= ' ' and <= '~';

            Assert.True(printable == UserAgent.TryCreate(text, out _), $"U+{(int)c:X4}");
            Assert.True(printable == ReferenceEquals(text, UserAgent.FromHeader(text).Value), $"U+{(int)c:X4}");
        }
    }

    [Fact]
    public void TryCreate_accepts_exactly_MaxLength()
        => Assert.True(UserAgent.TryCreate(new string('a', UserAgent.MaxLength), out _));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(" Mozilla/5.0")]        // not trimmed: that is FromHeader's job
    [InlineData("Mozilla/5.0 ")]
    [InlineData("a\tb")]
    [InlineData("a\r\nb")]
    [InlineData("a\0b")]
    [InlineData("a\u007Fb")]
    [InlineData("Zażółć")]
    [InlineData(" a")]
    public void TryCreate_rejects_text_that_is_not_normalized(string? value)
    {
        Assert.False(UserAgent.TryCreate(value, out var ua));
        Assert.Equal(UserAgent.Empty, ua);
        Assert.False(UserAgent.IsValid(value));
    }

    [Fact]
    public void TryCreate_rejects_more_than_MaxLength()
        => Assert.False(UserAgent.TryCreate(new string('a', UserAgent.MaxLength + 1), out _));

    [Fact]
    public void Constructor_throws_on_text_that_is_not_normalized()
    {
        Assert.Throws<ArgumentNullException>(() => new UserAgent(null!));
        Assert.Throws<ArgumentException>(() => new UserAgent(""));
        Assert.Throws<ArgumentException>(() => new UserAgent("   "));
        Assert.Throws<ArgumentException>(() => new UserAgent(" Mozilla/5.0"));
        Assert.Throws<ArgumentException>(() => new UserAgent("Zażółć"));
        Assert.Throws<ArgumentException>(() => new UserAgent(new string('a', 513)));
    }

    [Fact]
    public void Default_is_Empty()
    {
        UserAgent ua = default;

        Assert.Equal(UserAgent.Empty, ua);
        Assert.False(ua.HasValue);
        Assert.Equal(string.Empty, ua.Value);
        Assert.Equal(string.Empty, ua.ToString());
        Assert.Equal(default, ua.GetInfo());
    }

    // ===== Equality, ordering, conversions =====

    [Fact]
    public void Equality_is_ordinal()
    {
        var a = UserAgent.FromHeader("curl/8.4.0");

        Assert.Equal(a, UserAgent.FromHeader(" curl/8.4.0 "));
        Assert.True(a == new UserAgent("curl/8.4.0"));
        Assert.True(a != new UserAgent("CURL/8.4.0"));
        Assert.Equal(a.GetHashCode(), new UserAgent("curl/8.4.0").GetHashCode());
        Assert.Equal(0, UserAgent.Empty.GetHashCode());
        Assert.False(a.Equals((object)"curl/8.4.0"));
    }

    [Fact]
    public void CompareTo_is_ordinal_with_Empty_first()
    {
        UserAgent[] sorted = [UserAgent.Empty, new("B"), new("a"), new("b")];

        var shuffled = sorted.Reverse().ToArray();
        Array.Sort(shuffled);

        Assert.Equal(sorted, shuffled);
    }

    [Fact]
    public void Converts_to_string()
    {
        string text = new UserAgent("curl/8.4.0");

        Assert.Equal("curl/8.4.0", text);
        Assert.Equal(string.Empty, (string)UserAgent.Empty);
    }

    // ===== JSON =====

    [Fact]
    public void Json_writes_the_value_and_reads_through_FromHeader()
    {
        Assert.Equal("\"curl/8.4.0\"", JsonSerializer.Serialize(new UserAgent("curl/8.4.0")));
        Assert.Equal("\"\"", JsonSerializer.Serialize(UserAgent.Empty));

        Assert.Equal("curl/8.4.0", JsonSerializer.Deserialize<UserAgent>("\"curl/8.4.0\"").Value);
        Assert.Equal("curl/8.4.0", JsonSerializer.Deserialize<UserAgent>("\"  curl/8.4.0\\r\\n\"").Value);
        Assert.Equal("Za????", JsonSerializer.Deserialize<UserAgent>("\"Za\\u017C\\u00F3\\u0142\\u0107\"").Value);
        Assert.Equal(UserAgent.Empty, JsonSerializer.Deserialize<UserAgent>("\"   \""));
        Assert.Equal(UserAgent.Empty, JsonSerializer.Deserialize<UserAgent>("null"));
        Assert.Equal(UserAgent.Empty, JsonSerializer.Deserialize<UserAgent>("42"));
        Assert.Equal(UserAgent.MaxLength, JsonSerializer.Deserialize<UserAgent>("\"" + new string('a', 5000) + "\"").Value.Length);
    }

    private sealed record Visit(UserAgent Agent, string Path);

    [Fact]
    public void Json_lenient_read_inside_an_object_keeps_the_reader_in_step()
    {
        var visit = JsonSerializer.Deserialize<Visit>("""{"Agent":{"nested":[1,2]},"Path":"/x"}""")!;

        Assert.Equal(UserAgent.Empty, visit.Agent);
        Assert.Equal("/x", visit.Path);

        var roundTripped = JsonSerializer.Deserialize<Visit>(JsonSerializer.Serialize(new Visit(new UserAgent(Chrome), "/y")))!;
        Assert.Equal(new UserAgent(Chrome), roundTripped.Agent);
    }

    [Fact]
    public void Json_factory_covers_UserAgent()
    {
        var factory = new ValueObjectJsonConverterFactory();

        Assert.True(factory.CanConvert(typeof(UserAgent)));
        Assert.IsType<UserAgentJsonConverter>(factory.CreateConverter(typeof(UserAgent), JsonSerializerOptions.Default));
    }

    // ===== TypeConverter and IParsable =====

    [Fact]
    public void TypeConverter_is_strict_and_explains_why()
    {
        var converter = TypeDescriptor.GetConverter(typeof(UserAgent));

        Assert.Equal(new UserAgent("curl/8.4.0"), converter.ConvertFromInvariantString("curl/8.4.0"));
        Assert.Equal("curl/8.4.0", converter.ConvertToInvariantString(new UserAgent("curl/8.4.0")));

        Assert.Equal("UserAgent is required.", Assert.Throws<FormatException>(() => converter.ConvertFromInvariantString(" ")).Message);
        Assert.Equal("UserAgent cannot exceed 512 characters.", Assert.Throws<FormatException>(() => converter.ConvertFromInvariantString(new string('a', 600))).Message);
        Assert.Equal("UserAgent is invalid.", Assert.Throws<FormatException>(() => converter.ConvertFromInvariantString("Zażółć")).Message);
    }

    [Fact]
    public void Parsable_contract()
    {
        Assert.True(UserAgent.TryParse("curl/8.4.0", null, out var a));
        Assert.Equal("curl/8.4.0", a.Value);
        Assert.False(UserAgent.TryParse((string?)null, null, out _));
        Assert.False(UserAgent.TryParse(" curl/8.4.0", null, out _));

        Assert.Equal(new UserAgent("curl/8.4.0"), UserAgent.Parse("curl/8.4.0", null));
        Assert.Throws<FormatException>(() => UserAgent.Parse(" x", null));
        Assert.Throws<ArgumentNullException>(() => UserAgent.Parse((string)null!, null));
    }

    [Fact]
    public void Span_parsing()
    {
        var header = "curl/8.4.0, Wget/1.21".AsSpan();
        var first = header[..header.IndexOf(',')];

        Assert.True(UserAgent.TryParse(first, null, out var ua));
        Assert.Equal("curl/8.4.0", ua.Value);
        Assert.Equal(ua, UserAgent.Parse(first, null));
        Assert.False(UserAgent.TryParse(" x".AsSpan(), null, out _));
        Assert.False(UserAgent.TryParse(ReadOnlySpan<char>.Empty, null, out _));
        Assert.Throws<FormatException>(() => UserAgent.Parse("x ".AsSpan(), null));
    }

    private static T ParseGeneric<T>(string s) where T : ISpanParsable<T> => T.Parse(s.AsSpan(), null);

    [Fact]
    public void Works_through_the_generic_parsing_interfaces()
        => Assert.Equal(new UserAgent("curl/8.4.0"), ParseGeneric<UserAgent>("curl/8.4.0"));

    // ===== UserAgentInfo =====

    [Fact]
    public void Info_Browser_is_never_null_and_empty_equals_default()
    {
        UserAgentInfo none = default;

        Assert.Equal(string.Empty, none.Browser);
        Assert.Equal(none, new UserAgentInfo { Browser = string.Empty });
        Assert.Equal(none, new UserAgentInfo { Browser = null! });
        Assert.False(none.IsBot);
        Assert.False(none.IsWebView);
        Assert.Equal(UserAgentDevice.Unknown, none.Device);
        Assert.Equal(UserAgentOs.Unknown, none.Os);
        Assert.Null(none.BrowserVersion);
        Assert.Null(none.App);
    }

    [Fact]
    public void Info_IsBot_follows_Bot()
    {
        Assert.True(new UserAgentInfo { Bot = "curl" }.IsBot);
        Assert.False(new UserAgentInfo { Bot = null }.IsBot);
    }
}
