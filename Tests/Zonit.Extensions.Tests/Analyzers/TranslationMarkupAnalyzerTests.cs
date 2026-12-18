extern alias WebsiteAnalyzers;

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using WebsiteAnalyzers::Zonit.Extensions.Website.SourceGenerators;

namespace Zonit.Extensions.Tests.Analyzers;

public class TranslationMarkupAnalyzerTests
{
    private static async Task<string[]> Diagnose(string body)
    {
        var source = $$"""
            using Microsoft.AspNetCore.Components;
            using Zonit.Extensions.Website;
            public sealed class Page : ExtensionsBase
            {
                public void Render(string email)
                {
                    {{body}}
                }
            }
            """;

        var references = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location))
            .Select(a => MetadataReference.CreateFromFile(a.Location))
            .Append(MetadataReference.CreateFromFile(typeof(Zonit.Extensions.Website.ExtensionsBase).Assembly.Location));

        var compilation = CSharpCompilation.Create("Probe", [CSharpSyntaxTree.ParseText(source)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var diagnostics = await compilation
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new TranslationMarkupAnalyzer()))
            .GetAnalyzerDiagnosticsAsync();

        return diagnostics.Select(d => d.Id).ToArray();
    }

    [Fact]
    public async Task A_T_key_with_markup_is_reported()
        => Assert.Equal(["ZONITWEB0001"], await Diagnose("""T("Read the <a href=\"terms\">terms</a>.");"""));

    [Fact]
    public async Task A_plain_T_key_is_not_reported()
        => Assert.Empty(await Diagnose("""T("Price < {0}", 5);"""));

    [Fact]
    public async Task A_markup_string_argument_to_TM_is_reported()
        => Assert.Equal(["ZONITWEB0002", "ZONITWEB0002"], await Diagnose("""TM("Read the {0}terms{1}.", "<a href=\"terms\">", "</a>");"""));

    [Fact]
    public async Task An_interpolated_markup_argument_is_reported()
        => Assert.Equal(["ZONITWEB0002"], await Diagnose("""TM("Write to {0}.", $"<em>{email}</em>");"""));

    [Fact]
    public async Task MarkupString_and_plain_arguments_are_not_reported()
        => Assert.Empty(await Diagnose("""TM("Read the {0}terms{1} as {2}.", (MarkupString)"<a href=\"terms\">", (MarkupString)"</a>", email);"""));
}
