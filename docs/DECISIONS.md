# Architecture Decisions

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

Status: Accepted (Phase 1.5, 2026-09-20)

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
