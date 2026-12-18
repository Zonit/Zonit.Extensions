using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Zonit.Extensions.Website.SourceGenerators;

/// <summary>
/// Catches the two ways markup goes wrong with <c>T()</c> and <c>TM()</c> on <c>ExtensionsBase</c>:
/// a <c>T()</c> key that contains HTML (Razor encodes it and the tags show as text), and a string
/// argument to <c>TM()</c> that contains HTML (since 11.0 arguments are encoded; markup must be a
/// <c>MarkupString</c>).
/// </summary>
/// <remarks>
/// Only constant text is inspected: a key or an argument built at run time is not guessed at. Razor
/// markup compiles to C# that this analyzer sees, so <c>@T("…")</c> in a .razor file is covered and
/// the diagnostic points at the .razor line.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class TranslationMarkupAnalyzer : DiagnosticAnalyzer
{
    private const string Category = "Zonit.Extensions.Website";

    internal static readonly DiagnosticDescriptor KeyWithMarkup = new(
        id: "ZONITWEB0001",
        title: "Translation key contains HTML",
        messageFormat: "T(\"{0}\") contains HTML, which is encoded and shows as text. Use TM() for a sentence with markup.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor ArgumentWithMarkup = new(
        id: "ZONITWEB0002",
        title: "TM() argument contains HTML",
        messageFormat: "TM() encodes its arguments, so \"{0}\" will show as text. Pass markup as a MarkupString: (MarkupString)\"{0}\".",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    // An opening or closing tag: <a ...>, </a>, <br/>. Not "a < b" or "<3".
    private static readonly Regex Tag = new(@"</?[A-Za-z][A-Za-z0-9-]*(\s[^<>]*)?/?>", RegexOptions.CultureInvariant);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [KeyWithMarkup, ArgumentWithMarkup];

    public override void Initialize(AnalysisContext context)
    {
        // Razor output is generated code; that is exactly where these calls live.
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var extensionsBase = start.Compilation.GetTypeByMetadataName("Zonit.Extensions.Website.ExtensionsBase");
            if (extensionsBase is null)
                return;

            start.RegisterOperationAction(c => Analyze(c, extensionsBase), OperationKind.Invocation);
        });
    }

    private static void Analyze(OperationAnalysisContext context, INamedTypeSymbol extensionsBase)
    {
        var invocation = (IInvocationOperation)context.Operation;
        var method = invocation.TargetMethod;
        if (method.Name is not ("T" or "TM") || !SymbolEqualityComparer.Default.Equals(method.ContainingType, extensionsBase))
            return;

        if (invocation.Arguments.Length == 0)
            return;

        if (method.Name == "T")
        {
            if (invocation.Arguments[0].Value.ConstantValue is { HasValue: true, Value: string key } && Tag.IsMatch(key))
                context.ReportDiagnostic(Diagnostic.Create(KeyWithMarkup, invocation.Arguments[0].Syntax.GetLocation(), Shorten(key)));
            return;
        }

        // TM(content, params object?[] args): the params array's elements.
        for (var i = 1; i < invocation.Arguments.Length; i++)
        {
            var value = invocation.Arguments[i].Value;
            var elements = value is IArrayCreationOperation { Initializer: { } initializer }
                ? initializer.ElementValues
                : [value];

            foreach (var element in elements)
            {
                var operand = element is IConversionOperation conversion ? conversion.Operand : element;
                if (operand.Type?.SpecialType != SpecialType.System_String)
                    continue;

                var text = operand.ConstantValue is { HasValue: true, Value: string constant }
                    ? constant
                    : operand is IInterpolatedStringOperation interpolated ? LiteralParts(interpolated) : null;

                if (text is not null && Tag.IsMatch(text))
                    context.ReportDiagnostic(Diagnostic.Create(ArgumentWithMarkup, operand.Syntax.GetLocation(), Shorten(text)));
            }
        }
    }

    private static string LiteralParts(IInterpolatedStringOperation interpolated)
    {
        var text = new System.Text.StringBuilder();
        foreach (var part in interpolated.Parts)
        {
            if (part is IInterpolatedStringTextOperation { Text.ConstantValue: { HasValue: true, Value: string literal } })
                text.Append(literal);
            else
                text.Append(' ');
        }
        return text.ToString();
    }

    private static string Shorten(string text) => text.Length <= 60 ? text : text.Substring(0, 57) + "...";
}
