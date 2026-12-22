using System.Text.Json;
using Microsoft.Extensions.Logging;
using Zonit.Extensions.Auth.Repositories;
using Zonit.Extensions.Auth.Settings;

namespace Zonit.Extensions.Auth.Services;

/// <summary>
/// The signed-in user's settings in one scope (request, circuit, job): reads them, saves explicit changes
/// at once and gathers the changes made on pages into one write a second later.
/// </summary>
internal sealed class UserSettingsService(
    IUserSettingsSource source,
    IAuthenticatedRepository identity,
    ILogger<UserSettingsService>? logger = null,
    TimeProvider? time = null) : IAsyncDisposable, IDisposable
{
    internal const int MaxValueLength = 4000;

    internal static readonly TimeSpan SaveDelay = TimeSpan.FromSeconds(1);

    private readonly Dictionary<(Guid User, string Key), string> _pending = [];
    private readonly SemaphoreSlim _writing = new(1, 1);
    private readonly CancellationTokenSource _closing = new();
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private bool _scheduled;

    /// <summary>The signed-in user, or <see cref="Guid.Empty"/>.</summary>
    internal Guid User => identity.Current.Id;

    internal async ValueTask<TSetting> GetAsync<TSetting>(CancellationToken cancellationToken) where TSetting : class, IUserSetting, new()
    {
        var key = UserSettingsMetadata.KeyOfSetting<TSetting>();
        var stored = await ReadAsync(cancellationToken);
        if (!stored.TryGetValue(key, out var json))
            return new TSetting();

        try
        {
            return JsonSerializer.Deserialize(json, UserSettingsMetadata.Json.GetTypeInfo<TSetting>()) ?? new TSetting();
        }
        catch (JsonException error)
        {
            Unreadable(key, error);
            return new TSetting();
        }
    }

    internal async ValueTask SetAsync<TSetting>(TSetting setting, CancellationToken cancellationToken) where TSetting : class, IUserSetting, new()
    {
        ArgumentNullException.ThrowIfNull(setting);

        var key = UserSettingsMetadata.KeyOfSetting<TSetting>();
        if (User == Guid.Empty)
            return;

        var json = JsonSerializer.Serialize(setting, UserSettingsMetadata.Json.GetTypeInfo<TSetting>());
        if (json.Length > MaxValueLength)
            throw new ArgumentException(
                $"The user setting '{key}' takes {json.Length} characters of JSON; the limit is {MaxValueLength}.", nameof(setting));

        await WriteAsync(key, json, cancellationToken);
    }

    internal ValueTask ResetAsync<TSetting>(CancellationToken cancellationToken) where TSetting : class, IUserSetting, new()
    {
        var key = UserSettingsMetadata.KeyOfSetting<TSetting>();
        return User == Guid.Empty ? ValueTask.CompletedTask : new(WriteAsync(key, null, cancellationToken));
    }

    /// <summary>Everything stored for the signed-in user, with the changes still waiting to be written.</summary>
    internal async ValueTask<IReadOnlyDictionary<string, string>> ReadAsync(CancellationToken cancellationToken)
    {
        var user = User;
        if (user == Guid.Empty)
            return System.Collections.ObjectModel.ReadOnlyDictionary<string, string>.Empty;

        var stored = await source.GetAsync(user, cancellationToken);
        lock (_pending)
        {
            if (_pending.Count == 0)
                return stored;

            var merged = new Dictionary<string, string>(stored, StringComparer.Ordinal);
            foreach (var ((owner, key), json) in _pending)
            {
                if (owner == user)
                    merged[key] = json;
            }
            return merged;
        }
    }

    /// <summary>
    /// Saves a change made on a page within <see cref="SaveDelay"/>, together with the others made in that
    /// time. Whatever is still waiting is written when the scope closes.
    /// </summary>
    internal void Queue(string key, string json)
    {
        var user = User;
        if (user == Guid.Empty)
            return;

        if (json.Length > MaxValueLength)
        {
            logger?.LogWarning(
                "The user setting {Key} was not saved: it takes {Length} characters of JSON and the limit is {Limit}.",
                key, json.Length, MaxValueLength);
            return;
        }

        lock (_pending)
        {
            _pending[(user, key)] = json;
            if (_scheduled)
                return;
            _scheduled = true;
        }

        _ = SaveLaterAsync();
    }

    internal void Unreadable(string key, JsonException error)
        => logger?.LogWarning(error, "The stored user setting {Key} cannot be read; the default is used.", key);

    internal void Failed(Exception error)
        => logger?.LogError(error, "The user's settings could not be read; the page uses the defaults.");

    private async Task WriteAsync(string key, string? json, CancellationToken cancellationToken)
    {
        var user = User;
        await _writing.WaitAsync(cancellationToken);
        try
        {
            // This value is newer than one still waiting from a page.
            lock (_pending)
                _pending.Remove((user, key));

            await (json is null
                ? source.RemoveAsync(user, key, cancellationToken)
                : source.SetAsync(user, key, json, cancellationToken));
        }
        finally
        {
            _writing.Release();
        }
    }

    private async Task SaveLaterAsync()
    {
        try
        {
            await Task.Delay(SaveDelay, _time, _closing.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return; // the scope is closing and writes the rest itself
        }

        lock (_pending)
            _scheduled = false;
        await SavePendingAsync().ConfigureAwait(false);
    }

    private async Task SavePendingAsync()
    {
        await _writing.WaitAsync().ConfigureAwait(false);
        try
        {
            KeyValuePair<(Guid User, string Key), string>[] batch;
            lock (_pending)
                batch = [.. _pending];

            foreach (var ((user, key), json) in batch)
            {
                try
                {
                    await source.SetAsync(user, key, json).ConfigureAwait(false);
                }
                catch (Exception error)
                {
                    // Stays in the queue: the next change, or the end of the scope, tries again.
                    logger?.LogError(error, "The user setting {Key} could not be saved.", key);
                    continue;
                }

                lock (_pending)
                {
                    if (_pending.TryGetValue((user, key), out var latest) && latest == json)
                        _pending.Remove((user, key));
                }
            }
        }
        finally
        {
            _writing.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _closing.CancelAsync();
        await SavePendingAsync();
    }

    public void Dispose()
    {
        _closing.Cancel();
        _ = SavePendingAsync();
    }
}
