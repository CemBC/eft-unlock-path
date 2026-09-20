# Database Design

## Principle

Use a normalized relational model for operational data.

JSONB is intended primarily for raw upstream snapshots and diagnostics.
Operational domain relations must not use JSONB unless there is a demonstrated need.
Store prerequisite status values as PostgreSQL `text[]`.

The database does **not** need to mirror the nested upstream JSON structure.

The public API can return nested graph DTOs.

## ID strategy

For upstream-backed Items, Traders, and Tasks:

- `Id`: internal `bigint` primary key
- `TarkovId`: upstream ID string
- `GameMode`: enum/string, initially `regular`

Unique constraint:

```text
(GameMode, TarkovId)
```

TraderOffers use the source-specific identity recommendation below; money-sale
entries have no upstream offer ID.

Why keep an internal key?

- compact FK joins,
- future PvE/seasonal variants,
- ability to store synthetic/manual corrected entities,
- isolation from upstream identity semantics.

## Core schema

### Items

```text
Items
-----
Id bigint PK
TarkovId varchar NOT NULL
GameMode varchar NOT NULL
Name text NOT NULL
ShortName text NULL
IconUrl text NULL
Category text NULL
UpdatedAt timestamptz NOT NULL

UNIQUE(GameMode, TarkovId)
INDEX(Name)
```

Phase 0 confirms source `iconLink` for `IconUrl`.

### Traders

```text
Traders
-------
Id bigint PK
TarkovId varchar NOT NULL
GameMode varchar NOT NULL
Name text NOT NULL
ImageUrl text NULL

UNIQUE(GameMode, TarkovId)
```

### Tasks

```text
Tasks
-----
Id bigint PK
TarkovId varchar NOT NULL
GameMode varchar NOT NULL
Name text NOT NULL
TraderId bigint FK -> Traders.Id NULL
MinPlayerLevel int NULL
Faction varchar NULL
WikiUrl text NULL

UNIQUE(GameMode, TarkovId)
INDEX(TraderId)
```

### TaskPrerequisites

```text
TaskPrerequisites
-----------------
Id bigint PK
TaskId bigint FK -> Tasks.Id
RequiredTaskId bigint FK -> Tasks.Id
RequiredStatuses text[]

UNIQUE(TaskId, RequiredTaskId)
INDEX(RequiredTaskId)
```

The MVP has no `GroupKey`. Do not invent AND/OR grouping semantics.
Only revisit grouping and the pair uniqueness constraint if Phase 0 fixtures prove that the upstream data requires it; document that evidence before changing the schema.

### TaskTraderRequirements

```text
TaskTraderRequirements
----------------------
Id bigint PK
SourceRequirementId varchar NULL
TaskId bigint FK -> Tasks.Id
TraderId bigint FK -> Traders.Id
RequirementType varchar NOT NULL
CompareMethod varchar NOT NULL
Value numeric NOT NULL

INDEX(TaskId)
INDEX(TraderId)
```

Expected requirement types include:

- `level`
- `reputation`

### TraderOffers

Phase 1.5 decision: persist only quest-gated unlock options. A money sale and a
barter share this table; ungated entries remain in raw snapshots and do not
contribute to unlock counts. This is a current unlock catalog, not offer history.

```text
TraderOffers
------------
Id bigint PK
SourceType varchar NOT NULL -- MoneySale | Barter
ExternalOfferId varchar NULL
GameMode varchar NOT NULL -- regular for MVP
OfferedItemId bigint FK -> Items.Id NOT NULL
TraderId bigint FK -> Traders.Id NOT NULL
MinTraderLevel int NOT NULL
TaskUnlockId bigint FK -> Tasks.Id NOT NULL
CurrencyItemId bigint FK -> Items.Id NULL
BuyLimit int NULL

UNIQUE(GameMode, OfferedItemId, TraderId, MinTraderLevel, TaskUnlockId, CurrencyItemId)
    WHERE SourceType = 'MoneySale'
UNIQUE(GameMode, ExternalOfferId) WHERE SourceType = 'Barter'
INDEX(OfferedItemId)
INDEX(TaskUnlockId)
INDEX(TraderId)
INDEX(CurrencyItemId)
```

