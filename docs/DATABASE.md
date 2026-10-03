# Database Design

## Item browser statistics

`ItemBrowserStats` is an optional one-to-one dependent of `Items` keyed by
`ItemId` with cascade delete. It stores the explicit nullable fields required by
the Item Browser, plus `text[]` coverage/cure/stim summaries. Each stim-effect
entry is a bounded JSON-encoded fact (name, numeric value, percent flag,
duration, delay, and chance) inside the existing array; this is not a generic
EAV model and public queries do not read snapshot JSON. Older display-only
entries remain decodable during rolling deployment. Indexes cover
`(BrowserCategory, ItemId)`, `Caliber`, and `ArmorClass`. The migration is
additive: it creates the table, foreign key, and indexes without altering or
deleting existing item, offer, task, acquisition, or seasonal rows.

See `ITEM_BROWSER_AUDIT.md` for source paths and normalization decisions.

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

### ItemPresets

Weapon preset identity remains separate from base weapon identity. The source
proves one base weapon per preset through `ItemPropertiesPreset.baseItem`; the
flat component list is validation evidence and is not persisted as a component
tree because acquisition queries do not need attachment topology.

```text
ItemPresets
-----------
PresetItemId bigint PK, FK -> Items.Id ON DELETE CASCADE
BaseItemId bigint FK -> Items.Id ON DELETE RESTRICT

INDEX(BaseItemId)
```

Only structured preset records whose base item is a `gun` are retained. This
prevents armor presets and arbitrary contained attachments from inheriting a
weapon acquisition method.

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

### Generalized acquisition strategy

Redesign Phase 1 keeps `TraderOffers` as the typed table for sales and barters
and adds parallel typed tables for crafts and task item rewards. It does not add
a nullable, generic `AcquisitionMethods` supertable. The proven sources have
different identities, owners, and child data, so a parent table would add joins
without removing meaningful nulls or reconciliation differences. All typed
tables reference the same `Items` rows, allowing any item to have many methods.

`TraderOffers` is evolved in place so existing quest-gated rows and public
offer IDs survive the migration. Existing public queries continue to select
only rows with a task unlock until a later API redesign.

### TraderOffers

Money sales and barters share the trader, output item, loyalty level, optional
task gate, commerce limits, and output quantity. Barter inputs use child rows.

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
TaskUnlockId bigint FK -> Tasks.Id NULL
CurrencyItemId bigint FK -> Items.Id NULL
OutputQuantity numeric NOT NULL DEFAULT 1
Price numeric NULL
BuyLimit int NULL
RestockAmount numeric NULL

INDEX(GameMode, OfferedItemId, TraderId, MinTraderLevel, TaskUnlockId, CurrencyItemId)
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

Map `OfferedItemId` from the parent item of `buyFromTrader[]` or the barter's
offeredItem.item. CurrencyItemId maps from currencyItem, not the currency label.
ExternalOfferId preserves the barter id; never fabricate an upstream money ID.
Price, BuyLimit, RestockAmount, and OutputQuantity are mutable facts and never
participate in identity.

#### Identity and reconciliation

The former six-field money key is now a non-unique lookup index. The live Phase 0
snapshot has four ungated collision groups for that tuple, and the source exposes
no sale ID. Internal PKs distinguish rows, but are not presented as upstream
identity. Future synchronization must reconcile the complete money-sale row set
within an owning `(GameMode, OfferedItem, Trader)` scope. It may preserve IDs for
unambiguous matches, but must replace ambiguous same-key members as an ownership
set. It must not use price, limit, restock, array position, or a fabricated ID.

Barters retain `UNIQUE(GameMode, ExternalOfferId)`. Their mutable output, trader,
gate, level, limits, and costs update under that identity.

### TraderOfferCosts

```text
TraderOfferCosts
----------------
Id bigint PK
TraderOfferId bigint FK -> TraderOffers.Id NOT NULL
RequiredItemId bigint FK -> Items.Id NOT NULL
Quantity numeric NOT NULL

INDEX(TraderOfferId)
INDEX(RequiredItemId)
```

