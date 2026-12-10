using Microsoft.AspNetCore.Authentication;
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
        // request's scope only on a miss.
        var identity = await Context.RequestServices.GetRequiredService<SessionIdentityCache>()
            .GetAsync(sessionValue, Context.RequestServices, Context.RequestAborted);
        if (!identity.HasValue)
            return AuthenticateResult.Fail("Unauthorized");

        var principal = IdentityClaimsBuilder.BuildPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, SchemeName);

        return AuthenticateResult.Success(ticket);
    }
}
