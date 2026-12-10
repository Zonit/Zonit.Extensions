using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Zonit.Extensions.Auth;

namespace Zonit.Extensions.Website.Authentication;

/// <summary>
/// The live interactive circuits on this node, indexed by the session token their connection carried
/// and by the user it authenticated as — so an <see cref="IAuthSessionCache"/> invalidation reaches
/// the circuits it concerns at once instead of at their next authentication refresh.
/// </summary>
/// <remarks>
/// <para><b>Lifecycle.</b> <see cref="CircuitSessionTracker"/> adds a circuit when its connection
/// comes up with a <c>Session</c> cookie (again on every reconnect, so a rotated cookie is followed)
/// and removes it when the circuit closes; the circuit's
/// <see cref="SessionAuthenticationService"/> removes it too when its scope is disposed. The user index
/// follows the connection's identity as refreshes and re-checks change it.</para>
///
/// <para><b>Re-check, not a blind sign-out.</b> An invalidation means "what this session or user
/// resolves to has changed" — a revoked session, but also a removed role, which must not sign anyone
/// out. Each distinct token among the affected circuits is looked up once in
/// <see cref="IAuthSource"/>, in a scope of its own (never the circuit's, whose <c>DbContext</c> may be
/// busy rendering) and past the token cache, and the answer is handed to each circuit exactly as a
/// circuit authentication refresh would hand it: nobody or another user → signed out; the same user →
/// name, roles and permissions updated. A source that throws signs nobody out: the circuits keep their
/// identity until their next refresh.</para>
///
/// <para><b>Cost.</b> Nothing on the request path: the registry is touched when a circuit connects,
/// reconnects or closes, when its connection's user changes, and on an invalidation. No timer.</para>
///
/// <para><b>Scope.</b> This node only. A circuit on another node learns of the change at its next
/// authentication refresh (≤ <see cref="SessionAuthenticationOptions.TicketLifetime"/> / 2).</para>
/// </remarks>
internal sealed class CircuitSessionRegistry(IServiceScopeFactory scopes, ILogger<CircuitSessionRegistry> logger)
{
    private readonly Lock _gate = new();
    private readonly Dictionary<SessionAuthenticationService, Entry> _circuits = [];
    private readonly Dictionary<string, List<Entry>> _byToken = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, List<Entry>> _byUser = [];

    /// <summary>Circuits currently registered — for tests.</summary>
    internal int Count
    {
        get
        {
            lock (_gate)
                return _circuits.Count;
        }
    }

    /// <summary>
    /// Registers <paramref name="circuit"/> under <paramref name="token"/>, the <c>Session</c> cookie its
    /// connection carried, and <paramref name="user"/>, the user that connection authenticated as
    /// (<see cref="Guid.Empty"/> for nobody). A circuit already registered is moved.
    /// </summary>
    public void Track(SessionAuthenticationService circuit, string token, Guid user)
    {
        ArgumentNullException.ThrowIfNull(circuit);
        ArgumentException.ThrowIfNullOrEmpty(token);

        var key = SessionIdentityCache.Key(token);
        lock (_gate)
        {
            if (_circuits.TryGetValue(circuit, out var entry))
            {
                if (entry.Token == token && entry.User == user)
                    return;
                Unindex(entry);
            }

            entry = new Entry(circuit, token, key, user);
            _circuits[circuit] = entry;
            Add(_byToken, key, entry);
            if (user != Guid.Empty)
                Add(_byUser, user, entry);
        }
    }

    /// <summary>Removes <paramref name="circuit"/>, if it is registered.</summary>
    public void Untrack(SessionAuthenticationService circuit)
    {
        lock (_gate)
        {
            if (_circuits.Remove(circuit, out var entry))
                Unindex(entry);
        }
    }

