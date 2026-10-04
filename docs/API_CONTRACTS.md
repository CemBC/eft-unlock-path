# Public API Contracts

## Item Browser

`GET /api/items/browser` reads normalized mode-owned item statistics.

Required query parameter `category` accepts `all`, `ammo`, `armor-plates`,
`wearable-armor`, `helmets`, `headphones`, `weapons`, `weapon-mods`, `medical`,
`food-drink`, `keys`, `backpacks`, `containers`, `barter-items`, or `other`.
`gameMode` is optional and follows the existing default/validation semantics.

Common optional parameters are `search`, `sort`, and `direction`. Card categories
also accept `page` and `pageSize` (default 20, maximum 50). Comparison categories
(`ammo`, `armor-plates`, `wearable-armor`, `helmets`, `headphones`, and
`backpacks`) ignore pagination and return all matches with
`presentation: comparison`. Current UI filters are Ammo caliber plus
damage/penetration/armor-damage ranges, armor-class ranges, Wearable Armor type,
and Backpack capacity range. Ammo caliber options are distinct, alphabetized,
and scoped to the selected game mode, category, and search text. Legacy typed
filter parameters remain accepted for API compatibility but are not exposed by
the simplified UI.

Food/Drink card sorting supports signed `energy` and `hydration`; Medical supports
HP resource, maximum heal per use, uses, and use time. These sorts run in SQL
before pagination. Stats expose derived `externalSize = width * height` and typed
medical/food effects classified only by numeric sign as `positive`, `negative`,
or `other` (zero/unknown direction).

The response contains `items`, `page`, `pageSize`, `totalItems`, `totalPages`,
available filter values, category-relevant stats, and batched
`hasAcquisitionData`/method/path counts. `hasAcquisitionData` is true when the
existing generalized acquisition model has at least one method for the item.

## Game mode parameter

All item, compatibility unlock, generalized acquisition, and acquisition-path
routes accept optional `gameMode` with exact values `regular`, `pvp-season`, or
`pve`. Omission defaults to `regular` for backward compatibility. Repeated or
unknown values return 400 `invalid_game_mode`. Item IDs and opaque acquisition
method IDs are scoped to the selected persisted mode and must not be reused after
switching modes.

`GET /api/items` also accepts optional exact `tarkovId` for cross-mode selection
resolution. It combines with the selected mode and returns the normal bounded
search response; invalid/repeated values return `invalid_tarkov_id`.

## Quest semantic presentation (2026-09-22)

Generalized `acquisition-path` quest nodes add `requirements`; each objective
adds `presentation`. Existing raw fields and legacy unlock endpoints remain.
Generalized task summaries and graph nodes expose non-positive minimum levels
as null; persisted source zero is not rewritten. Reward arrays are always
present and come from all owning-task TaskItemReward rows, not the selected method.

`requirements` contains nullable `minimumPlayerLevel`, `traderRequirements[]`
(kind/resolved/label/source), `prerequisiteQuests[]` (taskId/tarkovId/name and exact
requiredStatuses), and `additionalGates[]`. An unresolved gate is, for example:

```json
{"kind":"GlobalVariable","resolved":false,"label":null,"sourceConditionId":"source-condition-id","variableId":"source-variable-id","compareMethod":">=","value":5,"traders":[]}
```

Do not turn that predicate into English without resolved variable semantics.
Dialogue gates likewise remain unresolved; associated traders do not establish
the required conversation action. Sale/barter loyalty belongs to the acquisition,
never implicitly to the quest requirements.

