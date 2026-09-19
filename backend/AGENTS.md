# Backend instructions

These instructions apply to `backend/`.

## Stack

- .NET 10
- ASP.NET Core Web API
- EF Core
- PostgreSQL

## Layering

Prefer:

- `Api` / endpoints
- `Application` services
- `Domain` graph/domain logic
- `Infrastructure` upstream + persistence

Avoid ceremony that does not improve testability or clarity.

## Upstream integration

All `json.tarkov.dev` calls must pass through one dedicated client/adapter boundary.

Keep these types separate:

1. Upstream DTO
2. Persistence entity
3. Public API response DTO

Never persist untranslated localization keys as display names when English locale data is available.

## Persistence

- Use migrations.
- Add indexes deliberately.
- Use transactions for synchronization.
- Preserve last-known-good data when sync fails.
- Prefer FK-backed relations over JSON-only operational data.
- Raw source snapshots are allowed as JSONB.
- Operational relations use JSONB only with a demonstrated need; prerequisite statuses use PostgreSQL `text[]`.

## Graph building

The graph builder must:

- detect cycles with Unvisited / Visiting / Visited states or an equivalent recursion stack,
- produce an internal diagnostic/log and skip the cycle edge when encountering a Visiting node,
- prevent infinite recursion,
- deduplicate shared ancestors,
- compute dependency depth as the longest prerequisite-path distance from the target, taking the maximum across paths,
- emit deterministic node/edge ordering where practical,
- be independently unit-testable without HTTP or DB access.

## Tests

Core graph logic must have unit tests.
Sync parsing/mapping should have fixture-based tests.
API endpoints should have integration tests for key contracts.
