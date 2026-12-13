---
description: "Percent: a value in percent units (23.5 = 23.5 %), Ratio/PerMille/BasisPoints, Of/AddTo on decimal, Price and Money, Change/Share that return a null Percent? instead of dividing by zero, Percent? for an absent rate (Zero is 0 %), and culture-aware formatting that never multiplies by 100."
---

# Percent

`Percent` is a `readonly struct` in namespace `Zonit.Extensions`. Nothing to register. It holds a
percentage **in percent units** — `new Percent(23.5m)` is 23.5 % — as a `decimal`, for shares (a VAT
rate, a commission, progress) and for changes (−3.2 %, +250 %) alike.

```csharp
var vat = new Percent(23m);

vat.Value;                         // 23      — percent units
vat.Ratio;                         // 0.23
vat.Of(100m);                      // 23      — the portion
vat.AddTo(100m);                   // 123     — gross from net
vat.ToString(enUs);                // "23%"

Percent.Change(80m, 100m);         // +25 %
Percent.Share(25m, 200m);          // 12.5 %
Percent.Change(0m, 5m);            // null — Percent?, never a division by zero
```

## Read this first

- **Percent units, not a ratio.** `new Percent(0.23m)` is 0.23 %, not 23 %. For a fraction use
  `Percent.FromRatio(0.23m)`. There is **no conversion from or to `decimal`**, on purpose: an implicit
  one would let `Percent p = 0.23m` and `amount * (decimal)p` compile with the unit wrong. Say which unit
  you mean — the constructor or `FromRatio` in, `Value` or `Ratio` out.
- **No range check.** A share (0–100) and a change (−3.2 %, +250 %) are the same type; the constructor
  accepts any value. "A warning is 1–100 %" or "a commission is 0–100 %" is your domain's rule — check it
  there.
- **Rounded to 4 decimal places on creation** (`Percent.Scale`), half away from zero, with trailing zeros
  dropped: `new Percent(23.50m)` is `23.5`, `Percent.Share(1, 3)` is `33.3333`. That is the scale of the
  `decimal(18,4)` column, so a value survives the database round trip unchanged.
