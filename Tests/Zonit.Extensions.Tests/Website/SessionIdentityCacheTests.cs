using System.Diagnostics.Metrics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Zonit.Extensions.Auth;
using Zonit.Extensions.Tests.Infrastructure;
using Zonit.Extensions.Website;
using Zonit.Extensions.Website.Authentication;

namespace Zonit.Extensions.Tests.Website;

/// <summary>The in-memory token → Identity cache in front of <see cref="IAuthSource"/>.</summary>
public class SessionIdentityCacheTests
{
    private static Dictionary<string, string?> Settings(string? cache = null, string? unknown = null)
    {
        var settings = new Dictionary<string, string?>();
        if (cache is not null) settings["Auth:Session:CacheDuration"] = cache;
        if (unknown is not null) settings["Auth:Session:UnknownTokenCacheDuration"] = unknown;
        return settings;
    }

    private static async Task<string> WhoAmI(WebsiteTestHost host, string token)
    {
        using var response = await host.GetAsync("/api/whoami", token);
        return await response.Content.ReadAsStringAsync();
    }

    [Fact]
    public async Task Repeated_requests_with_the_same_token_call_IAuthSource_once()
    {
        await using var host = await WebsiteTestHost.StartAsync();
        host.Auth.Add("token-1", CountingAuthSource.User(name: "Alice"));

        Assert.Equal("Alice", await WhoAmI(host, "token-1"));
        Assert.Equal("Alice", await WhoAmI(host, "token-1"));
        Assert.Equal("Alice", await WhoAmI(host, "token-1"));

        Assert.Equal(1, host.Auth.Lookups);
    }

    [Fact]
    public async Task Different_tokens_are_cached_separately()
    {
        await using var host = await WebsiteTestHost.StartAsync();
        host.Auth.Add("token-a", CountingAuthSource.User(name: "Alice"));
        host.Auth.Add("token-b", CountingAuthSource.User(name: "Bob"));

        Assert.Equal("Alice", await WhoAmI(host, "token-a"));
        Assert.Equal("Bob", await WhoAmI(host, "token-b"));
        Assert.Equal("Alice", await WhoAmI(host, "token-a"));

        Assert.Equal(2, host.Auth.Lookups);
    }

    [Fact]
    public async Task Zero_CacheDuration_calls_IAuthSource_on_every_request()
    {
        await using var host = await WebsiteTestHost.StartAsync(configuration: Settings(cache: "00:00:00"));
        host.Auth.Add("token-1", CountingAuthSource.User());

        await WhoAmI(host, "token-1");
        await WhoAmI(host, "token-1");

        Assert.Equal(2, host.Auth.Lookups);
    }

    [Fact]
    public async Task CacheDuration_change_applies_without_a_restart()
    {
        await using var host = await WebsiteTestHost.StartAsync();
        host.Auth.Add("token-1", CountingAuthSource.User());
        await WhoAmI(host, "token-1");
        await WhoAmI(host, "token-1");
        Assert.Equal(1, host.Auth.Lookups);

        // appsettings edit → reload → the next lookup reads the new value.
        host.App.Configuration["Auth:Session:CacheDuration"] = "00:00:00";
        ((IConfigurationRoot)host.App.Configuration).Reload();

        await WhoAmI(host, "token-1");
        await WhoAmI(host, "token-1");
        Assert.Equal(3, host.Auth.Lookups);
    }

    [Fact]
    public async Task Expired_entry_is_looked_up_again()
    {
        await using var host = await WebsiteTestHost.StartAsync(configuration: Settings(cache: "00:00:00.200"));
        host.Auth.Add("token-1", CountingAuthSource.User());

        await WhoAmI(host, "token-1");
        await WhoAmI(host, "token-1");
        Assert.Equal(1, host.Auth.Lookups);

        await Task.Delay(600);

        await WhoAmI(host, "token-1");
        Assert.Equal(2, host.Auth.Lookups);
    }

