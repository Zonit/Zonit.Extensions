using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace Zonit.Extensions.Tests.ValueObjects;

public class CultureTests
{
    // The cultures a typical site serves.
    public static TheoryData<string, string, string> Served => new()
    {
        { "en-US", "en", "US" },
        { "pl-PL", "pl", "PL" },
        { "de-DE", "de", "DE" },
        { "fr-FR", "fr", "FR" },
        { "es-ES", "es", "ES" },
        { "en-GB", "en", "GB" },
        { "uk-UA", "uk", "UA" },
        { "cs-CZ", "cs", "CZ" },
    };

    [Theory]
    [MemberData(nameof(Served))]
    public void Served_cultures_are_valid_and_complete(string name, string language, string region)
    {
        Assert.True(Culture.TryCreate(name, out var culture));

        Assert.Equal(name, culture.Value);
        Assert.Equal(language, culture.LanguageCode);
        Assert.Equal(new Country(region), culture.Country);
        Assert.False(string.IsNullOrEmpty(culture.NativeName));
        Assert.False(string.IsNullOrEmpty(culture.EnglishName));
        Assert.Equal(name, culture.ToCultureInfo()!.Name);
        Assert.Equal(CultureInfo.GetCultureInfo(name).NativeName, culture.NativeName);
    }

    [Theory]
    [MemberData(nameof(Served))]
    public void Served_cultures_are_canonicalised_and_round_trip(string name, string language, string region)
    {
        _ = (language, region);
        var lower = new Culture(name.ToLowerInvariant());
        var upper = new Culture(name.ToUpperInvariant());

        Assert.Equal(name, lower.Value);
        Assert.Equal(name, upper.Value);
        Assert.Equal(lower, upper);

        Assert.Equal(lower, JsonSerializer.Deserialize<Culture>(JsonSerializer.Serialize(lower)));
        Assert.Equal(lower, TypeDescriptor.GetConverter(typeof(Culture)).ConvertFromInvariantString(name));
    }

    [Theory]
    [InlineData("ca-ES-valencia", "ca-ES-VALENCIA")]   // variant: not predefined, language is
    [InlineData("en_US", "en_US")]                     // POSIX underscore keeps its old result
    [InlineData("de-DE_phoneb", "de-DE")]              // Windows sort suffix
    [InlineData("en-US-POSIX", "en-US-POSIX")]
    [InlineData("zh-Hans-CN", "zh-Hans-CN")]
    [InlineData("es-419", "es-419")]
    [InlineData("en-ZZ", "en-ZZ")]                     // known language, unlisted region
    public void Names_with_a_known_language_are_accepted(string input, string expected)
        => Assert.Equal(expected, new Culture(input).Value);

    [Theory]
    [InlineData("zz-ZZ")]          // made-up language: the runtime would fabricate it
    [InlineData("qq-QQ")]
    [InlineData("xx")]
    [InlineData("iv")]             // the invariant culture's code, not a language
    [InlineData("not a culture")]
    [InlineData("1234")]
    public void Names_with_an_unknown_language_are_rejected(string input)
    {
        Assert.False(Culture.TryCreate(input, out var culture));
        Assert.Equal(Culture.Empty, culture);
        Assert.Throws<CultureNotFoundException>(() => new Culture(input));
        Assert.Equal(Culture.Empty, (Culture)input);
    }

    [Fact]
    public void ToCultureInfo_is_still_a_writable_instance()
    {
        var info = new Culture("pl-PL").ToCultureInfo()!;

        Assert.False(info.IsReadOnly);
        Assert.NotSame(info, new Culture("pl-PL").ToCultureInfo());
    }

    // ===== Globalization-invariant mode =====
    //
    // The mode is fixed at process start (Culture probes it once in its type initializer), so it
    // cannot be switched on inside this test process. The test assembly is also an executable:
    // CultureInvariantProbe runs in a child process started with DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1,
    // which is exactly how an ICU-less container runs an ordinary build.

    [Fact]
    public void Behaves_under_globalization_invariant_mode()
    {
        var results = RunInvariantProbe();

        Assert.Equal("True", results["invariant-mode"]);
        Assert.Equal("en-US", results["default"]);

        foreach (var name in new[] { "en-US", "pl-PL", "de-DE", "fr-FR", "es-ES", "en-GB", "uk-UA", "cs-CZ" })
        {
            Assert.Equal($"True|{name}|{name[..2]}|{name[3..]}|null|True", results[$"create:{name}"]);
        }

        Assert.Equal("True|pl-PL|pl|PL|null|True", results["create:pl-pl"]);
        Assert.Equal("False", results["create:not a culture"]);
        Assert.Equal("False", results["create:1234"]);
        Assert.Equal("", results["implicit:not a culture"]);
        Assert.Equal("True", results["json-round-trip"]);
        Assert.Equal("de-DE", results["type-converter"]);
    }

    private static Dictionary<string, string> RunInvariantProbe()
    {
        var host = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } path && File.Exists(path)
            ? path
            : "dotnet";

        var start = new ProcessStartInfo(host)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.ArgumentList.Add("exec");
        start.ArgumentList.Add(typeof(CultureTests).Assembly.Location);
        start.ArgumentList.Add(CultureInvariantProbe.Argument);
        start.Environment["DOTNET_SYSTEM_GLOBALIZATION_INVARIANT"] = "1";

        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        Assert.True(process.WaitForExit(TimeSpan.FromSeconds(60)), "The invariant-mode probe did not finish.");
        Assert.True(process.ExitCode == 0, $"Probe exited with {process.ExitCode}: {stdout.Result}{stderr.Result}");

        return stdout.Result
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split('=', 2))
            .ToDictionary(parts => parts[0], parts => parts.Length > 1 ? parts[1] : "");
    }

    [Fact]
    public void An_unknown_name_is_rejected_without_an_exception()
    {
        var thread = Environment.CurrentManagedThreadId;
        var thrown = 0;
        EventHandler<System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs> count = (_, _) =>
        {
            if (Environment.CurrentManagedThreadId == thread)
                Interlocked.Increment(ref thrown);
        };

        _ = Culture.TryCreate("pl-PL", out _); // warm the name set up
        AppDomain.CurrentDomain.FirstChanceException += count;
        try
        {
            Assert.False(Culture.TryCreate("zz-ZZ", out _));
            Assert.False(Culture.TryCreate("not a culture", out _));
            Assert.True(Culture.TryCreate("pl-pl", out var polish));
            Assert.Equal("pl-PL", polish.Value);
        }
        finally
        {
            AppDomain.CurrentDomain.FirstChanceException -= count;
        }

        Assert.Equal(0, thrown);
    }
}
