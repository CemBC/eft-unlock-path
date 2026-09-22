# Acquisition Redesign Data Sources

## Quest semantic follow-up

[QUEST_SEMANTICS_AUDIT.md](QUEST_SEMANTICS_AUDIT.md) records the 2026-09-22
live-source audit and normalization contract. Hunting Trip explicitly grants
30 FMJ rounds at start, independently of its sale/barter/craft acquisitions.
Playing the Market's Mechanic LL2 sale does not establish a quest trader gate.
Only published taskRequirements yield quest edges; unresolved numeric conditions
are never reverse-engineered into prerequisites. New map/target dictionaries
support objective names, not new acquisition types. No persistence schema changed.

## Scope and capture

This report is the Redesign Phase 0 source spike. It documents current PvP
`regular` data without changing the production DTOs, database, sync, API, graph,
or frontend. Structured `json.tarkov.dev` responses are the evidence. Wiki URLs
present in task/item records are display metadata, not relationship evidence.

The source responses were captured on 2026-09-21 in Europe/Istanbul. Reduced
fixtures and full-response SHA-256 values are recorded in
`fixtures/acquisition-redesign/capture-manifest.json`. The inspected endpoint
catalog and base/English responses were:

- `/endpoints`
- `/regular/items` and `/regular/items_en`
- `/regular/barters`
- `/regular/crafts`
- `/regular/hideout` and `/regular/hideout_en`
- `/regular/tasks` and `/regular/tasks_en`
- `/regular/traders` and `/regular/traders_en`

The current snapshot contains 5,442 items, 515 tasks, 2,673 direct-money sale
rows, 855 barters, and 214 crafts. These counts describe one snapshot and are not
completeness constants.

## Envelope and localization shapes

| Endpoint | Entity location | Localization |
|---|---|---|
| `/regular/items` | `data.items[itemId]` | `items_en.data[sourceString]`; paths include `$.data.items.*.name` and `.shortName` |
| `/regular/barters` | `data[]` | `translations: []` |
| `/regular/crafts` | `data[]` | `translations: []` |
| `/regular/hideout` | `data[stationId]` | `hideout_en.data[sourceString]`; station name path `$.data.*.name` |
| `/regular/tasks` | `data.tasks[taskId]` | `tasks_en.data[sourceString]`; task and objective-description paths are declared in `translations` |
| `/regular/traders` | `data[traderId]` | `traders_en.data[sourceString]`; trader name path `$.data.*.name` |

Base names remain localization keys, for example `5fd20ff893a8961fc660a954
Name`. IDs and relationships must be resolved before localized display strings
are merged. Locale dictionary keys are case-sensitive.

## Acquisition relationships

### Normal trader sale: supported

The output is the parent item. A sale has no independent upstream ID.

| Fact | Exact path |
|---|---|
| output item | key of `data.items[itemId]` |
| sale row | `data.items[itemId].buyFromTrader[index]` |
| trader | `.trader` |
| loyalty level | `.minTraderLevel` |
| currency item | `.currencyItem` |
| display currency code | `.currency` |
| source price | `.price` |
| converted rouble price | `.priceRUB` |
| buy limit | `.buyLimit` |
| source stock/restock value | `.restockAmount` |
| quest gate | `.taskUnlock` |

The Key case (`67d3ed3271c17ff82e0a5b0b`) is currently sold by Therapist
(`54cb57776803fa99248b456e`) at loyalty level 2 for 689,440 roubles,
with `buyLimit: 1` and `taskUnlock: null`.

All 2,673 current sale rows have exactly the nine fields demonstrated by the
fixture. There are 2,572 rows with explicit `taskUnlock: null` and 101 with a
task ID. No other sale-row field is an additional quest link. `restockAmount`
and `buyLimit` constrain commerce; the trader's own loyalty-tier thresholds are
separate data in `/regular/traders`. The existing `buyFromTrader` source shape
is sufficient for both normal and quest-gated direct sales.

### Quest-gated trader sale: supported

The relationship remains:

```text
data.items[itemId]
  -> buyFromTrader[index]
  -> taskUnlock
  -> data.tasks[taskUnlock]
```

