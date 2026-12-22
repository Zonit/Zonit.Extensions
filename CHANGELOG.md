---
description: "What is new in each release, with its version, date and number of changes. Read it after an upgrade, and before assuming an API exists, was renamed or was removed."
---

# What is new

Every release with its version, date and number of changes, newest first. After an upgrade read the entries
above the version you came from. Detailed migration notes for a release live in
`Docs/RELEASE-NOTES-<version>.md`; this file is the index an assistant reads to answer "is this API
new, renamed, or gone?".

Every package in this repository versions together — there is no partial upgrade path.

---

## 11.0.0-preview.4 — 2026-12-22 — 9 changes

User settings: a page remembers a user's choices with one attribute. From preview.3 only the first item can
break a build.

### Breaking — compile error

- `IAuthenticatedProvider` has three new members (`GetSettingAsync`, `SetSettingAsync`, `ResetSettingAsync`): a class
  of yours that implements it, usually a test double, has to add them (CS0535).

### New

- `[UserSetting]` on a view-model property of `PageViewBase<T>`/`PageEditBase<T>`: loaded for the signed-in user
  before `LoadAsync`, saved when the user changes it. Guide: `.zonit/extensions/auth/user-settings.md`.
- `IUserSetting`: a settings model with a key, read and saved with `Authenticated.GetSettingAsync<T>()`,
  `SetSettingAsync(value)` and `ResetSettingAsync<T>()`.
- `IUserSettingsSource`: what the auth plug-in implements to store them. Without it every setting is its default.
- Build errors ZONITUS0001–0006 for a setting that could not work, and generated JSON metadata for Native AOT.
- `PageViewBase.RefreshAsync()` has no parameter, so `@bind:after="RefreshAsync"` compiles.
- The files for AI assistants (`CLAUDE.md`, the skill, `copilot-instructions.md`, `.zonit/index.md`) name the
  installed version, its date and its number of changes, and point here.

### Fixed

- A page that was still loading when the organization, the project or the user changed kept the old data. It now
  loads again when the running load ends.
- A form posted to a static `PageEditBase` page without a `LoadAsync` lost its values before `SubmitAsync`.
  `LoadAsync`, when not overridden, now leaves `Model` as it is.

---

## 11.0.0-preview.3 — 2026-12-18

The first preview on nuget.org after preview.1: preview.2 was never published, its entry below ships
here. The recipe is `.zonit/extensions/core/upgrading.md`. The full notes are `Docs/RELEASE-NOTES-11.0.0.md`.

### Breaking — API (compile errors)

- `AddAuthExtension()`, `AddCulturesExtension()`, `AddOrganizationsExtension()`,
  `AddProjectsExtension()`, `AddTenantsExtension()` → `AddZonitAuth()`, `AddZonitCultures()`,
  `AddZonitOrganizations()`, `AddZonitProjects()`, `AddZonitTenants()`. The Website's own
  `Add*Extension()`/`UseCookiesExtension()` are internal.
- Package and namespace `Zonit.Extensions.Website.MudBlazor` → `Zonit.Extensions.MudBlazor`.
- `OnRefreshChangeAsync`/`OnUIRefreshChangeAsync` → `OnRefreshAsync(RefreshReason, CancellationToken)`.
- Theme enums → `ThemeFontFamily`, `ThemeFontScale`, `ThemeRoundness`, `ThemeShadow`.
- Removed:
  - `Tenant.Solo`/`IsSolo` (use `Default`/`IsDefault`)
  - the generated `AddJsonContexts()`
  - Asset's `ToBase64`, `ToDataUrl`, `WithMediaType`, `DetectSignature`, `GetSignatureMimeType`,
    `GetActualMimeType`, `ToActualDataUrl`, `GetSignatureMismatchWarning`
  - `MimeType.GetExtension()`
  - `XmlConvertible`
  - `AddDataProtectionWithAutoAppName`
  - `DefaultTranslationRepository`
- The built-in `string.ToHref()` makes a local `ToHref(this string)` ambiguous: delete the local one.

### Breaking — behaviour

- `TM()` HTML-encodes its arguments; markup must be `MarkupString`.
- Value-object JSON is strict: invalid text throws `JsonException`.
- `SiteSetting.Language` defaults to `null` (was `pl-PL`). Detection order is URL prefix > cookie >
  `Accept-Language` > the tenant's language > `Culture:DefaultCulture`.
- Circuit cookies are allow-listed: `AddCircuitCookies(...)`.
- Forwarded headers are trusted from loopback and private networks only.
- `"1,000,000"` parses as one million.

### New

- `PageBase.NotFound()`, `SiteOptions.UseNotFoundPage<TPage>()`, `SiteOptions.StalePostRedirect`.
- `Owner`/`OwnerKind`, `FromStorage` on every string value object, `string.ToHref()`,
  `Title.CreateTruncated`, `MimeType.Essence`, `Asset.SignatureType` `Heic`/`Avif`/`M4a`.
- Analyzers ZONITWEB0001 and ZONITWEB0002.

---

## 11.0.0-preview.2 — 2026-12-11 (not published; shipped in preview.3)

### Fixed — AI assistant instructions

- A solution whose projects reference different Zonit.Extensions packages no longer rewrites
  `.zonit/index.md`, the `CLAUDE.md` and `copilot-instructions.md` blocks, `zonit-extensions.mdc` and the
  Skill on every build, each project with its own subset. The maps are built from the guides in
  `.zonit/extensions/` and their frontmatter, the same for every project.
- Cursor rules are valid YAML: descriptions are quoted (a summary with `: ` broke the frontmatter).
- A generated file that a parallel build holds open is skipped instead of failing the build.
- The configuration guide is listed as `configuration/appdata.md`; the map pointed at a
  `configuration.md` that is not installed. Its Cursor and Copilot rules are now
  `zonit-ext-configuration-appdata.*`: delete the old `zonit-ext-configuration-configuration.*` files.
- The changelog is listed once, under `core/`, in every workspace (it was listed only with Website).
- No API change.

---

## 11.0.0-preview.1 — 2026-12-10

First release of the 11.x line. **`net11.0` only** — the 10.x line stays on `net10.0` and keeps
receiving fixes there. Every package in this repository moves together.

### Breaking — target framework and dependencies

- All packages target `net11.0` (C# 15 by default; the netstandard2.0 source generators are
  unchanged). A consumer on `net10.0` stays on 10.0.0-preview.*.
- `Microsoft.Extensions.*` floors are 11.0.1, MudBlazor 9.15.0, Diacritics 4.2.3, and the source
  generators build against Roslyn 5.12 (SDK 11.0.100+, which any `net11.0` build needs anyway).
- `Microsoft.Extensions.DependencyInjection.Abstractions`, `.Logging.Abstractions`,
  `.Configuration.Abstractions` and `.Hosting.Abstractions` are part of the net11.0 base framework,
  so the packages no longer declare them (NuGet would prune them with NU1510). Nothing changes for
  a consumer: the types are still there, from `Microsoft.NETCore.App`.

### Breaking — API

- `IAuthenticatedRepository.Initialize` raises `OnChange` when the identity's snapshot changes (name,
  roles or permissions, order-insensitive), not only when the id changes. Subscribers now also hear
  about permission changes for the same user — which is what `<AuthorizeView>` needed.

- `AuthenticationSchemeService` no longer takes `IAuthSource` in its constructor; it resolves it from
  the request scope when a lookup is needed. Only code that constructs the handler by hand notices.

### Value objects

- `Url.TryCreate` no longer creates and catches a `UriFormatException` for every value it rejects: the
  constructors and both `TryCreate` overloads share one `Uri.TryCreate` call. Same results.
- **Breaking: `Url` reads a leading `/` the same on every OS.** `System.Uri` treats `/payments` as the
  absolute file path `file:///payments` on Linux and macOS, so there `Url.TryCreate("/payments")`, the
  implicit conversion, JSON and the lenient EF read turned a navigation link into a `file:` URL, and
  `new Url("/payments")` (absolute only) succeeded. A value starting with `/` or `\`
  (`//cdn.example.com/x`, `\\server\share`) or with a drive (`C:\x`, `C:/x`) is now a relative
  reference on every OS, kept as written, and fails `allowRelative: false`. On Windows this changes
  `C:\x` and `\\server\share`, which used to become `file:///C:/x` and `file://server/share`; write the
  `file:` URL out when you mean one — rows stored that way read back unchanged. `Url.Uri` and
  `Combine` follow the same rule.
- **Breaking: `Url.MaxLength` = 2048.** The column width `Zonit.Extensions.Databases` has always mapped a
  `Url` to is now enforced on the stored form (after percent-encoding: `"ł"` counts as 6). The
  constructors, `Url(Uri)`, the implicit conversion from `Uri`, `Combine` and `WithQueryParameter`
  throw `UriFormatException` for a longer URL; `TryCreate` returns `false`, so the implicit conversion
  from `string`, JSON and model binding give `Url.Empty`. Before, such a URL was accepted and failed at
  `SaveChanges`. A row of the default `Url` column always fits. A longer URL that an earlier version
  wrote into a wider column you configured or a JSON column reads back unchanged through
  `Url.FromStorage` (below), which `Zonit.Extensions.Databases`' converter uses; through `TryCreate` or
  JSON it reads as `Url.Empty` — a long `data:` URL, for example.
- **Breaking: `Url` equality is case-sensitive outside the scheme and host.** `Equals`, `==`,
  `GetHashCode` and `CompareTo` compared the whole URL with `OrdinalIgnoreCase`, so
  `https://example.com/Reports` and `/reports` were one URL, though most servers answer them as two
  (and a signed query string must match exactly). Now the scheme and the host (with its port) compare
  without case, as RFC 3986 defines them, and the user info, path, query and fragment exactly — for a
  relative URL that is all of it, apart from the host of a protocol-relative one. A `HashSet<Url>` or a
  dictionary key that relied on the old rule now keeps both spellings; `CompareTo` returns 0 exactly
  when `Equals` is true.
- `Url` is a `readonly struct` and no longer caches its `Uri`. The lazily written `_uri` field made it a
  mutable struct: a `Url` in a `readonly` field, an `in` parameter or another `readonly struct` was
  copied on every property read and the cache was lost anyway, and threads sharing an instance raced on
  the field. `Url.Uri` (and `Scheme`, `Host`, `Port`, `Path`, `Query`, `IsHttps`, `IsAbsolute`, which
  read it) now parses on every access and returns a new `Uri` each time — keep it in a local when you
  read several parts. `Url` was already a struct, so `Url?`, `== null` and `is null` mean what they did.
- **Breaking: `Currency.Format` follows the culture's currency pattern.** It used `"N"` and put the
  symbol on a side fixed per currency (`€`, `zł`, `kr`, `CHF` … always after), so a provider changed only
  the separators: `Currency.USD.Format(-5m)` was `"$-5.00"` and EUR in en-US was `"19.99 €"`. It now
  formats with `"C"` and the provider's `NumberFormatInfo` (pattern, spacing, negative form, separators),
  substituting the currency's symbol — or its code when it has none — and its decimal digits: `"-$5.00"`,
  `"€19.99"` in en-US, `"19,99 $"` for USD in pl-PL. A symbol that is a word or a code (`CHF`, `kr`, `zł`,
  `USDT`) is kept apart from the number by a space where the pattern has none (`"CHF 19.99"`). Strings
  rendered for a culture whose convention differs from the old fixed side change; `Currency.Empty`
  still formats a plain `"N2"` number.
