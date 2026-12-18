---
description: "The value-object contract: strict constructors vs TryCreate, Empty/HasValue on structs, JSON with zero registration, and the EF Core HasConversion recipes with their MaxLength constants."
---

# Zonit value objects — the creation contract

`Zonit.Extensions` is the foundation package. It **registers nothing in DI**: there is no
`AddZonitExtensions()`, no `UseValueObjects()`, no options class. You reference the package and name
the types. Anything that tells you to call a setup method for this package is wrong.

Every other Zonit.Extensions package depends on this one, so these types are always available.

## Read this first: the three traps

**1. Most VOs are `readonly struct`.** `!= null` compiles and is *always true*. The emptiness test is
`HasValue`, never a null check.

```csharp
Title t = default;
// if (t != null)     // compiles, always true, always wrong
if (t.HasValue) { }   // correct
```

**2. Constructors and implicit string conversion throw. `TryCreate`/`TryParse` do not.**

```csharp
Title bad = userInput;                   // ArgumentException if userInput is 61+ chars
Title.TryCreate(userInput, out var t);   // false, t == Title.Empty
```

Never assign untrusted input through an implicit conversion. `Title x = someString;` is a throw site.

**3. Not every VO is strict.** Several of them swallow bad input and hand you `Empty` instead — see the
table below. Silent `Empty` is its own bug class: you get no exception and no value.

**Naming.** Every value-object name resolves on its own; the one that collides in practice is `Color`,
which is ambiguous with `MudBlazor.Color` in a MudBlazor project — see
`.zonit/extensions/mudblazor/mudblazor.md`.

> **Renamed in 10.0.0-preview.10:** the time-zone value object is `Zone`, not `TimeZone`. The old name
> was ambiguous with `System.TimeZone` (which still exists in .NET 11, and `using System;` is implicit
> via `ImplicitUsings`), so it could not be written unqualified. `Zone` needs no alias.

## Which VOs exist

All of them live in namespace `Zonit.Extensions` — one namespace, no sub-namespaces to import.

| Type | Kind | `MaxLength` | Bad input via ctor | Bad input via implicit `string` |
|---|---|---|---|---|
| `Title` | `readonly struct` | 60 | throws `ArgumentException` | **throws** |
| `Description` | `readonly struct` | 160 | throws `ArgumentException` | **throws** |
| `Content` | `readonly struct` | — (unbounded) | throws only on null/whitespace | `Empty` on blank |
| `UrlSlug` | `readonly struct` | 200 (output is cut to it) | never fails — `Empty` when nothing survives | never fails |
| `Slug` | `readonly struct` | 120 (min 1) | throws `ArgumentException` | n/a (no conversion from `string`) |
| `Url` | `readonly struct` | 2048 (stored form) | throws `UriFormatException` | → `Empty` only when blank or too long |
| `UrlPath` | `readonly struct` | 2048 | throws `ArgumentException` | → `Empty` |
| `Culture` | `readonly struct` | — | throws `CultureNotFoundException` | → `Empty` |
| `Country` | `readonly struct` | 2 (min 2) | throws `ArgumentException` | → `Empty` |
| `Zone` | `readonly struct` | 64 | throws `ArgumentException` | → `Empty` |
| `Currency` | `readonly struct` | 10 (listed codes only, since 11.0) | throws `ArgumentException` | → `Empty` |
| `IpAddress` | `readonly struct` | 45 | throws `ArgumentException` | → `Empty` |
| `UserAgent` | `readonly struct` | 512 (min 1) | throws `ArgumentException` | none — use `FromHeader` |
| `Color` | `readonly struct` | — | clamps, never throws | → `Color.Transparent` |
| `Price` / `Money` | `readonly struct` | — | `Price(-1)` throws | numeric — see `money.md` |
| `Percent` | `readonly struct` | — (`decimal(18,4)`) | any `decimal`, rounded to 4 places | n/a (from `decimal`; no conversion) |
| `FileSize` | `readonly struct` | — | negative throws | n/a (from `long`/`int`) |
| `Asset` (+ nested `FileName`, `MimeType`) | `readonly struct` | 255 each | throws | see `assets.md` |
| `Schedule` | `readonly record struct` | — | out-of-range field throws | see `schedule.md` |
| `Identity`, `Permission`, `Role`, `Credential` | `readonly struct` | — / 200 / 64 / 254 | throws | see `auth-value-objects.md` |
| `Organization`, `Project` | `readonly struct` | — | `Guid.Empty` throws | n/a (from `Guid`) |

