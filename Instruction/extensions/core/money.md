---
description: "Price vs Money vs Currency: non-negative intent, culture-agnostic parsing where both separators are accepted, formatting, and the length gate on user input."
---

# Price, Money, Currency

Three `readonly struct` value objects in namespace `Zonit.Extensions`. Nothing to register.

`Price` and `Money` hold an *amount*. `Currency` holds a *code*. They are not joined into one type —
if an entity needs both, it carries both properties.

## Read this first

- **`Price` rejects a negative value in the constructor but not in arithmetic.** `new Price(-1m)` throws;
  `new Price(10m) - new Price(30m)` quietly returns `-20`. `Price` expresses non-negative *intent*, it
  does not enforce a non-negative *invariant*. If a subtraction must not go negative, check the result.
- **`Price.ToString()` and `Money.ToString()` use the current culture.** On a `pl-PL` host
  `new Price(19.99m).ToString()` is `"19,99"`, not `"19.99"`. Pass a provider when the output is machine-
  readable.
- **Parsing accepts both `,` and `.` on purpose**, ignoring the culture *and* the `IFormatProvider` you
  pass. `"19,99"` and `"19.99"` are the same price everywhere.
- **`Price`/`Money` have no `TypeConverter`.** They cannot be bound from a raw string form field. Bind
  them as `decimal` — see `.zonit/extensions/core/binding.md`.

## Price vs Money

| | `Price` | `Money` |
|---|---|---|
| Intent | product prices, unit costs | balances, transactions, adjustments, refunds |
| Constructor with a negative | throws `ArgumentOutOfRangeException` | fine |
| Negative escape hatch | `new Price(v, allowNegative: true)` / `Price.CreateAllowNegative(v)` | not needed |
| `Zero` | yes | yes |
| Emptiness flag | none — `Zero` is the only "nothing" | none |
| Sign helpers | none | `IsNegative`, `IsPositive`, `IsZero` |
| `Min`/`Max`/`Clamp` | no | yes |

Both store `decimal` rounded to **8** decimal places (`MidpointRounding.AwayFromZero`) and expose a
`DisplayValue` rounded to **2**:

```csharp
new Price(1.23456789012m).Value;   // 1.23456789   (8 dp)
new Price(19.999m).DisplayValue;   // 20.00        (2 dp, away from zero)
new Price(19.999m).ToString();     // "20.00" on en-US, "20,00" on pl-PL
new Price(19.999m).ToFullPrecisionString();   // "19.99900000" / "19,99900000"
```

`ToFullPrecisionString()` prints `Value` (the stored 8-dp number), **not** the rounded `DisplayValue` —
`19.999` stays `19.999`, it does not become `20`. It is also culture-sensitive, exactly like
`ToString()`: on a `pl-PL` host the separator is a comma. There is no provider overload, so set
`CultureInfo.CurrentCulture` (or use `Value.ToString(CultureInfo.InvariantCulture)`) when the output has
to be machine-readable.

`Price` and `Money` implement `ISpanFormattable` and `IUtf8SpanFormattable` (since 11.0): `$"{price:N2}"`,
`string.Create(culture, $"…")` and UTF-8 writers format the `DisplayValue` without an intermediate string,
with the same text as `ToString(format, provider)` (an empty format is `"F2"`).

Their existing operators are also exposed through the generic-math interfaces (`IAdditionOperators`,
`ISubtractionOperators`, `IMultiplyOperators<T, decimal, T>`, `IDivisionOperators<T, decimal, T>`,
`IComparisonOperators`, and `IUnaryNegationOperators` on `Money`), so a generic `Sum<T>` or `Max<T>`
accepts them. No operator was added and none changed.

Conversions between them:

```csharp
Money m = new Price(3m);           // implicit — Price widens to Money
Price p = m.ToPrice();             // InvalidOperationException if m is negative
m.TryToPrice(out var p2);          // false instead of throwing
Money.CreatePositive(-1m);         // ArgumentOutOfRangeException
Money.TryCreatePositive(-1m, out var m2);   // false
```

Both convert implicitly to and from `decimal`, so they compose with ordinary arithmetic:

```csharp
Price unit = 19.99m;
Price line = unit * 3;                       // 59.97
Price withVat = unit.ApplyPercentage(23);    // 24.5877  — value * (1 + pct/100)
Price vatOnly = unit.CalculatePercentage(23);// 4.5977   — value * pct/100
Money balance = Money.Zero - 12.5m;          // -12.50
```

`Price / 0m` and `Money / 0m` throw `DivideByZeroException` rather than producing infinity.

## Parsing user input

`Price.TryParse` / `Money.TryParse` (and every `IParsable` model bind and JSON string read that routes
through them) run a culture-free normalizer first. The `IFormatProvider` argument is accepted for
interface compatibility and **ignored**.