`presentation` contains a nullable safe action `label`, a nullable source-localized
`instruction`, `isPartial`, numeric
`count`, nullable `optional`/`foundInRaid`, `shotType`, `distance`
(compareMethod/value), `bodyParts`, reference arrays `items`/`maps`/`targets`/
`weapons`/`notWearing`, nested `weaponModGroups`/`wearingGroups`, and `zoneIds`.
A reference is `{sourceId,name,resolved,item}`; name and item may be null.
Group nesting preserves source structure without inventing grouping semantics.
`constraints[]` preserves secondary `{field,value}` JSON data; `sourceFields[]`
and `unhandledFields[]` disclose presence and unsupported variants. Null/absent
source fields can be distinguished through sourceFields/rawPayload; empty arrays,
zero and false retain their actual values. Objectives are returned in their committed
source order. The localized instruction is presentation context (for example, a broad
"sell any items" target); it does not change objective semantics. A label is not a
complete walkthrough.

The new members are nullable/optional in compatibility clients; the current
query populates them for every quest/objective. Present malformed members are
rejected by frontend contract validation. No visual component changed here.
See [QUEST_SEMANTICS_AUDIT.md](QUEST_SEMANTICS_AUDIT.md) for source authority,
current examples, unresolved conditions and the completeness matrix.

These contracts are our application API.
They are intentionally independent from the upstream Tarkov API shape.

The implemented public routes below are described by the generated OpenAPI v1
document at `GET /openapi/v1.json` (OpenAPI 3.1). Generation does not access the
database or upstream HTTP. No persistence entities are response models.

JSON uses camelCase and explicit nulls. All DTO properties are present, including
nullable fields and empty arrays. Numeric values are JSON numbers; persisted
entity IDs are positive decimal strings. Generalized acquisition IDs use the
opaque prefixed form documented below. `sourceType` on the compatibility unlock
contract is exactly `MoneySale` or `Barter`. No timestamps are currently exposed.

## GET /api/items

Search target items.

Public reads use only the selected mode's local database rows and never fetch upstream.
All internal IDs are positive decimal strings; `tarkovId` is the upstream ID.

Query:

```text
?search=m80&category=ammo&limit=20&gameMode=pve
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
      "category": "ammo",
      "acquisitionMethodCount": 4,
      "questPathCount": 2,
      "questGatedUnlockCount": 2
    }
  ],
  "categories": ["ammo", "barter", "gun"]
}
```

`search` is optional, trimmed, and must contain at most 100 characters and 12
distinct normalized tokens. The default 20-item, first-page empty preview is
backend-curated for `ammo`, `ammoBox`, and `armor`; configured stable Tarkov IDs
are filtered through the selected mode's existing acquisition relations, followed
by deterministic eligible fallback items. `armorPlate` is dynamic and orders
eligible plates by armor class descending, durability descending, then name.
Other empty searches, including All, browse alphabetically. Search
normalizes case, repeated whitespace and punctuation separators, then ranks
exact names, contained phrases, all name tokens (including separated tokens),
and partial token matches by matched-token count. Name prefix, lowercase name,
original name and internal ID break ties. `%` and `_` do not act as SQL wildcards.
`category` is optional and must exactly match a persisted
upstream item type; it combines with text search. `categories` lists the distinct
available selected-mode categories for picker chips. `page` defaults to 1 and
must be 1-100. `pageSize` defaults to 20 and must be 1-50; legacy `limit` is an
alias and cannot be supplied together with `pageSize`. Browse pages retain
PostgreSQL C-collated name/ID order. Invalid input returns 400 Problem Details.
No matches return 200 with `items: []`. Items with zero acquisition methods
remain browseable through typed search and ordinary categories, but never occupy
a targeted curated empty-preview slot.

Repeated `search`, `category`, `limit`, `page`, `pageSize`, `gameMode`, or `tarkovId` parameters are invalid. Repeated `offerId` parameters
on unlock-path are also invalid. Optional offer selection behavior is unchanged:
omitting offerId is valid only when exactly one option exists.

`acquisitionMethodCount` counts persisted sales, barters, crafts, finish rewards,
and start items for the item, including trader offers whose produced assembled
weapon preset has the selected item as its structured base weapon.
`questPathCount` counts those methods with a quest
root: a non-null task unlock for trader/craft methods or the owning task for a
reward/start method. It counts methods, not prerequisite quest nodes.