- **A number has no "empty".** Like `Price` and `Money`, `Percent` has `Zero` and no `Empty` or
  `HasValue`: `default(Percent)` **is** `Percent.Zero`, 0 %. When a percentage can be absent, the type is
  **`Percent?`** — null means "there is none", and it is a NULL column and a JSON `null`. See
  [Absent or zero](#absent-or-zero).
- **Formatting never multiplies by 100.** `23m.ToString("P0")` is `"2,300%"` in en-US;
  `new Percent(23m).ToString("P0")` is `"23%"`. Do not format `percent.Value` with `"P"`.

## Creating one

| Call | Result |
|---|---|
| `new Percent(decimal)` / `Percent.Create(decimal)` | any value, rounded to 4 decimals — never throws |
| `Percent.FromRatio(0.235m)` | 23.5 % (6 decimals of the ratio survive) |
| `Percent.FromPerMille(5m)` | 0.5 % |
| `Percent.FromBasisPoints(25m)` | 0.25 % |
| `Percent.Change(from, to)` | `Percent?`: `(to − from) / abs(from)`; null when `from` is 0 |
| `Percent.Share(part, whole)` | `Percent?`: `part / whole`; null when `whole` is 0 |
| `Percent.TryCreate(string?, out Percent)` | `false` (and `Zero`) on bad text — test the result |
| `Percent.TryParse(ReadOnlySpan<char>, null, out Percent)` | `false` (and `Zero`) |
| `Percent.Parse(string / ReadOnlySpan<char>, null)` | `FormatException` |
| `Percent.IsValid(string?)` | `false` |

`Price` and `Money` convert implicitly to `decimal`, so `Percent.Change(oldPrice, newPrice)` works as is.

### Change and Share return `Percent?`, not a `TryX`

`Percent.Change(0m, x)` and `Percent.Share(x, 0m)` return **null**: a change from nothing, or a share of
nothing, has no percentage — and it is not 0 % either. What this replaces is the usual
`entry == 0 ? 0 : …`, which shows "0 %" — no change — when the truth is "no base to compare with". The
nullable flows on without a branch at each call site: `$"{change}"` prints nothing for null, it
serializes as `null`, it fits a `Percent?` property or column, and the lifted `+`/`-` keep null. A
`TryChange(out …)` would force a branch where most callers only display the value; when you do need to
act on it, the compiler makes you handle null (`change ?? …`, `change is { } c`).

```csharp
Percent? move = Percent.Change(entry, last);
var text = move?.ToString("S1", culture) ?? "—";
```

The base of a change is `|from|`, so a rise is positive even from a negative start: −10 → −5 is +50 %.

## Absent or zero

Model "there is none" with `Percent?` and 0 % with `Percent.Zero`. They are different facts:

| Case | Property | Value | Column | JSON |
|---|---|---|---|---|
| VAT-exempt item ("zw.") — no rate at all | `Percent? VatRate` | `null` | `NULL` | `null` |
| 0 % VAT (zero-rated export) | `Percent? VatRate` | `Percent.Zero` | `0` | `0` |
| 23 % VAT | `Percent? VatRate` | `new Percent(23m)` | `23` | `23` |
| A lead with no conversion progress yet | `Percent? ConversionProgress` | `null` | `NULL` | `null` |
| A rate that always exists (a commission with a default of 0) | `Percent Commission` | `Percent.Zero` | `0`, `NOT NULL` | `0` |

```csharp
public sealed class InvoiceItem
{
    public Price    PriceNet { get; init; }
    public Percent? VatRate  { get; init; }           // null = exempt, Zero = 0 %

    public Price PriceTax   => VatRate is { } rate ? rate.Of(PriceNet) : Price.Zero;
    public string VatLabel  => VatRate?.ToString() ?? "zw.";         // current culture
}
```

`Of` and `AddTo` on `default(Percent)` are simply 0 % of the amount — `0` and the amount itself; there is
nothing to throw about. On a `Percent?` use `?.` (`vat?.Of(net)` is null when there is no rate) or
pattern-match as above.

## Units

| Property | 23.5 % | Note |
|---|---|---|
| `Value` | `23.5` | percent units, at most 4 decimals |
| `Ratio` | `0.235` | `Value / 100`, exact |
| `PerMille` | `235` | ‰ |
| `BasisPoints` | `2350` | bp; 0.25 % is 25 bp |

## Applying it

| | `decimal` | `Price` | `Money` |
|---|---|---|---|
| `Of(x)` — the portion | `x × ratio` | `Price`; **throws** if the result is below zero | `Money`, signed |
| `AddTo(x)` — `x` increased by it | `x + x × ratio` | `Price`; **throws** if the result is below zero | `Money`, signed |

```csharp
var vat = new Percent(23m);
var net = new Price(100m);

vat.Of(net);                       // Price 23
vat.AddTo(net);                    // Price 123   — gross
new Percent(-20m).AddTo(net);      // Price 80    — a discount is a negative percentage

new Percent(-20m).Of(net);         // InvalidOperationException: −20 would be a negative Price
new Percent(-20m).Of((Money)net);  // Money −20   — the signed route
```

**`Price` stays non-negative.** `Price` is the "never negative" amount (its constructor rejects −1), so
the `Price` overloads keep that promise instead of quietly building a negative one with
`allowNegative: true`: a negative percentage *of* a positive price, or a discount beyond −100 %, throws
`InvalidOperationException`. A zero result is fine. When a signed result is what you want, convert to
`Money` first (`Price` → `Money` is implicit). `Price.ApplyPercentage`/`CalculatePercentage` are
unchanged and still take a raw `decimal`.

Results are not rounded beyond what the target type does: `decimal` keeps every digit, `Price`/`Money`
keep 8 decimals and display 2.

**Pass a `decimal`, not an `int`:** `vat.Of(100)` does not compile (CS0121, ambiguous between the
`decimal` and `Price` overloads, because `Price` converts implicitly both ways). Write `vat.Of(100m)`.

## Equality, ordering, arithmetic

Equality and ordering are by value (`new Percent(23m) == new Percent(23.0m)`, `default(Percent) ==
Percent.Zero`).

`+` and `-` work in **percentage points** — 23 % + 2 % is 25 %, nothing compounds — and unary `-` negates.
On `Percent?` C# lifts them: null if either side is null.

## Formatting

Culture-aware: the number uses the culture's separators, and the layout comes from
`NumberFormatInfo.PercentPositivePattern` / `PercentNegativePattern`, with `PercentSymbol`,
`NegativeSign` and `PositiveSign`. Where the pattern has a space, it is written as a **no-break space**
(U+00A0), so `%` never wraps onto the next line. `default(Percent)` formats as 0 % (`"0%"` in en-US); a
null `Percent?` formats as nothing in an interpolated string, as any null does.

| Format | Meaning | en-US | de-DE |
|---|---|---|---|
| `null`, `""`, `"G"` | the value as stored — up to 4 decimals, no trailing zeros, grouped | `"23.5%"`, `"12,345.5%"` | `"23,5 %"` |
| `"P"`, `"P0"`–`"P28"` | fixed decimals, half away from zero; plain `"P"` uses `PercentDecimalDigits` | `"23.50%"` (`P2`) | `"23,50 %"` |
| `"S"`, `"S0"`–`"S28"` | signed, for changes: `"G"` / `"Pn"` plus `PositiveSign` on a positive value | `"+3.2%"`, `"-3.2%"`, `"0%"` | `"+3,2 %"` |

- Letters are case-insensitive; anything else (`"N2"`, `"G2"`, `"P29"`) throws `FormatException`.
- The plus sign goes where the culture's negative pattern puts the minus (`"%n"` cultures get `"+%3,2"`).
- A value that **rounds** to zero shows no sign: `new Percent(-0.04m).ToString("S1")` is `"0.0%"`.
- It is `ISpanFormattable`, so interpolation (`$"{change:S1}"`) formats straight into the buffer.

**pl-PL is `"23%"`, not `"23 %"`.** The runtime's Polish data — ICU/CLDR and Windows NLS alike — has
`PercentPositivePattern` 1 (`"n%"`), and `Percent` follows the `NumberFormatInfo` it is given. For the
spaced Polish typographic form, pass one with pattern 0:

```csharp
var pl = (NumberFormatInfo)CultureInfo.GetCultureInfo("pl-PL").NumberFormat.Clone();
pl.PercentPositivePattern = 0;   // "n %"
pl.PercentNegativePattern = 0;   // "-n %"

new Percent(23m).ToString(pl);          // "23 %"   (no-break space)
new Percent(3.2m).ToString("S", pl);    // "+3,2 %"
```

## Parsing text

`TryCreate`/`Parse` read **percent units** and are culture-free, like `Price`: `,` and `.` are both
read as the decimal separator (`"23,5"` and `"23.5"` are the same value), and the rest of the rules are
`Price`'s too. On top of that they accept surrounding whitespace, a leading `+` or `-`, one `%` at the
start or end, group separators (`"1 234,5 %"`), the Unicode minus `−` and directional marks.
`"0.235"` is 0.235 %. Input over 64 characters is rejected before parsing.

## JSON, binding, persistence

- **JSON** writes a **number** in percent units (`23.5`). A `Percent?` property writes and reads `null`
  as null — System.Text.Json handles the nullable itself — so it round-trips both null and a value. Reads
  follow the same rule as `Price` and `Money`: a number or a parsable string (`"23,5 %"`) becomes a
  `Percent`; text that is not a percentage, a number outside `decimal`, an object, an array or a boolean
  throws `JsonException` (before 10.0.0-preview.30 they became `Percent.Zero`). `null` into a
  non-nullable `Percent` is still `Percent.Zero`, so if `null` in the payload must not mean 0 %, the
  property has to be `Percent?`.
- **Binding**: `[TypeConverter]` via `PercentTypeConverter` (a `ValueObjectTypeConverter<Percent>`).
  It reads through `TryCreate` and writes the bare number with the culture's comma or dot (`"23,5"` in
  pl-PL), so `<input @bind="Model.Vat" />` round-trips. **Blank text is not 0 %**: into a `Percent` it
  reports `Percent is required.`, as blank does for a `decimal`, and bad text `Percent is invalid.`.
  Bind a `Percent?` for an optional field: .NET's `NullableConverter` wraps `PercentTypeConverter`, turns
  blank into null and null back into an empty field.
