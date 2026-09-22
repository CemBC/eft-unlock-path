# Quest requirements and objective semantics audit

## 2026-09-23 acquisition integrity follow-up

The current `/regular/tasks` record for Needle in a Haystack
(`67a0964e972c11a3f507731b`) explicitly contains the following
`finishRewards.items` entry:

```json
{"item":"5aafbde786f774389d0cbc0f","count":1,"attributes":{}}
```

The public reward object has no edition, mode, branch, condition, side, prestige,
or hidden flag. The task is published for faction `Any`; its other requirement
and failure collections are empty. The Ammunition case relationship is therefore
a direct structured-source fact even when a community reference disagrees.

Thirsty - Secrets (`665eeca92f7aedcc900b0437`) publishes that same three-field
shape twice for 2A2 (`66507eabf5ddb0818b085b68`), both with count 6 and empty
attributes. Across all 982 current start/finish item reward objects, the only
public fields are item, count, and attributes, and every attributes object is
empty. There is no remaining public qualifier that distinguishes the two rows.
The mapper now collapses only exact duplicates within an owning task/state and
reports `DuplicateTaskItemReward`; nonempty attributes fail rather than losing
future semantics.

Sync fingerprint version 4 forces existing installations to reconcile these
mapping changes even when the twelve upstream document hashes are unchanged.

The two Medstation 2A2 crafts are not duplicates. Craft
`66509e8c9398c9c9e10a31bb` is restricted to `edge_of_darkness` and
`eod_tue_edition`; `6671d4fef3bee343f5000703` has an empty `gameEditions`
array. All other retained recipe facts match. Both external IDs remain separate,
and the edition lists are persisted and returned by the API.

Thirsty - Hounds (`665eeacf5d86b6c8aa03c79b`) publishes an empty
`taskRequirements` array, three trader-level requirements, empty
`otherRequirements` and `failConditions`, and no nested reference to The
Delicious Sausage (`63a88045abf76d719f42d715`). The Delicious Sausage likewise
contains no reference to Thirsty - Hounds; its only additional start gate is an
opaque global-variable condition. No prerequisite edge can be supported from
the structured source. The Hounds target IDs `assaultGroup`, `Savage`, and
`Marksman` occur in neither `/regular/maps` nor `/regular/maps_en`, and the
published endpoint catalog exposes no other mob dictionary, so they remain
unresolved.

Captured 2026-09-22 from live `json.tarkov.dev/regular` data. Exact task records,
reduced map/target dictionaries, relevant items, English dictionaries, per-file
hashes, timestamps, and a machine-readable inventory are under
`fixtures/quest-semantics/`. The reduction script operates offline. No wiki
content, inferred quest edges, or quest-specific overrides were used.

## Primary findings

| Case | Published source | Result |
|---|---|---|
| Playing the Market (`5ac345dc86f774288030817f`) | `minPlayerLevel: 0`, `taskRequirements: []`, `traderRequirements: []` | Import preserves those facts. Generalized API exposes level as null; no invented quest/trader requirement. Mechanic LL2 remains sale metadata. |
| Its additional condition | `otherRequirements[].type = globalVariable`, variable `6a3c0fefbea2d2ad581c090b`, `>= 5` | New requirement presentation has `resolved: false`, `label: null`; original condition fields remain exact. |
| Its objectives | Two `plantItem` records, count 1, `items: [590c2e1186f77425357b6124]`, maps/zones | Item resolves to **Toolset**. Map dictionaries resolve Factory variants. Zone identifiers stay identifiers; geometry stays raw. |
| Hunting Trip (`5d25e4ca86f77409dd5cdf2c`) | `minPlayerLevel: 0`, `taskRequirements: []`, `traderRequirements: []` | No structured level 33 or Woods Keeper prerequisite in this snapshot. Do not fabricate either. |
| Its additional condition | Variable `6a43a16dde81644a7951f31b`, `>= 1` | Unresolved metadata, no guessed English comparison prose. |
| Its objective | `shoot`, count 20, `shotType: kill`, `distance: {compareMethod: >=, value: 40}`, empty bodyParts | Preserve these current facts. Do not replace them with a single Shturman/headshot/M700-only objective from a reference screenshot. |
| Its references | Multiple `targetNames`, `usingWeapon`, nested `usingWeaponMods`, Woods map | Resolve each source ID independently. `bossKojaniy` resolves to Shturman through `maps.data.mobs` + `maps_en`; other alternatives remain present. Nested mod groups remain nested without inventing AND/OR meaning. |
| Its start items | `startRewards.items`: two preset items (1 each), FMJ (`5fc275cf85fd526b824a571a`) count 30 | All three belong to the owning quest. API exposes them from TaskItemRewards, independently of the chosen acquisition method. |

