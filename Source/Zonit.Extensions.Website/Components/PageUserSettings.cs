using System.Text.Json;
using Zonit.Extensions.Auth.Services;
using Zonit.Extensions.Auth.Settings;

namespace Zonit.Extensions.Website;

/// <summary>
/// The <c>[UserSetting]</c> properties of one page's view model: writes the stored values into the model and
/// notices the ones the user changed.
/// </summary>
internal sealed class PageUserSettings(UserSettingsService settings, UserSettingMember[] members, Func<object> createModel)
{
    // Each member's JSON as last loaded or saved; null until the model has been prepared.
    private string[]? _known;
    private Guid _user;

    /// <summary>
    /// Writes the stored values into <paramref name="model"/>. A model prepared before keeps its values,
    /// unless another user has signed in (or the user has signed out) since.
    /// </summary>
    internal async ValueTask PrepareAsync(object model, bool isNew, CancellationToken cancellationToken)
    {
        var user = settings.User;
        var hadValues = _known is not null;
        if (hadValues && _user == user && !isNew)
            return;

        // Until the stored values are in the model, a difference is not the user's change.
        _known = null;

        IReadOnlyDictionary<string, string> stored;
        try
        {
            stored = await settings.ReadAsync(cancellationToken);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // Remembered values are not worth a failed page.
            settings.Failed(error);
            stored = System.Collections.ObjectModel.ReadOnlyDictionary<string, string>.Empty;
        }

        // The previous user's values must not stay on the page.
        if (hadValues && !isNew)
            Copy(createModel(), model);

        foreach (var member in members)
        {
            if (!stored.TryGetValue(member.Key, out var json))
                continue;

            try
            {
                member.Read(model, json);
            }
            catch (JsonException error)
            {
                settings.Unreadable(member.Key, error);
            }
        }

        Adopt(model);
    }

    /// <summary>Takes the values <paramref name="model"/> has now as the stored ones.</summary>
    internal void Adopt(object model)
    {
        _user = settings.User;
        _known = [.. members.Select(m => m.Write(model))];
    }

    /// <summary>Carries the settings over to the model that replaces the current one.</summary>
    internal void Copy(object from, object to)
    {
        foreach (var member in members)
            member.Read(to, member.Write(from));
    }

    /// <summary>Queues the values that differ from the stored ones.</summary>
    internal void SaveChanges(object? model)
    {
        // Not prepared (a form post, a page still loading), or prepared for a user who has just left.
        if (model is null || _known is null || _user != settings.User)
            return;

        for (var i = 0; i < members.Length; i++)
        {
            var json = members[i].Write(model);
            if (json == _known[i])
                continue;

            _known[i] = json;
            settings.Queue(members[i].Key, json);
        }
    }
}
