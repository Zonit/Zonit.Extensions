using System.Buffers;
using System.ComponentModel;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Zonit.Extensions.Auth;

namespace Zonit.Extensions.Website.Authentication;

/// <summary>
/// HybridCache-backed cache of <c>Session</c> token → <see cref="Identity"/>, in front of
/// <see cref="IAuthSource.GetByTokenAsync"/>.
/// </summary>
/// <remarks>
/// <para><b>Keys.</b> <c>zonit:auth:session:</c> + the lowercase hex SHA-256 of the token. The raw
/// token never reaches the cache: an L2 such as Redis is often shared, monitored and dumped, and
/// a session token in a key is a credential in plain text.</para>
///
/// <para><b>Tags.</b> Every positive entry is tagged <c>zonit:auth:user:{id}</c>, so
/// <see cref="InvalidateUserAsync"/> drops all of a user's sessions in one call.</para>
///
/// <para><b>Why probe-then-set, not one GetOrCreateAsync.</b> The lookup has to run in the
/// request's own DI scope: a consumer's <see cref="IAuthSource"/> is scoped and may depend on
/// request state (the tenant resolved by <c>TenantMiddleware</c>, a <c>DbContext</c>).
/// GetOrCreateAsync coalesces concurrent misses into one factory call, which would run the lookup
/// in whichever request came first and hand its scope to the others — a scope that is disposed as
/// soon as that request ends. Tags are also only known after the lookup, and GetOrCreateAsync
/// takes them up front. So the cache is read with <see cref="HybridCacheEntryFlags.DisableUnderlyingData"/>
/// (an L2 hit is still promoted to L1), and a miss is loaded here and written with
/// <c>SetAsync</c>. The price is that two concurrent first requests with the same token both
/// query the source — exactly what happened on every request before the cache existed.</para>
///
/// <para><b>Unknown tokens</b> are cached for <see cref="SessionAuthenticationOptions.UnknownTokenCacheDuration"/>,
/// in L1 only.</para>
///
/// <para><b>Farms.</b> Invalidation removes the L2 entry and this node's L1 copy. Other nodes'
/// L1 copies are bounded by <see cref="SessionAuthenticationOptions.CacheDuration"/>; HybridCache
/// has no L1 backplane.</para>
/// </remarks>
internal sealed class SessionIdentityCache(
    HybridCache cache,
    IOptionsMonitor<SessionAuthenticationOptions> options) : IAuthSessionCache
{
    internal const string KeyPrefix = "zonit:auth:session:";
    internal const string UserTagPrefix = "zonit:auth:user:";

    /// <summary>Raised after an invalidation, so live circuits on this node can re-check at once.</summary>
    /// <remarks>Arguments: the user id (or <see langword="null"/>) and the token key (or <see langword="null"/>).</remarks>
    public event Action<Guid?, string?>? Invalidated;

    /// <summary>
    /// Resolves <paramref name="token"/>, from the cache when possible. <paramref name="services"/>
    /// is the caller's scope; <see cref="IAuthSource"/> is resolved from it only on a miss.
    /// </summary>
    public async ValueTask<Identity> GetAsync(string token, IServiceProvider services, CancellationToken cancellationToken)
    {
        var settings = options.CurrentValue;
        if (settings.CacheDuration <= TimeSpan.Zero)
            return await LoadAsync(token, services, cancellationToken).ConfigureAwait(false);

        var key = Key(token);
        var cached = await cache.GetOrCreateAsync<CachedSession?>(
            key,
            static _ => ValueTask.FromResult<CachedSession?>(null),
            ProbeOptions(settings.CacheDuration),
            tags: null,
            cancellationToken).ConfigureAwait(false);

        if (cached is not null)
            return cached.Identity;

        return await LoadAndStoreAsync(token, key, settings, services, replace: false, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Asks the source again, bypassing the cache, and stores the fresh answer — for the circuit
    /// revalidation, which must not be told what the cache believed a minute ago.
    /// </summary>
    public ValueTask<Identity> RefreshAsync(string token, IServiceProvider services, CancellationToken cancellationToken)
    {
        var settings = options.CurrentValue;
        return settings.CacheDuration <= TimeSpan.Zero
            ? LoadAsync(token, services, cancellationToken)
            : LoadAndStoreAsync(token, Key(token), settings, services, replace: true, cancellationToken);
    }

    /// <inheritdoc />
    public async ValueTask InvalidateTokenAsync(string token, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(token);
        var key = Key(token);
        await cache.RemoveAsync(key, cancellationToken).ConfigureAwait(false);
        Invalidated?.Invoke(null, key);
    }

    /// <inheritdoc />
    public async ValueTask InvalidateUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        await cache.RemoveByTagAsync(UserTag(userId), cancellationToken).ConfigureAwait(false);
        Invalidated?.Invoke(userId, null);
    }

    /// <summary>The cache key for <paramref name="token"/>: a fixed prefix and the SHA-256 of the token.</summary>
    internal static string Key(string token)
    {
        var bytes = Encoding.UTF8.GetBytes(token);
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(bytes, hash);
        return KeyPrefix + Convert.ToHexStringLower(hash);
    }

    internal static string UserTag(Guid userId) => UserTagPrefix + userId.ToString("N");

    private static async ValueTask<Identity> LoadAsync(string token, IServiceProvider services, CancellationToken cancellationToken)
        => await services.GetRequiredService<IAuthSource>().GetByTokenAsync(token, cancellationToken).ConfigureAwait(false);

    private async ValueTask<Identity> LoadAndStoreAsync(
        string token, string key, SessionAuthenticationOptions settings, IServiceProvider services, bool replace,
        CancellationToken cancellationToken)
    {
        var identity = await LoadAsync(token, services, cancellationToken).ConfigureAwait(false);

        if (identity.HasValue)
        {
            await cache.SetAsync(
                key,
                new CachedSession(identity),
                new HybridCacheEntryOptions
                {
                    Expiration = settings.CacheDuration,
                    LocalCacheExpiration = settings.CacheDuration,
                },
                [UserTag(identity.Id)],
                cancellationToken).ConfigureAwait(false);
        }
        else if (settings.UnknownTokenCacheDuration > TimeSpan.Zero)
        {
            await cache.SetAsync(
                key,
                CachedSession.Unknown,
                new HybridCacheEntryOptions
                {
                    Expiration = settings.UnknownTokenCacheDuration,
                    LocalCacheExpiration = settings.UnknownTokenCacheDuration,
                    Flags = HybridCacheEntryFlags.DisableDistributedCacheWrite,
                },
                tags: null,
                cancellationToken).ConfigureAwait(false);
        }
        else if (replace)
        {
            // Nothing to store, but an entry from before the token died must not outlive it.
            await cache.RemoveAsync(key, cancellationToken).ConfigureAwait(false);
        }

        return identity;
    }

    // Read-only: never calls a factory and never writes L2; an L2 hit is still copied into L1 with
    // the configured lifetime.
    private static HybridCacheEntryOptions ProbeOptions(TimeSpan duration) => new()
    {
        Expiration = duration,
        LocalCacheExpiration = duration,
        Flags = HybridCacheEntryFlags.DisableUnderlyingData | HybridCacheEntryFlags.DisableDistributedCacheWrite,
    };
}

/// <summary>
/// The cached value: an <see cref="Identity"/>, or <see cref="Identity.Empty"/> for an unknown
/// token. Sealed and <c>[ImmutableObject(true)]</c>, so HybridCache hands out the L1 instance
/// instead of deserializing a copy on every hit.
/// </summary>
[ImmutableObject(true)]
internal sealed class CachedSession(Identity identity)
{
    public static CachedSession Unknown { get; } = new(Identity.Empty);

    public Identity Identity { get; } = identity;
}

/// <summary>
/// AOT-safe serializer for <see cref="CachedSession"/>: the payload is the <see cref="Identity"/>
/// in its own JSON shape, written and read by <see cref="IdentityJsonConverter"/> directly on a
/// <see cref="Utf8JsonWriter"/> / <see cref="Utf8JsonReader"/>. HybridCache's default serializer is
/// reflection-based <c>JsonSerializer</c>, which a trimmed app cannot use.
/// </summary>
internal sealed class CachedSessionSerializer : IHybridCacheSerializer<CachedSession>
{
    private static readonly IdentityJsonConverter Converter = new();
    private static readonly JsonSerializerOptions Options = new();

    public CachedSession Deserialize(ReadOnlySequence<byte> source)
    {
        var reader = new Utf8JsonReader(source);
        if (!reader.Read())
            return CachedSession.Unknown;

        var identity = Converter.Read(ref reader, typeof(Identity), Options);
        return identity.HasValue ? new CachedSession(identity) : CachedSession.Unknown;
    }

    public void Serialize(CachedSession value, IBufferWriter<byte> target)
    {
        using var writer = new Utf8JsonWriter(target);
        Converter.Write(writer, value.Identity, Options);
        writer.Flush();
    }
}