    /// <summary>The user <paramref name="circuit"/>'s connection is authenticated as has changed.</summary>
    public void UserChanged(SessionAuthenticationService circuit, Guid user)
    {
        lock (_gate)
        {
            if (!_circuits.TryGetValue(circuit, out var entry) || entry.User == user)
                return;

            if (entry.User != Guid.Empty)
                Remove(_byUser, entry.User, entry);
            entry.User = user;
            if (user != Guid.Empty)
                Add(_byUser, user, entry);
        }
    }

    /// <summary>
    /// Re-checks the circuits whose connection carried <paramref name="token"/>. Returns once they were
    /// handed the answer (each applies it on its own dispatcher).
    /// </summary>
    public Task RecheckTokenAsync(string token, CancellationToken cancellationToken)
    {
        SessionAuthenticationService[] circuits;
        lock (_gate)
        {
            if (_circuits.Count == 0)
                return Task.CompletedTask;
            if (!_byToken.TryGetValue(SessionIdentityCache.Key(token), out var entries))
                return Task.CompletedTask;
            circuits = [.. entries.Select(e => e.Circuit)];
        }

        return RecheckAsync(token, circuits, cancellationToken);
    }

    /// <summary>
    /// Re-checks every circuit whose connection is authenticated as <paramref name="userId"/>: one
    /// <see cref="IAuthSource"/> lookup per distinct session token, run concurrently.
    /// </summary>
    public Task RecheckUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        (string Token, SessionAuthenticationService[] Circuits)[] sessions;
        lock (_gate)
        {
            if (!_byUser.TryGetValue(userId, out var entries))
                return Task.CompletedTask;
            sessions = [.. entries
                .GroupBy(e => e.Token, StringComparer.Ordinal)
                .Select(g => (g.Key, g.Select(e => e.Circuit).ToArray()))];
        }

        return sessions.Length == 1
            ? RecheckAsync(sessions[0].Token, sessions[0].Circuits, cancellationToken)
            : Task.WhenAll(sessions.Select(s => RecheckAsync(s.Token, s.Circuits, cancellationToken)));
    }

    private async Task RecheckAsync(string token, SessionAuthenticationService[] circuits, CancellationToken cancellationToken)
    {
        Identity fresh;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            fresh = await scope.ServiceProvider.GetRequiredService<IAuthSource>()
                .GetByTokenAsync(token, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (error is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // An outage of the user store is not a sign-out: the circuits keep their identity, and
            // their next authentication refresh tries again.
            SessionAuthenticationLog.CircuitRecheckFailed(logger, circuits.Length, error);
            foreach (var circuit in circuits)
                circuit.RecheckFailed(error);
            return;
        }

        foreach (var circuit in circuits)
            circuit.Recheck(fresh);
    }

    private void Unindex(Entry entry)
    {
        Remove(_byToken, entry.TokenKey, entry);
        if (entry.User != Guid.Empty)
            Remove(_byUser, entry.User, entry);
    }

    private static void Add<TKey>(Dictionary<TKey, List<Entry>> index, TKey key, Entry entry) where TKey : notnull
    {
        if (!index.TryGetValue(key, out var entries))
            index[key] = entries = [];
        entries.Add(entry);
    }

    private static void Remove<TKey>(Dictionary<TKey, List<Entry>> index, TKey key, Entry entry) where TKey : notnull
    {
        if (!index.TryGetValue(key, out var entries))
            return;
        entries.Remove(entry);
        if (entries.Count == 0)
            index.Remove(key);
    }

    /// <summary>One registered circuit. <see cref="User"/> is guarded by the registry's lock.</summary>
    private sealed class Entry(SessionAuthenticationService circuit, string token, string tokenKey, Guid user)
    {
        public SessionAuthenticationService Circuit { get; } = circuit;

        /// <summary>The raw token — needed to ask <see cref="IAuthSource"/>; never logged, never a key.</summary>
        public string Token { get; } = token;

        /// <summary>The token's hash, the same key the session cache uses.</summary>
        public string TokenKey { get; } = tokenKey;

        public Guid User { get; set; } = user;
    }
}