- **Breaking: `Currency` accepts only listed codes** (#42). Any 2–10 letters and digits used to be a
  valid `Currency`, so a typo such as `"UDS"` became a currency with no name or symbol. The list is now
  every current ISO 4217 code (funds, metals and `XDR` included; `XTS` and `XXX` not), ISO codes withdrawn
  since 2010 (`HRK`, `ANG`, `VEF`, `LTL` …), the offshore yuan `CNH`, and 27 crypto tickers (the 12 from
  10.x plus `POL BCH XLM DASH TRX TON AVAX LINK XMR ETC ATOM XTZ SHIB DAI WBTC`); every entry has a
  `Name` and its ISO minor unit as `DecimalDigits` (`KWD` 3, `CLF` 4). Any other code makes the
  constructor throw `ArgumentException`; `TryCreate`, `IsValid` and `TryParse` return false; the implicit
  conversion, JSON and model binding give `Currency.Empty`. **Stored rows:** read them through
  `Currency.FromStorage` (below); a hand-written `v => new Currency(v)` converter throws on a code that is
  no longer listed. Fractional units (`USc`, `GBp`) from #42 are not part of this change.
- `Description` caches its grapheme count like `Title`: `Length` no longer walks the string with
  `StringInfo` on every read, and `TryCreate` no longer normalizes and counts twice. No behaviour change.
- **Breaking: `Title.MaxLength` (60) and `Description.MaxLength` (160) count UTF-16 chars, not
  graphemes.** The limit counted graphemes, but the columns `Zonit.Extensions.Databases` creates are
  `nvarchar(60)` / `nvarchar(160)`, which count UTF-16 code units — so 31 emoji (31 graphemes, 62 chars)
  passed `Title` and then failed the insert. UTF-16 was chosen over widening the columns because it is the
  unit every other layer already uses: the database, HTML `maxlength`, the MudBlazor counter and the
  `TypeConverter` error message. Text of letters (Polish diacritics included), digits and punctuation is
  unaffected; only emoji and decomposed combining marks count more. `Length` still reports graphemes.
  **Stored values:** every row of those columns still reads, and a wider or JSON column read through
  `Title.FromStorage` / `Description.FromStorage` (below; `Zonit.Extensions.Databases`' converters use
  them) keeps text that was ≤ the limit in graphemes but is over it in chars. Read any other way (JSON, a
  cache, a cookie), such text reads as `Empty` through `TryCreate`/JSON and throws through the constructor, the implicit conversion and the `Identity` /
  `Organization` / `Project` JSON converters (`JsonException`). The non-throwing name projections in
  `Zonit.Extensions.Organizations` and `Zonit.Extensions.Projects` now cut at the last grapheme boundary
  within 60 chars.
- `Currency.FromStorage(string?)` reads a code a persistence layer stored, and never throws: blank →
  `Currency.Empty`, a listed code → the listed currency, any other code → a `Currency` that keeps it as
  stored (trimmed and upper-cased, as 10.x wrote it) with no name or symbol, `DecimalDigits` 2 and
  `IsKnown == false`. Stored records are an archive: every code 10.x accepted reads back, and `Code`
  writes it back unchanged, so loading and re-saving a row neither throws nor rewrites it.
  `Zonit.Extensions.Databases`' `CurrencyConverter` reads through it. Only new input is strict: the
  constructor, `TryCreate`, `IsValid`, `Parse`, the implicit conversion, model binding and JSON still
  reject unlisted codes (JSON reads them as `Currency.Empty`). `IsKnown` is false only for such a stored
  code.
- `Title.FromStorage`, `Description.FromStorage` and `Url.FromStorage` do the same for the 11.0 limits:
  they never throw, give `Empty` for blank (and `Url` for text that is no URL at all), and keep a stored
  value past `MaxLength` — a title or description that fit by graphemes, a URL longer than 2048 — so it
  reads back and writes back unchanged. Within the limits they equal the strict result (`Url` accepts
  relative URLs, as the Databases converter always did). Persistence code only; input stays strict.
- **Breaking: `ValueObjectTypeConverter<T>` requires `T : IParsable<T>`.** It found `TryCreate(string?, out T)`
  and `Value` by reflection and called them through `MethodInfo.Invoke` with an `object[]` on every model
  bind, rooting all public methods, properties and fields of `T` for the trimmer. It now calls
  `T.TryParse(text, culture, out var value)` and `value.ToString()` directly; only `MinLength`/`MaxLength`
  are still read by reflection (`[DynamicallyAccessedMembers(PublicFields)]`). Every built-in type already
  implements `IParsable<T>` with `TryParse` = `TryCreate` and `ToString()` = `Value`, so binding behaves as
  before. A custom value object using the converter must implement `IParsable<T>` (a compile error
  instead of the old run-time `InvalidOperationException`), and its `TryParse`/`ToString` are what bind.
  `ConvertTo(string)` of a value of another type now falls back to the base converter instead of throwing.
- One generic `ValueObjectJsonConverter<T>` (`Zonit.Extensions.Converters`, `T : struct, ISpanParsable<T>`)
  replaces nine copies of the same converter: `TitleJsonConverter`, `DescriptionJsonConverter`,
  `ContentJsonConverter`, `UrlJsonConverter`, `UrlPathJsonConverter`, `UrlSlugJsonConverter`,
  `CultureJsonConverter`, `TimeZoneJsonConverter` and `CurrencyJsonConverter` keep their names as sealed
  subclasses of it. It unescapes the string into a stack or pooled buffer and parses the span. Behaviour
  is unchanged (null and unparsable text → `Empty`, a non-string token → `JsonException`, writes the
  value); a test suite run against both the old and the new converters pins it. `Zone` now implements
  `ISpanParsable<Zone>`. The converters with different rules (`Credential`, `Permission`, `Role` throw on
  invalid text; `Slug`, `Country`, `IpAddress`, `UserAgent` skip non-string tokens) are unchanged.
- `Money`, `Price`, `FileSize` and `Color` implement `ISpanFormattable` and `IUtf8SpanFormattable`, so
  string interpolation, `string.Create` and UTF-8 writers format them into a span instead of calling
  `ToString`. The text is exactly what `ToString(format, provider)` returns (tests compare all three
  forms); `FileSize.ToString` now formats through the span path, and `Color` copies its cached CSS string.
- `Money`, `Price`, `FileSize`, `Percent` and `Color` declare the `System.Numerics` operator interfaces
  for the operators they already had (`IAdditionOperators`, `ISubtractionOperators`,
  `IUnaryNegationOperators`, `IMultiplyOperators`, `IDivisionOperators`, `IComparisonOperators`,
  `IEqualityOperators` — e.g. `IDivisionOperators<FileSize, FileSize, double>`), so generic code over
  `T : IAdditionOperators<T, T, T>` accepts them. No operator was added or changed.
- `Zone.TryCreate` (and the implicit conversion, JSON, binding) resolves a named zone with
  `TimeZoneInfo.TryFindSystemTimeZoneById` instead of catching `TimeZoneNotFoundException` /
  `InvalidTimeZoneException`, so an unknown id from a form or a feed no longer costs two first-chance
  exceptions. Same results.
- The static lookup tables are frozen: `Currency`'s code table is a `FrozenDictionary` (with a separate
  array keeping `GetKnownCurrencies()` in table order), and `Asset.FileName`'s reserved device names a
  case-insensitive `FrozenSet`, which also drops the upper-cased copy made per check. Same results.
- `Asset`'s payload members (`_data`, `Data`, `Base64`, `DataUrl`) are `[DebuggerBrowsable(Never)]`:
  expanding an `Asset` in a debugger no longer lists up to 100 MB of bytes or evaluates a full copy and two
  base64 strings on every step. Read them in a watch when you need them.
- `Schedule.GetNextOccurrence` finds the next calendar match by jumping field by field (month → day →
  hour → minute → second) instead of stepping one second, or one minute when `Second` is set, at a time:
  a yearly rule took ~0.5M iterations per year searched and a rule without `Second` up to 31M. The jump
  skips only seconds that cannot match, so the same candidates reach the DST resolution in the same
  order; an oracle test runs the preview.30 search side by side on 21 rules × 5 zones (Warsaw, New York,
  Lord Howe, UTC, Kathmandu) around their 2026 changes, and the preview.30 DST tests still pass.
- `Asset` computes its (obsolete) MD5 on first read — `Md5`, `VerifyMd5`, `ToStorageBytes`, the JSON
  writer — instead of in every constructor, so creating an asset hashes its payload once (SHA-256), not
  twice. Copies of an `Asset` share the computed value; a hash read from storage is kept as before.
- `AssetJsonConverter` encodes `data` straight into the writer (`WriteBase64String`) and decodes plain
  base64 straight from the UTF-8 token (`TryGetBytesFromBase64`), and `Asset.DataUrl` is built in one
  allocation: none of them makes a base64 string (4/3 of the payload) in between any more. The JSON now
  carries `+` unescaped where it carried `\u002B` — the same JSON value. Blank, invalid and repeated
  `data` values fall back to the string path and decide exactly as before (an oracle test pins that).
- `NormalizeWhitespace` (and `TextNormalizer.Whitespace`, `TextBase.NormalizeWhitespace`, and so every
  `Title` and `Description`) returns text whose only whitespace is single spaces as is, after two
  vectorized scans, instead of running the `\s+` regex, which built a new string even when nothing
  changed. Output is unchanged; a test checks all 65,536 chars against the regex.
- `UrlSlug` (and `Slug.FromText`) generate a slug in one pass over the diacritic-folded text instead of
  three regexes, a lower-casing and a trim, each allocating a string. Slugs are byte-identical: a test
  runs the old pipeline side by side on a corpus (Polish diacritics, other scripts, emoji, titles past
  `MaxLength` = 200) and on every BMP character between two words.
- `Asset.MimeType` validates and splits with span scans instead of `Split`: `IsImage`/`IsVideo`/`IsAudio`/
  `IsText` no longer allocate, and `TryCreate` (and so the implicit `string` conversion and `TryParse`)
  no longer throws and catches an exception for every invalid value. Same results and error messages.
- **Breaking:** `ValueObjectJsonConverterFactory` is removed. It only repeated the `[JsonConverter]`
  attributes every value object already carries (and missed `UrlPath`), so registering it changed nothing:
  delete any `Converters.Add(new ValueObjectJsonConverterFactory())`; serialization is unchanged. The named
  converters (`TitleJsonConverter`, `MoneyJsonConverter`, …) stay public.

### Website

- **Breaking for client JavaScript: the `lang` and `theme` cookie values carry two stamps**,
  `pl-pl|1765368000|1765368000` (last write, first write, Unix seconds). JavaScript that reads either
  cookie must take the text before the first `|`, after `decodeURIComponent` (the server writes
  `lang` URL-encoded, `pl-pl%7C…`); .NET code reads it with `SlidingCookie.ReadValue`
  (`ThemeSwitcherBase` already does). Values written by 10.x have no stamps and keep working: they
  are stamped on the next request (`lang`) or page load (`theme`).
