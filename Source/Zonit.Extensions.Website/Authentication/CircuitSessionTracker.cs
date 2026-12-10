using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.Http;
using Zonit.Extensions.Auth;

namespace Zonit.Extensions.Website.Authentication;

/// <summary>
/// Keeps <see cref="CircuitSessionRegistry"/> current for one circuit: registers it under the
/// <c>Session</c> cookie of its connection when the connection comes up, and removes it when the
/// circuit closes.
/// </summary>
/// <remarks>
/// <para>The connection request (WebSocket upgrade, or the first long poll) carries the browser's
/// cookies, and a circuit handler runs inside that connection's hub call. A reconnect registers again,
/// so a rotated cookie is followed; a connection without the cookie removes the registration. When no
/// <see cref="HttpContext"/> is available, what an earlier connection gave is kept.</para>
///
/// <para>Does nothing when the app has replaced the <see cref="AuthenticationStateProvider"/>.</para>
/// </remarks>
internal sealed class CircuitSessionTracker(
        AuthenticationStateProvider provider,
        CircuitSessionRegistry registry,
        IHttpContextAccessor http)
    : CircuitHandler
{
    public override Task OnConnectionUpAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        if (provider is not SessionAuthenticationService session || http.HttpContext is not { } context)
            return Task.CompletedTask;

        var token = context.Request.Cookies[AuthExtensions.SessionCookieName];
        if (string.IsNullOrEmpty(token))
            registry.Untrack(session);
        else
            registry.Track(session, token, session.HostUserId);

        return Task.CompletedTask;
    }

    public override Task OnCircuitClosedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        if (provider is SessionAuthenticationService session)
            registry.Untrack(session);

        return Task.CompletedTask;
    }
}
