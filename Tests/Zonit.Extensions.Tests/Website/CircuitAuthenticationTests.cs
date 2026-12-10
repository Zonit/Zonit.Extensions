using System.Diagnostics.Metrics;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Infrastructure;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Zonit.Extensions.Auth;
using Zonit.Extensions.Auth.Repositories;
using Zonit.Extensions.Tests.Infrastructure;
using Zonit.Extensions.Website;
using Zonit.Extensions.Website.Authentication;
using Zonit.Extensions.Website.Hydration;

namespace Zonit.Extensions.Tests.Website;

/// <summary>
/// Interactive server circuits re-check their session through .NET 11's circuit authentication
/// refresh: the Session ticket carries a lifetime, SignalR re-authenticates the live connection
/// before it runs out, and the kernel's <see cref="AuthenticationStateProvider"/> (an
/// <see cref="IHostEnvironmentAuthenticationStateProvider"/>) takes the new principal.
/// </summary>
public class CircuitAuthenticationTests
{
    private const string Token = "circuit-token";

    // ---- The ticket lifetime the refresh is scheduled from ----

    private static Task<WebsiteTestHost> StartAsync(
        WebsiteMode mode = WebsiteMode.Static, IEnumerable<KeyValuePair<string, string?>>? configuration = null)
        => WebsiteTestHost.StartAsync(configuration: configuration, site: o =>
        {
            o.Mode = mode;
            o.MapEndpoints(ep => ep.MapGet("/api/ticket", async (HttpContext http) =>
            {
                var result = await http.AuthenticateAsync();
                return result.Succeeded ? (result.Properties?.ExpiresUtc?.ToString("O") ?? "no-expiry") : "failed";
            }));
        });

    private static async Task<string> TicketAsync(WebsiteTestHost host)
    {
        using var response = await host.GetAsync("/api/ticket", Token);
        return await response.Content.ReadAsStringAsync();
    }

    [Fact]
    public async Task Ticket_expires_after_ten_minutes_by_default()
    {
        await using var host = await StartAsync();
        host.Auth.Add(Token, CountingAuthSource.User());

        var expires = DateTimeOffset.Parse(await TicketAsync(host));

        Assert.InRange(expires - DateTimeOffset.UtcNow, TimeSpan.FromMinutes(9.9), TimeSpan.FromMinutes(10));
    }

    [Fact]
    public async Task Zero_TicketLifetime_issues_tickets_without_expiry()
    {
        await using var host = await StartAsync(configuration: [new("Auth:Session:TicketLifetime", "00:00:00")]);
        host.Auth.Add(Token, CountingAuthSource.User());

        Assert.Equal("no-expiry", await TicketAsync(host));
    }

