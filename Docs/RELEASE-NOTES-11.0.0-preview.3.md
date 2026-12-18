# Zonit.Extensions 11.0.0-preview.3

The fixes, security work and API clean-up for the 11.0 line. It targets `net11.0`. It follows 11.0.0-preview.1;
preview.2 was never published, and its changes are included here.

**Zonit.Dashboard** 11.0.0-preview.1 was built against preview.1 and still brings in the old MudBlazor package.
Use it with this preview only once a Dashboard built against preview.3 is out.

| Package | |
|---|---|
| `Zonit.Extensions` | Value objects and text tools |
| `Zonit.Extensions.Configuration` | `builder.AddAppData()` |
| `Zonit.Extensions.Website` | The Blazor/ASP.NET Core kernel |
| `Zonit.Extensions.MudBlazor` | **New id**, replaces `Zonit.Extensions.Website.MudBlazor` (which ends at preview.1) |
| `Zonit.Extensions.Auth`, `.Cultures`, `.Organizations`, `.Projects`, `.Tenants` | The scoped services |

## Breaking: compile errors

- **DI methods are renamed.** `AddAuthExtension()`, `AddCulturesExtension()`, `AddOrganizationsExtension()`,
  `AddProjectsExtension()` and `AddTenantsExtension()` are now `AddZonitAuth()`, `AddZonitCultures()`,
  `AddZonitOrganizations()`, `AddZonitProjects()` and `AddZonitTenants()`.
- **`Zonit.Extensions.Website.MudBlazor` is renamed** to `Zonit.Extensions.MudBlazor`: the package and the
  namespace.
- **Refresh hooks.** `OnRefreshChangeAsync` and `OnUIRefreshChangeAsync` are replaced by
  `OnRefreshAsync(RefreshReason, CancellationToken)`.
- **Theme enums** are now `ThemeFontFamily`, `ThemeFontScale`, `ThemeRoundness` and `ThemeShadow`.
- **Removed:**
  - `Tenant.Solo` and `IsSolo`
  - the generated `AddJsonContexts()`
  - Asset's obsolete aliases
  - `MimeType.GetExtension()`
  - `XmlConvertible`
  - `AddDataProtectionWithAutoAppName`
  - `DefaultTranslationRepository`
- **`ToHref`.** A local `ToHref(this string)` now clashes with the built-in one: delete it.

## Breaking: behaviour

- **`TM()` HTML-encodes its arguments.** Pass markup as `MarkupString`. Analyzer ZONITWEB0002 marks HTML string
  arguments.
- **Language fallback.** Detection order is URL prefix > cookie > `Accept-Language` (every entry, by quality, so
  `pl` matches `pl-pl`) > the tenant's language > `Culture:DefaultCulture`. `SiteSetting.Language` defaults to
  `null`; it was `pl-PL`, which outranked `DefaultCulture`. To keep Polish as the default, set
  `Culture:DefaultCulture` to `pl-PL`.
- **Circuit cookies are allow-listed.** Only the appearance cookie and the names registered with
  `AddCircuitCookies(...)` reach interactive components. Session, antiforgery and `.AspNetCore.*` cookies never do.
- **Value-object JSON is strict.** Invalid text is a `JsonException` (a 400), not a silent `Empty`.
- **Forwarded headers** are trusted only from loopback and private networks. Add your proxy's ranges otherwise.
- **Numbers.** `"1,000,000"` parses as one million (it was 1000).

## New

- `PageBase.NotFound()` and `SiteOptions.UseNotFoundPage<TPage>()`: a 404 shown with the Site's own page (#37).
- A form post from a stale tab gets a 303 back to its page (`SiteOptions.StalePostRedirect`).
- The `Owner` value object (user, organization or project) with `OwnerKind`.
- `FromStorage` on every string value object, and `string.ToHref()`.
- Analyzers ZONITWEB0001 (HTML in a `T()` key) and ZONITWEB0002 (an HTML string passed to `TM()`).

## Fixed

- **Security:**
  - The session cookie no longer reaches the prerendered page state.
  - `X-Forwarded-*` can't be spoofed.
  - Culture tags are matched without ICU, and a POST is never answered with a 301.
  - Uploads are size-checked before buffering.
  - MIME types reject control characters.
  - Import map integrity hashes are kept (#44).
- **Pages:** `PageEditBase` auto-save and `PageViewBase` route-parameter reloads; the culture switcher keeps the
  query string; `dir="rtl"` for right-to-left cultures.
- **Value objects:** number grouping, file signatures (HEIC/AVIF/M4A), FileSize, Schedule, Url query strings,
  FileName.
- **Cultures and Tenants:** formatting culture, endonyms, dictionary settings, the settings generator.

## How to upgrade

Apply
[the upgrading recipe](https://github.com/Zonit/Zonit.Extensions/blob/v11.0.0-preview.3/Instruction/extensions/core/upgrading.md)
(also installed as `.zonit/extensions/core/upgrading.md`). Table C covers the compile errors. Table B covers the
behaviour changes to check.

The full 11.0 notes are in
[`Docs/RELEASE-NOTES-11.0.0.md`](https://github.com/Zonit/Zonit.Extensions/blob/v11.0.0-preview.3/Docs/RELEASE-NOTES-11.0.0.md).
