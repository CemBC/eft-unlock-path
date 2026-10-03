# Testing Strategy

## Application security checks

`ProductionHardeningTests` runs without upstream access or PostgreSQL and checks
the public/graph/admin rate-limit policies, 429 and Retry-After, untrusted
forwarded IP behavior, local CORS preflight, admin token and empty-body rules,
input bounds, security headers, and sanitized errors. Search pagination and
mode-isolated acquisition behavior remain covered by the disposable local
PostgreSQL endpoint tests when `EFT_SYNC_TEST_POSTGRES` is configured.

## Testing pyramid

### Domain unit tests

Highest priority:

- quest graph traversal,
- shared ancestor deduplication,
- actual cycle detection with internal diagnostics and cycle-edge omission,
- multiple prerequisite branches,
- longest-path dependency depth calculation.

These tests should require no DB and no HTTP.

### Upstream adapter tests

Use fixtures from `fixtures/`.

Test:

- base + English localization merge,
- task reference mapping,
- trader requirement mapping,
- trader offer `taskUnlock` resolution,
- unknown/missing reference behavior.

Never make tests rely on live `json.tarkov.dev`.

### Seasonal Wiki ingestion tests

Use reduced HTML fixtures modeled on captured MediaWiki API markup; unit tests
must never depend on live Wiki availability. Cover exact-host URL policy,
external/local/private targets, unauthorized redirects, structured field
parsing, linear/branch/merge/duplicate/cycle/dead-end traversal, outcome
semantics, `Other choices` as Choice (never Failure), multi-anchor Previous/OR
fields, reciprocal-choice direction reconciliation, one-node convergence,
traderless large-page retention and warning behavior, malformed linked pages,
and the 100-node guard.

`SeasonalWikiImportTests` uses the local-only `EFT_SYNC_TEST_POSTGRES` harness to
apply the real migration and prove that preview does not persist quests, preview
IDs expire, approved import is atomic, canonical-key re-import updates without
duplicates, separately seeded questlines survive one another's re-imports, a
failing replacement rolls back, the feature defaults inactive, enable requires
imported data, and disable preserves it. Admin integration tests cover
authentication and CSRF; frontend tests cover preview/loading/review, explicit
import, warning rendering, ACTIVE/INACTIVE behavior, direct `/admin` routing,
and absence of an Admin link in the public footer.

Preview/import also share a dedicated authenticated seasonal-admin limiter.
Tests must verify its `seasonal_admin_rate_limit_exceeded` rejection and that
exhausting it does not consume the separate manual-sync/admin-write bucket.

Public seasonal coverage verifies flag-off 404 behavior, deterministic selection
of the latest successful WikiManual questline, normalized quest/edge projection,
choice/success preservation, one-node convergence, nullable trader handling, and
absence of import metadata. Frontend tests verify flag-only visibility under all three
game modes, DB-backed loading/error behavior, labelled choice/success edges, node-detail
selection, exact Wiki/source warning copy, and unchanged wheel interaction.

Seasonal editor integration coverage verifies that source edges remain intact
while hide/add overrides change the effective graph, including type/target
changes, multiple branches, convergence, and self-edges. It also covers edge
reset, layout save/reset, unresolved-trader override/reset, safe exact reward
item matching, and effective trader/item images. Frontend coverage verifies the
artwork entry placement, absence of the Item acquisition switch, item selection
returning to acquisition, staged editor changes, source/manual labels, explicit
save/reset actions, saved-position priority, and graceful unresolved/unmatched
fallbacks.

### Persistence/integration tests

Test:

- EF Core schema constraints,
- sync idempotency,
- rollback on failure,
- FK integrity,
- source hash/no-change behavior.

Prefer a real PostgreSQL integration environment when practical.

### API integration tests

Test:

- item search,
- search `questGatedUnlockCount` matches distinct quest-gated unlock options, including zero,
- item not found,
- multiple unlock offers,
- unlock path contract,
- task/offer not found,
- consistent problem responses.

### Frontend tests

Focus on user behavior:

- search and select item,
- select offer,
- graph renders node/edge count,
- hover previews quest,
- click pins quest detail,
- side panel renders level/trader requirements.

Do not over-test React Flow implementation internals.

### Multi-mode regression tests

