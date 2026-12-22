extern alias AuthAnalyzers;

using AuthAnalyzers::Zonit.Extensions.Auth.SourceGenerators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Zonit.Extensions.Tests.Analyzers;

/// <summary>What the user settings generator reports, and that what it emits compiles.</summary>
public class UserSettingsGeneratorTests
{
    private static CSharpCompilation Compile(params string[] sources)
    {
        var references = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location) && a != typeof(UserSettingsGeneratorTests).Assembly)
            .Select(a => a.Location)
            .Append(typeof(Zonit.Extensions.Auth.UserSettingAttribute).Assembly.Location)
            .Append(typeof(Zonit.Extensions.Website.PageBase).Assembly.Location)
            .Append(typeof(Zonit.Extensions.Culture).Assembly.Location)
            .Append(typeof(System.Text.Json.JsonSerializer).Assembly.Location)
            .Distinct()
            .Select(l => MetadataReference.CreateFromFile(l));

        const string usings = "global using System; global using System.Collections.Generic; global using Zonit.Extensions; global using Zonit.Extensions.Auth;";
        return CSharpCompilation.Create("Probe", sources.Append(usings).Select(s => CSharpSyntaxTree.ParseText(s)), references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    }

    private static (string[] Ids, Compilation Output) Run(params string[] sources)
    {
        CSharpGeneratorDriver.Create(new UserSettingsGenerator())
            .RunGeneratorsAndUpdateCompilation(Compile(sources), out var output, out var diagnostics);
        return ([.. diagnostics.Select(d => d.Id)], output);
    }

    [Theory]
    [InlineData("[UserSetting] public string Search { get; set; } = \"\";")]
    [InlineData("[UserSetting(\"products.search\")] public string? Search { get; set; }")]
    [InlineData("[UserSetting] public DayOfWeek? Day { get; set; }")]
    [InlineData("[UserSetting] public Culture Language { get; set; }")]
    [InlineData("[UserSetting] public Culture? Language { get; set; }")]
    [InlineData("[UserSetting] public List<Guid> Hidden { get; set; } = [];")]
    [InlineData("[UserSetting] public HashSet<DayOfWeek> Days { get; set; } = [];")]
    [InlineData("[UserSetting] public string[][] Columns { get; set; } = [];")]
    [InlineData("[UserSetting] public Listing List { get; set; } = new();")]
    [InlineData("[UserSetting] public Filter Filter { get; set; } = new();")]
    [InlineData("[UserSetting(\"a\")] public int A { get; set; } [UserSetting(\"b\")] public int B { get; set; }")]
    public void A_supported_property_reports_nothing_and_the_output_compiles(string property)
    {
        var (ids, output) = Run($$"""
            public class Model { {{property}} }
            public sealed record Listing : IUserSetting { public static string Key => "listing"; public int Size { get; set; } = 20; public Filter Filter { get; set; } = new(); }
            public sealed class Filter { public DayOfWeek Day { get; set; } public List<string> Tags { get; set; } = []; public Filter? Next { get; set; } }
            """);

        Assert.Empty(ids);
        var problems = output.GetDiagnostics().Where(d => d.Severity >= DiagnosticSeverity.Warning).ToList();
        Assert.True(problems.Count == 0, string.Join('\n', problems));
    }

    [Theory]
    [InlineData("ZONITUS0001", "public class Model { [UserSetting] public string Search { get; init; } = \"\"; }")]
    [InlineData("ZONITUS0001", "public class Model { [UserSetting] public string Search { get; private set; } = \"\"; }")]
    [InlineData("ZONITUS0001", "public class Model { [UserSetting] public string Search => \"\"; }")]
    [InlineData("ZONITUS0002", "public class Model { [UserSetting(\"Products.Search\")] public string Search { get; set; } = \"\"; }")]
    [InlineData("ZONITUS0002", "public class Model { [UserSetting(\"\")] public string Search { get; set; } = \"\"; }")]
    [InlineData("ZONITUS0002", "public sealed class S : IUserSetting { public static string Key => \"My Settings\"; public int Size { get; set; } }")]
    [InlineData("ZONITUS0003", "public class Model { [UserSetting(\"a\")] public int A { get; set; } [UserSetting(\"a\")] public int B { get; set; } }")]
    [InlineData("ZONITUS0003", "public class One { [UserSetting(\"a\")] public int A { get; set; } } public class Two { [UserSetting(\"a\")] public string A { get; set; } = \"\"; }")]
    [InlineData("ZONITUS0003", "public sealed class S : IUserSetting { public static string Key => K; private const string K = \"a\"; public int X { get; set; } } public class Model { [UserSetting(\"a\")] public int A { get; set; } }")]
    [InlineData("ZONITUS0004", "public class Model { [UserSetting] public Dictionary<string, int> Map { get; set; } = []; }")]
    [InlineData("ZONITUS0004", "public class Model { [UserSetting] public Point? At { get; set; } } public sealed record Point(int X, int Y);")]
    [InlineData("ZONITUS0005", "public sealed class S : IUserSetting { public static string Key => \"a\"; public int X { get; set; } } public class Model { [UserSetting(\"b\")] public S Setting { get; set; } = new(); }")]
    [InlineData("ZONITUS0006", "public class Page : Zonit.Extensions.Website.PageBase { [UserSetting] public string Search { get; set; } = \"\"; }")]
    [InlineData("ZONITUS0006", "public class Model(int id) { public int Id => id; [UserSetting] public string Search { get; set; } = \"\"; }")]
    public void A_setting_that_could_not_work_is_reported(string id, string source)
        => Assert.Equal([id], Run(source).Ids);

    [Fact]
    public void Two_view_models_may_share_a_key_of_one_type()
        => Assert.Empty(Run("""
            public class One { [UserSetting("page.size")] public int Size { get; set; } }
            public class Two { [UserSetting("page.size")] public int Size { get; set; } }
            """).Ids);

    [Fact]
    public void A_hand_written_context_describes_what_the_generator_does_not()
        => Assert.Empty(Run("""
            using System.Text.Json.Serialization;
            public class Model { [UserSetting] public Dictionary<string, int> Map { get; set; } = []; }
            [JsonSerializable(typeof(Dictionary<string, int>))]
            public partial class AppJson : JsonSerializerContext;
            """).Ids);

    [Fact]
    public void An_unrelated_edit_reuses_the_cached_output()
    {
        var compilation = Compile("public class Model { [UserSetting] public List<DayOfWeek> Days { get; set; } = []; }", "public sealed class Unrelated { }");
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new UserSettingsGenerator().AsSourceGenerator()],
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));
        driver = driver.RunGenerators(compilation);

        var edited = compilation.ReplaceSyntaxTree(compilation.SyntaxTrees[1], CSharpSyntaxTree.ParseText("public sealed class Unrelated { public int X; }"));
        driver = driver.RunGenerators(edited);

        var outputs = driver.GetRunResult().Results[0].TrackedOutputSteps.SelectMany(s => s.Value).SelectMany(s => s.Outputs);
        Assert.All(outputs, o => Assert.True(o.Reason is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged, o.Reason.ToString()));
    }
}
