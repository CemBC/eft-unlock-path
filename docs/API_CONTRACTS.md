# Public API Contracts

These contracts are our application API.
They are intentionally independent from the upstream Tarkov API shape.

Exact URLs can change during implementation, but behavior should remain stable.

## GET /api/items

Search target items.

Query:

```text
?search=m80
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

`questGatedUnlockCount` is the number of distinct offers for this item with a known
task unlock, matching the choices returned by `unlock-options`. It is zero when
there are no supported quest-gated offers; quest reward items do not contribute.

## GET /api/items/{itemId}/unlock-options

Returns trader offers for the item that have a known task unlock.

```json
{
  "item": {
    "id": "...",
    "name": "..."
  },
  "unlockOptions": [
    {
      "offerId": "...",
      "trader": {
        "id": "...",
        "name": "Peacekeeper"
      },
      "loyaltyLevel": 4,
      "buyLimit": 120,
      "offerKind": "money-or-barter",
      "unlockTask": {
        "id": "...",
        "name": "Example Task"
      }
    }
  ]
}
```

`offerKind` should only become more specific after real fixtures support a reliable distinction.

## GET /api/items/{itemId}/unlock-path

May accept an `offerId` when multiple quest-gated offers exist.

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