| input | result | why |
|---|---|---|
| `"19,99"` | `19.99` | single separator = decimal point |
| `"19.99"` | `19.99` | same |
| `"1.234,56"` | `1234.56` | last separator wins, earlier ones are thousands |
| `"1,234.56"` | `1234.56` | same |
| `"1 234,56"` | `1234.56` | whitespace and `_` are stripped |
| `"1.234"` | **`1.234`** | ambiguous — read as a fraction, not as 1234 |
| `"-5"` → `Price` | `false` | `Price.TryParse` rejects negatives |
| `"-5,50"` → `Money` | `-5.50` | `Money` accepts them |

The `"1.234"` row is the one that bites Polish users who mean *one thousand two hundred thirty-four*.
The unambiguous form always includes the cents: `"1.234,56"` and `"1,234.56"` both give `1234.56`.

### The input-length gate

Input longer than **512 characters** is rejected before a single character is copied:

```csharp
Price.TryParse(new string('1', 513), null, out _);   // false
Price.Parse(new string('1', 513), null);             // FormatException
```

This exists because the normalizer sizes a stack buffer from the caller's string and is reachable from
untrusted data — `MoneyJsonConverter.Read`, `PriceJsonConverter.Read` and every ASP.NET model bind. A
~400 KB numeric string used to produce an uncatchable `StackOverflowException` that killed the process.
A `decimal` holds at most 29 significant digits, so the cap only ever rejects input that could not have
parsed anyway.

## JSON

`Price` and `Money` serialize as **numbers** at full 8-decimal precision, and read either a number or a
string:

```csharp
JsonSerializer.Serialize(new Price(19.99m));        // 19.99
JsonSerializer.Deserialize<Price>("19.99");         // 19.99
JsonSerializer.Deserialize<Price>("\"19,99\"");     // 19.99  (string path, culture-free)
JsonSerializer.Deserialize<Price>("-5");            // -5     — what Write produces reads back
JsonSerializer.Deserialize<Price>("null");          // Price.Zero (a Price? reads null)
JsonSerializer.Deserialize<Price>("\"abc\"");       // JsonException
```

The rule: whatever `Write` produces reads back to the same value, and anything else throws
`JsonException` — text that is not a number, a number outside `decimal`, an object, an array, a
boolean. ASP.NET Core answers that with a 400 naming the property, where before 10.0.0-preview.30 the
value silently became `Zero`. `null` into a non-nullable `Price`/`Money` is still `Zero`; declare
`Price?`/`Money?` to keep it apart.

A negative `Price` exists (`Price.CreateAllowNegative`, `Negate`, subtraction) and serializes as a
negative number, so the reader accepts one: `-5` reads as `Price.CreateAllowNegative(-5)` (before
10.0.0-preview.30 it became `Price.Zero`). If a payload must not carry a negative price, check
`price.Value < 0` after reading, or bind `Money` and convert with `TryToPrice`.

`Currency` serializes as its code string (`"PLN"`), and an unparseable value reads back as
`Currency.Empty`.

## Currency

An ISO 4217 alphabetic code, or a crypto ticker, upper-cased on construction. Since 11.0 only a listed
code is accepted (`Currency.GetKnownCurrencies()`): every current ISO 4217 code — funds, metals and
`XDR` included, `XTS` and `XXX` not — plus ISO codes withdrawn since 2010 (`HRK`, `ANG`, `VEF`, `LTL` …),
the offshore yuan `CNH`, and the major crypto tickers (`BTC ETH USDT USDC BNB XRP ADA SOL DOGE DOT LTC
MATIC POL BCH XLM DASH TRX TON AVAX LINK XMR ETC ATOM XTZ SHIB DAI WBTC`). `Currency.MaxLength` (10)
is still the column width.

```csharp
var pln = Currency.PLN;             // predefined static — no allocation, no validation
Currency c  = "usd";                // implicit → Currency.USD, upper-cased
Currency c2 = "XYZ";                // Currency.Empty — not listed; the implicit conversion never throws
new Currency("XYZ");                // ArgumentException — the constructor does
Currency.TryCreate(input, out var c3);
Currency.IsValid(input);            // bool, no out parameter
```

Predefined statics cover the common fiat set (`USD EUR PLN GBP JPY CHF CAD AUD CZK HUF NOK SEK DKK CNY
INR RUB UAH TRY BRL MXN KRW SGD HKD NZD ZAR AED ILS RON BGN THB`) and crypto (`BTC ETH USDT USDC BNB XRP
ADA SOL DOGE DOT LTC MATIC`); every other listed code is reached through the constructor or `TryCreate`.

