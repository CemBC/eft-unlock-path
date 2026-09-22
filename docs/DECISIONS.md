# Architecture Decisions

## Quest presentation from structured source (2026-09-22)

Use an additive typed presentation layer over existing objective JSONB and
relational quest requirements. Preserve raw source types and nested groups;
unknown variable/dialogue semantics have no guessed human label. Zero minimum
level remains stored source data but is null in generalized public semantics.
Resolve map and target names from transactionally captured maps/localization
snapshots using a bounded server-side JSONB projection. This is display metadata,
not a new map domain or quest relationship, so no schema migration is required.
Snapshot fingerprint v3 includes both new documents. Public reads stay local.
See the source coverage matrix in `QUEST_SEMANTICS_AUDIT.md` for accepted gaps.

## ADR-001 — Use json.tarkov.dev for production game data

Status: Accepted

Use static JSON endpoints instead of the legacy GraphQL API.

Rationale:

- current TarkovTracker architecture uses static JSON,
- references are easy to normalize into our DB,
- static data suits scheduled synchronization,
- production does not need GraphQL query flexibility.

## ADR-002 — No direct frontend upstream calls

Status: Accepted

Frontend calls our backend only.

## ADR-003 — Normalized DB + raw JSONB snapshots

Status: Accepted

Operational graph/search queries use relational tables.
Raw source envelopes are retained separately for diagnostics.
Operational relations use JSONB only with a demonstrated need; prerequisite
statuses use PostgreSQL `text[]`.

## ADR-004 — TraderOffer unifies money sales and item barters

Status: Accepted

For this product, the key behavior is:

- the trader gives an item,
- the offer may be quest-gated.

The cost side can contain currency or items.

Do not split sale/barter into separate graph concepts unless real product behavior requires it.

## ADR-005 — Quest requirements shown in side panel for MVP

Status: Accepted

Player-level and trader-level/reputation requirements are metadata on a quest node.

MVP graph layout is based primarily on dependency topology.
Requirement axes/level bands are future enhancements.

## ADR-006 — Daily synchronization

Status: Accepted

24-hour sync plus manual post-patch sync is sufficient for static unlock/quest data.

## ADR-007 — No user accounts in MVP

Status: Accepted

Progress tracking is not required to solve the core problem.
MVP has no end-user authentication. Internal/admin operations may use protection
such as an admin secret, and must be protected in production.

## ADR-008 ? Reconcile an MVP unlock-option catalog

Status: Superseded in part by ADR-010 (Redesign Phase 1, 2026-09-21)

Money-sale source rows have no offer ID. The retained sample yields three gated
rows, three distinct (GameMode, OfferedItem, Trader, MinTraderLevel, TaskUnlock,
CurrencyItem) keys, and zero collisions. This is not proof for the original full
capture or future revisions; see DATA_SOURCES.md for coverage.

Use that tuple as an application key and a partial unique index for money sales.
Coalesce same-key source rows into one unlock option; keep BuyLimit only on
agreement, otherwise null plus a diagnostic. Never key on mutable commerce
values. Barters reconcile by mode/source ID. Upsert surviving keys, delete absent
keys transactionally, and preserve raw envelopes. Source-ID changes need no
inferred continuity. Offer IDs are not permanent bookmarks after removal.

Persist only quest-gated offers with a required TaskUnlockId. Keep SourceType,
one OfferedItemId, money CurrencyItemId, barter ExternalOfferId and nullable
BuyLimit. Omit costs/reward tables, prices and output quantities. This preserves
the unlock behavior without introducing commerce reconciliation or history.

Rejected alternatives: full-row hashes/array indexes cause needless identity
churn; price/limit keys confuse commerce changes with unlock choices; replacing
all offer rows churns every public offerId; tracking every source transaction
adds complexity without serving the product. The chosen key may merge distinct
commerce rows, intentionally, while preserving distinct money unlock tuples and
barter source IDs.

ADR-010 replaces the quest-gated-only persistence scope and money-sale unique
constraint after the full live acquisition capture proved ungated collisions.
Redesign Phase 2 now ingests generalized acquisitions. The public API retains
the older quest-gated contract until Redesign Phase 3 changes it.

## ADR-009 ? Preserve additional gates without interpreting them

Status: Accepted (Phase 1.5, 2026-09-20)

Use TaskGlobalVariableRequirements for task FK, source condition ID, variableId,
compareMethod and numeric value. Use TaskDialogueRequirements for task FK and
source condition ID, with TaskDialogueRequirementTraders for FK-backed trader
references. Scope condition uniqueness by task within each type. DATABASE.md
specifies nullability, indexes, ownership and deletion behavior.

No variable definitions, inferred contributing tasks, dialogue steps, or AND/OR
semantics are invented. Additional gates never become DAG edges. Preserve and
disclose them for targets and ancestors separately; a quest DAG alone is a
partial availability view. Unknown requirement types or malformed facts fail
candidate validation rather than being silently dropped. Existing API examples
need a later gate-metadata extension before API/UI delivery, but this does not
block Phase 2. No EF entities, migrations or application behavior are introduced
by this decision pass.

## ADR-010 — Use parallel typed acquisition tables

Status: Accepted (Redesign Phase 1, 2026-09-21)

