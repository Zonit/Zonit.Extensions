---
description: "What AddZonitAuth registers, implementing the IAuthSource adapter, and how sign-in and sign-out actually work in a Website host."
globs: "**/*AuthSource.cs"
---

# Auth — the identity contract

`Zonit.Extensions.Auth` is a **framework-agnostic core**. Its whole job is to define one contract you
implement (`IAuthSource`) and to carry the resulting `Identity` value object through one unit of work
(HTTP request, Blazor circuit, background job). It has no ASP.NET Core reference at all.

Everything web — the `"Zonit"` cookie scheme, `SessionMiddleware`, `[RequirePermission]`, the Blazor
`AuthenticationStateProvider` — lives in **`Zonit.Extensions.Website`** and is wired by `AddWebsite()` /
`UseWebsite<TApp>()`. See `.zonit/extensions/website/permissions.md` and
`.zonit/extensions/website/hosting.md`.

## Read this before writing any auth code

| Trap | Reality |
|---|---|
| "I need to call `AddZonitAuth()` in my web app" | `AddWebsite()` already calls it. Calling it again is harmless (all `TryAdd`) but signals a misunderstanding. |
| "If I forget to register `IAuthSource` it will fail at startup" | It will not. `AddZonitAuth()` `TryAdd`s an internal `NullAuthSource` that answers `Identity.Empty` / `null` to everything. The app boots and every request is anonymous. **No exception, no warning, no log.** |
| "Registering `IAuthSource` also covers `IUserDirectory`" | It does not — they are two separate DI keys. Register your class under both or `IUserDirectory` silently stays `NullAuthSource`. |
| "I'll use `TryAddScoped<IAuthSource, MyAuthSource>()` to be safe" | Verified: after `AddWebsite()` / `AddZonitAuth()` this is a **silent no-op** and you stay anonymous. Use `AddScoped` (last registration wins), or register before. |
| `if (auth.Current != null)` | Compiles and is **always true**. `Identity` is a `readonly struct`. Test `auth.Current.HasValue` or `auth.IsAuthenticated`. |
| "`HasPermission` with an empty token is safe" | `me.HasPermission("")` returns **`true`** — an empty `Permission` is universally allowed. Never feed it an unvalidated string. |
| "I'll build the VOs straight from my DB strings" | `new Permission(x)` / `new Role(x)` / `new Title(x)` **throw** `ArgumentException` on malformed or over-long input, and the implicit `string` → VO conversions throw too. One bad row 500s the request. Use `TryCreate`. |
| `app.UseAuthExtension()` | **Does not exist.** There is no such method anywhere in the repo. The pipeline comes from `app.UseWebsite<TApp>(...)`. |
| `HttpContext.SignInAsync("Zonit", principal)` | **Throws.** See "Sign-in and sign-out" below. |
| `IHostedService` taking `IAuthenticatedProvider` | Fails at startup — both the provider and the repository are **scoped**. Verified: `Cannot resolve scoped service 'Zonit.Extensions.Auth.IAuthenticatedProvider' from root provider.` Create a scope inside the service. |

## What `AddZonitAuth()` actually registers

Seven services, all `TryAdd`:

| Service | Implementation | Lifetime | Role |
|---|---|---|---|
| `IAuthenticatedRepository` | `AuthenticatedRepository` (internal) | scoped | write side — `Initialize(identity)` |
| `IAuthenticatedProvider` | `AuthenticatedService` (internal) | scoped | read side — `Current`, `IsAuthenticated`, `OnChange`, and the user's settings (`GetSettingAsync`, see `.zonit/extensions/auth/user-settings.md`) |
| `IAuthSource` | `NullAuthSource` (internal) | scoped | fallback: every token → `Identity.Empty` |
| `IUserDirectory` | `NullAuthSource` (internal) | scoped | fallback: every lookup → `null` |
| `IAuthSessionCache` | `NullAuthSessionCache` | singleton | no-op; `AddWebsite()` replaces it with the token cache |
| `IUserSettingsSource` | `NullUserSettingsSource` (internal) | singleton | fallback: stores nothing, every setting is its default |
| `UserSettingsService` | internal | scoped | reads and saves the settings for the provider and the page classes |

It registers **no** authentication scheme, **no** middleware, **no** `IAuthorizationHandler`, **no**
`IAuthorizationPolicyProvider`, and nothing Blazor. There is no `UseAuthExtension()` counterpart.

`Zonit.Extensions.Website.AddWebsite()` calls it for you, alongside Cultures, Organizations, Projects
and Tenants. In a web host you only ever write your own `IAuthSource` registration.

