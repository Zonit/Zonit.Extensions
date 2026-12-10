using Microsoft.AspNetCore.Components.Authorization;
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
/// </remarks>
internal sealed class SessionAuthenticationService : AuthenticationStateProvider,
    IHostEnvironmentAuthenticationStateProvider, IDisposable
{
    private readonly IAuthenticatedProvider _authenticated;
    private readonly IAuthenticatedRepository _repository;
    private readonly Lock _gate = new();

    private SynchronizationContext? _dispatcher;
    private Identity? _host;

    public SessionAuthenticationService(IAuthenticatedProvider authenticated, IAuthenticatedRepository repository)
    {
        _authenticated = authenticated;
        _repository = repository;
        _authenticated.OnChange += HandleIdentityChanged;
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
            Post(authenticationStateTask.Result);
        else
            _ = ContinueAsync(authenticationStateTask);
    }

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
        catch
        {
            // A host that could not authenticate has nothing to say.
            return;
        }

        Post(state);
    }

    private void Post(AuthenticationState state)
    {
        var dispatcher = _dispatcher;
        if (dispatcher is null || SynchronizationContext.Current == dispatcher)
        {
            Apply(state);
            return;
        }

        dispatcher.Post(static s =>
        {
            var (self, st) = ((SessionAuthenticationService, AuthenticationState))s!;
            self.Apply(st);
        }, (this, state));
    }

    private void Apply(AuthenticationState state)
    {
        var incoming = IdentityClaimsBuilder.Read(state.User);
        var current = _repository.Current;
        Identity? next;

        lock (_gate)
        {
            var previous = _host;
            _host = incoming;

            if (previous is not { } host)
                next = current.HasValue ? null : incoming;           // first word: fill only while empty
            else if (current.Id != host.Id)
                next = null;                                          // the app set this identity
            else if (incoming.HasValue && incoming.Id == current.Id)
                next = incoming;                                      // same user: refresh roles/permissions
            else
                next = current.HasValue ? Identity.Empty : null;      // revoked, or another user: sign out
        }

        if (next is { } identity)
            _repository.Initialize(identity);                         // raises OnChange only on a change
    }

    private AuthenticationState CreateState()
        => new(IdentityClaimsBuilder.BuildPrincipal(_authenticated.Current));

    private void HandleIdentityChanged()
        => NotifyAuthenticationStateChanged(Task.FromResult(CreateState()));

    public void Dispose()
    {
        _authenticated.OnChange -= HandleIdentityChanged;
    }
}
