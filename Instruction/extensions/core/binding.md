---
description: "Value objects in Blazor EditForm and ASP.NET model binding: which VOs validate automatically, which can never fail, and how to make your own VO participate."
globs: "**/*.razor"
---

# Value objects in forms and model binding

How Zonit value objects behave inside a Blazor `EditForm`, ASP.NET Core model binding and
`IConfiguration` binding. Nothing here needs registering — the behaviour comes from `[TypeConverter]`
attributes on the types themselves.

## Read this first

- **`<InputText @bind-Value="Model.Title" />` does not compile** when `Title` is a value object.
  `InputText` is `InputBase<string?>` and is not generic. See the Blazor section for what to write
  instead.
- **Do not put `[StringLength]`, `[Url]` or `[Required]` on a value-object property.** They are typed
  for `string`/reference types and either throw or silently always pass.
- **A `TypeConverter` is not a validator.** It converts, and throws `FormatException` when it cannot.
  Only a component derived from `InputBase<T>` turns that into a field-level message.
- **`Price` and `Money` have no `TypeConverter`.** Bind them as `decimal` with `InputNumber`.
  `Percent` does have one (below).
- **`Asset` cannot be converted from a string at all** — use `InputFile`.

## The converter matrix

### 1. Validating converters — `ValueObjectTypeConverter<T>`

These types carry `[TypeConverter(typeof(ValueObjectTypeConverter<T>))]`, which requires
`T : IParsable<T>` (since 11.0). The converter reads with `T.TryParse(text, culture, out var value)` — a
direct static-interface call, no reflection, no boxing of arguments — and writes with `value.ToString()`;
every built-in type's `TryParse` is its `TryCreate` and its `ToString()` its `Value`. Only the optional
public static `MinLength`/`MaxLength` fields, which shape the error message, are read by reflection.

| type | `MinLength` | `MaxLength` | message on rejected input |
|---|---|---|---|
| `Title` | 1 | 60 | `Title cannot exceed 60 characters.` |
| `Description` | 1 | 160 | `Description cannot exceed 160 characters.` |
| `Permission` | 1 | 200 | `Permission cannot exceed 200 characters.` / `Permission is invalid.` |
| `Role` | 1 | 64 | `Role cannot exceed 64 characters.` / `Role is invalid.` |
| `Slug` | 1 | 120 | `Slug cannot exceed 120 characters.` / `Slug is invalid.` |
| `Credential` | 3 | 254 | `Credential must be at least 3 characters long.` |
| `Currency` | 2 | 10 | `Currency cannot exceed 10 characters.` / `Currency is invalid.` |
| `Country` | 2 | 2 | `Country cannot exceed 2 characters.` / `Country is invalid.` |
| `UserAgent` | 1 | 512 | `UserAgent cannot exceed 512 characters.` / `UserAgent is invalid.` |
| `Zone` | — | 64 | `Zone is invalid.` |
| `IpAddress` | — | 45 | `IpAddress is invalid.` |
| `UrlPath` | — | 2048 | `UrlPath is required.` (blank) / `UrlPath is invalid.` |
| `Culture` | — | — | `Culture is invalid.` |
| `Percent` | — | — | `Percent is required.` (blank) / `Percent is invalid.` |
| `Content` | — | — | `Content is required.` (blank only) |
| `UrlSlug` | — | 200 | `UrlSlug is required.` (blank) / `UrlSlug is invalid.` (nothing survives, `"!!!"`); longer text is cut, not rejected |
| `Url` | — | — | **never fails** |

The message ladder is: blank → `"X is required."`; **both** constants present and the trimmed length out
of range → the specific length message; otherwise → `"X is invalid."`. `Zone`, `UrlPath` and `IpAddress`
reject bad input correctly but cannot say why, because they declare `MaxLength` without a matching
`MinLength`. `UserAgent` binds through its strict `TryCreate`, which does not trim or repair: a value with
a leading space, a control character or a non-ASCII character is `UserAgent is invalid.` Normalize raw
header text with `UserAgent.FromHeader` instead of binding it. Blank text into a `UrlPath` is
`UrlPath is required.`; bind a `UrlPath?` when the field is optional.