```csharp
using Zonit.Extensions;   // AddZonitAuth lives in namespace Zonit.Extensions

builder.Services.AddZonitAuth();   // console / worker / MAUI / WASM host
```

## The contract you implement: `IAuthSource`

```csharp
namespace Zonit.Extensions.Auth;

public interface IAuthSource
{
    Task<Identity> GetByTokenAsync(string token, CancellationToken cancellationToken = default);
    Task<UserModel?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
}
```

| Member | Called by the framework? |
|---|---|
| `GetByTokenAsync` | **Yes** — at most once per HTTP request, and only on a token-cache miss (60 s by default — see "The session token cache"), from `AuthenticationSchemeService.HandleAuthenticateAsync` in `Zonit.Extensions.Website`, with the value of the `Session` cookie. Not called for static-asset requests (`MapStaticAssets` endpoints without authorization). Return `Identity.Empty` for unknown/expired tokens; the request is then anonymous. **Throw** when the store cannot answer (database down, timeout) — never return `Identity.Empty` for that: it signs open circuits out (see "A store outage is not a sign-out"). |
| `GetByIdAsync` | **No.** Nothing in Zonit calls it. It is a required member purely so your own profile/admin pages have a named contract. |

`IUserDirectory` (one member, `GetByUserNameAsync`) is optional and likewise never called by Zonit.

```csharp
using Zonit.Extensions;        // Identity, Title, Role, Permission
using Zonit.Extensions.Auth;   // IAuthSource, IUserDirectory, UserModel, CredentialModel

internal sealed class MyAuthSource(MyDb db) : IAuthSource, IUserDirectory
{
    public Task<Identity> GetByTokenAsync(string token, CancellationToken cancellationToken = default)
    {
        var s = db.Sessions.FirstOrDefault(x => x.Token == token);
        if (s is null || s.ExpiresAt < DateTime.UtcNow)
            return Task.FromResult(Identity.Empty);   // unknown / expired == anonymous

        return Task.FromResult(new Identity(
            id:          s.UserId,                    // ArgumentException if Guid.Empty
            name:        Title.TryCreate(s.DisplayName, out var t) ? t : Title.Empty,
            roles:       ToRoles(s.Roles),
            permissions: ToPermissions(s.Permissions)));
    }

    // Never called by Zonit — it is here for your own profile / admin pages.
    public Task<UserModel?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var u = db.Users.FirstOrDefault(x => x.Id == id);
        return Task.FromResult<UserModel?>(u is null ? null : new UserModel
        {
            Id          = u.Id,
            Name        = u.UserName,
            FirstName   = u.FirstName,
            LastName    = u.LastName,
            Roles       = [.. u.Roles],
            Policy      = [.. u.Permissions],   // "Policy" holds PERMISSION tokens
            Credentials = [new CredentialModel { Method = "email", Value = u.Email }],
        });
    }

    public Task<UserModel?> GetByUserNameAsync(string userName, CancellationToken cancellationToken = default)
    {
        var id = db.Users.FirstOrDefault(x => x.UserName == userName)?.Id ?? Guid.Empty;
        return id == Guid.Empty ? Task.FromResult<UserModel?>(null) : GetByIdAsync(id, cancellationToken);
    }

    // Role / Permission constructors THROW on malformed input. Never build them
    // straight from a database string with new Role(x) — one bad row 500s the request.
    private static List<Role> ToRoles(IEnumerable<string> raw)
    {
        List<Role> list = [];
        foreach (var s in raw)
            if (Role.TryCreate(s, out var r)) list.Add(r);
        return list;
    }

    private static List<Permission> ToPermissions(IEnumerable<string> raw)
    {
        List<Permission> list = [];
        foreach (var s in raw)
            if (Permission.TryCreate(s, out var p)) list.Add(p);
        return list;
    }
}
```

Register it. One class implementing both contracts needs **two** registrations pointing at one instance:

```csharp
builder.Services.AddScoped<MyAuthSource>();
builder.Services.AddScoped<IAuthSource>(sp => sp.GetRequiredService<MyAuthSource>());
builder.Services.AddScoped<IUserDirectory>(sp => sp.GetRequiredService<MyAuthSource>());
```

| Registration | Result (verified at runtime) |
|---|---|
| `AddScoped<IAuthSource, MyAuthSource>()` **before** `AddWebsite()` | Yours wins — the framework's `TryAdd` is skipped. |
| `AddScoped<IAuthSource, MyAuthSource>()` **after** `AddWebsite()` | Yours wins — last registration wins for `GetRequiredService`. (`GetServices<IAuthSource>()` then returns 2.) |
| `TryAddScoped<IAuthSource, MyAuthSource>()` **after** `AddWebsite()` | **`NullAuthSource` wins.** Silently anonymous. |

