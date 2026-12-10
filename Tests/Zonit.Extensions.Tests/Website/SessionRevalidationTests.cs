using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Zonit.Extensions.Auth;
using Zonit.Extensions.Auth.Repositories;
using Zonit.Extensions.Tests.Infrastructure;
using Zonit.Extensions.Website;
using Zonit.Extensions.Website.Authentication;

namespace Zonit.Extensions.Tests.Website;

/// <summary>
/// Interactive server circuits re-check their Session token: revoked sessions sign out, changed
/// roles re-render, nothing else notifies.
/// </summary>
public class SessionRevalidationTests
{
    private const string Token = "circuit-token";

    private sealed class TestCircuit : IAsyncDisposable
    {
        private readonly ServiceProvider _root;
        private readonly AsyncServiceScope _scope;

        public TestCircuit(Action<SessionAuthenticationOptions>? configure, string? cookie)
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<IAuthSource>(Auth);
            services.AddSingleton<TimeProvider>(Time);
            if (configure is not null)
                services.Configure(configure);
            services.AddWebsite();

            var http = new DefaultHttpContext();
            if (cookie is not null)
                http.Request.Headers.Cookie = $"{AuthExtensions.SessionCookieName}={cookie}";
            services.AddSingleton<IHttpContextAccessor>(new FixedHttpContextAccessor(http));

            _root = services.BuildServiceProvider();
            _scope = _root.CreateAsyncScope();
            Handler = _scope.ServiceProvider.GetServices<CircuitHandler>().OfType<SessionRevalidationCircuitHandler>().Single();
            Repository = _scope.ServiceProvider.GetRequiredService<IAuthenticatedRepository>();
            State = _scope.ServiceProvider.GetRequiredService<AuthenticationStateProvider>();
            State.AuthenticationStateChanged += _ => Interlocked.Increment(ref _notifications);
            Cache = _root.GetRequiredService<IAuthSessionCache>();
        }

        public CountingAuthSource Auth { get; } = new();
        public FakeTimeProvider Time { get; } = new();
        public SessionRevalidationCircuitHandler Handler { get; }
        public IAuthenticatedRepository Repository { get; }
        public AuthenticationStateProvider State { get; }
        public IAuthSessionCache Cache { get; }

        private int _notifications;
        public int Notifications => Volatile.Read(ref _notifications);

        public async Task<ClaimsPrincipal> UserAsync() => (await State.GetAuthenticationStateAsync()).User;

        /// <summary>Signs <paramref name="identity"/> in as the prerender/hydration would, then connects.</summary>
        public async Task ConnectAsync(Identity identity)
        {
            Auth.Add(Token, identity);
            Repository.Initialize(identity);
            await Handler.OnConnectionUpAsync(null!, CancellationToken.None);
            Auth.ResetCount();
            Interlocked.Exchange(ref _notifications, 0);
        }

