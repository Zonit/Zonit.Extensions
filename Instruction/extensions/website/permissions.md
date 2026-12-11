---
description: "[RequirePermission] and [RequireRole], the synthetic policy provider, the claim contract, and the session cookie scheme."
globs: "**/*Auth*.cs"
---

# Authorization: permissions, roles and the Session scheme

Everything here is registered by `AddWebsite`. You do **not** register policies, do **not** add
authorization handlers, and do **not** call `AddAuthorization` again.

The two attributes live in `Zonit.Extensions.Website.Authentication`.

## [RequirePermission]

```csharp
using Zonit.Extensions.Website.Authentication;

[RequirePermission("orders.read")]
public partial class OrdersPage { }
```

```razor
@page "/orders"
@using Zonit.Extensions.Website.Authentication
@attribute [RequirePermission("orders.read")]
```

```csharp
// Minimal API — the attribute is its own requirement, so pass the instance:
app.MapGet("/orders", () => Results.Ok())
   .RequireAuthorization(new RequirePermissionAttribute("orders.read"));
```

`RequirePermissionAttribute` derives from `AuthorizeAttribute` and implements both
`IAuthorizationRequirement` and `IAuthorizationRequirementData` (.NET 8+). The attribute *is* the
requirement, so there is nothing to register. It is `AllowMultiple = true` and `Inherited = true`;
multiple attributes are ANDed.

The token goes through the `Permission` value object at construction time, which means it is
validated and normalised eagerly:

```
new RequirePermissionAttribute("Orders.READ").Token   // "orders.read"
new RequirePermissionAttribute("Orders.READ").Policy  // "zonit:permission:orders.read"
new RequirePermissionAttribute("Not A Token")         // ArgumentException: Permission must
                                                      // consist of dot-separated tokens of
                                                      // [a-z0-9_-*] characters
```

Wildcards are evaluated by `Permission.Implies`. **A `*` matches exactly one token**, except that
a trailing `*` may also match zero — it is *not* the "matches any remaining depth" wildcard people
expect from AWS IAM (the XML doc on `Permission.Implies` claimed "zero or more sub-tokens" before
10.0.0-preview.30; it now matches this table). Measured:

| Granted | Required | Result |
|---|---|---|
| `admin.*` | `admin` | granted (trailing `*` matches zero) |
| `admin.*` | `admin.settings` | granted |
| `admin.*` | `admin.settings.write` | **denied** — one `*`, two tokens |
| `admin.*.*` | `admin.settings.write` | granted |
| `admin` | `admin.settings` | denied |
| `*` | `anything` | granted |
| `*` | `anything.at.all` | **denied** |
| `admin.*` | `billing.read` | denied |

Size the grant to the deepest token you actually check, or grant several tokens.

**Put wildcards in the grant, never in the requirement.** The handler asks
`granted.Implies(required)`, so a requirement of `admin.*` is satisfied only by a user who
literally holds `admin.*` (or `admin.*.*`). `admin`, `admin.users` and even `*` are all denied
against it. `[RequirePermission("admin.*")]` and `SiteOptions.Permission = "admin.*"` are
therefore almost never what you meant — use a concrete token such as `"admin.access"`.

Multiple `[RequirePermission]` attributes on one type are ANDed: two attributes produce two
requirements and the user must satisfy both.

An unauthenticated principal always fails — the handler returns without succeeding when
`User.Identity.IsAuthenticated` is false.

## The policy provider, and the trap in it

`AddWebsite` installs `PermissionPolicyProvider` with `services.Replace(...)`, so it is the app's
one and only `IAuthorizationPolicyProvider`. `GetPolicyAsync(name)` tries, in order:

1. `name` starts with `zonit:permission:` → synthesise a permission policy for the suffix;
   `name` starts with `zonit:role:` → synthesise a role policy for the suffix (11.0+).
2. `Permission.TryCreate(name)` succeeds → synthesise a permission policy for `name`.
3. otherwise → defer to `DefaultAuthorizationPolicyProvider` (i.e. `AddPolicy(...)` registrations).

Step 2 is what makes bare tokens usable as policy names everywhere ASP.NET takes a policy string:

```razor
<AuthorizeView Policy="orders.read">
    <Authorized><OrdersTable /></Authorized>
    <NotAuthorized><p>No access.</p></NotAuthorized>
</AuthorizeView>
```

```csharp
app.UseWebsite<App>("/admin", o => o.Permission = "admin.access");  // SiteOptions.Permission
```