`Percent` uses `PercentTypeConverter`, a `ValueObjectTypeConverter<Percent>` with the same messages. It
reads percent units with either decimal separator and an optional `%` (`"23,5 %"`), and its
`ConvertTo(string)` writes the bare number with the culture's comma or dot (`"23,5"` in pl-PL), so
`<input @bind="Model.Vat" />` round-trips. Blank text is **not** 0 %: into a `Percent` it is
`Percent is required.`, as blank is an error for a `decimal`. For an optional field bind a `Percent?` —
.NET's `NullableConverter` wraps `PercentTypeConverter`, turns blank into null and null back into an empty
field, so a cleared VAT field is "no rate", never a silent 0 %.

### 2. Converters that can never fail

`Url` and `Content` accept effectively any non-blank string, so conversion never produces an
error and the model silently holds a useless value. `UrlSlug` rewrites instead of rejecting — it fails
only when nothing survives (`"!!!"`, since 10.0.0-preview.30) — so `"Gold"` binds as `"gold"`; for a
slug that must be valid as typed, bind `Slug`, which rejects instead of rewriting:

```csharp
UrlSlug.TryCreate("!!!", out var slug);   // false (true before 10.0.0-preview.30)
Url u = "total nonsense";                 // HasValue true, IsAbsolute false
```

**Do not reach for a string DataAnnotation to fix this.** The built-in attributes are typed for `string`
and misbehave on a value-object property:

| attribute on a VO property | what happens |
|---|---|
| `[StringLength(n)]` | `InvalidCastException: Unable to cast object of type 'Zonit.Extensions.UrlSlug' to type 'System.String'` — thrown out of `Validator.TryValidateObject` at runtime |
| `[Url]` | **always invalid** — `UrlAttribute` tests `value as string`, which is null for a struct |
| `[Required]` | **always valid** — a struct is never null |
| `[Range]`, `[RegularExpression]` | the same class of problem |

Validate the value object explicitly instead:

```csharp
private static string? Validate(PageModel model)
{
    if (!model.Slug.HasValue)
        return "Slug contains no usable characters.";

    if (model.Website.HasValue && !model.Website.IsAbsolute)
        return "Website must be an absolute URL.";

    return null;
}
```

For a reusable rule, write a `ValidationAttribute` that understands the type rather than casting:

```csharp
public sealed class HasValueAttribute : ValidationAttribute
{
    public override bool IsValid(object? value) => value switch
    {
        UrlSlug s => s.HasValue,
        Title t   => t.HasValue,
        Url u     => u.IsAbsolute,
        _         => value is not null,
    };
}
```

### 3. Dedicated converters

| type | converter | converts from | converts to |
|---|---|---|---|
| `Identity` | `IdentityTypeConverter` | `string` (Guid format), `Guid` | `string`, `Guid` |
| `Organization` | `OrganizationTypeConverter` | `string` (Guid), `Guid` | `string`, `Guid` |
| `Project` | `ProjectTypeConverter` | `string` (Guid), `Guid` | `string`, `Guid` |
| `Color` | `ColorTypeConverter` | `string` (hex / rgb / hsl / oklch) | `string` (`CssOklch`) |
| `FileSize` | `FileSizeTypeConverter` | `string` (`"1572864"`, `"1.5 MB"`), `long`, `int` | `string` (exact byte count), `long` |
| `Schedule` | `ScheduleTypeConverter` | `byte[]`, cron-like or base64 `string` | `byte[]`, `string` (cron or base64) |
| `Asset` | `AssetTypeConverter` | `byte[]`, `Stream`, `MemoryStream` | `byte[]`, `Stream` |

`IdentityTypeConverter` produces an **Id-only** identity — it never hydrates `Name`/`Roles`. Blank input
maps to `Identity.Empty`; a non-Guid string throws `FormatException`.

`ColorTypeConverter` maps blank to `Color.Transparent` and throws `FormatException` for an unparseable
string. Its `ConvertTo(string)` emits `CssOklch`, which `ConvertFrom` reads back to an equal colour.

`ScheduleTypeConverter`'s `ConvertTo(string)` emits text `ConvertFrom` reads back to an equal schedule:
a 6-field cron string (`"0 0 15 * * *"`) when cron can express it, otherwise base64 of the 20-byte
storage form (interval, `IsNow`, `MaxExecutions`, last day of month), and `""` for `Schedule.Empty`.
Other text throws `FormatException`. Before 10.0.0-preview.30 it emitted the human-readable
`ToString()` (`"Hour=15, Minute=0, Second=0"`), which it could not parse.

