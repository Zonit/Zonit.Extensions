using System.Diagnostics.Metrics;

namespace Zonit.Extensions.Website.Authentication;

/// <summary>
/// Instruments of the session token cache and the circuit authentication refresh, on the
/// <see cref="MeterName"/> meter.
/// </summary>
/// <remarks>
/// <para>Every method checks <see cref="Instrument.Enabled"/> first and passes its tags as
/// constants, so with nobody listening a measurement costs one field read and allocates nothing.</para>
///
/// <para><b>Lookups are one counter with a result tag</b>, not two counters: the sum over both
/// results is meaningful on its own (every authentication that reached the cache), and the hit ratio
/// is <c>hit / sum</c> within one instrument — the shape the framework's own counters use
/// (<c>aspnetcore.routing.match_attempts</c>, <c>dotnet.cache.requests</c>).</para>
///
/// <para><b>No duration instrument.</b> A refresh is its own HTTP request (<c>POST …/_blazor/refresh</c>):
/// its duration and status are already in ASP.NET Core's <c>http.server.request.duration</c>.</para>
/// </remarks>
internal sealed class SessionAuthenticationMetrics
{
    /// <summary>The meter, named after the assembly that holds the instrumented code.</summary>
    public const string MeterName = "Zonit.Extensions.Website";

    public const string CacheLookups = "zonit.website.session_cache.lookups";
    public const string CacheInvalidations = "zonit.website.session_cache.invalidations";
    public const string CircuitRefreshes = "zonit.website.circuit.refreshes";

    public const string ResultTag = "zonit.session_cache.result";
    public const string InvalidationKindTag = "zonit.session_cache.invalidation.kind";
    public const string OutcomeTag = "zonit.circuit.refresh.outcome";
    public const string TriggerTag = "zonit.circuit.refresh.trigger";
    public const string ErrorTypeTag = "error.type";

    private readonly Counter<long> _lookups;
    private readonly Counter<long> _invalidations;
    private readonly Counter<long> _refreshes;

    public SessionAuthenticationMetrics(IMeterFactory meterFactory)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);

        var meter = meterFactory.Create(MeterName);
        _lookups = meter.CreateCounter<long>(CacheLookups, "{lookup}",
            "Session token lookups that reached the cache: answered from it (hit) or passed to IAuthSource (miss).");
        _invalidations = meter.CreateCounter<long>(CacheInvalidations, "{invalidation}",
            "IAuthSessionCache invalidations, by kind: one token, or every session of a user.");
        _refreshes = meter.CreateCounter<long>(CircuitRefreshes, "{refresh}",
            "Re-checks of a live interactive server circuit's session, by outcome and trigger: its connection re-authenticated (authentication refresh or reconnect), or an IAuthSessionCache invalidation.");
    }

    public void CacheHit()
    {
        if (_lookups.Enabled)
            _lookups.Add(1, new KeyValuePair<string, object?>(ResultTag, "hit"));
    }

    public void CacheMiss()
    {
        if (_lookups.Enabled)
            _lookups.Add(1, new KeyValuePair<string, object?>(ResultTag, "miss"));
    }

    public void TokenInvalidated()
    {
        if (_invalidations.Enabled)
            _invalidations.Add(1, new KeyValuePair<string, object?>(InvalidationKindTag, "token"));
    }

    public void UserInvalidated()
    {
        if (_invalidations.Enabled)
            _invalidations.Add(1, new KeyValuePair<string, object?>(InvalidationKindTag, "user"));
    }

    public void CircuitRefreshed(CircuitRefreshOutcome outcome, CircuitRefreshTrigger trigger)
    {
        if (_refreshes.Enabled)
            _refreshes.Add(1,
                new KeyValuePair<string, object?>(OutcomeTag, outcome switch
                {
                    CircuitRefreshOutcome.Updated => "updated",
                    CircuitRefreshOutcome.Unchanged => "unchanged",
                    CircuitRefreshOutcome.SignedOut => "signed_out",
                    _ => "ignored",
                }),
                new KeyValuePair<string, object?>(TriggerTag, Name(trigger)));
    }

    /// <summary>
    /// A re-check whose <c>IAuthSource</c> lookup threw: a refresh request (it never reached the
    /// circuit) or the lookup after an invalidation (the circuit keeps its identity).
    /// </summary>
    public void CircuitRefreshFailed(Exception error, CircuitRefreshTrigger trigger)
    {
        if (_refreshes.Enabled)
            _refreshes.Add(1,
                new KeyValuePair<string, object?>(OutcomeTag, "failed"),
                new KeyValuePair<string, object?>(TriggerTag, Name(trigger)),
                new KeyValuePair<string, object?>(ErrorTypeTag, error.GetType().FullName));
    }

    private static string Name(CircuitRefreshTrigger trigger)
        => trigger == CircuitRefreshTrigger.Invalidation ? "invalidation" : "connection";
}

/// <summary>Why a live circuit's session was re-checked.</summary>
internal enum CircuitRefreshTrigger
{
    /// <summary>Its connection re-authenticated: .NET 11's authentication refresh, or a reconnect.</summary>
    Connection,

    /// <summary>An <c>IAuthSessionCache</c> invalidation on this node pushed a re-check into it.</summary>
    Invalidation,
}

/// <summary>What a re-authentication did to a live circuit's identity.</summary>
internal enum CircuitRefreshOutcome
{
    /// <summary>Same user; name, roles or permissions changed — the circuit was notified.</summary>
    Updated,

    /// <summary>Same user and snapshot, or still anonymous — nothing raised.</summary>
    Unchanged,

    /// <summary>No session, or another user — the circuit was signed out.</summary>
    SignedOut,

    /// <summary>Not applied: the app set the identity itself, or the circuit started anonymous.</summary>
    Ignored,
}
