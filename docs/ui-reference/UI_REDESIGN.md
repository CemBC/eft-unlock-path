# EFT Unlock Path — Acquisition Path UI Redesign

## 1. Product goal

The product answers:

> How can I obtain this item, and if obtaining it depends on quests, which quest line leads to it?

The application must not be limited to quest-gated trader offers.

An item may be obtainable through multiple independent acquisition methods. All supported acquisition methods should be discoverable and visualized as paths converging on one selected item node.

The selected item is the final target of the graph.

---

## 2. Visual references

The PNG files under:

`docs/ui-reference/`

are the visual reference for the redesigned application.

They define the intended:

- overall layout
- search placement
- search result behavior
- graph direction
- item node placement
- quest node placement
- quest detail panel
- acquisition-path concept
- interaction flow

Treat these images as design references, not literal pixel-perfect specifications.

Existing accessibility, responsive behavior, keyboard navigation, error handling, graph semantics, and production hardening must not be removed merely to imitate a mockup.

If the mockup conflicts with a documented backend fact or accessibility requirement, preserve correctness and document the visual deviation.

---

## 3. Primary application layout

The application should use a graph-first interface.

### Top area

At the top of the page:

- centered prominent item search bar
- search icon
- search results open directly below the search bar
- future game-mode selector may appear in the upper-right area

The main graph canvas occupies most of the page below the top area.

Do not preserve the current large form/card layout if it prevents matching the graph-first reference design.

---

## 4. Search behavior

Searching should return items regardless of whether they have a quest-gated trader unlock.

Search results should display at minimum:

- item image
- item name
- short name where useful
- useful acquisition-path information once supported by the API

The UI must not imply that an item with zero quest-gated trader unlocks has no acquisition method.

The current user-facing concept:

`0 quest-gated unlocks`

must no longer be treated as the main acquisition summary.

A future search result may instead show information such as:

- `3 acquisition methods`
- `1 quest path`
- or equivalent compact information

The exact public summary contract should be finalized during backend design.

---

## 5. Core acquisition model

Each selected item has zero or more acquisition paths.

Minimum acquisition categories to investigate and support where the upstream data proves them:

### 5.1 Trader Sale

The item can be directly purchased from a trader.

Possible requirements include:

- trader
- loyalty level
- player level if applicable
- trader reputation if applicable
- quest unlock if applicable

Example:

`Skier LL3 -> Item`

If a quest unlocks the sale:

`Prerequisite quests -> Unlock quest -> Trader sale -> Item`

---

### 5.2 Trader Barter

The item can be obtained through a trader barter.

Possible data includes:

- trader
- loyalty level
- required barter items and quantities
- quest unlock if applicable

Example:

`Skier LL2 Barter -> Item`

The barter requirements may be displayed as metadata or acquisition requirement nodes where useful.

Do not create fake quest relationships from barter ingredients.

---

### 5.3 Quest-gated Craft

The item can be crafted after completing a quest.

Possible data includes:

- workstation
- workstation level
- recipe ingredients
- output quantity
- crafting duration
- unlocking quest

Example:

`Prerequisite quests`
`        ↓`
`Unlocking quest`
`        ↓`
`Workbench Level 3 Craft`
`        ↓`
`Selected Item`

Quest-gated crafts are first-class acquisition paths.

---

### 5.4 Quest Reward

An item may be directly obtained as a quest reward.

Example:

`Prerequisite quests -> Reward quest -> Selected Item`

Quest rewards must remain semantically distinct from trader unlocks.

A quest reward must never be counted as a quest-gated trader offer.

---

### 5.5 Quest-provided / Initial Equipment

An item may be supplied as part of a quest, including initial equipment or another quest-provided mechanism.

Example:

`Prerequisite quests -> Source quest -> Selected Item`

This must remain a separate acquisition type when upstream data supports that distinction.

---

## 6. Non-quest acquisition paths

Acquisition paths without a quest relationship must still be shown.

Example:

`Ragman LL2 -> Selected Item`

or:

`Skier LL3 -> Selected Item`

There must be no fake quest node merely because the graph normally contains quests.

If multiple traders provide the same item, each trader path should converge on the same selected item node.

Example:

`Ragman LL2 --------┐`
`                   │`
`Skier LL3 ----------┼──> Selected Item`
`                   │`
`Trader Barter ------┘`

The selected item node must appear only once.

---

## 7. Graph semantics

The graph is a visualization of acquisition paths.

The selected item is the target node.

Different acquisition branches may converge on the selected item.

