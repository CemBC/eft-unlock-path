# AGENTS.md

## Project purpose

EFT Unlock Path is a focused web tool that answers one question:

> Which quests do I need to complete to unlock a trader sale/barter offer for this item?

The canonical domain path is:

`Item -> TraderOffer -> TaskUnlock -> TaskPrerequisite DAG`

Do not confuse trader-offer unlocks with quest reward items.

## Source of truth

Before making architectural or domain changes, read the relevant document under `docs/`.

Priority references:

1. `docs/PRODUCT.md`
2. `docs/ARCHITECTURE.md`
3. `docs/DATA_SOURCES.md`
4. `docs/DATABASE.md`
5. `docs/API_CONTRACTS.md`
6. `docs/GRAPH_SPEC.md`
7. `docs/UI_SPEC.md`
8. `docs/TESTING.md`

If code and docs disagree, report the disagreement before silently changing domain behavior.

## Scope rules

MVP includes:

- PvP / `regular` data only
- English localization
- item search
- quest-gated trader sale/barter offers
- prerequisite DAG
- player-level metadata
- trader level/reputation requirement metadata
- hover/click quest detail panel
- daily data synchronization
- manual admin synchronization

MVP excludes:

- flea prices
- hideout
- crafting
- maps
- bosses
- weapon/ammo stats
- end-user authentication and user accounts
- full quest progress tracking
- PvE
- seasonal mode
- generic quest guides

Do not add excluded features unless explicitly requested.

Internal/admin protection is allowed and required in production, including
`POST /api/admin/sync`; this is distinct from end-user authentication.

## Upstream API rules

- Use `json.tarkov.dev`, not the legacy GraphQL API, for production game data.
- No browser component may call `json.tarkov.dev` directly.
- Only the backend integration module may call upstream Tarkov data endpoints.
- Never fetch upstream during a normal public request.
- Static data is synchronized independently and served from our DB.
- Do not invent upstream DTO shapes.
- Before implementing or modifying an upstream DTO, inspect a real fixture under `fixtures/`.
- If a required fixture does not exist, create/capture it first.

## Database rules

- Operational domain data is relational and normalized.
- Raw upstream envelopes may be stored as JSONB snapshots.
- Operational relations use JSONB only with a demonstrated need; prerequisite statuses use PostgreSQL `text[]`.
- Preserve upstream Tarkov IDs as external IDs.
- Use internal DB primary keys for relational joins.
- Enforce foreign keys and uniqueness.
- The frontend-facing graph response may be nested even though the database is normalized.

## Graph rules

- Quest prerequisites form a directed graph, not a linked list.
- Assume a DAG but detect cycles with traversal states or a recursion stack; log internally and skip the offending cycle edge.
- Deduplicate shared ancestors.
- Define dependency depth as the longest prerequisite-path distance from the target (depth 0), taking the maximum for shared ancestors.
- Preserve requirement metadata on edges/nodes.
- Never duplicate a quest node just because two branches depend on it.

## Backend expectations

- Prefer simple ASP.NET Core architecture over unnecessary abstraction.
- EF Core `DbContext` is sufficient; do not add a repository layer without a concrete need.
- Use async APIs for I/O.
- Keep upstream DTOs separate from persistence entities and public API DTOs.
- Sync must be transactional.
- A failed sync must never destroy the last-known-good dataset.
- Normal public endpoints must continue working if upstream is down.

## Frontend expectations

- Quest graph must be readable before decorative.
- Use dependency direction consistently: prerequisites flow toward the target unlock quest.
- Hover may preview details; click must pin/select details for accessibility/mobile support.
- Player level and trader requirements belong in node metadata and the side detail panel.
- Do not make player-level bands mandatory for MVP layout.
- The graph should pan/zoom and fit the relevant subgraph.
- Do not turn the app into a full Tarkov dashboard.

## Verification

Before declaring backend work complete:

```bash
dotnet restore
dotnet build
dotnet test
```

Before declaring frontend work complete, run the project's configured install, typecheck, lint, test, and production build commands.

If a command cannot run, explain exactly why.

## Change discipline

For substantial work:

1. Inspect existing code and relevant docs.
2. State a short implementation plan.
3. Make the smallest coherent change.
4. Run verification.
5. Summarize:
   - files changed,
   - behavior changed,
   - tests run,
   - known limitations.

Do not refactor unrelated code while implementing a scoped task.
