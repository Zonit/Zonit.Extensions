using System.Collections.Concurrent;
using Zonit.Extensions.Auth;

namespace Zonit.Extensions.Tests.Infrastructure;

/// <summary>
/// <see cref="IAuthSource"/> backed by an in-memory token table that counts every lookup, so a
/// test can prove whether a request reached the consumer's data layer.
/// </summary>
internal sealed class CountingAuthSource : IAuthSource
{
    private readonly ConcurrentDictionary<string, Identity> _tokens = new(StringComparer.Ordinal);
    private int _lookups;

    /// <summary>Number of <see cref="GetByTokenAsync"/> calls so far.</summary>
    public int Lookups => Volatile.Read(ref _lookups);

    /// <summary>Tokens looked up, in call order.</summary>
    public ConcurrentQueue<string> Requested { get; } = new();

    /// <summary>Thrown from <see cref="GetByTokenAsync"/> when set.</summary>
    public Exception? Failure { get; set; }

    public CountingAuthSource Add(string token, Identity identity)
    {
        _tokens[token] = identity;
        return this;
    }

    public void Remove(string token) => _tokens.TryRemove(token, out _);

    public void ResetCount() => Interlocked.Exchange(ref _lookups, 0);

    public Task<Identity> GetByTokenAsync(string token, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _lookups);
        Requested.Enqueue(token);
        if (Failure is { } failure)
            return Task.FromException<Identity>(failure);
        return Task.FromResult(_tokens.TryGetValue(token, out var identity) ? identity : Identity.Empty);
    }

    public Task<UserModel?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => Task.FromResult<UserModel?>(null);

    /// <summary>A hydrated identity with the given roles and permissions.</summary>
    public static Identity User(Guid? id = null, string name = "Alice", string[]? roles = null, string[]? permissions = null)
        => new(
            id ?? Guid.NewGuid(),
            new Title(name),
            roles?.Select(r => new Role(r)),
            permissions?.Select(p => new Permission(p)));
}