Cost rows have no upstream child ID, so duplicate items are allowed and future
sync replaces the cost set owned by a barter. Deleting an offer cascades to its
cost rows; deleting a referenced item is restricted.

### Crafts and hideout stations

`HideoutStations` stores only the station identity and localized name needed by
crafts. `Crafts` uses the upstream craft ID and an optional task unlock.

```text
HideoutStations(Id PK, TarkovId, GameMode, Name)
UNIQUE(GameMode, TarkovId)

Crafts
------
Id bigint PK
ExternalCraftId varchar NOT NULL
GameMode varchar NOT NULL
OutputItemId bigint FK -> Items.Id NOT NULL
OutputQuantity numeric NOT NULL
TaskUnlockId bigint FK -> Tasks.Id NULL
HideoutStationId bigint FK -> HideoutStations.Id NOT NULL
StationLevel int NOT NULL
DurationSeconds int NULL
GameEditions text[] NOT NULL DEFAULT '{}'

UNIQUE(GameMode, ExternalCraftId)
INDEX(OutputItemId)
INDEX(TaskUnlockId)
INDEX(HideoutStationId)

CraftInputs
-----------
Id bigint PK
CraftId bigint FK -> Crafts.Id NOT NULL
RequiredItemId bigint FK -> Items.Id NOT NULL
Quantity numeric NOT NULL
IsTool boolean NOT NULL
```

Craft inputs are owned metadata and cascade only when their craft is deleted.
Ingredients and station levels are never task prerequisite edges.

### Task item rewards

```text
TaskItemRewards
---------------
Id bigint PK
GameMode varchar NOT NULL
TaskId bigint FK -> Tasks.Id NOT NULL
RewardState varchar NOT NULL -- Start | Finish
ItemId bigint FK -> Items.Id NOT NULL
Quantity numeric NOT NULL

INDEX(TaskId)
INDEX(ItemId)
```

Start and completion rows remain distinct through `RewardState`. No unique key
is imposed on `(Task, RewardState, Item)`: nine live groups collide and reward
children have no source IDs. Future sync replaces each task/state child set as a
unit. Exact duplicate public reward objects collapse by task, state, item, count,
and canonical attributes; source array order is not stored as identity. A
nonempty attributes object is rejected until its semantics are modeled. Task
deletion cascades to its owned reward rows; item deletion is restricted.

### Task objectives

```text
TaskObjectives
--------------
Id bigint PK
TaskId bigint FK -> Tasks.Id NOT NULL
ObjectiveId varchar NOT NULL
ObjectiveType varchar NOT NULL
RawPayload jsonb NOT NULL

UNIQUE(TaskId, ObjectiveId)
```

Objective IDs are task-scoped. The discriminator is queryable while JSONB
preserves the 20 proven polymorphic shapes without a speculative wide schema.
Objectives cascade with their owning task and never create prerequisite edges.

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
GameMode varchar NOT NULL
StartedAt timestamptz NOT NULL
FinishedAt timestamptz NULL
Status varchar NOT NULL
SourceHash text NULL
Error text NULL
INDEX(GameMode, Status, Id)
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
INDEX(GameMode, Endpoint, Id)
```

Retention can be limited later.

## Manual seasonal Wiki import

These tables are intentionally separate from `Tasks`, `TaskPrerequisites`, and
TarkovDev `SourceSnapshots`:

```text
SeasonalQuestImportRuns(Id, QuestlineKey, StartedAt, CompletedAt, SeedUrl, QuestCount,
  EdgeCount, WarningCount, Status, SourceType, ContentHash)
SeasonalQuests(Id, QuestlineKey, CanonicalKey, Name, Trader, ObjectivesJson jsonb,
  RequirementsJson jsonb, RewardsJson jsonb, SourceType, SourceUrl,
  SourcePageId, ImportedAt, ImportRunId, UNIQUE(QuestlineKey, CanonicalKey))