**The trap:** step 2 runs *before* step 3, and `Permission.TryCreate` trims, lowercases and then
matches `^([a-z0-9_-]+|\*)(\.([a-z0-9_-]+|\*))*$`. So an ordinary custom policy name is silently
swallowed:

```csharp
services.AddAuthorization(o => o.AddPolicy("Over18", p => p.RequireClaim("age", "18")));
// [Authorize(Policy = "Over18")] now evaluates a permission check for the token "over18".
// The registered policy is never consulted; a user with age=18 is DENIED.
```

Any policy name made only of letters, digits, `_`, `-`, `.` and `*` is shadowed — `Over18`,
`AdminOnly`, `can-edit`, `tier.gold`. Names containing a character outside that set fall through
correctly (`"Admin Only"` works, because of the space). If you need custom policies alongside
Zonit permissions, give them a name the permission grammar rejects — a space, a colon or a slash
is enough — or express the rule as a permission token instead.

## [RequireRole]

```csharp
[RequireRole("admin")]
public partial class AdminPage { }
```

Works as an attribute on pages, components, endpoints and controllers since 11.0. It sets
`Policy = "zonit:role:{role}"`, which `PermissionPolicyProvider` now resolves to the
`RequireRoleAttribute` requirement (checked by `RoleAuthorizationHandler` against `ClaimTypes.Role`
claims). Before 11.0 that name was unknown and the attribute threw
`InvalidOperationException: The AuthorizationPolicy named: 'zonit:role:admin' was not found.` —
the 10.x workaround `[Authorize(Roles = "admin")]` keeps working too.

`AuthorizeView Policy="zonit:role:admin"` resolves the same way. `Role` tokens are validated and
lowercased at construction (`^[a-z0-9][a-z0-9_\-]*$`, max 64), so `new RequireRoleAttribute("bad role!")`
throws `ArgumentException`.

## .NET 11: `IAuthorizationRequirementData` everywhere — why the policy names stay

