# Architecture

## Item Browser read model

Category-specific item statistics are projected from the already-fetched
TarkovDev item envelope into the one-to-one `ItemBrowserStats` table during
synchronization. Public browse and comparison queries use only relational rows;
they never parse `SourceSnapshots`. Card categories paginate in SQL, while the
six bounded comparison categories, including Backpacks, return their complete
projected set. Food/Drink and Medical ordering is applied in SQL before card
pagination. Bounded structured effect facts are decoded from the existing
`text[]` column; public requests still never touch raw snapshots.
Acquisition availability is computed in one batched union over the existing
method tables, and `Open node graph` returns to the existing acquisition flow.

The main search's default 20-item previews for Ammo, Ammo Box, and Armor use an
immutable code configuration of resolved Tarkov IDs. Armor Plate remains dynamic.
The selected mode's sale/barter/preset/craft/reward relations form one SQL
eligibility subquery; priority, fallback, and plate-stat ordering happen in the
same bounded page command. Typed search and all non-target category previews keep
their previous behavior. No curated table, migration, per-item query, snapshot
read, or frontend reordering is involved.

Quest semantic presentation is implemented in `QuestPresentation` alongside
the generalized graph query. It resolves item references in batches, adds typed
objective/requirement metadata, and never participates in prerequisite traversal.
`ObjectiveReferenceCache` keeps map/mob display names per game mode and checks
the latest committed source and English-locale snapshot IDs on each graph request
that needs map or mob names.
On a version change, `ObjectiveReferenceCatalog` loads those names once from the
two selected snapshots inside the graph's repeatable-read transaction. The sync client
captures maps plus English locale; schema and legacy graph services are unchanged.
The acquisition graph uses one combined snapshot-ID read for map and task sources.
`ObjectiveMetadataCache` stores objective source order and English instruction text
per game mode and committed task/source-locale snapshot IDs, refreshing when either
ID changes. Both caches select only requested references for the graph response;
the graph's repeatable-read transaction keeps snapshot and operational rows aligned.
See `QUEST_SEMANTICS_AUDIT.md` for evidence and deliberately unresolved semantics.

## Architectural style

The application is read-heavy and synchronization-heavy:

- static upstream data changes infrequently,
- public requests should be fast and independent of upstream availability,
- graph computation operates on our normalized DB data.

```mermaid
flowchart LR
    U[json.tarkov.dev] -->|scheduled sync| B[ASP.NET Core Backend]
    W[EFT Wiki MediaWiki API] -->|manual preview and approved import| B
    B -->|normalized data| DB[(PostgreSQL)]
    DB --> B
    B -->|REST JSON| F[React Frontend]
```

## Core domain flow

```mermaid
flowchart LR
    I[Item] -->|OfferedItemId| O[Trader Offer]
    O -->|taskUnlock| T[Unlock Task]
    P1[Prerequisite Task] --> T
    P2[Prerequisite Task] --> T
    P0[Shared Ancestor] --> P1
    P0 --> P2
```

## Key architecture decisions

### 1. Server-side upstream integration

The frontend never calls `json.tarkov.dev`.

Reasons:

- upstream outage must not break normal browsing,
- localization/normalization happens once,
- caching and retries stay server-side,
- our public contract remains stable if source shape changes.

### 2. Hybrid persistence

Use both:

- normalized relational operational tables,
- raw JSONB source snapshots.

Normalized tables are canonical for application queries.

Raw snapshots exist for:

- source diffing,
- debugging,
- rollback analysis,
- adapter regression testing.

### 3. Separate data models

Do not reuse one class for everything.

Maintain distinct models for:

- upstream DTOs,
- persistence entities,
- application/domain models when useful,
- public API DTOs.

### 4. Graph generated on demand

Do not pre-store every possible item unlock graph in the database for MVP.

The dataset is small enough to:

1. resolve target task,
2. load relevant prerequisite relations,
3. build/deduplicate the graph,
4. cache the final response.

### 5. Last-known-good operation

The app serves DB data even if upstream is unavailable.

