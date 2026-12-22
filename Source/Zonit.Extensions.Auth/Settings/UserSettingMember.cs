using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text.Json;

namespace Zonit.Extensions.Auth.Settings;

/// <summary>A view-model property marked with <see cref="UserSettingAttribute"/>, with its key resolved.</summary>
internal sealed class UserSettingMember
{
    private static readonly ConcurrentDictionary<Type, UserSettingMember[]> Cache = new();

    private readonly PropertyInfo _property;

    private UserSettingMember(PropertyInfo property, string key)
    {
        _property = property;
        Key = key;
    }

    internal string Key { get; }

    /// <summary>The marked properties of <paramref name="model"/>, inherited ones included.</summary>
    internal static UserSettingMember[] Of([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] Type model)
        => Cache.TryGetValue(model, out var members) ? members : Cache.GetOrAdd(model, Find(model));

    internal string Write(object model)
        => JsonSerializer.Serialize(_property.GetValue(model), UserSettingsMetadata.Json.GetTypeInfo(_property.PropertyType));

    internal void Read(object model, string json)
        => _property.SetValue(model, JsonSerializer.Deserialize(json, UserSettingsMetadata.Json.GetTypeInfo(_property.PropertyType)));

    private static UserSettingMember[] Find([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] Type model)
    {
        List<UserSettingMember> members = [];
        foreach (var property in model.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetCustomAttribute<UserSettingAttribute>() is not { } attribute)
                continue;

            if (property.GetMethod is not { IsPublic: true } || property.SetMethod is not { IsPublic: true })
                throw new InvalidOperationException($"[UserSetting] on {model}.{property.Name} needs a public getter and a public setter.");

            var member = new UserSettingMember(property, KeyOf(model, property, attribute));
            if (members.Exists(m => m.Key == member.Key))
                throw new InvalidOperationException($"{model} has two properties with the user setting key '{member.Key}'.");

            members.Add(member);
        }

        return [.. members];
    }

    private static string KeyOf(Type model, PropertyInfo property, UserSettingAttribute attribute)
    {
        if (UserSettingsMetadata.KeyOf(property.PropertyType) is { } settingKey)
            return settingKey;
        if (attribute.Key is { } key)
            return UserSettingsMetadata.Keys.Checked(key, property.PropertyType);

        // ToString, not FullName: the full name of a closed generic type carries its arguments' assembly versions.
        var derived = $"{model}.{property.Name}";
        return derived.Length <= UserSettingKeys.MaxLength
            ? derived
            : throw new InvalidOperationException(
                $"The default user setting key '{derived}' is longer than {UserSettingKeys.MaxLength} characters. Give [UserSetting] a key.");
    }
}
