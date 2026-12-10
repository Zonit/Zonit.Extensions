using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace Zonit.Extensions.Website.Authentication;

/// <summary>
/// Hands the circuit's dispatcher to <see cref="SessionAuthenticationService"/>, so a principal
/// the host pushes in from SignalR (reconnect, authentication refresh) reaches
/// <c>IAuthenticatedRepository.OnChange</c> subscribers on the thread they may render from.
/// </summary>
/// <remarks>
/// Circuit handlers are called on the circuit's dispatcher, so <see cref="SynchronizationContext.Current"/>
/// in <see cref="OnCircuitOpenedAsync"/> is the renderer's context. Does nothing when the app has
/// replaced the <see cref="AuthenticationStateProvider"/>.
/// </remarks>
internal sealed class CircuitDispatcherCapture(AuthenticationStateProvider provider) : CircuitHandler
{
    public override Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        if (provider is SessionAuthenticationService session)
            session.UseDispatcher(SynchronizationContext.Current);

        return Task.CompletedTask;
    }

    public override Task OnCircuitClosedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        if (provider is SessionAuthenticationService session)
            session.UseDispatcher(null);

        return Task.CompletedTask;
    }
}