`questGatedUnlockCount` remains a compatibility field. It is the number of
persisted trader offers for this item with a task unlock, matching the choices
returned by `unlock-options`. It is zero when there are no supported quest-gated
offers; crafts and task item rewards do not contribute.

## GET /api/items/{itemId}/acquisition-methods

Returns every supported persisted acquisition method for an item in the selected mode.
Known items with no methods return 200 with zero summary counts and an empty
`acquisitionMethods` array. Unknown items return 404. Malformed or nonpositive
item IDs return 400. An uninitialized local dataset returns 503.

The response uses an OpenAPI-documented discriminator named `type`:

- `TraderSale`
- `TraderBarter`
- `Craft`
- `QuestCompletionReward`
- `QuestStartItem`

Every method contains `id`, `itemId`, `itemName`, `producedItem`,
`selectedItemRelation`, and `hasQuestPath`. `itemId` / `itemName` always identify
the selected item. `producedItem` identifies the actual offer/craft/reward
product. `selectedItemRelation` is `Direct` when they are the same item and
`AssembledPreset` when a trader offer produces a structured weapon preset whose
base weapon is the selected item. Trader and
craft methods contain nullable `taskUnlock`; reward/start methods contain a
required `sourceTask`. These task summaries are the method's quest roots and
contain the persisted task ID, upstream Tarkov ID, localized name, optional
trader, minimum player level, and wiki URL. This route does not load or compute
prerequisite edges.

Identity rules are explicit:

- `barter:{externalBarterId}` and `craft:{externalCraftId}` use stable upstream IDs.
- `sale:{rowId}`, `finish:{rowId}`, and `start:{rowId}` are opaque references scoped
  to the current persisted snapshot. The source has no collision-free child ID
  for these rows, so clients must not treat them as permanent bookmarks across
  successful replacement syncs.
- Price, quantities, limits, restock values, and source array positions are never
  encoded as identity.

Type-specific fields are:

- `TraderSale`: trader, minimum trader level, currency item, price, output
  quantity, buy limit, restock amount, and nullable quest root.
- `TraderBarter`: external barter ID, trader, minimum trader level, output
  quantity, limits/restock metadata, costs with item summaries and quantities,
  and nullable quest root.
- `Craft`: external craft ID, output quantity, station summary and level,
  duration, `gameEditions[]`, inputs with item summaries and quantities, and
  nullable quest root. An empty edition list means the structured source does
  not restrict the recipe to named editions.
- `QuestCompletionReward`: `rewardState: "Finish"`, quantity, and the owning
  task as its non-null quest root.
- `QuestStartItem`: `rewardState: "Start"`, quantity, and the owning task as its
  non-null quest root.

Methods sort first by the type order above. Sales then sort by trader, level,
quest root, and snapshot reference; barters and crafts by external ID; reward
methods by task name, task Tarkov ID, and snapshot reference. Costs and inputs
sort by localized item name, item ID, and their owned-row ID. The ordering is
deterministic for a committed snapshot. Costs and inputs are acquisition
requirements and never quest prerequisite edges.

## GET /api/items/{itemId}/acquisition-path

Resolves exactly one generalized acquisition method:

```text
GET /api/items/{itemId}/acquisition-path?methodId={methodId}
```

`methodId` is required exactly once and must be an ID returned by
`acquisition-methods`. Malformed, missing, or repeated values return 400
`invalid_method_id`. An unknown method or a method belonging to another item
returns 404 `acquisition_method_not_found`; an unknown item returns
`item_not_found`. Resolution never reveals methods belonging to another item.

The response contains the selected item, the full typed acquisition method,
polymorphic `nodes`, semantic `edges`, and graph metadata. Node `nodeType` values
are `Item`, `Quest`, `TraderSale`, `TraderBarter`, and `Craft`. Node IDs use
`item:{itemId}`, `quest:{taskId}`, or `acquisition:{methodId}`.