The current Ammunition case (`5aafbde786f774389d0cbc0f`) row is Mechanic LL2,
203,190 roubles, limit 2, and has `taskUnlock: 5ac345dc86f774288030817f`,
which resolves to Playing the Market. This reconfirms the existing relationship
after the tasks schema drift.

### Normal trader barter: supported

Barters are independent rows with upstream IDs.

| Fact | Exact path |
|---|---|
| identity | `data[index].id` |
| output item and quantity | `.offeredItem.item`, `.offeredItem.count` |
| optional base item metadata | `.offeredItem.baseId`, when present |
| trader | `.trader` |
| loyalty level | `.minTraderLevel` |
| inputs and quantities | `.requiredItems[index].item`, `.count` |
| per-item attributes | `.requiredItems[index].attributes`; output attributes are `.offeredItem.attributes` |
| quest gate | `.taskUnlock` |
| commerce limits | `.buyLimit`, `.restockAmount` |

Barter `6aacf0d4321213603307e8ff2-5fc275cf85fd526b824a571a`
offers 20 `.338 Lapua Magnum FMJ` (`5fc275cf85fd526b824a571a`)
from Skier LL4 for three `5734758f24597738025ee253`, with
`taskUnlock: null`. The current snapshot has 789 non-quest barters.

### Quest-gated trader barter: supported

The relationship is:

```text
data[barterIndex].offeredItem.item -> item
data[barterIndex].taskUnlock -> data.tasks[taskId]
```

Current barter `6aacf114321213603308074b5` offers one Ammunition case from
Mechanic LL1 for two thermite and two Gunpowder "Eagle". Its task unlock is
`60e71d6d7fcf9c556f325055` (The Courier). The current snapshot has 66
quest-gated barters. The old Ammunition case relationship remains representative.

### Crafts and hideout production: supported

`/regular/crafts` is a non-localized array. `/regular/hideout` resolves station
IDs and names.

| Fact | Exact path |
|---|---|
| craft identity | `data[index].id` |
| output item and quantity | `.productItem.item`, `.productItem.count` |
| input items and quantities | `.requiredItems[index].item`, `.count` |
| tool marker/other input attributes | `.requiredItems[index].attributes` |
| quest-item requirements | `.requiredQuestItems[index].item` |
| station | `.station` -> `/regular/hideout` `data[stationId]` |
| station level | `.level` |
| duration in seconds | `.duration` |
| quest unlock | `.taskUnlock`, when present |
| edition restrictions | `.gameEditions` |

The current snapshot has 214 crafts. For 181 non-quest crafts, `taskUnlock` is
absent rather than present with null. Thirty-three crafts carry a task ID.
Nine crafts have nonempty `requiredQuestItems`; one has nonempty `gameEditions`.
Those fields are requirements/metadata and must not be treated as prerequisite
quest edges.

Craft `6558d7894626375d6735670c` produces 30 `.338 Lapua Magnum FMJ` at
Workbench level 3 in 15,000 seconds and has no `taskUnlock`. Craft
`655b4669b71eeb7c4168c625` produces 50 `.300 Blackout AP` at Workbench
level 3 in 13,000 seconds and directly supplies
`taskUnlock: 63a9b229813bba58a50c9ee5` (Worst Job in the World).

The Worst Job task independently lists the same output under
`data.tasks[taskId].finishRewards.craftUnlock[]` with station, level, item, and
count. This is corroborating structured evidence for this example. Across the
snapshot, 25 of 33 craft `taskUnlock` rows had an exact station/level/item/count
counterpart in the task's `finishRewards.craftUnlock`; the craft's own
`taskUnlock` remains the direct acquisition-to-task link and must not depend on
the reverse record being present.

### Quest completion rewards: supported

An item completion reward is contained by its source task:

```text
data.tasks[taskId].finishRewards.items[index].item
data.tasks[taskId].finishRewards.items[index].count
data.tasks[taskId].finishRewards.items[index].attributes
```

The reward category/state is the containing `finishRewards` field; individual
item rows do not repeat a reward-type discriminator. Dangerous Road
(`63ab180c87413d64ae0ac20a`) grants two CALOK-B items in its completion rewards.
The current snapshot contains 901 completion item rows.

This relation is semantically different from `finishRewards.offerUnlock[]`,
which describes a trader offer unlocked by the task, and from
`finishRewards.craftUnlock[]`, which describes a craft unlock.

