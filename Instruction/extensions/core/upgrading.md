---
description: "Upgrading to Zonit.Extensions 11.0 (preview.3 and later): renamed and removed APIs with the compiler error each gives, search-and-replace commands, and the behaviour changes to check (TM encoding, strict JSON, language detection, circuit cookies, forwarded headers)."
---

# Upgrading to 11.0

What each version brought is in `.zonit/extensions/core/changelog.md`. **From preview.3 to preview.4** one thing can
break a build: a class that implements `IAuthenticatedProvider` (a test double) needs `GetSettingAsync`,
`SetSettingAsync` and `ResetSettingAsync` (CS0535). The rest of this guide is for coming from 10.x or preview.1.

11.x targets `net11.0` only. Apply table C until the build is clean, then walk table B: those changes
compile and behave differently.

## Packages

| Old | New |
|---|---|
| `Zonit.Extensions.Website.MudBlazor` | `Zonit.Extensions.MudBlazor` (same components) |

Replace the `PackageReference`/`PackageVersion` id, and `@using Zonit.Extensions.Website.MudBlazor` with
`@using Zonit.Extensions.MudBlazor`. Upgrade every Zonit 11.0 library together: a Zonit.Dashboard (or other
package) built on the old name brings `Zonit.Extensions.Website.MudBlazor` back in next to the new package, and
both define types in `Zonit.Extensions.MudBlazor` (CS0433 or a runtime type clash).

## C. Compile errors

| # | Old | New | Error |
|---|---|---|---|
| C1 | `services.AddAuthExtension()`, `AddCulturesExtension(...)`, `AddOrganizationsExtension()`, `AddProjectsExtension()`, `AddTenantsExtension(...)` | `AddZonitAuth()`, `AddZonitCultures(...)`, `AddZonitOrganizations()`, `AddZonitProjects()`, `AddZonitTenants(...)` (namespace `Microsoft.Extensions.DependencyInjection`). Behind `AddWebsite()` delete the call: it is already made. | CS1061 |
| C2 | `AddBreadcrumbsExtension()`, `AddCookiesExtension()`, `AddLayoutsExtension()`, `AddNavigationsExtension()`, `AddToastsExtension()`, `app.UseCookiesExtension()` | delete: `AddWebsite()`/`UseWebsite()` register them | CS0122 |
| C3 | `override void OnRefreshChangeAsync()` / `OnUIRefreshChangeAsync()` in a component | `protected override Task OnRefreshAsync(RefreshReason reason, CancellationToken cancellationToken)`; call `base` to keep the data reload | CS0115 |
| C4 | `Tenant.Solo`, `tenant.IsSolo` | `Tenant.Default`, `tenant.IsDefault` | CS0117, CS1061 |
| C5 | `o.AddJsonContexts()` (generated) | delete: setting metadata registers itself | CS1061 |
| C6 | `asset.ToBase64()`, `ToDataUrl()`, `ToActualDataUrl()`, `DetectSignature()`, `GetSignatureMimeType()`, `GetActualMimeType()`, `GetSignatureMismatchWarning()`; `mime.GetExtension()` | `Base64`, `DataUrl`, `DataUrl`, `Signature`, `MediaType`, `MediaType`, `!IsSignatureConsistent()`; `mime.Extension` | CS1061 |
| C7 | `asset.WithMediaType(mime)` | `new Asset(asset.AsMemory().ToArray(), asset.OriginalName.Value, mime)` — the signature decides the type anyway | CS1061 |
| C8 | `XmlConvertible`, `services.AddDataProtectionWithAutoAppName()`, `DefaultTranslationRepository` | removed; data protection: `services.AddDataProtection().SetApplicationName(...).PersistKeysToFileSystem(...)` | CS0246, CS1061 |
| C9 | `FontFamily`, `FontScale`, `Roundness`, `Shadow` (the theme enums) | `ThemeFontFamily`, `ThemeFontScale`, `ThemeRoundness`, `ThemeShadow` (property names unchanged) | CS0246 |
| C10 | your own `ToHref(this string route) => ((UrlPath)route).ToHref()` | delete it: `string.ToHref()` ships in `Zonit.Extensions.Website` | CS0121 |
| C11 | a class implementing `ILanguageProvider` | add `bool TryGetByCode(string culture, out LanguageModel? model)` | CS0535 |
| C12 | `BaseException<System.Enum>` | an actual enum type: the constraint is `struct, Enum` | CS0453 |

Search and replace (PowerShell 5.1 or 7, from the repository root). It reads and writes through .NET with
UTF-8 and keeps each file's byte-order mark as it was: `Get-Content`/`Set-Content` in Windows PowerShell 5.1
use the ANSI code page and damage non-ASCII text.