Edge `type` values are:

- `QuestPrerequisite`
- `QuestUnlocksAcquisition`
- `AcquisitionProducesItem`
- `QuestRewardsItem`
- `QuestProvidesStartItem`

Only `QuestPrerequisite` edges carry nonempty `requiredStatuses`. Costs and craft
inputs remain typed acquisition-node metadata. Additional task gates and trader
requirements remain quest metadata and never create edges.

Trader sales, barters, and crafts with no task unlock return two nodes and one
edge: acquisition -> item. Their graph contains no quest node. When they have a
task unlock, the existing prerequisite DAG terminates at that unlock quest,
which connects to the acquisition node and then the item.

Completion rewards use prerequisite DAG -> source task -> item with
`QuestRewardsItem`. Start items use prerequisite DAG -> source task -> item with
`QuestProvidesStartItem`. Neither inserts a synthetic reward/acquisition node;
the response's selected method retains its type, state, and quantity.

Quest nodes reuse all existing graph metadata and additionally contain
`objectives[]`, `completionRewards[]`, and `startItems[]`. Each item grant has an
item summary and quantity; completion and start semantics stay separate. Each
objective exposes its task-scoped objective ID, type, raw JSON payload, and
`referencedItems[]` resolved from structured `items`/`questItem` IDs when those
IDs exist in the item catalog. JSON numbers, booleans, arrays, and objects remain
preserved. The API does not interpret the 20 polymorphic objective variants.

Quest dependency depths remain unchanged: root 0 and prerequisites 1+. A
quest-gated trader/craft acquisition is depth 1 and its item depth 2. A non-quest
acquisition is depth 0 and its item depth 1. A reward/start item is depth 1.
`metadata` reports `hasQuestPath`, `hasAdditionalGates`, `isPartial`, and
`skippedCycleEdgeCount`. Cycle edges are skipped exactly as in `unlock-path`.

This endpoint resolves one method only. A combined all-method item graph is not
part of Redesign Phase 4.

## GET /api/items/{itemId}/unlock-options

Returns trader offers for the item that have a known task unlock.
This is a compatibility endpoint in Redesign Phase 3; it is not redefined to
include crafts or task rewards. New clients should use `acquisition-methods` for
the generalized catalog.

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

Known items with no options return 200 with `unlockOptions: []`; items unknown in
the selected mode return 404. Malformed/nonpositive item IDs return 400. Both routes return
503 if there are no local items for the selected mode yet. Errors use Problem Details.

## GET /api/items/{itemId}/unlock-path

Implemented in Phase 6. `offerId` is the positive decimal internal option ID
returned by Phase 5, for either source type. It must belong to this selected-mode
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

Implemented as the protected, mode-aware operator endpoint documented below.

Internal/admin protection is required in production even though MVP has no
end-user authentication or user accounts. The private console has one configured
operator only; registration and account-management routes do not exist.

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
| 400 | `invalid_search` | Oversized or repeated search; missing or blank search browses items |
| 400 | `invalid_limit` | Invalid, out-of-range or repeated limit |
| 400 | `invalid_item_id` | Malformed, nonpositive or overflowing item ID |
| 400 | `invalid_offer_id` | Malformed, nonpositive, overflowing or repeated offer ID |
| 400 | `invalid_method_id` | Missing, malformed or repeated generalized acquisition method ID |
| 400 | `offer_selection_required` | Multiple options and no offerId |
| 400 | `invalid_request` | Framework-rejected malformed request |
| 400 | `invalid_game_mode` | Unknown or repeated gameMode |
| 400 | `invalid_tarkov_id` | Invalid or repeated exact Tarkov item ID |
| 404 | `item_not_found` | Item absent from the selected mode |
| 404 | `unlock_option_not_found` | Option absent or not associated with the selected item |
| 404 | `acquisition_method_not_found` | Method absent or not associated with the selected item |
| 404 | `route_not_found` | No matching route |
| 405 | `method_not_allowed` | Unsupported HTTP method |
| 500 | `internal_error` | Unexpected server failure; no internal detail returned |
| 503 | `data_not_initialized` | No items for the selected mode have been imported |

