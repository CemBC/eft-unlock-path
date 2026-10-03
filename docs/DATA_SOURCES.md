# Tarkov Data Sources

## Item Browser normalization (2026-10-03)

The live `/regular/items` payload and the committed three-mode schema audit were
inspected before schema work. Browser statistics come only from the TarkovDev
item envelope and English locale dictionary, never the Wiki. Synchronization
normalizes the explicit v1 field set into `ItemBrowserStats`; raw snapshots remain
diagnostic evidence and are not parsed by public browser requests. Sync mapping
fingerprint version 9 forces one successful reconciliation per mode so existing
installations refresh source-backed medical subtypes and bounded structured
effect facts even when upstream source hashes are otherwise unchanged. The
existing fields also supply Food/Drink signed nutrition values and Backpack
capacity/dimensions; no new migration is required. See `ITEM_BROWSER_AUDIT.md`
for exact paths and counts.

## GP coin barter quantity audit (2026-09-24)

The structured GP coin item is `items.data.items[5d235b4d86f7742e017bc88a]`, referenced by `barters.data[].requiredItems[].item`. Current raw `/regular/barters` has `count: 69.79` for barter `6aacf0ba321213603307dac55` and `count: 155.1` for `6aacf0b8321213603307d96e8`; `/pve/barters` has `count: 2.65` for `6aacf0f1635db1d6a2023d5f6`. `/pvp-season/barters` also has `count: 155.1` for `6aacf1a796e11a5e0c0eb7246`. Integer examples include regular `25` and seasonal `99`. The reported `93.57` was absent from all three current barter snapshots, so it is a regression example, not a verified current upstream row.

No current `items.data.items[*].buyFromTrader` sale uses GP as `currencyItem` in any mode. The source barter DTO uses decimal `count`; mapping, PostgreSQL `numeric`, API projection, and React display previously preserved it without any price conversion. Costs for this GP item are now ceiled at import (`2.65` → `3`, `69.79` → `70`, `93.57` → `94`, `3.00` → `3`), including a future GP-denominated direct sale. Other item quantities and prices remain unchanged. The public acquisition queries also normalize older persisted GP rows immediately. Sync fingerprint version 7 forces each mode's next successful sync to reconcile its canonical rows; raw source snapshots retain the unmodified upstream counts.

## Current quest semantics audit

The 2026-09-22 [quest audit](QUEST_SEMANTICS_AUDIT.md) verifies Playing the Market
and Hunting Trip against live regular tasks. Both publish zero minimum level and
no explicit prerequisites/trader requirements. These are source gaps relative
to the reference screenshots, not permission to infer wiki requirements.
The new semantic presentation resolves objective item references from Items and
map/target names from `/regular/maps` + `/regular/maps_en` successful snapshots.
Unknown global variables retain null labels and `resolved: false`.
`fixtures/quest-semantics/` contains exact task records and the full source-shape
inventory. See its coverage matrix for prestige, craft-edition, cost-attribute,
non-item reward and objective-variant limitations. Wiki is not a source for the
normal TarkovDev-backed task/acquisition model. The separately classified manual
seasonal import described below is the only exception and never overwrites those
records.

## Manual seasonal Wiki source

The seasonal import accepts one page under
`https://escapefromtarkov.fandom.com/wiki/` and fetches its rendered quest HTML
through that host's MediaWiki `api.php`. Direct page fetches returned a Cloudflare
challenge during the 2026-10-02 capability check; the supported API returned the
same page content successfully, so no challenge bypass or browser impersonation
is used.

The backend follows only Previous, Next/Leads to/Required for, Other choices,
Success, and Failure links found in the related-quests infobox group. Ordinary
links are `Normal`; `Other choices` is `Choice`. Reciprocal choice annotations
are reconciled using the direction supplied by Previous/Leads to. Multiple
anchors in one Previous field, including those separated by `or`, are preserved
as separate incoming relations and are not interpreted as an AND requirement.
The crawler is sequential, limited to 100 quest
pages, validates every redirect against the exact HTTPS host/API path, caps each
response at 2 MiB, and applies finite request/total timeouts and conservative
transient retries. Imported records are labelled `WikiManual` and retain a
questline key derived from the canonical seed page, the canonical page ID/key
and URL, normalized extracted fields, import time, and normalized content hash.
Re-import is scoped to that questline identity, allowing a separately seeded
future season to remain stored. Full HTML is not returned to the browser or
retained in production.

