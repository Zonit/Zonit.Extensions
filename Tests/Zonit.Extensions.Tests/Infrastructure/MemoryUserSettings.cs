using System.Collections.Concurrent;
using Zonit.Extensions.Auth;

namespace Zonit.Extensions.Tests.Infrastructure;

/// <summary>An <see cref="IUserSettingsSource"/> in memory that records what was written and can fail.</summary>
internal sealed class MemoryUserSettings : IUserSettingsSource
{
    private readonly ConcurrentDictionary<(Guid User, string Key), string> _values = new();

    public ConcurrentQueue<(Guid User, string Key, string? Value)> Writes { get; } = new();

    public bool FailReads { get; set; }

    public int FailWrites { get; set; }

    public string? this[Guid user, string key]
    {
        get => _values.GetValueOrDefault((user, key));
        set => _values[(user, key)] = value!;
    }

    public async ValueTask<IReadOnlyDictionary<string, string>> GetAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        await Task.Yield();
        return FailReads
            ? throw new InvalidOperationException("the store is down")
            : _values.Where(v => v.Key.User == userId).ToDictionary(v => v.Key.Key, v => v.Value);
    }

    public Task SetAsync(Guid userId, string key, string value, CancellationToken cancellationToken = default)
    {
        if (FailWrites-- > 0)
            throw new InvalidOperationException("the store is down");

        Writes.Enqueue((userId, key, value));
        _values[(userId, key)] = value;
        return Task.CompletedTask;
    }

    public Task RemoveAsync(Guid userId, string key, CancellationToken cancellationToken = default)
    {
        Writes.Enqueue((userId, key, null));
        _values.TryRemove((userId, key), out _);
        return Task.CompletedTask;
    }
}
