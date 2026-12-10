namespace Zonit.Extensions.Auth;

/// <summary>
/// Invalidation hooks for the session-token cache that sits in front of
/// <see cref="IAuthSource.GetByTokenAsync"/>.
/// </summary>
/// <remarks>
/// <para><c>Zonit.Extensions.Website</c> caches what a <c>Session</c> token resolves to for a short
/// time (60 s by default), so a page and its API calls do not each query the database. An auth
/// plug-in therefore has to say when that answer changes:</para>
/// <list type="bullet">
///   <item><b>Sign-out / session revocation</b> — <see cref="InvalidateTokenAsync"/> with the
///         session token.</item>
///   <item><b>Role or permission change, user disabled or deleted, "sign out everywhere"</b> —
///         <see cref="InvalidateUserAsync"/> with the user id.</item>
///   <item><b>A token that starts resolving to someone</b> (a pre-authentication token upgraded
///         after two-factor, a token issued before its row was committed) —
///         <see cref="InvalidateTokenAsync"/>, because "unknown token" answers are cached too.</item>
/// </list>
/// <para><b>Open tabs.</b> With <c>Zonit.Extensions.Website</c>, both calls also re-check the live
/// interactive circuits on this node that the token or user concerns — one <see cref="IAuthSource"/>
/// lookup per session — and complete once those circuits were handed the answer: a revoked session
/// signs them out at once, a changed role updates them. Circuits on other nodes follow at their next
/// authentication refresh. Call them after the change is saved.</para>
/// <para>Without <c>Zonit.Extensions.Website</c> (a worker, a console host) the registered
/// implementation does nothing, so calling it is always safe.</para>
/// </remarks>
public interface IAuthSessionCache
{
    /// <summary>Forgets what <paramref name="token"/> resolves to; the next request looks it up again.</summary>
    ValueTask InvalidateTokenAsync(string token, CancellationToken cancellationToken = default);

    /// <summary>Forgets every cached token of the user with <paramref name="userId"/>.</summary>
    ValueTask InvalidateUserAsync(Guid userId, CancellationToken cancellationToken = default);
}