The public Seasonal Questline endpoint reads only these normalized imported
records from PostgreSQL. It does not crawl, refresh, or otherwise contact the
Wiki during a public request. Public quest details retain their Wiki URL and
identify the source as `WikiManual`.

Preview warnings include unresolved traders, unclassified or malformed
related-quest fields, missing target pages, and ambiguous choice direction. A
valid traderless story chapter is retained; the warning is review metadata, not
an instruction to discard the page.

## Production source

Use the static JSON API:

`https://json.tarkov.dev`

The 2026-09-24 endpoint catalog advertises exact modes `regular`, `pve`, and
`pvp-season`. All required items/tasks/traders/barters/crafts/hideout/maps base
and English-locale endpoints returned HTTP 200 and compatible schemas for every
mode. The advertised `/pvp-season/info` and `_en` paths returned 404 and are not
used. Exact URLs, timestamps, hashes, counts, ID findings, and deltas are in
`MULTI_MODE_AUDIT.md` and `fixtures/multi-mode-audit/`.

Production code must not use the legacy `api.tarkov.dev/graphql` endpoint.

Current endpoint catalog:

`https://json.tarkov.dev/endpoints`

## Acquisition-redesign source spike

The 2026-09-21 Redesign Phase 0 capture expands the future product evidence
beyond the currently implemented quest-gated trader-offer scope. It proves
normal and quest-gated sales/barters, normal and quest-gated crafts, completion
rewards, start-item grants, and polymorphic task objectives. See
`ACQUISITION_DATA_SOURCES.md` and `fixtures/acquisition-redesign/` for exact
paths, current examples, identities, limitations, provenance, and hashes.

Redesign Phase 2 implements this evidence. Production synchronization now fetches
`/regular/crafts`, `/regular/hideout`, and `/regular/hideout_en`; reward and
objective data is projected from the existing `/regular/tasks` response.

## Required MVP datasets

For PvP MVP, use `regular`.

| Dataset | Base endpoint | Locale endpoint | Why |
|---|---|---|---|
| Tasks | `/regular/tasks` | `/regular/tasks_en` | prerequisite graph, min level, trader requirements, wiki metadata |
| Items | `/regular/items` | `/regular/items_en` | search target, direct-money offers, display metadata, item reference resolution |
| Traders | `/regular/traders` | `/regular/traders_en` | trader reference resolution and display |
| Item barters | `/regular/barters` | captured `translations: []`; no locale needed for retained fields | offered item, trader, loyalty level, task unlock, required items |
| Crafts | `/regular/crafts` | captured `translations: []` | product, inputs, station, level, duration, optional task unlock |
| Hideout stations | `/regular/hideout` | `/regular/hideout_en` | station identity and localized craft display name |

## Weapon presets / assembled builds

The 2026-09-23 regular-mode audit confirms that assembled weapon presets are
distinct item records in the existing items dataset; no additional endpoint is
required. The authoritative direction is:

```text
items.data.items[presetId].types[] = "preset"
items.data.items[presetId].properties.propertiesType = "ItemPropertiesPreset"
items.data.items[presetId].properties.baseItem -> items.data.items[baseWeaponId]
items.data.items[presetId].containsItems[*].item includes baseWeaponId
```

The base weapon's `properties.presets[]` is not complete for every current
preset and is therefore advisory only. Production mapping uses the preset's
scalar `properties.baseItem`, requires the referenced base item to have the
`gun` type, and verifies that `containsItems[]` includes the base. Trader sales
remain at `items.data.items[presetId].buyFromTrader[*]`; barters remain at
`barters.data[*].offeredItem.item`. No name, caliber, manufacturer, image, or
Wiki matching participates in the relationship.

`fixtures/weapon-presets/` preserves the NL545 DI base and both related presets,
plus normal and quest-gated preset barter examples, source hashes, and a
reproducible offline reducer.

## Localization model

`json.tarkov.dev` static endpoints use an envelope with translation paths.
Entity display fields may initially contain localization keys.

The backend must:

1. fetch the base envelope,
2. fetch English locale data,
3. apply the translation mappings,
4. only then map display strings into our DB.

