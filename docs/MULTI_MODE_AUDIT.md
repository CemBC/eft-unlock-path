# Multi-game-mode source audit

Audit capture: 2026-09-24 UTC. The machine-readable evidence is in
`fixtures/multi-mode-audit/`: `endpoint-manifest.json` records every request,
HTTP status, top-level shape, count, SHA-256, byte length, and timestamp;
`schema-compatibility.json`, `identity-audit.json`, and `delta-audit.json`
contain the comparisons summarized below. `tools/multi-mode-audit.mjs`
reproduces the audit against the live static API.

## Upstream catalog and exact modes

`GET https://json.tarkov.dev/endpoints` returned HTTP 200 and advertised these
exact game-mode keys:

- `regular`
- `pve`
- `pvp-season`

The application names are Regular PvP, PvE, and Seasonal PvP respectively.
These names come from the live catalog; they were not inferred from URL names.

The catalog advertises these templates:

| Dataset | Exact template | Localized endpoint |
|---|---|---|
| items | `/{gameMode}/items` | `/{gameMode}/items_en` |
| tasks | `/{gameMode}/tasks` | `/{gameMode}/tasks_en` |
| traders | `/{gameMode}/traders` | `/{gameMode}/traders_en` |
| barters | `/{gameMode}/barters` | none |
| crafts | `/{gameMode}/crafts` | none |
| hideout | `/{gameMode}/hideout` | `/{gameMode}/hideout_en` |
| maps | `/{gameMode}/maps` | `/{gameMode}/maps_en` |
| price history | `/{gameMode}/prices/{itemId}` | none |
| server status | `/status` | none |
| season info | `/pvp-season/info` | advertised as translatable |

All 36 acquisition/domain URLs formed by expanding the first seven rows for
`regular`, `pvp-season`, and `pve` returned HTTP 200. Representative price
history URLs and `/status` also returned 200. The advertised
`/pvp-season/info` and `/pvp-season/info_en` URLs both returned 404. Season info
is therefore not a reliable structured source and is not required for mode
enablement. The exact expanded URLs and response hashes are in
`endpoint-manifest.json`.

## Schema compatibility

| Dataset | Result | Evidence |
|---|---|---|
| Items | Compatible | Same top-level envelope and entity field/type inventory in all modes; 5,442 IDs in each. `types`, `properties`, `buyFromTrader`, `containsItems`, categories, preset fields, and localization shapes are present. |
| Tasks | Compatible with optional differences | Same envelope and nested requirement/objective/reward shapes. `requiredPrestige` occurs in regular only; the upstream `gameMode` member is absent from Seasonal PvP and optional elsewhere. Neither field is required by the current import contract. |
| Barters | Compatible | Same array envelope and fields for offered item, trader, LL, task unlock, costs, limit, and restock. External IDs are mode-specific. |
| Crafts | Identical for mapped fields in this capture | Same 214 IDs and same product, station, level, task unlock, inputs, duration, and game-edition data. |
| Hideout | Compatible | Same 26 station IDs and localization shape. Nested station progression data varies, but the application maps station identity/name only. |
| Maps | Compatible | Same `data.maps` / `data.mobs` dictionaries and localization model. Mob membership differs by mode. |

No required mapped field changed type and no domain dataset was missing. The
additional modes are structurally reliable enough for the existing acquisition
model; real content differences must remain isolated rather than normalized
away.

## Identity findings

| Dataset | Distinct IDs | Shared by all modes | Mode-only / difference finding |
|---|---:|---:|---|
| Items | 5,442 | 5,442 | All IDs shared; 2,665 have mode-relevant data differences, predominantly trader sale data. |
| Tasks | 538 | 489 | 26 regular-only, 23 PvE-only, no Seasonal-only task IDs in this capture; 13 common tasks differ in relevant task data. |
| Traders | 16 | 16 | IDs shared. Raw trader documents vary, while mapped identity/display fields remain compatible. |
| Barters | 2,582 | 0 | External barter IDs are regenerated per mode and must never be treated as globally stable. |
| Crafts | 214 | 214 | IDs and mapped recipe content shared in this capture. Mode scoping is still required. |
| Hideout | 26 | 26 | IDs shared; nested progression data varies. |
| Maps/mobs | 62 | 59 | One Seasonal-only mob ID; other shared records vary. |
| Weapon presets | 497 per mode | 497 | Preset/base item IDs are shared, but their offers are mode-specific. |

The same logical item, task, trader, station, craft, or preset may use the same
Tarkov ID while carrying different mode data. Barter IDs demonstrate the
opposite case: equivalent logical offers can have different upstream IDs in
every mode. Consequently every persisted external identity is mode-qualified.

## Delta summary

