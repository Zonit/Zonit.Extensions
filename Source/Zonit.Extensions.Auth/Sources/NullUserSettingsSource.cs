using System.Collections.ObjectModel;

namespace Zonit.Extensions.Auth;

/// <summary>Stores nothing: the default until the host registers its own <see cref="IUserSettingsSource"/>.</summary>
internal sealed class NullUserSettingsSource : IUserSettingsSource
{
    internal static NullUserSettingsSource Instance { get; } = new();

    public ValueTask<IReadOnlyDictionary<string, string>> GetAsync(Guid userId, CancellationToken cancellationToken = default)
        => new(ReadOnlyDictionary<string, string>.Empty);

    public Task SetAsync(Guid userId, string key, string value, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task RemoveAsync(Guid userId, string key, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
