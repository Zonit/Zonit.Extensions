---
description: "Slug vs UrlSlug: Slug validates (lower-case a-z, 0-9, single hyphens, at most 120 chars) and never rewrites its input, for stored keys and references; FromText generates one with UrlSlug's transliteration; explicit conversions and the varchar(120) mapping."
---

# Slug

`Slug` is a `readonly struct` in namespace `Zonit.Extensions`. Nothing to register. It holds a
**validated** slug — lower-case ASCII letters and digits in runs joined by single hyphens (`"gold"`,
`"brent-crude"`, `"sp-500"`) — and never changes what it is given. Use it for keys and references that
must match exactly.

```csharp
var gold = new Slug("gold");                          // validated, wrapped as is

Slug.TryCreate(input, out var key);                   // false + Slug.Empty for "Gold", " gold", "gold-"
var created = Slug.FromText("Brent Crude Oil");       // "brent-crude-oil" — generate from a title
```

## Read this first

- **Validate-only.** The value must already match `^[a-z0-9]+(-[a-z0-9]+)*$` and be 1–`MaxLength` (120)
  characters. Nothing is trimmed, lower-cased or transliterated: `"Gold"`, `" gold"`, `"gold-"`,
  `"brent--crude"`, `"brent_crude"` and `"złoto"` are **rejected**, not repaired. The check is a
  character loop, not a regular expression.
- **Why it exists.** `UrlSlug` rewrites any text into a slug. That is right for building an address
  from a title and wrong for a stored reference to a key another module owns: a reference written as
  `"Gold"` would quietly become `"gold"` and look like a match. With `Slug`, a value that is not
  already the key is an error you see.
- **No implicit conversion from `string`.** Unlike `IpAddress` or `Country`, a bad string cannot slip in
  as `Empty` through an assignment — construct it (`new Slug(s)`, `Slug.TryCreate`). The conversion
  *to* `string` is implicit.

## Slug or UrlSlug

- **`Slug` validates an exact stored key and never transforms its input.** What you pass is what is
  stored and compared; anything that is not already a slug is an error.
- **`UrlSlug` generates an address from a title.** It transforms whatever it is given (folds accents,
  lower-cases, drops punctuation, cuts to 200 characters) and does not make the result unique — that
  is the caller's job (its `UrlSlug(string, Func<string, List<string>>)` constructor appends `-1`, `-2`
  against the slugs you pass it; keep a unique index as the final guard).

| | `Slug` | `UrlSlug` |
|---|---|---|
| Input | must already be a slug | any text |
| Bad input | constructor throws, `TryCreate` returns false | rewritten; `TryCreate` returns false only when nothing survives (`"!!!"`), the constructor never throws |
| `"Gold"` | rejected | `"gold"` |
| `MaxLength` | 120 — longer input is rejected | 200 (the database column) — longer text is cut at the last hyphen that fits |
| Uniqueness | yours (it is a key) | yours (two titles can give one slug) |
| Use for | stored keys, references to them, route values you look up | generating an address from a title |

The rule: **generate** with `Slug.FromText` (or `UrlSlug`), then **store and compare** as `Slug`.
`UrlSlug.MaxLength` and the cut at a hyphen arrived in 10.0.0-preview.30, as did `TryCreate` returning
`false` for `"!!!"`; before that a `UrlSlug` had no length limit and `TryCreate` was `true` for any
non-blank text.

## Creating one

| Call | Bad input |
|---|---|
| `new Slug(string)` / `Slug.Create(string)` | `ArgumentException` (`ArgumentNullException` for null) |
| `Slug.TryCreate(string?, out Slug)` | `false`, `Empty` |
| `Slug.TryParse(ReadOnlySpan<char>, null, out Slug)` | `false`, `Empty` — allocates only on success |
| `Slug.Parse(string / ReadOnlySpan<char>, null)` | `FormatException` |
| `Slug.IsValid(string?)` | `false` |
| `Slug.FromText(string)` | `ArgumentException` when no letter or digit survives |
| `Slug.TryFromText(string?, out Slug)` | `false`, `Empty` |

`TryCreate` on a valid string keeps that very instance as `Value` — no copy.

## Generating one: FromText

`Slug.FromText` runs **`UrlSlug`'s own transliteration** (the same code, not a copy), so the two never
drift apart:

```csharp
Slug.FromText("Zażółć gęślą jaźń");      // "zazolc-gesla-jazn" — accents folded
Slug.FromText("  --Hello--World--  ");   // "hello-world"
Slug.FromText("S&P 500");                // "sp-500"
Slug.FromText("!!!");                    // ArgumentException; TryFromText returns false
```

Know what that transliteration does before you rely on it for keys:

- Letters are folded to ASCII and lower-cased; runs of spaces and hyphens become one hyphen.
- **Everything else is deleted, not turned into a hyphen**: `"v1.2"` → `"v12"`, `"foo_bar"` →
  `"foobar"`, `"a/b"` → `"ab"`, a tab between words joins them.
- Scripts with no Latin folding (`"日本語"`) leave nothing, and generation fails.
- Text longer than 120 characters is cut at the last hyphen that fits (a single word longer than that is
  cut hard), so the result is always a valid `Slug`.
- It does not make the slug unique — that is your store's job (a unique index, then a suffix such as
  `"-2"` on conflict).

Use it to **create** a key. Never use it to read a key someone else made: `FromText("Gold")` is `"gold"`,
the very rewrite the constructor refuses.

## Conversions with UrlSlug

Both directions are **explicit**:

```csharp
var slug = (Slug)urlSlug;     // throws ArgumentException for a UrlSlug over 120 chars (UrlSlug allows 200)
var url  = (UrlSlug)slug;     // unchanged — a valid slug is already what UrlSlug produces
```

`UrlSlug.Empty` and `Slug.Empty` map to each other.

## Ordering and equality

Equality and ordering are ordinal (`"10"` sorts before `"9"`), with `Empty` first. `Empty` is
`default(Slug)`; its `Value` is `""`.

## JSON, binding, persistence

- **JSON** writes the string (`"gold"`; `""` for `Empty`). Reads are lenient: null, a number, an object
  or text that is not a slug as it stands (`"Gold"`) becomes `Empty` without throwing — nothing is
  repaired on the way in.
- **Binding**: `[TypeConverter]` via `ValueObjectTypeConverter<Slug>`. `MinLength` is 1 and `MaxLength`
  120, so blank input reports `Slug is required.`, 121 characters `Slug cannot exceed 120 characters.`,
  and anything else wrong `Slug is invalid.`
- **EF Core**: `Zonit.Extensions.Databases` 1.1.5 (on `net10.0`) and `Zonit.Database` 11.0 map `Slug` as `varchar(120)`
  (non-Unicode — a slug is ASCII) with a lenient read. On an older version, on `net8.0`/`net9.0` or without
  that package, map it yourself — the read side goes through a static helper
  because `HasConversion` takes an expression tree, which cannot hold `out var`:

```csharp
public static Slug ReadSlug(string? v) => Slug.TryCreate(v, out var s) ? s : Slug.Empty;

modelBuilder.Entity<Instrument>()
    .Property(i => i.Slug)
    .HasConversion(v => v.Value, v => ReadSlug(v))
    .HasMaxLength(Slug.MaxLength)
    .IsUnicode(false);
```

A stored value that is not a valid slug (`"Gold"`, one with a trailing space) reads back as `Empty`.
Before moving an existing column — a `UrlSlug` in `nvarchar`, or a plain `string` key — to `Slug`, query
for rows that do not match the rule; the switch from `nvarchar` to `varchar` is a migration.
