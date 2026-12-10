using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticAssets;
using Microsoft.Extensions.DependencyInjection;

namespace Zonit.Extensions.Website.Authentication;

/// <summary>
/// Decides whether a request can be answered without knowing who sent it, so the session
/// handler can skip the <see cref="Auth.IAuthSource"/> lookup.
/// </summary>
/// <remarks>
/// <para><b>Why.</b> <c>UseAuthentication</c> runs for every request that reaches the endpoint
/// stage, and <c>MapStaticAssets</c> endpoints are matched after it. A signed-in user loading one
/// page pulls dozens of CSS, JS, font and image files; each of them used to resolve the
/// <c>Session</c> cookie through <c>IAuthSource.GetByTokenAsync</c>, which in a typical consumer
/// is two or three database queries per file.</para>
///
/// <para><b>Why the endpoint, not the path.</b> The decision is made from the matched endpoint's
/// metadata: <see cref="StaticAssetDescriptor"/> is attached to every endpoint that
/// <c>MapStaticAssets</c> creates and to nothing else. The extension list in
/// <c>WebsiteRequestFilter</c> is a fast path, not a security boundary: a JSON API endpoint or a
/// private-file middleware can legitimately serve <c>.json</c> or <c>.pdf</c> and needs the
/// principal, and skipping authentication for those by file extension would quietly turn them
/// anonymous.</para>
///
/// <para><b>Authorization still wins.</b> The lookup is skipped only when nothing could ask for
/// the principal: the asset endpoint carries no authorization metadata of its own, and either no
/// fallback policy is configured or the endpoint allows anonymous access. An app that protects
/// every endpoint with <c>AuthorizationOptions.FallbackPolicy</c> keeps authenticating its static
/// assets, because the fallback policy applies to them.</para>
///
/// <para><b>When the endpoint is not known yet.</b> Authentication that runs before this Site's
/// routing (for example the authentication middleware <c>WebApplication</c> adds on its own when a
/// host mounts only sub-sites) sees no endpoint and cannot tell an asset from a page, so it does
/// the lookup.</para>
/// </remarks>
internal static class StaticAssetAuthentication
{
    /// <summary>
    /// <see langword="true"/> when the matched endpoint is a static asset that no authorization
    /// rule can apply to, so authenticating the request would be wasted work.
    /// </summary>
    public static async ValueTask<bool> IsAnonymousStaticAssetAsync(HttpContext context)
    {
        var metadata = context.GetEndpoint()?.Metadata;
        if (metadata?.GetMetadata<StaticAssetDescriptor>() is null)
            return false;

        // Someone attached authorization to the asset endpoint itself
        // (e.g. MapStaticAssets().RequireAuthorization() in a hook) — authenticate.
        if (metadata.GetMetadata<IAuthorizeData>() is not null
            || metadata.GetMetadata<AuthorizationPolicy>() is not null
            || metadata.GetMetadata<IAuthorizationRequirementData>() is not null)
            return false;

        if (metadata.GetMetadata<IAllowAnonymous>() is not null)
            return true;

        // No authorization metadata: the endpoint is open unless the app has a fallback policy.
        var policies = context.RequestServices.GetService<IAuthorizationPolicyProvider>();
        return policies is null || await policies.GetFallbackPolicyAsync().ConfigureAwait(false) is null;
    }
}
