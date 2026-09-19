# Implementation Backlog

Do not implement all phases in one Codex task.

Each phase should be treated like a small GitHub issue with explicit acceptance criteria.

---

## Phase 0 — Upstream API spike and fixtures

### Goal

Verify the actual `json.tarkov.dev` payloads needed by this project before creating production DTOs.

### Work

Capture representative responses for:

- `regular/tasks`
- `regular/tasks_en`
- `regular/items`
- `regular/items_en`
- `regular/traders`
- `regular/traders_en`
- `regular/barters`

Find at least:

- one task with prerequisite task requirements,
- one task with player-level requirement,
- one task with trader reputation and/or trader-level requirement,
- one quest-gated direct-money trader offer,
- one quest-gated barter offer,
- one item with multiple trader offers if available.

Save reduced, valid fixtures under `fixtures/`.

### Acceptance criteria

- Fixtures are real API shapes, not hand-invented examples.
- Field names required by the app are documented in `docs/DATA_SOURCES.md`.
- Any discrepancy with current docs is recorded before coding.

---

## Phase 1 — Repository skeleton

### Goal

Create backend and frontend projects without feature implementation.

### Acceptance criteria

- Backend builds.
- Frontend builds.
- PostgreSQL configuration is environment-based.
- `.env.example` / appsettings template contains no secrets.
- Root README contains local startup commands.

---

## Phase 2 — Database domain

### Goal

Implement EF Core entities and migrations described in `docs/DATABASE.md`.

### Acceptance criteria

- Migration creates all required PK/FK/unique/index constraints.
- Deleting/replacing sync data cannot leave dangling relations.
- Model tests or migration validation passes.

---

## Phase 3 — Tarkov upstream client and translation merge

### Goal

Fetch and adapt real static JSON envelopes.

### Acceptance criteria

- Only one integration module performs upstream calls.
- Base + `_en` localization resolves display strings.
- Timeouts and bounded retries are implemented.
- Mapping tests use captured fixtures.
- No public request path depends on upstream availability.

---

## Phase 4 — Transactional sync

### Goal

Import source data into the normalized database.

### Acceptance criteria

- Sync is idempotent.
- Running the same snapshot twice creates no duplicates.
- Hash/no-change detection skips unnecessary writes.
- Failure rolls back.
- Last-known-good data remains queryable.
- Sync status is persisted.

---

## Phase 5 — Item search and unlock-offer resolution

### Goal

Search items and resolve only quest-gated trader sale/barter offers.

### Acceptance criteria

- Search is case-insensitive.
- Result distinguishes multiple unlock offers.
- Quest reward relationships are not incorrectly treated as trader unlocks.
- Trader and loyalty-level metadata is returned.
- Item search returns `questGatedUnlockCount`, matching distinct quest-gated unlock options.

---

## Phase 6 — Quest prerequisite graph

### Goal

Build the target quest subgraph.

### Acceptance criteria

Given:

- D requires B and C
- B requires A
- C requires A

the graph contains exactly:

Nodes: A, B, C, D

Edges:

- A -> B
- A -> C
- B -> D
- C -> D

Additional criteria:

- actual cycle detection uses traversal states or a recursion stack, logs internally, and skips the offending cycle edge,
- shared ancestor A is emitted once,
- dependency depth uses the longest prerequisite-path distance from the target (depth 0), including unequal-length paths to shared ancestors,
- node metadata includes min player level and trader requirements.

---

## Phase 7 — Public API contracts

### Goal

Implement routes in `docs/API_CONTRACTS.md`.

### Acceptance criteria

- OpenAPI output is valid.
- 404/400 responses are consistent.
- Unlock-path response matches documented contract.
- API integration tests pass.

---

## Phase 8 — Frontend search + graph

### Goal

Implement the core user flow.

### Acceptance criteria

- User searches an item.
- Only relevant quest-gated unlock options are shown.
- Selecting an option renders the DAG.
- Graph pans/zooms and fits view.
- Target quest and target item are visually distinct.

---

## Phase 9 — Quest detail side panel

### Goal

Show requirements without cluttering the graph.

### Acceptance criteria

Hover/clicking a quest can show:

- quest name,
- trader,
- minimum player level,
- trader reputation requirements,
- trader loyalty-level requirements,
- prerequisite quest names,
- wiki link.

Hover is preview; click pins the selection.

---

## Phase 10 — Scheduled sync and hardening

### Goal

Production-ready static-data refresh behavior.

### Acceptance criteria

- Daily scheduled sync.
- Manual protected admin sync.
- Structured logs.
- Cache invalidation after successful sync.
- Health endpoint reports DB readiness and last successful data sync.