Possible node concepts include:

- Item
- Quest
- Trader Requirement / Trader Access
- Trader Sale
- Trader Barter
- Craft
- Quest Reward
- Quest-provided Item
- acquisition requirement metadata

Node types should only be introduced when they represent real source semantics.

Do not invent relationships solely to make the graph look connected.

---

## 8. Quest graph semantics

Existing prerequisite graph behavior remains authoritative.

For quest relationships:

- only explicit task prerequisite relationships are quest edges
- shared prerequisite quests appear once
- cycles are detected and offending edges are skipped
- backend `dependencyDepth` semantics remain authoritative
- additional global-variable/dialogue gates are not converted into prerequisite quest edges

The existing tested graph engine should be reused rather than replaced where possible.

---

## 9. Graph direction

The visual references show acquisition prerequisites flowing toward the selected item.

Conceptually:

`earlier requirement -> later requirement -> acquisition -> item`

For example:

`Prerequisite Quest`
`       ↓`
`Unlocking Quest`
`       ↓`
`Ragman LL2 Sale`
`       ↓`
`Selected Item`

The UI implementation may choose vertical or horizontal positioning based on usability, but the direction must remain visually understandable.

---

## 10. Selected item node

The selected item must be visually distinct from all other nodes.

It should support available item information such as:

- image
- full item name
- short name
- acquisition summary

Do not fabricate unsupported item statistics.

Additional item statistics may be added later only if provided by a documented source/API.

---

## 11. Multiple acquisition paths

One item may have several acquisition paths simultaneously.

Example:

- trader sale
- trader barter
- quest reward
- quest-gated craft

All relevant branches may converge on one item node.

The UI may provide filtering or path selection if rendering all methods simultaneously becomes unreadable.

Do not duplicate the target item node for each path.

---

## 12. Quest node interaction

Quest nodes support:

### Hover / keyboard focus

Show a lightweight preview.

Possible compact information:

- quest name
- trader
- minimum player level
- requirement indicators

### Click

Click pins the quest selection and opens the quest detail panel.

Normal graph pan/zoom must not clear pinned selection.

Selecting another quest updates the panel.

Changing the selected item/acquisition path clears stale quest selection.

---

## 13. Quest detail panel

The quest detail panel is displayed alongside the graph where screen width permits.

It should display supported information such as:

- quest name
- trader
- minimum player level
- trader reputation requirements
- trader loyalty requirements
- prerequisite quest names
- prerequisite statuses
- additional availability requirements
- wiki link

Future support should include quest objectives when they are correctly ingested and exposed by the backend.

Quest objectives must not be fabricated from other fields.

---

## 14. Quest objectives

Quest objectives are desired product data.

Examples may include:

- kill objectives
- item collection
- location objectives
- extraction/survival objectives
- other upstream-supported task objectives

Current application support must be audited before implementation.

If objectives are not currently persisted/exposed:

- do not fake them in the UI
- extend upstream DTOs, persistence, sync, API, and tests first
- then expose them in the detail panel

---

## 15. Game mode selector

The reference UI reserves space for a game-mode selector.

Current MVP data is PvP `/regular`.

Do not add fake PvE support.

Until PvE is explicitly implemented:

- either omit the selector
- or show PvP only if a selector is still useful

Do not present a non-functional PvE choice.

---

## 16. Empty states

The UI must distinguish between:

### No quest-gated trader unlock

This does NOT mean the item cannot be obtained.

Other acquisition paths may exist.

### No quest-linked acquisition path

The item may still be obtainable through a normal trader sale/barter or another non-quest method.

### No supported acquisition path found

Only use this state after every acquisition type supported by the application has been checked.

Do not use:

`This item has no quest-gated trader unlocks.`

as the final general explanation for an item.

---

## 17. Trader requirement visualization

Simple access requirements should be visualized when useful.

Example:

`Ragman LL2 -> Item`

If trader reputation is also required, the node/card may contain:

- Ragman
- Loyalty Level 2
- Reputation >= X

Avoid unnecessarily splitting every scalar property into a separate graph node.

One meaningful trader-access/acquisition node may contain several associated requirements.

---

## 18. Barter visualization

Trader barter paths should clearly indicate that the method is a barter.

Useful information:

- trader
- loyalty level
- required items
- required quantities

Possible representation:

`Barter Requirements -> Skier LL2 Barter -> Item`

Barter ingredients are acquisition requirements, not quest prerequisites.

---

## 19. Craft visualization

Craft acquisition should expose:

- workstation
- workstation level
- recipe
- output quantity where supported
- quest unlock where present

Ingredients should not be treated as quest prerequisites.

---

## 20. Semantic separation

These concepts must remain distinct:

- quest prerequisite
- quest reward
- quest-provided item
- trader sale
- trader barter
- craft
- quest-gated trader unlock
- quest-gated craft
- trader loyalty requirement
- trader reputation requirement
- additional global-variable/dialogue availability gate

The UI may visually unify them into one graph, but the backend/domain must preserve their true meaning.

---

## 21. Existing behavior that must be preserved

The redesign must preserve existing verified functionality unless intentionally superseded:

- local PostgreSQL-backed public reads
- upstream-independent public requests
- item search
- deterministic prerequisite DAG
- shared ancestor handling
- cycle protection
- additional gate disclosure
- typed frontend API client
- stale request cancellation
- keyboard accessibility
- safe error handling
- Problem Details handling
- responsive layout
- production security configuration
- structured logging
- readiness/liveness behavior

---

## 22. Backend expansion required before full redesign

Before implementing the entire redesign, audit the current backend against the required acquisition types.

The current backend was primarily designed around quest-gated trader offers.

The implementation must determine what additional upstream data is required for:

- normal trader sales
- normal trader barters
- quest rewards
- quest-provided / initial equipment
- quest-gated crafts
- non-quest crafts if included
- quest objectives

Do not start by redesigning the database blindly.

First inspect real current `json.tarkov.dev` payloads and prove the exact source relationships.

---

## 23. Data-source rules

All new relationships must come from documented real upstream data.

Do not infer relationships from wiki text if structured source data is available.

Do not create a relationship because the wiki visually shows one.

Wiki screenshots/examples are evidence of desired product behavior, not the authoritative machine-readable ingestion source.

Where upstream structured data cannot support a requested acquisition relationship, document the gap before implementation.

---

## 24. API direction

The public API should evolve from the narrow concept:

`unlock options`

toward a general concept similar to:

`acquisition methods` / `acquisition paths`

Exact naming should be decided after source-data investigation.

A possible future shape:

- item summary
- acquisition-method count
- quest-path count
- acquisition methods
  - type
  - source metadata
  - requirements
  - source quest where applicable

Graph requests should be able to resolve one selected acquisition method or a combined item acquisition graph.

Do not break existing contracts unnecessarily without a migration plan.

---

## 25. Implementation order

Do not implement the redesign in one Codex task.

Use this sequence:

### Redesign Phase 0 — Acquisition source spike

Inspect current upstream data and prove exact relationships for:

- normal trader sales
- normal trader barters
- quest rewards
- quest-provided items
- quest-gated crafts
- quest objectives

Capture real fixtures.

No production implementation.

### Redesign Phase 1 — Domain/data model

Extend persistence only for relationships proven in Phase 0.

Migration + model tests.

### Redesign Phase 2 — Sync/mapping

Extend source DTOs, mapping, reconciliation, idempotency, and tests.

### Redesign Phase 3 — Acquisition API

Implement generalized item acquisition methods and counts.

Preserve semantic acquisition types.

### Redesign Phase 4 — Acquisition graph

Connect acquisition methods to the existing prerequisite quest DAG engine.

Support multiple acquisition branches converging on one item node.

### Redesign Phase 5 — UI redesign

Use `docs/ui-reference/` as the visual source of truth.

Implement:

- top search UI
- search dropdown
- selected item target node
- acquisition graph
- multiple acquisition branches
- quest detail panel
- supported acquisition metadata

### Redesign Phase 6 — Browser acceptance / production regression

Perform real browser smoke tests.

Verify:

- search
- all supported acquisition types
- graph
- multiple branches
- quest details
- keyboard interaction
- responsive behavior
- Docker
- sync
- production build
- backend/frontend tests

---

## 26. Out of scope unless explicitly added later

Do not add automatically:

- user accounts
- player progress tracking
- quest completion checkboxes
- PvE mode
- seasonal mode
- market prices
- flea market tools
- map/boss features
- analytics
- recommendations
- unrelated item combat statistics

---

## 27. Definition of success

For any supported item, the application should answer:

1. How can this item be obtained?
2. Which acquisition methods are available?
3. Which trader/workstation/quest requirements apply?
4. Does this acquisition method depend on a quest?
5. If yes, which prerequisite quest line leads to that quest?
6. If multiple acquisition methods exist, how do they independently lead to the same item?
7. What does each relevant quest require?

The graph should visualize these relationships without changing their underlying semantics.