using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using Zonit.Extensions.Auth;

namespace Zonit.Extensions.Website.Authentication;

/// <summary>
/// In-memory cache of <c>Session</c> token → <see cref="Identity"/>, in front of
/// <see cref="IAuthSource.GetByTokenAsync"/>.
/// </summary>
/// <remarks>
/// <para><b>Keys.</b> <c>zonit:auth:session:</c> + the lowercase hex SHA-256 of the token. The raw
/// token never becomes a key: keys show up in dumps, diagnostics and debuggers, and a session token
/// there is a credential in plain text.</para>
///
/// <para><b>Per-user invalidation.</b> Every positive entry carries a
/// <see cref="CancellationChangeToken"/> from one <see cref="CancellationTokenSource"/> per user id.
/// <see cref="InvalidateUserAsync"/> cancels and disposes that source, which expires all of the
/// user's entries at once. A source is also disposed and dropped as soon as the last of its user's
/// entries leaves the cache (expired, replaced, removed or refused for capacity), so the per-user
/// table never outgrows the cache.</para>
///
/// <para><b>Invalidation races.</b> A lookup that was in flight while an invalidation ran may have
/// read the source before the change; its answer is returned to that request but not cached.</para>
///
/// <para><b>Why a private <see cref="MemoryCache"/>.</b> Not the app's <see cref="IMemoryCache"/>:
/// an app that sets <c>SizeLimit</c> on it would make every entry without a size throw, and app code
/// that compacts or clears its cache would silently flush sessions. The private cache is bounded at
/// <see cref="MaxEntries"/> so a flood of random tokens cannot grow it without limit — past that,
/// answers are simply not cached.</para>
///
/// <para><b>Why not HybridCache.</b> It brought 13 Native AOT warnings into every consumer's publish
/// and nothing this cache uses: the lookup must run in the request's scope (so no factory or
/// stampede protection), and invalidating by tag does not reach other servers' local copies
/// anyway.</para>
///
/// <para><b>Farms.</b> Each node caches on its own. An invalidation reaches the node it runs on;
/// other nodes see the change when their entry expires (<see cref="SessionAuthenticationOptions.CacheDuration"/>).</para>
/// </remarks>
internal sealed class SessionIdentityCache : IAuthSessionCache, IDisposable
{
    internal const string KeyPrefix = "zonit:auth:session:";

    /// <summary>Upper bound on cached tokens, known and unknown together.</summary>
    internal const int MaxEntries = 100_000;

    private readonly IOptionsMonitor<SessionAuthenticationOptions> _options;
    private readonly MemoryCache _cache;
    private readonly Dictionary<Guid, UserEntries> _users = [];
    private readonly Lock _gate = new();
    private long _generation;
    private bool _disposed;

    public SessionIdentityCache(IOptionsMonitor<SessionAuthenticationOptions> options)
        : this(options, MaxEntries)
    {
    }

