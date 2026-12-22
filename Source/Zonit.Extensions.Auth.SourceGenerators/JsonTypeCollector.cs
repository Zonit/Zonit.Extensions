using Microsoft.CodeAnalysis;
using System.Text;
using Zonit.Extensions.Tenants.SourceGenerators;

namespace Zonit.Extensions.Auth.SourceGenerators;

/// <summary>
/// Gathers the types whose JSON metadata a setting needs, as strings the incremental pipeline can compare:
/// enums, types with their own converter (the Zonit value objects), arrays, lists and sets of those, and
/// flat models. Scalars need nothing: the runtime package describes them.
/// </summary>
internal sealed class JsonTypeCollector
{
    private const string UserSettingsMetadata = "global::Zonit.Extensions.Auth.Settings.UserSettingsMetadata";
    private const string Services = "global::System.Text.Json.Serialization.Metadata.JsonMetadataServices";

    private readonly SortedDictionary<string, string> _branches = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, ModelMetadataEmitter.ModelInfo> _models = new(StringComparer.Ordinal);
    private readonly HashSet<string> _visiting = new(StringComparer.Ordinal);

    /// <summary>Type name to the <c>JsonTypeInfo</c> expression that describes it.</summary>
    internal IEnumerable<string> Branches => _branches.Select(b => b.Key + "\n" + b.Value);

    internal IEnumerable<ModelMetadataEmitter.ModelInfo> Models => _models.Values;

    /// <summary>Whether <paramref name="type"/> can be described; if so, what it needs has been added.</summary>
    internal bool Add(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
            return Add(nullable.TypeArguments[0]);

        // `Filter?` on a class is the same type, but its display name carries the question mark.
        type = type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);

        if (ModelMetadataEmitter.ModelInfo.IsScalar(type))
            return true;
        if (!IsAccessible(type))
            return false;

        var name = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        if (_branches.ContainsKey(name) || _models.ContainsKey(type.ToDisplayString()))
            return true;

        if (type.TypeKind == TypeKind.Enum)
        {
            _branches[name] = $"{UserSettingsMetadata}.EnumInfo<{name}>(options)";
            _branches[name + "?"] = $"{UserSettingsMetadata}.NullableEnumInfo<{name}>(options)";
            return true;
        }

        if (ConverterOf(type) is { } converter)
        {
            var info = $"{Services}.CreateValueInfo<{name}>(options, new {converter}())";
            _branches[name] = info;
            if (type.IsValueType)
                _branches[name + "?"] = $"{Services}.CreateValueInfo<{name}?>(options, {Services}.GetNullableConverter({info}))";
            return true;
        }

        return type switch
        {
            IArrayTypeSymbol { IsSZArray: true } array => AddCollection(array.ElementType, name, isArray: true),
            INamedTypeSymbol { TypeArguments.Length: 1 } generic when IsCollection(generic) => AddCollection(generic.TypeArguments[0], name, isArray: false),
            INamedTypeSymbol { TypeKind: TypeKind.Class } model => AddModel(model),
            _ => false,
        };
    }

    private bool AddCollection(ITypeSymbol element, string name, bool isArray)
    {
        if (!Add(element))
            return false;

        var elementName = element.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var values = $"new global::System.Text.Json.Serialization.Metadata.JsonCollectionInfoValues<{name}>";
        _branches[name] = isArray
            ? $"{Services}.CreateArrayInfo<{elementName}>(options, {values}())"
            : name.StartsWith("global::System.Collections.Generic.List<", StringComparison.Ordinal)
                ? $"{Services}.CreateListInfo<{name}, {elementName}>(options, {values} {{ ObjectCreator = static () => new {name}() }})"
                : $"{Services}.CreateISetInfo<{name}, {elementName}>(options, {values} {{ ObjectCreator = static () => new {name}() }})";
        return true;
    }

    private bool AddModel(INamedTypeSymbol model)
    {
        // The generated creator is `new T()`: it needs the constructor and cannot set required members.
        if (!HasParameterlessConstructor(model) || HasRequiredMembers(model))
            return false;

        var name = model.ToDisplayString();
        if (!_visiting.Add(name))
            return true; // a model that contains itself

        try
        {
            if (ModelMetadataEmitter.ModelInfo.From(model, Add) is not { } info)
                return false;

            _models[name] = info;
            return true;
        }
        finally
        {
            _visiting.Remove(name);
        }
    }

    internal static bool HasParameterlessConstructor(INamedTypeSymbol type)
        => type.InstanceConstructors.Any(c => c.Parameters.Length == 0 && c.DeclaredAccessibility == Accessibility.Public);

    private static bool HasRequiredMembers(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.GetMembers().Any(m => m is IPropertySymbol { IsRequired: true } or IFieldSymbol { IsRequired: true }))
                return true;
        }
        return false;
    }

    private static bool IsCollection(INamedTypeSymbol type)
        => type.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.List<T>" or "System.Collections.Generic.HashSet<T>";

    /// <summary>The converter named by <c>[JsonConverter]</c> on the type, when generated code can create it.</summary>
    private static string? ConverterOf(ITypeSymbol type)
    {
        foreach (var attribute in type.GetAttributes())
        {
            if (attribute.AttributeClass?.ToDisplayString() != "System.Text.Json.Serialization.JsonConverterAttribute"
                || attribute.ConstructorArguments.Length != 1
                || attribute.ConstructorArguments[0].Value is not INamedTypeSymbol converter
                || !IsAccessible(converter)
                || !HasParameterlessConstructor(converter))
                continue;

            // JsonConverter<T> of exactly this type; a factory has no T.
            for (var current = converter.BaseType; current is not null; current = current.BaseType)
            {
                if (current.OriginalDefinition.ToDisplayString() == "System.Text.Json.Serialization.JsonConverter<T>"
                    && SymbolEqualityComparer.Default.Equals(current.TypeArguments[0], type))
                    return converter.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            }
        }
        return null;
    }

    private static bool IsAccessible(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol array)
            return IsAccessible(array.ElementType);
        if (type is not INamedTypeSymbol named || named.IsFileLocal || !named.TypeArguments.All(IsAccessible))
            return false;

        for (var current = named; current is not null; current = current.ContainingType)
        {
            if (current.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal))
                return false;
        }
        return true;
    }
}
