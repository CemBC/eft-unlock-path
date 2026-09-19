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

A sale and a barter are the same domain concept from our app's perspective.

```text
TraderOffers
------------
Id bigint PK
SourceType varchar NOT NULL -- MoneySale | Barter
ExternalOfferId varchar NULL
GameMode varchar NOT NULL
OfferedItemId bigint FK -> Items.Id NOT NULL
TraderId bigint FK -> Traders.Id
MinTraderLevel int NOT NULL
TaskUnlockId bigint FK -> Tasks.Id NULL
BuyLimit int NULL

UNIQUE(GameMode, SourceType, ExternalOfferId) WHERE ExternalOfferId IS NOT NULL
INDEX(OfferedItemId)
INDEX(TaskUnlockId)
INDEX(TraderId)
```

`TaskUnlockId = NULL` means the offer is not known to be quest-gated.

This is a conceptual recommendation, not a completed migration specification.
Constrain `SourceType` to `MoneySale` or `Barter`. `ExternalOfferId` is null for
money sales and preserves the upstream barter `id` when available. Do not invent
an external ID for a money sale. `GameMode` remains `regular` for MVP.

Map `OfferedItemId` from the parent item of `buyFromTrader[]` for money sales,
and from `offeredItem.item` for barters. Both sources provide `minTraderLevel`.
Internal `Id` is the public offer selection's relational identity.

Stable reconciliation/uniqueness for money-sale rows across syncs still needs an
explicit policy before implementation. The external-ID index does not deduplicate
null-ID money sales. Do not treat changing price, buy limit, or array position as
a proven stable identity. Barter ID stability across refreshes is unverified too.

### Output relation

`TraderOfferRewards` is not required for MVP. Each observed offer has one output
item, represented directly by `OfferedItemId`; output quantity is not needed by
this product. No synthetic money-sale output count is required. Revisit a reward
table only if a demonstrated product/source need calls for multiple outputs.

### TraderOfferCosts

```text
TraderOfferCosts
----------------
OfferId bigint FK -> TraderOffers.Id
ItemId bigint FK -> Items.Id
Count numeric NOT NULL

PRIMARY KEY(OfferId, ItemId)
```

This table remains optional if costs are useful to the product. Money costs map
from `currencyItem` and `price`; barter costs map from `requiredItems[].item` and
`count`. Phase 0 confirms currency item references and fractional barter counts.
Keep count numeric; do not use `priceRUB` as the original currency amount.

### Additional task requirements (deferred)

No additional-requirements schema is finalized. Phase 0.5 confirms numeric-state
and dialogue gates in `otherRequirements[]`, but not complete task-contributor
mappings or dialogue-step semantics. See `DATA_SOURCES.md`. Preserve evidence in
source snapshots; do not coerce variable/condition IDs into `TaskPrerequisites`
foreign keys. Display/persistence design for additional gates needs a separate
bounded decision before implementing that behavior.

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

    TRADER_OFFERS ||--o{ TRADER_OFFER_COSTS : costs
    ITEMS ||--o{ TRADER_OFFER_COSTS : item
```

## Delete/update strategy

Sync behavior should avoid destructive partial updates.

Recommended approach:

1. parse and validate complete incoming data,
2. begin transaction,
3. upsert parent entities,
4. replace relation sets for the synchronized mode,
5. verify FK resolution,
6. commit.

Do not truncate production tables before successfully validating new input.