Enforce a CHECK with exactly two valid cases:

- MoneySale: ExternalOfferId IS NULL and CurrencyItemId IS NOT NULL.
- Barter: ExternalOfferId IS NOT NULL and CurrencyItemId IS NULL.

All referenced entities must belong to the offer's GameMode; validate this during
mapping. MVP supports only regular data. Preserve external IDs on referenced
Items, Traders and Tasks, using their internal PKs in these indexes and joins.

Map OfferedItemId from the parent item of buyFromTrader[] or the barter's
offeredItem.item. CurrencyItemId maps from currencyItem, not the currency label.
ExternalOfferId preserves the barter id; never fabricate an upstream money ID.
BuyLimit remains nullable mutable metadata because the existing API examples
include it. No price, priceRUB, restock, cost rows, or output quantity is needed
for resolving an unlock path. Raw snapshots preserve those upstream facts.

#### Identity and reconciliation

Use the six-field money key above as an **application unlock-option key**, not a
claim of a stable upstream transaction identity. The retained Phase 0 sample has
three quest-gated money rows and three distinct keys (zero collisions); see
DATA_SOURCES.md for exact coverage and rows. Price, buyLimit, restock amount,
array position, and a hash of the entire offer are excluded from identity.

Within an incoming snapshot, group money rows by that key. Repeated entries
represent one unlock option for this product, even if commerce values differ.
Keep BuyLimit only if all grouped values agree (including null); otherwise store
null and log the conflicting source rows. Do not arbitrarily choose a first,
minimum, maximum, or summed limit. Preserve every original row in the snapshot.
Log all duplicate-key groups so future evidence can challenge this policy.

Upsert money options by this key and barters by (GameMode, ExternalOfferId),
retaining internal Id for keys that survive. Barter source IDs distinguish
recipes without normalizing costs; do not collapse different barter IDs merely
because they unlock the same item through the same task. Duplicate barter IDs
with identical retained fields can deduplicate; conflicting retained fields fail
validation. Cross-refresh barter-ID stability is unproven and is not required:
a changed ID is a new row and the absent old ID is removed.

Delete options absent from the complete validated snapshot for the synchronized
mode inside the same transaction. A changed money key likewise removes the old
option and creates a new one; do not guess continuity. Repeated snapshots produce
no duplicates. Public offerId is the internal Id, stable while its key survives,
not a permanent bookmark guarantee. A removed selection returns not found and
requires refreshing unlock options. Invalidate caches after commit.

#### Deliberate MVP simplification

Do not create TraderOfferRewards or TraderOfferCosts in Phase 2. One offered item
FK is sufficient. CurrencyItemId exists only to distinguish money options; there
is no commerce subsystem, price history, synthetic source ID, or source-row
mapping table. Revisit costs/quantities only for an explicit product need. The
raw barter fixture's fractional costs must remain intact in snapshots.

### Additional task requirements

Store the two confirmed types in separate typed tables plus a dialogue/trader
join. This avoids a generic JSON payload, nullable union fields, or invented
variable-definition entities. GameMode is inherited from TaskId; a condition ID
is unique within its task and type, not assumed globally unique.

```text
TaskGlobalVariableRequirements
------------------------------
Id bigint PK
TaskId bigint FK -> Tasks.Id NOT NULL
SourceConditionId varchar NOT NULL
VariableId varchar NOT NULL
CompareMethod varchar NOT NULL
Value numeric NOT NULL

UNIQUE(TaskId, SourceConditionId)

TaskDialogueRequirements
------------------------
Id bigint PK
TaskId bigint FK -> Tasks.Id NOT NULL
SourceConditionId varchar NOT NULL

UNIQUE(TaskId, SourceConditionId)

TaskDialogueRequirementTraders
------------------------------
DialogueRequirementId bigint FK -> TaskDialogueRequirements.Id NOT NULL
TraderId bigint FK -> Traders.Id NOT NULL

PRIMARY KEY(DialogueRequirementId, TraderId)
INDEX(TraderId)
```

