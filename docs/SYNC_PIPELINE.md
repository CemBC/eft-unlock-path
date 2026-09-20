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
    M --> N[Replace task requirement sets]
    N --> O[Reconcile quest-gated unlock offers]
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
6. TaskGlobalVariableRequirements and TaskDialogueRequirements
7. TaskDialogueRequirementTraders
8. TraderOffers (quest-gated only)

Offers reference their singular output directly through `OfferedItemId`.
Money-sale reconciliation uses the Phase 1.5 key in DATABASE.md. No offer costs
or rewards tables are included in MVP.

## Phase 1.5 reconciliation policy

Validate the complete regular-mode candidate before touching operational data.
Reduced repository fixtures are test inputs, never authoritative replacement
snapshots. Reject missing required datasets/fields and unresolved references;
an incomplete fetch must not be interpreted as a valid empty dataset.

- Resolve entities by (GameMode, TarkovId), preserving existing internal IDs.
- Select only offers with a non-null taskUnlock; resolve item, trader, currency
  (money only), and task references within the same mode.
- Group money entries by (GameMode, OfferedItem, Trader, MinTraderLevel,
  TaskUnlock, CurrencyItem). Repeated keys yield one unlock option. Log duplicate
  groups, including source values. Retain BuyLimit if all values agree; otherwise
  use null. Never add price, buyLimit, restock, or array position to identity.
- Upsert those groups by the natural key; upsert barters by (GameMode, source id).
  Identical retained barter duplicates may collapse; conflicting retained fields
  for one barter ID fail validation. Do not merge different barter IDs.
- In one transaction, replace prerequisite/trader/additional requirement sets,
  upsert offers retaining IDs for surviving keys, and remove absent offers.
  Delete stale relation rows before deleting absent parent entities; FK checks
  must pass before commit. Serialize sync writers (manual and scheduled) so
  candidates cannot interleave reconciliation.
- A removed or changed key has no historical identity guarantee. A stale offerId
  is not found; the client must refresh options. Cache invalidation follows commit.

For otherRequirements, copy id to SourceConditionId and retain exactly the
known type's fields described in DATABASE.md. Global-variable IDs remain opaque;
resolve dialogue trader IDs to Traders, never to Tasks. Preserve all conditions
for every imported task, including ancestors. Empty arrays remove old conditions.
Replace dialogue link rows with their owning conditions; no source array order
is used as identity. Conflicting duplicate condition IDs, malformed known
conditions, unknown types, or unresolved traders fail validation and retain the
previous operational dataset. Raw evidence can be retained separately for
investigation without publishing a partial candidate. Do not infer gate meaning
or add these conditions to prerequisite traversal.

Future fixture-based mapping/sync verification must cover repeated snapshots,
price/limit changes without ID churn, same-key money collisions with equal and
conflicting limits, key changes/removals, barter-ID changes, gate round-tripping,
empty gate sets, unknown types, FK failures, and transaction rollback. These are
implementation acceptance cases, not tests implemented by this decision pass.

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
