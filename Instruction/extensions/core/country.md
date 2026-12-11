---
description: "Country: the ISO 3166-1 alpha-2 code set (plus XK), and the compiled-in reference data — alpha-3, numeric, CLDR English name, currency, calling code, EU membership, flag — with the conventions behind each."
---

# Country

`Country` is a `readonly struct` in namespace `Zonit.Extensions`. Nothing to register. It stores **only**
the ISO 3166-1 alpha-2 code (`"PL"`); everything else is read from a table compiled into the assembly.

```csharp
var pl = new Country("pl");

pl.Code;          // "PL"          (also .Value)
pl.Alpha3;        // "POL"
pl.NumericCode;   // "616"
pl.Name;          // "Poland"
pl.Currency;      // Currency.PLN  — a Zonit Currency, so .Symbol / .Format work
pl.CallingCode;   // "+48"
pl.IsEuMember;    // true
pl.Flag;          // "🇵🇱"
```

## Read this first

- **Only assigned codes are valid** — the 249 ISO 3166-1 alpha-2 codes plus `XK` (Kosovo). `"UK"` is
  rejected (the code is `GB`), so are `"EU"`, Cloudflare's `"XX"` (unknown) and `"T1"` (Tor). Two letters
  are not enough. Input is trimmed and upper-cased: `" pl "` is `PL`.
- **No `RegionInfo`, no `CultureInfo`.** The data is a frozen table in the assembly, so it is identical on
  every OS and under globalization-invariant mode (ICU-less containers), where `RegionInfo` throws.
- **The implicit `string` conversion never throws** — an unknown code becomes `Country.Empty`, like
  `Currency` and `Culture`. Use `TryCreate` when you need to know it failed.
- **`Country.All`** lists all 250, ordered by code — the source for a country picker.

## Creating one

| Call | Bad input |
|---|---|
| `new Country(string)` / `Country.Create(string)` | `ArgumentException` (`ArgumentNullException` for null) |
| `Country.TryCreate(string?, out Country)` | `false`, `Empty` |
| `Country.TryParse(ReadOnlySpan<char>, null, out Country)` | `false`, `Empty` — allocation-free |
| `Country.Parse(string / ReadOnlySpan<char>, null)` | `FormatException` |
| implicit from `string?` | `Empty` |
| `Country.IsValid(string?)` | `false` |

Alpha-3 and numeric codes are **output only** — `new Country("POL")` throws.

## What the properties mean, exactly

| Property | Convention | Gaps |
|---|---|---|
| `Code` / `Value` | ISO 3166-1 alpha-2, upper-case | — |
| `Alpha3` | ISO 3166-1 alpha-3 | `XK` → `"XKX"` (see below) |
| `NumericCode` | ISO 3166-1 numeric, **string** of 3 digits with leading zeros (`"004"` Afghanistan) | `XK` → `""` |
| `Name` | English short name as Unicode CLDR spells it — what a browser's `Intl.DisplayNames(['en'], {type:'region'})` shows | — |
| `Currency` | the country's own ISO 4217 currency where one circulates, otherwise the one it uses | `AQ` → `Currency.Empty` |
| `CallingCode` | ITU-T E.164 country code with `+` | `BV`, `HM` → `""` (uninhabited) |
| `IsEuMember` | one of the 27 EU member states | — |
| `Flag` | emoji from the two regional-indicator letters, built per call | — |

On `Country.Empty` every string property is `""`, `Currency` is `Currency.Empty` and `IsEuMember` is
false.

Details worth knowing before you show or store these:

- **Names are CLDR's, not ISO's formal ones**: `"United States"`, `"United Kingdom"`, `"South Korea"`,
  `"Czechia"`, `"Türkiye"`, `"Bosnia & Herzegovina"`, `"Congo - Kinshasa"`, `"Hong Kong SAR China"`,
  `"Côte d’Ivoire"` (typographic apostrophe). English only — translate them yourself for other languages.
- **Kosovo (`XK`)** is user-assigned in ISO 3166, so it has no official alpha-3 or numeric code.
  `Alpha3` is `"XKX"`, the code the European Commission and the World Bank use (ICU/CLDR use `XKK`,
  Windows `XKS`, ICAO travel documents `RKS`); `NumericCode` is empty rather than invented. Its calling
  code is `+383`.
- **Shared calling codes**: every North American Numbering Plan member is `"+1"` (the area code is not part
  of the country code), Kazakhstan shares Russia's `"+7"`, Guernsey/Jersey/Isle of Man are `"+44"`, and
  Vatican City is `"+39"` (its assigned +379 is unused).
- **Currency choices** where a country uses more than one: Lesotho `LSL`, Namibia `NAD`, Eswatini `SZL`,
  Bhutan `BTN`, Panama `PAB` (the rand / rupee / dollar also circulate); Zimbabwe `ZWG`; El Salvador and
  Ecuador `USD`; Palestine `ILS`. Bulgaria is `EUR` (since 2026-01-01), Croatia `EUR`, Curaçao and Sint
  Maarten `XCG` (the Caribbean guilder replaced `ANG` in 2025). Codes outside `Currency`'s predefined statics
  (e.g. `XCG`, `ZWG`) are listed `Currency` values with a `Name` and an empty `Symbol`.
- **`IsEuMember` is about states, not territory**: Åland (`AX`) and the outermost regions (`GF`, `GP`,
  `MQ`, `RE`, `YT`, `MF`) are legally part of the EU but have their own ISO code and report false.

The table is as of December 2026, cross-checked from ISO 3166-1, ISO 4217, ITU-T E.164 and CLDR 47.
Reference data changes (a currency switch, a renamed country) arrive as package updates.

## From a Culture

`Culture.Country` reads the region subtag of the culture name — no `RegionInfo`, so it also works under
globalization-invariant mode:

```csharp
new Culture("pl-PL").Country;        // PL
new Culture("zh-Hans-CN").Country;   // CN — a script subtag is skipped
new Culture("en").Country;           // Country.Empty — no region
new Culture("es-419").Country;       // Country.Empty — numeric UN M.49 region, not a country
```

It is `Empty` whenever the name has no two-letter region or the region is not in the set (`"en-ZZ"`).
A culture says which conventions a user picked, not where they are — for location, use geo-IP or an
explicit field.

## Ordering and equality

Equality is by code (`new Country("pl") == new Country("PL")`); ordering is ordinal by code with `Empty`
first.

## JSON, binding, persistence

- **JSON** writes the code (`"PL"`; `""` for `Empty`). Reads are lenient: null, a number, an array or an
  unknown code becomes `Empty` without throwing.
- **Binding**: `[TypeConverter]` via `ValueObjectTypeConverter<Country>`. `MinLength` and `MaxLength` are
  both 2, so a three-letter value reports `Country cannot exceed 2 characters.` and an unknown two-letter
  one `Country is invalid.`
- **EF Core**: `Zonit.Extensions.Databases` maps `Country` as `char(2)` (non-Unicode) with a lenient read.
  Without that package, map it yourself — the read side goes through a static helper because
  `HasConversion` takes an expression tree, which cannot hold `out var`:

```csharp
public static Country ReadCountry(string? v) => Country.TryCreate(v, out var c) ? c : Country.Empty;

modelBuilder.Entity<Address>()
    .Property(a => a.Country)
    .HasConversion(v => v.Code, v => ReadCountry(v))
    .HasMaxLength(Country.MaxLength)
    .IsFixedLength()
    .IsUnicode(false);
```