    /// <summary>With a smaller bound — for tests.</summary>
    internal SessionIdentityCache(IOptionsMonitor<SessionAuthenticationOptions> options, int maxEntries)
    {
        _options = options;
        _cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = maxEntries });
    }

    /// <summary>Raised after an invalidation, so live circuits on this node can re-check at once.</summary>
    /// <remarks>Arguments: the user id (or <see langword="null"/>) and the token key (or <see langword="null"/>).</remarks>
    public event Action<Guid?, string?>? Invalidated;

    /// <summary>
    /// Resolves <paramref name="token"/>, from the cache when possible. <paramref name="services"/>
    /// is the caller's scope; <see cref="IAuthSource"/> is resolved from it only on a miss.
    /// </summary>
    public async ValueTask<Identity> GetAsync(string token, IServiceProvider services, CancellationToken cancellationToken)
    {
        var settings = _options.CurrentValue;
        if (settings.CacheDuration <= TimeSpan.Zero)
            return await LoadAsync(token, services, cancellationToken).ConfigureAwait(false);

        var key = Key(token);
        if (_cache.TryGetValue(key, out Identity cached))
            return cached;

        return await LoadAndStoreAsync(token, key, settings, services, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Asks the source again, bypassing the cache, and stores the fresh answer — for a re-check
    /// that must not be told what the cache believed a minute ago.
    /// </summary>
    public ValueTask<Identity> RefreshAsync(string token, IServiceProvider services, CancellationToken cancellationToken)
    {
        var settings = _options.CurrentValue;
        return settings.CacheDuration <= TimeSpan.Zero
            ? LoadAsync(token, services, cancellationToken)
            : LoadAndStoreAsync(token, Key(token), settings, services, cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask InvalidateTokenAsync(string token, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(token);

        var key = Key(token);
        lock (_gate)
        {
            _generation++;
            _cache.Remove(key);
        }

        Invalidated?.Invoke(null, key);
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public ValueTask InvalidateUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            _generation++;

            // Cancelling marks every entry of the user expired at once — a read right after this
            // call already misses. Removal from the cache itself follows on the thread pool.
            if (_users.Remove(userId, out var user))
            {
                user.Source.Cancel();
                user.Source.Dispose();
            }
        }

        Invalidated?.Invoke(userId, null);
        return ValueTask.CompletedTask;
    }

    /// <summary>The cache key for <paramref name="token"/>: a fixed prefix and the SHA-256 of the token.</summary>
    internal static string Key(string token)
    {
        var bytes = Encoding.UTF8.GetBytes(token);
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(bytes, hash);
        return KeyPrefix + Convert.ToHexStringLower(hash);
    }

    /// <summary>Users that currently hold a cancellation source — for tests.</summary>
    internal int TrackedUsers
    {
        get
        {
            lock (_gate)
                return _users.Count;
        }
    }

    /// <summary>Tokens currently cached, known and unknown — for tests.</summary>
    internal int CachedEntries => _cache.Count;

    /// <summary>Drops expired entries now instead of at the next expiration scan — for tests.</summary>
    internal void RemoveExpired() => _cache.Compact(0);

    private static async ValueTask<Identity> LoadAsync(string token, IServiceProvider services, CancellationToken cancellationToken)
        => await services.GetRequiredService<IAuthSource>().GetByTokenAsync(token, cancellationToken).ConfigureAwait(false);

    private async ValueTask<Identity> LoadAndStoreAsync(
        string token, string key, SessionAuthenticationOptions settings, IServiceProvider services,
        CancellationToken cancellationToken)
    {
        long generation;
        lock (_gate)
            generation = _generation;

        var identity = await LoadAsync(token, services, cancellationToken).ConfigureAwait(false);
        Store(key, identity, settings, generation);
        return identity;
    }

    private void Store(string key, Identity identity, SessionAuthenticationOptions settings, long generation)
    {
        lock (_gate)
        {
            // An invalidation ran while the source was being asked: this answer may predate it.
            if (_disposed || generation != _generation)
                return;

            if (identity.HasValue)
            {
                if (!_users.TryGetValue(identity.Id, out var user))
                {
                    user = new UserEntries(identity.Id);
                    _users.Add(identity.Id, user);
                }

                // Counted before Set: every entry handed to the cache gets exactly one eviction
                // callback — expired, replaced, removed, or refused for capacity — which uncounts it.
                user.Count++;
                var entry = new MemoryCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = settings.CacheDuration,
                    Size = 1,
                };
                entry.ExpirationTokens.Add(new CancellationChangeToken(user.Source.Token));
                entry.PostEvictionCallbacks.Add(new PostEvictionCallbackRegistration
                {
                    EvictionCallback = OnUserEntryEvicted,
                    State = user,
                });
                _cache.Set(key, identity, entry);
            }
            else if (settings.UnknownTokenCacheDuration > TimeSpan.Zero)
            {
                _cache.Set(key, Identity.Empty, new MemoryCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = settings.UnknownTokenCacheDuration,
                    Size = 1,
                });
            }
            else
            {
                // Nothing to store, but an answer from before the token died must not outlive it.
                _cache.Remove(key);
            }
        }
    }

    private void OnUserEntryEvicted(object key, object? value, EvictionReason reason, object? state)
    {
        var user = (UserEntries)state!;
        lock (_gate)
        {
            if (--user.Count > 0)
                return;

            // The user's last entry is gone. If it is still the live source (not one an
            // invalidation already replaced), drop it; dispose it either way.
            if (_users.TryGetValue(user.Id, out var current) && ReferenceEquals(current, user))
                _users.Remove(user.Id);

            user.Source.Dispose();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
                return;

            _disposed = true;
            foreach (var user in _users.Values)
                user.Source.Dispose();
            _users.Clear();
        }

        _cache.Dispose();
    }

    private sealed class UserEntries(Guid id)
    {
        public Guid Id { get; } = id;

        public CancellationTokenSource Source { get; } = new();

        /// <summary>Entries of this user currently handed to the cache. Guarded by <c>_gate</c>.</summary>
        public int Count { get; set; }
    }
}