SourceConditionId maps verbatim from otherRequirements[].id. VariableId is an
opaque upstream string, **not** a Tasks FK. Preserve the comparator literally
and value as numeric, without rounding to an integer or interpreting its meaning.
Do not constrain comparators to the observed >= alone. Each dialogue row retains
its condition even if its traders array is empty; its join rows retain distinct
trader references, not task ownership or inferred dialogue steps. Source order
and duplicate trader occurrences remain in snapshots, without invented logical
meaning. Multiple traders do not establish AND/OR semantics.

Replace these requirement sets for synchronized tasks transactionally, including
removal of disappeared conditions/trader links. Cascade task deletion to its
owned additional requirements and dialogue deletion to its join rows. Trader
FKs restrict deletion until referencing rows are removed. Unique indexes also
serve TaskId lookups. Validate trader mode against the owning task's mode.

Reject malformed known requirements, unresolved trader references, and duplicate
condition IDs with conflicting facts; identical duplicates may deduplicate.
An unrecognized otherRequirements type fails candidate validation rather than
silently publishing an apparently complete path. Capture its evidence for a
bounded schema decision; retain the last-known-good operational dataset.

These tables never feed TaskPrerequisites. Display gates separately for the
unlock task and every ancestor, with a partial-path indication when present.
Global variables remain unresolved numeric conditions; dialogue names the
referenced traders and states that the exact interaction is unspecified. Do not
infer contributor quests, counter names, dialogue choices, completion, or player
availability. API/UI shape updates are a later implementation prerequisite,
not a reason to defer preserving these known facts in Phase 2.

## Synchronization metadata

### SyncRuns

```text
SyncRuns
--------
Id bigint PK
StartedAt timestamptz NOT NULL
FinishedAt timestamptz NULL
Status varchar NOT NULL
SourceHash text NULL
Error text NULL
```

### SourceSnapshots

```text
SourceSnapshots
---------------
Id bigint PK
Endpoint varchar NOT NULL
GameMode varchar NOT NULL
Locale varchar NULL
Payload jsonb NOT NULL
Hash varchar NOT NULL
FetchedAt timestamptz NOT NULL
```

Retention can be limited later.

## ER diagram

```mermaid
erDiagram
    TRADERS ||--o{ TASKS : owns
    TASKS ||--o{ TASK_PREREQUISITES : depends_on
    TASKS ||--o{ TASK_PREREQUISITES : required_by
    TASKS ||--o{ TASK_TRADER_REQUIREMENTS : has
    TRADERS ||--o{ TASK_TRADER_REQUIREMENTS : referenced

    TRADERS ||--o{ TRADER_OFFERS : publishes
    TASKS ||--o{ TRADER_OFFERS : unlocks

    ITEMS ||--o{ TRADER_OFFERS : offered_item

    ITEMS o|--o{ TRADER_OFFERS : money_currency
    TASKS ||--o{ TASK_GLOBAL_VARIABLE_REQUIREMENTS : has
    TASKS ||--o{ TASK_DIALOGUE_REQUIREMENTS : has
    TASK_DIALOGUE_REQUIREMENTS ||--o{ TASK_DIALOGUE_REQUIREMENT_TRADERS : references
    TRADERS ||--o{ TASK_DIALOGUE_REQUIREMENT_TRADERS : referenced
```

## Delete/update strategy

Sync behavior should avoid destructive partial updates.

Recommended approach:

1. parse and validate complete incoming data,
2. begin transaction,
3. upsert parent entities,
4. replace requirement sets and reconcile offers by the keys above,
5. delete stale dependents before stale parents and verify FK resolution,
6. commit.

Do not truncate production tables before successfully validating new input.

### Phase 4 trader-requirement reconciliation key

The Phase 2 table deliberately has no unique constraint for trader requirements.
For synchronization, use `(TaskId, SourceRequirementId)` when the source ID is
non-null. Mutable trader/type/comparator/value facts update on that identity.
For a null source ID, use `(TaskId, TraderId, RequirementType, CompareMethod, Value)`;
there is no evidence for continuity when one of those facts changes. Collapse
identical candidate duplicates and reject conflicting facts under the same
non-null source ID. Remove absent keys transactionally. This is an application
reconciliation policy and does not change the Phase 2 schema.