    [Fact]
    public async Task TicketLifetime_change_applies_without_a_restart()
    {
        await using var host = await StartAsync();
        host.Auth.Add(Token, CountingAuthSource.User());

        host.App.Configuration["Auth:Session:TicketLifetime"] = "00:02:00";
        ((IConfigurationRoot)host.App.Configuration).Reload();

        var expires = DateTimeOffset.Parse(await TicketAsync(host));
        Assert.InRange(expires - DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1.9), TimeSpan.FromMinutes(2));
    }

    // ---- The circuit hub: refresh on, close when the lifetime runs out ----

    [Theory]
    [InlineData(WebsiteMode.Server)]
    [InlineData(WebsiteMode.Auto)]
    public async Task Circuit_hub_refreshes_authentication_and_closes_on_expiry(WebsiteMode mode)
    {
        await using var host = await StartAsync(mode);

        var hub = host.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .Select(e => e.Metadata.GetMetadata<HttpConnectionDispatcherOptions>())
            .First(o => o is not null)!;

        Assert.True(hub.EnableAuthenticationRefresh);
        Assert.True(hub.CloseOnAuthenticationExpiration);
    }

    [Fact]
    public async Task Negotiate_reports_the_ticket_lifetime_only_to_a_signed_in_connection()
    {
        await using var host = await StartAsync(WebsiteMode.Server);
        host.Auth.Add(Token, CountingAuthSource.User());

        using var signedIn = await NegotiateAsync(host, Token);
        Assert.InRange(signedIn.RootElement.GetProperty("tokenLifetimeSeconds").GetInt32(), 590, 600);

        using var anonymous = await NegotiateAsync(host, token: null);
        Assert.False(anonymous.RootElement.TryGetProperty("tokenLifetimeSeconds", out _));
    }

    [Fact]
    public async Task Refresh_asks_the_source_not_the_cache()
    {
        await using var host = await StartAsync(WebsiteMode.Server);
        host.Auth.Add(Token, CountingAuthSource.User());
        var connection = await ConnectAsync(host);
        var before = host.Auth.Lookups;

        using (var first = await RefreshAsync(host, connection))
            Assert.Equal(200, (int)first.StatusCode);
        using (var second = await RefreshAsync(host, connection))
            Assert.Equal(200, (int)second.StatusCode);

        Assert.Equal(before + 2, host.Auth.Lookups);
    }

    [Fact]
    public async Task Refresh_extends_the_lifetime_and_accepts_changed_roles()
    {
        await using var host = await StartAsync(WebsiteMode.Server);
        var id = Guid.NewGuid();
        host.Auth.Add(Token, CountingAuthSource.User(id, roles: ["editor"]));
        var connection = await ConnectAsync(host);

        // A role removed in the store, without telling the cache: the refresh still sees it.
        host.Auth.Add(Token, CountingAuthSource.User(id));
        using var response = await RefreshAsync(host, connection);

        Assert.Equal(200, (int)response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.InRange(body.RootElement.GetProperty("tokenLifetimeSeconds").GetInt32(), 590, 600);
    }

    // What happens to a refresh that authenticates nobody, or somebody else, depends on the policy
    // in force. On this bare connection (no hub handshake) it is the transport's default, which
    // rejects it (403). Inside a real circuit the shipped 11.0.0 hub accepts it with a warning and
    // pushes the principal into the circuit, where the provider signs the user out (tests below;
    // verified in a browser). Either way the connection's lifetime is not extended.

    [Fact]
    public async Task Refresh_for_a_revoked_session_does_not_extend_the_connection()
    {
        await using var host = await StartAsync(WebsiteMode.Server);
        host.Auth.Add(Token, CountingAuthSource.User());
        var connection = await ConnectAsync(host);

        host.Auth.Remove(Token);   // deleted in the store; the cache still has it
        using var response = await RefreshAsync(host, connection);

        Assert.Equal(403, (int)response.StatusCode);
        Assert.DoesNotContain("tokenLifetimeSeconds", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Refresh_for_another_user_does_not_extend_the_connection()
    {
        await using var host = await StartAsync(WebsiteMode.Server);
        host.Auth.Add(Token, CountingAuthSource.User(name: "Alice"));
        var connection = await ConnectAsync(host);

        host.Auth.Add(Token, CountingAuthSource.User(name: "Bob"));
        using var response = await RefreshAsync(host, connection);

        Assert.Equal(403, (int)response.StatusCode);
        Assert.DoesNotContain("tokenLifetimeSeconds", await response.Content.ReadAsStringAsync());
    }

    // ---- A source that fails is not a sign-out ----
    //
    // IAuthSource throwing (store down, timeout) is not an answer about the user. The exception
    // leaves the scheme handler unhandled, so the request fails before SignalR sees it: a refresh
    // is a 5xx, which the browser's client logs as a failed refresh without touching the circuit
    // (it does not retry; the connection closes at expiry and Blazor reconnects), and a reconnect's
    // negotiate is a 5xx, which Blazor retries. Only Identity.Empty — "no such session" — signs out.

    /// <summary>
    /// The production pipeline: <c>UseExceptionHandler</c> re-executes the app's error page, which
    /// keeps the 500 the handler set.
    /// </summary>
    private static Task<WebsiteTestHost> StartWithErrorPageAsync(Action<IServiceCollection>? services = null)
        => WebsiteTestHost.StartAsync(site: o =>
        {
            o.Mode = WebsiteMode.Server;
            o.ExceptionHandlerPath = "/error";
            o.MapEndpoints(ep => ep.Map("/error/{**code}", () => Results.Text("<h1>Something went wrong</h1>", "text/html")));
        }, services: services);

    [Fact]
    public async Task Failed_refresh_is_counted_with_its_error_type_and_logged()
    {
        var logs = new LogCollector();
        await using var host = await StartWithErrorPageAsync(s => logs.AddTo(s));
        using var recorder = new MeasurementRecorder(host.Services.GetRequiredService<IMeterFactory>());
        host.Auth.Add(Token, CountingAuthSource.User());
        var connection = await ConnectAsync(host);

        host.Auth.Failure = new TimeoutException("user store timed out");
        using (var failed = await RefreshAsync(host, connection))
            Assert.Equal(500, (int)failed.StatusCode);   // still unhandled: the filter only looks

        var refresh = Assert.Single(recorder.Measurements, m => m.Instrument == SessionAuthenticationMetrics.CircuitRefreshes);
        Assert.Equal(1, refresh.Value);
        Assert.Contains(new(SessionAuthenticationMetrics.OutcomeTag, "failed"), refresh.Tags);
        Assert.Contains(new(SessionAuthenticationMetrics.ErrorTypeTag, "System.TimeoutException"), refresh.Tags);

        var warning = Assert.Single(logs.WithEventId(1121));
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Contains("System.TimeoutException", warning.Message);
        Assert.Null(warning.Exception);   // the exception handler logs the exception itself
    }

    [Fact]
    public async Task Refresh_while_the_source_throws_is_a_server_error_and_the_connection_keeps_its_user()
    {
        await using var host = await StartWithErrorPageAsync();
        host.Auth.Add(Token, CountingAuthSource.User());
        var connection = await ConnectAsync(host);

        host.Auth.Failure = new TimeoutException("user store timed out");
        var before = host.Auth.Lookups;
        using (var failed = await RefreshAsync(host, connection))
        {
            Assert.Equal(500, (int)failed.StatusCode);
            Assert.DoesNotContain("tokenLifetimeSeconds", await failed.Content.ReadAsStringAsync());
        }
        Assert.Equal(before + 1, host.Auth.Lookups);   // the source was asked, not the cache

        // The store is back. A refresh that authenticated nobody or someone else would be rejected
        // on this connection (403, above); this one is accepted: the failed refresh changed nothing.
        host.Auth.Failure = null;
        using var recovered = await RefreshAsync(host, connection);
        Assert.Equal(200, (int)recovered.StatusCode);
        using var body = JsonDocument.Parse(await recovered.Content.ReadAsStringAsync());
        Assert.InRange(body.RootElement.GetProperty("tokenLifetimeSeconds").GetInt32(), 590, 600);
    }

    [Fact]
    public async Task Reconnect_while_the_source_throws_uses_the_cached_session_or_fails_never_anonymous()
    {
        await using var host = await StartAsync(WebsiteMode.Server);
        host.Auth.Add(Token, CountingAuthSource.User());
        using (await NegotiateAsync(host, Token)) { }   // the page load cached the session

        host.Auth.Failure = new TimeoutException("user store timed out");
        var before = host.Auth.Lookups;

        // Within CacheDuration the reconnect is answered from the cache: signed in, source not asked.
        using (var cached = await NegotiateAsync(host, Token))
            Assert.True(cached.RootElement.TryGetProperty("tokenLifetimeSeconds", out _));
        Assert.Equal(before, host.Auth.Lookups);

        // Past it, the reconnect fails. It must not negotiate an anonymous connection: Blazor hands a
        // circuit the user of the connection it reconnected on, and "nobody" signs the circuit out.
        await host.Services.GetRequiredService<IAuthSessionCache>().InvalidateTokenAsync(Token);
        Assert.Equal(500, await StatusAsync(host.GetAsync(NegotiatePath, Token, r => r.Method = HttpMethod.Post)));
        Assert.Equal(before + 1, host.Auth.Lookups);
    }

    /// <summary>
    /// The status the browser gets. Kestrel answers an exception that escaped the pipeline with 500;
    /// TestServer hands it to the caller instead.
    /// </summary>
    private static async Task<int> StatusAsync(Task<HttpResponseMessage> request)
    {
        try
        {
            using var response = await request;
            return (int)response.StatusCode;
        }
        catch (TimeoutException)
        {
            return 500;
        }
    }

    private const string NegotiatePath = "/_blazor/negotiate?negotiateVersion=1";

    private static async Task<JsonDocument> NegotiateAsync(WebsiteTestHost host, string? token)
    {
        using var response = await host.GetAsync(NegotiatePath, token, r => r.Method = HttpMethod.Post);
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    /// <summary>Negotiates and opens a long-polling connection, whose first poll returns at once.</summary>
    private static async Task<string> ConnectAsync(WebsiteTestHost host)
    {
        using var negotiate = await NegotiateAsync(host, Token);
        var connectionToken = negotiate.RootElement.GetProperty("connectionToken").GetString()!;

        using var poll = await host.GetAsync($"/_blazor?id={connectionToken}", Token);
        poll.EnsureSuccessStatusCode();
        return connectionToken;
    }

    /// <summary>The request the browser's SignalR client sends before the ticket runs out.</summary>
    /// <remarks>The shipped 11.0.0 runtime takes the connection token from this header, not from <c>?id=</c>.</remarks>
    private static Task<HttpResponseMessage> RefreshAsync(WebsiteTestHost host, string connectionToken)
        => host.GetAsync("/_blazor/refresh", Token, r =>
        {
            r.Method = HttpMethod.Post;
            r.Headers.Add("X-SignalR-Connection-Token", connectionToken);
        });

    // ---- The provider: what the host hands in, and what reaches the repository ----

    private sealed class Circuit : IAsyncDisposable
    {
        private readonly ServiceProvider _root;
        private readonly AsyncServiceScope _scope;
        private int _notifications;

        public Circuit(Action<IServiceCollection>? configure = null)
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<IAuthSource>(new CountingAuthSource());
            services.AddWebsite();
            configure?.Invoke(services);

            _root = services.BuildServiceProvider();
            _scope = _root.CreateAsyncScope();
            Repository = _scope.ServiceProvider.GetRequiredService<IAuthenticatedRepository>();
            State = _scope.ServiceProvider.GetRequiredService<AuthenticationStateProvider>();
            State.AuthenticationStateChanged += _ => Interlocked.Increment(ref _notifications);
        }

        public IAuthenticatedRepository Repository { get; }

        public AuthenticationStateProvider State { get; }

        public IHostEnvironmentAuthenticationStateProvider Host => (IHostEnvironmentAuthenticationStateProvider)State;

        public IServiceProvider Services => _scope.ServiceProvider;

        public IMeterFactory Meters => _root.GetRequiredService<IMeterFactory>();

        public int Notifications => Volatile.Read(ref _notifications);

        /// <summary>What the host does: circuit start, reconnect, authentication refresh.</summary>
        public void HostSays(Identity identity) => HostSays(IdentityClaimsBuilder.BuildPrincipal(identity));

        public void HostSays(ClaimsPrincipal principal)
            => Host.SetAuthenticationState(Task.FromResult(new AuthenticationState(principal)));

        public void HostSaysNobody() => HostSays(new ClaimsPrincipal(new ClaimsIdentity()));

        public void ResetNotifications() => Interlocked.Exchange(ref _notifications, 0);

        public async ValueTask DisposeAsync()
        {
            await _scope.DisposeAsync();
            await _root.DisposeAsync();
        }
    }

    [Fact]
    public async Task Provider_is_a_host_environment_provider()
    {
        await using var circuit = new Circuit();

        Assert.IsAssignableFrom<IHostEnvironmentAuthenticationStateProvider>(circuit.State);
    }

    [Fact]
    public async Task Host_principal_fills_a_new_circuit()
    {
        await using var circuit = new Circuit();
        var alice = CountingAuthSource.User(name: "Alice", roles: ["editor"]);

        circuit.HostSays(alice);

        Assert.Equal(alice.Id, circuit.Repository.Current.Id);
        var user = (await circuit.State.GetAuthenticationStateAsync()).User;
        Assert.True(user.IsInRole("editor"));
        Assert.Equal(alice.Id.ToString(), user.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal(1, circuit.Notifications);
    }

    [Fact]
    public async Task Refreshed_roles_are_applied_and_notified()
    {
        await using var circuit = new Circuit();
        var id = Guid.NewGuid();
        circuit.HostSays(CountingAuthSource.User(id, roles: ["editor", "admin"]));
        circuit.ResetNotifications();

        circuit.HostSays(CountingAuthSource.User(id, roles: ["editor"]));

        Assert.Equal(1, circuit.Notifications);
        var user = (await circuit.State.GetAuthenticationStateAsync()).User;
        Assert.False(user.IsInRole("admin"));
        Assert.True(user.IsInRole("editor"));
    }

    [Fact]
    public async Task Unchanged_principal_does_not_notify()
    {
        await using var circuit = new Circuit();
        var alice = CountingAuthSource.User(roles: ["a", "b"]);
        circuit.HostSays(alice);
        circuit.ResetNotifications();

        circuit.HostSays(CountingAuthSource.User(alice.Id, roles: ["b", "a"]));

        Assert.Equal(0, circuit.Notifications);
    }

    [Fact]
    public async Task Nobody_after_a_user_signs_the_circuit_out()
    {
        // Revoked session: the refresh failed, the connection closed at expiry, and the reconnect
        // authenticated nobody.
        await using var circuit = new Circuit();
        circuit.HostSays(CountingAuthSource.User());
        circuit.ResetNotifications();

        circuit.HostSaysNobody();

        Assert.False(circuit.Repository.Current.HasValue);
        Assert.Equal(1, circuit.Notifications);
    }

    [Fact]
    public async Task Host_state_that_failed_is_not_a_sign_out()
    {
        // The host hands over a completed principal, and a refresh that threw never reaches it
        // (above). A task that fails anyway says nothing about the user.
        await using var circuit = new Circuit();
        var alice = CountingAuthSource.User();
        circuit.HostSays(alice);
        circuit.ResetNotifications();

        circuit.Host.SetAuthenticationState(Task.FromException<AuthenticationState>(new TimeoutException()));
        circuit.Host.SetAuthenticationState(Task.FromCanceled<AuthenticationState>(new CancellationToken(canceled: true)));
        var pending = new TaskCompletionSource<AuthenticationState>();
        circuit.Host.SetAuthenticationState(pending.Task);
        pending.SetException(new TimeoutException());

        Assert.Equal(alice.Id, circuit.Repository.Current.Id);
        Assert.Equal(0, circuit.Notifications);
    }

    [Fact]
    public async Task Reauthentication_outcomes_are_counted_and_logged()
    {
        var logs = new LogCollector();
        await using var circuit = new Circuit(s => logs.AddTo(s));
        using var recorder = new MeasurementRecorder(circuit.Meters);
        var alice = CountingAuthSource.User(roles: ["editor"]);
        var bob = CountingAuthSource.User(name: "Bob");

        circuit.HostSays(alice);                                                      // the circuit starts: not counted
        circuit.HostSays(CountingAuthSource.User(alice.Id, roles: ["editor"]));            // unchanged
        circuit.HostSays(CountingAuthSource.User(alice.Id, roles: ["editor", "admin"]));   // updated
        circuit.HostSays(bob);                                                        // signed_out: another user
        circuit.HostSays(bob);                                                        // ignored: never signed in
        circuit.HostSaysNobody();                                                     // unchanged: still anonymous
        circuit.Host.SetAuthenticationState(Task.FromException<AuthenticationState>(new TimeoutException()));   // ignored

        long Outcome(string outcome)
            => recorder.Sum(SessionAuthenticationMetrics.CircuitRefreshes, SessionAuthenticationMetrics.OutcomeTag, outcome);
        Assert.Equal(1, Outcome("updated"));
        Assert.Equal(2, Outcome("unchanged"));
        Assert.Equal(1, Outcome("signed_out"));
        Assert.Equal(2, Outcome("ignored"));
        Assert.Equal(6, recorder.Sum(SessionAuthenticationMetrics.CircuitRefreshes));

        Assert.Contains(alice.Id.ToString(), Assert.Single(logs.WithEventId(1131)).Message);
        var switched = Assert.Single(logs.WithEventId(1133));
        Assert.Equal(LogLevel.Information, switched.Level);
        Assert.Contains(bob.Id.ToString(), switched.Message);
        Assert.Contains("never signed in", Assert.Single(logs.WithEventId(1134)).Message);
        Assert.IsType<TimeoutException>(Assert.Single(logs.WithEventId(1135)).Exception);
    }

    [Fact]
    public async Task Revoked_session_is_counted_as_signed_out()
    {
        var logs = new LogCollector();
        await using var circuit = new Circuit(s => logs.AddTo(s));
        using var recorder = new MeasurementRecorder(circuit.Meters);
        var alice = CountingAuthSource.User();
        circuit.HostSays(alice);

        circuit.HostSaysNobody();

        Assert.Equal(1, recorder.Sum(SessionAuthenticationMetrics.CircuitRefreshes, SessionAuthenticationMetrics.OutcomeTag, "signed_out"));
        var signedOut = Assert.Single(logs.WithEventId(1132));
        Assert.Equal(LogLevel.Information, signedOut.Level);
        Assert.Contains(alice.Id.ToString(), signedOut.Message);
    }

    [Fact]
    public async Task Another_user_signs_out_instead_of_switching()
    {
        await using var circuit = new Circuit();
        circuit.HostSays(CountingAuthSource.User(name: "Alice"));

        circuit.HostSays(CountingAuthSource.User(name: "Bob"));
        Assert.False(circuit.Repository.Current.HasValue);

        // …and stays signed out: Bob's later refreshes do not sign him into Alice's circuit.
        circuit.HostSays(CountingAuthSource.User(name: "Bob"));
        Assert.False(circuit.Repository.Current.HasValue);
    }

    [Fact]
    public async Task Identity_the_app_set_inside_the_circuit_is_left_alone()
    {
        // A sign-in inside the circuit (IAuthenticatedRepository.Initialize) without a cookie on
        // the connection: a reconnect authenticates nobody, which says nothing about this user.
        await using var circuit = new Circuit();
        circuit.HostSaysNobody();
        var alice = CountingAuthSource.User();
        circuit.Repository.Initialize(alice);

        circuit.HostSaysNobody();

        Assert.Equal(alice.Id, circuit.Repository.Current.Id);
    }

    [Fact]
    public async Task First_host_state_does_not_overwrite_what_the_request_pipeline_set()
    {
        // Static SSR: SessionMiddleware (or app middleware) filled the scope before the page renders.
        await using var circuit = new Circuit();
        var set = CountingAuthSource.User(name: "Set by middleware");
        circuit.Repository.Initialize(set);

        circuit.HostSays(CountingAuthSource.User(name: "Someone else"));

        Assert.Equal(set.Id, circuit.Repository.Current.Id);
    }

    [Fact]
    public async Task Host_updates_run_on_the_circuit_dispatcher()
    {
        await using var circuit = new Circuit();
        var id = Guid.NewGuid();
        circuit.HostSays(CountingAuthSource.User(id, roles: ["admin"]));

        var dispatcher = new QueueingContext();
        var capture = circuit.Services.GetServices<CircuitHandler>().OfType<CircuitDispatcherCapture>().Single();
        var original = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(dispatcher);
        try
        {
            await capture.OnCircuitOpenedAsync(null!, CancellationToken.None);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(original);
        }

        // From SignalR's thread: queued for the dispatcher, not applied here.
        circuit.HostSays(CountingAuthSource.User(id));
        Assert.True(circuit.Repository.Current.Roles.Length == 1);

        dispatcher.RunAll();
        Assert.True(circuit.Repository.Current.Roles.IsEmpty);
    }

    [Fact]
    public async Task Prerender_snapshot_does_not_override_the_connection()
    {
        // Prerendered for Alice; the session was revoked before the circuit's connection opened.
        await using var circuit = new Circuit();
        circuit.HostSaysNobody();

        var state = await RestoredStateAsync(CountingAuthSource.User(name: "Alice"));
        circuit.Services.GetServices<IPersistentStateProvider>().OfType<AuthStateBridge>().Single().Restore(state);

        Assert.False(circuit.Repository.Current.HasValue);
    }

    [Fact]
    public async Task Prerender_snapshot_still_fills_a_scope_the_host_has_not_spoken_for()
    {
        await using var circuit = new Circuit();
        var alice = CountingAuthSource.User(name: "Alice");

        var state = await RestoredStateAsync(alice);
        circuit.Services.GetServices<IPersistentStateProvider>().OfType<AuthStateBridge>().Single().Restore(state);

        Assert.Equal(alice.Id, circuit.Repository.Current.Id);
    }

    [Fact]
    public void Repository_notifies_on_snapshot_change_not_only_on_a_new_id()
    {
        using var services = new ServiceCollection().AddAuthExtension().BuildServiceProvider();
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

    private static async Task<PersistentComponentState> RestoredStateAsync(Identity identity)
    {
        var manager = new ComponentStatePersistenceManager(NullLogger<ComponentStatePersistenceManager>.Instance);
        await manager.RestoreStateAsync(new FixedStore(new Dictionary<string, byte[]>
        {
            ["ZonitIdentityExtension"] = JsonSerializer.SerializeToUtf8Bytes(identity),
        }));
        return manager.State;
    }

    private sealed class FixedStore(IDictionary<string, byte[]> state) : IPersistentComponentStateStore
    {
        public Task<IDictionary<string, byte[]>> GetPersistedStateAsync() => Task.FromResult(state);

        public Task PersistStateAsync(IReadOnlyDictionary<string, byte[]> state) => Task.CompletedTask;
    }

    private sealed class QueueingContext : SynchronizationContext
    {
        private readonly Queue<(SendOrPostCallback Callback, object? State)> _posted = new();

        public override void Post(SendOrPostCallback d, object? state) => _posted.Enqueue((d, state));

        public void RunAll()
        {
            while (_posted.TryDequeue(out var item))
                item.Callback(item.State);
        }
    }
}