- **EF Core**: `Zonit.Extensions.Databases` 1.1.5 (on `net10.0`) and `Zonit.Database` 11.0 map `Percent` as `decimal(18,4)`.
  On an older version, on `net8.0`/`net9.0` or without that package, map it yourself — size the column from the type's own constants, never literals:

```csharp
// One converter for Percent and Percent? alike: EF Core never passes null to a value converter.
var percent = new ValueConverter<Percent, decimal>(v => v.Value, v => new Percent(v));

modelBuilder.Entity<Affiliate>()
    .Property(a => a.Commission)           // Percent  — decimal(18,4) NOT NULL
    .HasConversion(percent)
    .HasPrecision(Percent.Precision, Percent.Scale);

modelBuilder.Entity<InvoiceItem>()
    .Property(i => i.VatRate)              // Percent? — decimal(18,4) NULL: NULL = exempt, 0 = 0 %
    .HasConversion(percent)
    .HasPrecision(Percent.Precision, Percent.Scale);
```

A `Percent?` property gets a nullable column on its own: null is stored as `NULL` and `NULL` reads back as
null, with **no sentinel value** — 0 stays 0 %. Use the `ValueConverter` instance rather than the
two-lambda `HasConversion(v => v.Value, …)` on a `Percent?` property: there `v` would be the nullable.
`new Percent(v)` never throws, so the read side needs no lenient helper; a value with more than 4
decimals in an older column is rounded on read.

`decimal(18,4)` holds 14 integer digits — far beyond any percentage — and 4 decimals, a hundredth of a
basis point.
