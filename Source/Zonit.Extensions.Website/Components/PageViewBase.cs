using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Zonit.Extensions.Auth.Services;
using Zonit.Extensions.Auth.Settings;

namespace Zonit.Extensions.Website;

/// <summary>
/// Prosta klasa bazowa dla komponentów wyświetlających dane z opcjonalną persystencją modelu
/// między prerenderem a interactive renderem (Blazor SSR → WebAssembly/Server).
/// </summary>
/// <remarks>
/// <para><strong>Trimming (IL2026).</strong> <c>PersistAsJson</c> / <c>TryTakeFromJson</c> w
/// .NET 10 to wyłącznie refleksyjny serializator <c>System.Text.Json</c>. Adnotacja
/// <c>[DynamicallyAccessedMembers(PublicProperties | PublicFields | PublicConstructors)]</c>
/// na <typeparamref name="TViewModel"/> zachowuje wszystkie składowe wymagane przez STJ
/// — IL2026 jest realnie złagodzony i lokalna supresja jest uczciwa. Zagnieżdżone typy
/// (właściwość, której typem jest kolejne DTO) nie są objęte tą gwarancją: adnotacja
/// nie jest rekurencyjna, więc modele o zagnieżdżonym grafie trzeba samodzielnie
/// zakotwiczyć w konsumencie albo wyłączyć persystencję.</para>
///
/// <para><strong>Trimming / Native AOT w runtime.</strong> Gdy przełącznik
/// <c>System.Text.Json.JsonSerializer.IsReflectionEnabledByDefault</c> jest wyłączony
/// (SDK ustawia go na <c>false</c> dla każdej publikacji <c>PublishTrimmed</c>, a więc
/// i dla <c>PublishAot</c>), refleksyjny STJ nie ma resolvera i każde
/// <c>PersistAsJson</c> rzuciłoby wyjątek. Dlatego oba wywołania są bramkowane tym
/// przełącznikiem: persystencja modelu wtedy cicho się wyłącza (komponent po prostu
/// ładuje dane ponownie po hydratacji) zamiast wywracać obwód. Blazor WebAssembly nie
/// jest tym dotknięty — jego SDK jawnie przywraca przełącznik na <c>true</c>.</para>
///
/// <para><strong>Dlaczego nie ma tu ścieżki z <c>JsonTypeInfo</c>.</strong>
/// <see cref="PersistentComponentState"/> w .NET 10 udostępnia publicznie, pod kluczem, wyłącznie
/// refleksyjne <c>PersistAsJson&lt;T&gt;</c> / <c>TryTakeFromJson&lt;T&gt;</c>;
/// <c>PersistAsBytes</c> i <c>TryTakeBytes</c> istnieją, ale są <c>internal</c>. Obie metody JSON
/// serializują na wbudowanej instancji <c>JsonSerializerOptions</c> bez <c>TypeInfoResolver</c>
/// (potwierdzone w IL <c>Microsoft.AspNetCore.Components</c> 10.0.9), więc nie ma parametru, do
/// którego dałoby się podać source-generowany <c>JsonTypeInfo</c>.</para>
///
/// <para><strong>Uściślenie:</strong> <c>PersistentComponentStateSerializer&lt;T&gt;</c> jest
/// w .NET 10 publiczny i nadpisywalny, ale <c>PersistAsJson</c> go <em>nie</em> konsultuje —
/// jedynym jego konsumentem jest deklaratywna ścieżka <c>[PersistentState]</c> na właściwościach
/// komponentu (<c>PersistentValueProviderComponentSubscription</c>), która rozwiązuje serializator
/// przez <c>MakeGenericType</c> + <c>IServiceProvider</c> i pisze wewnętrznym
/// <c>PersistAsBytes</c>. Persystencja modelu spod klucza <c>{Komponent}_Model</c> nie może z tego
/// skorzystać bez porzucenia kluczy. Szczegóły i pomiary:
/// <see cref="Zonit.Extensions.Website.Hydration.HydrationSerialization"/>.</para>
/// </remarks>
/// <typeparam name="TViewModel">Typ modelu danych.</typeparam>
public class PageViewBase<[DynamicallyAccessedMembers(
        DynamicallyAccessedMemberTypes.PublicProperties
      | DynamicallyAccessedMemberTypes.PublicFields
      | DynamicallyAccessedMemberTypes.PublicConstructors)] TViewModel>
    : PageBase, IHandleEvent where TViewModel : class
{
    /// <summary>
    /// Model danych do wyświetlenia
    /// </summary>
    protected virtual TViewModel? Model { get; set; }

    /// <summary>
    /// Czy dane są aktualnie ładowane
    /// </summary>
    protected bool IsLoading { get; private set; }
    
    protected virtual bool PersistentModel { get; } = true;

    [Inject]
    protected PersistentComponentState PersistentComponentState { get; set; } = default!;

    private PersistingComponentStateSubscription? _persistingSubscription;
    private string StateKey => $"{GetType().Name}_Model";

    // Parameters the page was last loaded for: an interactive /items/1 -> /items/2 reuses the
    // component and only sets new parameters, so the data must be loaded again.
    private Dictionary<string, object?>? _parameters;
    private bool _parametersChanged;
    private bool _initialized;
    private object? _loadKey;

    /// <summary>
    /// What the loaded data depends on. When it changes between parameter sets, <see cref="LoadAsync"/>
    /// runs again. <see langword="null"/> (the default) compares the page's own, non-cascading parameters:
    /// route parameters and anything passed as an attribute. Override it for data that depends on
    /// cascading values such as <c>[SupplyParameterFromQuery]</c>, e.g. <c>(Page, Sort)</c>.
    /// </summary>
    protected virtual object? LoadKey => null;

    /// <inheritdoc />
    public override Task SetParametersAsync(ParameterView parameters)
    {
        var snapshot = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var parameter in parameters)
        {
            if (!parameter.Cascading)
                snapshot[parameter.Name] = parameter.Value;
        }

        _parametersChanged |= _parameters is not null && !SameParameters(_parameters, snapshot);
        _parameters = snapshot;

        return base.SetParametersAsync(parameters);
    }

    private static bool SameParameters(Dictionary<string, object?> previous, Dictionary<string, object?> current)
    {
        if (previous.Count != current.Count)
            return false;

        foreach (var (name, value) in current)
        {
            if (!previous.TryGetValue(name, out var old) || !Equals(old, value))
                return false;
        }

        return true;
    }

    protected override async Task OnInitializedAsync(CancellationToken cancellationToken)
    {
        await base.OnInitializedAsync(cancellationToken);

        // Nie ładuj danych jeśli komponent jest już disposed lub token anulowany
        if (IsDisposed || cancellationToken.IsCancellationRequested)
            return;

        ThrowIfCancellationRequested(cancellationToken);

        InitializeUserSettings();

        // Zarejestruj persystencję tylko gdy potrzebna
        if (PersistentModel)
        {
            // ExtensionsBase.OnRefreshAsync woła OnInitializedAsync ponownie przy
            // każdej zmianie Workspace/Catalog/Tenant. Bez zwolnienia poprzedniego uchwytu
            // każde odświeżenie zostawiałoby kolejny żywy callback persystencji na czas
            // życia obwodu — model byłby serializowany N razy w fazie persist.
            _persistingSubscription?.Dispose();
            _persistingSubscription = PersistentComponentState.RegisterOnPersisting(PersistState);

            // Próba odzyskania modelu z persystencji
            if (TryTakeModelFromState(out var restored))
            {
                Model = restored;
                if (restored is not null)
                    _userSettings?.Adopt(restored);
                // Nie ładuj danych ponownie jeśli już odzyskano z persystencji
                return;
            }
        }

        // Ładuj dane tylko jeśli nie odzyskano z persystencji
        await LoadDataAsync(cancellationToken);
    }

    protected override async Task OnParametersSetAsync(CancellationToken cancellationToken)
    {
        await base.OnParametersSetAsync(cancellationToken);

        // The first parameter set follows OnInitializedAsync, which has just loaded (or restored)
        // the model: loading here too would query the backend twice.
        if (!_initialized)
        {
            _initialized = true;
            _loadKey = LoadKey;
            _parametersChanged = false;
            return;
        }

        var key = LoadKey;
        var changed = key is null && _loadKey is null ? _parametersChanged : !Equals(key, _loadKey);
        _loadKey = key;
        _parametersChanged = false;

        if (changed)
            await LoadDataAsync(cancellationToken);
    }

    /// <summary>
    /// Loads the page's data. The result becomes <see cref="Model"/>; <see langword="null"/> means there is
    /// nothing to show. Not overridden, it leaves <see cref="Model"/> as it is.
    /// </summary>
    /// <remarks>
    /// When the view model has <c>[UserSetting]</c> properties, <see cref="Model"/> is not
    /// <see langword="null"/> here: it holds the user's settings, so the query can use them. Fill it and
    /// return it, or return a new model, which then gets the same settings.
    /// </remarks>
    protected virtual Task<TViewModel?> LoadAsync(CancellationToken cancellationToken)
        => Task.FromResult(Model);

    private bool _loadAgain;

    private async Task LoadDataAsync(CancellationToken cancellationToken = default)
    {
        // A prerender that is being cancelled loads nothing.
        if (cancellationToken.IsCancellationRequested)
            return;

        // One load at a time, because a page usually has one database context. A change that arrives
        // meanwhile (another organization, a sign-in) loads again when this one ends.
        if (IsLoading)
        {
            _loadAgain = true;
            return;
        }

        IsLoading = true;
        StateHasChanged();

        try
        {
            do
            {
                _loadAgain = false;
                try
                {
                    await LoadModelAsync(cancellationToken);
                }
                catch (OperationCanceledException) when (_loadAgain && !IsDisposed)
                {
                    // Cancelled by the change that asked for the next load.
                }

                cancellationToken = ComponentToken;
            }
            while (_loadAgain && !IsDisposed);
        }
        catch (OperationCanceledException)
        {
            // The switch from prerendering to the interactive page cancels the load.
            if (!IsDisposed)
                throw;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Loading the data of {ComponentType} failed: {Message}", GetType().Name, ex.Message);
            throw;
        }
        finally
        {
            if (!IsDisposed)
            {
                IsLoading = false;
                StateHasChanged();
            }
        }
    }

    private async Task LoadModelAsync(CancellationToken cancellationToken)
    {
        ThrowIfCancellationRequested(cancellationToken);

        if (_userSettings is null || IsFormPost)
        {
            Model = await LoadAsync(cancellationToken);
            return;
        }

        // LoadAsync finds the user's settings in Model.
        _userSettings.SaveChanges(Model); // the change that caused this load, before the model is replaced
        var model = Model ?? Activator.CreateInstance<TViewModel>();
        await _userSettings.PrepareAsync(model, isNew: Model is null, cancellationToken);
        Model = model;
        OnUserSettingsLoaded();

        var loaded = await LoadAsync(cancellationToken);
        if (loaded is not null && Model is not null && !ReferenceEquals(loaded, Model))
            _userSettings.Copy(Model, loaded);
        Model = loaded;
    }

    /// <summary>
    /// Publiczna metoda do odświeżenia danych — dla przeładowań inicjowanych przez samą stronę.
    /// </summary>
    /// <remarks>
    /// Refreshes caused by provider events (workspace, catalog, tenant, identity) go through
    /// <c>ExtensionsBase.OnRefreshAsync</c>, which re-runs
    /// <see cref="OnInitializedAsync(CancellationToken)"/>, and so <c>LoadAsync</c>.
    /// </remarks>
    protected async Task RefreshAsync(CancellationToken cancellationToken)
        => await LoadDataAsync(cancellationToken);

    /// <summary>
    /// Loads the model again. Without a parameter so it can be bound directly:
    /// <c>@bind="Model.Sort" @bind:after="RefreshAsync"</c>.
    /// </summary>
    protected Task RefreshAsync() => RefreshAsync(ComponentToken);

    // ---- [UserSetting] properties of the view model ----

    private PageUserSettings? _userSettings;

    /// <summary>Whether <see cref="Model"/> holds the values of a submitted form, which no setting may replace.</summary>
    private protected virtual bool IsFormPost => false;

    /// <summary>Runs after the stored settings were written into <see cref="Model"/>.</summary>
    private protected virtual void OnUserSettingsLoaded()
    {
    }

    /// <summary>Gives <paramref name="next"/>, which is about to replace <see cref="Model"/>, the current settings.</summary>
    private protected void KeepUserSettings(TViewModel next)
    {
        if (Model is not null)
            _userSettings?.Copy(Model, next);
    }

    private void InitializeUserSettings()
    {
        if (_userSettings is not null)
            return;

        var members = UserSettingMember.Of(typeof(TViewModel));
        if (members.Length == 0)
            return;

        // Reading Authenticated subscribes the page: a sign-in or sign-out loads the other user's settings.
        _ = Authenticated;
        _userSettings = new(GetService<UserSettingsService>(), members, static () => Activator.CreateInstance<TViewModel>());
    }

    // ComponentBase's own handling, with a look at the settings after the handler ran: @bind on any element or
    // component of the page ends up here, so nothing has to be called to save a change. (The base
    // implementation is explicit, so it cannot be called.)
    Task IHandleEvent.HandleEventAsync(EventCallbackWorkItem callback, object? arg)
    {
        var task = callback.InvokeAsync(arg);
        var isRunning = task.Status is not (TaskStatus.RanToCompletion or TaskStatus.Canceled);

        _userSettings?.SaveChanges(Model);
        StateHasChanged();

        return isRunning ? CompleteEventAsync(task) : Task.CompletedTask;
    }

    private async Task CompleteEventAsync(Task task)
    {
        try
        {
            await task;
        }
        catch
        {
            if (task.IsCanceled)
                return;

            throw;
        }

        _userSettings?.SaveChanges(Model);
        StateHasChanged();
    }

    /// <summary>Zapisuje aktualny <see cref="Model"/> w <see cref="PersistentComponentState"/>.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode",
        Justification = "Faktyczne złagodzenie: [DynamicallyAccessedMembers(PublicProperties | PublicFields | PublicConstructors)] na TViewModel gwarantuje, że trimmer zachowa składowe TViewModel wymagane przez refleksyjny System.Text.Json. Adnotacja nie jest rekurencyjna — ograniczenie opisano w remarks klasy.")]
    private Task PersistState()
    {
        if (!PersistentModel || Model is null)
            return Task.CompletedTask;

        if (!JsonSerializer.IsReflectionEnabledByDefault)
        {
            // Bez resolvera refleksyjnego PersistAsJson rzuciłby wyjątkiem i wywrócił
            // fazę persist całego prerenderu. Degradacja jest bezpieczna: brak snapshotu
            // oznacza tylko, że komponent po hydratacji sam ponownie zawoła LoadAsync.
            Logger.LogDebug(
                "Persystencja modelu {ComponentType} pominięta: refleksyjny System.Text.Json jest wyłączony (PublishTrimmed/PublishAot).",
                GetType().Name);
            return Task.CompletedTask;
        }

        PersistentComponentState.PersistAsJson(StateKey, Model);
        return Task.CompletedTask;
    }

    /// <summary>Próbuje odtworzyć <see cref="Model"/> z <see cref="PersistentComponentState"/>.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode",
        Justification = "Faktyczne złagodzenie: [DynamicallyAccessedMembers(PublicProperties | PublicFields | PublicConstructors)] na TViewModel gwarantuje, że trimmer zachowa składowe TViewModel wymagane przez refleksyjny System.Text.Json. Adnotacja nie jest rekurencyjna — ograniczenie opisano w remarks klasy.")]
    private bool TryTakeModelFromState(out TViewModel? value)
    {
        // Symetrycznie do PersistState: bez refleksyjnego STJ nie ma czego odczytać
        // (strona serwerowa też nic nie zapisała), więc odpowiadamy „brak snapshotu”.
        if (!JsonSerializer.IsReflectionEnabledByDefault)
        {
            value = null;
            return false;
        }

        return PersistentComponentState.TryTakeFromJson(StateKey, out value);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (!IsDisposed)
                _userSettings?.SaveChanges(Model);

            if (_persistingSubscription != null)
            {
                _persistingSubscription?.Dispose();
                _persistingSubscription = null;
            }
        }
        base.Dispose(disposing);
    }
}