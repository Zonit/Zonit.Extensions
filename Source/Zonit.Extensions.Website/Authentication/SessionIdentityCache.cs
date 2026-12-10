using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Internal;
using Microsoft.Extensions.Logging;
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
/// <para><b>Open circuits.</b> An invalidation also re-checks the live circuits on this node whose
/// connection carried that token, or is authenticated as that user (<see cref="CircuitSessionRegistry"/>),
/// and returns once they were handed the answer — a revoked session signs them out at once.</para>
///
/// <para><b>Farms.</b> Each node caches on its own. An invalidation reaches the node it runs on;
/// other nodes see the change when their entry expires (<see cref="SessionAuthenticationOptions.CacheDuration"/>),
/// and their open circuits at the next authentication refresh.</para>
///
/// <para><b>Hit path.</b> A hit allocates nothing: the key is written to the stack (UTF-8 bytes,
/// hash and hex digits) and looked up as a span through <see cref="MemoryCache"/>'s alternate
/// string lookup. The key string is created only on a miss, to store the answer.</para>
///
/// <para><b>Observability.</b> <c>zonit.website.session_cache.lookups</c> counts every lookup that
/// reaches the cache (hit or miss; not refreshes, not while the cache is off) and
/// <c>zonit.website.session_cache.invalidations</c> every invalidation, by kind — see
/// <see cref="SessionAuthenticationMetrics"/>. Invalidations are logged at <c>Debug</c> (events 1111,
/// 1112), never with the token.</para>
///
/// <para><b>Time.</b> Entries expire on the app's <see cref="TimeProvider"/> when one is
/// registered — the same clock the scheme stamps its tickets with.</para>
///
/// <para><b>Settings.</b> <see cref="Settings"/> holds the last valid <c>Auth:Session</c> options and
/// follows every reload. A reload that fails validation never reaches it, so a bad edit cannot take
/// authentication down: <see cref="IOptionsMonitor{TOptions}.CurrentValue"/> would throw on every
/// request until the edit was fixed.</para>
/// </remarks>
/// <param name="options">The <c>Auth:Session</c> options; followed through reloads.</param>
/// <param name="metrics">The cache's instruments.</param>
/// <param name="logger">Invalidation log.</param>
/// <param name="timeProvider">The app's clock, if it registered one.</param>
/// <param name="maxEntries">Upper bound on cached tokens; smaller in tests.</param>
/// <param name="circuits">The live circuits an invalidation re-checks; none when absent (tests).</param>
internal sealed class SessionIdentityCache(
        IOptionsMonitor<SessionAuthenticationOptions> options,
        SessionAuthenticationMetrics metrics,
        ILogger<SessionIdentityCache> logger,
        TimeProvider? timeProvider = null,
        int maxEntries = SessionIdentityCache.MaxEntries,
        CircuitSessionRegistry? circuits = null)
    : IAuthSessionCache, IDisposable
{
    internal const string KeyPrefix = "zonit:auth:session:";

    /// <summary>Upper bound on cached tokens, known and unknown together.</summary>
    internal const int MaxEntries = 100_000;

    /// <summary>Characters in a key: <see cref="KeyPrefix"/> (19) and the hash as 64 hex digits.</summary>
    internal const int KeyLength = 19 + SHA256.HashSizeInBytes * 2;

    /// <summary>Tokens whose UTF-8 form may exceed this many bytes are encoded into a pooled buffer.</summary>
    private const int StackTokenBytes = 512;

    private readonly MemoryCache _cache = new(new MemoryCacheOptions
    {
        SizeLimit = maxEntries,
        Clock = timeProvider is null || timeProvider == TimeProvider.System ? null : new TimeProviderClock(timeProvider),
    });

    private readonly LastValid _settings = new(options);
    private readonly Dictionary<Guid, UserEntries> _users = [];
    private readonly Lock _gate = new();
    private long _generation;
    private bool _disposed;

    /// <summary>The last valid <c>Auth:Session</c> options — what the scheme and the cache run on.</summary>
    internal SessionAuthenticationOptions Settings => _settings.Value;

    /// <summary>
    /// Resolves <paramref name="token"/>, from the cache when possible. <paramref name="services"/>
    /// is the caller's scope; <see cref="IAuthSource"/> is resolved from it only on a miss.
    /// </summary>
    public ValueTask<Identity> GetAsync(string token, IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(token);
        ArgumentNullException.ThrowIfNull(services);

        var settings = Settings;
        if (settings.CacheDuration <= TimeSpan.Zero)
            return LoadAsync(token, services, cancellationToken);

        Span<char> key = stackalloc char[KeyLength];
        WriteKey(token, key);
        if (_cache.TryGetValue(key, out Identity cached))
        {
            metrics.CacheHit();
            return new ValueTask<Identity>(cached);
        }

        metrics.CacheMiss();
        return LoadAndStoreAsync(token, new string(key), settings, services, cancellationToken);
    }

    /// <summary>
    /// Asks the source again, bypassing the cache, and stores the fresh answer — for a circuit's
    /// authentication refresh, which must not be told what the cache believed a minute ago.
    /// </summary>
    public ValueTask<Identity> RefreshAsync(string token, IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(token);
        ArgumentNullException.ThrowIfNull(services);

        var settings = Settings;
        return settings.CacheDuration <= TimeSpan.Zero
            ? LoadAsync(token, services, cancellationToken)
            : LoadAndStoreAsync(token, Key(token), settings, services, cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask InvalidateTokenAsync(string token, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(token);

        lock (_gate)
        {
            _generation++;
            _cache.Remove(Key(token));
        }

        metrics.TokenInvalidated();
        SessionAuthenticationLog.SessionTokenInvalidated(logger);
        return circuits is null ? ValueTask.CompletedTask : new ValueTask(circuits.RecheckTokenAsync(token, cancellationToken));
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

        metrics.UserInvalidated();
        SessionAuthenticationLog.SessionUserInvalidated(logger, userId);
        return circuits is null ? ValueTask.CompletedTask : new ValueTask(circuits.RecheckUserAsync(userId, cancellationToken));
    }

    /// <summary>The cache key for <paramref name="token"/>: a fixed prefix and the SHA-256 of the token.</summary>
    internal static string Key(string token)
    {
        Span<char> key = stackalloc char[KeyLength];
        WriteKey(token, key);
        return new string(key);
    }

    /// <summary>
    /// Writes <see cref="KeyPrefix"/> and the lowercase hex SHA-256 of the token's UTF-8 bytes into
    /// <paramref name="destination"/> (<see cref="KeyLength"/> characters), without allocating.
    /// </summary>
    private static void WriteKey(string token, Span<char> destination)
    {
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        var maxBytes = Encoding.UTF8.GetMaxByteCount(token.Length);
        byte[]? rented = null;
        var utf8 = maxBytes <= StackTokenBytes
            ? stackalloc byte[StackTokenBytes]
            : (rented = ArrayPool<byte>.Shared.Rent(maxBytes));
        try
        {
            var written = Encoding.UTF8.GetBytes(token, utf8);
            SHA256.HashData(utf8[..written], hash);
        }
        finally
        {
            // It held a session token: cleared before anyone else rents it.
            if (rented is not null)
                ArrayPool<byte>.Shared.Return(rented, clearArray: true);
        }

        KeyPrefix.CopyTo(destination);
        Convert.TryToHexStringLower(hash, destination[KeyPrefix.Length..], out _);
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

    private static ValueTask<Identity> LoadAsync(string token, IServiceProvider services, CancellationToken cancellationToken)
        => new(services.GetRequiredService<IAuthSource>().GetByTokenAsync(token, cancellationToken));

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
            _settings.Dispose();
            foreach (var user in _users.Values)
                user.Source.Dispose();
            _users.Clear();
        }

        _cache.Dispose();
    }

    /// <summary>
    /// The options' current value, updated from <see cref="IOptionsMonitor{TOptions}.OnChange"/> — which
    /// a reload that fails validation never reaches.
    /// </summary>
    private sealed class LastValid : IDisposable
    {
        private readonly IDisposable? _subscription;
        private SessionAuthenticationOptions _value;

        public LastValid(IOptionsMonitor<SessionAuthenticationOptions> monitor)
        {
            _value = monitor.CurrentValue;
            _subscription = monitor.OnChange(value => Volatile.Write(ref _value, value));
        }

        public SessionAuthenticationOptions Value => Volatile.Read(ref _value);

        public void Dispose() => _subscription?.Dispose();
    }

    /// <summary>The app's <see cref="TimeProvider"/> as the cache's clock.</summary>
    private sealed class TimeProviderClock(TimeProvider time) : ISystemClock
    {
        public DateTimeOffset UtcNow => time.GetUtcNow();
    }

    private sealed class UserEntries(Guid id)
    {
        public Guid Id { get; } = id;

        public CancellationTokenSource Source { get; } = new();

        /// <summary>Entries of this user currently handed to the cache. Guarded by <c>_gate</c>.</summary>
        public int Count { get; set; }
    }
}