Never assume a string that looks like `<id> name` is a real user-facing name.

## Entity references

Static JSON references are generally IDs rather than nested GraphQL objects.

Our adapter resolves IDs into normalized relational entities.

Confirmed mapping from the Phase 0 capture (2026-09-20 Europe/Istanbul):

```text
items.data.items[itemId].buyFromTrader[*].taskUnlock -> tasks.data.tasks[taskId]
barters.data[*].offeredItem.item -> items.data.items[itemId]
barters.data[*].taskUnlock -> tasks.data.tasks[taskId]
barters.data[*].trader -> traders.data[traderId]
tasks.data.tasks[taskId].taskRequirements[*].task -> tasks.data.tasks[requiredTaskId]
```

Here `items`, `barters`, `tasks`, and `traders` label separate endpoint envelopes.
Use the captured fixtures for exact nesting. In particular, `rewardItems` is not
the barter field, and money offers are not rows in the captured barter dataset.

## Domain interpretation

The product cares about trader-offer unlocks:

```text
Item <- reward of TraderOffer
TraderOffer.taskUnlock -> Task
Task.taskRequirements -> prerequisite Tasks
```

The following is not equivalent:

```text
Task reward -> Item
```

Quest rewards may be useful metadata later but are not the primary unlock relation.

## Task requirement data

Preserve at least:

- prerequisite task ID,
- required task status(es), if present,
- player level gate (`minPlayerLevel`),
- trader requirements.

Trader requirement entries may represent:

- loyalty level,
- reputation.

Preserve the source comparator such as:

- `>=`
- `<=`
- `>`
- `<`
- `=`

Do not infer requirement type from numeric ranges.

## Upstream corrections

`json.tarkov.dev` is community-maintained.
TarkovTracker maintains an optional correction overlay:

`https://github.com/tarkovtracker-org/tarkov-data-overlay`

MVP recommendation:

- do not integrate overlay before the basic pipeline works,
- keep adapter architecture compatible with a future overlay step,
- document any observed upstream error.

## Sync frequency

Recommended MVP:

- scheduled sync every 24 hours,
- manual sync after a known EFT patch/update.

Static quest/unlock data does not require minute-level refresh.

## Phase 0 fixture requirement

Before DTO implementation, capture real samples in `fixtures/`.

At minimum include:

- task with prerequisite,
- task with trader requirement,
- quest-gated money offer,
- quest-gated item barter,
- representative item,
- representative trader.

The fixture capture task is intentionally first because upstream shape is an external contract and must not be guessed.

## Phase 0 verified payloads

Captured on 2026-09-20 in Europe/Istanbul (2026-09-19 22:16:54–22:17:00 UTC).
`fixtures/capture-manifest.json` records the exact URL, UTC capture time, full
source SHA-256, and reduced fixture SHA-256 for each of the seven responses.
This is one capture, not evidence that fields or IDs remain stable across updates.

### Envelopes and localization

| Endpoint | Actual entity location | Translation shape |
|---|---|---|
| `/regular/tasks` | `data.tasks`, object keyed by task ID | top-level `translations`, array of JSONPath strings |
| `/regular/items` | `data.items`, object keyed by item ID | top-level `translations`, array of JSONPath strings |
| `/regular/traders` | `data`, object keyed by trader ID (no `data.traders`) | top-level `translations`, array of JSONPath strings |
| `/regular/barters` | `data`, array of offer objects | top-level `translations: []` |
| the three `_en` endpoints | `data`, dictionary of localization key to English string | no entity collection; no top-level `translations` |

For example, tasks use `$.data.tasks.*.name`, items use
`$.data.items.*.name` / `.shortName` / `.description`, and traders use
`$.data.*.name` / `.description`. Read the string at each path as a key into the
matching English dictionary; the `_en` response is not a localized copy of the
base entity envelope. Keys are case-sensitive: task names use `<id> name`, item
names use `<id> Name`, and trader names use `<id> Nickname`.

The full item locale contains both `Front_plate` and `front_plate`; both are
preserved in the reduced locale as a parser regression example. Windows
PowerShell's default `ConvertFrom-Json` rejects those keys; capture/reduction used
a case-sensitive .NET dictionary parser. Do not lowercase localization keys.

