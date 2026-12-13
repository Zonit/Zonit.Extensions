---
description: "UserAgent: the normalized User-Agent header (lenient FromHeader vs strict TryCreate, 512 chars), and GetInfo() — device, OS family, browser and major version, in-app browser, WebView and self-declared bots — scanned on demand without allocating."
---

# UserAgent

`UserAgent` is a `readonly struct` in namespace `Zonit.Extensions`. Nothing to register. It holds an HTTP
`User-Agent` header as normalized text of at most 512 characters — **the header only, never a parsed
result**. `GetInfo()` reads device, OS, browser, in-app browser and bot from it whenever you ask.

```csharp
var ua = UserAgent.FromHeader(httpContext.Request.Headers.UserAgent);   // never throws
var info = ua.GetInfo();

info.Device;           // UserAgentDevice.Mobile
info.Os;               // UserAgentOs.Android
info.Browser;          // "Chrome"      — "" when not recognized, never null
info.BrowserVersion;   // 131           — major only, null when unknown
info.App;              // "Instagram"   — the in-app browser, or null
info.Bot;              // "Googlebot"   — or null; info.IsBot
info.IsWebView;        // true inside an app's embedded browser
```

## Read this first

- **Two ways in, on purpose.** `UserAgent.FromHeader(string?)` is the lenient entry point for raw input:
  it normalizes anything and never fails. The constructor, `Create`, `TryCreate` and `Parse`/`TryParse`
  are strict: they accept only text that is already normalized and do **not** trim or repair it —
  `UserAgent.TryCreate(" Mozilla/5.0", out _)` is false. A request header always goes through
  `FromHeader`.
- **There is no implicit conversion from `string`.** A raw header needs `FromHeader` and a stored value
  needs `TryCreate`; a conversion would have to pick one silently. `string s = ua;` works (it is
  `ua.Value`).
- **Store the header, parse on read.** Nothing parsed is persisted or cached. Scanning is cheaper than
  decoding a stored blob, and old rows benefit from every scanner improvement (a new bot, a new in-app
  browser) without a migration. There is no `UserAgentInfo` column to add.
- **Only what browsers still say reliably.** Browsers now reduce their user agent (Chrome sends
  `Android 10; K` and `Windows NT 10.0` whatever the real version and model). So there is no OS version,
  no device model and no minor browser version — only the fields below.
- **Only self-declared bots are found.** `Bot` is set when the user agent names a bot. A scraper sending
  Chrome's user agent is not a bot here; that needs behavioural signals, not a header.
- **An absent header is not a bot either.** `UserAgent.Empty.GetInfo()` is `default(UserAgentInfo)`
  (`IsBot` false). If a missing header should count as automated traffic, test `!ua.HasValue` yourself.
