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