.NET 11 (PR dotnet/aspnetcore#67765) adds `AuthorizationPolicy.CombineAsync(provider, IEnumerable<object> metadata)`
and routes MVC's `AuthorizeFilter`, SignalR hub methods and Blazor's `AuthorizeRouteView` through it,
so they honour `IAuthorizationRequirementData` the way `AuthorizationMiddleware` has since .NET 8.
Verified in this repository's tests (`AuthorizationMetadataTests`):

| Path | Reads | `[RequirePermission]` / `[RequireRole]` |
|---|---|---|
| page endpoint (`AuthorizationMiddleware`, SSR/first request) | `IAuthorizeData` + requirement data | enforced |
| `AuthorizeRouteView` / `ZonitRouteView` (interactive navigation) | `IAuthorizeData` + requirement data (new in 11) | enforced; a requirement-only attribute (no `Policy`) is enforced too |
| `<AuthorizeView Policy="…">` | **only** its `Policy` / `Roles` strings — it has no attribute to read | needs `PermissionPolicyProvider` (`"orders.read"`, `"zonit:permission:orders.read"`, `"zonit:role:admin"`) |
| `CombineAsync(provider, IEnumerable<IAuthorizeData>)` and other `IAuthorizeData`-only readers (third-party tooling, hand-written menu filters) | `IAuthorizeData` only | enforced **only because of the synthetic `Policy`** |

So the synthetic `Policy` is **kept** on both attributes. Removing it would be safe for every
framework path above, but any code that still reads only `IAuthorizeData` would see a bare
`[Authorize]` and let **any signed-in user** through — fail-open, silently. On the .NET 11 paths an
attribute that is both `IAuthorizeData` and `IAuthorizationRequirementData` contributes through both
("contributes to each", per the PR), so the requirement is evaluated twice: redundant, never
contradictory.

`PermissionPolicyProvider` stays for the same reasons: `<AuthorizeView Policy="orders.read">`,
`SiteOptions.Permission` and `[Authorize(Policy = "…")]` pass policy **names**, and only the
provider turns a name into a requirement.

## The claim contract

`IdentityClaimsBuilder` (static, `Zonit.Extensions.Website.Authentication`) is the single place
that converts between the `Identity` value object and a `ClaimsPrincipal`. Every part of the stack
goes through it — the cookie handler, the Blazor `AuthenticationStateProvider` and
`SessionMiddleware` — so the shapes cannot drift.

| Constant | Value |
|---|---|
| `IdentityClaimsBuilder.AuthenticationType` | `"Zonit"` |
| `IdentityClaimsBuilder.PermissionClaimType` | `"zonit:permission"` |

`Build(Identity)` emits:

| Claim type | Source | Notes |
|---|---|---|
| `ClaimTypes.NameIdentifier` | `Identity.Id` | always, as a Guid string |
| `ClaimTypes.Name` | `Identity.Name` | only when the `Title` has a value |
| `ClaimTypes.Role` | one per `Identity.Roles` | so `User.IsInRole("admin")` and `[Authorize(Roles=…)]` work |
| `zonit:permission` | one per `Identity.Permissions` | wildcards preserved; `Implies` does the matching |

An `Identity` without a value produces an empty `ClaimsIdentity` (unauthenticated).

`Read(ClaimsPrincipal?)` is the exact inverse and is deliberately forgiving:

```csharp
Identity identity = IdentityClaimsBuilder.Read(httpContext.User);
```

- not authenticated → `Identity.Empty`
- `NameIdentifier` missing, unparseable, or `Guid.Empty` → `Identity.Empty`
- a malformed individual role/permission claim is skipped, not thrown on
- claims are collected across **all** inner identities of the principal, so a second scheme
  (OIDC, cookie) contributes too; on a conflict the first authenticated identity wins

**`Build` and `Read` must stay in sync.** If you add a claim to one, add it to the other — nothing
enforces the pairing, and the failure mode is state that survives SSR and silently disappears
after hydration.

## The Session cookie scheme

Unless the host already has authentication, `AddWebsite` registers:

- scheme name `"Zonit"` (`AuthExtensions.SchemeName`), set as both `DefaultAuthenticateScheme` and `DefaultChallengeScheme`
- handler `AuthenticationSchemeService`, which reads the cookie named `"Session"`
  (`AuthExtensions.SessionCookieName`), calls `IAuthSource.GetByTokenAsync(value, ct)` and builds
  the principal through `IdentityClaimsBuilder`

Behaviour: no cookie → `AuthenticateResult.NoResult()`; cookie present but the source returns no
identity → `AuthenticateResult.Fail("Unauthorized")`; a `MapStaticAssets` endpoint that no
authorization rule applies to → `NoResult()` **without calling `IAuthSource`** (below).

The answer is cached per token for `SessionAuthenticationOptions.CacheDuration` (60 s; in memory,
SHA-256 key, linked to the user id) — sign-out and role changes must call `IAuthSessionCache`. See "The
session token cache" in `.zonit/extensions/auth/auth.md`.

`IAuthSource` is resolved from the request scope only when a lookup actually happens — the handler
no longer takes it in its constructor, so a static-asset request does not even construct your data
adapter (and its `DbContext`).

### Static assets never reach `IAuthSource`

`UseAuthentication()` runs before endpoints, so it used to resolve the `Session` cookie for every
CSS, JS, font and image file a signed-in user loaded — dozens of `GetByTokenAsync` calls (and their
database queries) per page. The handler now looks at the **matched endpoint** and skips the lookup
when all of these hold:

- the endpoint carries `StaticAssetDescriptor` — the marker `MapStaticAssets` puts on its endpoints
  and on nothing else;
- it has no authorization metadata of its own (`IAuthorizeData`, `AuthorizationPolicy`,
  `IAuthorizationRequirementData`);
- no `AuthorizationOptions.FallbackPolicy` is configured, or the endpoint allows anonymous access.

The request then proceeds anonymously, exactly like a request without the cookie. Everything else —
pages, `/_blazor`, minimal APIs, controllers, a file-serving middleware in `o.Use(...)` — still
authenticates. The decision is deliberately **not** made from `WebsiteRequestFilter`'s extension
list: a `.json` API or a private `.pdf` handler needs the principal, and an extension list would
silently make them anonymous.

What still authenticates an asset request:

| Situation | Why |
|---|---|
| `FallbackPolicy` set (e.g. `RequireAuthenticatedUser()`) | the fallback policy applies to assets, so the principal is needed |
| authorization added to the asset endpoints by a hook | the endpoint asks for it |
| host mounts **only** sub-Sites (`UseWebsite("/admin", …)` and no root mount) | `WebApplication` then adds its own `UseAuthentication()` in front of every branch, before any Site has routed — no endpoint is known yet, so the handler cannot tell an asset from a page |

A host with a root mount (sub-mounts first, root last — the order `UseWebsite` enforces) has no
framework-added authentication in front, and assets of every mount skip the lookup. In the
sub-Sites-only case the token cache still keeps those lookups off the database after the first one.

The rest of the flow per request:

1. `UseAuthentication()` runs the scheme once and caches the result on the request.
2. `SessionMiddleware` projects `HttpContext.User` back into the scoped `IAuthenticatedRepository`
   via `IdentityClaimsBuilder.Read` — **no second database round trip**, and only when the
   repository is still empty for that scope.
3. `SessionAuthenticationService` (the Blazor `AuthenticationStateProvider`) builds the cascading
   `AuthenticationState` from `IAuthenticatedProvider.Current` and re-raises it on
   `IAuthenticatedProvider.OnChange`, so a sign-in inside a live circuit updates `<AuthorizeView>`
   without a page reload. It is also an `IHostEnvironmentAuthenticationStateProvider`: a circuit takes
   its identity from its own connection, and .NET 11's circuit authentication refresh re-checks it
   every half `Auth:Session:TicketLifetime` (5 min) — a revoked session signs it out, changed roles
   re-render. See "Circuits re-check their session" in `.zonit/extensions/auth/auth.md`.
4. `AuthStateBridge` carries the identity across the prerender → circuit boundary when the app has
   replaced the provider; with the kernel's own it defers to the connection. See
   `.zonit/extensions/website/hydration.md`.

Static assets, `/_framework/`, `/_content/` and `/lib/` skip steps 2–3 entirely; `MapStaticAssets`
endpoints also skip the `IAuthSource` lookup in step 1 (see above).

You supply `IAuthSource` — it is the consumer contract. See `.zonit/extensions/auth/auth.md`.

### The AddAuthentication-before-AddWebsite trap

`AddWebsite` registers the Zonit scheme only when nothing else has registered an
`IAuthenticationSchemeProvider` yet:

```csharp
// BROKEN — the "Zonit" scheme is never registered, the Session cookie is never read,
// and every request is anonymous no matter what IAuthSource returns.
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie();
builder.Services.AddWebsite(o => o.AddArea<ShopArea>());
```

Observed result: schemes `[Cookies]`, no `Zonit`.

```csharp
// CORRECT — AddWebsite first; extra schemes stack on top and the Zonit defaults stay.
builder.Services.AddWebsite(o => o.AddArea<ShopArea>());
builder.Services.AddAuthentication().AddCookie("External");
```

Observed result: schemes `[Zonit, External]`, `DefaultAuthenticateScheme = Zonit`.

If you genuinely want a different default scheme, call `AddWebsite` first and then
`services.Configure<AuthenticationOptions>(o => o.DefaultAuthenticateScheme = "…")`, so the Zonit
handler is still registered and available.

## Gating whole mounts

`SiteOptions.Permission` applies `RequireAuthorization(value)` to the Site's Razor Components
endpoints:

```csharp
app.UseWebsite<App>("/admin", o =>
{
    o.Permission = "admin.access";  // resolved by PermissionPolicyProvider
    o.AddArea<AdminArea>();
});
```

This covers the routable pages and the `/_blazor` hub endpoints of that mount. It does **not**
cover minimal-API endpoints added from `IWebsiteArea.MapEndpoints` / `SiteOptions.MapEndpoints`,
nor the static-assets endpoint — verified by inspecting the built endpoint metadata. Guard those
explicitly:

```csharp
public void MapEndpoints(IEndpointRouteBuilder endpoints)
    => endpoints.MapPost("/orders/import", () => Results.Ok())
                .RequireAuthorization("orders.write");
```

## Known limitations

- **`PermissionPolicyProvider` shadows custom policy names** that happen to match the permission
  grammar, including ones registered through `AddAuthorization(o => o.AddPolicy(...))`. The
  registered policy is never evaluated and there is no warning.
- **`SiteOptions.Permission` does not reach area/site minimal-API endpoints.**
- **The prerender identity snapshot is off under `PublishTrimmed`.** `AuthStateBridge` is gated on
  `JsonSerializer.IsReflectionEnabledByDefault`, which the SDK turns off for any trimmed publish — not
  only `PublishAot` — and it logs nothing when it skips. With the kernel's provider the circuit still
  gets its identity, from its own connection (11.0); an app that replaces the
  `AuthenticationStateProvider` starts the interactive render anonymous. See
  `.zonit/extensions/website/hydration.md`.
- **`RequirePermissionAttribute`'s XML doc names `FormatException`** for an invalid token; the
  constructor actually throws `ArgumentException` via `Permission.Create`.