| Metric | Regular PvP | Seasonal PvP | PvE |
|---|---:|---:|---:|
| Items | 5,442 | 5,442 | 5,442 |
| Tasks | 515 | 489 | 512 |
| Traders | 16 | 16 | 16 |
| Barter offers | 855 | 872 | 855 |
| Money sales | 2,673 | 2,643 | 2,673 |
| Crafts | 214 | 214 | 214 |
| Completion reward item rows | 901 | 844 | 895 |
| Start item rows | 81 | 76 | 81 |
| Explicit prerequisite edges | 238 | 214 | 237 |
| Weapon presets | 497 | 497 | 497 |
| Assembled-preset offers | 353 | 343 | 353 |

Meaningful captured differences include:

- 2,638 logical money-sale keys occur in every mode; 30 additional keys occur
  in Regular PvP and PvE but not Seasonal PvP. Among shared keys, 274 have a
  different price or buy limit and all 2,638 have at least one different
  restock value.
- Exact barter semantics split into 711 common signatures, 82 Regular+PvE,
  53 Regular+Seasonal, 6 Regular-only, 105 Seasonal-only, and 59 PvE-only.
- `Provide Viewership` is level 10 with one explicit prerequisite in regular,
  but level 0 with no prerequisite in Seasonal PvP and PvE.
- Nine common tasks have different start/finish item rewards.
- Craft recipes and duration/station requirements were identical in this
  capture. That is an observation, not a cross-mode invariance guarantee.
- Seasonal modifiers are not exposed as a separate structured modifier model.
  Their effects appear in the mode-specific item/offer data. The advertised
  season-info endpoint is currently unavailable (404).

## Pre-implementation safety review (Stage A)

At the audit gate, the existing persistence model was partially mode-ready:

- Items, Traders, Tasks, and HideoutStations already use unique
  `(GameMode, TarkovId)` indexes.
- Barter offers use unique `(GameMode, ExternalOfferId)` and crafts use unique
  `(GameMode, ExternalCraftId)`.
- Reconciliation already selects and deletes rows through the incoming data's
  mode and therefore has the right ownership boundary once import becomes
  parameterized.

Before Stage B it was not safe to enable more modes:

- the upstream client, mapper, completeness validation, map validation, and all
  public query services hardcode `regular`;
- `SyncRun` has no GameMode, so last-success/hash/readiness cannot be evaluated
  independently;
- `SourceSnapshot` has GameMode but the sync path does not assign it explicitly;
- mode-specific source hashes are compared against the latest global run;
- dependent foreign keys use internal IDs but do not independently reject a
  cross-mode relation;
- admin sync, readiness, API parameters, frontend requests, and frontend state
  are regular-only.

## Stage B implementation plan

1. Add one canonical `GameMode` abstraction mapping `RegularPvp -> regular`,
   `SeasonalPvp -> pvp-season`, and `Pve -> pve`; reject unknown raw strings at
   every API/admin boundary while defaulting omitted public mode to regular.
2. Add `GameMode` to SyncRuns, explicitly populate snapshot/run modes, make the
   fingerprint comparison mode-local, retain the global advisory lock for the
   safest first implementation, and parameterize fetch/map/validate/reconcile.
3. Preserve the existing mode-qualified principal/offer/craft indexes. Add
   mode-consistency validation for every imported relation and database-backed
   regression tests proving that all related internal IDs resolve within the
   selected mode. No existing regular row is rewritten to another mode.
4. Parameterize item, compatibility unlock, acquisition, and graph queries.
   Add optional `gameMode` query parameters to the existing route family; omit
   means Regular PvP. Make readiness/status mode-aware.
5. Replace the placeholder frontend control with an accessible three-mode
   selector. Treat mode as request state, retain the selected Tarkov item ID
   across modes when available, clear stale method/graph/detail state during a
   switch, and show an explicit unavailable state otherwise.
6. Add mode fixtures and unit/integration/frontend coverage, update contracts
   and operational docs, run the full PostgreSQL-backed backend and frontend
   verification matrix, then live-sync each mode into a disposable database.

Implemented migrations:

- `20260924123326_MultiGameModeSyncRuns`: adds non-null `GameMode` to SyncRuns,
  backfills existing rows to `regular`, and adds the mode/status/run index.
- `20260924123729_MultiGameModeSnapshotLookup`: adds the mode/endpoint/run
  SourceSnapshots lookup index.

Existing principal uniqueness already had the required mode component and was
preserved; it was not replaced with global Tarkov-ID uniqueness. The implementation
also parameterizes import, sync, fingerprints, reconciliation, API queries, and
the frontend selector. The selector checks mode-specific readiness and disables
datasets that have not completed a successful sync.
