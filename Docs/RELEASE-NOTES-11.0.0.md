# Zonit.Extensions 11.0.0

The 11.0 line of the base library of the Zonit SDK: value objects, configuration, the Blazor web kernel
(Website), MudBlazor inputs, and Auth, Cultures, Organizations, Projects and Tenants. It ships with the other
Zonit 11.0 libraries (Zonit.Database, Zonit.Messaging, Zonit.Dashboard, Zonit.Extensions.Ai), so upgrade them
together.

11.0 targets `net11.0` only. Read [Breaking changes](#breaking-changes) first: some compile and only change what
the code does. The mechanical recipe is `.zonit/extensions/core/upgrading.md` (installed with the package).

---

## Packages

| Package | What it is |
|---|---|
| `Zonit.Extensions` | Value objects (Title, Url, Asset, Money, Culture, Identity, **Owner**, …) and text tools |
| `Zonit.Extensions.Configuration` | `builder.AddAppData()`: `AppData/Settings/*.json` into configuration |
| `Zonit.Extensions.Website` | The Blazor/ASP.NET Core kernel: `AddWebsite`/`UseWebsite`, page bases, cultures, SEO, auth |
| `Zonit.Extensions.MudBlazor` | MudBlazor inputs bound to value objects. **Renamed** from `Zonit.Extensions.Website.MudBlazor` |
| `Zonit.Extensions.Auth`, `.Cultures`, `.Organizations`, `.Projects`, `.Tenants` | The scoped services the kernel wires |

---

## Highlights

- **Language detection that works for a first visit.** URL prefix > cookie > `Accept-Language` (every entry, by
  quality; `pl` matches `pl-pl`) > the tenant's language > `Culture:DefaultCulture`.
- **Not found.** `PageBase.NotFound()` and `SiteOptions.UseNotFoundPage<TPage>()`: a 404 with the Site's own page,
  in static and interactive rendering and for unknown routes.
- **Stale tabs.** A form post that its page can no longer take is answered 303 to the page instead of a bare 400.
- **Refresh done right.** `OnRefreshAsync(RefreshReason, CancellationToken)` runs on the dispatcher, awaited, one
  at a time, and on sign-in/sign-out; errors reach `ErrorBoundary`.
- **`Owner`.** One value for "owned by a user, an organization or a project"; Zonit.Database maps it as two
  columns with one index.
- **One JSON policy for every value object**, and `FromStorage` on every string value object.
- **Analyzers.** ZONITWEB0001/0002 flag HTML in `T()` keys and HTML strings passed to `TM()`.

---

## Breaking changes

Compile errors (the recipe's table C):

- `AddAuthExtension()`, `AddCulturesExtension()`, `AddOrganizationsExtension()`, `AddProjectsExtension()`,
  `AddTenantsExtension()` are `AddZonitAuth()`, `AddZonitCultures()`, `AddZonitOrganizations()`,
  `AddZonitProjects()`, `AddZonitTenants()`. The Website's own `Add*Extension()`/`UseCookiesExtension()` are internal.
- `OnRefreshChangeAsync`/`OnUIRefreshChangeAsync` are replaced by `OnRefreshAsync(RefreshReason, CancellationToken)`.
- Removed: `Tenant.Solo`/`IsSolo` (use `Default`/`IsDefault`), the generated `AddJsonContexts()`, Asset's obsolete
  aliases (`ToBase64`, `ToDataUrl`, `WithMediaType`, …), `MimeType.GetExtension()`, `XmlConvertible`,
  `AddDataProtectionWithAutoAppName`, `DefaultTranslationRepository`.
- Theme enums are `ThemeFontFamily`, `ThemeFontScale`, `ThemeRoundness`, `ThemeShadow`.
- `Zonit.Extensions.Website.MudBlazor` is `Zonit.Extensions.MudBlazor` (package and namespace).
- A local `ToHref(this string)` now clashes with the built-in one: delete it.

Behaviour changes (table B), the ones to check first:

- **`TM()` HTML-encodes its arguments.** Markup arguments must be `MarkupString`; ZONITWEB0002 marks them.
- **Value-object JSON is strict**: invalid text is a `JsonException` (a 400), not a silent `Empty`.
- **`SiteSetting.Language` defaults to `null`** (was `pl-PL`, outranking `DefaultCulture`).
- **Circuit cookies are allow-listed**: register what interactive components read with `AddCircuitCookies(...)`.
- **Forwarded headers** are trusted from loopback and private networks only.
- **Numbers**: `"1,000,000"` is one million (was 1000).

---

## Security

- The session cookie (HttpOnly) and the antiforgery cookie no longer reach the prerender state, which is readable
  by script in Auto/WebAssembly modes.
- `X-Forwarded-For`/`-Proto` can no longer be spoofed by any client when `Proxy` is on.
- `TM()` arguments are encoded (an XSS sink before).
- Culture cookies and `Accept-Language` are matched against the allow-list without asking ICU, which cached every
  well-formed tag for the life of the process; a POST is never answered with a 301.
- An uploaded stream is checked against the 100 MB limit before it is buffered.
- MIME types reject control characters (header injection) and non-RFC 6838 names.
- Import map integrity values stay hash expressions, so Subresource Integrity applies again (#44).

---

## Fixed

- **Value objects**: number grouping; HEIC/AVIF/M4A/MOV told apart from MP4; BMP needs a real header; FileSize
  parses what it formats; Schedule rejects day 9 and a zero interval; Url keeps signed query strings; FileName
  never throws; stored names survive JSON; ToString without a stray space.
- **Website**: `PageEditBase` auto-save (process-crashing exceptions, wrong old value, a stale save after a newer
  change); `PageViewBase` reloads on a new route parameter; the router scans each area's components assembly;
  the culture switcher keeps the query string and works in a circuit; `dir="rtl"` for RTL cultures.
- **Cultures**: formatting with the scope culture; the missing-translation report keeps its culture; no language is
  reported as another (`uk-ua`, `pt-br`); every built-in carries its endonym; Arabic is right-to-left.
- **Tenants**: a dictionary setting is no longer wiped by a numeric or boolean appsettings value; the settings
  generator handles inherited and `init` properties, `[JsonPropertyName]`, `[JsonIgnore]` and keyword names.
- **Auth**: `UserModel.FullName` without stray spaces.
- **Docs installer**: removes the guides a newer package no longer ships, finds the git root past a nested
  solution, and packs the changelog once.

---

## Infrastructure

- Every push and pull request builds with warnings as errors, runs the tests and packs (`BuildAndTest.yml`).
- `AnalysisLevel latest-recommended` with a reasoned `.editorconfig`; trim/AOT warnings are errors.
- New tests for Cultures, Tenants and its generator, Organizations, Projects, the Website analyzers and the docs
  installer.