    [Fact]
    public async Task InvalidateTokenAsync_forces_the_next_request_to_look_up_again()
    {
        await using var host = await WebsiteTestHost.StartAsync();
        var user = CountingAuthSource.User(name: "Alice");
        host.Auth.Add("token-1", user);
        Assert.Equal("Alice", await WhoAmI(host, "token-1"));

        // Sign-out: the plug-in deletes the session row, then tells the kernel.
        host.Auth.Remove("token-1");
        Assert.Equal("Alice", await WhoAmI(host, "token-1")); // still cached
        await host.Services.GetRequiredService<IAuthSessionCache>().InvalidateTokenAsync("token-1");

        Assert.Equal("anonymous", await WhoAmI(host, "token-1"));
        Assert.Equal(2, host.Auth.Lookups);
    }

    [Fact]
    public async Task InvalidateUserAsync_drops_every_session_of_that_user_and_no_other()
    {
        await using var host = await WebsiteTestHost.StartAsync();
        var alice = Guid.NewGuid();
        host.Auth.Add("alice-laptop", CountingAuthSource.User(alice, "Alice"));
        host.Auth.Add("alice-phone", CountingAuthSource.User(alice, "Alice"));
        host.Auth.Add("bob", CountingAuthSource.User(name: "Bob"));
        await WhoAmI(host, "alice-laptop");
        await WhoAmI(host, "alice-phone");
        await WhoAmI(host, "bob");
        Assert.Equal(3, host.Auth.Lookups);

        // Role change: the source now answers with the new name/roles…
        host.Auth.Add("alice-laptop", CountingAuthSource.User(alice, "Alice Admin"));
        host.Auth.Add("alice-phone", CountingAuthSource.User(alice, "Alice Admin"));
        await host.Services.GetRequiredService<IAuthSessionCache>().InvalidateUserAsync(alice);

        // …and both of Alice's sessions see it at once; Bob's entry is untouched.
        Assert.Equal("Alice Admin", await WhoAmI(host, "alice-laptop"));
        Assert.Equal("Alice Admin", await WhoAmI(host, "alice-phone"));
        Assert.Equal("Bob", await WhoAmI(host, "bob"));
        Assert.Equal(5, host.Auth.Lookups);
    }

    [Fact]
    public async Task Unknown_token_is_cached_briefly()
    {
        await using var host = await WebsiteTestHost.StartAsync();

        Assert.Equal("anonymous", await WhoAmI(host, "stale-cookie"));
        Assert.Equal("anonymous", await WhoAmI(host, "stale-cookie"));

        Assert.Equal(1, host.Auth.Lookups);
    }

    [Fact]
    public async Task Unknown_token_caching_can_be_turned_off()
    {
        await using var host = await WebsiteTestHost.StartAsync(configuration: Settings(unknown: "00:00:00"));

        await WhoAmI(host, "stale-cookie");
        await WhoAmI(host, "stale-cookie");

        Assert.Equal(2, host.Auth.Lookups);
    }

    [Fact]
    public async Task InvalidateTokenAsync_clears_a_cached_unknown_answer()
    {
        // A pre-authentication token upgraded after two-factor starts resolving to a user.
        await using var host = await WebsiteTestHost.StartAsync();
        Assert.Equal("anonymous", await WhoAmI(host, "pre-auth"));

        host.Auth.Add("pre-auth", CountingAuthSource.User(name: "Alice"));
        await host.Services.GetRequiredService<IAuthSessionCache>().InvalidateTokenAsync("pre-auth");

        Assert.Equal("Alice", await WhoAmI(host, "pre-auth"));
    }

    [Fact]
    public async Task Source_failure_is_not_cached_and_leaves_the_cached_session_alone()
    {
        using var direct = Direct();
        var (cache, services, source) = direct;
        var alice = CountingAuthSource.User(name: "Alice");
        source.Add("alice", alice);
        await cache.GetAsync("alice", services, default);

        // The store goes down. A circuit's refresh, which skips the cache, fails...
        source.Failure = new TimeoutException("user store timed out");
        await Assert.ThrowsAsync<TimeoutException>(() => cache.RefreshAsync("alice", services, default).AsTask());

        // ...and the session it could not re-check is still cached for requests and reconnects.
        Assert.Equal(alice.Id, (await cache.GetAsync("alice", services, default)).Id);

        // A token that failed is not remembered as unknown: the next lookup asks again.
        await Assert.ThrowsAsync<TimeoutException>(() => cache.GetAsync("bob", services, default).AsTask());
        source.Failure = null;
        source.Add("bob", CountingAuthSource.User(name: "Bob"));
        Assert.True((await cache.GetAsync("bob", services, default)).HasValue);
    }