## Reading the current identity

```csharp
using Zonit.Extensions;
using Zonit.Extensions.Auth;

public sealed class OrderService(IAuthenticatedProvider auth)
{
    public void Guard()
    {
        if (!auth.IsAuthenticated)                       // default interface member
            throw new UnauthorizedAccessException();

        Identity me = auth.Current;                      // Identity.Empty when anonymous
        Guid id = me.Id;
        string display = me.Name.Value;                  // Name is a Title VO
        bool canRead = me.HasPermission("orders.read");  // wildcard-aware
        bool isAdmin = me.IsInRole("admin");
    }
}
```

```razor
@inject IAuthenticatedProvider Auth

@if (Auth.IsAuthenticated)
{
    <p>Hello, @Auth.Current.Name</p>
}
```

`IsAuthenticated` is a *default interface member* — reachable only through the `IAuthenticatedProvider`
type, not through a concrete implementation.

Wildcard semantics come from `Permission.Implies` in `Zonit.Extensions`: a `*` matches **exactly one**
token, and a trailing `*` may also match zero — never more than one, so `orders.*` does not cover
`orders.read.all` (grant `orders.*.*` for that). Measured against a holder of `orders.*`:

| Check | Result |
|---|---|
| `HasPermission("orders.read")` | `true` |
| `HasPermission("orders")` | `true` — trailing `*` also matches the bare prefix |
| `HasPermission("orders.read.all")` | `false` — one `*`, two tokens |
| `HasPermission("Orders.Read")` | `true` — the constructor lowercases |
| `HasPermission("billing.read")` | `false` |
| `HasPermission("")` | **`true`** — empty permission is universally allowed |
| `HasPermission("orders read")` | throws `ArgumentException` from the implicit conversion |

Details of the value objects themselves: `.zonit/extensions/core/auth-value-objects.md`.

## Sign-in and sign-out are entirely your code

The `"Zonit"` scheme is a **read-only** `AuthenticationHandler`. It implements neither
`IAuthenticationSignInHandler` nor `IAuthenticationSignOutHandler`. Verified against a live host:

```text
http.SignInAsync("Zonit", principal)
  -> InvalidOperationException: The authentication handler registered for scheme 'Zonit' is
     'AuthenticationSchemeService' which cannot be used for SignInAsync.

http.SignOutAsync("Zonit")
  -> InvalidOperationException: ... which cannot be used for SignOutAsync.
```

Do not call them. Signing in means: validate the credentials yourself, persist a session token in your
own store, and write the cookie the scheme reads. The package contributes only the two names.

| Constant | Value |
|---|---|
| `AuthExtensions.SchemeName` | `"Zonit"` |
| `AuthExtensions.SessionCookieName` | `"Session"` |

```csharp
using Zonit.Extensions.Auth;   // AuthExtensions

public static async Task<IResult> SignIn(
    HttpContext http, string userName, string password, MyDb db, CancellationToken ct)
{
    var token = await IssueSessionTokenAsync(db, userName, password, ct);
    if (token is null)
        return Results.Unauthorized();

    http.Response.Cookies.Append(AuthExtensions.SessionCookieName, token, new CookieOptions
    {
        HttpOnly    = true,
        IsEssential = true,
        Secure      = http.Request.IsHttps,
        SameSite    = SameSiteMode.Lax,
        Expires     = DateTimeOffset.UtcNow.AddDays(14),
    });

    return Results.Redirect("/");
}

public static IResult SignOut(HttpContext http)
{
    http.Response.Cookies.Delete(AuthExtensions.SessionCookieName);   // also revoke it server-side
    return Results.Redirect("/");
}
```

`AuthExtensions` is a class of **constants only** — despite the name it has no extension methods.

### Tell the token cache when a session changes — `IAuthSessionCache`

In a web host the `"Zonit"` scheme caches what a token resolves to (60 s by default, see the next
section), so revoking a session row in your database is **not** enough on its own: the cached answer
keeps the user signed in until it expires. Call `IAuthSessionCache` (namespace `Zonit.Extensions.Auth`)
whenever what a token resolves to changes:

| Event | Call |
|---|---|
| sign-out, session revoked, token rotated | `InvalidateTokenAsync(token)` |
| role or permission granted/removed, user disabled/deleted, "sign out everywhere" | `InvalidateUserAsync(userId)` |
| a token that starts resolving (pre-auth token upgraded after 2FA, row committed after the cookie was written) | `InvalidateTokenAsync(token)` — unknown answers are cached too |

