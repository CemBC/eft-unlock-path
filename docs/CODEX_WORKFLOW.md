# Codex Workflow

This repository is intentionally structured for agent-assisted development.

## Core principle

Do not ask Codex:

> "Build the whole app."

Ask Codex for one bounded milestone at a time.

OpenAI guidance recommends using persistent repository instructions (`AGENTS.md`), starting large changes with a plan, and scoping implementation tasks similarly to a small GitHub issue.

## Before the first coding task

1. Put this spec pack at the repository root.
2. Initialize Git.
3. Ensure Codex starts at the repo root so it discovers root `AGENTS.md`.
4. Give Codex internet access only when the task truly needs upstream docs/data.
5. Complete `TASKS.md` Phase 0 before production upstream DTO work.

## Recommended task loop

### Step 1 — Ask/plan first

Prompt:

```text
Read AGENTS.md, TASKS.md, and the relevant docs.
Do not modify files yet.

We are working on Phase X: <name>.

Inspect the repository and propose:
1. files you expect to add/change,
2. implementation steps,
3. tests,
4. risks or unclear requirements.

Stop after the plan.
```

Review the plan yourself.

### Step 2 — Implementation

Prompt:

```text
Implement the approved Phase X plan.

Constraints:
- follow AGENTS.md and any nested AGENTS.md,
- stay inside the Phase X scope,
- do not add unrelated features,
- do not invent upstream DTO fields,
- add/update tests,
- run the required verification commands.

At the end, summarize:
- files changed,
- behavior,
- tests/commands run,
- remaining limitations.
```

### Step 3 — Review

Do not accept based only on Codex's summary.

Check:

- `git diff`,
- tests,
- migrations,
- API contract,
- docs,
- unexpected dependencies,
- scope creep.

Then give one focused correction task if needed.

## Prompt style

Write prompts like GitHub issues.

Good:

```text
Implement Phase 6 from TASKS.md.

Relevant docs:
- docs/GRAPH_SPEC.md
- docs/DATABASE.md
- docs/TESTING.md

Acceptance criteria:
- D requires B and C
- B and C require shared A
- A appears once
- cycle detection logs internally and skips the cycle edge, with a unit test
- longest-path dependency depth has an unequal-path shared-ancestor test

Do not touch frontend/.
```

Bad:

```text
Make the quest stuff work and improve anything you think is needed.
```

## Keep AGENTS.md small

Do not copy all architecture docs into `AGENTS.md`.

`AGENTS.md` should be a map and a set of hard rules.
Detailed knowledge lives under `docs/`.

This keeps agent context focused and maintainable.

## Nested AGENTS.md

This repo includes:

- root `AGENTS.md`
- `backend/AGENTS.md`
- `frontend/AGENTS.md`

Codex can apply more specific instructions based on the directory it is working in.

## Environment quality matters

Codex is more reliable when it can run the same commands a developer would run.

Make sure the environment eventually provides:

Backend:

```bash
dotnet --info
dotnet restore
dotnet build
dotnet test
```

Frontend:

```bash
node --version
npm install
npm run build
npm run test
```

Database:

- reachable PostgreSQL or test container,
- non-secret local development configuration.

## Commits

Recommended:

- one milestone or coherent correction per commit,
- inspect diff before commit,
- meaningful messages.

Example:

```text
feat(sync): import localized Tarkov static data
test(graph): cover shared prerequisite deduplication
```

## When to let Codex search the web

Allow it for:

- current upstream API docs,
- package documentation,
- framework compatibility.

Do not let web research replace fixtures for our external data contract.

The actual fixture shape remains the strongest input for mapper code.

## Suggested first Codex prompts

See root `CODEX_PROMPTS.md`.

## References

OpenAI:

- https://developers.openai.com/api/docs/guides/latest-model
- https://openai.com/business/guides-and-resources/how-openai-uses-codex/
- https://openai.com/index/harness-engineering/
- https://developers.openai.com/docs/agent-configuration/agents-md

React Flow:

- https://reactflow.dev/learn
