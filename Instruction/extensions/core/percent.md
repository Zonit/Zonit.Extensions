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
Percent.Change(0m, 5m);            // Percent.Empty — never a division by zero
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
- **`Empty` is not 0 %.** `default(Percent)` is `Percent.Empty`, "no value"; `Percent.Zero` is 0 % and
  `HasValue` is true. A 0 % VAT rate and a VAT-exempt item are different things. `Value`, `Ratio`,
  `PerMille` and `BasisPoints` read 0 on `Empty` — test `HasValue` — but `Of` and `AddTo` throw
  `InvalidOperationException`, because an absent rate has no portion.
- **Formatting never multiplies by 100.** `23m.ToString("P0")` is `"2,300%"` in en-US;
  `new Percent(23m).ToString("P0")` is `"23%"`. Do not format `percent.Value` with `"P"`.

## Creating one

| Call | Result |
|---|---|
| `new Percent(decimal)` / `Percent.Create(decimal)` | any value, rounded to 4 decimals — never throws |
| `Percent.FromRatio(0.235m)` | 23.5 % (6 decimals of the ratio survive) |
| `Percent.FromPerMille(5m)` | 0.5 % |
| `Percent.FromBasisPoints(25m)` | 0.25 % |
| `Percent.Change(from, to)` | `(to − from) / abs(from)`; `Empty` when `from` is 0 |
| `Percent.Share(part, whole)` | `part / whole`; `Empty` when `whole` is 0 |
| `Percent.TryCreate(string?, out Percent)` | `false`, `Empty` on bad text |
| `Percent.TryParse(ReadOnlySpan<char>, null, out Percent)` | `false`, `Empty` |
| `Percent.Parse(string / ReadOnlySpan<char>, null)` | `FormatException` |
| `Percent.IsValid(string?)` | `false` |

`Price` and `Money` convert implicitly to `decimal`, so `Percent.Change(oldPrice, newPrice)` works as is.

### Change and Share return `Empty`, not a `TryX`

`Percent.Change(0m, x)` and `Percent.Share(x, 0m)` return `Percent.Empty`. `Empty` already is this
type's "no value" — every consumer has to handle it anyway (`default(Percent)` is `Empty`) — and it flows
on without a branch at each call site: it formats as `""`, serializes as `null`, and stays `Empty` through
`+` and `-`. What it replaces is the usual `entry == 0 ? 0 : …`, which shows "0 %" — no change — when the
truth is "no base to compare with". A `TryChange(out …)` would force a branch where most callers only
display the value. When you need to act on it, test `HasValue`.

The base of a change is `|from|`, so a rise is positive even from a negative start: −10 → −5 is +50 %.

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

Equality is by value (`new Percent(23m) == new Percent(23.0m)`); `Empty` equals only itself. Ordering is
by value with `Empty` first, before any negative percentage.

`+` and `-` work in **percentage points** — 23 % + 2 % is 25 %, nothing compounds — and unary `-` negates.
If either side is `Empty`, the result is `Empty`, like a lifted `decimal?`.

## Formatting

Culture-aware: the number uses the culture's separators, and the layout comes from
`NumberFormatInfo.PercentPositivePattern` / `PercentNegativePattern`, with `PercentSymbol`,
`NegativeSign` and `PositiveSign`. Where the pattern has a space, it is written as a **no-break space**
(U+00A0), so `%` never wraps onto the next line. `Empty` formats as `""`.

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

- **JSON** writes a **number** in percent units (`23.5`), and `null` for `Empty`. Reads are lenient: a
  number or a parsable string (`"23,5 %"`) becomes a `Percent`; `null`, other tokens, out-of-range
  numbers and bad text become `Empty` without throwing. A `Percent?` property reads `null` as `null`.
- **Binding**: `[TypeConverter]` via `PercentTypeConverter` (a `ValueObjectTypeConverter<Percent>`).
  It reads through `TryCreate` — blank reports `Percent is required.`, bad text `Percent is invalid.` —
  and writes the bare number with the culture's comma or dot (`"23,5"` in pl-PL) and `""` for `Empty`,
  so `<input @bind="Model.Vat" />` round-trips and an unset field does not come back as 0 %.
- **EF Core**: `Zonit.Extensions.Databases` 1.1.5 (on `net10.0`) and 11.0 map `Percent` as `decimal(18,4)`.
  On an older version, on `net8.0`/`net9.0` or without that package, map it yourself — size the column from the type's own constants, never literals:

```csharp
var percent = new ValueConverter<Percent, decimal>(v => v.Value, v => new Percent(v));

modelBuilder.Entity<InvoiceItem>()
    .Property(i => i.VatRate)              // Percent  — required column
    .HasConversion(percent)
    .HasPrecision(Percent.Precision, Percent.Scale);

modelBuilder.Entity<Lead>()
    .Property(l => l.ConversionProgress)   // Percent? — optional column, NULL ⇄ null
    .HasConversion(percent)
    .HasPrecision(Percent.Precision, Percent.Scale);
```

`new Percent(v)` never throws, so the read side needs no lenient helper; a value with more than 4
decimals in an older column is rounded on read. `Empty` has no column value of its own: in a required
column it is written as 0 and reads back as `Percent.Zero`. When "no value" must survive storage, declare
the property `Percent?` over a nullable column and keep `Empty` out of it.

`decimal(18,4)` holds 14 integer digits — far beyond any percentage — and 4 decimals, a hundredth of a
basis point.