```csharp
public static async Task<IResult> SignOut(HttpContext http, MyDb db, IAuthSessionCache sessions, CancellationToken ct)
{
    if (http.Request.Cookies[AuthExtensions.SessionCookieName] is { Length: > 0 } token)
    {
        await db.RevokeSessionAsync(token, ct);           // your store first
        await sessions.InvalidateTokenAsync(token, ct);   // then the cache
    }

    http.Response.Cookies.Delete(AuthExtensions.SessionCookieName);
    return Results.Redirect("/");
}

public async Task GrantRoleAsync(Guid userId, Role role, CancellationToken ct)
{
    await _db.AddRoleAsync(userId, role, ct);
    await _sessions.InvalidateUserAsync(userId, ct);      // every session of that user, at once
}
```

Order matters: change your store **first**, invalidate **second** — the other way round, a request in
between re-caches the old answer, and the open tabs are re-checked against the old row. Without
`Zonit.Extensions.Website` the registered implementation is a no-op, so plug-in code can call it
unconditionally.

**Open tabs follow at once.** On the node where it runs, each call also re-checks the live interactive
circuits it concerns — those whose connection carried that token, or is signed in as that user — and
returns once they were handed the answer: a revoked session is signed out of every open tab, a removed
role disappears from it, without a reload and without waiting for the circuit's next authentication
refresh. See "Invalidation reaches open tabs at once" below.

### The session token cache

`AddWebsite()` puts an in-memory cache in front of `IAuthSource.GetByTokenAsync`:

| | |
|---|---|
| key | `zonit:auth:session:` + lowercase hex **SHA-256** of the token — the raw token never becomes a key (keys show up in dumps and diagnostics) |
| per user | every positive entry is linked to its user id — what `InvalidateUserAsync` expires, all of that user's sessions at once |
| `CacheDuration` | default **60 s**; `00:00:00` turns the cache off (one lookup per request, the pre-11.0 behaviour) |
| `UnknownTokenCacheDuration` | default **10 s**; `00:00:00` turns negative caching off |
| `TicketLifetime` | not a cache setting — the issued ticket's lifetime, default **10 min**, which drives the circuit re-check (see "Circuits re-check their session" below) |
| configuration | section `Auth:Session`, followed through reloads (hot reload); code: `services.Configure<SessionAuthenticationOptions>(…)` |
| validation | each value between `00:00:00` (off) and `1.00:00:00` (one day), checked by a build-time generated validator. An invalid value **stops the host** at startup. An invalid **reload** is rejected: logged as an error (event 1101, `…SessionAuthenticationOptionsValidation`), and the previous values stay in force — authentication never runs on, or fails because of, a bad edit |
| storage | the kernel's own `MemoryCache`, bounded at 100 000 tokens (past that, answers are returned but not cached) — **not** the app's `IMemoryCache`, so a `SizeLimit` or a `Compact()` there does not touch sessions |
| cost of a hit | **0 bytes** allocated: the key is hashed on the stack and looked up as a span; a string key is built only on a miss (pinned by a test, 10 000 hits) |
| clock | entries expire on the app's `TimeProvider` when one is registered (e.g. a fake clock in tests), otherwise the system clock |

```json
"Auth": { "Session": { "CacheDuration": "00:01:00", "UnknownTokenCacheDuration": "00:00:10", "TicketLifetime": "00:10:00" } }
```

Why unknown tokens are cached: a browser holding an expired cookie keeps sending it on every request
until it signs in again, and each of those would otherwise query your database. The window is short
because a token can start resolving later (a pre-authentication token upgraded after two-factor) —
call `InvalidateTokenAsync` when that happens.

What the cache does **not** do:

- **No cross-request coalescing.** Your `IAuthSource` is scoped and may depend on request state (the
  tenant, a `DbContext`), so a miss is loaded in the request's own scope. Two simultaneous first
  requests with the same token both query the source — exactly what happened before the cache existed.
- **No farm-wide eviction.** Each node caches on its own, and an invalidation reaches the node it
  runs on; other nodes see the change when their entry expires, within `CacheDuration`. Keep it short
  on a farm.
- **No stale write-back.** A lookup that was already running when an invalidation happened returns
  its answer to that request, but the answer is not cached.
- **Errors are not cached.** An exception from `GetByTokenAsync` propagates as before.

### Refreshing a live Blazor circuit