- **The language and theme cookies renew themselves and are kept 180 days, not one year** (#28, #29).
  Up to 10.x `lang` was written only when the language changed, so it expired one year after the
  choice however often the visitor returned, and its period was hard-coded. Now a request renews it
  once its last write is 30 days old, and renewal stops 13 months after the choice, so the period a
  privacy policy declares stays true. New per-Site options `o.Cultures.CookieName`, `CookieLifetime`
  (180 days), `CookieRenewAfter` (a sixth of the lifetime) and `CookieMaxAge` (395 days; `null` for
  no limit), and the same timing on `o.Appearance`. Only renewing responses carry a `Set-Cookie`, so
  pages stay cacheable; the theme cookie is renewed by the bootstrap script in the browser. A
  renewal threshold longer than the lifetime fails the mount. The settings are code, beside the
  cookie names, not `CultureOption`: that package has no HTTP. With the defaults, a privacy policy
  can say: *"We keep your language and theme choice for 6 months after your last visit, and at most
  13 months after you made it."* The 13-month cap follows the CNIL ceiling for preference trackers;
  after it the cookie is not renewed, expires, and the Site falls back to its normal language
  detection. **11.0 only**: not backported to 10.x, because the value format is breaking for client
  JavaScript.
- `ICookieProvider.SetSliding`/`SetSlidingAsync(name, value, lifetime, renewAfter, maxAge)` and
  `GetSlidingValue(name)` (default interface members, so own implementations still compile) write and
  read a cookie of your own the same way; `SlidingCookie.Plan` does it for a server-side
  `Response.Cookies` write.

- Antiforgery checked against .NET 11's automatic, header-based CSRF middleware
  (`Sec-Fetch-Site` / `Origin`): no code change. `AntiForgery = true` (default) behaves exactly as
  before on every mount — the token result is authoritative, even over a cross-site header.
  `AntiForgery = false` on the root Site now means header-only protection (cross-site posts 400, no
  tokens rendered) instead of an exception; on a sub-mounted Site a form post still throws, because
  the framework injects its middleware only into the top-level pipeline. Covered by
  `AntiforgeryTests`.
- `Document.AddLink(rel, href, type, title, sizes)` (also on `IDocumentAssets` for areas) writes a
  Site-wide `<link>`: a feed, `rel="me"`, a manifest, an `apple-touch-icon` (#32). A relative href is
  rooted at the Site's mount like stylesheets; the same rel and href twice is one tag.
  `AddMeta` with a name already added now replaces that tag instead of emitting a second one, so a
  Site and an area cannot produce two contradicting `theme-color`s (last call wins).
  `IDocumentAssets` gains a member: an own implementation of it no longer compiles.
- Fixed (#36): a relative share image or logo on a Site mounted under a path lost the mount.
  `SocialImageUrl = "img/share.png"` on a Site at `/docs` produced
  `og:image`/`twitter:image`/JSON-LD `image` = `https://example.com/img/share.png` (404); it is now
  `https://example.com/docs/img/share.png`. `LogoUrl` in the `Organization` node follows the same
  rule, which is the one assets use: a relative path is rooted at the mount, a leading slash means
  host-absolute, an absolute URL is kept. `SchemaContext` gains `SitePathBase` (optional).
- Fixed: on a culture-prefixed Site a JS initializer (`*.lib.module.js` from any RCL) was imported
  from `/pl/_content/…`, which 404s, and Blazor stopped starting — the page stayed static. The
  framework imports initializers by their fingerprinted path relative to `document.baseURI`, a
  spelling the label keys of the rooted import map did not match; the map now carries each
  initializer under that exact path too. Verified in a browser on a prefixed Site;
  `ImportMapTests` covers it with a fingerprinted initializer in the test host's asset manifest.
- Response compression adds Zstandard (`ZstandardCompressionProvider`, quality 1 = what
  `CompressionLevel.Fastest` maps to) ahead of brotli and gzip — the .NET 11 default order, which the
  kernel has to restate because it lists its providers explicitly. A client accepting several
  encodings with equal q gets zstd; explicit q values still win.
- `[RequireRole]` works as an attribute: `PermissionPolicyProvider` resolves `zonit:role:<role>`
  (it threw "AuthorizationPolicy named 'zonit:role:…' was not found" before), and
  `<AuthorizeView Policy="zonit:role:admin">` works too. Re-checked under .NET 11, where
  `AuthorizeRouteView`, MVC and SignalR also honour `IAuthorizationRequirementData`: the synthetic
  `zonit:permission:` / `zonit:role:` policy names **stay**, because code that reads only
  `IAuthorizeData` would otherwise see a bare `[Authorize]` (any signed-in user) — fail-open.
- Interactive server circuits re-check their session through .NET 11's circuit authentication
  refresh. Session tickets now carry `ExpiresUtc` = now + `Auth:Session:TicketLifetime` (default
  10 min, `00:00:00` = no expiry, hot-reloaded); the browser re-authenticates the live connection
  halfway through, and that request asks `IAuthSource` directly instead of the token cache. The
  Blazor `AuthenticationStateProvider` is now an `IHostEnvironmentAuthenticationStateProvider` and
  applies what the host hands it: same user → roles/permissions updated (notified only on a change);
  nobody or a different user → signed out, never switched. The circuit hub is mapped with
  `CloseOnAuthenticationExpiration`, so a connection whose refresh failed closes at expiry and
  reconnects. Without an invalidation, a change reaches open tabs at their next refresh (≤ 5 min by
  default); with one, at once (next bullet). An `IAuthSource` that **throws** (store down) never signs
  anyone out: the refresh or reconnect fails with a 5xx before SignalR sees it, and Blazor reconnects
  once the store answers. Only `Identity.Empty` signs out, so a source must not return it for errors.
- **An `IAuthSessionCache` invalidation reaches open tabs at once**, as the revalidation it replaces
  did. `InvalidateTokenAsync`/`InvalidateUserAsync` re-check the live circuits on this node whose
  connection carried that token or is signed in as that user, and complete once each was handed the
  answer: a revoked session signs every open tab out without a reload, a removed role disappears from
  it. One `IAuthSource` lookup per affected session, past the cache, in a scope of its own; the answer
  is applied by the refresh's rules, so a role change updates rather than signs out, and a source
  that throws signs nobody out. A registry kept by a circuit handler finds the circuits without a
  scan (indexed by token hash and user, cleaned when a circuit closes); no timer, nothing added to the
  request path. **Other nodes still rely on the refresh** (≤ `TicketLifetime` / 2). Counted on
  `zonit.website.circuit.refreshes` with the new attribute `zonit.circuit.refresh.trigger`
  (`connection` | `invalidation`); logs 1136 (signed out by an invalidation) and 1137 (re-check
  failed). Call the methods after the change is saved: they now wait for the re-check.
- A circuit now takes its identity from its own connection, not from the prerender snapshot:
  `AuthStateBridge` defers to the host-provided principal, so a session revoked between prerender and
  connect stays revoked, and the identity reaches the circuit in trimmed/AOT apps too. Updates the
  host pushes in (reconnect, refresh) are applied on the circuit's dispatcher.
- Session tokens are cached: the `"Zonit"` scheme keeps what a token resolves to in memory for
  60 s, configurable under `Auth:Session` (`CacheDuration`, `UnknownTokenCacheDuration` — unknown
  tokens 10 s; `00:00:00` turns either off; hot-reloaded). Key = SHA-256 of the token; the cache is
  the kernel's own bounded `MemoryCache` (100 000 tokens), not the app's `IMemoryCache`, so an app
  `SizeLimit` cannot break sign-in. New `IAuthSessionCache` (`Zonit.Extensions.Auth`, no-op without
  Website) with `InvalidateTokenAsync` / `InvalidateUserAsync` — **auth plug-ins must call it on
  sign-out and on role/permission changes**, or the old answer lives until it expires. Each node
  caches on its own; on a farm, other nodes see a change within `CacheDuration`. No new package and
  no new trim/AOT warnings — HybridCache was ruled out because registering it adds 13 framework ILC
  warnings to a `PublishAot` build (see aot.md). A cache hit allocates nothing (the key is hashed
  on the stack and looked up as a span — 416 bytes per hit before), and entries expire on the app's
  `TimeProvider` when one is registered. `Auth:Session` is validated (source-generated
  `[OptionsValidator]`): every value between `00:00:00` and one day — a negative value used to mean
  "off" and is now an error. An invalid value stops the host; an invalid reload is rejected with a
  logged error (event 1101) and the previous values stay in force, so a bad `appsettings.json` edit
  cannot break sign-in.
- New `core/observability.md`: the naming rules every Zonit package follows for meters, instruments and
  namespaced attribute keys, and the registry of log event id ranges (Website 1000–1999, Databases
  2000–2999, ...) and meters.
- Metrics and log events for the session token cache and the circuit re-check, on the
  meter `Zonit.Extensions.Website` (through `IMeterFactory`): `zonit.website.session_cache.lookups`
  `{lookup}` with `zonit.session_cache.result` (hit/miss), `zonit.website.session_cache.invalidations`
  `{invalidation}` with `zonit.session_cache.invalidation.kind` (token/user), and
  `zonit.website.circuit.refreshes` `{refresh}` with `zonit.circuit.refresh.outcome`
  (updated/unchanged/signed_out/ignored/failed) and `error.type` on failed. No refresh-duration
  histogram (`http.server.request.duration` has it, `http.route` = `/_blazor/refresh`) and no
  `ActivitySource` (the request's server span already brackets the lookup). Log events are
  `[LoggerMessage]`-generated with stable ids 1101–1135 and never carry a token. Each measurement
  checks `Enabled` and passes a constant tag; a cache hit still allocates 0 bytes, with or without a
  listener. See "Observability" in `.zonit/extensions/auth/auth.md`.
- Static assets no longer call `IAuthSource`: the `"Zonit"` scheme returns `NoResult` without a
  lookup for `MapStaticAssets` endpoints that carry no authorization metadata and are not covered by
  a fallback policy. Every page, API and hook-served file still authenticates.

## 10.0.0-preview.30 — 2026-12-10

Value-object fixes in `Zonit.Extensions`.

### Fixed

- **`Color` read every CSS `oklch()` with a percentage lightness as near-white.** The parser's `%`
  sat outside the captured number, so `oklch(65.31% 0.1347 242.69)` was read as lightness 65.31 and
  clamped to 1 — and that is the form `CssOklch`, `ToString()`, the JSON converter and the
  `TypeConverter` write, so `#3498DB` came back from JSON as `#AAFFFF`. Percentage lightness is now
  read as a percentage, and `CssOklch` writes alpha to 4 decimals instead of 2, so every one of those
  round-trips. Equality compared within a tolerance while `GetHashCode` rounded, so equal colors could
  hash differently: both now use the same quantization (L, C, alpha to 1e-4, hue to 0.01°), hue wraps
  around (`359.999°` equals `0°`) and is ignored when chroma is 0 (`Color.White ==
  Color.FromHex("#FFFFFF")`, which was false). Two colors closer than the old tolerance but on either
  side of a quantization step are no longer equal.
- **`UrlPath` accepted `javascript:alert(1)` and `/\evil.com`.** The scheme check only fired when a
  `/` followed the colon, and only `//` counted as protocol-relative although browsers read `\` as
  `/`. `UrlPath` now rejects any RFC 3986 scheme before the first colon (`javascript:`, `mailto:`,
  `data:`, also `v1:foo` and `orders:42` — write `./orders:42`), a start of `/\`, `\/`, `\\` or a
  single `\`, and control characters, which browsers delete (`java\tscript:`). A `://` later in the
  path (`/redirect?to=https://x`) is no longer mistaken for a scheme. `UrlPath.TryCreate(null or
  blank)` returns `false` like every other value object's (it returned `true` with `Empty`); the
  constructor and the implicit conversion still map blank to `Empty`, and the `TypeConverter` now
  reports blank as `UrlPath is required.` `UrlPath.ToHref()` (`Zonit.Extensions.Website`) renders a
  rooted path whose first segment has a colon behind `./`, so `/javascript:alert(1)` can no longer
  become a script `href` once its slash is stripped.
- **Numeric JSON converters turned bad input into `Zero` and lost negative prices.** A garbage string
  read as `Money.Zero`/`Price.Zero`/`Percent.Zero`, and a negative `Price` (from subtraction, `Negate`
  or `CreateAllowNegative`) was written as `-5` and read back as `Price.Zero`. `PriceJsonConverter`,
  `MoneyJsonConverter`, `PercentJsonConverter` and `FileSizeJsonConverter` now follow one rule: what
  `Write` produces reads back to the same value — `-5` reads as a negative `Price`, so check the sign
  yourself where a payload must not carry one — and anything else (text that is not a number, a number
  outside `decimal`/`long`, an object, an array, a boolean) throws `JsonException`, which ASP.NET Core
  answers with a 400 naming the property. `null` into a non-nullable `Price`/`Money`/`Percent` is still
  `Zero`. An object or array used to be left half-read (`Price`/`Money`) or skipped as `Zero`
  (`Percent`); a negative, fractional or unparsable `FileSize` threw `ArgumentOutOfRangeException` or
  `FormatException` (a 500). Oversized strings are rejected before they are unescaped.
- **Invalid auth values in JSON were a 500, not a 400.** The `Permission`, `Role` and `Credential`
  readers called the validating constructor, so a malformed or over-long string threw
  `ArgumentException` out of `JsonSerializer.Deserialize`; `Identity`, `Organization` and `Project`
  threw `FormatException` for a bad Guid string and `ArgumentException` for a `name` over
  `Title.MaxLength`. ASP.NET Core answers those with a 500. They now throw `JsonException` (the
  original exception as `InnerException`), which it answers with a 400 naming the property; a
  non-string token is a `JsonException` too. `null` and blank text still read as `Empty`; a blank
  `name` in the object form now reads as no name instead of throwing. Inside an `Identity` object a
  nested object or array where a role, permission or the role/permission list belongs is now stepped
  over whole.
- **`Asset` storage and JSON reads.** `FromStorageBytes` tested the V4 version byte before the legacy
  header, so a legacy (V1-V3) blob whose header is 260, 516, … bytes long — first byte 4 — was misread
  as V4; the legacy `{` header is now tested first (and confirmed by parsing, since a V4 Id byte can be
  `{` too). `AssetJsonConverter` parsed `createdAt` with the current culture, which misreads the ISO
  date it writes under cultures such as `th-TH` (Buddhist calendar); it now uses the invariant culture
  and normalizes to UTC. It also kept the `sha256`/`md5` sent with the payload, so a client could pair
  any bytes with someone else's hash; both are now recomputed from `data`, as they are for V1/V2
  storage and for a V3 header with no hash. The internal deserialization constructors did not enforce
  `Asset.MaxSize`: a stored or posted payload over 100 MB now throws (`ArgumentException` from
  `FromStorageBytes`, `JsonException` from JSON, where invalid base64 or an invalid name now also
  throw `JsonException` instead of `FormatException`/`ArgumentException`). The `byte[]` constructors,
  the implicit conversion, `TryCreate` and `AssetTypeConverter` now document that they keep the
  caller's array rather than copying it (a copy would double peak memory on every upload).
- **`Schedule` drifted an hour across DST, and its `TypeConverter` did not round-trip.**
  `GetNextOccurrence` carried the UTC offset of `after` forward, so a calendar rule's occurrences past a
  daylight-saving change came out an hour off (`EveryDay(9)` fired at 10:00 or 08:00 local). The scan
  now runs on the zone's wall clock and each match gets the offset in force at that moment. A time
  inside a spring-forward gap fires one gap-length later (02:30 → 03:30); in a repeated fall-back hour a
  fixed-`Hour` rule fires once and a wildcard-hour rule keeps firing through the second pass.
  `ScheduleTypeConverter.ConvertTo(string)` wrote `ToString()` (`"Hour=9, Minute=30, Second=0"`), which
  `ConvertFrom` could not parse; it now writes a 6-field cron string (`"0 30 9 * * *"`) when cron can
  express the schedule and base64 of the 20-byte form otherwise, `""` for `Empty`, and `ConvertFrom`
  reads both (other text: `FormatException` instead of `NotSupportedException`). `ToString()` is
  unchanged. `ScheduleJsonConverter` no longer reads a digits-only cron string such as `"10 10 10 1 1"`
  — valid base64 of 6 bytes — as `Empty`.
- **`FileSizeTypeConverter` lost bytes, and `FileSize.ToString("B", provider)` ignored the provider.**
  `ConvertTo(string)` wrote the rounded display text (`"1.5 MB"`), so a size bound through a form field
  or configuration came back changed (`1_572_865` → `1_572_864`). It now writes the exact byte count as
  an invariant integer (`"1572865"`), which `ConvertFrom` reads back unchanged; `ConvertFrom` still
  accepts the display forms (`"1.5 MB"`, `"500 KB"`) in the given culture. A bound `<input>` now shows
  the byte count — format with `ToString(format, provider)` for display. The `B` format grouped digits
  with the current culture whatever provider was passed; it now uses the provider
  (`"1.234.567 B"` for de-DE), as `KB`–`TB` already did.
- **`Culture` built a `CultureInfo` per call and accepted made-up languages.** The constructor,
  `TryCreate` and the implicit conversion validated with `new CultureInfo(value)`, and `LanguageCode`,
  `NativeName` and `EnglishName` built another one on every read. They now use the runtime's cached
  `CultureInfo.GetCultureInfo(name, predefinedOnly: true)`. A name the runtime does not list is still
  accepted when its language is a known one (`"ca-ES-valencia"`, `"de-DE_phoneb"`, `"en_US"`), and is
  constructed rather than cached, so user-supplied names cannot grow the runtime's culture cache. A
  made-up language that ICU used to fabricate a culture for (`"zz-ZZ"`, `"xx"`, `"iv"`) now throws
  `CultureNotFoundException` / makes `TryCreate` return `false`. `ToCultureInfo()` still returns a new,
  writable instance. Globalization-invariant mode is covered by a test that runs in a child process
  with `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1`.
- **`Permission.Implies` documented a wildcard it does not implement.** Its XML doc said a trailing `*`
  matches "zero or more sub-tokens" (AWS IAM / Casbin style). The implementation matches exactly one
  token per `*`, and a trailing `*` also matches none: `orders.*` covers `orders` and `orders.read` but
  not `orders.read.all`, and `*` covers only single-token permissions. The doc now says so, with
  examples; the matching is unchanged.
- **`Zone.MaxLength` was not enforced; `Asset.FileName` accepted `..` and control characters.**
  `Zone.MaxLength` (64) is the documented column size, but the constructor and `TryCreate` accepted any
  length (an offset padded with zeros parsed fine). Input longer than 64 characters after trimming is
  now rejected before any lookup — `ArgumentException` from the constructor, `false` from `TryCreate`.
  `Asset.FileName` now rejects a name made only of dots (`.`, `..`) and every control character (tab,
  CR/LF, ESC, DEL, C1), which forge log lines and `Content-Disposition` headers. `FileName.Sanitize`
  replaces control characters with `_`, turns a dots-only name into `file`, and now prefixes a
  reserved device name (`CON.txt` → `_CON.txt`) instead of throwing, as its docs promised.
  `Asset.FromStorageBytes` sanitizes a stored name that is no longer valid instead of throwing, so rows
  written by earlier versions still load.
- **`UrlSlug.TryCreate("!!!")` returned `true`, and `UrlSlug` had no length limit.** `TryCreate` (and so
  `TryParse`, `Parse` and model binding) succeeded for any non-blank text, even when nothing survived the
  transliteration and the result was `Empty`; it now returns `false` (`Parse` throws `FormatException`,
  binding reports `UrlSlug is invalid.`). The constructor and the implicit conversion still never throw
  and give `UrlSlug.Empty`. New `UrlSlug.MaxLength` (200, the column width `Zonit.Extensions.Databases`
  maps a `UrlSlug` to): generated slugs are cut at the last hyphen that fits, as `Slug.FromText` already
  did at 120, and the uniqueness constructor shortens the base so `-1`, `-2`, … stay within the limit
  (asking its callback again for the shorter base). A slug stored by an earlier version reads back
  unchanged; only text over 200 characters is cut. `(Slug)urlSlug` still throws for a `UrlSlug` longer
  than `Slug.MaxLength` (120). The XML docs and guides of `Slug` and `UrlSlug` now say when to use which:
  `Slug` validates an exact stored key and never transforms; `UrlSlug` generates an address from a
  title, and uniqueness is the caller's.

## 10.0.0-preview.29 — 2026-12-10

New value objects in `Zonit.Extensions`, and a security fix in `Zonit.Extensions.Website.MudBlazor`.

### Added

- `Percent` value object (`Zonit.Extensions`): a percentage in percent units (`23.5` = 23.5 %, no range
  check), rounded to 4 decimals; `Ratio`/`PerMille`/`BasisPoints` and `FromRatio`/`FromPerMille`/
  `FromBasisPoints`; `Of`/`AddTo` on `decimal`, `Price` (never builds a negative `Price` — throws) and
  `Money`. Numeric semantics like `Price`/`Money`: `default(Percent)` is `Percent.Zero` and there is no
  `Empty`/`HasValue`; an absent percentage is `Percent?` (null — a VAT-exempt item — stays apart from
  0 % in a NULL column and in JSON), and `Change`/`Share` return a null `Percent?` instead of dividing by
  zero. Formats with the culture's percent pattern without multiplying by 100 (`G`, `Pn`, signed
  `Sn`); JSON is a number, and `null` read into a non-nullable `Percent` is `Zero`, as for `Price`.
  Blank text does not bind to a `Percent` (`Percent is required.`); a `Percent?` binds it as null. Column constants `Precision`/`Scale` for `decimal(18,4)`, mapped by
  `Zonit.Extensions.Databases` 1.1.5 (`net10.0`) and 11.0. Guide: `percent.md`.
- `Slug` value object (`Zonit.Extensions`): a validated slug for stored keys and references —
  `^[a-z0-9]+(-[a-z0-9]+)*$`, at most 120 chars (`MaxLength`), checked with a character loop. It never
  transforms: `"Gold"`, `" gold"` and `"gold-"` throw in the constructor and fail `TryCreate`, where
  `UrlSlug` would rewrite them into a false match. `Slug.FromText` generates one with `UrlSlug`'s
  transliteration (cut at a hyphen past 120 chars); explicit conversions to and from `UrlSlug`.
  `UrlSlug` itself is unchanged. EF Core mapping (`varchar(120)`, non-Unicode) ships in
  `Zonit.Extensions.Databases` 1.1.5 (`net10.0`) and 11.0. Guide: `slug.md`.
- `UserAgent` value object (`Zonit.Extensions`): the `User-Agent` header as normalized text — printable
  ASCII, at most 512 chars, no surrounding spaces. `UserAgent.FromHeader(string?)` is the lenient entry
  point (trims, drops control characters, turns non-ASCII into `?`, cuts at 512, idempotent); the
  constructor and `TryCreate` accept only normalized text, and there is no implicit conversion from
  `string`. Only the header is stored: `GetInfo()` scans it on demand — a hand-written span scanner, no
  regex, under a microsecond and allocation-free for known agents — into `UserAgentInfo`: `Device`
  (`UserAgentDevice`), `Os` (`UserAgentOs`, family only), `Browser` (`""` when unknown) and major
  `BrowserVersion`, the in-app `App`, the self-declared `Bot`/`IsBot`, and `IsWebView`. EF Core mapping
  (`varchar(512)`, read through `FromHeader`) ships in `Zonit.Extensions.Databases` 1.1.5 (`net10.0`) and
  11.0. Guide: `user-agent.md`.

### Security

- `Zonit.Extensions.Website.MudBlazor` depends on `Microsoft.AspNetCore.Components.Web` 10.0.16. Every
  MudBlazor 9.x brings `Microsoft.Extensions.Validation` 10.0.1, which has GHSA-rqwp-67g9-2w53 (high,
  every 10.0.0-10.0.15); the direct reference lifts the Components family, Validation included, to the
  patched 10.0.16 for consumers too.

## 10.0.0-preview.28 — 2026-12-10

New value objects in `Zonit.Extensions`, backported from the 11.x line. Nothing else changes.

### Added

- `IpAddress` value object (`Zonit.Extensions`): one canonical form per address (IPv4-mapped IPv6 →
  IPv4, zone id dropped, at most 45 chars), parsing stricter than `IPAddress.TryParse` (no octal
  `010.0.0.1`, no `[::1]:80`), ordering by address value, `IsPrivate`/`IsLoopback`, `Anonymize()`
  (/24, /48) and `IsIn(IPNetwork)`/`IsInAny(...)`. EF Core mapping (`varchar(45)`) ships in
  `Zonit.Extensions.Databases`. Guide: `ip-address.md`.
- `Country` value object (`Zonit.Extensions`): ISO 3166-1 alpha-2 code (the 249 assigned codes plus
  `XK`), with compiled-in `Alpha3`, `NumericCode`, `Name` (CLDR English), `Currency`, `CallingCode`,
  `IsEuMember` and `Flag`, and `Country.All` — no `RegionInfo`, so it works under invariant
  globalization. Replaces Kemavo's `CountryCode`. EF Core mapping (`char(2)`) ships in
  `Zonit.Extensions.Databases`. Guide: `country.md`.
- `Culture.Country`: the region subtag of the culture name as a `Country` (`"zh-Hans-CN"` → `CN`;
  `Empty` for `"en"`, `"es-419"`), read from the name without `RegionInfo`.

## 10.0.0-preview.20 — 2026-08-11

Everything here is `Zonit.Extensions.Website` and `Zonit.Extensions.Tenants`. No API is removed;
the two additions are opt-in.

### Breaking — the culture prefix is valid for pages, and for nothing else

The rule is enforced from the endpoint table, not from the path's spelling. `CultureRouteGate` runs
right after routing on prefixed Sites: the matched endpoint either carries
`ComponentTypeMetadata` — the marker every Razor Components page endpoint has — or the prefixed
address does not exist.

```
/pl/pricing                      → 200 — a page, the point of the prefix
/pl/_content/acme/app.css        → 404
/pl/llms.txt                     → 404
/pl/api/ping (MapEndpoints)      → 404 — consumer endpoints have one address, unprefixed
/pl/anything.glb                 → 404 — no extension list to outrun
/pl/_framework/… , /pl/_blazor…  → served — see the carve-out below
```

An earlier draft of this rule keyed on a static-extension list. That list is a losing race — there
are thousands of file formats, and every one it does not name becomes a page-shaped request that
splits the segment and serves a duplicate. The set that may carry a language is the set of page
routes, and that set already exists: it is the router's. `WebsiteRequestFilter`'s extension list is
demoted to a fast path (answers the obvious cases before routing, empty-body, no error-page
re-execution); correctness no longer depends on it.

**The framework carve-out.** `/_blazor*` (circuit negotiate, WebSocket, initializers) and
`/_framework/*` (WebAssembly boot resources, dev hot-reload) are fetched by the client relative to
`document.baseURI`, which on a prefixed Site deliberately carries the language — no server-side
rooting can reach those fetches. They split and serve under any prefix; `robots.txt` already
disallows both paths, and nothing under them is content. Without the carve-out, WebAssembly render
modes and dev hot reload break under a culture prefix — the extension-list draft had exactly that
latent bug.

**The unprefixed redirect is endpoint-typed too.** The 302 that sends `/pricing` into the
visitor's language used to be decided before routing, from request shape — and sent every
browser-shaped GET into the language, including consumer endpoints, whose prefixed address then
correctly answered 404: a download link clicked in a browser bounced to a dead URL. The gate now
decides both directions from the matched endpoint: a page reached without its language redirects
into it; anything else serves at the one address it has. A side effect worth having: a garbage
path like `/xx/foo` answers a plain 404 instead of a 302-then-404 hop.

**What this breaks.** (1) Markup still emitting a relative asset URL — `@Assets` rooting is a
compile-time binding, so rebuild every project and check a prefixed page's network tab. (2) A
consumer minimal-API endpoint that was reachable under `/pl/…` by accident: it now has exactly one
address. There is deliberately no opt-in to put a non-page endpoint under the prefix — an endpoint
that wants the visitor's language reads it from the culture cookie or `Accept-Language`, not from a
URL that multiplies its addresses. (3) An unprefixed *localized* route spelling
(`/aktualnosci/x` where the canonical route is `/news/{slug}`) no longer bounces into the
language — routing cannot match it, so it 404s; the canonical unprefixed spelling (`/news/x`)
still redirects, translated, in one hop.

### Fixed — assets carried the culture segment

`<base href>` is `/pl/` on a prefixed Site, and every asset the document shell emitted was a
relative URL, so the browser fetched `/pl/_content/acme/app.css`, `/de/_content/acme/app.css`, and
so on. One stylesheet, one script, one image — as many URLs as the Site has languages, each its own
cache entry in every intermediary, each separately indexable. The culture belongs to what a page
says, not to the files it loads.

The shell now roots what it emits at the Site's **mount**, culture excluded — stylesheets, scripts,
the scoped-CSS bundle, the favicon, `blazor.web.js` and the import map:

```
/pl/            → /_content/acme/app.css          (was /pl/_content/acme/app.css)
/panel/de/      → /panel/_content/acme/app.css    (was /panel/de/_content/acme/app.css)
```

The mount is kept because `MapStaticAssets` is registered inside the Site's branch — a bare
`/_content/…` would leave the branch and 404 wherever no root Site exists. The value comes from
`ICultureUrlFeature.SitePathBase`, which is the path base from before the culture was appended.

The import map needed the same treatment and could only get it here: an import map resolves against
the document base URL exactly like `src` does, and the specifier a module is imported under is the
map's *key*, so no call site can correct it. Every entry now appears under **both** spellings —
`/_content/lib/x.js` and `./_content/lib/x.js` — pointing at the same rooted URL, because a library
loading itself with `JS.InvokeAsync<IJSObjectReference>("import", "./_content/lib/x.js")` would
otherwise go unmatched, lose its fingerprint and look for a file under the language segment.

Override `AppBase.AssetBase` or `AppBase.RootedImportMap()` to change either.

`@Assets["…"]` written in markup is covered too: `ExtensionsBase` now hides
`ComponentBase.Assets` with a rooted lookup, so `<img src="@Assets["_content/acme/logo.png"]">`
in any component deriving from it (`PageBase`, `PageViewBase`, `PageEditBase`, or
`@inherits ExtensionsBase`) emits `/_content/acme/logo.png` with no change at the call site.
Off-site URLs and fingerprints pass through untouched.

**Requires a recompile, not just a new binary.** Member lookup is resolved by the compiler, so an
assembly still built against `preview.19` keeps binding to the framework's own collection and its
markup keeps the old URLs. Rebuild every project whose components use `@Assets`.

**Not covered:** components on `LayoutComponentBase` or plain `ComponentBase`, and code that
casts to `ComponentBase` before reading `Assets` — hiding is not virtual dispatch. Root those by
hand (`/_content/…` on a Site mounted at `/`).

### Added — short social links: `example.com/instagram`

Nothing to call — every Site publishes them:

```
/facebook   302 → the tenant's Facebook URL     X-Robots-Tag: noindex
/instagram  302 → …
/tiktok     404                                 ← tenant left it blank
/pl/facebook 404                                ← a short link has one address
```

One redirect per named platform, target read from `Tenant.Settings.SocialMedia` at request time —
so a multi-site host serves each brand its own profile, and editing the URL in an admin panel takes
effect without a deployment. A platform the tenant left blank answers `404` rather than redirecting
nowhere. Slugs come from `SocialMediaModel.Platforms`, the same list `All()` walks.

**On by default, not opt-in.** The tenant is already resolved on every request, a platform it left
blank answers `404`, and the routes are ordered last so a page that shares a platform's name wins
outright — verified with a real `/discord` page next to a configured Discord URL: the page renders,
no ambiguous match. Asking a host to opt in would be asking it to repeat a decision it already made
by filling the setting in. Off with `o.Social.Enabled = false`, moved with `o.Social.Prefix`.

**Endpoints, not middleware.** Middleware would run a comparison on every request in the
application to serve a link clicked a few times a day, would be invisible to the endpoint table
every routing diagnostic reads, and — the part that matters — runs *before* routing, so
`/pl/instagram` would redirect too. As an endpoint it inherits the rule that gives `robots.txt` one
address.

`302`, not `301`: the destination is editable configuration, and a permanent redirect to an address
that can change is a promise the site cannot keep. `X-Robots-Tag: noindex` and a five-minute
`Cache-Control`.

**Named platforms only.** A `SocialMedia.Custom` entry gets no short link and cannot: a route must
exist before any tenant is resolved, so a slug typed into an admin panel could only be served by a
catch-all — and a catch-all matches every otherwise-unmatched path, which turns `/pl/typo` from "no
endpoint, render the 404 page" into "a non-page endpoint under a language prefix", answering a bare
empty 404. Custom entries keep working everywhere they already did (`llms.txt`, footers); they are
simply not addresses on this domain.

### Added — `Tenant.Settings.Verification`: ownership tokens

```json
"verification": {
  "Google": "…", "Bing": "…", "Yandex": "…", "Pinterest": "…", "Facebook": "…",
  "Custom": { "ahrefs-site-verification": "…" },
  "AppleAppSiteAssociation": "{ \"applinks\": … }",
  "AppleMerchant": "…"
}
```

Search engines verify a domain with a meta tag, so those need **no configuration at all**: a token
in the tenant is rendered into every page's head, before the declared metas and regardless of the
robots directive — verification has to work on the page a platform happens to fetch, which is not
the page anyone chose. Store the token, not the snippet; the framework writes the tag, so the
`name` cannot be wrong.

Apple does not use meta tags — Universal Links, App Clips and Apple Pay each read a file from a
fixed address, so those are routes. Mapped by default too
(`/.well-known/apple-app-site-association`, `…/apple-developer-merchantid-domain-association`; off
with `o.Verification.Enabled = false`).

Served as `application/json` and `text/plain` respectively, `404` until the tenant supplies the
value. The association document is stored as raw text rather than modelled: the schema is Apple's,
it gains keys between OS releases, and a model here would silently drop what it does not know.
Note that Apple's fetcher does not follow redirects — which is also why these are mapped per Site,
so a mounted panel never answers for the domain.

### Added — `[WebsiteSitemap]` declares languages and a revision date

One declaration, three effects. A static page's languages are known at compile time, so it says
them once and the sitemap, the `robots` directive and the `hreflang` cluster all read the same
thing:

```razor
@page "/terms"
@attribute [WebsiteSitemap(["en-us", "pl-pl"], Change = ChangeFrequency.Yearly, LastModified = "2026-03-01")]
```

```
/en/terms   index …            hreflang: en, pl, x-default    sitemap: yes, with lastmod
/pl/terms   index …            hreflang: en, pl, x-default    sitemap: yes, with lastmod
/de/terms   noindex, follow    no cluster                     sitemap: absent
```

**`string[]`, not `Culture[]`** — forced by the language: attribute arguments must be compile-time
constants, and a value object is `CS0181`. The validation the type would have given is done by the
generator instead, which is strictly better — a squiggle where it is written rather than a silent
narrowing at run time. Two new diagnostics: `ZONITSM0003` for a tag .NET does not know,
`ZONITSM0004` for an unparsable date. Note that `CultureInfo.GetCultureInfo` is *not* the check —
ICU accepts any well-formed tag, so `zz-nope` comes back as a valid "unknown culture"; membership
in the installed set is what actually catches a typo.

**`LastModified` is stated by hand and never guessed.** The build date would mark every untouched
page as fresh on every deployment, and a sitemap whose dates do not survive contact with reality is
one a search engine stops believing — for every URL in it, not just the wrong ones. Unset means the
element is omitted, which is honest.

`PageMeta.Cultures` still exists and still wins: it is the answer for content whose translations
arrive per row, which the attribute cannot know. **Static → attribute, dynamic → `PageMeta` and
`SitemapEntry`.** That is the whole rule.

### Added — `PageWidth` and `[WebsiteWidth]`

Pages declare how wide they want to be; the layout maps it to its design system once, instead of
every page carrying its own container markup.

```razor
@attribute [WebsiteWidth(PageWidth.Reading)]
```

`Narrow`, `Reading`, `Content`, `Wide`, `Full` — named by purpose rather than a t-shirt scale. A
component library offers `ExtraExtraLarge` because it does not know what you are building; a site
framework does. `Reading` earns its place precisely because no size name expresses it: the
constraint is a typographic measure, and it stays right when the pixel values change.

Same mechanism as the layout key — a static attribute applied before the first render, and a
runtime `PageBase.Width` for the rare page whose answer depends on data. Reset on navigation, so a
page never inherits the previous one's width.

### Fixed — a prefixed non-page URL answered a blank 404 instead of the error page

`CultureRouteGate` suppressed status-code re-execution for every non-page endpoint under a language
prefix. The intent was to avoid rendering an HTML error page for a missing stylesheet; the effect
was that `/pl/facebook` — an address a person types or clicks — returned an empty body, while
`/pl/anything-unrouted` right next to it returned the site's real 404. Two adjacent URLs, same
status code, completely different experience, and nothing in the response to explain why.

Suppression is now conditional on the caller not accepting `text/html` — the same `Accept` test the
language redirect already uses. A browser navigation gets the styled page in the URL's own language;
a subresource fetch or an API client still gets an empty 404 and no wasted render. The same rule was
applied to `CultureMiddleware`'s static-extension fast path, where the path shape makes it nearly
always right and "nearly" is exactly why the test belongs on the request instead.

### Fixed — the page heading vanished after every in-app navigation

`PageBase.Dispose` cleared the shared `IPageMetaState` unconditionally. Blazor renders the incoming
component tree and disposes the outgoing one *afterwards*, so on an interactive navigation the new
page had already published its title by the time the old page's teardown wiped it. The teardown now
clears only when the state still holds its own metadata.

The symptom was precise and easy to misread as a styling problem: correct heading on a direct load,
blank after every click inside the app — because only then is there an old page to dispose. It hit
the document title too, not just the dashboard `<h1>`.

### Changed — `Zonit.Dashboard` renders page chrome from what the page already declared

The dashboard's main layout now reads three things a page states anyway, so no page has to carry
the markup:

| | option | default |
| --- | --- | --- |
| content width from `PageWidth` | `Layout.HonourPageWidth` | **on** |
| `<h1>` from `PageMeta.Title` | `Layout.ShowPageTitle` | **on — breaking** |
| breadcrumbs | `Layout.ShowBreadcrumbs` | on (unchanged) |

Width is on by default because it cannot collide: `PageWidth.Content` — what a page gets for saying
nothing — maps to `MaxWidth.False`, exactly what the container was hard-coded to. Only a page that
asks for something else moves. `Content` and `Wide` resolve to the same width here and that is
honest rather than an oversight: a dashboard page is full-bleed by nature, so the distinction the
enum draws for a content site has nothing to separate. The mapping earns its keep at the narrow
end — a settings form that stops being one input stretched across an ultrawide monitor.

The title is **on** by default, which is breaking for a dashboard that already renders its own
headings — those now show two. Deliberate: the correct end state is pages that state a title and
nothing else, and defaulting to off would leave every project one forgotten setting away from never
getting there. `Layout.ShowPageTitle = false` keeps the old behaviour while the markup is removed.

Rendered as a real `<h1>` carrying the theme's own h1 typography, which `DashboardTypography`
already sizes at 1.75rem/600 precisely because MudBlazor's stock h1 is 6rem. Not
`MudText Typo="Typo.h5"`: MudText picks its element from `Typo`, so asking for smaller styling
emits an `<h5>` — and a page whose only heading is an `<h5>` has no document outline for a screen
reader or a crawler.

**Breadcrumbs are hand-written markup, not `MudBreadcrumbs`** — `.zcrumbs` in `dashboard.css`,
the same decision already made for the navigation tree. MudBreadcrumbs renders every crumb as an
`<a>` and decides clickability from a `Disabled` flag rather than from whether there is anywhere to
go, so a section with no landing page and the page you are already on both rendered as links. Now a
crumb without a destination is a `<span>`, the current one carries `aria-current="page"`, and the
separator is a CSS chevron rather than a body-weight slash. Long titles truncate instead of wrapping
the trail onto a second line.

**Chrome text is translated where it renders.** The dashboard's `<h1>` and its breadcrumbs now go
through `ICultureProvider`, so a page states the raw English string — which *is* the translation
key in this framework — and never wraps it in `T(…)`. The SEO layer already did this for the
document title; the heading skipping it would have printed English inside an otherwise translated
page, and only on the dashboard.

**Breadcrumbs stay explicit.** A page declares `ShowBreadcrumbs` and `Breadcrumbs`; the dashboard
only renders them. Deriving a trail from the navigation tree was tried and reverted — the menu
knows where a page sits in the *menu*, which is not the same question as where it sits in the
content, and a page reachable from two places has no single answer. One fix went in: a crumb with
no `Href` is now marked disabled, because MudBreadcrumbs decides clickability from that flag rather
than from a null href and was rendering `<a href="">` — a link to the page you are already on.

`.zonit/extensions/website/layouts.md` gains a section on implementing this in a custom layout,
including the `OnChange` subscription a runtime width change needs to repaint.

### Added — `PageMeta.Cultures`: content that is not translated everywhere

Content translated per item arrives unevenly — a signal exists in eight of ten languages. The Site
still routes `/cs/signals/x`, the page still renders with its fallback rendition and a notice, and
the same English text now answers at three addresses, each claiming through `hreflang` to be a
distinct language version. That is a claim a crawler can check and find false.

```csharp
protected override async Task OnInitializedAsync(CancellationToken token)
{
    _signal = await _signals.GetAsync(Id, token);
    Meta.Cultures = _signal.Translations.Keys.Select(c => new Culture(c)).ToArray();
}
```

One declaration, two consequences that cannot drift apart:

- rendering in a language outside the set is `noindex, follow` — the fallback page stays reachable
  and its links crawlable, it is just not offered as a result;
- the `hreflang` cluster on the versions that *do* exist lists only those. This is the half that is
  easy to miss: a cluster naming a version that answers `noindex` is discarded whole, so without
  the filter the eight real translations lose their clustering because of the two missing ones.

Verified: with content in `en` + `pl` on a three-language Site, `/en/` and `/pl/` are indexable and
cluster `[en, pl, x-default]`; `/de/` is `noindex, follow` with no cluster at all.

`Meta.NoIndex = true` remains the blunt form for a page that should never be a result regardless of
language. `Meta.Robots` still overrides both.

### Breaking — `SitemapEntry.Cultures` moved to the front and changed type

One way to declare it, not two. The languages come first because they scope everything after them —
they decide which files the entry appears in at all, which is not the same kind of fact as
`Priority`, and as a trailing optional it read like one:

```csharp
// content translated per item
yield return new SitemapEntry(
    signal.Translations.Keys.Select(c => new Culture(c)).ToArray(),
    $"/signals/{day:yyyy-MM-dd}/{signal.Id}",
    LastModified: signal.ClosedAt ?? signal.CreatedAt);

// literal set
yield return new SitemapEntry(["en-us", "pl-pl"], "/about/press-kit");

// everywhere — no ceremony
yield return new SitemapEntry("/about");
```

`IReadOnlyList<Culture>`, not `IReadOnlyList<string>`. `PageMeta.Cultures` answers the same question
for the rendered page and was already typed; one typed and one not is how the two drift apart, and
they must be fed from the same place. The value object converts from a string literal implicitly, so
collection expressions need nothing extra.

The two constructors deliberately share parameter *names*, capitals included, so `LastModified:`
means the same thing in both. The first draft used camelCase in the second constructor and the
mismatch surfaced as an overload-resolution error pointing two arguments away from the cause.

**This is a binary break, and it fails loudly.** An assembly compiled against `preview.19` throws
`MissingMethodException` naming the old signature the first time its source is walked — one stale
plug-in takes the whole `/sitemap.xml` to 500 rather than silently dropping its URLs. Rebuild every
project that implements `ISitemapSource`.

### Changed — one sitemap file per language, and the `hreflang` cluster left to the page

Two independent changes to `SitemapOptions`, both aimed at the same symptom: on a prefixed Site the
sitemap grew as the square of the language count.

**`GroupByCulture` (new, default `true`).** Parts are now named `/sitemap/news-pl-1.xml` instead of
`/sitemap/news-1.xml`. Search Console reports index coverage *per submitted file*, so a combined
sitemap answers "20 000 URLs, 14 000 indexed" — which names no problem — while split by language it
answers "de 400/400, pl 380/400, bg 12/400", which names one. It also stabilises file identity:
ungrouped, adding a page shifts every later entry across part boundaries and every part changes;
grouped, a page added in Polish rewrites the Polish parts only. A language a source contributes
nothing to produces no file at all.

Streaming is preserved — one writer stays open per language rather than the source being walked
once per language, since a source is a database query. Peak memory is `languages × current part`;
lower `MaxBytesPerFile` on a very large multilingual source rather than raising it.

**`Alternates` (new, default `false`) — breaking.** The `xhtml:link` cluster is no longer written
into the sitemap. Sitemap and HTML are alternative ways to declare the same thing, and this package
already emits the HTML form on every indexable page: complete, reciprocal by construction (one
policy generates every page's cluster, so no page can disagree with another), and including
`x-default`, which the sitemap form never had. Declaring it twice added no signal and cost a
square — measured here, 1 000 pages in 20 languages is 400 000 link elements and ~38 MB against a
50 MB protocol ceiling; without them, 1.8 MB. Set `Alternates = true` if the shell was replaced
with one that does not render `PageHead`.

**Partial translations were already supported and are now documented.** `SitemapEntry.Cultures`
takes the languages an entry actually exists in — read it from wherever the page reads its
translations:

```csharp
yield return new SitemapEntry(
    $"/signals/{day:yyyy-MM-dd}/{signal.Id}",
    LastModified: signal.ClosedAt ?? signal.CreatedAt,
    Cultures: signal.Translations.Keys);
```

An entry translated into English and Polish is listed in those two files and absent from the German
one; an empty list drops it everywhere; tags outside the Site's indexed set are ignored, so a stale
row cannot conjure a language the Site does not serve. When `Alternates` is on, the cluster is
built from the languages that exist rather than the Site's full list — a cluster naming a version
that does not answer is discarded whole by search engines, taking the working languages with it.

### Fixed — the error page lost the language and emitted an impossible canonical

`UseStatusCodePagesWithReExecute` and `UseExceptionHandler` replay the request with the error route
in `Request.Path` — but with `Request.PathBase` still carrying what the first pass moved into it.
The middleware resolved from scratch on that second pass and was wrong twice, silently:

- the culture segment was no longer in `Path`, so `/pl/missing` looked unprefixed and a Polish
  visitor's 404 rendered in English (`<html lang="en-US">` under `<base href="/pl/">`);
- `PathBase` was then read as the mount, so `SitePathBase` became `/pl` and every URL built on top
  of it gained a second language segment — the canonical came out as `/pl/en/not-found/404`, an
  address that cannot exist.

The first pass already resolved all of this. The second now reuses it: same culture, same
`PathBase`, feature re-pointed at the error route. `/pl/missing`, `/de/missing` and `/missing` are
now the same page in three languages instead of three different documents.

**An error render also emits no canonical and no cluster.** A canonical asserts that content lives
at a URL; on a 404 there is no content, and the address it stands in for does not exist. Pointing
it at a real page invites consolidation onto that page, and pointing it at the error route
advertises the error route as content. The page is `noindex, follow` — which already suppressed
`hreflang`, `x-default` and structured data — and the canonical is now withheld too. Nothing in a
page's own declaration can know it is being rendered for a failed address; the pipeline can, so the
decision is made there.

### Fixed — `/pl/signals/` rendered next to `/pl/signals`, each claiming to be canonical

A trailing slash was invisible to the canonical comparison, so both spellings rendered — and each
emitted *itself* as canonical, so they were not even competing for one index entry; both were
claiming it. Trailing slashes now fold into the same comparison as the culture spelling:
`/pl/signals/` and `/pl/signals///` answer `301 → /pl/signals`, query preserved. The language root
keeps its slash (`/pl/`), which is what `PathBase + Path` reconstruct to. Unprefixed Sites get the
same rule for browser-shaped requests (GET/HEAD, not `/_*`, not an error re-execution), and the
unprefixed redirect normalizes before building its target so `/signals/` reaches `/pl/signals` in
one hop, not two.

### Fixed — `HEAD` on `robots.txt` / `llms.txt` / `sitemap*.xml` answered 404

`MapGet` registers GET alone; an unmatched HEAD does not become 405 — it falls off the endpoint
table and reads as "this site has no robots.txt" to every link checker and uptime probe that HEADs
before it GETs. All four endpoints now register GET and HEAD; Kestrel discards the body on HEAD by
itself. (HEAD on *pages* still answers 404 — that is `MapRazorComponents`, upstream.)

### Fixed — `.avif` and `.webmanifest` missing from the static-extension list

Both fell through to the page pipeline, so under a language prefix they split-and-served — the
exact duplicate the 404 rule exists to prevent, surviving on two file types. Added to
`WebsiteRequestFilter`.

`AssetPaths` also gained `Versioned(path)` — hiding `ComponentBase.Assets` hid the collection the
`AssetVersioning.Versioned` extension binds to, so `@Assets.Versioned(…)` would have stopped
compiling in exactly the components the hiding covers. The result is rooted like the indexer's.

### Fixed — `llms.txt` answered 404 on a Site whose pages all declared themselves

`Llms.Enabled` was only ever set by `AddLink`, so a Site relying on `[WebsiteLlms]` — the shape the
attribute exists to encourage — had plenty to say and returned 404 saying it. The endpoint now also
counts declared pages.

### Fixed — `schema.org` `sameAs` listed 6 of 12 social platforms

`SchemaComposer` enumerated its own subset, so Reddit, Twitch, Threads, Discord, Pinterest and
Snapchat were filled in by the tenant and silently dropped from structured data. Both callers now
go through `SocialMediaModel.All()`; the list exists once.

### Added — `SocialMediaSetting.Custom`

Named properties cover the twelve platforms worth a first-class name. Anything else — a Facebook
group, a community forum, a status page — goes in `Custom` as label → URL:

```json
"SocialMedia": {
  "Facebook": "https://www.facebook.com/acme/",
  "Custom": { "Facebook group": "https://www.facebook.com/groups/acme/" }
}
```

`All()` enumerates named entries then custom ones; `All(includeCustom: false)` is what `sameAs`
uses. Custom links stay out of structured data on purpose: `sameAs` asserts *this page identifies
this organisation*, which is true of a profile and not of a status page.

### Added — `llms.txt` gained a languages line and an `## Optional` section

```
Available in 3 languages — prefix any path with the language segment: /en/, /pl/, /de/.
An unprefixed path serves the reader's own language.

## Optional
- [Sitemap](https://example.com/sitemap.xml): every indexable URL, with per-language alternates.
- [Facebook](https://www.facebook.com/acme/)
```

The languages line is the one fact an agent cannot derive by reading a page — the `hreflang`
cluster sits in the head of pages it has not fetched, and the prefix shape is policy, not a link.
`## Optional` is the convention's marker for material to skip when context is short, which is where
social profiles belong: they answer questions about identity, not about the product.

### Changed — `robots.txt` and `llms.txt` send `Cache-Control: public, max-age=3600`

`llms.txt` is not crawled on a schedule; it is pulled on demand by agent tooling (IDE assistants,
MCP servers) that may re-read it per session or per question, and the header is the only way to
tell it not to. One hour matches the sitemap's regeneration window, so the two never disagree about
how fresh the Site claims to be. Nothing is cached server-side — generation is a `StringBuilder`
over an in-memory registry.

---

## 10.0.0-preview.18 — 2026-08-10

### Changed — `Zonit.Extensions.Website.Sitemaps` is gone; it is part of the kernel

The package could never work on its own — it needs `ICurrentSite`, the culture policy and the
localized-route table — so "a package for people who only want sitemaps" described nothing that
could exist. Meanwhile the split cost a package to forget, a version to skew, and made
`robots.txt` conditional on installing it. Sitemaps, robots and llms are web-only concerns, unlike
`Cultures` or `Tenants`, which is what makes the kernel their right home.

- **Breaking.** Remove the `Zonit.Extensions.Website.Sitemaps` `PackageReference`. Namespaces are
  unchanged (`Zonit.Extensions.Website.Sitemaps`), so `using` directives keep compiling.
- `AddSitemap()` now runs inside `AddWebsite()`. Call it explicitly only to change the generation
  limits or the cache duration.
- The package is withdrawn at `10.0.0-preview.17`.

### Added — `[WebsiteSitemap]` and `[WebsiteLlms]`, collected at build time

Both carry the `Website` prefix on purpose: typing `Webs` in an editor lists every attribute this
package contributes, next to `WebsiteMode` and `WebsiteHydrator`. An unprefixed `[Sitemap]` would
also collide with the `WebsiteSitemap` class name projects commonly give their `ISitemapSource`.

```csharp
[Route(Route)]
[WebsiteSitemap(Change = ChangeFrequency.Monthly, Priority = 0.8)]
[WebsiteLlms("Settled outcomes for every signal — the source for hit-rate questions.")]
public sealed partial class Signals : PageBase { public const string Route = "/signals"; }
```

Two attributes, because they answer different questions: a sitemap is an inventory of everything
worth crawling, `llms.txt` is a briefing of the handful of pages that explain what the site is.
Most pages want only the first.

**Opt-in.** A page is published because someone wrote `[WebsiteSitemap]`. The opt-out default reads as
safer and is not — its failure mode is a page written in a hurry being *advertised to search
engines* before anyone decided it should be public. Forgetting the attribute costs a listing and
shows up in Search Console; forgetting to remove one publishes something.

**Collected by a source generator, not at start-up.** The set of static pages in an assembly is
fixed the moment it compiles; rediscovering it by reflection each run costs start-up time,
produces the same answer every time, and is opaque to trimming. `SitemapPageGenerator` emits an
array literal and a `[ModuleInitializer]` that hands it to `StaticPageRegistry`.

It reads two shapes: `@page` + `@attribute [WebsiteSitemap]` out of the `.razor` text (the Razor SDK puts
every `.razor` into `AdditionalFiles`), and `[Route(...)]` + `[WebsiteSitemap]` off the C# symbol — where
`[Route(Route)]` against a `const string` resolves to its value, which a text parser could not do.
A generator cannot see another generator's output, so the `[Route]` the Razor compiler emits is
invisible here; that is why the template is parsed rather than the generated class.

**Parameterised routes warn at build time.** `ZONITSM0001` names the page: a route template is not
a URL and cannot go into the XML. `ZONITSM0002` covers an attribute with no route in sight.

- Static pages are served by a built-in `ISitemapSource` scoped to the areas the Site mounts, so
  a host running a public site and an admin panel publishes different sitemaps. The hand-written
  three-entry source every project used to carry is now the attributes themselves.
- `[WebsiteLlms]` entries merge with `x.Llms.AddLink(...)`, grouped by `Section`.
- `Site.About` (tenant) — what the site *is*, in prose, for `llms.txt`. Separate from
  `MetaDescription`, which is a 160-character snippet written to earn a click and the wrong text
  for an agent deciding whether the site can answer a question at all.
- `ChangeFrequency.Unset` is new and is now the zero value.

### Removed — the `[Seo]` attribute and the `Crawl` enum

Both existed for a day. `Crawl` modelled four states only because the sitemap was opt-out; with
opt-in, "not in the sitemap" is simply the default and the enum has nothing left to say.
`noindex` stays on `PageMeta.NoIndex`, a `Disallow` stays on `x.Robots.Disallow(...)`, and
`[Authorize]` / `[RequirePermission]` / `[RequireRole]` still imply `noindex` — see `PageIndexing`.


### Added — eight languages in `Zonit.Extensions.Cultures`

`bg-bg` Bulgarian · `bn-bd` Bengali · `el-gr` Greek · `et-ee` Estonian · `lt-lt` Lithuanian ·
`lv-lv` Latvian · `mt-mt` Maltese · `ro-ro` Romanian. Registry goes 17 → 25, and all eight are
added to `CultureOption.SupportedCultures`.

This matters more than a list of tags because `ILanguageProvider.GetByCode` **never fails**: a tag
outside the registry silently resolves to the English model, so a picker configured with `ro-ro`
before this release rendered an entry labelled "English" with an American flag and no warning
anywhere. Each new model ships its own inline SVG flag and a real `NativeName`.

### Fixed — `AlternativeCodes` was documented but never read

`LanguageModel.AlternativeCodes` has always said resolution goes "exact code, then primary subtag,
then anything in `AlternativeCodes`". `LanguageService` only ever consulted the first two — a model
declaring an alias got nothing. Aliases now fold into the exact-match index, which is the order the
contract always claimed.

### Fixed — which regional variant owns a bare subtag was decided by hash order

The primary-subtag index (`en` → some `en-*`) was built by enumerating a `FrozenDictionary`, which
guarantees no ordering. With one variant per language that was invisible; the moment a second
arrives — `en-gb` beside `en-us`, `es-mx` beside `es-es` — which one a bare `en` resolves to would
have been decided by hash layout: stable within a build, silently different after adding an
unrelated entry, and invisible in review. The registry is now an explicitly ordered array and first
declaration wins.

### Documentation

- `CHANGELOG.md` now ships **inside the package** and installs into a consumer's `.zonit/` tree as
  `changelog.md`. An assistant working in a consumer repository could see the current API surface
  and the consumer's code, but nothing about which release moved what — so "is this new, renamed,
  or gone?" was unanswerable without leaving the repository. Packed from the repo file, so there
  is one changelog and no copy to drift.
- `sitemaps.md` moved from its own area into `website/`, and now documents the attributes, the
  `Crawl`-free model, the generator diagnostics and the authorization rule.

### Fixed

- **`hreflang` and `x-default` would have disappeared from every page.** `SeoDocumentBuilder`
  inferred indexability from `robots is null`, which held only while the indexable case emitted no
  tag. The positive default introduced in this same release made every page look non-indexable, so
  the whole alternates cluster was suppressed — silently, with valid HTML and no error. It now
  tests the directive's content.
- The AI-context installer shipped two broken paths: `seo.md` and `document.md` had their
  directory separators stripped (`..Instructionextensionswebsiteseo.md`), so neither doc ever
  installed into a consumer repository.

### Changed — robots, sitemap and llms are now one subsystem

`robots.txt` and `llms.txt` moved out of the kernel into **`Zonit.Extensions.Website.Sitemaps`**,
joining `sitemap.xml` under a single options tree. The three files are one statement in three
formats and only work if they agree: `robots.txt` has to name the sitemap's real address, and
neither may contradict the culture policy about which languages are indexed. Configured
separately, that agreement was a convention the host maintained by hand — and the failure is
silent, because a `robots.txt` naming a sitemap that moved is a *valid file* crawlers simply
believe.

```csharp
app.UseWebsite("/", o => o.Indexing(x =>
{
    x.Robots.Disallow("/search");
    x.Llms.Summary = "…";
    x.Llms.AddLink("Docs", "/docs", "API reference — for parameter-level questions.");
}));
```

- **Breaking.** `SiteOptions.Robots` is gone. `o.Robots.Disallow/Allow` → `x.Robots.…`;
  `o.Robots.Summary` → `x.Llms.Summary`; `o.Robots.AddLlmsLink(…)` → `x.Llms.AddLink(…)`;
  `o.Robots.Sitemap("/sitemap.xml")` → **delete it**, `Indexing()` derives it; and
  `o.MapEndpoints(ep => ep.MapSitemap())` → **delete it**, `Indexing()` maps it.
- **Breaking.** A Site that never calls `Indexing()` no longer serves `robots.txt`. It used to be
  mapped by the kernel for every mount.
- `ICurrentSite.Indexable` is new and public — the resolved verdict, read per request so a
  configuration reload reaches a running process. It exists so packages outside the kernel can
  agree with the pipeline instead of re-deriving the rule.
- `MapSitemap()` remains, for the rare Site that publishes a sitemap `robots.txt` must not name.

### Changed — pages now emit a positive `robots` directive

The normal case used to emit no tag, on the grounds that `index, follow` is what a crawler assumes.
It now emits `index, follow, max-image-preview:large, max-snippet:-1, max-video-preview:-1`. The
first half is indeed redundant; the three limits are not — they default to conservative values, so
a site that said nothing was opting into a smaller SERP presentation without meaning to.
`max-image-preview:large` is what makes a result eligible for the large image thumbnail. It also
removes a real ambiguity: "no tag" and "the head renderer never ran" look identical in view-source.

`PageMeta.Robots` is new — a string that replaces the directive outright (`""` emits no tag). Site
level still wins: a closed Site, or a language kept out of the index, cannot be talked into
`index` by a page.

### Added

- **`IWebsiteArea.ConfigureDocument(IDocumentAssets)`** — an area declares its own stylesheets,
  scripts, preconnects, metas and head / body-end components, and they are appended to the
  document shell of every Site that mounts it. Mounting an area is now the whole installation;
  the host shell stops being a manifest of what is installed.
- **`IDocumentAssets`** — the append-only subset of `DocumentOptions` handed to areas.
  `Favicon`, `DefaultLayoutKey`, `ImportMap` and `ScopedStyles` stay Site-wide decisions, so a
  plug-in cannot silently win one by mount order.
- **`DocumentOptions.ScopedCssBundleName`** — states the scoped-CSS bundle's real file name.
  `AppBase` derives it from `ApplicationName`, which stops matching the moment a host renames
  `PackageId` (the bundle is emitted as `$(PackageId).styles.css`) — and the symptom is every
  `*.razor.css` in the solution silently going inert. A configured name the manifest does not
  know now logs a warning, since unlike the derived one it can never legitimately be absent.

Contributions run once per mount, after the Site's own declarations, in area registration order —
so base sheets belong on `SiteOptions.Document` and an area's sheet cascades over them.
Default-implemented, so no existing area needs a change.

> Note on numbering: the section below is headed `preview.14` but covers everything released
> across `.14` through `.17`. The entries are accurate; the header is not.

---

## 10.0.0-preview.14 — 2026-08-09

Public-web release: a Site can now be a correctly indexable multilingual website without the host
writing SEO code. Full detail and migration steps in
[Docs/RELEASE-NOTES-10.0.0-preview.14.md](Docs/RELEASE-NOTES-10.0.0-preview.14.md).

### Added

- **Culture in the URL**, per mount. `SiteOptions.Cultures.Strategy` = `None` (default) or
  `Prefix`; `Format` = `Short` (`/pl/`) or `Full` (`/pl-pl/`), degrading per-language when a
  primary subtag is ambiguous. One canonical address per page, enforced with 301s.
- **`AppBase` / `WebsiteApp`** — a complete document shell. `app.UseWebsite("/", o => …)` with no
  type argument needs no `App.razor` at all. Extend via `SiteOptions.Document`, head/body
  components, or virtuals.
- **`WebsiteMode.Static`** — server rendering plus enhanced navigation, no circuit.
- **`PageMeta`** on `PageBase` — title, description, image, `NoIndex`, canonical, per-culture
  alternates, structured data. Emitted by `PageHead` through `HeadOutlet`.
- **Structured data (JSON-LD)** under `Seo/Schema/`, derived from state the framework already
  holds; a page adds only what inference cannot know.
- **Generated `robots.txt` and `llms.txt`** per Site, derived from live indexability.
- **`Zonit.Extensions.Website.Sitemaps`** (new package) — `ISitemapSource` registered by the area
  that owns the content; the package owns culture expansion, `hreflang`, both size limits, parts,
  the index and caching.
- **`AreaRoute`** on `IWebsiteArea.Routes` — routes whose path differs per language.
- **`CultureSwitcherBase` / `ThemeSwitcherBase`** — behaviour without markup.
- **Client-side appearance system** — `data-theme` stamped before first paint; the scheme never
  reaches the server, so HTML stays cacheable.
- **`Website` configuration section** — per-mount `Indexable` and `IndexedCultures`, hot-reloaded.
- Tenant settings: `Site.CanonicalUrl`, `Site.SocialImageUrl`, `Site.TitlePosition`,
  `Site.TitleSeparator`, `Theme.ColorScheme`.
- **Site-wide metadata defaults.** A page that declares nothing still renders a complete head:
  `Title` → tenant site title, `Description` → tenant meta description, `Image` → tenant
  `SocialImageUrl`, and `theme-color` is derived from `Theme.PrimaryColor` (an explicit
  `Document.AddMeta("theme-color", …)` still wins). See `seo.md` for which layer owns which
  default and why.
- `ICurrentSite` exposes `Appearance`, `Document`, `Mode`, `UrlPolicy`, `LocalizedRoutes`.
- **`NavItem.External` / `LinkModel.External`** (`Url`) for destinations outside the site, plus
  `ToHref()` and `IsMatchable()` extensions that renderers funnel through.
- **Automatic translation** of navigation titles and tooltips, and of `PageMeta.Title` /
  `Description`. Opt out per node with `Translate = false`.
- MudBlazor 9.8.0.

### Changed

- **`TenantMiddleware` now runs before `CultureMiddleware`** and before routing, so culture
  resolution can read `Tenant.Settings.Site.Language`. Resolution order is URL prefix → cookie →
  `Accept-Language` → tenant language → `CultureOption.DefaultCulture`.
- The culture cookie is `lang` (was `Culture`), and carries no product name.
- `ZonitRouteView` renders the document head for every routed page and gained `DefaultLayoutKey`.
- `UseDashboard` pins `Indexable = false` and `Cultures.Strategy = None`.
- Page endpoint discovery always includes the entry assembly.

### Fixed

- `/pl` (language root without a trailing slash) 404'd; now 301s to `/pl/`.
- Responses varying by cookie or `Accept-Language` carried no `Vary` header, so a shared cache
  could serve one visitor's language to the next.
- **Every relative asset 404'd on a culture-prefixed Site**, including Blazor's own framework
  script. `<base href>` is `/pl/`, so a relative `src="_framework/blazor.web.js"` makes the
  browser request `/pl/_framework/blazor.web.js` — and `CultureMiddleware` returned early for
  static-looking paths *before* moving the segment into `PathBase`, so the static-asset endpoint
  never saw a route it knew. Stylesheets, scripts and the framework bundle all failed silently on
  every prefixed page. The skip now suppresses only the culture *work* (resolution, cookie,
  feature, redirects); the path split always runs. A mount prefix was never affected, because
  `UsePathBase` is real middleware that runs unconditionally.
- A Site mounted with the non-generic `UseWebsite` and no areas produced zero page endpoints.
- `UrlPath.ToHref()` rendered the site root (`"/"`) as `href=""`, which means "this exact URL",
  not "the base" — a Home link went nowhere. It renders `"./"` now. An *empty* `UrlPath` still
  renders `href=""`, which is what a non-clickable breadcrumb wants.
- `CultureSwitcherBase` listed languages from `ICultureState.Supported`, whose models resolve
  through the seventeen-entry `ILanguageProvider` registry — a configured tag outside it silently
  collapsed onto a neighbour, so a site supporting both `pt-pt` and `pt-br` showed two identical
  "português (Portugal)" entries pointing at `/pt-pt/` and Brazilian Portuguese was unreachable
  from the switcher. It iterates the configured allow-list now and uses the registry only for the
  flag.
- `Zonit.Documents` emitted its own `<title>` before `<HeadOutlet />`, which after this release
  would have won over the composed one and frozen every page on the site name.
- `AppBase` now logs a warning (once per URL) when a declared asset asked for a fingerprint and
  the manifest did not recognise the key — previously that failure was completely silent and cost
  the file its cache-busting.

### Breaking

- `PageBase.Meta` is no longer virtual — override `Metadata()`.
- `SiteOptions.Cultures.LocalizeRoute(...)` removed; declare `AreaRoute.Localize(...)` on the area.
- `AppearanceOptions.Default` removed — the default scheme is `Tenant.Settings.Theme.ColorScheme`.
- Removed as redundant: `Cultures.RedirectUnprefixed`, `Appearance.SetColorScheme`,
  `SiteOptions.CanonicalOrigin`.
- `WebsiteMountRegistry.MountSnapshot` gained members (positional record).
- `NavItem`, `NavGroup` and `LinkModel` are now `record`s — source-compatible for construction and
  reads; they gain value equality and `with`.
- Dashboard cookies renamed: `zonit.dashboard.theme` / `.mode` / `.system-dark` →
  `ui.theme` / `ui.mode` / `ui.scheme`. Each user's stored theme preference resets once.

### Dashboard now builds on the Website kernel

`Zonit.Dashboard` stopped hand-writing what the framework provides. Behaviour is unchanged; the
code that produced it is not.

- `DashboardApp.razor` (186 lines of hand-written document) → `DashboardApp : AppBase` (one
  override, for the router). `<base href>`, the scoped-CSS bundle, `ImportMap`, `HeadOutlet`, the
  state bridge and the framework script all come from `AppBase`.
- Dashboard assets are **declared** on `SiteOptions.Document` in `DashboardSiteOptions`
  (MudBlazor CSS/JS, Roboto, dashboard chrome) instead of written into markup.
  `DashboardHead` and `Connection` are registered as head / body-end components.
- `Routes.razor` reads `ICurrentSite.Areas` instead of a dashboard-local registry. It survives
  only because its 403 panel is MudBlazor markup, which the kernel does not reference.
- `DashboardMountRegistry` lost `Assemblies` and `ForMount()` — it keeps only genuinely
  dashboard-specific per-mount data. **Breaking** for anything calling `Register(...)` with the
  old six-argument shape.
- `Appearance.Enabled = false` on a dashboard mount: MudBlazor resolves its palette server-side
  and needs the opposite handshake to the framework's client-side one.
- No occurrence of the framework name is left in a rendered dashboard page. RCL assets moved to
  `_content/ui/` (`StaticWebAssetBasePath`), `zonit-dashboard.css` → `dashboard.css`,
  `zonit-reconnect-*` classes → `reconnect-*`. **Breaking** for anything referencing
  `_content/Zonit.Dashboard/…`.

---

## 10.0.0-preview.13 and earlier

See the `Docs/RELEASE-NOTES-*.md` files; the most recent authored one is
[10.0.0-preview.10](Docs/RELEASE-NOTES-10.0.0-preview.10.md).