The source objective `description` often contains the objective ID. It is not
used as a human label. Neither opaque variable has an English dictionary entry
in the inspected task/item/map locales. `/endpoints` publishes no general
global-variable semantic dictionary. Existing source research also documents
why dialogue association does not establish the exact action required.

## Layer trace and fixes

- **Import:** taskRequirements, traderRequirements, otherRequirements,
  startRewards.items, finishRewards.items, and full objective JSON already map
  through ImportMapper and transactional reconciliation. The two example tasks
  do not lose requirements during this process. Source zero stays zero in storage.
- **Query:** existing reward joins already query all owning-task start/finish
  rows. Missing arrays in a running response cannot be explained by the checked-in
  DTO/query, which always emits arrays. A stale running build is a possibility,
  not a verified diagnosis: local port 5099 was unavailable during this audit.
  The disposable PostgreSQL regression tests the complete sync-to-query path.
- **Actual reference gap:** prior objective item lookup covered only `items` and
  `questItem`. It now also finds weapons, nested mods, equipment, marker/build/use
  item references and key IDs. Unresolved IDs remain explicitly unresolved.
- **Presentation gap:** raw objectives and raw numeric gates were the only
  semantic contract. Quest nodes now include `requirements`; objectives include
  `presentation`. Unknown variable/dialogue meanings have null labels. Generalized
  task summaries and quest nodes normalize non-positive levels to null.
- **Dictionary gap:** sync now captures `/regular/maps` and `/regular/maps_en`.
  Minimal typed DTOs validate names/IDs; the original envelopes participate in the
  existing snapshot transaction. A bounded SQL JSONB projection returns only
  requested map/mob names from the latest committed snapshots. No upstream public
  request and no schema migration are needed. Older databases without these
  snapshots return unresolved references until a successful new sync.

Sync fingerprint version 3 forces one re-import even if other source hashes are
unchanged. Failed dictionary capture/validation leaves the last successful data
and dictionaries intact. Existing ownership-set replacement, rollback, stale-row
removal, and explicit prerequisite DAG logic are unchanged.

## Objective presentation rules

Safe action labels cover plant/find/give items, visit, extract, shoot, mark,
build/use/sell items, skill and experience. They are headings, not claims to
describe every condition. `isPartial` indicates unresolved references, unhandled
fields or secondary constraints. Consumers must not drop secondary constraints
or assume an action label is a complete walkthrough.

Typed fields include count, optional, foundInRaid, shotType, distance comparator
and numeric value, bodyParts, items/maps/targets/weapons, weaponModGroups,
wearingGroups, notWearing and zoneIds. References contain `sourceId`, nullable
`name`, `resolved` and nullable item summary. Unknown IDs never receive guessed
names. Preserved secondary constraints retain JSON types (health effects, time,
durability, exit restrictions and less-common objective-specific data).
`rawPayload` remains intact for details/debug use.

Missing/null scalar fields are null in normalized values; `sourceFields` plus
rawPayload distinguish absent from explicit null. Empty arrays remain arrays,
numeric zero stays zero, false stays false. Nine taskStatus objectives have
`count: null`; this exact variant is accepted. Malformed known count/boolean/
reference-array/comparison fields fail import, rather than being silently coerced.

A subsequent live `/regular/tasks` capture exposed 18 shoot objectives whose
`notWearing` entries are item objects with `id` and `name`, and whose `wearing`
groups contain the same item objects (some also include `shortName`). The earlier
single-variant fixture set did not contain these objectives. Import accepts these
observed shapes, validates their fields, and resolves their item IDs while
retaining the original objective JSON. Invalid equipment objects still fail import.

## Coverage matrix

Counts describe this capture, not permanent source limits. Raw-only below means
preserved in objective JSONB or full source snapshots, not normalized operational
support. All 20 objective variants have a captured example and import regression.