Evolve `TraderOffers` in place for normal and quest-gated sales/barters, and add
parallel `Crafts`, `TaskItemRewards`, and `TaskObjectives` tables. A generic
acquisition parent was rejected because its types do not share upstream identity
or child ownership rules and it would add a join without eliminating typed data.
Separate sale and barter tables were also rejected because their existing shared
trader/output/gate model and deployed offer IDs are useful compatibility points.

`TaskUnlockId` becomes nullable. The barter ID and craft ID remain mode-scoped
unique upstream identities. The former money-sale natural-key index becomes
non-unique because the current regular snapshot contains four ungated collision
groups. Money rows have internal PKs but no claimed external identity; later sync
will reconcile ambiguous rows as a complete owner set without price, buy limit,
restock amount, or array position as identity.

Barter costs and craft inputs are owned rows with numeric quantities. A minimal
hideout-station table supports craft display. Start and finish task item rows use
an explicit reward state and deliberately have no child natural key; duplicate
same-item rows are valid and later reconciliation replaces the owning task/state
set. Objectives use unique `(TaskId, ObjectiveId)`, a type discriminator, and a
JSONB variant payload. JSONB is justified here by 20 current polymorphic shapes.

Owned costs/inputs/objectives/rewards cascade only from their owner. References
to shared items, tasks, traders, and stations restrict deletion. The prerequisite
DAG and every existing task-requirement table remain unchanged.

## ADR-011 — Replace identity-less acquisition children as owned sets

Status: Accepted (Redesign Phase 2, 2026-09-21)

Fetch ten regular-mode documents: the existing task/item/trader/barter base and
English documents plus crafts, hideout stations, and hideout English. Validate
and map every reference before entering the persistence transaction.

Money sales expose no source ID, and live data contains collisions under every
available immutable-looking tuple. Replace the complete regular-mode money-sale
set on each changed successful snapshot in deterministic source-fact order.
Preserve every row, including exact or logical duplicates. Price, limits,
restock, and array position remain mutable facts rather than identity. Internal
money IDs may change and must not become redesigned public identifiers.

Barters and crafts reconcile by `(GameMode, ExternalId)` and retain their parent
IDs; replace their complete cost/input child sets. Craft edition restrictions are
retained as source metadata. Replace task item rewards as the complete mode-owned
collection, collapsing only exact public-object duplicates within one task/state
and preserving explicit Start versus Finish state. Objectives reconcile by `(TaskId, ObjectiveId)` and store a
canonical, recursively property-sorted JSONB object without changing JSON value
types. Hideout stations are limited to those referenced by current crafts.

All generalized acquisition writes, snapshots, and successful SyncRun metadata
commit in the existing single transaction under the PostgreSQL advisory lock.
Delete owned rows and stale acquisition parents before stale shared entities.
Missing item/trader/task/station references invalidate the candidate; no
placeholder entities are created. Existing prerequisite and additional-gate
mapping remains authoritative and unchanged.

## ADR-012 — Use typed acquisition responses and source-aware public references

Status: Accepted (Redesign Phase 3, 2026-09-21)

Add `GET /api/items/{itemId}/acquisition-methods` alongside the compatibility
unlock routes. Its OpenAPI discriminator separates TraderSale, TraderBarter,
Craft, QuestCompletionReward, and QuestStartItem metadata. Costs and inputs stay
typed acquisition requirements. Nullable `taskUnlock` on trader/craft methods
and required `sourceTask` on reward methods identify the task that a later graph
request must traverse without computing that graph in this phase.

Use `barter:{ExternalOfferId}` and `craft:{ExternalCraftId}` for upstream-backed
public references. Money sales and task item rewards have no collision-free
upstream child IDs, so expose `sale:{rowId}`, `finish:{rowId}`, and `start:{rowId}`
as opaque current-snapshot references. These prefixes deliberately distinguish
server references from source IDs; documentation makes their replacement-sync
limits explicit. Mutable commerce values and array positions remain excluded.

Search adds `acquisitionMethodCount` and `questPathCount`. The latter counts
methods with a quest root, not prerequisite nodes. Keep `questGatedUnlockCount`,
`unlock-options`, and `unlock-path` unchanged for frontend compatibility until
later redesign phases adopt generalized acquisition selection and graphing.

## ADR-013 — Resolve one typed acquisition path with semantic graph edges

Status: Accepted (Redesign Phase 4, 2026-09-21)

Add `GET /api/items/{itemId}/acquisition-path?methodId=...` without changing
`unlock-path`. Resolve the Phase 3 method ID inside a repeatable-read transaction
and reuse `PrerequisiteGraphBuilder` for a non-null task unlock or reward source
task. The endpoint handles one acquisition branch; combined item graphs remain
frontend/later-contract work.

Use explicit Item, Quest, TraderSale, TraderBarter, and Craft graph nodes. A
trader/craft method has `QuestUnlocksAcquisition` and
`AcquisitionProducesItem` terminal edges when quest gated, or only the latter
when ungated. Completion and start methods avoid synthetic acquisition nodes:
their owning task connects directly to the item through `QuestRewardsItem` or
`QuestProvidesStartItem`. The selected typed method in the response preserves
the acquisition meaning and quantity.

Quest prerequisite edges, longest-path depths, shared-node behavior, cycle
skipping, statuses, and task requirement metadata remain authoritative. Raw
objective JSON is exposed as quest metadata without interpretation. Graph IDs
use deterministic typed prefixes, and the selected item appears once. Numeric
depths preserve quest root 0; terminal acquisition/item depths follow the
documented Phase 4 convention and are layout hints rather than coordinates.
