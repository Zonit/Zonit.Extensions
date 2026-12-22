---
description: "Remember a signed-in user's choices (filter, sort, page size, theme): [UserSetting] on a view-model property loads and saves by itself; IUserSetting models with GetSettingAsync/SetSettingAsync; the IUserSettingsSource that stores them."
globs: "**/*ViewModel.cs,**/*Settings.cs,**/*UserSettingsSource.cs"
---

# User settings

Values the application remembers for each signed-in user: a filter, a sort order, a page size, a theme. Use
this instead of a cookie, `localStorage` or a table of your own.

| You have | Write |
|---|---|
| One value on one page | `[UserSetting]` on the view-model property |
| A value several pages or a service use | a model with `IUserSetting`, and `[UserSetting]` or `GetSettingAsync` where it is used |
| Settings an administrator edits for a site | not this: `Setting<T>`, see `.zonit/extensions/tenants/tenants.md` |

## On a page

Put the attribute on a property of the view model of `PageViewBase<T>` or `PageEditBase<T>`. That is all: the
page loads the value before `LoadAsync` and saves it within a second of the user's change.

```csharp
public sealed class ListViewModel
{
    [UserSetting]                              // the default is the initializer
    public string Search { get; set; } = "";

    [UserSetting("products.sort")]             // a key survives renaming the class or the property
    public ProductSort Sort { get; set; } = ProductSort.Newest;

    public IReadOnlyList<ProductRow> Items { get; set; } = [];
}
```

```razor
@inherits PageViewBase<ListViewModel>

@if (Model is not null)
{
    <select @bind="Model.Sort" @bind:after="RefreshAsync">…</select>
    @if (IsLoading) { <p>@T("Loading…")</p> }
}

@code {
    protected override async Task<ListViewModel?> LoadAsync(CancellationToken cancellationToken)
    {
        Model!.Items = await products.ListAsync(Model.Search, Model.Sort, cancellationToken);
        return Model;
    }
}
```

- **`Model` exists before `LoadAsync`** on such a page and holds the user's settings, so the query can use them.
  Test `IsLoading`, not `Model is null`, for "still loading".
- `LoadAsync` may also return a new model: it gets the same settings.
- Any `@bind` on the page is noticed, on an HTML element or a component. A change made outside an event of the
  page (a timer) is saved with the next event, or when the user leaves the page.
- A sign-in or sign-out reloads the page with the other user's settings.
- `PageEditBase.ResetModel()` keeps them. `Model = new()` in your own code sets them back to the defaults.
- A static (non-interactive) page shows the stored values. A form posted from it does not change them: call
  `SetSettingAsync` in `SubmitAsync`.

## A model with a key

```csharp
public sealed record ProductListSettings : IUserSetting
{
    public static string Key => "products.list";

    public ProductSort Sort { get; set; } = ProductSort.Newest;
    public int PageSize { get; set; } = 20;
}
```

On a page, without a key in the attribute (the model has one):

```csharp
[UserSetting]
public ProductListSettings List { get; set; } = new();
```

In code, through `Authenticated` on a page or an injected `IAuthenticatedProvider`:

```csharp
var list = await Authenticated.GetSettingAsync<ProductListSettings>();   // never null
list.PageSize = 50;
await Authenticated.SetSettingAsync(list);                               // saved now
await Authenticated.ResetSettingAsync<ProductListSettings>();            // back to the defaults
```

## Rules

- **Keys**: lowercase letters, digits, `.`, `-`, `_`, at most 200 characters, starting with the plugin's name.
  Never rename one: the stored values stay under the old key. Without a key, a property is stored under the view
  model's full name and its own (`Acme.Products.ListViewModel.Search`), so a rename brings back the default.
- **Properties** need a public getter and a public `set`, not `init`. The view model and an `IUserSetting` need a
  public parameterless constructor.
- **Types**: scalars, enums, value objects, `List<T>`, `HashSet<T>` and arrays of them, and flat models. Enums are
  stored by name. Anything else works through reflection only (ZONITUS0004).
- **At most 4000 characters** of JSON for each setting. `SetSettingAsync` throws `ArgumentException` above that; a
  page logs a warning and does not save. It is for choices, not for data.
- **Nobody signed in**: every read gives the defaults and nothing is saved.
- **Reading never fails** on an old value: a new property has its default, a removed one is ignored, and text that
  cannot be read gives the defaults.
- Do not put secrets or another user's data in a setting.

| Build error | Fix |
|---|---|
| ZONITUS0001 | give the property a public `get` and `set` |
| ZONITUS0002 | correct the key |
| ZONITUS0003 | two types, or two properties of one class, share a key: change one |
| ZONITUS0005 | remove the key from `[UserSetting]`: the property's type has its own |
| ZONITUS0006 | move the property from the component to its view model, or add the constructor |

Two plugins with one key for different types stop the application at `UseWebsite`, with both types in the message.

## Storing them: `IUserSettingsSource`

The auth plug-in implements it, next to `IAuthSource`. Without one nothing is stored and there is no error.

```csharp
internal sealed class MySettingsSource(IDbContextFactory<MyDb> contexts, IMemoryCache cache) : IUserSettingsSource
{
    public ValueTask<IReadOnlyDictionary<string, string>> GetAsync(Guid userId, CancellationToken cancellationToken = default);
    public Task SetAsync(Guid userId, string key, string value, CancellationToken cancellationToken = default);
    public Task RemoveAsync(Guid userId, string key, CancellationToken cancellationToken = default);
}

builder.Services.AddSingleton<IUserSettingsSource, MySettingsSource>();   // Add, not TryAdd
```

- One row per setting, primary key `(UserId, Key)`: `Key` up to 200 characters, `Value` up to 4000.
- Cache `GetAsync` per user: every page with a setting calls it. Update the entry in the two write methods.
- Register a singleton that opens its own context per call: a page's change is written off the page's thread.
- Delete the rows with the account, and include them in the user's data export.