- **An iPad in desktop mode reads as a Mac.** That is the iPadOS default: Safari sends exactly the macOS
  user agent, so `Os` is `UserAgentOs.MacOS` and `Device` is `UserAgentDevice.Desktop`. Only an iPad in
  mobile mode (or an app's WebView) reports `IOS` / `Tablet`.

## The normalized form

A normalized value is **1–512 characters, printable ASCII only (`U+0020`–`U+007E`), neither starting nor
ending with a space**. That is the whole rule: interior spaces are kept as sent, case is kept.

`FromHeader` produces it in this order:

1. trim surrounding whitespace (Unicode whitespace, so `U+00A0` and `U+3000` too);
2. remove control characters — C0 (including CR, LF, TAB and NUL), DEL and C1 — so a header cannot carry a
   line break into a log line;
3. replace every other non-ASCII character with `?`, one per code point (an emoji is one `?`);
4. cut at `UserAgent.MaxLength` (512) characters;
5. trim spaces left exposed at either end (by a removed control character or by the cut).

If nothing is left, the result is `UserAgent.Empty`. `FromHeader` is **idempotent**: a value that is
already normalized comes back unchanged, as the same string instance, without allocating. That is why it
is also the right read-side conversion for JSON and EF Core.

| Call | Input that is not normalized |
|---|---|
| `UserAgent.FromHeader(string?)` | normalized; null, blank or nothing printable → `Empty` |
| `new UserAgent(string)` / `UserAgent.Create(string)` | `ArgumentException` (`ArgumentNullException` for null) |
| `UserAgent.TryCreate(string?, out UserAgent)` | `false`, `Empty` |
| `UserAgent.TryParse(string? / ReadOnlySpan<char>, null, out UserAgent)` | `false`, `Empty` |
| `UserAgent.Parse(string / ReadOnlySpan<char>, null)` | `FormatException` |
| `UserAgent.IsValid(string?)` | `false` |

`MinLength` is 1 and `MaxLength` is 512. Equality and ordering are ordinal on `Value`; `Empty` sorts first.

## What `GetInfo()` reports

`GetInfo()` returns a `UserAgentInfo` (`readonly record struct`). Each field is read from what the client
declares, independently of the others: Googlebot's smartphone crawler reports `Android`, `Mobile` and
`Chrome` **and** `Bot = "Googlebot"`. Check `IsBot` before you count a visit as a person.

| Field | Type | Values |
|---|---|---|
| `Device` | `UserAgentDevice` | `Unknown`, `Desktop`, `Mobile`, `Tablet` |
| `Os` | `UserAgentOs` | `Unknown`, `Windows`, `MacOS`, `IOS`, `Android`, `Linux`, `ChromeOS` — family only |
| `Browser` | `string` | `"Chrome"`, `"Edge"`, `"Firefox"`, `"Safari"`, `"Opera"`, `"Opera Mini"`, `"Samsung Internet"`, `"Yandex Browser"`, `"Vivaldi"`, `"UC Browser"`, `"DuckDuckGo"`, `"Internet Explorer"`; **`""`** when not recognized |
| `BrowserVersion` | `int?` | major version (`131` for `Chrome/131.0.0.0`), null when unknown |
| `App` | `string?` | `"Facebook"`, `"Messenger"`, `"Instagram"`, `"TikTok"`, `"LinkedIn"`, `"Snapchat"`, `"Pinterest"`, `"Twitter"`, `"WeChat"`, `"LINE"`, `"Google"` (the Google app); null |
| `Bot` | `string?` | the bot's own name; null when it does not declare one |
| `IsBot` | `bool` | `Bot is not null` |
| `IsWebView` | `bool` | an embedded browser (see below) |

`default(UserAgentInfo)` — what `Empty` gives — is `Unknown`/`Unknown`, `Browser == ""`, the rest null or
false. `Browser` is never null, even on `default`.

**Device and OS.** Read from the first comment, `(Windows NT 10.0; Win64; x64)`. iPhone and iPod are
`Mobile`, iPad is `Tablet`. Android is `Mobile` when the user agent says `Mobile` and `Tablet` when it does
not — Chrome's convention; Firefox says `Tablet` outright. Windows, macOS, ChromeOS and Linux are `Desktop`.
`Linux` means a desktop distribution: Android and ChromeOS report as themselves. BSD, Tizen, KaiOS and
consoles other than Xbox are `UserAgentOs.Unknown`.

**Browser.** Edge, Opera, Samsung Internet, Yandex, Vivaldi, UC Browser and DuckDuckGo all also send
`Chrome/` (and Chrome sends `Safari/`), so the specific token wins over the generic one whatever its
position. Chrome, Firefox and Edge on iOS report their own family (`CriOS`, `FxiOS`, `EdgiOS`) although
every iOS browser is WebKit. Safari is `Version/` plus `Safari/` on an Apple OS with no other browser
token. Brave and Arc send Chrome's user agent and read as `"Chrome"`. An unrecognized browser — and a
user agent with no browser at all, such as `curl/8.4.0` — gives `""`, not `"Other"` or `"Unknown"`: test
it with `string.IsNullOrEmpty`, and choose the label your UI shows.

**In-app browsers and WebViews.** `App` names the app from its own token (`[FBAN/…]`, `Instagram 312.0`,
`musical_ly_…`, `[LinkedInApp]`, …). `IsWebView` is true when `App` is set, for an Android WebView (the
`wv` marker, or `Version/4.0` beside Chrome before Android 5), and for an iOS WebView (WebKit without a
`Safari/` token). An Android WebView reports `Browser = "Chrome"` (its engine); an iOS WebView usually has
no browser token and reports `""`. An app that opens links in `SFSafariViewController` or a Chrome Custom
Tab sends the real browser's user agent, so neither `App` nor `IsWebView` can see it.

**Bots.** Two rules, in order:

1. A compiled-in list of known names, matched case-insensitively where a word starts (a known name inside
   a longer word does not count). The name is returned as the vendor spells it:
   - search engines — `Googlebot` (and Google's other crawlers), `bingbot`, `Applebot`, `DuckDuckBot`,
     `YandexBot`, `Baiduspider`, `Slurp`, `PetalBot`, `Sogou`, `SeznamBot`, …;
   - AI crawlers and assistants — `GPTBot`, `ChatGPT-User`, `OAI-SearchBot`, `ClaudeBot`, `Claude-User`,
     `PerplexityBot`, `CCBot`, `Bytespider`, `Amazonbot`, `meta-externalagent`, …;
   - link previews — `facebookexternalhit`, `Twitterbot`, `LinkedInBot`, `Slackbot`, `WhatsApp`,
     `TelegramBot`, `Discordbot`, `Pinterestbot`, …;
   - SEO — `AhrefsBot`, `SemrushBot`, `MJ12bot`, `DotBot`, `Screaming Frog SEO Spider`, …;
   - uptime monitors — `UptimeRobot`, `Pingdom`, `StatusCake`, `Site24x7`, …;
   - HTTP clients — `curl`, `Wget`, `python-requests`, `Go-http-client`, `okhttp`, `Java`, `axios`,
     `node-fetch`, …;
   - automation — `HeadlessChrome`, `PhantomJS`, `Chrome-Lighthouse`.

   When several appear, the first by position wins: `TelegramBot (like TwitterBot)` is `"TelegramBot"`.
2. Otherwise, a **product token** containing `bot`, `crawler`, `spider` or `scraper` (any case) gives its
   own name: `MojeekBot/0.11` → `"MojeekBot"`. The token (letters, digits, `-`, `_`, `.`) must start a
   word and either carry a version, stand outside any comment, or be an item of a `(compatible; …)`
   comment. So `(Linux; Android 10; CUBOT X30)` — a phone model — and `+http://example.com/bot.html` — a
   URL — are not bots.

`Bot` is a string, not an enum, because the set is open: new crawlers appear every month, and the generic
rule names them before the list does.

## Cost

`GetInfo()` is a hand-written span scanner: one pass over the tokens, then one `SearchValues<string>` pass
for the known bots. No regex, nothing reflective, trim- and AOT-safe. It runs in well under a microsecond
and **allocates nothing** when every name it reports is a known one — the names are string literals. The
single exception is a bot found by the generic rule, whose name is cut out of the header (one small
string per call). Call `GetInfo()` where you need it; there is nothing to gain by caching the result next
to the header.

## Naming

`UserAgentDevice` and `UserAgentOs` carry the `UserAgent` prefix so they never collide with the many
`DeviceType` enums in applications and UI frameworks, or with `System.OperatingSystem`. The members are
spelled like `OperatingSystem.IsMacOS()` and `OperatingSystem.IsIOS()` — `MacOS`, `IOS`, `ChromeOS` — and
`ToString()` gives that identifier, not a display name; map it yourself for the UI.

## JSON, binding, persistence

- **JSON** writes `Value` (`""` for `Empty`). Reads go through `FromHeader`: any string is accepted and
  normalized (a stored value comes back unchanged); null, a number or an object becomes `Empty` without
  throwing.
- **Binding**: `[TypeConverter]` via `ValueObjectTypeConverter<UserAgent>`, which calls the strict
  `TryCreate`. Blank input reports `UserAgent is required.`, more than 512 characters
  `UserAgent cannot exceed 512 characters.`, anything else not normalized `UserAgent is invalid.` — see
  `.zonit/extensions/core/binding.md`.
- **EF Core**: `Zonit.Extensions.Databases` 1.1.5 (on `net10.0`) and `Zonit.Database` 11.0 map `UserAgent` as `varchar(512)`
  (non-Unicode — the value is ASCII), reading through `FromHeader`. On an older version, on `net8.0`/`net9.0`
  or without that package, map it yourself. `FromHeader` has no `out`
  parameter, so unlike `TryCreate` it can sit in the `HasConversion` expression directly:

```csharp
modelBuilder.Entity<Session>()
    .Property(s => s.UserAgent)
    .HasConversion(v => v.Value, v => UserAgent.FromHeader(v))
    .HasMaxLength(UserAgent.MaxLength)
    .IsUnicode(false);
```

Reading through `FromHeader` rather than `TryCreate` matters for rows written before the column held a
`UserAgent`: a raw header with a trailing space or a non-ASCII character is normalized on the way in
instead of silently becoming `Empty`. `Empty` is stored as `""`, like the other string-backed value objects.
