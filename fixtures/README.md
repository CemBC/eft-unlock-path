# API Fixtures

## Quest semantics capture (2026-09-22)

`quest-semantics/` contains exact live Playing the Market/Hunting Trip task
records, relevant items, reduced map/mob ID/name dictionaries and English locale
envelopes. `objective-variants.json` includes one real example of each of the 20
observed types. `capture-manifest.json` records source/fixture hashes and capture
times. `inventory.json` records full-snapshot field/type counts;
`inventory-provenance.json` identifies all full responses used for that audit.
`reduce-capture.mjs DIRECTORY` reproducibly reduces previously downloaded files
offline; it never fetches upstream. Fixtures are not synthesized from wiki prose.

Do not place invented JSON here.

Phase 0 must capture real, representative `json.tarkov.dev` payloads.

Recommended files:

```text
tasks-base.json
tasks-en.json
items-base.json
items-en.json
traders-base.json
traders-en.json
barters-base.json

task-with-prerequisites.json
task-with-trader-requirement.json
quest-gated-money-offer.json
quest-gated-item-barter.json
representative-item.json
representative-trader.json
```

Large upstream envelopes may be reduced to the smallest valid object(s) needed by tests, but:

- preserve real property names,
- preserve real nesting,
- preserve real ID/reference behavior,
- record source URL and capture date in a `_meta` object or adjacent note.

Production upstream DTO work should not start until these fixtures exist.

## Phase 0 capture: 2026-09-20 (Europe/Istanbul)

Seven reduced endpoint fixtures are present. `capture-manifest.json` is an
adjacent provenance note, not an upstream payload: each entry records its source
URL, capture timestamp in UTC, full-response SHA-256 and reduced-fixture SHA-256.
The UTC date is 2026-09-19 because capture occurred after midnight in Istanbul.
Raw responses were downloaded once into temporary storage; they are not part of
the repository. These fixtures are offline test inputs, not a complete dataset.

| Fixture | Contents |
|---|---|
| `tasks-base.json` | 20 tasks, including the complete prerequisite closure for retained tasks and all retained offer unlocks |
| `tasks-en.json` | English names for those tasks |
| `items-base.json` | 7 items: Ammunition case, MOE buttpad, their retained barter inputs and money currency items |
| `items-en.json` | English strings for retained item display fields, plus the real case-distinct `Front_plate` / `front_plate` keys |
| `traders-base.json` | 7 referenced traders, including complete level/reputation-level arrays |
| `traders-en.json` | English names/descriptions for those traders |
| `barters-base.json` | Both Ammunition case barters: quest-gated Mechanic and ungated Ref |

Records retain their original envelope paths and dictionary keys. Entity fields
are reduced as follows; each retained value is copied from the live response:

- Tasks: `id`, `name`, `trader`, `wikiLink`, `minPlayerLevel`, `taskRequirements`,
  `traderRequirements`, `factionName`, `otherRequirements`.
- Items: `id`, `name`, `shortName`, `description`, `normalizedName`, `iconLink`,
  `wikiLink`, `buyFromTrader`.
- Traders: `id`, `name`, `description`, `normalizedName`, `currency`, `levels`,
  `reputationLevels`, `imageLink`.
- Barters: complete selected records, including all cost/reward attributes.
- Localization: only relevant dictionary entries and translation paths are kept;
  unrelated auxiliary collections and paths are omitted, not replaced with
  invented empty source values.

Prerequisite, requirement, money-offer, and barter arrays are retained without
rewriting their contents. Source nulls, zeroes, fractional counts, array shapes,
empty objects, comparator strings and ID references are preserved. The retained
core item/task/trader references resolve within the fixture set; global-variable
IDs remain opaque because their meaning is not established by these endpoints.

Representative cases (shared fixtures avoid duplicating the same records):

- Prerequisite, player level and trader loyalty: Health Care Privacy - Part 2,
  task `5a68663e86f774501078f78a` (level 5, Therapist loyalty >= 2).
- Reputation: Is This a Reference?, task `66d9cbb67b491f9d5304f6e6`
  (level 25, Fence reputation >= 1).
- Negative reputation/comparator: Compensation for Damage - Trust,
  task `61e6e5e0f5b9633f6719ed95` (Fence reputation < -1).