    [Theory]
    [InlineData("s3cr3t-session-token")]
    [InlineData("żółw-ключ-\U0001F511")]   // multi-byte UTF-8
    [InlineData(null)]                       // longer than the stack buffer: hashed from a pooled one
    public void Cache_key_is_the_SHA256_of_the_token_never_the_token(string? token)
    {
        token ??= string.Concat(Enumerable.Repeat("long-token-", 200));
        var key = SessionIdentityCache.Key(token);

        var expected = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        Assert.Equal(SessionIdentityCache.KeyPrefix + expected, key);
        Assert.Equal(SessionIdentityCache.KeyLength, key.Length);
        Assert.DoesNotContain(token, key, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]   // nobody listens: the instruments are skipped on Enabled
    [InlineData(true)]    // a listener records every lookup: the tag is passed on the stack
    public async Task Cache_hit_allocates_nothing(bool measured)
    {
        using var direct = Direct();
        using var recorder = measured ? new MeasurementRecorder(direct.Meters, keep: false) : null;
        var (cache, services, source) = direct;
        const string token = "q8Jm3nV7tY2xK9pL4sR6wE1uI0oP5aZcB7dF3gH2jKs";   // 32 random bytes, base64url
        source.Add(token, CountingAuthSource.User());
        Assert.True((await cache.GetAsync(token, services, default)).HasValue);   // stored
        for (var i = 0; i < 1_000; i++)
            await cache.GetAsync(token, services, default);                        // warmed up

        // A hit completes synchronously, so nothing below leaves this thread.
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 10_000; i++)
        {
            var lookup = cache.GetAsync(token, services, default);
            Assert.True(lookup.IsCompletedSuccessfully);
            await lookup;
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.Equal(1, source.Lookups);
        if (recorder is not null)
            Assert.Equal(1 + 1_000 + 10_000, recorder.Total);   // the miss, the warm-up, the measured hits
    }

    [Fact]
    public async Task Lookups_are_counted_as_hit_or_miss()
    {
        await using var host = await WebsiteTestHost.StartAsync();
        using var recorder = new MeasurementRecorder(host.Services.GetRequiredService<IMeterFactory>());
        host.Auth.Add("alice", CountingAuthSource.User());

        await WhoAmI(host, "alice");     // miss
        await WhoAmI(host, "alice");     // hit
        await WhoAmI(host, "alice");     // hit
        await WhoAmI(host, "nobody");    // miss (unknown, cached briefly)
        await WhoAmI(host, "nobody");    // hit

        const string lookups = SessionAuthenticationMetrics.CacheLookups;
        Assert.Equal(3, recorder.Sum(lookups, SessionAuthenticationMetrics.ResultTag, "hit"));
        Assert.Equal(2, recorder.Sum(lookups, SessionAuthenticationMetrics.ResultTag, "miss"));
        Assert.Equal(2, host.Auth.Lookups);
    }

    [Fact]
    public async Task Lookups_are_not_counted_while_the_cache_is_off()
    {
        await using var host = await WebsiteTestHost.StartAsync(configuration: Settings(cache: "00:00:00"));
        using var recorder = new MeasurementRecorder(host.Services.GetRequiredService<IMeterFactory>());
        host.Auth.Add("alice", CountingAuthSource.User());

        await WhoAmI(host, "alice");
        await WhoAmI(host, "alice");

        Assert.Equal(0, recorder.Sum(SessionAuthenticationMetrics.CacheLookups));
        Assert.Equal(2, host.Auth.Lookups);
    }

    [Fact]
    public async Task Invalidations_are_counted_by_kind_and_logged_without_the_token()
    {
        var logs = new LogCollector();
        await using var host = await WebsiteTestHost.StartAsync(services: s => logs.AddTo(s));
        using var recorder = new MeasurementRecorder(host.Services.GetRequiredService<IMeterFactory>());
        var invalidation = host.Services.GetRequiredService<IAuthSessionCache>();
        var alice = CountingAuthSource.User();
        const string token = "secret-session-token";

        await invalidation.InvalidateTokenAsync(token);
        await invalidation.InvalidateUserAsync(alice.Id);
        await invalidation.InvalidateUserAsync(alice.Id);

        const string invalidations = SessionAuthenticationMetrics.CacheInvalidations;
        Assert.Equal(1, recorder.Sum(invalidations, SessionAuthenticationMetrics.InvalidationKindTag, "token"));
        Assert.Equal(2, recorder.Sum(invalidations, SessionAuthenticationMetrics.InvalidationKindTag, "user"));

        var byToken = Assert.Single(logs.WithEventId(1111));
        Assert.Equal(LogLevel.Debug, byToken.Level);
        Assert.Equal(2, logs.WithEventId(1112).Count);
        Assert.Contains(alice.Id.ToString(), logs.WithEventId(1112)[0].Message);
        Assert.DoesNotContain(logs.Entries, e => e.Message.Contains(token, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Instruments_have_the_documented_names_and_units()
    {
        await using var host = await WebsiteTestHost.StartAsync();
        using var recorder = new MeasurementRecorder(host.Services.GetRequiredService<IMeterFactory>());
        host.Services.GetRequiredService<SessionAuthenticationMetrics>();   // created on first use

        var instruments = recorder.Instruments.ToDictionary(i => i.Name, i => i.Unit);

        Assert.Equal(new Dictionary<string, string?>
        {
            ["zonit.website.session_cache.lookups"] = "{lookup}",
            ["zonit.website.session_cache.invalidations"] = "{invalidation}",
            ["zonit.website.circuit.refreshes"] = "{refresh}",
        }, instruments);
        Assert.All(recorder.Instruments, i => Assert.Equal("Zonit.Extensions.Website", i.Meter.Name));
    }

    [Fact]
    public async Task Cache_expiry_follows_the_apps_TimeProvider()
    {
        var clock = new ManualClock();
        using var direct = Direct(cacheDuration: TimeSpan.FromMinutes(1), timeProvider: clock);
        var (cache, services, source) = direct;
        source.Add("alice", CountingAuthSource.User());

        await cache.GetAsync("alice", services, default);
        clock.Advance(TimeSpan.FromSeconds(59));
        await cache.GetAsync("alice", services, default);
        Assert.Equal(1, source.Lookups);

        clock.Advance(TimeSpan.FromSeconds(2));
        await cache.GetAsync("alice", services, default);
        Assert.Equal(2, source.Lookups);
    }

    [Fact]
    public async Task App_IMemoryCache_with_a_SizeLimit_does_not_affect_the_session_cache()
    {
        // Entries without a Size throw on a size-limited IMemoryCache; the session cache keeps
        // its own, so an app that limits its cache loses neither sign-in nor caching.
        await using var host = await WebsiteTestHost.StartAsync(
            services: s => s.AddMemoryCache(o => o.SizeLimit = 1));
        host.Auth.Add("token-1", CountingAuthSource.User(name: "Alice"));

        Assert.Equal("Alice", await WhoAmI(host, "token-1"));
        Assert.Equal("Alice", await WhoAmI(host, "token-1"));
        Assert.Equal(1, host.Auth.Lookups);
    }

    [Fact]
    public void AddWebsite_registers_no_HybridCache()
    {
        var services = new ServiceCollection();
        services.AddWebsite();

        Assert.DoesNotContain(services, d => d.ServiceType.FullName == "Microsoft.Extensions.Caching.Hybrid.HybridCache");
    }

    // ---- Per-user cancellation sources: created on demand, never leaked ----

    [Fact]
    public async Task InvalidateUserAsync_disposes_and_drops_the_users_source()
    {
        using var direct = Direct();
        var (cache, services, source) = direct;
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        source.Add("alice-1", CountingAuthSource.User(alice)).Add("alice-2", CountingAuthSource.User(alice));
        source.Add("bob", CountingAuthSource.User(bob));
        await cache.GetAsync("alice-1", services, default);
        await cache.GetAsync("alice-2", services, default);
        await cache.GetAsync("bob", services, default);
        Assert.Equal(2, cache.TrackedUsers);

        await cache.InvalidateUserAsync(alice);

        Assert.Equal(1, cache.TrackedUsers);
        cache.RemoveExpired();
        await Eventually(() => cache.CachedEntries == 1);
        Assert.Equal(1, cache.TrackedUsers);
    }

    [Fact]
    public async Task Source_is_dropped_when_the_users_last_entry_expires()
    {
        using var direct = Direct(cacheDuration: TimeSpan.FromMilliseconds(100));
        var (cache, services, source) = direct;
        var alice = Guid.NewGuid();
        source.Add("alice-1", CountingAuthSource.User(alice)).Add("alice-2", CountingAuthSource.User(alice));
        await cache.GetAsync("alice-1", services, default);
        await cache.GetAsync("alice-2", services, default);
        Assert.Equal(1, cache.TrackedUsers);

        await Task.Delay(300);
        cache.RemoveExpired();

        await Eventually(() => cache.TrackedUsers == 0);
        Assert.Equal(0, cache.CachedEntries);
    }

    [Fact]
    public async Task Source_survives_while_the_user_has_entries_left()
    {
        using var direct = Direct();
        var (cache, services, source) = direct;
        var alice = Guid.NewGuid();
        source.Add("alice-1", CountingAuthSource.User(alice)).Add("alice-2", CountingAuthSource.User(alice));
        await cache.GetAsync("alice-1", services, default);
        await cache.GetAsync("alice-2", services, default);

        await cache.InvalidateTokenAsync("alice-1");
        await Eventually(() => cache.CachedEntries == 1);

        // One entry left: the source is still in use, and invalidating the user still reaches it.
        Assert.Equal(1, cache.TrackedUsers);
        await cache.InvalidateUserAsync(alice);
        await cache.GetAsync("alice-2", services, default);
        Assert.Equal(3, source.Lookups);
    }

    [Fact]
    public async Task A_user_cached_again_after_invalidation_gets_a_fresh_source()
    {
        using var direct = Direct();
        var (cache, services, source) = direct;
        var alice = Guid.NewGuid();
        source.Add("alice", CountingAuthSource.User(alice));
        await cache.GetAsync("alice", services, default);
        await cache.InvalidateUserAsync(alice);

        await cache.GetAsync("alice", services, default);
        await cache.GetAsync("alice", services, default);

        Assert.Equal(2, source.Lookups); // cached again after the invalidation
        Assert.Equal(1, cache.TrackedUsers);
    }

    [Fact]
    public async Task Tracked_users_never_outnumber_cached_entries_at_capacity()
    {
        using var direct = Direct(maxEntries: 3);
        var (cache, services, source) = direct;
        for (var i = 0; i < 10; i++)
            source.Add($"token-{i}", CountingAuthSource.User());

        // Past the bound the answer is still returned, only not cached.
        for (var i = 0; i < 10; i++)
            Assert.True((await cache.GetAsync($"token-{i}", services, default)).HasValue);

        await Eventually(() => cache.TrackedUsers == cache.CachedEntries);
        Assert.InRange(cache.CachedEntries, 0, 3);
    }

    [Fact]
    public async Task Answer_read_before_an_invalidation_is_not_cached()
    {
        var gate = new TaskCompletionSource<Identity>(TaskCreationOptions.RunContinuationsAsynchronously);
        var alice = CountingAuthSource.User(name: "Alice");
        var source = new GatedAuthSource(gate.Task);
        using var services = new ServiceCollection()
            .AddSingleton<IAuthSource>(source)
            .BuildServiceProvider();
        using var cache = NewCache(Monitor(new SessionAuthenticationOptions()));

        // The lookup starts, the user's roles change and the plug-in invalidates, then the
        // (now stale) answer arrives.
        var inFlight = cache.GetAsync("alice", services, default).AsTask();
        await cache.InvalidateUserAsync(alice.Id);
        gate.SetResult(alice);
        Assert.Equal(alice.Id, (await inFlight).Id);

        await cache.GetAsync("alice", services, default);
        Assert.Equal(2, source.Lookups);
        Assert.Equal(0, cache.TrackedUsers);
    }

    private static DirectCache Direct(
        TimeSpan? cacheDuration = null, int maxEntries = SessionIdentityCache.MaxEntries, TimeProvider? timeProvider = null)
    {
        var source = new CountingAuthSource();
        var services = new ServiceCollection().AddSingleton<IAuthSource>(source).AddMetrics().BuildServiceProvider();
        var options = new SessionAuthenticationOptions();
        if (cacheDuration is { } duration)
            options.CacheDuration = duration;
        var cache = NewCache(Monitor(options), timeProvider, maxEntries, services.GetRequiredService<IMeterFactory>());
        return new DirectCache(cache, services, source);
    }

    internal static SessionIdentityCache NewCache(
        IOptionsMonitor<SessionAuthenticationOptions> options,
        TimeProvider? timeProvider = null,
        int maxEntries = SessionIdentityCache.MaxEntries,
        IMeterFactory? meters = null)
        => new(options,
            new SessionAuthenticationMetrics(meters ?? new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<IMeterFactory>()),
            NullLogger<SessionIdentityCache>.Instance,
            timeProvider,
            maxEntries);

    private static IOptionsMonitor<SessionAuthenticationOptions> Monitor(SessionAuthenticationOptions options)
        => new ServiceCollection()
            .AddOptions()
            .AddSingleton<IOptionsFactory<SessionAuthenticationOptions>>(new FixedFactory(options))
            .BuildServiceProvider()
            .GetRequiredService<IOptionsMonitor<SessionAuthenticationOptions>>();

    /// <summary>Eviction callbacks run on the thread pool; wait for their effect.</summary>
    private static async Task Eventually(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
            await Task.Delay(20);
        Assert.True(condition());
    }

    private sealed record DirectCache(SessionIdentityCache Cache, ServiceProvider Services, CountingAuthSource Source) : IDisposable
    {
        /// <summary>The cache's meter factory: what a <see cref="MeasurementRecorder"/> listens to.</summary>
        public IMeterFactory Meters => Services.GetRequiredService<IMeterFactory>();

        public void Dispose()
        {
            Cache.Dispose();
            Services.Dispose();
        }
    }

    private sealed class ManualClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }

    private sealed class FixedFactory(SessionAuthenticationOptions options) : IOptionsFactory<SessionAuthenticationOptions>
    {
        public SessionAuthenticationOptions Create(string name) => options;
    }

    private sealed class GatedAuthSource(Task<Identity> answer) : IAuthSource
    {
        private int _lookups;

        public int Lookups => Volatile.Read(ref _lookups);

        public Task<Identity> GetByTokenAsync(string token, CancellationToken cancellationToken = default)
            => Interlocked.Increment(ref _lookups) == 1 ? answer : Task.FromResult(Identity.Empty);

        public Task<UserModel?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult<UserModel?>(null);
    }

    [Fact]
    public void AddWebsite_replaces_the_no_op_invalidation_even_after_AddAuthExtension()
    {
        var services = new ServiceCollection();
        services.AddAuthExtension();
        using (var auth = services.BuildServiceProvider())
            Assert.IsType<NullAuthSessionCache>(auth.GetRequiredService<IAuthSessionCache>());

        services.AddWebsite();

        using var provider = services.BuildServiceProvider();
        Assert.IsType<SessionIdentityCache>(provider.GetRequiredService<IAuthSessionCache>());
    }
}