Cover canonical mode parsing and URL generation, fixture mapping for every mode,
same Tarkov IDs coexisting under different internal IDs, mode-owned snapshots and
fingerprints, one-mode reconciliation preserving other modes, mode-aware search
and acquisition queries, and same-mode prerequisite/offer/craft/reward/preset
relations. Frontend coverage must verify the three-option keyboard-accessible
selector, mode parameters, same-Tarkov-ID resolution, stale graph/detail clearing,
and explicit unavailable-item state.

## Mandatory graph fixture

Use this graph repeatedly:

```text
D requires B and C
B requires A
C requires A
```

Expected:

- 4 nodes,
- 4 edges,
- A appears once.

## Cycle robustness test

Synthetic bad source:

```text
A requires B
B requires C
C requires A
```

Expected:

- traversal terminates,
- a `Visiting` encounter (or equivalent recursion-stack check) detects the cycle,
- an internal graph diagnostic/log identifies the offending relation,
- the cycle edge is not traversed or emitted; retained edges remain acyclic,
- API does not recurse indefinitely.

Also verify that the shared ancestor in the mandatory diamond graph is not
reported as a cycle. A visited set alone is insufficient.

## Longest-path depth test

Given D requires A and B, and B requires A:

- D has depth 0,
- B has depth 1,
- A has depth 2, even though A is also a direct prerequisite of D.

Assert the same depths regardless of prerequisite enumeration order, with A
emitted once. The mandatory diamond graph has D = 0, B = C = 1, A = 2.
Depth calculation must terminate for the acyclic graph retained after cycle-edge
omission. This verifies stable DAG layering rather than first-visit distance.

## Sync failure test

Scenario:

1. DB contains known good dataset.
2. New sync begins.
3. Mapping or FK resolution throws.
4. Transaction rolls back.

Expected:

- old dataset still serves correctly,
- failed SyncRun is recorded,
- no partial new relations exist.

## Definition of done

A Codex task is not "done" because code compiles.

The task is done when:

- acceptance criteria pass,
- relevant tests are added/updated,
- build/test commands run,
- docs are updated if behavior changed,
- remaining limitations are stated.

## Phase 4 PostgreSQL lifecycle test

Set `EFT_SYNC_TEST_POSTGRES` in the test process environment to a **local test-role**
connection string with CREATE DATABASE permission, then run:

```powershell
dotnet test backend/EftUnlock.slnx --filter FullyQualifiedName~SyncPersistenceTests
```

The test accepts only localhost, 127.0.0.1 or ::1, creates a unique
`eft_sync_test_<guid>` database, applies the real EF migration, and drops only that
database on disposal. It never migrates or deletes the database supplied in the
connection string. Do not provide production credentials or a forwarded production
connection. No SQLite/in-memory provider substitutes for PostgreSQL behavior.
Without the variable the test is explicitly skipped. Offline candidate/hash tests
remain active. A trigger rejects snapshot insertion after domain changes to prove
transaction rollback; fresh contexts compare all domain rows including IDs.

For full-size repeat-reconciliation memory validation, also set
`EFT_SYNC_TEST_FULL_FIXTURE_DIR` to a local directory containing the twelve
`regular` source responses (`tasks.json`, `tasks_en.json`, `items.json`,
`items_en.json`, `traders.json`, `traders_en.json`, `barters.json`, `crafts.json`,
`hideout.json`, `hideout_en.json`, `maps.json`, `maps_en.json`). Run
`RepeatSyncMemoryTests` against the same local-only PostgreSQL role. The test
imports once, changes a money-sale price, and performs two populated repeat
imports. It records EF change counts and process memory, verifies stable barter
IDs and related row counts, and asserts that offer replacement does not stage
tracked offer/cost deletions. The full source capture is intentionally not
committed; this stress test is reported as skipped when either setting is absent.

## Phase 5 public query tests

`ItemEndpointTests` uses the same `EFT_SYNC_TEST_POSTGRES` local-only convention.
Each test creates, migrates, and drops its own `eft_sync_test_<guid>` database.
Run it with `dotnet test backend/EftUnlock.slnx --filter FullyQualifiedName~ItemEndpointTests`.
Tests exercise HTTP through WebApplicationFactory, importing captured fixtures
with explicit synthetic duplicate/gate variations through the Phase 4 service.
They cover literal case-insensitive search, ordering, bounds, counts, zero/multiple
options, source identities, additional gates, errors, and reads after an upstream
outage. A command interceptor verifies a fixed five read commands for populated
unlock options (readiness, item, offers, global gates, dialogue gates/traders),
with no prerequisite-table query. No test relies on live upstream HTTP.
Curated-preview coverage verifies resolved stable IDs, configured order,
acquisition exclusion, fallback filling, duplicate prevention, Ammo Box mapping,
dynamic Armor Plate ordering, typed-search isolation, four-command bounded reads,
no snapshot access, and game-mode isolation.

