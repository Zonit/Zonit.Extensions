using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Zonit.Extensions.Auth;
using Zonit.Extensions.Auth.Repositories;
using Zonit.Extensions.Tests.Infrastructure;
using Zonit.Extensions.Website;
using Zonit.Extensions.Website.Authentication;

namespace Zonit.Extensions.Tests.Website;

/// <summary>
/// An <see cref="IAuthSessionCache"/> invalidation re-checks the open circuits it concerns at once,
/// instead of leaving them to their next authentication refresh: a revoked session signs them out, a
/// changed role updates them, and nobody else's circuit is touched.
/// </summary>
public sealed class CircuitSessionPushTests : IAsyncDisposable
{
    private readonly CountingAuthSource _source = new();
    private readonly LogCollector _logs = new();
    private readonly ServiceProvider _root;
    private readonly List<TestCircuit> _circuits = [];

    public CircuitSessionPushTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        _logs.AddTo(services);
        services.AddSingleton<IAuthSource>(_source);
        services.AddWebsite();
        _root = services.BuildServiceProvider();
    }

    private IAuthSessionCache Cache => _root.GetRequiredService<IAuthSessionCache>();

    private CircuitSessionRegistry Registry => _root.GetRequiredService<CircuitSessionRegistry>();

    /// <summary>A circuit whose connection carried <paramref name="token"/> and authenticated as what the source says.</summary>
    private async Task<TestCircuit> OpenAsync(string? token)
    {
        var circuit = new TestCircuit(_root);
        _circuits.Add(circuit);
        var identity = token is null ? Identity.Empty : await _source.GetByTokenAsync(token);
        circuit.HostSays(identity);                    // SignalR hands the connection's principal in
        await circuit.ConnectionUpAsync(token);        // then the circuit handlers run
        circuit.ResetNotifications();
        _source.ResetCount();
        _source.Requested.Clear();
        return circuit;
    }

    [Fact]
    public async Task Revoking_a_token_signs_its_open_circuits_out_at_once()
    {
        var alice = CountingAuthSource.User(name: "Alice");
        var bob = CountingAuthSource.User(name: "Bob");
        _source.Add("alice-token", alice).Add("bob-token", bob);
        var tab1 = await OpenAsync("alice-token");
        var tab2 = await OpenAsync("alice-token");
        var bobs = await OpenAsync("bob-token");

        _source.Remove("alice-token");
        await Cache.InvalidateTokenAsync("alice-token");

        Assert.False(tab1.Repository.Current.HasValue);
        Assert.False(tab2.Repository.Current.HasValue);
        Assert.Equal(1, tab1.Notifications);
        Assert.Equal(bob.Id, bobs.Repository.Current.Id);
        Assert.Equal(0, bobs.Notifications);
        Assert.Equal(1, _source.Lookups);              // once per token, not per tab
    }

    [Fact]
    public async Task Invalidating_a_user_rechecks_each_of_their_sessions_and_nobody_else()
    {
        var aliceId = Guid.NewGuid();
        var bob = CountingAuthSource.User(name: "Bob");
        _source.Add("laptop", CountingAuthSource.User(aliceId, roles: ["editor", "admin"]))
               .Add("phone", CountingAuthSource.User(aliceId, roles: ["editor", "admin"]))
               .Add("bob-token", bob);
        var laptop = await OpenAsync("laptop");
        var phone = await OpenAsync("phone");
        var bobs = await OpenAsync("bob-token");

        // The admin role is taken away, and the phone's session is revoked.
        _source.Add("laptop", CountingAuthSource.User(aliceId, roles: ["editor"]));
        _source.Remove("phone");
        await Cache.InvalidateUserAsync(aliceId);

        var user = (await laptop.State.GetAuthenticationStateAsync()).User;
        Assert.Equal(aliceId, laptop.Repository.Current.Id);     // a role change is not a sign-out
        Assert.True(user.IsInRole("editor"));
        Assert.False(user.IsInRole("admin"));
        Assert.False(phone.Repository.Current.HasValue);
        Assert.Equal(bob.Id, bobs.Repository.Current.Id);
        Assert.Equal(0, bobs.Notifications);
        Assert.DoesNotContain("bob-token", _source.Requested);
        Assert.Equal(2, _source.Lookups);
    }

    [Fact]
    public async Task An_unchanged_session_is_not_notified()
    {
        var alice = CountingAuthSource.User(roles: ["a"]);
        _source.Add("alice-token", alice);
        var tab = await OpenAsync("alice-token");

        await Cache.InvalidateUserAsync(alice.Id);

        Assert.Equal(alice.Id, tab.Repository.Current.Id);
        Assert.Equal(0, tab.Notifications);
    }

    [Fact]
    public async Task A_store_outage_signs_nobody_out_and_is_counted_and_logged()
    {
        var alice = CountingAuthSource.User();
        _source.Add("alice-token", alice);
        var tab = await OpenAsync("alice-token");
        using var recorder = new MeasurementRecorder(_root.GetRequiredService<System.Diagnostics.Metrics.IMeterFactory>());

        _source.Failure = new TimeoutException();
        await Cache.InvalidateUserAsync(alice.Id);

        Assert.Equal(alice.Id, tab.Repository.Current.Id);
        Assert.Equal(1, recorder.Sum(SessionAuthenticationMetrics.CircuitRefreshes, SessionAuthenticationMetrics.OutcomeTag, "failed"));
        Assert.Equal(1, recorder.Sum(SessionAuthenticationMetrics.CircuitRefreshes, SessionAuthenticationMetrics.TriggerTag, "invalidation"));
        var entry = Assert.Single(_logs.WithEventId(1137));
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.IsType<TimeoutException>(entry.Exception);
        Assert.DoesNotContain("alice-token", entry.Message);
    }

    [Fact]
    public async Task A_pushed_sign_out_is_counted_by_its_trigger_and_logged()
    {
        var alice = CountingAuthSource.User();
        _source.Add("alice-token", alice);
        var tab = await OpenAsync("alice-token");
        using var recorder = new MeasurementRecorder(_root.GetRequiredService<System.Diagnostics.Metrics.IMeterFactory>());

        tab.HostSays(alice);                                   // a regular refresh: unchanged
        _source.Remove("alice-token");
        await Cache.InvalidateTokenAsync("alice-token");       // pushed: signed out

        long Count(string outcome, string trigger) => recorder.Measurements
            .Where(m => m.Instrument == SessionAuthenticationMetrics.CircuitRefreshes)
            .Where(m => m.Tags.Contains(new(SessionAuthenticationMetrics.OutcomeTag, outcome)))
            .Where(m => m.Tags.Contains(new(SessionAuthenticationMetrics.TriggerTag, trigger)))
            .Sum(m => m.Value);
        Assert.Equal(1, Count("unchanged", "connection"));
        Assert.Equal(1, Count("signed_out", "invalidation"));
        var entry = Assert.Single(_logs.WithEventId(1136));
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Contains(alice.Id.ToString(), entry.Message);
    }

    [Fact]
    public async Task A_closed_circuit_leaves_the_registry_and_is_not_rechecked()
    {
        var alice = CountingAuthSource.User();
        _source.Add("alice-token", alice);
        var tab = await OpenAsync("alice-token");
        Assert.Equal(1, Registry.Count);

        await tab.CloseAsync();
        await Cache.InvalidateUserAsync(alice.Id);
        await Cache.InvalidateTokenAsync("alice-token");

        Assert.Equal(0, Registry.Count);
        Assert.Equal(0, _source.Lookups);
    }

    [Fact]
    public async Task A_disposed_scope_leaves_the_registry_too()
    {
        _source.Add("alice-token", CountingAuthSource.User());
        var tab = await OpenAsync("alice-token");

        await tab.DisposeAsync();

        Assert.Equal(0, Registry.Count);
    }

    [Fact]
    public async Task A_connection_without_the_cookie_is_not_tracked()
    {
        await OpenAsync(token: null);

        Assert.Equal(0, Registry.Count);
    }

    [Fact]
    public async Task A_reconnect_with_a_rotated_cookie_follows_the_new_token()
    {
        var alice = CountingAuthSource.User();
        _source.Add("old", alice).Add("new", alice);
        var tab = await OpenAsync("old");

        await tab.ConnectionUpAsync("new");
        _source.Remove("old");
        await Cache.InvalidateTokenAsync("old");

        Assert.Equal(alice.Id, tab.Repository.Current.Id);
        Assert.Equal(0, _source.Lookups);

        _source.Remove("new");
        await Cache.InvalidateTokenAsync("new");

        Assert.False(tab.Repository.Current.HasValue);
    }

    [Fact]
    public async Task A_circuit_signed_out_by_its_connection_is_no_longer_reached_through_its_user()
    {
        var alice = CountingAuthSource.User();
        _source.Add("alice-token", alice);
        var tab = await OpenAsync("alice-token");

        tab.HostSays(Identity.Empty);                          // a refresh authenticated nobody
        await Cache.InvalidateUserAsync(alice.Id);

        Assert.Equal(0, _source.Lookups);
    }

    [Fact]
    public async Task An_identity_the_app_set_inside_the_circuit_is_left_alone()
    {
        var alice = CountingAuthSource.User();
        _source.Add("alice-token", alice);
        var tab = await OpenAsync("alice-token");
        var other = CountingAuthSource.User(name: "Signed in by the app");
        tab.Repository.Initialize(other);

        _source.Remove("alice-token");
        await Cache.InvalidateTokenAsync("alice-token");

        Assert.Equal(other.Id, tab.Repository.Current.Id);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var circuit in _circuits)
            await circuit.DisposeAsync();
        await _root.DisposeAsync();
        _logs.Dispose();
    }

    /// <summary>One circuit's scope, driven the way the Blazor host drives it.</summary>
    private sealed class TestCircuit : IAsyncDisposable
    {
        private readonly AsyncServiceScope _scope;
        private readonly IHttpContextAccessor _http;
        private bool _disposed;
        private int _notifications;

        public TestCircuit(IServiceProvider root)
        {
            _scope = root.CreateAsyncScope();
            _http = root.GetRequiredService<IHttpContextAccessor>();
            Repository = _scope.ServiceProvider.GetRequiredService<IAuthenticatedRepository>();
            State = _scope.ServiceProvider.GetRequiredService<AuthenticationStateProvider>();
            State.AuthenticationStateChanged += _ => Interlocked.Increment(ref _notifications);
        }

        public IAuthenticatedRepository Repository { get; }

        public AuthenticationStateProvider State { get; }

        public int Notifications => Volatile.Read(ref _notifications);

        public void ResetNotifications() => Interlocked.Exchange(ref _notifications, 0);

        private IEnumerable<CircuitHandler> Handlers => _scope.ServiceProvider.GetServices<CircuitHandler>();

        public void HostSays(Identity identity)
            => ((IHostEnvironmentAuthenticationStateProvider)State).SetAuthenticationState(Task.FromResult(
                new AuthenticationState(identity.HasValue
                    ? IdentityClaimsBuilder.BuildPrincipal(identity)
                    : new ClaimsPrincipal(new ClaimsIdentity()))));

        /// <summary>The connection (WebSocket upgrade or first long poll) carrying the Session cookie.</summary>
        public async Task ConnectionUpAsync(string? token)
        {
            var context = new DefaultHttpContext();
            if (token is not null)
                context.Request.Headers.Cookie = $"{AuthExtensions.SessionCookieName}={token}";

            _http.HttpContext = context;
            try
            {
                foreach (var handler in Handlers)
                    await handler.OnConnectionUpAsync(null!, CancellationToken.None);
            }
            finally
            {
                _http.HttpContext = null;
            }
        }

        public async Task CloseAsync()
        {
            foreach (var handler in Handlers)
                await handler.OnCircuitClosedAsync(null!, CancellationToken.None);
        }

        public async ValueTask DisposeAsync()
        {
            if (_disposed)
                return;
            _disposed = true;
            await _scope.DisposeAsync();
        }
    }
}