The full task `data` also has `questItems`, `achievements`, and `prestige`.
The full item `data` also has `itemCategories`, `handbookCategories`, `fleaMarket`,
`armorMaterials`, `playerLevels`, `mastering`, `skills`, `specialItems`, and
`settings`. These unrelated collections are omitted from the reduced fixtures.

### Direct-money offers

`data.items[itemId].buyFromTrader[]` contains:

```text
trader          string trader ID
price           numeric amount in the offer currency
priceRUB        numeric rouble equivalent (not the original cost)
currency        string, e.g. RUB or USD
currencyItem    string item ID for the currency
minTraderLevel  numeric loyalty-level gate
taskUnlock     string task ID or null
restockAmount  numeric
buyLimit       numeric
```

The parent item identifies the item being sold. There is no money-offer `id`,
`offeredItem`, `rewardItems`, or explicit output-count field in these entries.
Across the full capture, 2,673 money-sale entries have no `id`; 101 have a non-null
`taskUnlock`. Do not fabricate a source ID or source quantity.

### Item barter offers

`data[]` entries contain `id`, `trader`, `taskUnlock`, `minTraderLevel`,
`restockAmount`, `buyLimit`, `offeredItem`, and `requiredItems`.
`offeredItem` is a single object with `item` (string ID), `count` (number), and
`attributes` (object). `requiredItems[]` contains the same item/count/attributes
shape. Preserve counts as numeric values: the retained ungated Ref offer costs
157.68 GP coins. Empty `attributes` objects remain objects, not arrays or nulls.

The full capture has 855 barter entries, 66 quest-gated. No quest-gated barter
entry uses the captured RUB/USD/EUR currency item IDs as a required item.
Direct-money fixtures therefore come from `/regular/items`, not `/regular/barters`.

### Concrete Item -> TraderOffer -> taskUnlock -> Task examples

The Ammunition case (`5aafbde786f774389d0cbc0f`) has two quest-gated options:

- Money: its `buyFromTrader[0]` is Mechanic LL2, costs 203190 RUB, and references
  task `5ac345dc86f774288030817f` (Playing the Market).
- Barter: offer `6aacf114321213603308074b5` has that item in `offeredItem.item`,
  is Mechanic LL1, and references task `60e71d6d7fcf9c556f325055` (The Courier).
  Its costs are two `60391a8b3364dc22b04d0ce5` and two `5d6fc78386f77449d825f9dc`.

Both task IDs resolve in `data.tasks`. A third, ungated Ref barter for the same
item has `taskUnlock: null` and must not count as a quest-gated unlock option.
The Magpul MOE Carbine rubber buttpad (`58d2912286f7744e27117493`) also has two
quest-gated money offers, from Skier and Peacekeeper, with different unlock tasks.

### Prerequisites and trader requirements

Tasks expose `id`, `name`, `trader` (ID), `wikiLink`, `minPlayerLevel`,
`taskRequirements[]`, `traderRequirements[]`, `factionName`, and other fields.
The source spelling is `wikiLink`, not the public API's `wikiUrl`; item imagery
uses `iconLink`, while trader imagery uses `imageLink`.

Each prerequisite entry has `task` (ID) and `status` (array of strings); some
also have `notes`. There is no source `requiredStatuses` field: that is our
persistence/public mapping of source `status`. The full capture contains
`complete`, `active`, and `failed`, including multi-valued status arrays.
No grouping field or duplicate `(task, requiredTask)` pair was observed. Do not
invent AND/OR grouping. All prerequisite and offer-unlock task IDs resolved in
the captured task collection.

Health Care Privacy - Part 2 (`5a68663e86f774501078f78a`) has `minPlayerLevel: 5`
and requires task `5a68661a86f774500f48afb0` with `status: ["complete"]`.
Its trader requirement is:

```json
{
  "id": "6a6fd07faf1ea46db4d5ee1c",
  "requirementType": "level",
  "compareMethod": ">=",
  "value": 2,
  "trader": "54cb57776803fa99248b456e"
}
```