### Quest-provided/start item: supported for start rewards

The tasks source distinguishes item grants by reward-state container:

- initial/start grant: `data.tasks[taskId].startRewards.items[]`
- completion grant: `data.tasks[taskId].finishRewards.items[]`
- failure outcome grant: `data.tasks[taskId].failureOutcome.items[]`

Knock-Knock (`625d7005a4eb80027c4f2e09`) has one Digital secure DSP radio
transmitter (`62e910aaf957f2915e0a5e36`) at
`startRewards.items[0]`. This is direct structured proof of a quest-provided
initial item and is separate from completion rewards. There are 81 current start
item rows and no current `failureOutcome.items` rows.

`data.questItems` defines quest-item records, while objective fields such as
`findQuestItem.questItem` and `giveQuestItem.questItem` describe objective use.
Neither proves that a normal inventory item was granted. No generic structured
category beyond the three reward-state containers proves every possible meaning
of “quest-provided item”; future support should use only explicit start rewards
unless another source relation is captured.

## Quest objectives

Objectives are embedded under `data.tasks[taskId].objectives[]`. Common fields
include `id`, localization-key `description`, discriminator `type`, and often
`optional`, `count`, `maps`, or `zones`. Objective descriptions localize through
`tasks_en.data[descriptionKey]` using the declared path
`$.data.tasks.*.objectives[*].description`.

The current discriminator set and counts are:

| Type | Count | Representative variant fields |
|---|---:|---|
| `visit` | 209 | `zones`, `maps`, sometimes `requiredKeys` |
| `giveItem` | 304 | `items`, `count`, durability, found-in-raid |
| `shoot` | 196 | `shotType`, targets, weapons/mods, body parts, distance, effects |
| `extract` | 86 | `exitStatus`, optional `exitName`, maps/effects |
| `findQuestItem` | 110 | `questItem`, possible locations, required keys |
| `giveQuestItem` | 99 | `questItem`, count |
| `findItem` | 138 | `items`, count, durability, found-in-raid |
| `plantItem` | 126 | item fields plus zones/maps |
| `mark` | 83 | `markerItem`, zones/maps |
| `plantQuestItem` | 13 | `questItem`, zones/maps |
| `useItem` | 9 | `useAny`, comparator, zones/maps |
| `buildWeapon` | 30 | item/category constraints and nested build attributes |
| `taskStatus` | 9 | task, status array |
| `traderLevel` | 10 | trader, level |
| `skill` | 6 | skill, level |
| `sellItem` | 5 | item fields |
| `globalVariable` | 4 | nested opaque variable predicate |
| `experience` | 2 | health/effect/time fields |
| `traderStanding` | 1 | trader, comparator, value |
| `dialogue` | 1 | traders |

The fixture retains kill (`shoot` with `shotType: "kill"`), collection/turn-in,
visit, extract, plant/place, mark, quest-item, and use-item variants. The union is
not uniform: some properties are absent by type, some accept null, and two
durability fields were observed as both numbers and strings. Objective IDs are
not globally unique, although `(taskId, objectiveId)` had no collisions in this
snapshot. Redesign implementation should initially preserve the polymorphic raw
objective alongside task, type, and source ID rather than guessing one rigid
wide schema. Frequently queried common fields can be promoted only after a
specific UI/API contract is selected.

## Item metadata for the selected-item UI

`data.items[itemId]` directly supplies `id`, localizable `name` and `shortName`,
`normalizedName`, `iconLink`, `gridImageLink`, `types[]`, `categories[]`, and
`handbookCategories[]`. Those fields are sufficient for a selected-item card and
coarse category badges after the category IDs are deliberately resolved.

The source also publishes many general and type-specific statistics, including
dimensions, weight, price observations, and a polymorphic `properties` object.
They are not needed to answer acquisition paths and should not broaden the
product into combat/stat tooling. No mockup statistic should be fabricated when
the selected public contract has not chosen a documented source field.

## Identity observations

These are source findings, not final database keys.