Every listed currency has a `Name` and `DecimalDigits` — the ISO 4217 minor unit for fiat (`KWD` 3,
`JPY` 0, `CLF` 4; 2 where ISO gives none, as for `XAU`), the chain's base unit for crypto (`BTC` 8,
`ETH` 18). `Symbol` is empty where there is no unambiguous sign; fall back to `Code`, as `Format` does:

```csharp
Currency x = "KWD";
x.Symbol;          // "" — fall back to Code
x.Name;            // "Kuwaiti Dinar"
x.DecimalDigits;   // 3
x.IsKnown;         // true — every Currency created from input is listed
```

**Reading stored codes: `Currency.FromStorage`.** Before 11.0 any 2–10 letters and digits were
accepted, so a column may hold a code that is no longer listed, and a stored record must always read
back. `Currency.FromStorage(code)` never throws: blank gives `Currency.Empty`, a listed code the listed
currency, and any other code a `Currency` that keeps it as stored — empty `Name` and `Symbol`,
`DecimalDigits` 2, `IsKnown == false` — and writes it back unchanged through `Code`, so loading and
saving a row does not rewrite it. `Zonit.Extensions.Databases`' converter reads through it; use it in
your own EF Core converters and repositories. It is for stored data only: the constructor, `TryCreate`,
`Parse`, the implicit conversion, model binding and **JSON stay strict**, so an unlisted code in a
request or a JSON document is rejected (JSON reads it as `Currency.Empty`).

```csharp
var legacy = Currency.FromStorage("GBX");   // not listed: kept, IsKnown == false, Code == "GBX"
new Currency("GBX");                         // ArgumentException — input stays strict
```

### `Format`

`Format(decimal amount, IFormatProvider? provider = null)` formats the amount the way the provider
formats money — its currency pattern (which side the symbol goes on, the space, how a negative looks)
and its separators — but with this currency's symbol and decimal-digit count. The provider defaults to
`CultureInfo.CurrentCulture`; its own currency symbol is never used. A symbol that is a word or a code
(`CHF`, `kr`, `USDT` — a currency without a symbol uses its code) gets a space where the pattern has none.

```csharp
var us = CultureInfo.GetCultureInfo("en-US");
var pl = CultureInfo.GetCultureInfo("pl-PL");

Currency.USD.Format(19.99m, us);     // "$19.99"
Currency.USD.Format(-5m, us);        // "-$5.00"
Currency.USD.Format(19.99m, pl);     // "19,99 $"          the culture decides the side
Currency.PLN.Format(19.99m, pl);     // "19,99 zł"
Currency.PLN.Format(19.99m, us);     // "zł 19.99"         word symbol -> space
Currency.CHF.Format(19.99m, us);     // "CHF 19.99"
Currency.JPY.Format(1999.5m, us);    // "¥2,000"           0 decimal digits, rounded half away from zero
Currency.BTC.Format(0.5m, us);       // "₿0.50000000"      8 decimal digits
Currency.Empty.Format(5m, us);       // "5.00"             no currency at all
```

Before 11.0 the side came from the currency (a fixed list put `€`, `zł`, `kr` … after the amount
everywhere) and a negative amount was `"$-5.00"`. Pass the reader's culture, not the currency's.

```csharp
Currency.USD.ToDisplayString();      // "USD ($)"
Currency.USDT.ToDisplayString();     // "USDT"  — no symbol defined
```

`Format` takes a `decimal`, not a `Price`. Both `Price` and `Money` convert implicitly, so
`Currency.PLN.Format(order.Total)` compiles for either.

## Storage

```csharp
// EF Core
modelBuilder.Entity<Product>()
    .Property(p => p.Price)
    .HasConversion(v => v.Value, v => new Price(v))
    .HasPrecision(19, 8);

modelBuilder.Entity<Product>()
    .Property(p => p.Currency)
    .HasConversion(v => v.Code, v => Currency.FromStorage(v))
    .HasMaxLength(Currency.MaxLength);
```

`Currency.FromStorage` is a plain static call, so it works inside the `HasConversion` expression
tree, and it reads every code an earlier version stored (see "Reading stored codes" above). Do not use
`new Currency(v)` there: it throws on a code that is no longer listed.

`decimal(19,8)` matches the internal precision exactly; a narrower column silently rounds on write.
Use `Money` (and drop the constructor's non-negative check) for any column that can hold a debit.

## Known limitations

- `Price` arithmetic operators all pass `allowNegative: true` internally, so no operator on `Price` can
  throw for going negative. Guard the result yourself where the sign matters.
- `ApplyPercentage`/`CalculatePercentage` round to 8 decimal places at every step; chaining many of them
  accumulates the usual decimal rounding drift. Compute from the base amount rather than chaining.
- Neither `Price` nor `Money` carries a currency, so nothing prevents adding USD to PLN. Pair the amount
  with a `Currency` property and compare the codes before arithmetic if you handle more than one.
