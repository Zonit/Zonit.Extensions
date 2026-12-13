---
description: "Observability conventions across Zonit packages: meter and instrument naming, namespaced attribute keys, the cost rule, and the registry of log event id ranges and meters."
---

# Observability conventions — meters, attributes, log event ids

Every Zonit package that publishes metrics, traces or log events follows the same rules, so one
dashboard or log query works across them. This page is the registry: before a package adds a meter or
a log event id, its range and names go here.

## Naming

- **Meter and `ActivitySource`**: named after the assembly that holds the code (for example
  `Zonit.Extensions.Website`), created through the app's `IMeterFactory`. Subscribe with
  `AddMeter("<name>")` / `AddSource("<name>")`.
- **Instruments**: `zonit.<package>.<noun>[.<detail>]`, lowercase, dot-separated, `snake_case` inside a
  segment (`zonit.website.session_cache.lookups`). Counters are plural nouns without a `.total`
  suffix. Units follow OpenTelemetry: `s` for durations, curly-brace units for counts
  (`{lookup}`, `{migration}`).
- **Attribute keys are namespaced**: `zonit.<area>.<name>`, as ASP.NET Core does with
  `aspnetcore.routing.match_status`. Never a bare `result`, `kind` or `outcome`: those collide with
  other libraries' attributes in a shared backend. OpenTelemetry semantic-convention attributes keep
  their own names (`error.type`).
- **Cost**: every measurement checks `Instrument.Enabled` first; with nobody listening it costs one
  field read and allocates nothing.
- **Logs**: `[LoggerMessage]` source-generated methods with a stable `EventId` from the package's
  range below. No message carries a secret (token, password, connection string) or a hash of one.

## Log event id ranges

Event ids are scoped by logger category, so two packages using the same number would still work. The
ranges exist so a log query can filter on the id alone and so a number never changes meaning.

| range | package | in use |
|---|---|---|
| 1–99 | `Zonit.Extensions.Tenants` | 1 corrupt override blob (`TenantService`), 2 unknown host (`TenantRepository`) |
| 100–999 | other `Zonit.Extensions` packages (core, Auth, Configuration, Cultures, Organizations, Projects): one block of 100 each, taken in that order when first needed | — |
| 1000–1999 | `Zonit.Extensions.Website` (and `.MudBlazor`) | 1100–1199 session authentication: 1101, 1111–1112, 1121, 1131–1137 (see `.zonit/extensions/auth/auth.md`, "Observability") |
| 2000–2999 | `Zonit.Database` (and its providers, `.SqlServer` and `.PostgreSql`; `Zonit.Extensions.Databases` up to 11.0.0-preview.4) | 2100–2199 startup migrations: 2101, 2111–2114, 2121–2123 (see the Zonit.Database Readme, "Migrations") |
| 3000–3999 | `Zonit.Extensions.Ai` (and providers) | — |
| 4000–4999 | `Zonit.Messaging` | — |
| 5000–5999 | `Zonit.Dashboard` | — |
| 6000–6999 | `Zonit.Plugins` | — |
| 7000+ | unassigned | — |

Inside a range, give each feature its own block of 100 (Website: 1100 for session authentication) so
a feature can grow without renumbering.

## Meters

| meter | package | instruments | documented in |
|---|---|---|---|
| `Zonit.Extensions.Website` | `Zonit.Extensions.Website` | `zonit.website.session_cache.lookups`, `zonit.website.session_cache.invalidations`, `zonit.website.circuit.refreshes` | `.zonit/extensions/auth/auth.md`, "Observability" |
| `Zonit.Database` (also its `ActivitySource`: one `migrate {Context}` span per context; named `Zonit.Extensions.Databases` in the `Zonit.Extensions.Databases` packages up to 11.0.0-preview.4, and `Zonit.Extensions.Databases.SqlServer` up to preview.1) | `Zonit.Database` (any provider) | `zonit.database.migration.duration`, `zonit.database.applied_migrations` (`zonit.databases.…` up to 11.0.0-preview.4) | the Zonit.Database Readme, "Migrations" |
