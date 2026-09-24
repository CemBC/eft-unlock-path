# Synchronization Pipeline

## Objective reference dictionaries

The quest semantic update adds `/regular/maps` and `/regular/maps_en` to the ten
acquisition documents below (twelve total). Minimal maps/mobs ID/name DTOs and
translation paths are validated before any snapshot transaction. Original map
and English payloads enter SourceSnapshots alongside the domain update, so
failed imports cannot replace reference names independently. Mapping fingerprint
version 3 forced re-import after that change. Public graph queries extract only requested
names through PostgreSQL JSONB within their repeatable-read transaction; missing
older snapshots return unresolved references until the next successful sync.

Mapping fingerprint version 4 forces reconciliation after exact duplicate task
reward handling and craft-edition persistence changed. Craft `gameEditions` are
stored as PostgreSQL `text[]`; exact duplicate rewards are collapsed only within
the same task and reward state.

Mapping fingerprint version 5 forces reconciliation of structured weapon preset
relations from the existing items snapshot. `ItemPresets` reconciles by
`PresetItemId`; changed bases update the FK and missing relationships are deleted
before stale items. A malformed weapon preset cannot replace the last-known-good
dataset.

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
    N --> O[Reconcile generalized acquisitions and owned children]
    O --> P[Commit]
    P --> Q[Invalidate application cache]
    Q --> R[Record successful SyncRun]
