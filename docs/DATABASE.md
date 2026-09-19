# Database Design

## Principle

Use a normalized relational model for operational data.

JSONB is intended primarily for raw upstream snapshots and diagnostics.
Operational domain relations must not use JSONB unless there is a demonstrated need.
Store prerequisite status values as PostgreSQL `text[]`.

The database does **not** need to mirror the nested upstream JSON structure.

The public API can return nested graph DTOs.

## ID strategy

For upstream-backed entities:

- `Id`: internal `bigint` primary key
- `TarkovId`: upstream ID string
- `GameMode`: enum/string, initially `regular`

Unique constraint:

```text
(GameMode, TarkovId)
```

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

Image field mapping must be decided from real item fixtures.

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
TarkovId varchar NOT NULL
GameMode varchar NOT NULL
TraderId bigint FK -> Traders.Id
TraderLevel int NOT NULL
TaskUnlockId bigint FK -> Tasks.Id NULL
BuyLimit int NULL

UNIQUE(GameMode, TarkovId)
INDEX(TaskUnlockId)
INDEX(TraderId)
```

`TaskUnlockId = NULL` means the offer is not known to be quest-gated.

### TraderOfferRewards

```text
TraderOfferRewards
------------------
OfferId bigint FK -> TraderOffers.Id
ItemId bigint FK -> Items.Id
Count numeric NOT NULL

PRIMARY KEY(OfferId, ItemId)
INDEX(ItemId)
```

If source data permits the same item multiple times with distinct attributes, use a surrogate key.

### TraderOfferCosts

```text
TraderOfferCosts
----------------
OfferId bigint FK -> TraderOffers.Id
ItemId bigint FK -> Items.Id
Count numeric NOT NULL

PRIMARY KEY(OfferId, ItemId)
```

Currency may be represented upstream as items.
Do not special-case currency until fixtures confirm the best representation.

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

    TRADER_OFFERS ||--o{ TRADER_OFFER_REWARDS : rewards
    ITEMS ||--o{ TRADER_OFFER_REWARDS : item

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