| Acquisition | Upstream identity | Candidate reconciliation scope | Mutable/non-identity fields and risks |
|---|---|---|---|
| money sale | none | complete mode-owned source set replacement | price, priceRUB, restock, buy limit, array index; four ungated collision groups exist, so Phase 2 preserves every row without manufacturing child identity |
| barter | `data[].id` | mode + barter ID | trader, costs, output/count, level, task unlock, limits are mutable; no duplicate IDs observed |
| craft | `data[].id` | mode + craft ID | recipe, output/count, station/level, duration, task unlock, edition restrictions are mutable; no duplicate IDs observed |
| task reward/start item | no child ID | task + reward state, reconciled as a complete child set | item, quantity, attributes and array order are source facts; `(task,state,item)` collides in nine current groups, while ordinal is not a durable upstream identity |
| objective | objective `id`, task-scoped | mode + task + objective ID | globally repeated objective IDs exist; no task-scoped collision observed; variant payload fields remain mutable |

Money-sale collision examples prove that adding price or array position would
create unstable identities, not solve source identity. Reward rows should be
replaced/reconciled under their owning task/state unless stronger source identity
is found; do not claim that a reward ordinal is a permanent bookmark.

## Multiple acquisition paths

.338 Lapua Magnum FMJ (`5fc275cf85fd526b824a571a`) has four independently
proven branches:

1. Jaeger LL4 normal sale at `data.items[id].buyFromTrader[0]`.
2. Two normal barters, including Skier barter
   `6aacf0d4321213603307e8ff2-5fc275cf85fd526b824a571a`.
3. Workbench level 3 craft `6558d7894626375d6735670c`.
4. Start reward from task `5d25e4ca86f77409dd5cdf2c`.

The common item ID proves convergence without inventing a cross-endpoint wrapper.
The item, barter, craft, and reward fixtures remain valid examples of their real
endpoint envelopes.

## Game-mode observations

All evidence is from `/regular`. Mode is endpoint provenance; it is not present
on every entity. Four current task records expose a `gameMode` array, and crafts
have `gameEditions[]` with one nonempty current record. These are source metadata,
not evidence for PvE ingestion or a game-mode selector. Future identities remain
mode-scoped because endpoint datasets can differ.

## Phase 2 implementation status

| Capability | Current application | Remaining API/product work |
|---|---|---|
| all trader sales | Phase 2 persists normal and gated sales plus price, limit, and restock metadata | expose generalized methods in Phase 3 without treating internal money-row IDs as stable external IDs |
| all trader barters | Phase 2 persists normal and gated barters, output quantities, and normalized costs | expose generalized methods in Phase 3 |
| quest rewards | Phase 2 persists task-owned finish-reward item sets | expose completion rewards as a distinct acquisition type |
| quest-provided/start items | Phase 2 persists task-owned start-reward item sets separately from finish rewards | expose explicit start items as a distinct acquisition type |
| quest-gated crafts | Phase 2 persists crafts, station references, recipes, duration, and task unlocks | expose craft acquisitions and quest linkage |
| general crafts | Phase 2 persists crafts with no task unlock | expose normal craft acquisitions |
| hideout stations | Phase 2 persists the localized stations referenced by current crafts | include station summaries where needed by the acquisition contract |
| quest objectives | Phase 2 persists task-scoped IDs, discriminators, and canonical raw JSONB | decide which objective details the future public contract needs |
| generalized acquisition counts | public search still counts quest-gated trader offers only | define generalized count semantics in Phase 3 |

Existing prerequisite traversal remains reusable after an acquisition method has
a proven source task. Craft ingredients, barter inputs, trader loyalty, quest
items, reward items, and objectives are acquisition/task metadata unless a later
graph contract deliberately introduces correctly typed non-quest nodes. They are
never prerequisite quest edges.

Redesign Phases 1 and 2 now represent and ingest nullable task links for all
trader sales/barters, barter costs/output quantities, crafts/stations/recipes,
task reward-state items, and task objectives. Public acquisition identity and
count contracts remain Phase 3 work.

## Feasibility matrix