```

## Ordering

A safe relational write order:

1. Traders
2. Items and ItemPresets
3. Tasks
4. TaskPrerequisites
5. TaskTraderRequirements
6. TaskGlobalVariableRequirements and TaskDialogueRequirements
7. TaskDialogueRequirementTraders
8. HideoutStations needed by crafts
9. TraderOffers and TraderOfferCosts
10. Crafts and CraftInputs
11. TaskItemRewards and TaskObjectives

All references resolve during mapping. Acquisition-owned children are deleted
before their parent, and stale acquisition parents are deleted before stale
Tasks, Items, Traders, or HideoutStations.

## Superseded Phase 1.5 reconciliation policy

Validate the complete selected-mode candidate before touching operational data.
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

The quest-gated-only selection and money-key coalescing in this historical
section are superseded by the Redesign Phase 2 policy below.

## Redesign Phase 2 generalized acquisition policy

The client fetches ten documents: tasks, tasks English, items, items English,
traders, traders English, barters, crafts, hideout stations, and hideout English.
Every document contributes to the versioned source hash and successful snapshot
metadata. Production safety floors require nonempty barter and craft collections
in addition to the existing item/task/trader and localization floors; reduced
tests may explicitly lower those two floors.

- Map normal and quest-gated money sales. `taskUnlock` is nullable; trader,
  currency item, and non-null task references must resolve. Preserve price,
  buyLimit, restock amount, and output quantity without using them as identity.
- Money sales have no upstream ID. On every changed successful snapshot, delete
  and deterministically reinsert the complete regular-mode money-sale set. This
  preserves collision multiplicity and removes stale rows without claiming row
  continuity. An unchanged source hash skips reconciliation entirely.
- Reconcile barters by `(GameMode, ExternalOfferId)`. Replace the complete cost
  child set for all current barters, preserving decimal counts and removing stale
  costs and offers.
- Reconcile crafts by `(GameMode, ExternalCraftId)`. Upsert only referenced,
  localized hideout stations; replace craft input sets; then remove stale crafts
  and unreferenced stations. Craft inputs and station/task levels are metadata,
  never prerequisite edges.
- Replace task item rewards as a complete regular-mode owned set. Collapse only
  byte-for-byte equivalent public reward facts within one task/state using item,
  count, and canonical attributes; keep Start and Finish distinct and never use
  source array order as identity. Reject nonempty attributes until modeled.
- Reconcile objectives by `(TaskId, ObjectiveId)`. Persist type plus canonical
  recursively property-sorted JSONB; arrays and scalar JSON types are preserved.
  Objective `taskStatus` fields do not alter TaskPrerequisites.

Write order is shared parents and stations, task requirement sets, dialogue
joins, offer costs/offers, craft inputs/crafts, rewards, objectives, then stale
stations/tasks/items/traders. All steps run inside the existing single database
transaction and advisory-lock scope. A mapper/reference/validation error occurs
before domain writes. A database failure rolls back generalized acquisitions and
retains the last-known-good snapshot.

Missing output/input/reward items, traders, non-null task unlocks, or referenced
stations invalidate the candidate. The mapper creates no placeholders. The only
intentionally optional relationship is a proven absent/null task unlock on a
normal sale, barter, or craft. Non-quest crafts may omit `taskUnlock`; required
collections and explicit malformed/null values remain errors.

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

Multi-mode fingerprints use fingerprint version 6 and hash the canonical tuple
`(GameMode, sorted endpoint/hash pairs)`. The previous successful hash comparison
is filtered to the same GameMode, so a changed PvE source cannot cause Regular
PvP reconciliation and vice versa.

## Snapshot storage

Store raw envelopes after successful fetch/validation.

Every snapshot explicitly stores GameMode, endpoint, locale, capture time, hash,
and payload. Snapshot lookup for task/objective/map presentation is filtered by
both GameMode and the mode-specific endpoint path.

## Multi-mode execution

`SyncService.RunAsync(GameMode)` fetches, validates, maps, hashes, and reconciles
exactly one mode. Reconciliation deletes stale rows only inside that mode.
Scheduled execution runs `regular`, `pvp-season`, then `pve` sequentially. Manual
execution accepts the same single mode through the protected admin endpoint.

All mode syncs intentionally share the existing global PostgreSQL advisory lock.
The datasets are small and daily; global serialization keeps transaction and
operator behavior simple and prevents overlapping writers. A failed mode run is
recorded independently and cannot roll back a previously committed mode.

Completeness floors remain conservative safety floors (items 100, tasks 100,
traders 5, at least one barter and craft), not parity assertions. The live audit
shows every supported mode well above them, while permitting legitimate count
differences. See `MULTI_MODE_AUDIT.md`.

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

## Phase 4 implementation

`Infrastructure/Sync/SyncService` is a scoped, explicitly invoked service. It is
registered in DI but has no startup, scheduled, HTTP, or public request trigger.
It fetches all ten datasets using TarkovJsonClient, calls ImportMapper, rejects
invalid candidates, and preserves duplicate money rows for owned-set persistence.

A PostgreSQL session advisory lock (741904031) serializes writers across processes
from before fetch until completion. Use a dedicated scoped DbContext for a run.
The Running SyncRun is saved first. All domain reconciliation, raw snapshots, and
successful terminal metadata commit in one EF transaction. On error, transaction
disposal rolls back, the change tracker is cleared, and failure metadata is saved
outside that transaction with a separate five-second cancellation budget. Caller
cancellation is recorded where possible and propagated. If the DB itself is
unavailable, failure metadata cannot be guaranteed. No exception bodies or
connection strings are persisted; diagnostics store codes/counts.

The client capture wrapper retains the full response JSON, source URL and UTC
fetch time without expanding the upstream DTO projection. Each successful run,
including no-change runs, stores ten SourceSnapshots. Snapshot hashes use JSON
with recursively sorted object properties; array order and numeric spelling are
preserved. A versioned hash of endpoint/hash pairs is stored in SyncRuns. A match
against the latest Succeeded/Unchanged run skips all domain reconciliation and
records Unchanged. Mapping and safety validation still run before that check.
Raw source changes can trigger reconciliation even if retained domain facts do
not change. Snapshot retention and application cache invalidation are deferred;
there is no application data cache yet.

Completeness safety floors require at least 100 items, 100 tasks and five traders,
nonempty English dictionaries, and a nonempty barter source collection. Required
fields and references remain the Phase 3 parser/mapper's responsibility. These
floors reject the checked-in reduced fixtures and empty payloads; they cannot
prove that a syntactically valid upstream dataset has not been partially reduced.
There is no authoritative upstream total-count/atomic-revision manifest in the
captured contract. Tests explicitly lower the floors for offline fixtures; never
use those fixture settings for production replacement imports.

Surviving entity, stable barter/craft, objective, and requirement keys retain internal IDs. Requirements reconcile
by task pair, task/condition ID, or the trader requirement policy in DATABASE.md.
Dialogue joins reconcile by condition/trader PK. Missing relations and offers are
deleted before missing tasks, then missing items/traders, all in the transaction.
Only rows in the requested game mode are reconciled. Empty requirement and owned child sets are
valid removals when the complete source passes validation and configured safety floors.