SeasonalQuestEdges(Id, FromQuestId, ToQuestId, Outcome, ImportRunId,
  UNIQUE(FromQuestId, ToQuestId, Outcome))
SeasonalQuestEdgeOverrides(Id, QuestlineKey, Kind, FromQuestId, ToQuestId,
  Outcome, CreatedAt, UpdatedAt,
  UNIQUE(QuestlineKey, Kind, FromQuestId, ToQuestId, Outcome))
SeasonalQuestLayoutOverrides(Id, QuestlineKey, QuestId, X, Y, UpdatedAt,
  UNIQUE(QuestlineKey, QuestId))
SeasonalQuestNodeOverrides(Id, QuestlineKey, QuestId, TraderTarkovId,
  CreatedAt, UpdatedAt, UNIQUE(QuestlineKey, QuestId))
SeasonalWikiPreviews(Id uuid, QuestlineKey, CreatedAt, ExpiresAt, SeedUrl, ContentHash,
  PayloadJson jsonb)
FeatureFlags(Name PK, IsEnabled, UpdatedAt)
```

`CanonicalKey` uses the stable Wiki page ID when supplied by MediaWiki.
`QuestlineKey` is derived from the canonical seed page identity, so a repeat
preview/import of the same seed deterministically replaces only that questline
while an independently seeded successful import becomes the single current
seasonal dataset. Previously keyed rows may remain in storage as an implementation
detail, but no public/admin selector exposes historical seasons. Edge
outcome is `Normal`, `Choice`, `Success`, or `Failure`; it is domain data, not a
display color. `Choice` represents an alternative questline branch and is never
rewritten as `Failure`. Multiple incoming seasonal Wiki edges are stored as
source relations and are not, by themselves, an AND prerequisite group; no
AND semantics are inferred by the public seasonal graph. Preview rows contain only
the normalized representation and expire after
45 minutes. Import consumes the server-held preview in one transaction, replaces
the matching questline's Wiki edge set, updates quests by questline/canonical
key, deletes only that questline's stale quests, and rolls back the whole
operation on failure. The seeded
`seasonalQuestline` flag is false and changing it never deletes imported data.
When the flag is active, the public query deterministically selects the most
recently completed successful `WikiManual` import run's questline key. It never
merges independently imported questlines and there is no separately persisted
active-questline key.

Migration `20261002141529_SeasonalQuestGraphOverrides` adds only the three
override tables above. Imported `SeasonalQuests` and `SeasonalQuestEdges` remain
the source graph. `SeasonalQuestEdgeOverrides.Kind` is constrained to
`HideSource` or `AddManual`, and its outcome is constrained to `Normal`,
`Choice`, `Success`, or `Failure`. Foreign keys reference existing seasonal quests and
cascade only when those seasonal quest rows are removed. The effective graph
applies hide/add edge overrides, optional saved coordinates, and optional trader
mappings at read time. Resetting editor state deletes override rows only; it does
not modify imported Wiki rows or the feature flag.

Migration `20261002221736_SeasonalSuccessEdgeOverride` only widens the existing
edge-override outcome check constraint to admit `Success`. It does not rewrite,
remove, or replace imported seasonal quest data or regular task/item data.

Sync-run hashes and last-success lookups are mode-local. Existing SyncRuns are
backfilled to `regular` by `MultiGameModeSyncRuns`; principal entity uniqueness
continues to use `(GameMode, TarkovId)`. Relations use internal IDs resolved from
mode-scoped dictionaries during transactional import, and graph/offer/craft/reward
queries retain the same mode predicate throughout a request.

## ER diagram

```mermaid
erDiagram
    TRADERS ||--o{ TASKS : owns
    TASKS ||--o{ TASK_PREREQUISITES : depends_on
    TASKS ||--o{ TASK_PREREQUISITES : required_by
    TASKS ||--o{ TASK_TRADER_REQUIREMENTS : has
    TRADERS ||--o{ TASK_TRADER_REQUIREMENTS : referenced

    TRADERS ||--o{ TRADER_OFFERS : publishes
    TASKS o|--o{ TRADER_OFFERS : optionally_unlocks

    ITEMS ||--o{ TRADER_OFFERS : offered_item
    ITEMS o|--o{ TRADER_OFFERS : money_currency
    TRADER_OFFERS ||--o{ TRADER_OFFER_COSTS : owns
    ITEMS ||--o{ TRADER_OFFER_COSTS : required_item
    HIDEOUT_STATIONS ||--o{ CRAFTS : station
    ITEMS ||--o{ CRAFTS : output_item
    TASKS o|--o{ CRAFTS : optionally_unlocks
    CRAFTS ||--o{ CRAFT_INPUTS : owns
    ITEMS ||--o{ CRAFT_INPUTS : required_item
    TASKS ||--o{ TASK_ITEM_REWARDS : owns
    ITEMS ||--o{ TASK_ITEM_REWARDS : grants
    TASKS ||--o{ TASK_OBJECTIVES : owns
    TASKS ||--o{ TASK_GLOBAL_VARIABLE_REQUIREMENTS : has
    TASKS ||--o{ TASK_DIALOGUE_REQUIREMENTS : has
    TASK_DIALOGUE_REQUIREMENTS ||--o{ TASK_DIALOGUE_REQUIREMENT_TRADERS : references
    TRADERS ||--o{ TASK_DIALOGUE_REQUIREMENT_TRADERS : referenced
    SEASONAL_QUEST_IMPORT_RUNS ||--o{ SEASONAL_QUESTS : imports
    SEASONAL_QUEST_IMPORT_RUNS ||--o{ SEASONAL_QUEST_EDGES : imports
    SEASONAL_QUESTS ||--o{ SEASONAL_QUEST_EDGES : from
    SEASONAL_QUESTS ||--o{ SEASONAL_QUEST_EDGES : to
```

## Delete/update strategy

Sync behavior should avoid destructive partial updates.

Recommended approach:

1. parse and validate complete incoming data,
2. begin transaction,
3. upsert parent entities,
4. replace owned child sets and reconcile source-ID acquisitions,
5. delete stale dependents before stale parents and verify FK resolution,
6. commit.

Do not truncate production tables before successfully validating new input.

Shared references from acquisitions to Items, Tasks, Traders, and
HideoutStations use restricted deletes. Delete acquisition rows in controlled
sync order before stale shared parents. Offer costs and craft inputs cascade
from their acquisition owner. Task item rewards and objectives cascade from
their owning task. These ownership cascades do not enter the prerequisite DAG;
both TaskPrerequisite task relationships remain restricted.

### Redesign Phase 1 migration compatibility

`GeneralizedAcquisitionModel` alters `TaskUnlockId` to nullable, adds commerce
columns with `OutputQuantity = 1` for existing rows, replaces the money unique
index with a non-unique lookup index, and creates the new tables. It does not
rewrite or renumber existing offers. Applying migrations remains explicit.

The generated downgrade necessarily discards rows and tables that the old model
cannot represent: normal offers, duplicate money rows, crafts, rewards,
objectives, and owned costs/inputs. Treat downgrade as a data-restoring operation
and restore a pre-migration backup when generalized data has been ingested.

### Phase 4 trader-requirement reconciliation key

The Phase 2 table deliberately has no unique constraint for trader requirements.
For synchronization, use `(TaskId, SourceRequirementId)` when the source ID is
non-null. Mutable trader/type/comparator/value facts update on that identity.
For a null source ID, use `(TaskId, TraderId, RequirementType, CompareMethod, Value)`;
there is no evidence for continuity when one of those facts changes. Collapse
identical candidate duplicates and reject conflicting facts under the same
non-null source ID. Remove absent keys transactionally. This is an application
reconciliation policy and does not change the Phase 2 schema.