| Source concept | Observed source shapes | DTO support | Persistence support | Query/API support | Human-readable normalization | Status |
|---|---|---|---|---|---|---|
| Quest prerequisites | 238 pairs; statuses complete 224, active 22, failed 6; max 6 per task | task/status arrays; notes ignored | TaskPrerequisite + text[] | DAG and named prerequisite summaries | Names + exact statuses; no grouping invented | Fully supported for published task/status relations |
| Prerequisite notes/grouping | One notes field; no explicit group field | Notes omitted | Snapshot only | Notes absent | No alternative-group interpretation | Partially supported |
| Player level | minPlayerLevel including 0 | nullable integer | Original value | Generalized API positive value or null | No Level 0 or wiki substitution | Fully supported |
| Trader requirements | 112 level, 12 reputation; max 8 per task | Explicit trader/type/comparator/value | Relational, all rows | Separate requirements | Known comparator labels, source retained | Fully supported |
| Global gates | 164 globalVariable conditions | Strict typed fields | Relational | Resolved=false + null label + raw predicate | Meanings unavailable | Unresolved |
| Dialogue gates | 12 dialogue conditions | Condition ID + traders | Relational + joins | Separate unresolved gates/trader names | Exact action unavailable | Unresolved |
| plantItem/findItem/giveItem | 126/138/304; counts, item IDs, optional/FIR, durability, zones | Raw variants + strict known-field validation | Task-scoped JSONB | Typed presentation + item resolution | Safe action and named refs; constraints remain separate | Partially supported |
| shoot | 196; target/weapon arrays, nested mods/equipment, distance, health/time | Raw + known-field validation | JSONB | Typed refs, groups, comparison, scalar fields | Map/boss/item names; health/time constraints secondary | Partially supported |
| visit/extract | 209/86; maps/zones/exit status/health | Raw + validation | JSONB | Maps/zone IDs + typed common fields; exit/health secondary | Safe action; no guessed zone/exit prose | Partially supported |
| findQuestItem/giveQuestItem/plantQuestItem | 110/99/13 | Raw questItem references | JSONB + source questItems snapshot | IDs retained; resolve only if in Items | Separate questItems dictionary not yet projected | Partially supported |
| mark/buildWeapon/useItem/sellItem | 83/30/9/5 | Raw | JSONB | Common fields; referencedItems includes marker/build/use IDs | Action labels; build attributes/keys/variant logic secondary | Partially supported |
| experience/skill | 2/6 | Raw | JSONB | Common fields + constraints | Safe heading; no inferred completion | Partially supported |
| taskStatus/traderLevel/traderStanding | 9/10/1 | Raw | JSONB | Constraints; not prerequisite edges | No synthesized requirement prose | Raw-only |
| objective globalVariable/dialogue | 4/1 | Raw | JSONB | Constraints; separate from availability gates | Opaque semantics remain null-label | Unresolved |
| Map/target names | 17 maps, 42 mobs, English dictionaries | New minimal MapsSource | Successful SourceSnapshots JSONB | Requested IDs only | Source-backed names; missing translations unresolved | Fully supported for catalogued IDs |
| Item/weapon/mod/currency refs | Regular items and nested arrays | Existing items + preserved objective refs | Items + JSONB | Batched resolution | English names; internal IDs never fake labels | Fully supported for Items-backed references |
| Objective trader/task refs | trader/traders/task fields | Raw | JSONB | Secondary constraints | Full objective-specific reference projection deferred | Raw-only |
| Start/finish item grants | Explicit owning task/state/item/count; duplicate same-item rows | Strict | Ownership-set TaskItemReward | Always separate arrays; stable quantities | Item names/images from Items | Fully supported |
| XP/standing/skills/other rewards | experience; traderStanding, skillLevelReward, offerUnlock, craftUnlock, traderUnlock, customization, achievement, traderDialogueUnlock | Item-only operational DTO | Source snapshot only for non-items | Non-item quest reward lists absent; currency item grants supported | No fabricated XP/reputation/skill prose | Unsupported as public quest rewards |
| Sales | 2,673; 101 gated; trader/LL/currency/price/buyLimit/restock | Typed | Ownership-set rows | Existing commerce DTOs | Complete retained commerce facts | Fully supported |
| Barters | 855; 66 gated; costs/output/buyLimit/restock | Typed costs; attributes omitted | Typed costs | Existing method/query | Quantities retained; 15 minLevel cost attributes omitted | Partially supported |
| Crafts | 214; 33 gated; station/level/duration/inputs | Typed; tool attribute retained | Crafts/inputs | Existing methods (tool indication not exposed) | 9 requiredQuestItems, 1 gameEditions restriction, 4 functional attributes omitted | Partially supported |
| Non-standard task availability | 4 regular gameMode flags; 3 requiredPrestige; delays/faction/fail conditions | Faction only operational | Other fields source-only | Not a full availability evaluator | No active/available claim; prestige gates currently omitted | Partially supported |
| Hidden/disabled/event task flags | No uniform hidden/disabled/event field in snapshot | No fabricated filters | Published tasks retained | No assertion all are currently active | Cannot infer eligibility from omission | Unresolved |
| Modes | Endpoint catalog regular/pve/pvp-season | Client regular only | regular provenance | regular queries | No PvE/season claims | Fully supported within PvP scope |

