# Testing Strategy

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
