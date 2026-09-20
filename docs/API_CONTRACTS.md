# Public API Contracts

These contracts are our application API.
They are intentionally independent from the upstream Tarkov API shape.

Exact URLs can change during implementation, but behavior should remain stable.

## GET /api/items

Search target items.

Phase 5 implements this route and `unlock-options`; Phase 6 implements
`unlock-path`. Other routes remain planned. Public reads use only the local regular-mode database.
All internal IDs are positive decimal strings; `tarkovId` is the upstream ID.

Query:

```text
?search=m80&limit=20
```

Response:

```json
{
  "items": [
    {
      "id": "internal-or-public-id",
      "tarkovId": "upstream-id",
      "name": "7.62x51mm M80",
      "shortName": "M80",
      "iconUrl": "https://...",
      "questGatedUnlockCount": 2
    }
  ]
}
```

The endpoint may eventually filter to only items with quest-gated trader offers.

`search` is required, trimmed, and must contain 1–100 characters. Matching is a
case-insensitive literal substring of the item name; `%`, `_`, and backslash are
not wildcard syntax. `limit` defaults to 20 and must be an integer from 1 to 50.
Invalid input returns 400 Problem Details. Results sort by lowercase name using
PostgreSQL C collation, then original name with C collation, then internal ID.
No matches return 200 with `items: []`. Items with zero unlocks remain searchable.

`questGatedUnlockCount` is the number of distinct offers for this item with a known
task unlock, matching the choices returned by `unlock-options`. It is zero when
there are no supported quest-gated offers; quest reward items do not contribute.

## GET /api/items/{itemId}/unlock-options

Returns trader offers for the item that have a known task unlock.

```json
{
  "item": {
    "id": "...",
    "tarkovId": "...",
    "name": "...",
    "shortName": null,
    "iconUrl": null
  },
  "unlockOptions": [
    {
      "offerId": "...",
      "sourceType": "MoneySale",
      "externalOfferId": null,
      "trader": {
        "id": "...",
        "tarkovId": "...",
        "name": "Peacekeeper"
      },
      "loyaltyLevel": 4,
      "buyLimit": 120,
      "currencyItem": {
        "id": "...",
        "tarkovId": "...",
        "name": "Dollars",
        "shortName": "USD",
        "iconUrl": null
      },
      "unlockTask": {
        "id": "...",
        "tarkovId": "...",
        "name": "Example Task",
        "minPlayerLevel": 25,
        "wikiUrl": null,
        "additionalRequirements": {
          "hasAdditionalGates": true,
          "globalVariableRequirements": [
            {
              "sourceConditionId": "condition-id",
              "variableId": "opaque-variable-id",
              "compareMethod": ">=",
              "value": 5
            }
          ],
          "dialogueRequirements": [
            {
              "sourceConditionId": "dialogue-condition-id",
              "traders": [
                { "id": "...", "tarkovId": "...", "name": "Therapist" }
              ]
            }
          ]
        }
      }
    }
  ]
}
```

Phase 5 replaces the historical `offerKind` placeholder with `sourceType`, whose
values are exactly `MoneySale` and `Barter`, as established by Phases 2–4.
`offerId` is the internal persisted option ID for later graph selection. Money
options retain the six-field identity in DATABASE.md; no upstream money-offer ID
is invented. `externalOfferId` is null for money sales and the upstream ID for
barters. `currencyItem` is an item summary for money sales and null for barters.
`loyaltyLevel` exposes MinTraderLevel; nullable `buyLimit` remains metadata.
One row is returned per persisted option, including distinct barter IDs. Surviving
keys retain offer IDs, but removed IDs have no permanent bookmark guarantee.

Options sort by trader name (C collation), trader ID, loyalty level, source type
(persisted string order), and offer ID. Additional conditions sort by condition ID
(C collation); dialogue traders sort by name (C collation) and internal ID.

`additionalRequirements` discloses only the selected unlock task's additional
availability gates. Arrays are always present, including empty arrays. Empty
dialogue trader lists do not remove their condition. Variable IDs, comparators,
and decimal values are copied without interpretation. Dialogue trader references
do not describe an exact interaction or AND/OR semantics. These conditions are
not prerequisite edges. `hasAdditionalGates: false` does not establish player
availability or the absence of gates on ancestors. No complete path or prerequisite
graph is returned; ancestor disclosure accompanies later graph work.

Known items with no options return 200 with `unlockOptions: []`; unknown regular
items return 404. Malformed/nonpositive item IDs return 400. Both routes return
503 if there are no local regular-mode items yet. Errors use Problem Details.