The Item Browser coverage in the same class verifies comparison-category
no-pagination behavior (including Backpacks), search, compact explicit filters,
numeric ordering, Food/Medical server-side ordering before card pagination,
typed effect classification, acquisition availability, and game-mode isolation. The mapping
fixture tests ammo, plate, wearable armor, helmet, headphone, weapon, medical,
stim, backpack, and container projections without live upstream access.
Frontend browser tests cover table and card rendering, sorting/filtering,
expansion, pagination, acquisition actions, and the browser-to-existing-graph
transition.

## Phase 6 graph tests

`PrerequisiteGraphBuilderTests` covers roots, chains, the diamond DAG, unequal
shared-ancestor depths (including propagation beyond the shared ancestor), status
preservation, cycles/self-cycles, deterministic output, cancellation, and a
20,000-node malformed cyclic chain without recursive call-stack use.
`GraphEndpointTests` uses the existing local-only disposable PostgreSQL harness
and Phase 4 fixture imports. It verifies MoneySale/Barter selection, unknown or
ambiguous selections, ancestor gates and trader metadata, eight batched reads,
cycle logging/safe responses, and upstream-independent HTTP requests.
Run the full suite with `EFT_SYNC_TEST_POSTGRES` configured as described above.

## Phase 7 contract verification

`ApiContractTests` generates OpenAPI 3.1 from the running test host, verifies routes,
response schemas, required/nullable fields, numeric types, source-type values,
parameters, status codes, and all local schema references. The generated document
is saved as `openapi-v1.json` in the test output directory for inspection.
Offline tests also verify sanitized errors in both Development and Production,
process liveness without persistence, and CORS allowlisting/default denial.
The PostgreSQL contract test verifies error codes, both offer identifier round trips,
explicit null JSON, additional-gate separation, cycle-count serialization, and
upstream-independent reads. It uses the existing disposable local database harness.

## Acquisition redesign Phase 6 acceptance

On 2026-09-21, the generalized sync was exercised through the protected admin endpoint
against a disposable local PostgreSQL 18 database with both migrations applied. The
sync completed successfully and readiness reported the last successful snapshot at
`2026-09-21T20:21:29.706297Z`. Live local API responses verified these current-data
examples:

- `.338 Lapua Magnum FMJ`: five methods spanning a normal trader sale, two normal
  barters, a normal Workbench craft, and a quest start item; method switching inputs
  and graph contracts were checked independently.
- `.300 Blackout AP`: quest-gated Workbench craft linked to `Worst Job in the World`.
- `Digital secure DSP radio transmitter`: quest-gated craft plus a `Knock-Knock`
  start item path.
- `Ammunition case`: normal and quest-gated trader methods plus completion rewards.

The API checks confirmed exactly one selected item node, acquisition nodes only for
sale/barter/craft methods, direct semantic quest-to-item edges for finish/start rewards,
no fabricated quest for ungated methods, and continued legacy `unlock-options` /
`unlock-path` responses. The frontend bundle was also checked for direct
`json.tarkov.dev` references and local validation credentials; none were present.

The complete backend suite ran with `EFT_SYNC_TEST_POSTGRES` and passed 91 tests with
no skips. The frontend passed type checking, lint, 42 tests, and a production build.
The production Docker image built and ran as a non-root user; liveness, initialized
readiness, a public database read, and the response security headers passed over its
local HTTP port. Against a separate migrated but unsynchronized database, liveness
remained `200` while readiness returned `503` with `dataReady: false`, as designed.
NuGet reported no known vulnerable direct or transitive packages. `npm audit` reported
two moderate findings in the development/test-only Vitest chain (`vitest` and
`@vitest/mocker`); its offered repair is the semver-major Vitest 5 upgrade, so it was
not force-applied during release validation.

No interactive browser surface was available in the validation environment, so visual
comparison, pan/zoom interaction, real keyboard navigation, and responsive viewport
checks remain a manual staging smoke requirement. This is an environment limitation,
not an automated-test failure; component tests cover graph semantics, focus/keyboard
selection, stale-request cancellation, method switching, details, and objective
fallback rendering.
