# Zonit.Extensions 11.0.0-preview.4

**User settings**: the application remembers what each signed-in user chose, with one attribute.

```csharp
public sealed class ListViewModel
{
    [UserSetting("products.sort")]
    public ProductSort Sort { get; set; } = ProductSort.Newest;   // loaded before LoadAsync, saved on change
}
```

## Breaking: compile error

- `IAuthenticatedProvider` has three new members (`GetSettingAsync`, `SetSettingAsync`, `ResetSettingAsync`). A
  class of yours that implements it, usually a test double, has to add them.

## New

- **`[UserSetting]`** on a view-model property of `PageViewBase<T>` or `PageEditBase<T>`. The page loads the value
  before `LoadAsync` and saves it within a second of the user's change.
- **`IUserSetting`**: a settings model with a key, for a value several pages or a service use:
  `Authenticated.GetSettingAsync<T>()`, `SetSettingAsync(value)`, `ResetSettingAsync<T>()`.
- **`IUserSettingsSource`**: what the auth plug-in implements to store them. Without it every setting is its default.
- **Build errors ZONITUS0001–0006** for a setting that could not work, and generated JSON metadata for Native AOT.
- **`PageViewBase.RefreshAsync()`** without a parameter, so `@bind:after="RefreshAsync"` compiles.
- **Files for AI assistants** name the installed version, its date and its number of changes, and point to
  `.zonit/extensions/core/changelog.md`.

## Fixed

- A page that was still loading when the organization, the project or the user changed kept the old data.
- A form posted to a static `PageEditBase` page without a `LoadAsync` lost its values before `SubmitAsync`.

## Upgrade

Raise every `Zonit.Extensions.*` package to 11.0.0-preview.4 together. Coming from preview.1 or 10.x, follow
`.zonit/extensions/core/upgrading.md`. Zonit.Dashboard 11.0.0-preview.1 still brings in the old MudBlazor package:
use it with this preview only once a Dashboard built against preview.3 or later is out.
