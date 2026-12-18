extern alias WebsiteAnalyzers;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using WebsiteAnalyzers::Zonit.Extensions.Website.SourceGenerators;

namespace Zonit.Extensions.Tests.Analyzers;

public class SitemapGeneratorTests
{
    private static CSharpCompilation Compile(params string[] sources)
    {
        var references = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location))
            .Select(a => MetadataReference.CreateFromFile(a.Location))
            .Append(MetadataReference.CreateFromFile(typeof(Zonit.Extensions.Website.WebsiteSitemapAttribute).Assembly.Location));

        return CSharpCompilation.Create("Probe", sources.Select(s => CSharpSyntaxTree.ParseText(s)), references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }

    private static string Page(string cultures) => $$"""
        using Microsoft.AspNetCore.Components;
        using Zonit.Extensions.Website;
        [Route("/pricing")]
        [WebsiteSitemap(new[] { {{cultures}} })]
        public sealed class Pricing : ComponentBase;
        """;

    [Theory]
    [InlineData("\"pl-PL\", \"en\", \"zh-Hant-TW\", \"es-419\"", false)]
    [InlineData("\"zz-nope\"", true)]
    [InlineData("\"polish\"", true)]
    public void Culture_tags_are_checked_without_the_build_machines_ICU(string cultures, bool reported)
    {
        var driver = CSharpGeneratorDriver.Create(new SitemapPageGenerator()).RunGenerators(Compile(Page(cultures)));

        var ids = driver.GetRunResult().Diagnostics.Select(d => d.Id);
        Assert.Equal(reported, ids.Contains("ZONITSM0003"));
    }

    [Fact]
    public void An_unrelated_edit_reuses_the_cached_output()
    {
        var compilation = Compile(Page("\"pl-PL\""), "public sealed class Unrelated { }");
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new SitemapPageGenerator().AsSourceGenerator()],
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));
        driver = driver.RunGenerators(compilation);

        var edited = compilation.ReplaceSyntaxTree(
            compilation.SyntaxTrees.Last(),
            CSharpSyntaxTree.ParseText("public sealed class Unrelated { public int X; }"));
        driver = driver.RunGenerators(edited);

        var outputs = driver.GetRunResult().Results[0].TrackedOutputSteps.SelectMany(s => s.Value).SelectMany(s => s.Outputs);
        Assert.All(outputs, o => Assert.True(o.Reason is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged, o.Reason.ToString()));
    }
}
