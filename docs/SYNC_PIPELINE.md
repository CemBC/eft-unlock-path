# Synchronization Pipeline

## Goal

Keep our local static game database current without making normal user requests depend on upstream.

## Triggering

MVP:

- scheduled: every 24 hours,
- manual: protected admin endpoint after game patches.

Do not fetch on:

- every app startup,
- every user request,
- every item search.

## Pipeline

```mermaid
flowchart TD
    A[Start Sync] --> B[Fetch base envelopes]
    B --> C[Fetch English locale envelopes]
    C --> D[Validate payload shapes]
    D --> E[Apply translations]
    E --> F[Compute canonical hash]
    F --> G{Changed?}
    G -- No --> H[Record no-op successful sync]
    G -- Yes --> I[Map upstream DTOs]
    I --> J[Resolve cross-entity IDs]
    J --> K[Validate references]
    K --> L[Begin DB transaction]
    L --> M[Upsert Traders/Items/Tasks]
    M --> N[Replace prerequisites and trader requirements]
    N --> O[Upsert offers with offered item + optional costs]
    O --> P[Commit]
    P --> Q[Invalidate application cache]
    Q --> R[Record successful SyncRun]
```

## Ordering

A safe relational write order:

1. Traders
2. Items
3. Tasks
4. TaskPrerequisites
5. TaskTraderRequirements
6. TraderOffers
7. TraderOfferCosts (if retained for MVP)

Offers reference their singular output directly through `OfferedItemId`.
Money-sale reconciliation must use an explicitly chosen identity policy, not an
invented upstream ID; see `DATABASE.md`.

## Failure behavior

Before DB transaction:

- fail sync,
- retain current DB.

During DB transaction:

- rollback entire write,
- retain previous committed state.

Upstream outage must not affect public read endpoints.

## Timeouts/retries

Upstream fetches should use:

- finite request timeout,
- bounded retry count,
- no infinite retry loop,
- structured logs.

A good starting point is a 10–15 second timeout and 2 retries, but these are implementation defaults, not domain rules.

## Hashing

Create a stable/canonical representation before hashing.

Do not let property ordering alone create a false "data changed" result.

Possible strategies:

- canonical JSON serialization,
- sorted record keys + deterministic serialization.

Store the successful source hash in `SyncRuns`.

## Snapshot storage

Store raw envelopes after successful fetch/validation.

Use snapshots to:

- compare patch changes,
- reproduce mapper bugs,
- create fixture tests,
- investigate unexpected graph changes.

## Overlay

Do not make the community correction overlay a Phase 1 blocker.

Design the pipeline so an optional step can later exist between:

`translation -> overlay -> normalization`.

## Observability

Log:

- sync start/end,
- endpoint fetch duration,
- HTTP status,
- payload size,
- entity counts,
- changed/no-change,
- unresolved reference counts,
- transaction duration,
- failure reason.

Expose the time of the last successful sync in a health/status endpoint.