- Non-completion statuses: Chemical - Part 3 and Loyalty Buyout.
- Direct-money and barter unlocks for one item: Ammunition case,
  item `5aafbde786f774389d0cbc0f`; money entry under `buyFromTrader`, barter
  `6aacf114321213603308074b5` under `barters.data`.
- Two quest-gated money offers: MOE buttpad, item `58d2912286f7744e27117493`.
- Other availability gates: First in Line (dialogue), Playing the Market and
  The Courier (global variables).

See `docs/DATA_SOURCES.md` for confirmed source paths and the unresolved money
offer identity, output quantity and unsupported task-gate implications. Phase 1
has not started.

## Phase 0.5 additional-requirements investigation

`phase-0.5/` contains independent fresh captures; the Phase 0 fixtures remain
unchanged. Names describe fixture subjects, not invented upstream properties:
both requirement types remain under the actual `otherRequirements[]` path.

- `tasks-global-variable-requirements.json`: Playing the Market, The Courier,
  Ill-Wisher, and Scout, preserving their requirement arrays and task context.
- `tasks-dialogue-requirements.json`: First in Line, Saving the Mole, and
  Introduction, preserving distinct condition IDs and trader references.
- `requirements-tasks-en.json`: the seven corresponding English name entries.
- `endpoints.json`: the complete advertised endpoint catalog at capture time.
- `capture-manifest.json`: each fixture's source URL, UTC capture time and
  source/fixture hashes, plus pinned URLs and hashes for research sources.

Task fixtures project `id`, `name`, `trader`, `wikiLink`, `minPlayerLevel`,
`taskRequirements`, `traderRequirements`, and `otherRequirements` without changing
retained values. Translation paths are reduced to task names. Trader references
can be resolved using Phase 0's `traders-base.json` / `traders-en.json` context;
this is not a claim that both captures are an atomic upstream snapshot.
No variable-to-task mappings or community corrections were added. See
`docs/DATA_SOURCES.md` for evidence limits and the proposed partial-path handling.

## Tasks schema-drift capture: 2026-09-21

`schema-drift-2026-09-21/tasks-missing-other-requirements.json` is a reduced
record copied from `https://json.tarkov.dev/regular/tasks` on 2026-09-21. The
full response SHA-256 was
`83F3B27DEB0C9B53DC89E5E1E4981AD77D0DD2484BC42B356F43E517842F8F6B`.
The live response contained 515 tasks; 14 omitted the `otherRequirements`
member instead of returning an empty array. The reduced fixture preserves that
omission and the retained task fields without inventing an empty source value.

## Acquisition redesign capture: 2026-09-21

`acquisition-redesign/` contains reduced projections from one current PvP
`regular` capture. The fixtures prove normal and quest-gated trader sales,
normal and quest-gated barters, normal and quest-gated crafts, completion reward
items, quest start items, and representative objective variants. Supporting
item/task/trader/hideout locale fixtures preserve real localization keys.

.338 Lapua Magnum FMJ is intentionally shared across the multi-acquisition item,
normal barter, normal craft, and quest-start-reward fixtures. The shared upstream
item ID proves path convergence while every file keeps its real endpoint
envelope; no invented cross-endpoint payload was added. `.300 Blackout AP` and
Worst Job in the World prove the direct craft `taskUnlock` relation. Knock-Knock
and the Digital secure DSP radio transmitter prove a start-item grant distinct
from completion rewards.

`acquisition-redesign/capture-manifest.json` records each fixture's source URL,
UTC capture timestamp, full-response SHA-256, reduced-fixture SHA-256, and the
relevant upstream IDs. Full responses remain temporary and are not checked in.
See `docs/ACQUISITION_DATA_SOURCES.md` for field paths, coverage counts,
identity risks, gaps, and implementation implications.

## Weapon preset audit capture: 2026-09-23

`weapon-presets/` contains reduced exact projections from current regular items,
English item locale, and barters. It preserves the NL545 DI base weapon and its
two presets, a normal weapon-preset barter, and a quest-gated weapon-preset
barter. `capture-manifest.json` records full-response and reduced-fixture hashes;
`reduce-capture.mjs` reproduces the fixtures from the named temporary captures.
The records retain `properties.propertiesType`, `properties.baseItem`,
`containsItems`, `types`, and trader offers without name-based associations.
