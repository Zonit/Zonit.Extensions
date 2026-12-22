using System.Collections.Concurrent;

namespace Zonit.Extensions.Auth.Settings;

/// <summary>Which type each user setting key belongs to. Two types on one key would overwrite each other's values.</summary>
internal sealed class UserSettingKeys
{
    internal const int MaxLength = 200;

    private readonly ConcurrentDictionary<string, Type> _types = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<string> _conflicts = new();

    /// <summary>
    /// Notes a key at startup, from a module initializer, where throwing would hide the reason: a conflict
    /// waits for <see cref="ThrowIfConflicting"/>.
    /// </summary>
    internal void Register(string key, Type valueType)
    {
        if (_types.GetOrAdd(key, valueType) is var owner && owner != valueType)
            _conflicts.Enqueue(Conflict(key, owner, valueType));
    }

    /// <summary>Fails when two registered types share a key: two plugins only meet in the running application.</summary>
    internal void ThrowIfConflicting()
    {
        if (!_conflicts.IsEmpty)
            throw new InvalidOperationException(string.Join(" ", _conflicts.Distinct()));
    }

    /// <summary>Returns <paramref name="key"/> when it is well formed and belongs to <paramref name="valueType"/>.</summary>
    internal string Checked(string key, Type valueType)
    {
        if (!IsValid(key))
            throw new InvalidOperationException(
                $"The user setting key '{key}' of {valueType} is not valid: use lowercase letters, digits, '.', '-' and '_', at most {MaxLength} characters.");

        return _types.GetOrAdd(key, valueType) is var owner && owner == valueType
            ? key
            : throw new InvalidOperationException(Conflict(key, owner, valueType));
    }

    private static bool IsValid(string? key)
        => key is { Length: > 0 and <= MaxLength }
           && key.All(static c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '.' or '-' or '_');

    private static string Conflict(string key, Type first, Type second)
        => $"The user setting key '{key}' is used by both {first} and {second}. Give one of them another key.";
}
