using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Zonit.Extensions.Auth;
using Zonit.Extensions.Tests.Infrastructure;
using Zonit.Extensions.Website.Authentication;

namespace Zonit.Extensions.Tests.Website;

/// <summary>The HybridCache-backed token → Identity cache in front of <see cref="IAuthSource"/>.</summary>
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
    public void Cache_key_is_the_SHA256_of_the_token_never_the_token()
    {
        const string token = "s3cr3t-session-token";
        var key = SessionIdentityCache.Key(token);

        var expected = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        Assert.Equal(SessionIdentityCache.KeyPrefix + expected, key);
        Assert.DoesNotContain(token, key, StringComparison.Ordinal);
    }

    [Fact]
    public void Serializer_round_trips_a_hydrated_identity_and_an_unknown_answer()
    {
        var serializer = new CachedSessionSerializer();
        var identity = CountingAuthSource.User(name: "Alice", roles: ["admin"], permissions: ["orders.read", "orders.*"]);

        var copy = RoundTrip(serializer, new CachedSession(identity)).Identity;
        Assert.Equal(identity.Id, copy.Id);
        Assert.Equal("Alice", copy.Name.Value);
        Assert.Equal(identity.Roles.ToArray(), copy.Roles.ToArray());
        Assert.Equal(identity.Permissions.ToArray(), copy.Permissions.ToArray());

        Assert.False(RoundTrip(serializer, CachedSession.Unknown).Identity.HasValue);
    }

    private static CachedSession RoundTrip(CachedSessionSerializer serializer, CachedSession value)
    {
        var buffer = new ArrayBufferWriter<byte>();
        serializer.Serialize(value, buffer);
        return serializer.Deserialize(new ReadOnlySequence<byte>(buffer.WrittenMemory));
    }

    [Fact]
    public void App_provided_HybridCache_is_kept()
    {
        var services = new ServiceCollection();
        var own = new UnusedHybridCache();
        services.AddSingleton<HybridCache>(own);

        services.AddWebsite();

        Assert.Single(services, d => d.ServiceType == typeof(HybridCache));
        using var provider = services.BuildServiceProvider();
        Assert.Same(own, provider.GetRequiredService<HybridCache>());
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

    private sealed class UnusedHybridCache : HybridCache
    {
        public override ValueTask<T> GetOrCreateAsync<TState, T>(string key, TState state, Func<TState, CancellationToken, ValueTask<T>> factory,
            HybridCacheEntryOptions? options = null, IEnumerable<string>? tags = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public override ValueTask SetAsync<T>(string key, T value, HybridCacheEntryOptions? options = null, IEnumerable<string>? tags = null,
            CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public override ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public override ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }
}