The raw current source inventory is `inventory.json`, with full-source hashes in
`inventory-provenance.json`. No extra variable dictionary appeared in `/endpoints`.
Maps is the only newly ingested endpoint family. Unknown references, prestige,
edition, special-cost and non-item reward gaps remain explicit limitations; this
work does not claim to evaluate whether a particular player can accept a quest.

## Verification and operational limits

Unit/fixture tests check both exact task records, all 20 objective variants,
malformed fields, provenance hashes, multiple requirements, raw status arrays,
and unresolved gates. OpenAPI tests assert the new presentation schemas.
The disposable PostgreSQL test runs SyncService twice and checks graph grants,
dictionary names, null level semantics and source-only edges. It requires
`EFT_SYNC_TEST_POSTGRES`; no local credentials were configured during this run.
No development or cloud database was changed. Live local DB contents remain
unverified; do not claim missing runtime reward arrays are repaired until the
updated backend is running against the intended migrated/synchronized database.

Final closeout (2026-09-23): backend restore/build succeeded with zero build
warnings/errors; **97 tests passed, 14 PostgreSQL tests skipped, 0 failed**.
OpenAPI generation/schema-reference validation passed. Frontend contract/full
suite: **57 passed**; typecheck, lint and production build passed. No frontend
visual files changed. No schema change means no new migration was needed.
The PostgreSQL dictionary SQL and sync-to-graph runtime regression remain
unexecuted until a disposable test connection is configured. The earlier source
capture is intentionally retained rather than refreshed during closeout.

## Changed files for this task

Backend implementation (`backend/src/EftUnlock.Infrastructure/`):

- `Queries/AcquisitionGraphDtos.cs`
- `Queries/AcquisitionGraphQueryService.cs`
- `Queries/AcquisitionQueryService.cs`
- `Queries/ObjectiveReferenceCatalog.cs` (new)
- `Queries/QuestPresentation.cs` (new)
- `Sync/SyncService.cs`
- `Upstream/ImportMapper.cs`
- `Upstream/ObjectiveSourceValidation.cs` (new)
- `Upstream/SourceDtos.cs`
- `Upstream/TarkovJsonClient.cs`

Backend tests (`backend/tests/EftUnlock.Api.Tests/`):

- `ApiContractTests.cs`
- `GeneralizedAcquisitionFixtureTests.cs`
- `GeneralizedSyncPersistenceTests.cs`
- `ItemEndpointTests.cs`
- `QuestPresentationTests.cs` (new)
- `SyncPersistenceTests.cs`
- `TarkovJsonClientTests.cs`

Frontend contracts only (`frontend/src/api/`): `types.ts`, `client.ts`,
`client.test.ts`.

Documentation: `docs/ACQUISITION_DATA_SOURCES.md`, `docs/API_CONTRACTS.md`,
`docs/ARCHITECTURE.md`, `docs/DATA_SOURCES.md`, `docs/DECISIONS.md`,
`docs/GRAPH_SPEC.md`, `docs/SYNC_PIPELINE.md`, this report, and
`fixtures/README.md`.

New evidence (`fixtures/quest-semantics/`): `.gitattributes`,
`capture-manifest.json`, `endpoints.json`, `inventory-provenance.json`,
`inventory.json`, `items-en.json`, `items.json`, `maps-en.json`, `maps.json`,
`objective-variants.json`, `reduce-capture.mjs`, `tasks-en.json`, `tasks.json`.