A sync is an ingestion operation, not a dependency of the request path.

### 5.1 Manual seasonal Wiki ingestion

Seasonal Wiki quests are a separate `WikiManual` source, never an overlay on
TarkovDev tasks. An authenticated administrator supplies one allowed EFT Wiki
quest URL. The backend uses the same host's supported MediaWiki `api.php`,
performs a sequential bounded BFS over only semantic quest-relation fields, and
stores an expiring normalized preview. A stable questline identity derived from
the canonical seed page scopes deterministic re-import without deleting other
seasonal questlines. Approval imports that immutable preview atomically into
separate seasonal tables. A database feature flag controls public visibility and
defaults off; import never enables it. When enabled, a public read service selects
the most recently completed successful `WikiManual` questline deterministically
as the single current dataset and returns only normalized graph/detail fields from
PostgreSQL. Older keyed rows may remain as harmless storage history, but they are
not selectable, editable, or publicly browsable. No active-questline key or
historical selector is part of the product. Public requests never contact the Wiki.

Related-quest parsing is label-driven. `Previous` reverses toward the current
page, ordinary `Leads to`/`Next` links remain normal, and `Other choices` marks
an alternative choice. Reciprocal choice annotations are reconciled with the
direction supplied by `Previous`/`Leads to`, so alternatives do not create a
two-node cycle. Multiple `Previous` links in one Wiki field are preserved as
alternative incoming source relations; this ingestion layer does not interpret
them as an AND prerequisite group.

The frontend fetches the safe public feature state once at bootstrap. The
Seasonal Questline entry is conditioned only on that flag and is deliberately
independent of the item-data game mode. Its React Flow view uses the same wheel,
selection, and right-side detail interaction as acquisition graphs. `Choice`
edges have a labelled amber treatment, `Success` uses a labelled muted-green
treatment, and `Failure` remains explicitly labelled; normal edges retain the
base styling.

The imported Wiki graph remains immutable source evidence. Authenticated admin
corrections are stored in separate edge, node, and layout override tables. A
single effective-graph service combines the selected imported questline with
those overrides for both the public endpoint and the Admin Seasonal Questline
Editor. Edge overrides can hide a source relation or add a manual relation;
layout overrides provide optional node coordinates; node overrides provide an
optional existing-trader mapping. Removing an override restores the imported
value without re-crawling or rewriting the Wiki rows. Editor mutations require
the existing admin session and CSRF boundary and never change the visibility
feature flag.

### 6. Typed generalized acquisition persistence (Redesign Phase 1)

Keep `TraderOffers` for money sales and barters, and add typed craft and task
item-reward tables. This is simpler than a generic acquisition parent because
the sources have different identities, owners, and children. Every method points
to the shared `Items` table, so multiple trader, craft, and task branches can
converge on one item without losing source meaning.

Trader task links are nullable for normal acquisitions. Barters and crafts use
their upstream IDs. Money sales have no upstream ID; the old six-field unique
key is now a non-unique lookup because current live data has four collisions.
Ambiguous money rows and task reward/start rows are future ownership-set
reconciliation units. Mutable price, quantity, limit, restock, and source array
position are not identities. Existing quest-gated `TraderOffers` and internal
IDs are preserved by the migration.

Barter costs and craft inputs are normalized child rows. Hideout stations retain
only identity and display name. Task reward state distinguishes `Start` from
`Finish`. Task objectives retain task-scoped ID/type plus raw JSONB for their 20
proven variants. None of these relations changes `TaskPrerequisites` or creates
quest graph edges. See DATABASE.md and ACQUISITION_DATA_SOURCES.md.

Redesign Phase 2 now populates this model transactionally. Money sales are a
complete mode-owned set and are replaced on each changed successful snapshot;
their internal IDs are not stable acquisition identifiers. Barters and crafts
reconcile by mode-scoped upstream ID, with their owned costs/inputs replaced.
Start/finish rewards are replaced as task-owned sets, while objectives reconcile
by task-scoped objective ID and retain canonical JSONB. All references resolve
before persistence, and all writes share the existing advisory lock and database
transaction. Public endpoints still select quest-gated trader offers only.

