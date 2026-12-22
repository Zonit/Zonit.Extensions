using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Zonit.Extensions.Json;

namespace Zonit.Extensions.Auth.Settings;

/// <summary>
/// What the source generator knows about user settings: their keys and their JSON metadata. Generated
/// module initializers fill it, so nothing is registered by hand.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class UserSettingsMetadata
{
    private static readonly List<IJsonTypeInfoResolver> Resolvers = [];
    private static readonly ConcurrentDictionary<Type, string> SettingKeys = new();

    internal static UserSettingKeys Keys { get; } = new();

    /// <summary>The JSON contract of a stored value: camelCase, enums by name, any casing accepted.</summary>
    internal static JsonSerializerOptions Json { get; } = CreateOptions();

    /// <summary>Adds JSON metadata for setting types.</summary>
    public static void Register(IJsonTypeInfoResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(resolver);

        lock (Resolvers)
        {
            if (!Resolvers.Contains(resolver))
                Resolvers.Add(resolver);
        }
    }

    /// <summary>Notes the key of a setting model.</summary>
    public static void Register<TSetting>() where TSetting : class, IUserSetting, new()
    {
        SettingKeys[typeof(TSetting)] = TSetting.Key;
        Keys.Register(TSetting.Key, typeof(TSetting));
    }

    /// <summary>Notes a key written in a <see cref="UserSettingAttribute"/>.</summary>
    public static void Register(string key, Type valueType) => Keys.Register(key, valueType);

    /// <summary>JSON metadata that writes an enum by its member's name and reads a name or a number.</summary>
    public static JsonTypeInfo<TEnum> EnumInfo<TEnum>(JsonSerializerOptions options) where TEnum : struct, Enum
        => JsonMetadataServices.CreateValueInfo<TEnum>(options, EnumConverter<TEnum>(options));

    /// <summary><see cref="EnumInfo{TEnum}"/> for the nullable enum.</summary>
    public static JsonTypeInfo<TEnum?> NullableEnumInfo<TEnum>(JsonSerializerOptions options) where TEnum : struct, Enum
        => JsonMetadataServices.CreateValueInfo<TEnum?>(options, JsonMetadataServices.GetNullableConverter(EnumInfo<TEnum>(options)));

    /// <summary>The checked key of a setting model.</summary>
    internal static string KeyOfSetting<TSetting>() where TSetting : IUserSetting
        => Keys.Checked(TSetting.Key, typeof(TSetting));

    /// <summary>The key of a setting model known only as a <see cref="Type"/>; <see langword="null"/> when it is not one.</summary>
    [UnconditionalSuppressMessage("AOT", "IL3050:RequiresDynamicCode",
        Justification = "Only for an assembly the generator did not run on; the generated registration answers first.")]
    [UnconditionalSuppressMessage("Trimming", "IL2060:MakeGenericMethod",
        Justification = "KeyOfSetting's type parameter needs no preserved members: the static Key is called through the constraint.")]
    internal static string? KeyOf(Type type)
    {
        if (!typeof(IUserSetting).IsAssignableFrom(type))
            return null;
        if (SettingKeys.TryGetValue(type, out var known))
            return Keys.Checked(known, type);

        return (string)typeof(UserSettingsMetadata)
            .GetMethod(nameof(KeyOfSetting), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(type)
            .Invoke(null, BindingFlags.DoNotWrapExceptions, binder: null, parameters: null, culture: null)!;
    }

    private static JsonConverter<TEnum> EnumConverter<TEnum>(JsonSerializerOptions options) where TEnum : struct, Enum
        => (JsonConverter<TEnum>)new JsonStringEnumConverter<TEnum>().CreateConverter(typeof(TEnum), options)!;

    [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode",
        Justification = "Guarded by IsReflectionEnabledByDefault, which trimming and AOT switch off; generated metadata serves those builds.")]
    [UnconditionalSuppressMessage("AOT", "IL3050:RequiresDynamicCode",
        Justification = "Guarded by IsReflectionEnabledByDefault, which trimming and AOT switch off; generated metadata serves those builds.")]
    private static JsonSerializerOptions CreateOptions()
    {
        // First match wins: what the generator described, the scalars, then reflection where it is allowed.
        List<IJsonTypeInfoResolver> chain = [new LiveResolver(), PrimitiveJsonResolver.Default];
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            // Stored in a column, never written into HTML: "ł" stays one character of the 4000.
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };

        if (JsonSerializer.IsReflectionEnabledByDefault)
        {
            chain.Add(new DefaultJsonTypeInfoResolver());
            options.Converters.Add(new JsonStringEnumConverter());
        }

        options.TypeInfoResolver = JsonTypeInfoResolver.Combine([.. chain]);
        options.MakeReadOnly();
        return options;
    }

    /// <summary>Asks the registry at lookup time: a plugin's assembly may load after the options were built.</summary>
    private sealed class LiveResolver : IJsonTypeInfoResolver
    {
        public JsonTypeInfo? GetTypeInfo(Type type, JsonSerializerOptions options)
        {
            IJsonTypeInfoResolver[] current;
            lock (Resolvers)
                current = [.. Resolvers];

            foreach (var resolver in current)
            {
                if (resolver.GetTypeInfo(type, options) is { } info)
                    return info;
            }

            return null;
        }
    }
}
