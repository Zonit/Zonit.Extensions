using Zonit.Extensions.Auth.Repositories;

namespace Zonit.Extensions.Auth.Services;

/// <summary>
/// Default read-side adapter over <see cref="IAuthenticatedRepository"/>. Forwards
/// the repository's <c>OnChange</c> event so any consumer that injects only the
/// provider (e.g. Blazor's <c>AuthenticationStateProvider</c>) can react to
/// sign-in / sign-out without taking a hard dependency on the write surface.
/// </summary>
internal sealed class AuthenticatedService : IAuthenticatedProvider, IDisposable
{
    private readonly IAuthenticatedRepository _repository;
    private readonly UserSettingsService _settings;

    public AuthenticatedService(IAuthenticatedRepository repository, UserSettingsService settings)
    {
        _repository = repository;
        _settings = settings;
        _repository.OnChange += HandleRepositoryChanged;
    }

    public Identity Current => _repository.Current;

    public event Action? OnChange;

    /// <inheritdoc />
    public ValueTask<TSetting> GetSettingAsync<TSetting>(CancellationToken cancellationToken = default)
        where TSetting : class, IUserSetting, new()
        => _settings.GetAsync<TSetting>(cancellationToken);

    /// <inheritdoc />
    public ValueTask SetSettingAsync<TSetting>(TSetting setting, CancellationToken cancellationToken = default)
        where TSetting : class, IUserSetting, new()
        => _settings.SetAsync(setting, cancellationToken);

    /// <inheritdoc />
    public ValueTask ResetSettingAsync<TSetting>(CancellationToken cancellationToken = default)
        where TSetting : class, IUserSetting, new()
        => _settings.ResetAsync<TSetting>(cancellationToken);

    private void HandleRepositoryChanged() => OnChange?.Invoke();

    public void Dispose()
    {
        _repository.OnChange -= HandleRepositoryChanged;
    }
}