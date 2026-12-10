namespace Zonit.Extensions.Auth.Repositories;

/// <summary>
/// Per-request / per-circuit storage of the currently authenticated <see cref="Identity"/>.
/// Lifecycle: <c>Scoped</c>. <c>SessionMiddleware</c> populates it once per request.
/// </summary>
public interface IAuthenticatedRepository
{
    /// <summary>Currently set identity, or <see cref="Identity.Empty"/> if none.</summary>
    Identity Current { get; }

    /// <summary>Stores the identity snapshot for the lifetime of the current scope.</summary>
    void Initialize(Identity identity);

    /// <summary>
    /// Raised after <see cref="Initialize"/> when the new identity differs from the
    /// previously stored one — a different <see cref="Identity.Id"/>, <see cref="Identity.Name"/>,
    /// or set of <see cref="Identity.Roles"/> / <see cref="Identity.Permissions"/> (order-insensitive).
    /// Not <see cref="Identity.Equals(Identity)"/>, which compares the id alone: a role granted to
    /// the signed-in user has to notify too.
    /// Used by Blazor's <c>AuthenticationStateProvider</c> implementation to
    /// notify <c>&lt;AuthorizeView&gt;</c> and the cascading <c>Task&lt;AuthenticationState&gt;</c>
    /// after a sign-in / sign-out / permission change within a long-lived circuit.
    /// </summary>
    event Action? OnChange;
}