All of the above are reachable from Blazor's `BindConverter`, which falls back to
`TypeDescriptor.GetConverter(typeof(T))` for any type it does not handle natively. That is why
`<input @bind="…" />` and `<InputSelect @bind-Value="…" />` work on a value object. Note that
`BindConverter.TryConvertTo<T>` **propagates** the converter's `FormatException` instead of returning
`false`, so keep the candidate values valid (a fixed `<option>` list, an already-validated string).

## Blazor: what actually compiles

| markup | value-object property | result |
|---|---|---|
| `<InputText @bind-Value="…" />` | any VO | **compile error** (CS1503 / CS1662) |
| `<InputTextArea @bind-Value="…" />` | any VO | **compile error** |
| `<input @bind="…" />` | any VO with a `TypeConverter` | compiles; converts; **no validation message** |
| `<InputSelect @bind-Value="…" />` | any VO with a `TypeConverter` | compiles (`InputSelect<TValue>` is generic) |
| `<InputNumber @bind-Value="…" />` | `decimal` property | compiles — the `Price`/`Money` route |
| `<ValidationMessage For="() => …" />` | any VO | compiles |
| custom `InputBase<T>` component | any VO | compiles; **full validation** |

### Plain `@bind` — works, but silently

```razor
<input @bind="Model.Title" />
```

Round-trips correctly through `ValueObjectTypeConverter<Title>`. But `<input>` is not an `InputBase`, so
it never registers a field with the `EditContext`: a rejected value produces no `ValidationMessage`, only
a `FormatException` inside the binder. Use it for a display-only or already-validated field, not for
input you need to validate.

### The validated pattern: a small `InputBase<T>` component

Reach for this when a value-object field needs a real error message. `InputTitle.razor`:

```razor
@using System.Diagnostics.CodeAnalysis
@inherits InputBase<Title>

<input class="@CssClass" value="@CurrentValueAsString"
       @onchange="e => CurrentValueAsString = e.Value?.ToString()" />

@code {
    protected override string? FormatValueAsString(Title value) => value.Value;

    protected override bool TryParseValueFromString(
        string? value,
        [MaybeNullWhen(false)] out Title result,
        [NotNullWhen(false)] out string? validationErrorMessage)
    {
        if (Title.TryCreate(value, out result))
        {
            validationErrorMessage = null;
            return true;
        }

        result = Title.Empty;
        validationErrorMessage = $"{DisplayName ?? FieldIdentifier.FieldName} must be 1-{Title.MaxLength} characters.";
        return false;
    }
}
```

```razor
<EditForm Model="Model" OnValidSubmit="SaveAsync">
    <DataAnnotationsValidator />
    <InputTitle @bind-Value="Model.Title" DisplayName="Title" />
    <ValidationMessage For="() => Model.Title" />
</EditForm>
```

`TryParseValueFromString` calls `TryCreate`, so no constructor ever throws and the message comes from the
value object's own `MaxLength`.

### The simple alternative: bind a string, convert at the boundary

If a custom component is more than the field is worth, keep the edit model in `string`:

```csharp
public sealed class ArticleModel
{
    // Note the qualification: inside a class with a property named `Title`, the bare name
    // `Title` binds to that property, not to the value-object type -> CS0120.
    [Required, StringLength(Zonit.Extensions.Title.MaxLength,
                            MinimumLength = Zonit.Extensions.Title.MinLength)]
    public string Title { get; set; } = "";

    [Required, StringLength(Zonit.Extensions.Description.MaxLength)]
    public string Description { get; set; } = "";
}
```

```razor
<InputText @bind-Value="Model.Title" />
<ValidationMessage For="() => Model.Title" />
```

```csharp
// safe: validation already passed
var article = new Article { Title = new Zonit.Extensions.Title(Model.Title) };
```

`MaxLength` and `MinLength` are `const`, so they are legal in an attribute argument — the rule still
lives in exactly one place.

### `Price` and `Money`: bind as decimal

Neither type carries a `[TypeConverter]`, so string binding does nothing useful. Both convert implicitly
to and from `decimal`, which is exactly what `InputNumber<decimal>` wants:

```csharp
public sealed class ProductModel
{
    [Range(0, 1_000_000)]
    public decimal Price { get; set; }          // bind this
    public Currency Currency { get; set; } = Currency.PLN;
}
```

```razor
<InputNumber @bind-Value="Model.Price" step="0.01" />
<InputSelect @bind-Value="Model.Currency">
    @foreach (var c in Currency.GetKnownCurrencies())
    {
        <option value="@c.Code">@c.ToDisplayString()</option>
    }
</InputSelect>
```