`Title`, `Description`, `Permission`, `Role`, `Credential`, `Currency`, `Zone`, `UrlPath`, `IpAddress`,
`Country`, `Slug`, `UrlSlug` (since 10.0.0-preview.30), `UserAgent`, `Url` (since 11.0) expose a
`public const int MaxLength`. `Content`, `Culture`, `Color` **do not**. `Percent` has no length; it exposes `Precision` (18) and
`Scale` (4) for its column instead.

## Empty vs HasValue vs default

For every string-backed VO, `Empty` *is* `default(T)` and reads back as an empty string, never null:

```csharp
Title.Empty == default(Title);   // true
default(Title).Value;            // "" — never null, safe for EF and string.Concat
default(Title).HasValue;         // false
```

`Price` and `Money` wrap a `decimal`, so "nothing" is a number, not a missing string. They expose
`Zero` instead of `Empty` and have no `HasValue` at all:

```csharp
Price.Zero.Value;   // 0m
Money.Zero.Value;   // 0m
```

`FileSize` also uses `Zero`, but it *does* have `HasValue` (true when `Bytes > 0`). `Color`'s
"nothing" is `Color.Transparent`, which equals `default(Color)`.

`Percent` follows `Price` and `Money`: `Percent.Zero` is `default(Percent)`, 0 %, and there is no `Empty`
or `HasValue` — a number has no "empty". When a percentage can be absent, use `Percent?`: null is "there
is none" (a VAT-exempt item), `Percent.Zero` is a real 0 % rate, and the two stay apart in a NULL column
and in JSON. `Percent.Change(0, x)` and `Percent.Share(x, 0)` return a null `Percent?` rather than divide
by zero. See `percent.md`.

## The strict path vs the safe path

Three ways in. Pick by whether the input is trusted.

```csharp
// Trusted (constants, seeds, values you already validated) — throws on violation.
var title  = new Title("Quarterly report");
var title2 = Title.Create("Quarterly report");   // identical, just a named factory

// Untrusted (form posts, API bodies, config, imported data) — never throws.
if (!Title.TryCreate(input, out var title3))
    return "Title must be 1-60 characters.";

// IParsable — same behaviour as TryCreate, for generic code and model binding.
Title.TryParse(input, provider: null, out var title4);
var title5 = Title.Parse(input, provider: null);   // FormatException on failure
```

`Title` and `Description` trim and collapse internal whitespace, and measure `MaxLength` in **UTF-16
chars** (`Value.Length`) since 11.0 — the unit of their `nvarchar(60)`/`nvarchar(160)` columns, of HTML
`maxlength` and of a text-field counter. `Length` still counts graphemes, what a reader sees:
`new Title("ábc").Length` is 3 even when the accent is a combining mark (4 chars). Letters, digits and
punctuation — Polish diacritics included — are one char each; an emoji is two or more, so 31 emoji no
longer fit a `Title`.

### The VOs that never fail (and why that bites)

`Content` cannot reject non-blank input, so `TryCreate` returning `true` proves only that the text was
not blank. `UrlSlug` rewrites its input instead of rejecting it, so its `TryCreate` proves only that a
letter or digit survived:

```csharp
UrlSlug.TryCreate("!!!", out var slug);   // false (true before 10.0.0-preview.30), slug is Empty
new UrlSlug("!!!");                       // UrlSlug.Empty — the constructor still never throws
```

`UrlSlug` also rewrites what it does accept (`"Gold"` → `"gold"`), which makes it the wrong type for a
stored key or a reference to one: a rewritten value looks like a match. For those use **`Slug`**, which
validates and never transforms — `Slug.TryCreate("Gold", out _)` is `false` — and generate new ones with
`Slug.FromText(title)`, which runs `UrlSlug`'s transliteration. See `slug.md`.

`Url` is the same story in a different shape:

```csharp
Url u = "not a url at all";
u.HasValue;     // true  — accepted as a *relative* URI
u.IsAbsolute;   // false
```

The implicit conversion and `Url.TryCreate(string, out Url)` both pass `allowRelative: true`, which
`Uri.TryCreate` accepts for almost any non-blank string. If you need an absolute address, use the strict
constructor or the explicit overload:

```csharp
var link = new Url(input);                                   // UriFormatException unless absolute
Url.TryCreate(input, allowRelative: false, out var link2);   // the non-throwing form
```

