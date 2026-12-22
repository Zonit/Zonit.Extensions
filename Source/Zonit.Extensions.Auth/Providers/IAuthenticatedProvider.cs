namespace Zonit.Extensions.Auth;

/// <summary>
/// Exposes the currently authenticated <see cref="Identity"/> in a scoped (per request /
/// per circuit) manner. <see cref="Identity"/> is a lightweight snapshot containing Id,
/// display name, roles and permissions — sufficient for UI / authorization decisions.
/// </summary>
/// <remarks>
/// For anonymous users <see cref="Current"/> is <see cref="Identity.Empty"/>
/// (its <see cref="Identity.HasValue"/> is <c>false</c>). Consumers should branch on that.
/// </remarks>
public interface IAuthenticatedProvider
{
    /// <summary>Currently authenticated identity, or <see cref="Identity.Empty"/> for anonymous.</summary>
    Identity Current { get; }

    /// <summary><c>true</c> when <see cref="Current"/> is a non-empty identity.</summary>
    bool IsAuthenticated => Current.HasValue;

    /// <summary>
    /// Raised when <see cref="Current"/> changes (e.g. after a sign-in or sign-out
    /// inside the current Blazor circuit). Mirrors the read-side <c>OnChange</c>
    /// pattern used by the other Zonit providers (workspace / catalog / culture).
    /// </summary>
    event Action? OnChange;

    /// <summary>
    /// The user's <typeparamref name="TSetting"/>, or a new one with its defaults when nothing is stored or
    /// nobody is signed in. Never <see langword="null"/>. Changing the returned object stores nothing until
    /// <see cref="SetSettingAsync{TSetting}"/>.
    /// </summary>
    /// <example>
    /// <code>
    /// var list = await Authenticated.GetSettingAsync&lt;ProductListSettings&gt;();
    /// list.PageSize = 50;
    /// await Authenticated.SetSettingAsync(list);
    /// </code>
    /// </example>
    ValueTask<TSetting> GetSettingAsync<TSetting>(CancellationToken cancellationToken = default)
        where TSetting : class, IUserSetting, new();

    /// <summary>
    /// Stores <paramref name="setting"/> for the user. Does nothing when nobody is signed in.
    /// </summary>
    /// <exception cref="ArgumentException">The setting takes more than 4000 characters of JSON.</exception>
    ValueTask SetSettingAsync<TSetting>(TSetting setting, CancellationToken cancellationToken = default)
        where TSetting : class, IUserSetting, new();

    /// <summary>Removes the stored <typeparamref name="TSetting"/>, so the user is back to the defaults.</summary>
    ValueTask ResetSettingAsync<TSetting>(CancellationToken cancellationToken = default)
        where TSetting : class, IUserSetting, new();
}
