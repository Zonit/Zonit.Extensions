using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Zonit.Extensions.Auth;
using Zonit.Extensions.Auth.Repositories;

namespace Zonit.Extensions.Website.Authentication;

/// <summary>
/// Re-checks an interactive server circuit's <c>Session</c> token against <see cref="IAuthSource"/>
/// every <see cref="SessionAuthenticationOptions.RevalidationInterval"/>, in the spirit of
/// <c>RevalidatingServerAuthenticationStateProvider</c>.
/// </summary>
/// <remarks>
/// <para><b>Why.</b> A circuit takes its identity once — from the prerender state or from the
/// connection — and keeps it for as long as the tab stays open. Without this, a revoked session,
/// a disabled account or a removed role keeps working in every open tab until the user reloads.</para>
///
/// <para><b>Why not the .NET 11 built-in.</b> .NET 11 adds "authentication refresh" to SignalR and
/// turns it on for <c>MapBlazorHub</c> (<c>HttpConnectionDispatcherOptions.EnableAuthenticationRefresh</c>):
/// the client re-authenticates the live connection and <c>ComponentHub.OnAuthenticationRefreshedAsync</c>
/// pushes the new user into the circuit. It cannot work for this scheme. The client only schedules
/// a refresh when the server reports a token lifetime (the ticket's <c>ExpiresUtc</c> or
/// <c>MaximumAuthenticationExpiration</c>), and the Session ticket has none; and the circuit only
/// accepts the new user when its <c>AuthenticationStateProvider</c> is an
/// <c>IHostEnvironmentAuthenticationStateProvider</c>, which <see cref="SessionAuthenticationService"/>
/// is not — its state comes from <see cref="IAuthenticatedProvider"/>.</para>
///
/// <para><b>The token.</b> Taken from the <c>Session</c> cookie of the circuit's connection request
/// on every connection-up (so a reconnect picks up a rotated cookie). A circuit whose identity was
/// set without a cookie on the connection — e.g. pushed in by <c>IAuthenticatedRepository.Initialize</c>
/// after a sign-in inside the circuit — has nothing to re-check and is left alone.</para>
///
/// <para><b>Outcomes.</b> Unknown token or a different user → signed out
/// (<c>Initialize(Identity.Empty)</c>, which re-renders every <c>&lt;AuthorizeView&gt;</c>). Same
/// user with a changed name, roles or permissions → updated; unchanged → nothing is raised. An
/// exception from the source is logged and the circuit keeps its identity: an outage of the user
/// store must not sign every open tab out.</para>
///
/// <para><b>Threading.</b> The new identity is applied on the circuit's dispatcher, captured when the
/// connection comes up, so <c>OnChange</c> subscribers can render directly.</para>
/// </remarks>
internal sealed class SessionRevalidationCircuitHandler : CircuitHandler, IAsyncDisposable
{
    private readonly IAuthenticatedRepository _repository;
    private readonly SessionIdentityCache _cache;
    private readonly IServiceProvider _services;
    private readonly IHttpContextAccessor _http;
    private readonly IOptionsMonitor<SessionAuthenticationOptions> _options;
    private readonly TimeProvider _time;
    private readonly ILogger<SessionRevalidationCircuitHandler> _logger;
    private readonly IDisposable? _optionsSubscription;
    private readonly CancellationTokenSource _closed = new();
    private readonly Lock _gate = new();

    private CancellationTokenSource _wake = new();
    private bool _revalidateNow;
    private SynchronizationContext? _dispatcher;
    private string? _token;
    private string? _tokenKey;
    private Task? _loop;

    public SessionRevalidationCircuitHandler(
        IAuthenticatedRepository repository,
        SessionIdentityCache cache,
        IServiceProvider services,
        IHttpContextAccessor http,
        IOptionsMonitor<SessionAuthenticationOptions> options,
        ILogger<SessionRevalidationCircuitHandler> logger,
        TimeProvider? time = null)
    {
        _repository = repository;
        _cache = cache;
        _services = services;
        _http = http;
        _options = options;
        _time = time ?? TimeProvider.System;
        _logger = logger;

        _cache.Invalidated += HandleInvalidated;
        _optionsSubscription = options.OnChange(_ => Wake(revalidate: false));
    }

    /// <summary>The token the circuit's connection carried, if any.</summary>
    internal string? Token => _token;

    public override Task OnConnectionUpAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        _dispatcher = SynchronizationContext.Current;

        // The connection request (WebSocket upgrade / negotiate) carries the browser's cookies.
        // No HttpContext (some transports) → keep what an earlier connection gave us.
        if (_http.HttpContext is { } context)
        {
            var token = context.Request.Cookies[AuthExtensions.SessionCookieName];
            _token = string.IsNullOrEmpty(token) ? null : token;
            _tokenKey = _token is null ? null : SessionIdentityCache.Key(_token);
        }

        // Off the dispatcher: the loop must not hold the circuit's sync context while it waits.
        lock (_gate)
            _loop ??= Task.Run(() => RunAsync(_closed.Token));

