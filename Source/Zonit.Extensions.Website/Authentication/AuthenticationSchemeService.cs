using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Text.Encodings.Web;
using Zonit.Extensions.Auth;

namespace Zonit.Extensions.Website.Authentication;

/// <summary>
/// Cookie-based authentication handler that converts the <c>Session</c> cookie into a
/// <see cref="System.Security.Claims.ClaimsPrincipal"/> via <see cref="IAuthSource"/>
/// and <see cref="IdentityClaimsBuilder"/>.
/// </summary>
/// <remarks>
/// <para><see cref="IAuthSource"/> is resolved from the request scope only when a lookup is
/// actually needed, not injected through the constructor. The handler is created for every
/// request that reaches <c>UseAuthentication</c>, static assets included, and a consumer's
/// <see cref="IAuthSource"/> usually drags a <c>DbContext</c> along with it.</para>
///
/// <para>Requests for <c>MapStaticAssets</c> endpoints that no authorization rule applies to are
/// left anonymous without a lookup — see <see cref="StaticAssetAuthentication"/>.</para>
///
/// <para>The answer is cached per token (hashed) for
/// <see cref="SessionAuthenticationOptions.CacheDuration"/> — see <see cref="SessionIdentityCache"/>
/// and <see cref="IAuthSessionCache"/> for invalidation.</para>
///
/// <para><b>Ticket lifetime.</b> A successful ticket expires after
/// <see cref="SessionAuthenticationOptions.TicketLifetime"/>. That is what lets .NET 11's circuit
/// authentication refresh work for this scheme: SignalR reports the lifetime to the client, which
/// re-authenticates the live connection before it runs out. The refresh request (the endpoint
/// carrying <see cref="AuthenticationRefreshMetadata"/>) asks <see cref="IAuthSource"/> directly,
/// so a circuit's periodic re-check is never answered by the cache.</para>
/// </remarks>
public sealed class AuthenticationSchemeService(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder
    ) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    /// <summary>Name of the ASP.NET Core authentication scheme this handler is registered as.</summary>
    public const string SchemeName = AuthExtensions.SchemeName;

    /// <inheritdoc />
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var sessionValue = Request.Cookies[AuthExtensions.SessionCookieName];
        if (string.IsNullOrEmpty(sessionValue))
            return AuthenticateResult.NoResult();

        // A CSS file does not care who asked for it. NoResult (not Fail) so the request simply
        // proceeds anonymously, exactly like a request without the cookie.
        if (await StaticAssetAuthentication.IsAnonymousStaticAssetAsync(Context))
            return AuthenticateResult.NoResult();

        // Cached for SessionAuthenticationOptions.CacheDuration; IAuthSource is resolved from this
        // request's scope only on a miss. A circuit's authentication refresh skips the cache: it
        // is the periodic re-check, and must see a revoked session or a removed role.
        //
        // An exception from IAuthSource (store down) is deliberately NOT caught. Fail or NoResult
        // would read as "nobody": SignalR would hand that principal to the circuit on a refresh or a
        // reconnect, and the provider signs the user out. Unhandled, it fails the request with a 5xx
        // before SignalR sees it — the client keeps the circuit and reconnects later.
        var services = Context.RequestServices;
        var cache = services.GetRequiredService<SessionIdentityCache>();
        var identity = IsAuthenticationRefresh(Context)
            ? await RefreshAsync(cache, sessionValue, services)
            : await cache.GetAsync(sessionValue, services, Context.RequestAborted);
        if (!identity.HasValue)
            return AuthenticateResult.Fail("Unauthorized");

        var principal = IdentityClaimsBuilder.BuildPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, CreateProperties(cache.Settings.TicketLifetime), SchemeName);

        return AuthenticateResult.Success(ticket);
    }

    /// <summary>
    /// The circuit's re-check. A failure is counted (<c>zonit.website.circuit.refreshes</c>, outcome
    /// <c>failed</c>) and logged (event 1121) from an exception filter that declines it: the
    /// exception leaves unhandled, with its stack, exactly as without the filter.
    /// </summary>
    private async ValueTask<Identity> RefreshAsync(SessionIdentityCache cache, string token, IServiceProvider services)
    {
        try
        {
            return await cache.RefreshAsync(token, services, Context.RequestAborted);
        }
        catch (Exception error) when (!Context.RequestAborted.IsCancellationRequested && RefreshFailed(services, error))
        {
            throw;   // never reached: RefreshFailed declines
        }
    }

    private bool RefreshFailed(IServiceProvider services, Exception error)
    {
        services.GetRequiredService<SessionAuthenticationMetrics>().CircuitRefreshFailed(error, CircuitRefreshTrigger.Connection);
        SessionAuthenticationLog.CircuitRefreshFailed(Logger, error.GetType().FullName ?? error.GetType().Name);
        return false;
    }

    private AuthenticationProperties CreateProperties(TimeSpan lifetime)
        => lifetime > TimeSpan.Zero
            ? new AuthenticationProperties { ExpiresUtc = TimeProvider.GetUtcNow() + lifetime }
            : new AuthenticationProperties();

    private static bool IsAuthenticationRefresh(HttpContext context)
        => context.GetEndpoint()?.Metadata.GetMetadata<AuthenticationRefreshMetadata>() is not null;
}
