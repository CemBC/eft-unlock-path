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
    I[Item] --> OR[Trader Offer Reward]
    OR --> O[Trader Offer]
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