Is This a Reference? (`66d9cbb67b491f9d5304f6e6`) has `minPlayerLevel: 25`
and a `reputation >= 1` condition for Fence. Compensation for Damage - Trust
(`61e6e5e0f5b9633f6719ed95`) demonstrates `reputation < -1`.
Observed comparator/type combinations include level `>=` and reputation `>=`,
`<`, `<=`. Preserve the explicit type and comparator; magnitude does not identify
the requirement type. A captured `minPlayerLevel` of zero must not be rewritten
to one or guessed from trader loyalty level.

Trader records separately contain `levels[]` with `level`, `requiredPlayerLevel`,
`requiredReputation`, `requiredCommerce`, and additional fields. These are trader
tier requirements, distinct from a task's `traderRequirements[]` and an offer's
`minTraderLevel`.

### Proven discrepancies and remaining decisions before implementation

- Phase 0 found that money entries supply no upstream offer ID. Phase 0.5 updates
  `DATABASE.md` to `SourceType` plus nullable `ExternalOfferId`. A stable
  application reconciliation policy is now selected in Phase 1.5 below;
  barter ID stability across syncs remains unverified but is not required.
- The unified domain `TraderOffer` remains useful, but it needs two source
  mappings. Money output quantity is not explicit. Phase 0.5 removes the need for
  a normalized reward count: the MVP uses a singular `OfferedItemId` and does not
  need output quantity or a `TraderOfferRewards` table.
- A prerequisite is not always a quest that must be completed: retained examples
  include Chemical - Part 3 (`complete` or `active`) and Loyalty Buyout (`failed`).
  Product wording must not imply all graph edges mean completion.
- Tasks also expose `otherRequirements[]`. The full capture has 12 `dialogue`
  entries and 164 `globalVariable` entries. Retained examples preserve their
  real fields (`traders[]`, or `variableId`/`compareMethod`/`value`). Both captured
  Ammunition case unlock tasks have global-variable gates and empty
  `taskRequirements`. A prerequisite DAG alone is therefore not a complete
  availability model for these tasks. These seven endpoints do not establish
  which quests, if any, satisfy each global-variable condition. No synthetic
  prerequisite edges were added. Phase 1.5 selects separate persistence and
  disclosure of these gates; their underlying meanings remain unresolved.
- No grouping evidence was found. The no-`GroupKey` MVP decision remains supported
  by this capture. A single capture does not establish future shapes, barter ID
  stability, or all nullability/error cases.

Only fixtures and this source documentation were changed for Phase 0; the
production schema, API, graph behavior, and UI have not been implemented or
silently revised to accommodate these findings.

## Phase 0.5: additional task availability gates

Fresh `/regular/tasks`, `/regular/tasks_en`, and `/endpoints` captures are under
`fixtures/phase-0.5/`. Their manifest records source URLs, timestamps, hashes, and
pinned research revisions. No community overlay was applied to these fixtures.

### Exact public shape and coverage

The terms `globalVariableRequirements` and `dialogueRequirements` describe the
investigation topic, **not actual fields** in the captured task JSON. Across all
515 tasks, neither field exists. Both kinds are entries of
`data.tasks[taskId].otherRequirements[]`: 164 `globalVariable` entries referencing
27 distinct variable IDs, and 12 `dialogue` entries. The current global-variable
entries all use `>=`; that observation is not a license to discard the comparator.

Playing the Market (`5ac345dc86f774288030817f`) contains:

```json
{
  "id": "6a3cf4f0a9f9fe8ad8d54dea",
  "type": "globalVariable",
  "variableId": "6a3c0fefbea2d2ad581c090b",
  "compareMethod": ">=",
  "value": 5
}
```

First in Line (`657315ddab5a49b71f098853`) contains:

```json
{
  "id": "68dfd6d220b777b168d7ef72",
  "type": "dialogue",
  "traders": ["54cb57776803fa99248b456e"]
}
```

`id` is the condition ID, not a prerequisite task ID. `variableId` is the numeric
condition target; `traders[]` contains trader IDs. No global-variable target or
condition ID, and no dialogue condition ID, equals a task ID in this capture.
That rules out a direct ID join in this dataset; it does not prove that quest
events can never influence the underlying state.

### Confirmed publisher transformation

