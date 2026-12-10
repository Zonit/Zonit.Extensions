using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Logging;
using Zonit.Extensions.Auth;
using Zonit.Extensions.Auth.Repositories;

namespace Zonit.Extensions.Website.Authentication;

/// <summary>
/// Blazor <see cref="AuthenticationStateProvider"/> backed by the scoped
/// <see cref="IAuthenticatedProvider"/> (filled by <see cref="Middlewares.SessionMiddleware"/>).
/// Principal construction is delegated to <see cref="IdentityClaimsBuilder"/> so that
/// Roles and Permissions claims match the cookie-based path 1:1.
/// </summary>
/// <remarks>
/// <para>Subscribes to <see cref="IAuthenticatedProvider.OnChange"/> so that a sign-in
/// or sign-out within a long-lived Blazor Server circuit immediately refreshes
/// <c>&lt;AuthorizeView&gt;</c> and any cascading <c>Task&lt;AuthenticationState&gt;</c>.</para>
///
/// <para><b>Host state.</b> As an <see cref="IHostEnvironmentAuthenticationStateProvider"/> it is
/// handed the principal ASP.NET Core authenticated: when a circuit is created, when it reconnects,
/// and after .NET 11's circuit authentication refresh re-authenticated its connection (see
/// <see cref="SessionAuthenticationOptions.TicketLifetime"/>). That principal is written into
/// <see cref="IAuthenticatedRepository"/>, whose <c>OnChange</c> re-renders the UI:</para>
/// <list type="bullet">
///   <item>the first host state fills the repository only while it is still empty — what the
///         request pipeline already put there (<c>SessionMiddleware</c>, or app middleware) stays;</item>
///   <item>after that, the same user → name, roles and permissions are updated (nothing is raised
///         when nothing changed); no user or a different user → signed out
///         (<see cref="Identity.Empty"/>), never switched;</item>
///   <item>an identity the app set itself (<c>IAuthenticatedRepository.Initialize</c> inside the
///         circuit, e.g. a sign-in without a cookie on the connection) is not the host's to change,
///         and is left alone.</item>
/// </list>
///
/// <para><b>Threading.</b> The host calls in from SignalR, not from the circuit's dispatcher. Once
/// <see cref="CircuitDispatcherCapture"/> has seen the circuit open, the repository is updated on
/// the dispatcher, so <c>OnChange</c> subscribers may render directly.</para>
///
/// <para><b>Re-check on invalidation.</b> <see cref="CircuitSessionRegistry"/> hands the circuit what
/// <see cref="Zonit.Extensions.Auth.IAuthSource"/> answers for its connection's token right after an
/// <c>IAuthSessionCache</c> invalidation (<see cref="Recheck"/>). It is applied by exactly the rules
/// above, so a revoked session signs the circuit out at once and a changed role updates it, without
/// waiting for the next authentication refresh.</para>
///
/// <para><b>Observability.</b> Every host state after the first one — a circuit authentication
/// refresh or a reconnect; the host does not say which — and every re-check is counted on
/// <c>zonit.website.circuit.refreshes</c> with its outcome (updated, unchanged, signed_out,
/// ignored, failed) and trigger (connection, invalidation), and logged (events 1131–1137). The first
/// host state is the circuit starting, not a re-check.
/// "Updated" is a change the repository reported: it raises <c>OnChange</c> only when the name,
/// roles or permissions differ.</para>
///
/// <para>An explicit constructor rather than a primary one: it subscribes to an event, a side effect
/// that belongs in a constructor body, not in a field initializer.</para>
/// </remarks>
internal sealed class SessionAuthenticationService : AuthenticationStateProvider,
    IHostEnvironmentAuthenticationStateProvider, IDisposable
{
    private readonly IAuthenticatedProvider _authenticated;
    private readonly IAuthenticatedRepository _repository;
    private readonly SessionAuthenticationMetrics _metrics;
    private readonly CircuitSessionRegistry _circuits;
    private readonly ILogger _logger;
    private readonly Lock _gate = new();

    private SynchronizationContext? _dispatcher;
    private Identity? _host;
    private int _changes;

    public SessionAuthenticationService(
        IAuthenticatedProvider authenticated,
        IAuthenticatedRepository repository,
        SessionAuthenticationMetrics metrics,
        CircuitSessionRegistry circuits,
        ILogger<SessionAuthenticationService> logger)
    {
        ArgumentNullException.ThrowIfNull(authenticated);
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(metrics);
        ArgumentNullException.ThrowIfNull(circuits);
        ArgumentNullException.ThrowIfNull(logger);

        _authenticated = authenticated;
        _repository = repository;
        _metrics = metrics;
        _circuits = circuits;
        _logger = logger;
        _authenticated.OnChange += HandleIdentityChanged;
    }

    /// <summary>
    /// The user the circuit's connection last authenticated as; <see cref="Guid.Empty"/> for nobody, or
    /// before the host has spoken.
    /// </summary>
    internal Guid HostUserId
    {
        get
        {
            lock (_gate)
                return _host is { HasValue: true } host ? host.Id : Guid.Empty;
        }
    }

    /// <summary>
    /// <see langword="true"/> once the host has supplied a principal for this scope. The prerender
    /// bridge then leaves the identity alone: the connection's own authentication is fresher than
    /// a snapshot taken while the page was prerendered.
    /// </summary>
    internal bool HasHostState
    {
        get
        {
            lock (_gate)
                return _host is not null;
        }
    }

    public override Task<AuthenticationState> GetAuthenticationStateAsync()
        => Task.FromResult(CreateState());

    /// <inheritdoc />
    public void SetAuthenticationState(Task<AuthenticationState> authenticationStateTask)
    {
        ArgumentNullException.ThrowIfNull(authenticationStateTask);

        if (authenticationStateTask.IsCompletedSuccessfully)
            Post(IdentityClaimsBuilder.Read(authenticationStateTask.Result.User), CircuitRefreshTrigger.Connection);
        else
            _ = ContinueAsync(authenticationStateTask);
    }

    /// <summary>
    /// What <see cref="Zonit.Extensions.Auth.IAuthSource"/> answers now for the token of this circuit's
    /// connection, after an invalidation — applied like a refresh. Ignored before the host has spoken.
    /// </summary>
    internal void Recheck(Identity fresh) => Post(fresh, CircuitRefreshTrigger.Invalidation);

    /// <summary>A re-check whose lookup threw: counted; the circuit keeps its identity.</summary>
    internal void RecheckFailed(Exception error)
        => _metrics.CircuitRefreshFailed(error, CircuitRefreshTrigger.Invalidation);

    /// <summary>The circuit's dispatcher, from <see cref="CircuitDispatcherCapture"/>.</summary>
    internal void UseDispatcher(SynchronizationContext? dispatcher)
    {
        lock (_gate)
            _dispatcher = dispatcher;
    }

    private async Task ContinueAsync(Task<AuthenticationState> authenticationStateTask)
    {
        AuthenticationState state;
        try
        {
            state = await authenticationStateTask.ConfigureAwait(false);
        }
        catch (Exception error)
        {
            // A host that could not authenticate has nothing to say.
            bool reauthentication;
            lock (_gate)
                reauthentication = _host is not null;

            if (reauthentication)
                _metrics.CircuitRefreshed(CircuitRefreshOutcome.Ignored, CircuitRefreshTrigger.Connection);
            SessionAuthenticationLog.HostStateFailed(_logger, error);
            return;
        }

        Post(IdentityClaimsBuilder.Read(state.User), CircuitRefreshTrigger.Connection);
    }

    private void Post(Identity incoming, CircuitRefreshTrigger trigger)
    {
        var dispatcher = _dispatcher;
        if (dispatcher is null || SynchronizationContext.Current == dispatcher)
        {
            Apply(incoming, trigger);
            return;
        }

        dispatcher.Post(static s =>
        {
            var (self, identity, why) = ((SessionAuthenticationService, Identity, CircuitRefreshTrigger))s!;
            self.Apply(identity, why);
        }, (this, incoming, trigger));
    }

    private void Apply(Identity incoming, CircuitRefreshTrigger trigger)
    {
        var current = _repository.Current;
        Identity? next;
        bool first;
        Guid? movedTo = null;

        lock (_gate)
        {
            var previous = _host;

            // A re-check only ever follows what the connection already said.
            if (previous is null && trigger == CircuitRefreshTrigger.Invalidation)
                return;

            _host = incoming;
            first = previous is null;
            var before = previous is { HasValue: true } p ? p.Id : Guid.Empty;
            var after = incoming.HasValue ? incoming.Id : Guid.Empty;
            if (before != after)
                movedTo = after;

            if (previous is not { } host)
                next = current.HasValue ? null : incoming;           // first word: fill only while empty
            else if (current.Id != host.Id)
                next = null;                                          // the app set this identity
            else if (incoming.HasValue && incoming.Id == current.Id)
                next = incoming;                                      // same user: refresh roles/permissions
            else
                next = current.HasValue ? Identity.Empty : null;      // revoked, or another user: sign out
        }

        if (movedTo is { } user)
            _circuits.UserChanged(this, user);                        // keeps the registry's user index true

        var changes = Volatile.Read(ref _changes);
        if (next is { } identity)
            _repository.Initialize(identity);                         // raises OnChange only on a change

        if (!first)
            Report(current, incoming, next, changed: Volatile.Read(ref _changes) != changes, trigger);
    }

    /// <summary>Counts and logs what a re-authentication or re-check did to the circuit's identity.</summary>
    private void Report(Identity current, Identity incoming, Identity? next, bool changed, CircuitRefreshTrigger trigger)
    {
        if (next is not { } applied)
        {
            if (!current.HasValue && !incoming.HasValue)
            {
                _metrics.CircuitRefreshed(CircuitRefreshOutcome.Unchanged, trigger);    // still anonymous
                return;
            }

            _metrics.CircuitRefreshed(CircuitRefreshOutcome.Ignored, trigger);
            SessionAuthenticationLog.CircuitIdentityLeftAlone(_logger, current.HasValue
                ? "the app set it inside the circuit, so it is not the connection's to change"
                : "an anonymous circuit is never signed in by its connection");
            return;
        }

        if (!applied.HasValue)
        {
            _metrics.CircuitRefreshed(CircuitRefreshOutcome.SignedOut, trigger);
            if (incoming.HasValue)
                SessionAuthenticationLog.CircuitSignedOutUserChanged(_logger, current.Id, incoming.Id);
            else if (trigger == CircuitRefreshTrigger.Invalidation)
                SessionAuthenticationLog.CircuitSignedOutSessionInvalidated(_logger, current.Id);
            else
                SessionAuthenticationLog.CircuitSignedOutSessionGone(_logger, current.Id);
            return;
        }

        if (changed)
        {
            _metrics.CircuitRefreshed(CircuitRefreshOutcome.Updated, trigger);
            SessionAuthenticationLog.CircuitIdentityUpdated(_logger, applied.Id);
        }
        else
        {
            _metrics.CircuitRefreshed(CircuitRefreshOutcome.Unchanged, trigger);
        }
    }

    private AuthenticationState CreateState()
        => new(IdentityClaimsBuilder.BuildPrincipal(_authenticated.Current));

    private void HandleIdentityChanged()
    {
        Interlocked.Increment(ref _changes);
        NotifyAuthenticationStateChanged(Task.FromResult(CreateState()));
    }

    public void Dispose()
    {
        _authenticated.OnChange -= HandleIdentityChanged;
        _circuits.Untrack(this);    // also on circuit close; this covers a scope disposed without one
    }
}
