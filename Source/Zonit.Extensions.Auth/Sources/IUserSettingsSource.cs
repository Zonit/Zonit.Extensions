namespace Zonit.Extensions.Auth;

/// <summary>
/// Stores the users' settings (<see cref="IUserSetting"/>, <see cref="UserSettingAttribute"/>) for the
/// library. The auth plug-in implements it next to <see cref="IAuthSource"/>.
/// </summary>
/// <remarks>
/// <para>Without an implementation nothing is stored: every read gives the defaults.</para>
/// <para><b>Cache <see cref="GetAsync"/>.</b> It runs for every page that uses a setting. The values are
/// small, so an entry with all of a user's settings, updated by the two write methods, is enough.</para>
/// <para><b>Safe to call from any thread.</b> A change made on a page is written about a second later, off
/// the page's own thread. Register a singleton that opens its own database context for each call.</para>
/// </remarks>
public interface IUserSettingsSource
{
    /// <summary>Everything stored for the user: key to JSON. Empty when there is nothing.</summary>
    ValueTask<IReadOnlyDictionary<string, string>> GetAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates or replaces one value. <paramref name="key"/> has at most 200 characters and
    /// <paramref name="value"/>, a JSON text, at most 4000.
    /// </summary>
    Task SetAsync(Guid userId, string key, string value, CancellationToken cancellationToken = default);

    /// <summary>Removes one value, so the user is back to the default. Does nothing when there is none.</summary>
    Task RemoveAsync(Guid userId, string key, CancellationToken cancellationToken = default);
}