A cookie write does not reach an already-running circuit; the middleware only runs on HTTP requests.
Push the new identity into the scoped repository and `<AuthorizeView>` re-renders:

```csharp
using Zonit.Extensions;
using Zonit.Extensions.Auth;
using Zonit.Extensions.Auth.Repositories;   // <-- different namespace

public sealed class CircuitSignIn(IAuthSource source, IAuthenticatedRepository repository)
{
    public async Task ApplyAsync(string token, CancellationToken ct = default)
    {
        var identity = await source.GetByTokenAsync(token, ct);
        repository.Initialize(identity);   // raises OnChange -> AuthenticationStateProvider notifies
    }

    public void SignOut() => repository.Initialize(Identity.Empty);
}
```

**`Initialize` raises `OnChange` when the snapshot changes** (11.0): a different id, name, or set of
roles/permissions (order-insensitive). Re-initializing with an identical snapshot raises nothing.
Before 11.0 it compared `Identity.Id` only, so a permission granted mid-circuit never reached
`<AuthorizeView>`.

### Circuits re-check their session — `TicketLifetime`

An interactive server circuit keeps one connection open for as long as the tab is open. Since 11.0 it
re-checks its session through .NET 11's own **circuit authentication refresh**:

1. Every ticket the `"Zonit"` scheme issues expires after `Auth:Session:TicketLifetime` (default
   **10 minutes**, hot-reloaded). SignalR reports that lifetime when the circuit's connection opens.
   A connection opened anonymously gets none, and is never refreshed.
2. Halfway through (every 5 minutes by default) the browser re-authenticates the live connection —
   `POST _blazor/refresh` with the `Session` cookie. That request runs the scheme like any other,
   except that it **asks `IAuthSource` directly**, never the token cache, and stores the fresh answer.
3. The kernel's `AuthenticationStateProvider` is an `IHostEnvironmentAuthenticationStateProvider`, so
   the circuit is handed the principal the refresh authenticated:

| The refresh authenticates | Circuit |
|---|---|
| the same user, changed name/roles/permissions | updated and notified — `<AuthorizeView>` re-renders |
| the same snapshot | nothing raised |
| nobody (revoked, expired, unknown token) | signed out — `Identity.Empty`, every `<AuthorizeView>` re-renders |
| a **different** user | signed out (never switched to another user) |
| fails (the source throws) | identity kept — the request fails (5xx) before SignalR sees it, so the circuit is handed nothing; the connection is not extended, closes when its lifetime runs out (the kernel maps the hub with `CloseOnAuthenticationExpiration`) and Blazor reconnects, authenticating afresh |

**Timing.** A change reaches an open tab at its next refresh — within half the lifetime, ≤ 5 minutes by
default. Lower `TicketLifetime` for faster propagation; each open circuit costs one `IAuthSource` lookup
per half-lifetime. `00:00:00` issues tickets without an expiry, which turns the refresh off.

### Invalidation reaches open tabs at once

The refresh above is the floor; an `IAuthSessionCache` call does better. `InvalidateTokenAsync(token)`
and `InvalidateUserAsync(userId)` also re-check, on the node where they run, the live circuits whose
connection carried that token or is signed in as that user, and return once each was handed the
answer:

1. A registry kept by a circuit handler knows each circuit's `Session` token (from its connection,
   followed across reconnects) and the user its connection authenticated as. It is indexed both ways,
   so an invalidation finds its circuits without scanning, and a circuit leaves it when it closes.
2. Each distinct token among them is looked up **once** in `IAuthSource`, past the cache, in a scope
   of its own (never the circuit's, whose `DbContext` may be rendering).
3. The answer goes through the same rules as a refresh (the table above): nobody or another user →
   signed out; the same user → name, roles and permissions updated, notified only on a change; an
   identity the app set inside the circuit → left alone; a source that **throws** → nobody is signed
   out, the circuits keep their identity until their next refresh.

It is a re-check, not a blind sign-out, because the same calls announce role changes: signing
everyone out whenever a role changed would be wrong. Nothing runs on a timer and nothing is added to
the request path; the cost is one `IAuthSource` lookup per affected session, when you invalidate.

**This node only.** A circuit on another server learns of the change at its next authentication
refresh (≤ `TicketLifetime` / 2), and that server's cache at `CacheDuration`. (The refresh skips the
cache, so a forgotten invalidation does not delay circuits beyond it — it does delay ordinary requests
by up to `CacheDuration`.)

**Reconnects** follow the same rules: the circuit is handed whoever the new connection authenticated.
An identity the app set itself inside the circuit (`Initialize` after a sign-in without a cookie on
the connection) is not the host's to change — a reconnect that authenticates nobody leaves it alone.