The publisher's
[loadStartConditions implementation](https://github.com/the-hideout/tarkov-data-manager/blob/f47562028ea0c82a32185598d5af3d7f69e6ce17/src/tarkov-data-manager/jobs/update-quests.mjs#L1959)
reads `AvailableForStart` and also merges `AutoStart` conditions. It distinguishes
explicit `Quest` conditions, which become `taskRequirements`, from
`GlobalVariableValue` conditions. For the latter it preserves the target as
`variableId`, the comparison operator and threshold, unless a recognized mapping
exists. Therefore these are start/availability conditions, not merely objective
descriptions or quest rewards.

The same source's `getGlobalVariableObjective` / `getGlobalVariableTraderDialogue`
functions consult a
[maintained variable catalog](https://github.com/the-hideout/tarkov-data-manager/blob/f47562028ea0c82a32185598d5af3d7f69e6ce17/src/tarkov-data-manager/data/global_variables.json).
A recognized trader-associated variable becomes `type: "dialogue"` with the
associated trader IDs. The public dialogue entry retains the condition ID but
does **not** retain the original variable target, comparator or threshold. It
does not expose a dialogue-node ID, conversation text, required response, or
prerequisite quest. The catalog has no mapping for either Ammunition case target
variable. Its `tasks` section does not provide usable quest mappings at this
revision. A trader association alone cannot reconstruct the omitted condition.

### Meaning and limits of community evidence

`globalVariable` is a numeric-state predicate, not a task pointer or an ordinal
in a quest chain. The community
[availability model](https://github.com/tarkovtracker-org/tarkov-data-overlay/blob/3ac16c5c12a2cbec5dd5ac0ad5da6b1a5265107e/docs/TASK_AVAILABILITY.md)
and its
[evaluator](https://github.com/tarkovtracker-org/tarkov-data-overlay/blob/3ac16c5c12a2cbec5dd5ac0ad5da6b1a5265107e/src/lib/task-unlocks.ts)
treat numeric values and completed dialogue conditions as account-state inputs.
Missing state stays unknown. Having a trader unlocked or completing some quest
is not proof that its dialogue condition has been met.

The community's
[mechanics research](https://github.com/tarkovtracker-org/tarkov-data-overlay/blob/3ac16c5c12a2cbec5dd5ac0ad5da6b1a5265107e/docs/GLOBAL_VARIABLE_MECHANICS.md)
distinguishes scalar variables from group counters and reports that dialogue
actions and some quest rewards can write variables. It associates the two
Ammunition case targets with Mechanic tier pools. However, its contributor
interpretation relies partly on a PVE client/profile reference, has unresolved
counter mismatches, and is explicitly not a verified task-to-counter mapping.
This investigation did not obtain that client/profile reference or validate the
interpretation for regular mode. Do not present "complete any five Mechanic LL2
quests" or "complete any three Mechanic LL1 quests" as confirmed rules.

The overlay's
[mapping contract](https://github.com/tarkovtracker-org/tarkov-data-overlay/blob/3ac16c5c12a2cbec5dd5ac0ad5da6b1a5265107e/docs/GLOBAL_VARIABLES.md)
requires complete, verified, mode/revision-specific contributors before deriving
values from quest completions; its
[progression-counter registry](https://github.com/tarkovtracker-org/tarkov-data-overlay/blob/3ac16c5c12a2cbec5dd5ac0ad5da6b1a5265107e/src/additions/progressionCounters.json5)
is empty at the inspected revision. Sharing a variable ID shows that tasks read
the same target, not that those tasks write it or depend on one another.

### Real examples retained

| Task | Published additional gate | Explicit task prerequisites |
|---|---|---|
| Playing the Market | `6a3c0fefbea2d2ad581c090b >= 5` | none |
| The Courier | `6a3171c927ca9591bf4db1c4 >= 3` | none |
| Ill-Wisher | `6a3c0fefbea2d2ad581c090b >= 1` | none |
| Scout | `6a3c0fefbea2d2ad581c090b >= 3` | none |
| First in Line | dialogue with Therapist | none |
| Saving the Mole | dialogue with Mechanic | none |
| Introduction | dialogue with Mechanic | none |

The two Ammunition case tasks retain their Phase 0 target IDs and gates in the
fresh capture. The four global examples demonstrate thresholds on shared state,
not a proven Ill-Wisher -> Scout -> Playing the Market chain. The three dialogue
examples have distinct condition IDs even when the trader is the same.

### Graph implication and recommended MVP handling

Ignoring these entries would materially misrepresent the completeness of an
unlock path. The explicit quest edges may still be correct, but a node with an
empty `taskRequirements` array is not necessarily available without other work.
In particular, both Ammunition case paths would otherwise look like ungated root
quests. Numeric state can reflect progression indirectly, and dialogue can be
part of that progression, but neither payload supplies a verified predecessor
task or accepted quest state to add as an edge.

Recommendation (not an implemented API or database schema):

- Build quest edges only from explicit, verified task relations. Never cast a
  variable ID or dialogue condition ID to a task ID, or infer contributor tasks
  from shared trader, threshold, tier, or variable ID.
- Preserve and disclose additional gates for the target and every ancestor.
  Show a dialogue requirement with the named trader and note that the exact
  interaction is not supplied. Show unresolved numeric gates as additional
  progression requirements; keep the raw ID/comparator/value for diagnostics,
  without inventing a user-facing counter definition.
- Mark an affected path as a partial quest-prerequisite view with additional
  requirements. Do not claim "no prerequisites", "complete path", or current
  player availability. This does not require accounts or progress tracking.
- Phase 1.5 finalizes typed relational persistence in DATABASE.md. API/UI
  implementation must disclose these gates separately. Contributor sets, dialogue
  choices, reset behavior, and player state remain unknown; preserving facts
  does not require resolving those meanings.

The captured endpoint catalog advertises no variable-group, variable-writer,
dialogue-tree, or per-player state dataset. No complete task-ID mapping was
established for these examples from the inspected public data and sources.

## Phase 1.5: offer identity analysis and persistence decision

Analysis uses all checked-in Phase 0 and Phase 0.5 JSON fixtures. Only
fixtures/items-base.json contains money-sale rows: seven items, four money-sale
entries total, three with non-null taskUnlock. Phase 0.5 adds requirement and
endpoint evidence, not another offer capture. Grouping the three gated rows by
(GameMode, parent item ID, trader, minTraderLevel, taskUnlock, currencyItem)
produces **three distinct keys and zero collision groups / duplicate rows**.

All rows have GameMode regular:

| Offered item ID | Trader ID | LL | Unlock task ID | Currency item ID |
|---|---|---|---|---|
| 58d2912286f7744e27117493 | 58330581ace78e27b8b10cee | 4 | 60e71c11d54b755a3b53eb65 | 5449016a4bdc2d6f028b456f |
| 58d2912286f7744e27117493 | 5935c25fb3acc3127c3d8cd9 | 4 | 5b477f7686f7744d1b23c4d2 | 5696686a4bdc2da3298b456a |
| 5aafbde786f774389d0cbc0f | 5a7c2eca46aef81a7ca2145d | 2 | 5ac345dc86f774288030817f | 5449016a4bdc2d6f028b456f |

Reproduce by iterating data.items entries, retaining buyFromTrader entries with
non-null taskUnlock, constructing the ordered tuple above using the parent item
ID, and reporting tuple groups with count > 1. Use IDs, not localized names;
exclude price, priceRUB, buyLimit, restockAmount, and array index.

**Coverage limit:** the previously reported 2,673 total / 101 quest-gated money
rows describe the original full capture, which is not checked in. Its manifest
hash alone cannot establish key uniqueness. This pass does not claim to have
retested those 101 rows, nor prove stability across time. The retained fixtures
support the key as an MVP unlock-option identity, not a universal upstream key.

Decision: upsert money options by this tuple, coalescing future same-key rows
into one unlock choice. Keep a common buyLimit or null on disagreement and log
duplicates. Preserve raw rows in snapshots. Upsert barters by mode plus source
id. Reconcile removals only against a complete validated snapshot transactionally.
No mutable commerce value is part of identity. DATABASE.md specifies constraints
and stale-selection behavior. No additional full capture is needed to make this
product decision because collision handling is explicit, but full-data grouping
and duplicate diagnostics are required during future sync validation.

Phase 1.5 also selects TaskGlobalVariableRequirements (condition ID, task FK,
opaque variable ID, comparator, numeric value), TaskDialogueRequirements
(condition ID, task FK), and its FK-backed trader join. Conditions are scoped to
their task/type. No variable catalog, inferred quest edges, or player state is
introduced. Existing API examples omit these gates; extend the contract before
API/UI implementation. This is not a Phase 2 persistence blocker.

## Phase 3 implementation boundary

`Infrastructure/Upstream/TarkovJsonClient` is the sole HTTP integration boundary.
Its ten typed methods fetch only regular-mode base data and English locales.
It is registered with `AddHttpClient`; no startup task or public endpoint invokes
it. `TarkovJson` configuration supplies the base URL, a 15-second total timeout,
two retries, a 250 ms retry delay, and a 64 MiB response limit by default.
The timeout covers attempts, delays, and body reads. Transport/read failures,
HTTP 408, 429 and 5xx are retried within that deadline. Other HTTP errors, invalid
JSON, and oversized responses are not retried. Caller cancellation propagates;
timeout and HTTP/transport failures expose endpoint and failure metadata without
including response bodies. Retry attempts use structured logs.

`SourceJson` parses case-sensitive camel-case fields and dictionary keys. It
rejects duplicate JSON properties, wrong types, missing required members, and
invalid/null required data with `SourcePayloadException`. Unused upstream
fields are ignored. DTOs project the captured acquisition fields: trader sale
commerce facts, barter outputs/costs, crafts/inputs/stations, task reward items,
and raw objective objects. Source null `taskUnlock` means an ungated sale or
barter. Non-quest crafts are proven to omit `taskUnlock`, so omission and null
both map to no craft task gate; a non-null value must resolve.

Localization uses the exact captured paths for task/trader/station names and item
names/short names. These paths must appear with the same case in `translations`.
Unrelated translation paths are ignored. A non-empty English dictionary value
replaces the source string using ordinal, case-sensitive lookup. If the key is
missing, null, or empty, the original source string is retained verbatim and a
`MissingTranslation` warning identifies its location. This fallback can retain
an unresolved localization key; it is not represented as verified English.
An absent required name or missing required translation path is an error.

`ImportMapper` is pure and returns `ImportResult`: typed external-ID records
plus diagnostics (severity, code, location, message). Any error returns no import
data, preventing accidental use of a partial candidate. Errors include malformed
requirements, unknown additional requirement types, mismatched dictionary/entity
IDs, unresolved references, conflicting condition/barter IDs, and mixed or
unsupported mode provenance. Mode comes from the fetched endpoint wrapper, not
an invented payload property. All ten wrappers must be `regular`, and all
operational references must resolve within their supplied regular collections.
The payloads cannot independently prove their game mode.

Global-variable conditions preserve opaque IDs, comparators, and decimal values.
Dialogue conditions remain even with no traders; duplicate trader occurrences
produce one join reference. Identical additional conditions may collapse;
conflicting facts for the same task/type/condition ID invalidate the candidate.
Only `taskRequirements` produces prerequisite records. Repeated prerequisite
pairs are diagnosed as errors without inventing grouping or merging statuses.

Money offers expose the six-field lookup tuple using external IDs. Duplicate
tuples generate warnings and retain every projected row and commerce value. The
Redesign Phase 2 writer replaces the complete mode-owned money set rather than
coalescing rows or manufacturing identity. Barter and craft IDs are stable keys;
their child sets are owned replacements. Exact duplicate public reward objects
collapse within their task/state; nonempty attributes fail until modeled. Reward
state remains distinct. Objective JSON is recursively property-sorted while retaining array order
and scalar JSON types. The item source's ordered `types[]` field is captured; its
first value is persisted as the item's compact browse category. The API exposes
that source value and the frontend only humanizes its label. Empty or omitted
`types` remains an uncategorized item rather than receiving an invented category.

Mapper success establishes shapes and reference consistency, not replacement
completeness. SyncService applies configured floors, raw snapshot retention,
hashing, transactional reconciliation, and last-known-good behavior. Reduced
fixtures remain offline tests and must never be production replacement datasets.

## References

- https://json.tarkov.dev/endpoints
- https://github.com/tarkovtracker-org/TarkovTracker/blob/main/docs/SYSTEMS.md
- https://github.com/tarkovtracker-org/TarkovTracker/blob/main/docs/API.md
- https://github.com/tarkovtracker-org/tarkov-data-overlay/blob/main/docs/INTEGRATION.md
