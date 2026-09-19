# EFT Unlock Path

A focused Escape from Tarkov utility:

> Search for a quest-gated trader item and visualize the full prerequisite quest path required to unlock the trader sale/barter offer.

This is **not** a general Tarkov tracker, market tool, quest guide, or item database.

## Product goal

The user should be able to:

1. Search for an item that is unlocked through a trader offer.
2. See every quest-gated offer for that item.
3. Select an unlock option if more than one exists.
4. See a dependency graph containing only the quests required for that target.
5. Inspect each quest's:
   - minimum player level,
   - trader,
   - trader loyalty/reputation requirements,
   - prerequisite quests,
   - wiki link.
6. Understand the path without manually opening many wiki pages.

## MVP stack

### Backend
- .NET 10
- ASP.NET Core Web API
- EF Core
- PostgreSQL
- `IHostedService` / `BackgroundService` for static-data synchronization

### Frontend
- React
- TypeScript
- Vite
- `@xyflow/react` for the quest dependency graph

## Upstream data

Primary source:

- `https://json.tarkov.dev`

The browser must **never** depend directly on the upstream API.
The backend synchronizes static game data into our own database.

See:

- `docs/DATA_SOURCES.md`
- `docs/ARCHITECTURE.md`
- `docs/DATABASE.md`
- `docs/GRAPH_SPEC.md`
- `docs/UI_SPEC.md`

## Important domain rule

We are interested in:

`Item -> Trader Offer -> taskUnlock -> Unlock Quest -> Quest Prerequisites`

We are **not** using "item is rewarded by a quest" as the main unlock relationship.

## Start here for implementation

1. Read `AGENTS.md`.
2. Read `docs/PRODUCT.md`.
3. Read `docs/DATA_SOURCES.md`.
4. Execute Phase 0 in `TASKS.md` before designing upstream DTOs.
5. Capture real API fixtures under `fixtures/`.
6. Continue milestone by milestone.

Do not ask Codex to implement the whole project in one task.