**A store outage is not a sign-out.** Only `Identity.Empty` from `IAuthSource` — "no such session" —
signs a circuit out. An exception is not caught by the scheme, so it fails the request before SignalR
sees it, and nothing is cached for it (neither as a user nor as an unknown token). What follows,
read from the shipped 11.0.0 `blazor.web.js`:

1. The browser's client sends **one** refresh per lifetime; a failed one (any non-200) is logged and
   **not retried**. The next refresh is only scheduled from a successful one.
2. The connection keeps working until its lifetime runs out, then the server closes it and Blazor
   reconnects. The reconnect negotiates afresh — from the token cache while `CacheDuration` lasts,
   otherwise from `IAuthSource`.
3. A store that is back by then: the circuit resumes with its state, still signed in. The reconnect
   dialog is barely visible (7 ms in the browser test below).
4. A store still down: the negotiate fails (5xx) and Blazor keeps retrying behind its reconnect dialog
   — 10 immediate attempts, then every 5 s ten times, then every 30 s ten times (about 6 minutes). The
   first attempt after the store is back resumes the circuit, signed in. The server keeps a
   disconnected circuit for `CircuitOptions.DisconnectedCircuitRetentionPeriod` (3 min by default);
   an outage longer than that (or than the client's ~6 minutes of attempts) loses the circuit and the
   page has to be reloaded, which signs in from the cookie as usual once the store answers. (Not
   exercised in the browser test.)

With the defaults a failed refresh (at 5 min) means a reconnect 5 minutes later, at expiry. An
`IAuthSource` that swallows its own errors and returns `Identity.Empty` defeats all of this.

**The circuit's identity comes from its own connection**, not from the prerender snapshot. When a
circuit opens, the provider is handed the principal the connection's `Session` cookie authenticated,
and `AuthStateBridge` then leaves the identity alone: a session revoked between prerender and connect
does not come back, and the identity reaches the circuit even in a trimmed app, where the bridge is
off.

Verified in a browser on 11.0.0 with `TicketLifetime` 20 s (a refresh every 10 s): a role removed in
the store re-rendered `<AuthorizeView>` at the next refresh, with no reconnect and component state
intact; a deleted session, and a token reassigned to another user, signed the tab out at the next
refresh; a normal user stayed signed in across repeated refreshes with no notifications; a culture-
prefixed Site refreshes through `/{culture}/_blazor/refresh`. With `CacheDuration` 5 s (so that
reconnects reach the store) and the source throwing once: the
refresh returned 500, no retry followed, the connection closed at expiry 11 s later and reconnected
(dialog visible for 7 ms), same circuit, same state, `<AuthorizeView>` never left the signed-in branch.
With the source down for 60 s (three lifetimes): refresh 500, close at expiry, 20 failed reconnect
attempts behind the dialog, and the first one after the store came back resumed the circuit — signed
in, state intact, no anonymous render at any point. In the shipped 11.0.0 runtime a
refresh that authenticates nobody or someone else is **accepted** by the hub (logged as a warning) and
handed to the circuit — it is the kernel's provider that turns it into a sign-out.

### Observability — metrics and logs

The token cache and the circuit re-check publish metrics on one meter, **`Zonit.Extensions.Website`**,
created through the app's `IMeterFactory` — named after the assembly that holds the code. All of it
lives in `Zonit.Extensions.Website`; `Zonit.Extensions.Auth` has nothing to measure (its
`IAuthSessionCache` is a no-op until `AddWebsite()` replaces it), so it has no meter.

| instrument | type | unit | attributes | answers |
|---|---|---|---|---|
| `zonit.website.session_cache.lookups` | counter | `{lookup}` | `zonit.session_cache.result` = `hit` \| `miss` | how often a request is answered without `IAuthSource`, i.e. what the cache saves the store. Counts requests that reach the cache: not refreshes (they bypass it), not requests while it is off, not static assets |
| `zonit.website.session_cache.invalidations` | counter | `{invalidation}` | `zonit.session_cache.invalidation.kind` = `token` \| `user` | whether the auth plug-in calls `IAuthSessionCache` at all — zero here while users sign out means stale answers live for `CacheDuration` |
| `zonit.website.circuit.refreshes` | counter | `{refresh}` | `zonit.circuit.refresh.outcome` = `updated` \| `unchanged` \| `signed_out` \| `ignored` \| `failed`; `zonit.circuit.refresh.trigger` = `connection` \| `invalidation`; `error.type` (exception type, full name) with `failed` | what re-checking live circuits does: role changes picked up, sessions ended, store failures — and how much of it an invalidation pushed |

Lookups are one counter with a result attribute, not a hit counter and a miss counter: the sum is
meaningful (every authentication that reached the cache), and the hit ratio comes from one
instrument, as with the framework's `dotnet.cache.requests`.

Outcomes of `zonit.website.circuit.refreshes`:

- `updated` — same user, and the name, roles or permissions changed; the circuit re-rendered.
- `unchanged` — same user and snapshot, or a circuit that is and stays anonymous.
- `signed_out` — the session no longer resolves, or it resolves to another user.
- `ignored` — not applied: the app set the identity inside the circuit, an anonymous circuit was
  handed a user (it is never signed in that way), or the host's state failed.
- `failed` — the `IAuthSource` call threw. For a refresh request it never reaches the circuit; the
  connection closes at expiry and reconnects (see "A store outage is not a sign-out"). For an
  invalidation the circuit keeps its identity.

Triggers: `connection` — the circuit's connection re-authenticated (an authentication refresh or a
reconnect; the host does not say which); `invalidation` — an `IAuthSessionCache` call on this node
pushed a re-check into it.

