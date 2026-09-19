# Codex Prompt Templates

## 0. Repository understanding

```text
Read AGENTS.md, README.md, TASKS.md, and all files under docs/.

Do not modify anything.

Explain:
1. the product goal,
2. the canonical Item -> TraderOffer -> taskUnlock -> prerequisite DAG relation,
3. what is explicitly out of scope,
4. the planned backend and frontend architecture,
5. the first implementation milestone.

Call out any contradiction you find between documents.
```

## 1. Phase 0 — API spike

```text
Work only on TASKS.md Phase 0.

First read:
- AGENTS.md
- docs/DATA_SOURCES.md
- fixtures/README.md

Goal:
capture and document real json.tarkov.dev payload shapes needed by the app.

Do not implement production database entities or production upstream DTOs yet.

Find representative real examples for:
- task prerequisites,
- player level requirements,
- trader level/reputation requirements,
- quest-gated direct-money trader offer,
- quest-gated item barter,
- representative item and trader.

Save reduced real fixtures under fixtures/.
Update docs/DATA_SOURCES.md only where the real API proves a field shape.

At the end report:
- source URLs used,
- fixture files created,
- confirmed field names,
- unclear/missing relationships.
```

## 2. Backend skeleton

```text
Implement TASKS.md Phase 1 only.

Read:
- AGENTS.md
- backend/AGENTS.md
- docs/ARCHITECTURE.md

Create the minimal .NET 10 backend solution and local PostgreSQL configuration structure.

Do not implement Tarkov API ingestion yet.
Do not create speculative upstream DTOs.

Run dotnet restore/build/test.
```

## 3. Database model

```text
Implement TASKS.md Phase 2 only.

Read:
- AGENTS.md
- backend/AGENTS.md
- docs/DATABASE.md
- docs/TESTING.md
- fixtures/

Create EF Core entities, DbContext configuration, indexes, constraints, and initial migration.

Do not add a generic repository layer.
Do not change the documented domain relation without explaining why.

Run build/tests and summarize the generated schema.
```

## 4. Upstream client

```text
Implement TASKS.md Phase 3.

Use the real fixtures under fixtures/ as the external contract.

Requirements:
- one dedicated json.tarkov.dev client/adapter boundary,
- base + English translation merge,
- timeout and bounded retries,
- mapping tests using fixtures,
- no public route fetches upstream.

Do not guess fields that are absent from fixtures.
```

## 5. Sync

```text
Implement TASKS.md Phase 4.

Read:
- docs/SYNC_PIPELINE.md
- docs/DATABASE.md
- docs/TESTING.md

Make sync transactional and idempotent.
Keep last-known-good data on failure.
Implement source hashing/no-change detection.
Add tests for duplicate prevention and rollback.
```

## 6. Unlock graph

```text
Implement TASKS.md Phase 6.

Read:
- docs/GRAPH_SPEC.md
- docs/TESTING.md

Keep graph logic independent from HTTP and EF Core where practical.

Mandatory test:
D requires B and C
B requires A
C requires A

Expected:
nodes A/B/C/D exactly once
edges A->B, A->C, B->D, C->D

Also test actual cycle detection using traversal states or a recursion stack:
log an internal diagnostic and skip the offending cycle edge.
Test longest-path dependency depth: D requires A and B, B requires A;
expect D=0, B=1, A=2 regardless of prerequisite enumeration order.
```

## 7. Frontend graph

```text
Implement TASKS.md Phase 8 only.

Read:
- frontend/AGENTS.md
- docs/UI_SPEC.md
- docs/API_CONTRACTS.md

Use @xyflow/react.
Implement:
- item search,
- unlock option selection,
- graph,
- visually distinct target item and unlock task.

Do not implement unrelated Tarkov dashboard features.
```

## 8. Quest detail panel

```text
Implement TASKS.md Phase 9.

The graph should stay visually clean.

Quest node:
- compact name/trader,
- minimum-level badge,
- small indicator when trader requirements exist.

Right panel:
- hover = preview on desktop,
- click/tap = pinned selection,
- player level,
- trader level/reputation requirements,
- prerequisites,
- wiki link.

Keep click behavior available even if hover exists.
```

## 9. Review prompt after a milestone

```text
Review the current diff for Phase X.

Do not make changes yet.

Check:
- AGENTS.md compliance,
- Phase X acceptance criteria,
- scope creep,
- data-contract assumptions not backed by fixtures,
- DB integrity issues,
- graph correctness,
- missing tests,
- security/config mistakes.

Return findings ordered by severity, then propose the smallest fixes.
```