## GET /api/items/{itemId}/unlock-path

Implemented in Phase 6. `offerId` is the positive decimal internal option ID
returned by Phase 5, for either source type. It must belong to this regular-mode
item. When omitted, a sole option is selected; multiple options return 400.
An unknown item, absent option, option belonging to another item, or item with no
options returns 404. Malformed/nonpositive IDs return 400. An uninitialized local
dataset returns 503. Errors use Problem Details. Cycles alone do not fail a request.

Example:

```text
GET /api/items/{itemId}/unlock-path?offerId={offerId}
```

Response:

```json
{
  "item": {
    "id": "...",
    "name": "7.62x51mm M80",
    "iconUrl": "https://..."
  },
  "offer": {
    "id": "...",
    "trader": {
      "id": "...",
      "name": "Peacekeeper"
    },
    "loyaltyLevel": 4,
    "buyLimit": 120
  },
  "unlockTask": {
    "id": "...",
    "name": "Target Quest"
  },
  "graph": {
    "nodes": [
      {
        "id": "...",
        "name": "Quest A",
        "minPlayerLevel": 25,
        "trader": {
          "id": "...",
          "name": "Peacekeeper"
        },
        "traderRequirements": [
          {
            "type": "reputation",
            "compareMethod": ">=",
            "value": 0.3,
            "trader": {
              "id": "...",
              "name": "Peacekeeper"
            }
          }
        ],
        "wikiUrl": "https://...",
        "dependencyDepth": 2,
        "isUnlockTask": false
      }
    ],
    "edges": [
      {
        "fromTaskId": "...",
        "toTaskId": "...",
        "requiredStatuses": ["complete"]
      }
    ]
  }
}
```

`dependencyDepth` is the longest prerequisite-path distance from the target
quest (target = 0); shared ancestors take the maximum across all paths, as defined
in `GRAPH_SPEC.md`. MVP edges have no requirement grouping field.

Phase 6 extends the illustrative response above as follows:

- `item` is the full Phase 5 ItemSummary (`id`, `tarkovId`, `name`, `shortName`, `iconUrl`).
- `offer.id` equals the selected Phase 5 `offerId`; offer context also includes
  `sourceType`, nullable `externalOfferId`, and `currencyItem` with the same meaning
  as in unlock-options. A barter has its upstream ID; a money sale does not.
- `unlockTask` uses the Phase 5 UnlockTaskSummary, including `tarkovId`,
  `minPlayerLevel`, `wikiUrl`, and `additionalRequirements` for the target.
- Every graph node includes `tarkovId`, `hasTraderRequirements`, and
  `additionalRequirements` using the Phase 5 gate shape. This includes ancestors.
  Trader requirements also include nullable `sourceRequirementId`. Every trader
  summary includes its internal `id`, `tarkovId`, and name; task owner may be null.
- `graph.metadata` contains `hasAdditionalGates`, `isPartial`, and
  `skippedCycleEdgeCount`. Additional gates anywhere in the reachable graph make
  `hasAdditionalGates` and `isPartial` true. A skipped cycle also makes `isPartial`
  true. False is not a claim of player availability or a generic quest guide.

Only explicit TaskPrerequisites form edges, directed prerequisite -> dependent.
Status arrays are preserved in source order, including `active` and `failed`;
they are not rewritten to completion requirements. Trader requirements and opaque
variable/dialogue gates are metadata, never edges or inferred quest relationships.

Nodes sort by dependencyDepth descending, then numeric internal task ID. Edges
sort by numeric fromTaskId, then numeric toTaskId. Traversal visits prerequisites
by numeric task ID so cycle-edge selection is deterministic. Trader requirements
sort by internal requirement ID; additional gates and dialogue traders retain the
Phase 5 ordering. No visual positions or player progress state are returned.

## GET /api/tasks/{taskId}/graph

Useful for directly searching/inspecting a quest later.

MVP implementation is optional unless needed by the frontend.

## GET /api/data/status

Response:

```json
{
  "lastSuccessfulSyncAt": "2026-09-20T00:00:00Z",
  "gameMode": "regular",
  "sourceHash": "...",
  "dataReady": true
}
```

## POST /api/admin/sync

Protected endpoint.

Internal/admin protection is required in production even though MVP has no
end-user authentication or user accounts.

Triggers a synchronization job.

Do not expose an unauthenticated destructive/admin endpoint in production.

## Errors

Use consistent Problem Details (`application/problem+json`) where practical.

Examples:

- 400 invalid request / ambiguous required selection
- 404 item/task/offer not found
- 409 sync already running
- 503 local data not initialized