        public async ValueTask DisposeAsync()
        {
            await _scope.DisposeAsync();
            await _root.DisposeAsync();
        }
    }

    private sealed class FixedHttpContextAccessor(HttpContext context) : IHttpContextAccessor
    {
        public HttpContext? HttpContext { get; set; } = context;
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
            await Task.Delay(10);
        Assert.True(condition(), "condition was not met in time");
    }

    [Fact]
    public async Task Revoked_session_signs_the_circuit_out()
    {
        await using var circuit = new TestCircuit(null, Token);
        await circuit.ConnectAsync(CountingAuthSource.User(name: "Alice"));

        circuit.Auth.Remove(Token);
        var outcome = await circuit.Handler.RevalidateAsync(CancellationToken.None);

        Assert.Equal(RevalidationOutcome.SignedOut, outcome);
        Assert.False(circuit.Repository.Current.HasValue);
        Assert.False((await circuit.UserAsync()).Identity?.IsAuthenticated);
        Assert.Equal(1, circuit.Notifications);
    }

    [Fact]
    public async Task Changed_roles_are_applied_and_notified()
    {
        await using var circuit = new TestCircuit(null, Token);
        var id = Guid.NewGuid();
        await circuit.ConnectAsync(CountingAuthSource.User(id, "Alice"));

        circuit.Auth.Add(Token, CountingAuthSource.User(id, "Alice", roles: ["admin"], permissions: ["orders.read"]));
        var outcome = await circuit.Handler.RevalidateAsync(CancellationToken.None);

        Assert.Equal(RevalidationOutcome.Updated, outcome);
        var user = await circuit.UserAsync();
        Assert.True(user.IsInRole("admin"));
        Assert.Equal(1, circuit.Notifications);
    }

    [Fact]
    public async Task Unchanged_identity_does_not_notify()
    {
        await using var circuit = new TestCircuit(null, Token);
        var id = Guid.NewGuid();
        await circuit.ConnectAsync(CountingAuthSource.User(id, "Alice", roles: ["admin", "editor"]));

        // Same snapshot, roles in a different order: not a change.
        circuit.Auth.Add(Token, CountingAuthSource.User(id, "Alice", roles: ["editor", "admin"]));
        var outcome = await circuit.Handler.RevalidateAsync(CancellationToken.None);

        Assert.Equal(RevalidationOutcome.Unchanged, outcome);
        Assert.Equal(0, circuit.Notifications);
        Assert.Equal(1, circuit.Auth.Lookups);
    }

    [Fact]
    public async Task Token_now_belonging_to_another_user_signs_out_instead_of_switching()
    {
        await using var circuit = new TestCircuit(null, Token);
        await circuit.ConnectAsync(CountingAuthSource.User(name: "Alice"));

        circuit.Auth.Add(Token, CountingAuthSource.User(name: "Mallory"));
        var outcome = await circuit.Handler.RevalidateAsync(CancellationToken.None);

        Assert.Equal(RevalidationOutcome.SignedOut, outcome);
        Assert.False(circuit.Repository.Current.HasValue);
    }

    [Fact]
    public async Task Source_failure_keeps_the_identity()
    {
        await using var circuit = new TestCircuit(null, Token);
        await circuit.ConnectAsync(CountingAuthSource.User(name: "Alice"));

        circuit.Auth.Failure = new TimeoutException("database down");
        var outcome = await circuit.Handler.RevalidateAsync(CancellationToken.None);

        Assert.Equal(RevalidationOutcome.Failed, outcome);
        Assert.Equal("Alice", circuit.Repository.Current.Name.Value);
        Assert.Equal(0, circuit.Notifications);
    }

    [Fact]
    public async Task Revalidation_bypasses_the_cache_and_stores_the_fresh_answer()
    {
        await using var circuit = new TestCircuit(null, Token);
        var id = Guid.NewGuid();
        await circuit.ConnectAsync(CountingAuthSource.User(id, "Alice"));
        var cache = (SessionIdentityCache)circuit.Cache;

        // Warm the cache as an HTTP request would, then change the source behind it.
        using var services = new ServiceCollection().AddSingleton<IAuthSource>(circuit.Auth).BuildServiceProvider();
        await cache.GetAsync(Token, services, CancellationToken.None);
        circuit.Auth.Add(Token, CountingAuthSource.User(id, "Alice", roles: ["admin"]));

        await circuit.Handler.RevalidateAsync(CancellationToken.None);
        Assert.Equal(2, circuit.Auth.Lookups); // the cached answer was not trusted

        var cached = await cache.GetAsync(Token, services, CancellationToken.None);
        Assert.Contains(new Role("admin"), cached.Roles);
        Assert.Equal(2, circuit.Auth.Lookups); // …and HTTP requests now see the fresh one
    }

    [Fact]
    public async Task Anonymous_circuit_is_not_checked()
    {
        await using var circuit = new TestCircuit(null, Token);
        await circuit.Handler.OnConnectionUpAsync(null!, CancellationToken.None);

        Assert.Equal(RevalidationOutcome.Anonymous, await circuit.Handler.RevalidateAsync(CancellationToken.None));
        Assert.Equal(0, circuit.Auth.Lookups);
    }

    [Fact]
    public async Task Circuit_without_a_session_cookie_is_left_alone()
    {
        // Identity pushed in by IAuthenticatedRepository.Initialize after a sign-in inside the circuit.
        await using var circuit = new TestCircuit(null, cookie: null);
        await circuit.ConnectAsync(CountingAuthSource.User(name: "Alice"));

        Assert.Equal(RevalidationOutcome.NoToken, await circuit.Handler.RevalidateAsync(CancellationToken.None));
        Assert.True(circuit.Repository.Current.HasValue);
        Assert.Equal(0, circuit.Auth.Lookups);
    }

    [Fact]
    public async Task Loop_revalidates_on_the_interval()
    {
        await using var circuit = new TestCircuit(o => o.RevalidationInterval = TimeSpan.FromMinutes(5), Token);
        await circuit.ConnectAsync(CountingAuthSource.User(name: "Alice"));
        await Task.Delay(100); // let the loop arm its timer

        circuit.Time.Advance(TimeSpan.FromMinutes(4));
        await Task.Delay(100);
        Assert.Equal(0, circuit.Auth.Lookups);

        circuit.Auth.Remove(Token);
        circuit.Time.Advance(TimeSpan.FromMinutes(1));

        await WaitForAsync(() => !circuit.Repository.Current.HasValue);
        Assert.Equal(1, circuit.Auth.Lookups);
    }

    [Fact]
    public async Task Zero_interval_turns_revalidation_off()
    {
        await using var circuit = new TestCircuit(o => o.RevalidationInterval = TimeSpan.Zero, Token);
        await circuit.ConnectAsync(CountingAuthSource.User(name: "Alice"));
        await Task.Delay(100);

        circuit.Auth.Remove(Token);
        circuit.Time.Advance(TimeSpan.FromHours(24));
        await Task.Delay(100);

        Assert.Equal(0, circuit.Auth.Lookups);
        Assert.True(circuit.Repository.Current.HasValue);
    }

    [Fact]
    public async Task InvalidateUserAsync_rechecks_that_users_circuit_at_once()
    {
        await using var circuit = new TestCircuit(null, Token);
        var id = Guid.NewGuid();
        await circuit.ConnectAsync(CountingAuthSource.User(id, "Alice"));
        await Task.Delay(100);

        circuit.Auth.Add(Token, CountingAuthSource.User(id, "Alice", roles: ["admin"]));
        await circuit.Cache.InvalidateUserAsync(id);

        // No time advanced: the invalidation itself woke the circuit.
        await WaitForAsync(() => circuit.Repository.Current.IsInRole(new Role("admin")));
        Assert.Equal(1, circuit.Notifications);
    }

    [Fact]
    public async Task Invalidating_someone_else_does_not_wake_the_circuit()
    {
        await using var circuit = new TestCircuit(null, Token);
        await circuit.ConnectAsync(CountingAuthSource.User(name: "Alice"));
        await Task.Delay(100);

        await circuit.Cache.InvalidateUserAsync(Guid.NewGuid());
        await circuit.Cache.InvalidateTokenAsync("someone-elses-token");
        await Task.Delay(100);

        Assert.Equal(0, circuit.Auth.Lookups);
    }

    [Fact]
    public async Task Closed_circuit_stops_revalidating()
    {
        await using var circuit = new TestCircuit(o => o.RevalidationInterval = TimeSpan.FromMinutes(1), Token);
        await circuit.ConnectAsync(CountingAuthSource.User(name: "Alice"));
        await Task.Delay(100);

        await circuit.Handler.OnCircuitClosedAsync(null!, CancellationToken.None);
        circuit.Time.Advance(TimeSpan.FromMinutes(10));
        await Task.Delay(100);

        Assert.Equal(0, circuit.Auth.Lookups);
    }

    [Fact]
    public async Task Repository_notifies_on_snapshot_change_not_only_on_a_new_id()
    {
        var services = new ServiceCollection().AddAuthExtension().BuildServiceProvider();
        var repository = services.GetRequiredService<IAuthenticatedRepository>();
        var changes = 0;
        repository.OnChange += () => changes++;
        var id = Guid.NewGuid();

        repository.Initialize(CountingAuthSource.User(id, "Alice", roles: ["a", "b"]));
        repository.Initialize(CountingAuthSource.User(id, "Alice", roles: ["b", "a"]));   // same set
        Assert.Equal(1, changes);

        repository.Initialize(CountingAuthSource.User(id, "Alice", roles: ["a", "b", "c"])); // role added
        repository.Initialize(CountingAuthSource.User(id, "Alice B.", roles: ["a", "b", "c"])); // renamed
        repository.Initialize(CountingAuthSource.User(id, "Alice B.", roles: ["a", "b", "c"], permissions: ["x.read"]));
        Assert.Equal(4, changes);
    }

    [Fact]
    public async Task Built_in_circuit_authentication_refresh_cannot_reach_this_scheme()
    {
        // .NET 11 refreshes a circuit's user only when (1) the client schedules a refresh, which it
        // does only for a ticket with a lifetime, and (2) the circuit's AuthenticationStateProvider
        // is an IHostEnvironmentAuthenticationStateProvider. Neither holds for the Session scheme —
        // which is why SessionRevalidationCircuitHandler exists. If either changes, revisit it.
        await using var host = await WebsiteTestHost.StartAsync(site: o => o.MapEndpoints(ep =>
            ep.MapGet("/api/ticket", async (HttpContext http) =>
            {
                var result = await http.AuthenticateAsync();
                return result.Succeeded ? (result.Properties?.ExpiresUtc?.ToString("O") ?? "no-expiry") : "failed";
            })));
        host.Auth.Add("token-1", CountingAuthSource.User());

        using var response = await host.GetAsync("/api/ticket", "token-1");
        Assert.Equal("no-expiry", await response.Content.ReadAsStringAsync());

        await using var scope = host.Services.CreateAsyncScope();
        var provider = scope.ServiceProvider.GetRequiredService<AuthenticationStateProvider>();
        Assert.False(provider is IHostEnvironmentAuthenticationStateProvider);
    }
}
