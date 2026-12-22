using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Zonit.Extensions.Tenants.SourceGenerators;
using Zonit.Extensions.Website.SourceGenerators;

namespace Zonit.Extensions.Auth.SourceGenerators;

/// <summary>
/// Describes every <c>[UserSetting]</c> property and <c>IUserSetting</c> model of the compilation: emits their
/// JSON metadata and registers their keys from a module initializer, and reports the declarations that
/// could not work at run time.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class UserSettingsGenerator : IIncrementalGenerator
{
    private const string AttributeName = "Zonit.Extensions.Auth.UserSettingAttribute";
    private const string InterfaceName = "Zonit.Extensions.Auth.IUserSetting";
    private const string ComponentName = "Microsoft.AspNetCore.Components.IComponent";
    private const string Category = "Zonit.Extensions.Auth";
    private const int MaxKeyLength = 200;

    private static readonly DiagnosticDescriptor NotWritable = new(
        "ZONITUS0001", "A user setting needs a public getter and set accessor",
        "[UserSetting] on '{0}' needs a public getter and a public 'set' accessor ('init' does not count): the page writes the stored value into the model it already has",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor InvalidKey = new(
        "ZONITUS0002", "Invalid user setting key",
        "The user setting key '{0}' is not valid: {1}",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor SharedKey = new(
        "ZONITUS0003", "Two user settings use one key",
        "The user setting key '{0}' is already used by '{1}': the two would overwrite each other. Give one of them another key.",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor NoJsonMetadata = new(
        "ZONITUS0004", "A user setting has no generated JSON metadata",
        "The user setting type '{0}' has a shape the generator does not describe, so it is read with reflection and fails under Native AOT or trimming. Use scalars, enums, value objects, lists of them or a flat public or internal model with a parameterless constructor, or add [JsonSerializable(typeof({0}))] to a JsonSerializerContext in this project.",
        Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor KeyOnModel = new(
        "ZONITUS0005", "The setting's type already has a key",
        "'{0}' is an IUserSetting with its own Key: write [UserSetting] without a key on '{1}'",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor WrongPlace = new(
        "ZONITUS0006", "[UserSetting] is not on a page's view model",
        "[UserSetting] does not work on '{0}': {1}",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var properties = context.SyntaxProvider.ForAttributeWithMetadataName(
            AttributeName,
            predicate: static (node, _) => node is PropertyDeclarationSyntax or ParameterSyntax,
            transform: static (ctx, _) => ctx.TargetSymbol is IPropertySymbol property ? Describe(property, ctx) : null);

        var models = context.SyntaxProvider.CreateSyntaxProvider(
            predicate: static (node, _) => node is ClassDeclarationSyntax { BaseList: not null } or RecordDeclarationSyntax { BaseList: not null },
            transform: static (ctx, ct) => DescribeModel(ctx, ct));

        // Types a hand-written JsonSerializerContext describes: that context is registered instead.
        var contexts = context.SyntaxProvider.ForAttributeWithMetadataName(
            "System.Text.Json.Serialization.JsonSerializableAttribute",
            predicate: static (node, _) => node is ClassDeclarationSyntax,
            transform: static (ctx, _) => DescribeContext(ctx));

        var settings = properties.Where(static s => s is not null).Select(static (s, _) => s!).Collect()
            .Combine(models.Where(static s => s is not null).Select(static (s, _) => s!).Collect())
            .Combine(contexts.Collect());

        context.RegisterSourceOutput(settings, static (spc, input) =>
            Emit(spc, [.. input.Left.Left, .. input.Left.Right], input.Right));
    }

    private static Setting Describe(IPropertySymbol property, GeneratorAttributeSyntaxContext ctx)
    {
        var owner = property.ContainingType;
        var name = $"{owner.Name}.{property.Name}";
        var location = LocationInfo.From(ctx.TargetNode is PropertyDeclarationSyntax syntax ? syntax.Identifier.GetLocation() : ctx.TargetNode.GetLocation());
        var arguments = ctx.Attributes[0].ConstructorArguments;
        var key = arguments.Length == 1 ? arguments[0].Value as string ?? string.Empty : null;
        var isModel = IsSetting(property.Type);

        List<DiagnosticInfo> diagnostics = [];
        if (property.IsStatic || property.IsIndexer
            || property.GetMethod is not { DeclaredAccessibility: Accessibility.Public }
            || property.SetMethod is not { DeclaredAccessibility: Accessibility.Public, IsInitOnly: false })
            diagnostics.Add(new(NotWritable, location, name, null));

        if (owner.AllInterfaces.Any(i => i.ToDisplayString() == ComponentName))
            diagnostics.Add(new(WrongPlace, location, name, "it is a component; put the property on the view model of PageViewBase<T> or PageEditBase<T>"));
        else if (!owner.IsAbstract && !JsonTypeCollector.HasParameterlessConstructor(owner))
            diagnostics.Add(new(WrongPlace, location, name, "the page creates the view model before it loads, so the class needs a public parameterless constructor"));

        if (key is not null && isModel)
            diagnostics.Add(new(KeyOnModel, location, property.Type.Name, name));
        else if (key is not null && InvalidReason(key) is { } reason)
            diagnostics.Add(new(InvalidKey, location, key, reason));
        else if (key is null && !isModel && !owner.IsAbstract && $"{owner.ToDisplayString()}.{property.Name}" is { Length: > MaxKeyLength } derived)
            diagnostics.Add(new(InvalidKey, location, derived, $"the default key is longer than {MaxKeyLength} characters; write [UserSetting(\"…\")]"));

        return Finish(property.Type, owner.ToDisplayString(), name, isModel ? null : key, isModel, location, diagnostics);
    }

    private static Setting? DescribeModel(GeneratorSyntaxContext ctx, CancellationToken cancellationToken)
    {
        if (ctx.SemanticModel.GetDeclaredSymbol((TypeDeclarationSyntax)ctx.Node, cancellationToken) is not INamedTypeSymbol { IsAbstract: false, IsGenericType: false } model
            || !IsSetting(model))
            return null;

        var location = LocationInfo.From(((TypeDeclarationSyntax)ctx.Node).Identifier.GetLocation());
        var key = KeyConstant(model, ctx.SemanticModel.Compilation, cancellationToken);

        List<DiagnosticInfo> diagnostics = [];
        if (key is not null && InvalidReason(key) is { } reason)
            diagnostics.Add(new(InvalidKey, location, key, reason));

        return Finish(model, owner: null, model.ToDisplayString(), key, isModel: true, location, diagnostics);
    }

    private static Setting Finish(
        ITypeSymbol type, string? owner, string name, string? key, bool isModel, LocationInfo? location, List<DiagnosticInfo> diagnostics)
    {
        // Without the `?` of a nullable reference, which is not part of the type.
        if (type.IsReferenceType)
            type = type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);

        var json = new JsonTypeCollector();
        var covered = json.Add(type);

        // Register<T>() has to name the type and satisfy `class, new()`.
        var registrable = isModel && covered;
        return new Setting(
            Type: type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            TypeName: type.ToDisplayString(),
            Owner: owner,
            Name: name,
            Key: key,
            IsModel: registrable,
            IsCovered: covered,
            Branches: covered ? json.Branches.ToArray() : [],
            Models: covered ? json.Models.ToArray() : [],
            Location: location,
            Diagnostics: diagnostics.ToArray());
    }

    private static bool IsSetting(ITypeSymbol type)
        => type.AllInterfaces.Any(i => i.ToDisplayString() == InterfaceName);

    /// <summary>The value of <c>static string Key => "…"</c>, when it is a constant.</summary>
    private static string? KeyConstant(INamedTypeSymbol model, Compilation compilation, CancellationToken cancellationToken)
    {
        var declared = model.AllInterfaces.First(i => i.ToDisplayString() == InterfaceName).GetMembers("Key").FirstOrDefault();
        if (declared is null || model.FindImplementationForInterfaceMember(declared) is not IPropertySymbol property
            || property.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancellationToken) is not PropertyDeclarationSyntax syntax)
            return null;

        var value = syntax.ExpressionBody?.Expression ?? syntax.Initializer?.Value;
        return value is null
            ? null
            : compilation.GetSemanticModel(value.SyntaxTree).GetConstantValue(value, cancellationToken).Value as string;
    }

    private static string? InvalidReason(string key)
    {
        if (key.Length == 0)
            return "it is empty";
        if (key.Length > MaxKeyLength)
            return $"it is longer than {MaxKeyLength} characters";
        return key.All(static c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '-' or '_')
            ? null
            : "use only lowercase letters, digits, '.', '-' and '_', starting with the plugin's name (products.list)";
    }

    private static JsonContext DescribeContext(GeneratorAttributeSyntaxContext ctx)
        => new(
            ctx.TargetSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            ctx.Attributes
                .Select(a => a.ConstructorArguments.Length > 0 && a.ConstructorArguments[0].Value is ITypeSymbol type
                    ? type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
                    : string.Empty)
                .ToArray());

    private static void Emit(SourceProductionContext spc, ImmutableArray<Setting> settings, ImmutableArray<JsonContext> contexts)
    {
        if (settings.IsEmpty)
            return;

        // Stable order: the generated file and the "already used by" of a diagnostic do not depend on file order.
        var ordered = settings.OrderBy(s => s.Name, StringComparer.Ordinal).ToList();
        var failed = false;
        foreach (var diagnostic in ordered.SelectMany(s => s.Diagnostics).Distinct())
        {
            spc.ReportDiagnostic(diagnostic.ToDiagnostic());
            failed = true;
        }

        failed |= ReportSharedKeys(spc, ordered);

        var usedContexts = new SortedSet<string>(StringComparer.Ordinal);
        var branches = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var models = new SortedDictionary<string, ModelMetadataEmitter.ModelInfo>(StringComparer.Ordinal);
        var warned = new HashSet<string>(StringComparer.Ordinal);
        foreach (var setting in ordered)
        {
            if (contexts.FirstOrDefault(c => c.Types.Contains(setting.Type)) is { } context)
            {
                usedContexts.Add(context.Name);
                continue;
            }

            if (!setting.IsCovered)
            {
                if (warned.Add(setting.TypeName))
                    spc.ReportDiagnostic(new DiagnosticInfo(NoJsonMetadata, setting.Location, setting.TypeName, null).ToDiagnostic());
                continue;
            }

            foreach (var branch in setting.Branches)
            {
                var split = branch.IndexOf('\n');
                branches[branch.Substring(0, split)] = branch.Substring(split + 1);
            }
            foreach (var model in setting.Models)
                models[model.ModelFullName] = model;
        }

        // The compilation is failing already: more errors from generated code would only hide the reason.
        if (failed)
            return;

        spc.AddSource("UserSettings.g.cs", Write(ordered, usedContexts, branches, models));
    }

    private static bool ReportSharedKeys(SourceProductionContext spc, List<Setting> settings)
    {
        var reported = false;
        foreach (var group in settings.Where(s => s.Key is not null).GroupBy(s => s.Key!, StringComparer.Ordinal))
        {
            var first = group.First();
            foreach (var other in group.Skip(1))
            {
                // One type may be declared in parts; one class may not store two properties in one place.
                var sameType = other.Type == first.Type;
                var sameClass = other.Owner is not null && other.Owner == first.Owner && other.Name != first.Name;
                if (sameType && !sameClass)
                    continue;

                spc.ReportDiagnostic(new DiagnosticInfo(SharedKey, other.Location, group.Key, first.Name).ToDiagnostic());
                reported = true;
            }
        }
        return reported;
    }

    private static string Write(
        List<Setting> settings,
        SortedSet<string> contexts,
        SortedDictionary<string, string> branches,
        SortedDictionary<string, ModelMetadataEmitter.ModelInfo> models)
    {
        const string metadata = "global::Zonit.Extensions.Auth.Settings.UserSettingsMetadata";
        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated/>");
        sb.AppendLine("#nullable enable");
        sb.AppendLine("#pragma warning disable CS0612, CS0618 // a setting may be obsolete");
        sb.AppendLine();
        sb.AppendLine("namespace Zonit.Extensions.Auth.Generated;");
        sb.AppendLine();
        sb.AppendLine("/// <summary>Registers this assembly's user settings when it loads.</summary>");
        sb.AppendLine("internal static class UserSettingsRegistration");
        sb.AppendLine("{");
        sb.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        sb.AppendLine("    internal static void Register()");
        sb.AppendLine("    {");
        foreach (var context in contexts)
            sb.AppendLine($"        {metadata}.Register({context}.Default);");
        if (branches.Count + models.Count > 0)
            sb.AppendLine($"        {metadata}.Register(UserSettingsJsonMetadata.Default);");
        foreach (var type in settings.Where(s => s.IsModel).Select(s => s.Type).Distinct())
            sb.AppendLine($"        {metadata}.Register<{type}>();");
        foreach (var setting in settings.Where(s => s.Owner is not null && s.Key is not null).GroupBy(s => s.Key).Select(g => g.First()))
            sb.AppendLine($"        {metadata}.Register({SymbolDisplay.FormatLiteral(setting.Key!, quote: true)}, typeof({setting.Type}));");
        sb.AppendLine("    }");
        sb.AppendLine("}");

        if (branches.Count + models.Count == 0)
            return sb.ToString();

        sb.AppendLine();
        sb.AppendLine("/// <summary>JSON metadata of this assembly's user settings.</summary>");
        sb.AppendLine("internal sealed class UserSettingsJsonMetadata : global::System.Text.Json.Serialization.Metadata.IJsonTypeInfoResolver");
        sb.AppendLine("{");
        sb.AppendLine("    internal static readonly UserSettingsJsonMetadata Default = new();");
        sb.AppendLine();
        sb.AppendLine("    public global::System.Text.Json.Serialization.Metadata.JsonTypeInfo? GetTypeInfo(");
        sb.AppendLine("        global::System.Type type, global::System.Text.Json.JsonSerializerOptions options)");
        sb.AppendLine("    {");
        foreach (var model in models.Keys)
            sb.AppendLine($"        if (type == typeof(global::{model})) return {ModelMetadataEmitter.FactoryName(model)}(options);");
        foreach (var branch in branches)
            sb.AppendLine($"        if (type == typeof({branch.Key})) return {branch.Value};");
        sb.AppendLine("        return null;");
        sb.AppendLine("    }");
        foreach (var model in models.Values)
            ModelMetadataEmitter.EmitModelFactory(sb, model);
        sb.AppendLine("}");
        return sb.ToString();
    }

    /// <summary>One <c>[UserSetting]</c> property (with an owner) or <c>IUserSetting</c> class (without).</summary>
    private sealed record Setting(
        string Type,
        string TypeName,
        string? Owner,
        string Name,
        string? Key,
        bool IsModel,
        bool IsCovered,
        EquatableArray<string> Branches,
        EquatableArray<ModelMetadataEmitter.ModelInfo> Models,
        LocationInfo? Location,
        EquatableArray<DiagnosticInfo> Diagnostics);

    private sealed record JsonContext(string Name, EquatableArray<string> Types);
}