The first four are counted by the circuit's provider for every host state after the first one and for
every pushed re-check. The circuit starting is not a re-check and is not counted. `failed` is counted
by the scheme for refresh requests (a failing reconnect is an ordinary failed request), and once per
circuit for a pushed re-check.

**Deliberately not there:**

- **No refresh duration.** A refresh is its own HTTP request, so ASP.NET Core's
  `http.server.request.duration` already has its duration and status, with
  `http.route` = `/_blazor/refresh` (checked on 11.0.0).
- **No `ActivitySource`.** The same request's server span brackets the `IAuthSource` call, with
  nothing else in it; a database client's span nests directly under it. A Zonit span would add a level
  with no new information.
- **No `dotnet.cache.*` metrics** from the kernel's `MemoryCache`. They need a cache name and
  `TrackStatistics`, which costs every lookup whether anyone listens or not, and
  `zonit.website.session_cache.lookups` answers the same question.

**Cost.** Each measurement checks `Instrument.Enabled` first and passes its attribute as a constant on
the stack: with nobody listening it is one field read. A cache hit allocates **0 bytes** with or without
a listener (pinned by a test).

```csharp
builder.Services.AddOpenTelemetry()
    .WithMetrics(metrics => metrics.AddMeter("Zonit.Extensions.Website"));
```

```text
dotnet-counters monitor -n MyApp --counters Zonit.Extensions.Website
```

**Log events** (source-generated, stable ids from the Website range 1000–1999 in
`.zonit/extensions/core/observability.md`; no message ever carries a session token or its hash):

| id | level | category | when |
|---|---|---|---|
| 1101 | Error | `Zonit.Extensions.Website.SessionAuthenticationOptionsValidation` | `Auth:Session` rejected — at startup (the host stops) or on a reload (the previous values stay) |
| 1111 | Debug | `…Authentication.SessionIdentityCache` | one token invalidated |
| 1112 | Debug | `…Authentication.SessionIdentityCache` | every session of a user invalidated (user id) |
| 1121 | Warning | `…Authentication.AuthenticationSchemeService` | a refresh failed because `IAuthSource` threw (exception type only; the exception is logged by the framework, which receives it unhandled) |
| 1131 | Debug | `…Authentication.SessionAuthenticationService` | a circuit's identity updated (user id) |
| 1132 | Information | `…Authentication.SessionAuthenticationService` | a circuit signed out: its session no longer resolves (user id) |
| 1133 | Information | `…Authentication.SessionAuthenticationService` | a circuit signed out: its connection now belongs to another user (both ids) |
| 1134 | Debug | `…Authentication.SessionAuthenticationService` | a re-authentication left the identity alone (reason) |
| 1135 | Debug | `…Authentication.SessionAuthenticationService` | the host's authentication state failed and was ignored (exception) |
| 1136 | Information | `…Authentication.SessionAuthenticationService` | a circuit signed out at once: its session was invalidated and no longer resolves (user id) |
| 1137 | Warning | `…Authentication.CircuitSessionRegistry` | re-checking circuits after an invalidation failed because `IAuthSource` threw (circuit count, exception); nobody is signed out |

## Non-web hosts

There is no pipeline to install. Create a scope, resolve, initialize:

```csharp
using var scope = services.CreateScope();

var identity = await scope.ServiceProvider
    .GetRequiredService<IAuthSource>()
    .GetByTokenAsync(token, ct);

scope.ServiceProvider
    .GetRequiredService<IAuthenticatedRepository>()
    .Initialize(identity);

// everything resolved from `scope` now sees this identity
var provider = scope.ServiceProvider.GetRequiredService<IAuthenticatedProvider>();
```

Resolving `IAuthenticatedProvider` from the **root** provider throws — it is scoped.

## Namespaces

| Type | Namespace |
|---|---|
| `AddZonitAuth` | `Zonit.Extensions` |
| `IAuthSource`, `IUserDirectory`, `IUserSettingsSource`, `IAuthenticatedProvider`, `IUserSetting`, `[UserSetting]`, `UserModel`, `CredentialModel`, `AuthExtensions`, `IUserEntity` | `Zonit.Extensions.Auth` |
| `IAuthenticatedRepository` | `Zonit.Extensions.Auth.Repositories` |
| `Identity`, `Permission`, `Role`, `Title` | `Zonit.Extensions` (package `Zonit.Extensions`) |
| `IdentityClaimsBuilder`, `RequirePermissionAttribute`, `RequireRoleAttribute`, `AuthenticationSchemeService` | `Zonit.Extensions.Website.Authentication` (package `Zonit.Extensions.Website`) |

## What `Zonit.Extensions.Website` adds on top

Installed automatically by `AddWebsite()` / `UseWebsite<TApp>()`:

- the `"Zonit"` cookie scheme (`AuthenticationSchemeService`) — reads the `Session` cookie, calls your
  `IAuthSource.GetByTokenAsync`, builds a `ClaimsPrincipal`. Registered only if the consumer has not
  already brought their own `IAuthenticationSchemeProvider`. It resolves `IAuthSource` from the request
  scope only when it needs it, and never for a `MapStaticAssets` endpoint that no authorization rule
  applies to;
- the session token cache (in-memory, `Auth:Session`) and the real `IAuthSessionCache` — see
  "The session token cache" above;
- metrics (meter `Zonit.Extensions.Website`) and log events for the cache and the circuit re-check —
  see "Observability" above;
- `SessionMiddleware` — projects `HttpContext.User` back into `IAuthenticatedRepository`. It does **not**
  re-query `IAuthSource` (one lookup per request), it skips static-asset requests, and it writes only
  while the scope's identity is still empty;
- `IdentityClaimsBuilder` — emits `ClaimTypes.NameIdentifier` / `Name` / `Role` plus `zonit:permission`
  (constant `IdentityClaimsBuilder.PermissionClaimType`), and the reverse `Read(ClaimsPrincipal)`, which
  drops malformed role/permission claims silently;
- `[RequirePermission("orders.read")]` / `[RequireRole("admin")]` plus the wildcard-aware handlers and
  policy provider — see `.zonit/extensions/website/permissions.md`;
- `AddCascadingAuthenticationState()` and an `AuthenticationStateProvider` bound to
  `IAuthenticatedProvider.OnChange`.

## Known limitations

- **The prerender identity snapshot is off in a trimmed app.** `AuthStateBridge` (in
  `Zonit.Extensions.Website`) round-trips the `Identity` through `PersistentComponentState`, but both its
  `Restore` and its persist callback return early when `JsonSerializer.IsReflectionEnabledByDefault` is
  `false` — and the SDK turns that switch off for **any** `PublishTrimmed` publish, not only
  `PublishAot`. Since 11.0 that no longer costs the circuit its identity: the kernel's provider takes
  it from the circuit's own connection. It still does when the app replaces the
  `AuthenticationStateProvider`, and it still costs culture, workspace, catalog and cookie state — with
  **nothing logged**. See `.zonit/extensions/website/hydration.md`.
- **`Zonit.Extensions.Auth` itself is trim/AOT clean** — no reflection, no dynamic code, ILC reports
  nothing against it. The limitation above lives entirely in the Website bridge.
- **`GetByIdAsync`, `IUserDirectory` and `UserModel` are framework-dead.** You must implement
  `GetByIdAsync` to satisfy the interface, but no Zonit code path reaches it. Do not expect the framework
  to read anything out of `UserModel` — in particular `UserModel.Policy` (permission tokens) and
  `UserModel.Roles` are never folded into an `Identity`.
- **`IUserEntity` is referenced by nothing** in the framework. Treat it as a naming convention you may
  adopt, not a hook.
- **`CredentialModel` (two unvalidated strings, `Method` / `Value`) overlaps the validated `Credential`
  value object** in `Zonit.Extensions`. `CredentialModel` exists only as the element type of
  `UserModel.Credentials`; prefer `Credential` in your own domain.