Other bodyless framework errors use the same shape with `request_failed`.
Caller-aborted requests do not receive a fabricated error body.

## GET /health/live

Returns 200 `text/plain` with `Healthy`. This is process liveness only, independent
of PostgreSQL and json.tarkov.dev. No new readiness probe is introduced in Phase 7;
database/data readiness and last-successful-sync health belong to Phase 10.

## CORS

`Cors:AllowedOrigins` lists explicit HTTP(S) origins. It defaults to an empty list
(no cross-origin access). Configured origins may make GET and POST requests with
credentials for the private admin cookie flow. Only `Accept`, `Content-Type`, and
`X-CSRF-TOKEN` are allowed request headers. Wildcards, credentials embedded in
URLs, paths, query strings, and fragments are rejected. Same-origin requests do
not require CORS permission.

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

Accepts optional `gameMode` (default `regular`) and confirms that mode's data from at least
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

### `POST /api/admin/sync?gameMode=...`

Triggers the existing transactional synchronization pipeline. This is an
operator endpoint, separate from the public product API. An authenticated Admin
Console session must send the CSRF double-submit token in `X-CSRF-TOKEN`.
The configured `X-Admin-Token` remains an emergency operational fallback and is
never used by frontend code. Omitted mode defaults to `regular`; a successful run
returns its persisted sync-run ID, mode, and `Succeeded` or `Unchanged`. Responses use the normal problem shape for:

- `401 admin_unauthorized`
- `404 admin_sync_disabled`
- `409 sync_already_running`
- `413 request_body_not_allowed`
- `429 rate_limit_exceeded`
- `503 sync_failed`

The response never contains the configured token, raw upstream payloads, SQL,
connection details, or internal exception text.
Rate-limited responses include a numeric `Retry-After` header when the limiter
provides one. The sync POST accepts no body.

### Admin authentication and status

- `GET /api/admin/auth/csrf` issues a 256-bit random double-submit token and a
  matching host-only HttpOnly cookie needed for login.
- `POST /api/admin/auth/login` verifies the one configured username and ASP.NET
  `PasswordHasher` hash. Every credential failure is `401 invalid_credentials`;
  the client is blocked after five failures in 15 minutes.
- `GET /api/admin/auth/me` requires the signed HttpOnly session cookie and returns
  the configured username, session expiry, and a rotated CSRF token.
- `POST /api/admin/auth/logout` requires the session and matching CSRF
  cookie/header pair, then expires both cookies.
- `GET /api/admin/status` requires the session and returns the latest status and
  latest successful completion for all three modes plus up to 12 recent runs.

The signed session expires after eight hours by default. Production cookies are
HttpOnly, Secure, `SameSite=Strict`, host-only, and never exposed through browser
storage. Admin responses use `Cache-Control: no-store`. There is no register,
invite, password reset, user-list, or account-management API.

### Seasonal Wiki preview and import

- `POST /api/admin/seasonal-wiki/preview` accepts `{ "startUrl": "..." }`,
  requires the admin session and CSRF token, and shares a dedicated seasonal
  admin limit of 20 preview/import requests per minute per trusted client. It
  returns an expiring `previewId`, derived
  `questlineKey`, normalized quests and edges, warnings, unresolved links,
  fetched/duplicate/duration crawl statistics, counts, and a content hash. It
  writes only the temporary preview record, never seasonal quest data.
  Edge `outcome` values are `Normal`, `Choice`, `Success`, or `Failure`; `Choice`
  is the source-backed `Other choices` branch, not a failure. Multiple incoming
  `Previous` links are returned as separate source relations and do not assert
  AND semantics.
