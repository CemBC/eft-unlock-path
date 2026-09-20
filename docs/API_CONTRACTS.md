# Public API Contracts

These contracts are our application API.
They are intentionally independent from the upstream Tarkov API shape.

The implemented public routes below are described by the generated OpenAPI v1
document at `GET /openapi/v1.json` (OpenAPI 3.1). Generation does not access the
database or upstream HTTP. No persistence entities are response models.

JSON uses camelCase and explicit nulls. All DTO properties are present, including
nullable fields and empty arrays. Numeric values are JSON numbers; internal IDs
are positive decimal strings. `sourceType` is exactly `MoneySale` or `Barter`.
No timestamps are currently exposed by the implemented routes.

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

Repeated `search` or `limit` parameters are invalid. Repeated `offerId` parameters
on unlock-path are also invalid. Optional offer selection behavior is unchanged:
omitting offerId is valid only when exactly one option exists.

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

This route remains unimplemented; use item unlock-path for the MVP.

## GET /api/data/status

Planned for later data-readiness work; not exposed in Phase 7.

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

Deferred to Phase 10; not exposed in Phase 7.

Protected endpoint.

Internal/admin protection is required in production even though MVP has no
end-user authentication or user accounts.

Triggers a synchronization job.

Do not expose an unauthenticated destructive/admin endpoint in production.

## Errors

All handled errors use `application/problem+json` with these required fields:

```json
{
  "type": "about:blank",
  "title": "Invalid offer ID",
  "status": 400,
  "code": "invalid_offer_id"
}
```

`code` is the machine-readable extension; clients should not parse title text.
Errors never include stack traces, SQL, connection strings, upstream payloads,
or internal exception messages. Unexpected failures are sanitized in Development
and Production alike. There is no end-user authentication.

| Status | Code | Meaning |
|---|---|---|
| 400 | `invalid_search` | Missing, blank, oversized or repeated search |
| 400 | `invalid_limit` | Invalid, out-of-range or repeated limit |
| 400 | `invalid_item_id` | Malformed, nonpositive or overflowing item ID |
| 400 | `invalid_offer_id` | Malformed, nonpositive, overflowing or repeated offer ID |
| 400 | `offer_selection_required` | Multiple options and no offerId |
| 400 | `invalid_request` | Framework-rejected malformed request |
| 404 | `item_not_found` | Item absent from regular-mode data |
| 404 | `unlock_option_not_found` | Option absent or not associated with the selected item |
| 404 | `route_not_found` | No matching route |
| 405 | `method_not_allowed` | Unsupported HTTP method |
| 500 | `internal_error` | Unexpected server failure; no internal detail returned |
| 503 | `data_not_initialized` | No regular-mode items have been imported |

Other bodyless framework errors use the same shape with `request_failed`.
Caller-aborted requests do not receive a fabricated error body.

## GET /health/live

Returns 200 `text/plain` with `Healthy`. This is process liveness only, independent
of PostgreSQL and json.tarkov.dev. No new readiness probe is introduced in Phase 7;
database/data readiness and last-successful-sync health belong to Phase 10.

## CORS

`Cors:AllowedOrigins` lists explicit HTTP(S) origins. It defaults to an empty list
(no cross-origin access). Configured origins may make GET requests; credentials
are never enabled. Wildcards, credentials embedded in URLs, paths, query strings,
and fragments are rejected. Same-origin requests do not require CORS permission.

Internal offer IDs remain the documented public identifiers. This is acceptable
for the public catalog: they uniquely resolve persisted options and contain no
secret. IDs survive while their reconciliation keys survive, and are not promised
to persist across database replacement or removal. Barter external IDs remain
metadata; both source types round-trip via Phase 5 offerId to Phase 6 offer.id.
## Operational endpoints

### `GET /health/live`

Returns plain-text `Healthy` when the process can serve requests. It deliberately
does not contact PostgreSQL or `json.tarkov.dev`.

### `GET /health/ready`

Checks PostgreSQL connectivity and confirms that regular-mode data from at least
one successful or unchanged sync is present. It never checks the upstream API.
Returns `200` when ready and `503` otherwise:

```json
{
  "status": "Healthy",
  "databaseAvailable": true,
  "dataReady": true,
  "lastSuccessfulSyncAt": "2026-09-21T12:00:00Z"
}
```

`lastSuccessfulSyncAt` is nullable for a migrated database with no successful
sync. Public item endpoints continue to return the existing sanitized
`data_not_initialized` problem until data is available.

### `POST /api/admin/sync`

Triggers the existing transactional synchronization pipeline. This is an
operator endpoint, separate from the public product API. Send the configured
secret in `X-Admin-Token`. A successful run returns its persisted sync-run ID and
`Succeeded` or `Unchanged`. Responses use the normal problem shape for:

- `401 admin_unauthorized`
- `404 admin_sync_disabled`
- `409 sync_already_running`
- `429 rate_limit_exceeded`
- `503 sync_failed`

The response never contains the configured token, raw upstream payloads, SQL,
connection details, or internal exception text.