| Acquisition type | Structured source proven? | Quest link proven? | Stable identity available? | Fixture captured? | Phase 2 persistence supports it? |
|---|---|---|---|---|---|
| normal trader sale | Yes | N/A; explicit null | No source ID; candidate tuple has collisions | Yes | Yes |
| quest-gated trader sale | Yes | Yes, `buyFromTrader[].taskUnlock` | No source ID; complete money-set replacement | Yes | Yes |
| normal trader barter | Yes | N/A; explicit null | Yes, barter ID | Yes | Yes |
| quest-gated trader barter | Yes | Yes, `data[].taskUnlock` | Yes, barter ID | Yes | Yes |
| craft | Yes | Absence of `taskUnlock` distinguishes non-quest craft | Yes, craft ID | Yes | Yes |
| quest-gated craft | Yes | Yes, `data[].taskUnlock` | Yes, craft ID | Yes | Yes |
| quest completion reward | Yes | Owning task + `finishRewards` state | No child ID; owner-set reconciliation | Yes | Yes |
| quest-provided/start item | Yes for `startRewards.items` | Owning task + `startRewards` state | No child ID; owner-set reconciliation | Yes | Yes |
| quest objectives | Yes, 20 variants | Owning task | Task-scoped objective ID | Yes | Yes |

## Critical answers

1. **Can every desired mockup acquisition path be supported?** Normal/gated
   sales, normal/gated barters, normal/gated crafts, completion rewards, and
   explicit start-item grants are directly supported. A broader unspecified
   “quest-provided” mechanism outside reward-state fields is not proven.
2. **Which desired paths cannot currently be proven?** Arbitrary quest-associated
   inventory grants inferred from objectives, `questItems`, or wiki prose cannot
   be treated as acquisitions. No stable child identity for individual reward
   rows or money sales is supplied.
3. **Which endpoints did Phase 2 add?** `/regular/crafts`, `/regular/hideout`,
   and `/regular/hideout_en`. Existing `/regular/tasks` and `/regular/items`
   mapping now retains the additional already-fetched fields; no separate reward
   or objective endpoint is needed.
4. **Can completion rewards and start items be distinguished?** Yes, by
   `finishRewards.items` versus `startRewards.items`; `failureOutcome.items` is
   a third distinct state.
5. **Can quest-gated crafts link directly to tasks?** Yes, through the craft's
   `taskUnlock`. `.300 Blackout AP` -> Worst Job in the World is a current example.
6. **Can normal trader methods be represented without invented relations?**
   Yes. Parent item/output fields and null task links directly describe them.
7. **What changed in Redesign Phases 1 and 2?** Generalized persistence and sync
   now cover nullable task links, barter inputs/output counts,
   crafts/stations/recipes, reward-state item children, and objective
   preservation. Generalized public identity and count behavior remains Phase 3.
8. **What should remain metadata rather than graph nodes?** Scalar prices,
   limits/restock, station/trader levels, recipe/barter inputs unless the UI uses
   correctly typed acquisition requirement nodes, task objective details,
   `requiredQuestItems`, `gameEditions`, and existing additional gates. None are
   prerequisite quest edges.
9. **Are objectives stable enough for rigid persistence?** The type discriminator
   and task-scoped ID are usable, but 20 polymorphic shapes and type variation
   favor initial raw/polymorphic preservation with common indexed fields.
10. **Which current production assumption is now incorrect?** “Only quest-gated
    trader offers are relevant” is no longer valid for the broadened product.
    Existing graph semantics remain correct for quest prerequisites, but search,
    persistence, counts, and acquisition selection must eventually include
    non-quest trader methods, crafts, and task item grants.

## Redesign Phase 1 persistence decision

The implementation keeps `TraderOffers` for both sale/barter variants and adds
parallel typed `Crafts`, `TaskItemRewards`, and `TaskObjectives` tables. This
preserves the current offer IDs and avoids a null-heavy generic acquisition
table. `HideoutStations`, `TraderOfferCosts`, and `CraftInputs` hold the minimum
proven station and owned-cost facts.

The old money tuple is retained only as a non-unique lookup index. Ambiguous
money rows are representable and will be reconciled as an ownership set in the
next sync phase. Barter and craft IDs remain unique within game mode. Task item
rewards intentionally permit duplicate `(task, state, item)` rows and use full
owner-set replacement. Objectives use `(TaskId, ObjectiveId)` plus a JSONB
variant payload. The persistence model does not convert any ingredient, cost,
objective, station level, or additional requirement into a prerequisite edge.

Redesign Phase 1 establishes storage only. DTO ingestion, reconciliation, public
acquisition APIs, graph integration, and frontend use remain later phases.