- `POST /api/admin/seasonal-wiki/import` accepts `{ "previewId": "..." }`,
  requires the admin session and CSRF token and uses the same dedicated
  seasonal admin limit. It consumes the unexpired server-held preview and performs one
  atomic update/replace transaction scoped to the preview's questline identity.
  Previously keyed rows may remain stored, but the new successful import becomes
  the single current seasonal dataset; no historical selector is exposed. It does
  not crawl again or enable a public feature.

Wiki errors use sanitized codes including `unsupported_wiki_url`,
`wiki_fetch_failed`, `wiki_access_blocked`, `wiki_page_unrecognized`,
`wiki_crawl_limit_reached`, `wiki_response_too_large`, `wiki_preview_expired`,
and `wiki_preview_invalid`. Responses never contain raw HTML or stack traces.
Warnings report unresolved traders, unclassified/malformed relationship fields,
missing linked pages, and ambiguous choice direction without rejecting an
otherwise valid preview.

The seasonal bucket does not change public, login, sync, or graph-editor
protection. A rejected preview/import returns 429 Problem Details with code
`seasonal_admin_rate_limit_exceeded`, a `Retry-After` header when available,
and a seasonal-specific safe message.

### Seasonal Questline feature state

- `GET /api/admin/settings/seasonal-questline` returns `enabled`,
  `hasImportedData`, and `updatedAt` to the authenticated administrator.
- `PUT /api/admin/settings/seasonal-questline` accepts `{ "enabled": true }`,
  requires CSRF, and rejects enablement with
  `seasonal_questline_data_required` until a successful imported dataset exists.
  Disabling affects visibility only and preserves imported data.
- `GET /api/features` is public and returns only
  `{ "seasonalQuestline": false }` (or true). It exposes no admin metadata.
- `GET /api/seasonal-questline` is a public, rate-limited PostgreSQL read. While
  the flag is inactive, or if a usable successful import is absent, it returns a
  sanitized `404 seasonal_questline_unavailable`. When active it returns the
  deterministic current questline identity/name, `WikiManual` source, normalized
  effective quests (`id`, name, nullable resolved trader and image, objectives,
  requirements, rewards with optional safely matched item name/short name/image, source URL,
  and optional saved position), and directed effective edges with lowercase
  `normal`, `choice`, `success`, or `failure` type. It exposes no preview, import-run, hash,
  warning-count, feature-control, override provenance, or session data.

The database default is inactive. The public entry is rendered only when this
persisted flag is true and is independent of the selected Tarkov game mode.

### Seasonal Questline editor

The editor reads the currently selected imported `WikiManual` questline even
when public visibility is inactive. It returns the effective graph plus source
versus manual edge origin, imported/effective trader values, saved positions,
and the existing trader choices used for safe mapping.

- `GET /api/admin/seasonal-questline/editor` returns the editor model.
- `PUT /api/admin/seasonal-questline/editor/edges` accepts the desired effective
  edge set with `normal`, `choice`, `success`, or `failure` relationships. Source
  differences are persisted as hide/add overrides; source rows are not updated or
  deleted.
- `POST /api/admin/seasonal-questline/editor/edges/reset` removes edge overrides.
- `PUT /api/admin/seasonal-questline/editor/layout` stores explicit quest X/Y
  positions; `POST /api/admin/seasonal-questline/editor/layout/reset` removes
  those positions.
- `PUT /api/admin/seasonal-questline/editor/trader` maps one seasonal quest to an
  existing trader; `POST /api/admin/seasonal-questline/editor/trader/reset`
  removes that mapping.

All editor routes require the existing admin session. Mutations also require
CSRF and the admin-write rate limit. Reset operations affect overrides only and
never crawl, import, delete source graph data, or toggle public visibility.