```csharp
var product = new Product { Price = new Price(Model.Price), Currency = Model.Currency };
```

If you must accept a free-text amount (an import field, a CSV cell), parse it explicitly — `Price.Parse`
and `Money.Parse` accept both `,` and `.` regardless of culture and reject input over 512 characters.
See `.zonit/extensions/core/money.md`.

### `Asset`: use `InputFile`

```razor
<InputFile OnChange="OnFileSelected" accept="image/*" />
```

```csharp
private Asset _file = Asset.Empty;
private string? _error;

private async Task OnFileSelected(InputFileChangeEventArgs e)
{
    await using var stream = e.File.OpenReadStream(maxAllowedSize: 10 * 1024 * 1024);
    using var buffer = new MemoryStream();
    await stream.CopyToAsync(buffer);

    if (!Asset.TryCreate(buffer.ToArray(), e.File.Name, out _file))
    {
        _error = "File is empty or exceeds 100 MB.";
        return;
    }

    var result = _file.Validate(AssetValidationOptions.Images());
    _error = result.IsValid ? null : string.Join(" ", result.Errors);
}
```

`buffer.ToArray()` produces a fresh array, which the `Asset` then owns — do not write into it afterwards.
See `.zonit/extensions/core/assets.md`.

## Making your own value object participate

Implement `IParsable<T>`, and add the length constants if you want a specific message. No
registration:

```csharp
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Zonit.Extensions.Converters;

[TypeConverter(typeof(ValueObjectTypeConverter<Sku>))]
public readonly struct Sku : IEquatable<Sku>, IParsable<Sku>   // 1. IParsable<Sku> — a compile-time requirement
{
    public const int MinLength = 3;      // 2. public static/const, BOTH of them, or you get
    public const int MaxLength = 32;     //    "Sku is invalid." instead of a real message

    public static readonly Sku Empty = default;

    private readonly string? _value;
    public string Value => _value ?? string.Empty;
    public bool HasValue => !string.IsNullOrWhiteSpace(_value);

    private Sku(string value) => _value = value;

    // 3. the converter reads through TryParse and writes ToString(): keep them the inverse of each other
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Sku result)
        => TryCreate(s, out result);

    public static Sku Parse(string s, IFormatProvider? provider)
        => TryParse(s, provider, out var result) ? result : throw new FormatException($"'{s}' is not a Sku.");

    public static bool TryCreate(string? value, out Sku sku)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length < MinLength || trimmed.Length > MaxLength)
        {
            sku = Empty;
            return false;
        }

        sku = new Sku(trimmed);
        return true;
    }

    public bool Equals(Sku other) => string.Equals(Value, other.Value, StringComparison.Ordinal);
    public override bool Equals(object? obj) => obj is Sku s && Equals(s);
    public override int GetHashCode() => Value.GetHashCode(StringComparison.Ordinal);
    public override string ToString() => Value;
}
```

A type without `IParsable<T>` does not compile with the converter (CS0315/CS0453). Before 11.0 the
converter found `TryCreate(string?, out T)` and a `Value` property by reflection and failed at run time
with `InvalidOperationException: Type Sku does not have a TryCreate method.`; a custom type that already
implements `IParsable<T>` now binds through `TryParse` and writes `ToString()` — check they agree with
`TryCreate` and `Value`.

For JSON of a string-backed struct, `[JsonConverter(typeof(ValueObjectJsonConverter<Sku>))]` (since 11.0;
needs `ISpanParsable<Sku>`) reads a string through `TryParse` — `default` when it does not parse, a
`JsonException` for a non-string token — and writes `ToString()`. Otherwise add your own
`JsonConverter<Sku>` and put `[JsonConverter(typeof(SkuJsonConverter))]` on the struct.

## Known limitations

- `ValueObjectTypeConverter<T>` still reads `MinLength` and `MaxLength` **by reflection**, guarded with
  `[DynamicallyAccessedMembers(PublicFields)]` on the generic parameter, so it works under trimming as
  long as the converter is referenced through the `[TypeConverter]` attribute. Parsing and formatting
  are direct calls.
- There is no Blazor input component for value objects in this package. `Zonit.Extensions.Website` and
  `Zonit.Extensions.Website.MudBlazor` are where UI components live — see
  `.zonit/extensions/website/pages.md`.
