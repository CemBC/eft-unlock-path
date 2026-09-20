# Architecture

## Architectural style

The application is read-heavy and synchronization-heavy:

- static upstream data changes infrequently,
- public requests should be fast and independent of upstream availability,
- graph computation operates on our normalized DB data.

```mermaid
flowchart LR
    U[json.tarkov.dev] -->|scheduled sync| B[ASP.NET Core Backend]
    B -->|normalized data| DB[(PostgreSQL)]
    DB --> B
    B -->|REST JSON| F[React Frontend]
```

## Core domain flow

```mermaid
flowchart LR
    I[Item] -->|OfferedItemId| O[Trader Offer]
    O -->|taskUnlock| T[Unlock Task]
    P1[Prerequisite Task] --> T
    P2[Prerequisite Task] --> T
    P0[Shared Ancestor] --> P1
    P0 --> P2
```

## Key architecture decisions

### 1. Server-side upstream integration

The frontend never calls `json.tarkov.dev`.

Reasons:

- upstream outage must not break normal browsing,
- localization/normalization happens once,
- caching and retries stay server-side,
- our public contract remains stable if source shape changes.

### 2. Hybrid persistence

Use both:

- normalized relational operational tables,
- raw JSONB source snapshots.

Normalized tables are canonical for application queries.

Raw snapshots exist for:

- source diffing,
- debugging,
- rollback analysis,
- adapter regression testing.

### 3. Separate data models

Do not reuse one class for everything.

Maintain distinct models for:

- upstream DTOs,
- persistence entities,
- application/domain models when useful,
- public API DTOs.

### 4. Graph generated on demand

Do not pre-store every possible item unlock graph in the database for MVP.

The dataset is small enough to:

1. resolve target task,
2. load relevant prerequisite relations,
3. build/deduplicate the graph,
4. cache the final response.

### 5. Last-known-good operation

The app serves DB data even if upstream is unavailable.

A sync is an ingestion operation, not a dependency of the request path.

### 6. Unlock-option catalog, not a commerce ledger (Phase 1.5)

Persist only quest-gated TraderOffers. Money-sale identity is the application
key (GameMode, OfferedItem, Trader, MinTraderLevel, TaskUnlock, CurrencyItem).
Same-key source rows become one unlock option; mutable commerce values do not
create new identities. Barters retain their source ID as the reconciliation key
within a mode. Upsert surviving keys and transactionally remove absent ones;
internal offer IDs are stable only while their keys survive. See DATABASE.md
for collision handling and constraints, and DATA_SOURCES.md for sample limits.

One offered-item FK suffices. Omit operational costs, reward rows, prices and
quantities; raw snapshots retain commerce details. Keep nullable BuyLimit as
metadata for the existing public examples. Counts and unlock choices use the
same persisted option set. No histories or synthetic upstream identifiers are
required to answer the product's question.

### 7. Additional availability gates are separate facts (Phase 1.5)

Persist global-variable conditions and dialogue conditions in typed relational
tables, with a dialogue/trader join. Their condition IDs are source identifiers;
variable IDs remain opaque. No semantic variable registry or inferred quest
relationship belongs in the MVP.

Only TaskPrerequisites supplies quest DAG edges. Load additional conditions for
the target and each ancestor as separate availability metadata. The eventual
API/detail panel must disclose their presence and mark the path as partial with
additional gates, even if the quest DAG has no edges. Do not claim player
availability, name unknown counters, or invent dialogue steps.

Phase 5 exposes these conditions for unlock options; Phase 6 exposes them for
every reachable graph task, with partial-graph metadata in API_CONTRACTS.md.
Matching UI wording remains required when the frontend is implemented. No remaining
Phase 1.5 data-model blocker prevents Phase 2; full-dataset uniqueness and unknown
gate meanings are handled by the explicit reconciliation and disclosure policies.

## Suggested backend structure

```text
backend/
  src/
    EftUnlock.Api/
    EftUnlock.Application/
    EftUnlock.Domain/
    EftUnlock.Infrastructure/
  tests/
    EftUnlock.Domain.Tests/
    EftUnlock.Infrastructure.Tests/
    EftUnlock.Api.Tests/
```

A simpler two-project solution is acceptable if it remains clean.
Do not create layers only for appearance.

## Suggested frontend structure

```text
frontend/
  src/
    api/
    components/
    features/
      item-search/
      unlock-graph/
      quest-details/
    pages/
    types/
```

## Caching

Good cache candidates:

- item search results,
- unlock options per item,
- final unlock graph per offer/task.

Cache is invalidated after successful synchronization.

MVP can use `IMemoryCache`.
Redis is unnecessary until scale requires distributed cache.