A value that starts with `/` or `\` (`/payments`, `//cdn.example.com/x`, `\\server\share`) or with a
drive (`C:\x`) is a relative reference on every OS, kept as written. `System.Uri` alone makes
`/payments` the absolute `file:///payments` on Linux and macOS, and `C:\x` a `file:` URL on Windows;
`Url` does neither (since 11.0), so such a value never passes `allowRelative: false`. Write
`file:///C:/x` when you mean a file URL.

Two `Url`s are equal when their scheme and host match without regard to case and everything else —
user info, path, query, fragment — matches exactly (since 11.0; before, the whole string compared
case-insensitively): `https://Example.com/a == https://example.com/a`, but
`https://example.com/A != https://example.com/a`, and `/Payments != /payments`. `CompareTo` and
`GetHashCode` follow the same rule.

`Culture` resolves a name through the runtime's cached list of predefined cultures
(`CultureInfo.GetCultureInfo(name, predefinedOnly: true)`), so `"pl-PL"`, `"pl-pl"` and `"zh-Hans-CN"`
are accepted and canonicalised without building a `CultureInfo`. A name the runtime does not list is
accepted only when its **language** is one it knows — a variant (`"ca-ES-valencia"`), a Windows sort
suffix (`"de-DE_phoneb"` → `"de-DE"`), a POSIX underscore (`"en_US"`). A made-up language
(`"zz-ZZ"`, `"xx"`, `"iv"`) and malformed input (`"not a culture"`, `"1234"`) throw
`CultureNotFoundException`, and the implicit conversion turns them into `Culture.Empty`. (Before
10.0.0-preview.30 the runtime's synthetic cultures made `new Culture("zz-ZZ")` succeed.)
Use `Culture.Default` (`en-US`) or `ValueOrDefault` when you need a guaranteed-usable code.
`ToCultureInfo()` still returns a new, writable `CultureInfo`; for read-only use call
`CultureInfo.GetCultureInfo(culture.Value)`, which is cached.
`Culture.Country` returns the region subtag as a `Country` (`"pl-PL"` → `PL`), or `Country.Empty` when
there is none (`"en"`, `"es-419"`) — see `country.md`.

`UrlPath.TryCreate` follows the usual convention: blank input returns `false` (before 10.0.0-preview.30
it returned `true`). The constructor and the implicit conversion still map blank to `UrlPath.Empty`,
because "no path" is a legitimate value. Anything a browser would leave the site for is rejected — a
scheme with or without `//` (`javascript:alert(1)`, `mailto:x`, `v1:foo`), a protocol-relative start
with either slash written as a backslash (`/\evil.com`), a leading backslash, and control characters
(browsers delete them, so `java\tscript:` is `javascript:`). Write `./v1:foo` for a relative path whose
first segment needs a colon.

```csharp
UrlPath.TryCreate(null, out var p);                      // false, p == UrlPath.Empty
UrlPath.TryCreate("https://cdn.example/x", out var p2);  // false — use Url for absolute addresses
UrlPath.TryCreate("javascript:alert(1)", out var p3);    // false
UrlPath.TryCreate("/\\evil.com", out var p4);            // false
```

`UserAgent` splits the two paths across two methods and has **no implicit conversion from `string`**.
`UserAgent.FromHeader(header)` never fails — it normalizes (trims, drops control characters, turns
non-ASCII into `?`, cuts at 512). `TryCreate` never repairs: it accepts only text that is already
normalized, so `UserAgent.TryCreate(" Mozilla/5.0", out _)` is false. Request headers go through
`FromHeader` — see `user-agent.md`.

`Url` is a `readonly struct` holding only its string (since 11.0; it used to be a mutable struct with a
lazily cached `Uri`, which a `readonly` field or an `in` parameter silently threw away). `Uri`, and every
property that reads it — `Scheme`, `Host`, `Port`, `Path`, `Query`, `IsHttps`, `IsAbsolute` — parses
on each access: keep `url.Uri` in a local when you read several parts.

## JSON: zero registration

Every VO carries `[JsonConverter(...)]` on the type. `System.Text.Json` picks it up with no options
setup, no `JsonSerializerOptions.Converters.Add`, no source-generator context of your own.

```csharp
JsonSerializer.Serialize(new Title("Hello"));   // "Hello"
JsonSerializer.Serialize(new Price(19.99m));    // 19.99   (a number, not a string)
JsonSerializer.Serialize(Currency.PLN);         // "PLN"
JsonSerializer.Serialize(new Percent(23.5m));   // 23.5    (a number; a null Percent? is null)
```

Reads are **strict**, one policy for every value object: `null`, `""` and blank text read as `Empty`; text
that is not a valid value, and a token that is not a string, throw `JsonException`, which ASP.NET Core answers
with a 400 instead of a silent blank:

```csharp
JsonSerializer.Deserialize<Title>("\"" + new string('x', 200) + "\"");   // JsonException
JsonSerializer.Deserialize<Title>("null");                                // Title.Empty
JsonSerializer.Deserialize<Price>("-5");                                  // -5: whatever Write produces reads back
```

Values stored past today's rules are read from the database with `FromStorage(string?)`, which every
string value object has and which never throws; do not route stored data through JSON reads.

Every value object carries its own `[JsonConverter]` attribute, so there is nothing to register in
`JsonSerializerOptions`. (`ValueObjectJsonConverterFactory`, which only repeated those attributes, was
removed in 11.0: delete any `Converters.Add(new ValueObjectJsonConverterFactory())`.)

## Owner

`Owner` is the one owner of a record: a user, an organization or a project. Use it instead of several
nullable id columns of which exactly one may be set (a wallet owned by a user or by an organization).

```csharp
Owner owner = Owner.User(userId);             // or Organization(id), Project(id); Identity/Organization/Project convert implicitly
owner.ToString();                             // "user:8c7d2f0e-…"  (URLs, JSON, logs)
Owner.TryParse("project:8c7d…", null, out var parsed);
if (owner.IsOrganization) { … }
```

Zonit.Database maps an `Owner` property as two columns, `{Name}Kind` (tinyint) and `{Name}Id`, with one index
on both. A record with an organization, a project *and* an author keeps those as `Organization`, `Project` and
`Identity`: that is a scope, not an owner. Which organization a project belongs to is the Projects service's
answer, not encoded here.

## EF Core mapping

Nothing in this package touches EF Core; you write the conversion.

**`HasConversion` takes an `Expression`, and an expression tree cannot contain an `out var`
declaration — `v => Title.TryCreate(v, out var t) ? t : Title.Empty` does not compile (CS8198).**
Read stored values through `FromStorage` where the type has it (since 11.0: `Title`, `Description`,
`Url`, `Currency`). It is a plain static call, so it works inside the expression; it never throws, and
unlike `TryCreate` it keeps a value an earlier version stored that a later rule rejects — a title that
fit by graphemes but not by UTF-16 chars, a URL longer than 2048, a currency code that left the list.
Stored records are an archive: they must read back, and write back, unchanged. For the other types put
the lenient read in a static method and call that instead:

```csharp
/// Lenient read-side conversions for EF Core value converters.
public static class VoRead
{
    public static UrlSlug Slug(string? v) => UrlSlug.TryCreate(v, out var x) ? x : UrlSlug.Empty;
}
```

```csharp
protected override void OnModelCreating(ModelBuilder modelBuilder)
{
    // String-backed VOs: convert to string, size the column from the VO's own constant.
    modelBuilder.Entity<Article>()
        .Property(a => a.Title)
        .HasConversion(v => v.Value, v => Title.FromStorage(v))
        .HasMaxLength(Title.MaxLength);

    modelBuilder.Entity<Article>()
        .Property(a => a.Description)
        .HasConversion(v => v.Value, v => Description.FromStorage(v))
        .HasMaxLength(Description.MaxLength);

    // UrlSlug cuts generated text to UrlSlug.MaxLength (200, the width Zonit.Database uses)
    // since 10.0.0-preview.30. A column narrower than that can still receive a longer slug.
    modelBuilder.Entity<Article>()
        .Property(a => a.Slug)
        .HasConversion(v => v.Value, v => VoRead.Slug(v))
        .HasMaxLength(UrlSlug.MaxLength);

    // Guid-backed snapshot VOs: persist the Id only. A ternary is fine in an expression tree.
    modelBuilder.Entity<Article>()
        .Property(a => a.Author)
        .HasConversion(v => v.Id, id => id == Guid.Empty ? Identity.Empty : new Identity(id));

    // Money: decimal(19,8) matches the internal precision.
    modelBuilder.Entity<Article>()
        .Property(a => a.Price)
        .HasConversion(v => v.Value, v => new Price(v))
        .HasPrecision(19, 8);

    // Percent: decimal(18,4) from the type's own constants. The constructor never throws, so no
    // lenient helper is needed. One ValueConverter serves Percent and Percent? — a Percent? property
    // gets a NULL column, no sentinel (see percent.md).
    var percent = new ValueConverter<Percent, decimal>(v => v.Value, v => new Percent(v));

    modelBuilder.Entity<Article>()
        .Property(a => a.Commission)        // Percent
        .HasConversion(percent)
        .HasPrecision(Percent.Precision, Percent.Scale);

    modelBuilder.Entity<Article>()
        .Property(a => a.VatRate)           // Percent? — NULL = exempt, 0 = 0 %
        .HasConversion(percent)
        .HasPrecision(Percent.Precision, Percent.Scale);

    // Schedule: fixed-width binary, sized from the static field (never a literal).
    modelBuilder.Entity<Article>()
        .Property(a => a.Schedule)
        .HasConversion(v => v.ToBytes(), v => Schedule.FromBytes(v))
        .HasMaxLength(Schedule.StorageSize);
}
```

`Zonit.Extensions.Databases` maps these for you on `net10.0`: `IpAddress` and `Country` from 1.1.4
(`varchar(45)`, `char(2)`), `Percent`, `Slug` and `UserAgent` from 1.1.5 (`decimal(18,4)`, `varchar(120)`,
`varchar(512)`), and `Zonit.Database` maps all five in 11.0. On `net8.0`/`net9.0` or an older version, use the hand-written recipes in
`.zonit/extensions/core/ip-address.md`, `country.md`, `percent.md`, `slug.md` and `user-agent.md`. `UserAgent`
reads back through `UserAgent.FromHeader`, which is lenient and has no `out` parameter, so it needs no static helper.

Use the **lenient `TryCreate` form on the way back from the database**, not `new Title(v)`. A row written
before a constraint tightened, or by another system, would otherwise throw during materialization and
take the whole query down with it. The `Guid.Empty` check on `Identity` matters for the same reason —
the constructor throws on an empty Guid.

`Identity`, `Organization` and `Project` store only a `Guid`. Their `Name`/`Slug`/`Roles` snapshot is not
persisted and is **not** lazily loaded — after a plain read, `HasSnapshot` is `false`. Hydration is an
explicit, opt-in call in `Zonit.Database`; these VOs perform no I/O of their own.

## Where to go next

| Topic | File |
|---|---|
| `Identity` / `Permission` / `Role` / `Credential` | `.zonit/extensions/core/auth-value-objects.md` |
| `Price` / `Money` / `Currency` | `.zonit/extensions/core/money.md` |
| `Percent` — units, `Of`/`AddTo` on `Price`/`Money`, `Change`/`Share`, culture formatting | `.zonit/extensions/core/percent.md` |
| `Slug` vs `UrlSlug` — validated keys, `FromText`, the conversions | `.zonit/extensions/core/slug.md` |
| `IpAddress` — parsing rules, `IsPrivate`, `Anonymize`, CIDR checks | `.zonit/extensions/core/ip-address.md` |
| `Country` — the code set, the reference data and its conventions | `.zonit/extensions/core/country.md` |
| `UserAgent` — `FromHeader` vs strict creation, `GetInfo()`: device, OS, browser, in-app, bots | `.zonit/extensions/core/user-agent.md` |
| `Schedule` and its binary format | `.zonit/extensions/core/schedule.md` |
| `Asset` / `FileSize` / `Color` | `.zonit/extensions/core/assets.md` |
| Blazor `EditForm` and model binding | `.zonit/extensions/core/binding.md` |
| `BaseException`, Text / Xml / Reflection utilities | `.zonit/extensions/core/exceptions.md` |

## Known limitations

- **`Culture` validation depends on the host's ICU data.** With ICU it accepts the cultures the runtime
  lists plus variants of a known language (`"en-ZZ"` passes: the language is real, the region is not),
  so check the result against your own allow-list of served cultures. Under globalization-invariant mode (published
  with `InvariantGlobalization=true`, or **any** build run with
  `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1`, which is what an ICU-less container image sets) the type
  falls back to structural validation of the tag: construction, canonical casing (`"pl-pl"` → `"pl-PL"`),
  equality, `TryCreate` and the implicit conversions all behave as they do with ICU, except that the
  structural check also passes a well-formed made-up tag (`"qq-QQ"`). What
  degrades is culture *data*, and only there: `NativeName` and `EnglishName` return `null`, and
  `ToCultureInfo()` returns `CultureInfo.InvariantCulture`, so formatting and comparison follow
  invariant rules. Nothing throws — before 10.0.0 this mode killed the process with a
  `TypeInitializationException` on first touch of any `Culture`.
- `Content` has no length ceiling at all. A 1 MB string is a valid `Content`; if you map it to a column,
  set the length yourself.