```powershell
Get-ChildItem -Recurse -File -Include *.cs,*.razor | ForEach-Object { $bytes = [IO.File]::ReadAllBytes($_.FullName); $bom = $bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF; $text = [IO.File]::ReadAllText($_.FullName, [Text.Encoding]::UTF8); $new = $text -replace '\bAdd(Auth|Cultures|Organizations|Projects|Tenants)Extension\b','AddZonit$1' -replace 'Zonit\.Extensions\.Website\.MudBlazor','Zonit.Extensions.MudBlazor' -replace '\bTenant\.Solo\b','Tenant.Default' -replace '\.IsSolo\b','.IsDefault'; if ($new -ne $text) { [IO.File]::WriteAllText($_.FullName, $new, (New-Object Text.UTF8Encoding $bom)) } }
```

Then delete your own `ToHref(this string)` helpers (C10): with both in scope every `Route.ToHref()` is CS0121.

## B. Behaviour changes to check

1. **`TM()` encodes its arguments.** The template stays markup; every argument is HTML-encoded unless it is a
   `MarkupString`. Wrap markup arguments: `@TM("Read the {0}terms{1}.", (MarkupString)"<a href=\"terms\">", (MarkupString)"</a>")`.
   Warning ZONITWEB0002 marks every constant or interpolated HTML argument; a helper that returns HTML as a
   `string` (e.g. `Em(email)`) is not detected: make it return `MarkupString` and encode its input. ZONITWEB0001
   marks a `T()` key containing HTML.
2. **Value-object JSON is strict.** Invalid text throws `JsonException` (a 400) instead of reading as `Empty`;
   a non-string token throws for `Slug`, `Country`, `IpAddress`, `UserAgent` and `Color` too. `null`, `""` and
   blank still read as `Empty`. Read stored values through `FromStorage`, which now exists on every string value
   object (`Role`, `Permission`, `Credential`, `Culture`, `Country`, `UrlSlug`, `Slug`, `UrlPath`, `Content`,
   `Zone`, `IpAddress`, `UserAgent`): hand-written lenient EF readers can call it.
3. **Language detection.** Order: URL prefix > cookie > `Accept-Language` (all entries by quality, `pl` and
   `pl-PL` match `pl-pl`) > tenant `Site.Language` > `Culture:DefaultCulture`. `SiteSetting.Language` defaults to
   `null` (it was `pl-PL` and outranked `DefaultCulture`). A site that set neither and wants Polish for visitors
   with no matching language: set `Culture:DefaultCulture` or `Tenants:site:Language` to `pl-PL`.
4. **Circuit cookies are allow-listed.** An interactive component reads a request cookie through
   `ICookieProvider` only if registered: `services.AddCircuitCookies("ui.theme", ...)`. The Site's theme cookie
   is included; the session cookie and `.AspNetCore.*` never are.
5. **Forwarded headers** are trusted from loopback and private networks only. A proxy elsewhere (Cloudflare
   connecting straight to the app): `services.Configure<ForwardedHeadersOptions>(o => o.KnownIPNetworks.Add(IPNetwork.Parse("…")))`.
6. **Stale form posts.** A POST to a page that ends in 400 is answered 303 to the page. Opt out with
   `SiteOptions.StalePostRedirect = false`; a hand-written stale-post middleware can go.
7. **Refresh.** `OnRefreshAsync` runs on the dispatcher, awaited, one at a time, and also on sign-in/sign-out
   or a changed name/roles (`RefreshReason.Authentication`); its exceptions reach `ErrorBoundary`.
8. **`PageViewBase`** reloads when the page's parameters change (`/items/1` → `/items/2`); for query-bound data
   override `LoadKey`. It no longer loads twice with `PersistentModel = false`.
9. **Numbers.** `"1,000,000"` is 1000000 (was 1000); `"1.5."`, `"1.5.2"` and mixed grouping are rejected.
   `ToFullPrecisionString()` is invariant.
10. **Files.** HEIC, AVIF, M4A and QuickTime are told apart from MP4; BMP needs a real header. MIME types follow
    RFC 6838 (no control characters, no `a/b/c`); `Essence` drops parameters. A stream over 100 MB is rejected
    before it is read. JSON omits `md5` unless it was computed.
11. **Url.** Relative input must look like a path (no spaces, valid `%` escapes); `WithQueryParameter` keeps the
    other pairs byte for byte.
12. **Smaller ones.** `FileSize.Parse` reads the current culture; `Schedule` rejects day-of-week > 6 and a
    non-positive interval; culture-switcher links keep the query string; `<html dir="rtl">` for RTL cultures;
    an unknown language tag gets a model of its own (no flag) instead of English; `UserModel.FullName` is
    `null` without names; a `Dictionary<string, string>` tenant setting keeps `"2026"` and `"true"` as text.

## New

- `PageBase.NotFound()` and `SiteOptions.UseNotFoundPage<TPage>()`: a 404 with the Site's page, static and interactive.
- `Owner`: a user, an organization or a project as the one owner of a record (`Owner.User(id)`; text form
  `user:{guid}`). Zonit.Database maps it as two columns with one index.
- `Title.CreateTruncated(text)`: a display title that never fails.
- `string.ToHref()` for route constants.