        return Task.CompletedTask;
    }

    public override Task OnCircuitClosedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        Stop();
        return Task.CompletedTask;
    }

    /// <summary>
    /// One revalidation pass. Exposed for tests; the loop calls it on the interval and when an
    /// invalidation matches this circuit.
    /// </summary>
    internal async Task<RevalidationOutcome> RevalidateAsync(CancellationToken cancellationToken)
    {
        var current = _repository.Current;
        if (!current.HasValue)
            return RevalidationOutcome.Anonymous;

        if (_token is not { } token)
            return RevalidationOutcome.NoToken;

        Identity fresh;
        try
        {
            fresh = await _cache.RefreshAsync(token, _services, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Session revalidation failed; the circuit keeps its current identity.");
            return RevalidationOutcome.Failed;
        }

        if (!fresh.HasValue || fresh.Id != current.Id)
        {
            await ApplyAsync(Identity.Empty).ConfigureAwait(false);
            return RevalidationOutcome.SignedOut;
        }

        // Initialize raises OnChange only when the snapshot (name, roles, permissions) differs.
        var changed = false;
        await ApplyAsync(fresh, () => changed = true).ConfigureAwait(false);
        return changed ? RevalidationOutcome.Updated : RevalidationOutcome.Unchanged;
    }

    private async Task RunAsync(CancellationToken closed)
    {
        while (!closed.IsCancellationRequested)
        {
            CancellationTokenSource wake;
            lock (_gate)
                wake = _wake;

            var interval = _options.CurrentValue.RevalidationInterval;
            var delay = interval > TimeSpan.Zero ? interval : Timeout.InfiniteTimeSpan;

            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(closed, wake.Token))
            {
                try
                {
                    await Task.Delay(delay, _time, linked.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    if (closed.IsCancellationRequested)
                        return;
                }
            }

            bool revalidate;
            lock (_gate)
            {
                // Woken early: renew the wake source; revalidate only if an invalidation asked for it.
                revalidate = !wake.IsCancellationRequested || _revalidateNow;
                _revalidateNow = false;
                if (wake.IsCancellationRequested)
                {
                    wake.Dispose();
                    _wake = new CancellationTokenSource();
                }
            }

            if (!revalidate || _options.CurrentValue.RevalidationInterval <= TimeSpan.Zero)
                continue;

            try
            {
                await RevalidateAsync(closed).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (closed.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Session revalidation loop failed; retrying on the next interval.");
            }
        }
    }

    private void HandleInvalidated(Guid? userId, string? tokenKey)
    {
        var mine = (userId is { } id && id == _repository.Current.Id)
                   || (tokenKey is not null && tokenKey == _tokenKey);
        if (mine)
            Wake(revalidate: true);
    }

    private void Wake(bool revalidate)
    {
        lock (_gate)
        {
            if (_closed.IsCancellationRequested)
                return;
            _revalidateNow |= revalidate;
            _wake.Cancel();
        }
    }

    // Initialize on the circuit's dispatcher, so OnChange subscribers may render directly.
    private Task ApplyAsync(Identity identity, Action? onChange = null)
    {
        void Apply()
        {
            if (onChange is not null) _repository.OnChange += onChange;
            try { _repository.Initialize(identity); }
            finally { if (onChange is not null) _repository.OnChange -= onChange; }
        }

        var dispatcher = _dispatcher;
        if (dispatcher is null || SynchronizationContext.Current == dispatcher)
        {
            Apply();
            return Task.CompletedTask;
        }

        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        dispatcher.Post(_ =>
        {
            try { Apply(); done.SetResult(); }
            catch (Exception ex) { done.SetException(ex); }
        }, null);
        return done.Task;
    }

    private void Stop()
    {
        lock (_gate)
        {
            if (_closed.IsCancellationRequested)
                return;
            _closed.Cancel();
        }
    }

    public async ValueTask DisposeAsync()
    {
        Stop();
        _cache.Invalidated -= HandleInvalidated;
        _optionsSubscription?.Dispose();

        if (_loop is { } loop)
        {
            try { await loop.ConfigureAwait(false); }
            catch (OperationCanceledException) { }
        }

        _closed.Dispose();
        lock (_gate)
            _wake.Dispose();
    }
}

/// <summary>Result of one <see cref="SessionRevalidationCircuitHandler.RevalidateAsync"/> pass.</summary>
internal enum RevalidationOutcome
{
    /// <summary>Nobody is signed in on the circuit; nothing to check.</summary>
    Anonymous,
    /// <summary>Signed in, but the connection carried no Session cookie to check.</summary>
    NoToken,
    /// <summary>The source still returns the same identity.</summary>
    Unchanged,
    /// <summary>Same user, different name, roles or permissions — applied and notified.</summary>
    Updated,
    /// <summary>Unknown token or a different user — the circuit is now anonymous.</summary>
    SignedOut,
    /// <summary>The source threw; the circuit keeps its identity.</summary>
    Failed,
}