Redesign Phase 3 adds a read-only generalized acquisition projection beside the
compatibility unlock endpoints. Item search reports total acquisition-method and
quest-path counts while retaining `questGatedUnlockCount` for legacy clients.
The acquisition endpoint reads offers, crafts, and task rewards from
one repeatable-read snapshot using bounded set queries; costs, inputs, station,
trader, item, and task summaries are projected without per-row database calls.

Barter and craft public references use their upstream IDs. Sales and task reward
rows have no collision-free source identity, so their prefixed references are
explicitly scoped to the current persisted snapshot and may change after a
successful replacement sync. The endpoint exposes quest roots but does not call
the prerequisite graph engine.

Redesign Phase 4 adds a separate single-method acquisition graph query. It
resolves the same public method ID and, inside one repeatable-read transaction,
reuses `PrerequisiteGraphBuilder` for the method's task unlock or source task.
Quest metadata is loaded in bounded batches, including raw typed objective JSON.
Trader/craft acquisition nodes carry commerce/recipe metadata; reward and start
methods connect their real source quest directly to the one selected item node.
Explicit semantic edges prevent costs, inputs, additional gates, and objectives
from being mistaken for quest prerequisites. The old `unlock-path` service and
DTO remain independent and unchanged.

Redesign Phase 5 makes those generalized routes the active frontend flow. The
React client loads acquisition methods after item selection, chooses the first
backend-ordered method by default, and requests one acquisition graph at a
time. XYFlow renders backend nodes and semantic edges without reconstructing
domain relationships. A deterministic vertical barycenter layout uses backend
quest depths for layers, while method switching preserves the selected item and
clears pinned quest details. The legacy unlock UI components remain available
only for compatibility tests and are no longer part of the main application.

Structured assembled-weapon acquisition extends only the trader-offer read path.
`ItemPresets` records the source's preset item to base weapon relation while the
offer continues to reference its actual produced preset. Public methods retain
the selected base item separately from `producedItem` and disclose
`selectedItemRelation: AssembledPreset`; no synthetic offer or quest edge is
created. Search counts use the same relation, and attachments never inherit the
preset's offer.

### 7. Additional availability gates are separate facts (Phase 1.5)

Persist global-variable conditions and dialogue conditions in typed relational
tables, with a dialogue/trader join. Their condition IDs are source identifiers;
variable IDs remain opaque. No semantic variable registry or inferred quest
relationship belongs in the MVP.

Only TaskPrerequisites supplies quest DAG edges. Load additional conditions for
the target and each ancestor as separate availability metadata. The eventual
API/detail panel must disclose their presence and mark the path as partial with
additional gates, even if the quest DAG has no edges. Do not claim player
availability, name unknown counters, or invent dialogue steps.

Phase 5 exposes these conditions for unlock options; Phase 6 exposes them for
every reachable graph task, with partial-graph metadata in API_CONTRACTS.md.
Matching UI wording remains required when the frontend is implemented. No remaining
Phase 1.5 data-model blocker prevents Phase 2; full-dataset uniqueness and unknown
gate meanings are handled by the explicit reconciliation and disclosure policies.

## Suggested backend structure

```text
backend/
  src/
    EftUnlock.Api/
    EftUnlock.Application/
    EftUnlock.Domain/
    EftUnlock.Infrastructure/
  tests/
    EftUnlock.Domain.Tests/
    EftUnlock.Infrastructure.Tests/
    EftUnlock.Api.Tests/
```

A simpler two-project solution is acceptable if it remains clean.
Do not create layers only for appearance.

## Suggested frontend structure

```text
frontend/
  src/
    api/
    components/
    features/
      item-search/
      unlock-graph/
      quest-details/
    pages/
    types/
```

## Caching

Good cache candidates:

- item search results,
- unlock options per item,
- final unlock graph per offer/task.

Cache is invalidated after successful synchronization.

MVP can use `IMemoryCache`.
Redis is unnecessary until scale requires distributed cache.
