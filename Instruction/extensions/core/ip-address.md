---
description: "IpAddress: parsing stricter than IPAddress.TryParse (no octal, no ports), IPv4-mapped normalization, value ordering, IsPrivate/IsLoopback, Anonymize, and CIDR checks with IPNetwork."
---

# IpAddress

`IpAddress` is a `readonly struct` in namespace `Zonit.Extensions`. Nothing to register. It holds one IPv4
or IPv6 address in a single canonical text form, and keeps the 128 address bits next to the text so
ordering, classification and CIDR checks do not reparse.

```csharp
var ip = new IpAddress("2001:DB8::1");
ip.Value;        // "2001:db8::1"
ip.IsIPv6;       // true

IpAddress.TryCreate(headerValue, out var client);   // false + IpAddress.Empty on bad input
IpAddress remote = httpContext.Connection.RemoteIpAddress;   // implicit from System.Net.IPAddress, null → Empty
```

## Read this first

- **It is stricter than `IPAddress.TryParse`, on purpose.** IPv4 must be four decimal octets with no
  leading zeros. `"1"`, `"0x7f.0.0.1"` and `"010.0.0.1"` are rejected — `IPAddress` reads the last one as
  **octal** (`8.0.0.1`), the classic way past an allow-list. Brackets and ports (`"[::1]:80"`,
  `"1.2.3.4:8080"`) are rejected too; `IPAddress` silently strips them.
- **One client, one form.** IPv4-mapped IPv6 (`"::ffff:10.0.0.1"`, what a dual-stack socket reports for an
  IPv4 client) becomes `"10.0.0.1"`; `IsIPv4` is true. A zone id (`"fe80::1%eth0"`) is dropped. IPv6 is
  lower-case with the longest zero run compressed — the form `IPAddress.ToString()` prints.
- **`Value` is at most `MaxLength` (45) characters.** Size the column from the constant.
- **The implicit `string` conversion never throws** — bad input becomes `IpAddress.Empty`, like `Currency`
  and `Culture`. Use `TryCreate` when you need to know it failed.
- **`Empty` is not `"::"`.** `default(IpAddress)` has no value; `new IpAddress("::")` is the unspecified
  IPv6 address and `HasValue` is true.

## Creating one

| Call | Bad input |
|---|---|
| `new IpAddress(string)` / `IpAddress.Create(string)` | `ArgumentException` (`ArgumentNullException` for null) |
| `new IpAddress(IPAddress)` | `ArgumentNullException` for null |
| `IpAddress.TryCreate(string?, out IpAddress)` | `false`, `Empty` |
| `IpAddress.TryParse(ReadOnlySpan<char>, null, out IpAddress)` | `false`, `Empty` |
| `IpAddress.Parse(string / ReadOnlySpan<char>, null)` | `FormatException` |
| `IpAddress.FromIPAddress(IPAddress?)` | null → `Empty` |
| implicit from `string?` / `IPAddress?` | `Empty` |
| `IpAddress.IsValid(string?)` | `false` |

Surrounding whitespace is ignored. The span overloads allocate nothing but the final `Value` string, and
when the input string already is canonical, `new IpAddress(text)` reuses that instance:

```csharp
// X-Forwarded-For: "203.0.113.7, 10.0.0.1" — take the first hop without Split.
var header = forwardedFor.AsSpan();
var comma = header.IndexOf(',');
IpAddress.TryParse(comma < 0 ? header : header[..comma], null, out var client);
```

Back to `System.Net`: `ip.ToIPAddress()` returns a **new** `IPAddress` per call (null for `Empty`), and
`(IPAddress)ip` does the same but throws `InvalidOperationException` on `Empty`.

## What it can tell you

```csharp
var ip = new IpAddress("192.168.1.20");

ip.IsIPv4;        // true  — also for input that arrived as ::ffff:192.168.1.20
ip.IsIPv6;        // false
ip.IsLoopback;    // false — 127.0.0.0/8 and ::1
ip.IsPrivate;     // true
ip.Anonymize();   // 192.168.1.0
```

`IsPrivate` counts **exactly** these ranges, and nothing else:

| Range | Meaning |
|---|---|
| `10.0.0.0/8`, `172.16.0.0/12`, `192.168.0.0/16` | IPv4 private (RFC 1918) |
| `169.254.0.0/16` | IPv4 link-local (RFC 3927) |
| `fc00::/7` | IPv6 unique local (RFC 4193) |
| `fe80::/10` | IPv6 link-local |

Loopback is `IsLoopback`, not `IsPrivate`. Carrier-grade NAT (`100.64.0.0/10`), `0.0.0.0` / `::`,
documentation ranges, multicast and the deprecated `fec0::/10` are **not** counted — test them with
`IsIn` if your policy needs them.

`Anonymize()` zeroes the host part: IPv4 keeps its first 24 bits (`203.0.113.77` → `203.0.113.0`), IPv6
its first 48 (`2001:db8:abcd:12::1` → `2001:db8:abcd::`). It is the usual analytics truncation; on its own
it does not make the value anonymous in the GDPR sense.

## CIDR checks

Containment takes `System.Net.IPNetwork` — parse your CIDRs once, keep them, and test against them:

```csharp
private static readonly IPNetwork[] TrustedProxies =
[
    IPNetwork.Parse("10.0.0.0/8"),
    IPNetwork.Parse("2001:db8::/32"),
];

ip.IsIn(IPNetwork.Parse("192.168.0.0/16"));   // one network
ip.IsInAny(TrustedProxies);                   // any of them (params ReadOnlySpan<IPNetwork>)
```

Neither allocates. The families must match, as in `IPNetwork.Contains`: an IPv4 address is never inside
an IPv6 network, `::/0` included. Since mapped input is normalized to IPv4, write rules for IPv4 clients
as IPv4 CIDRs — they also catch clients that reached a dual-stack socket. `Empty` is inside nothing.

## Ordering and equality

Equality is by address: `new IpAddress("::ffff:1.2.3.4") == new IpAddress("1.2.3.4")`. Ordering is by
**value, not text** — `Empty` first, then all IPv4 numerically, then all IPv6 numerically. So
`9.0.0.1 < 10.0.0.1` (string order says the opposite) and `255.255.255.255 < ::`.

## JSON, binding, persistence

- **JSON** writes the canonical string (`"10.0.0.1"`; `""` for `Empty`). Reads are lenient: null, a number,
  an object or unparsable text becomes `Empty` without throwing.
- **Binding**: `[TypeConverter]` via `ValueObjectTypeConverter<IpAddress>`; a rejected value reports
  `IpAddress is invalid.` — see `.zonit/extensions/core/binding.md`.
- **EF Core**: `Zonit.Extensions.Databases` maps `IpAddress` as `varchar(45)` (non-Unicode) with a lenient
  read. Without that package, map it yourself — the read side goes through a static helper because
  `HasConversion` takes an expression tree, which cannot hold `out var`:

```csharp
public static IpAddress ReadIp(string? v) => IpAddress.TryCreate(v, out var ip) ? ip : IpAddress.Empty;

modelBuilder.Entity<Session>()
    .Property(s => s.Ip)
    .HasConversion(v => v.Value, v => ReadIp(v))
    .HasMaxLength(IpAddress.MaxLength)
    .IsUnicode(false);
```
