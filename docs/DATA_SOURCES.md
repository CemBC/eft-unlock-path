# Tarkov Data Sources

## Production source

Use the static JSON API:

`https://json.tarkov.dev`

Production code must not use the legacy `api.tarkov.dev/graphql` endpoint.

Current endpoint catalog:

`https://json.tarkov.dev/endpoints`

## Required MVP datasets

For PvP MVP, use `regular`.

| Dataset | Base endpoint | Locale endpoint | Why |
|---|---|---|---|
| Tasks | `/regular/tasks` | `/regular/tasks_en` | prerequisite graph, min level, trader requirements, wiki metadata |
| Items | `/regular/items` | `/regular/items_en` | search target, display metadata, item reference resolution |
| Traders | `/regular/traders` | `/regular/traders_en` | trader reference resolution and display |
| Barters / trader offers | `/regular/barters` | verify locale behavior in Phase 0 | item reward, trader, loyalty level, task unlock, required price/items |

## Localization model

`json.tarkov.dev` static endpoints use an envelope with translation paths.
Entity display fields may initially contain localization keys.

The backend must:

1. fetch the base envelope,
2. fetch English locale data,
3. apply the translation mappings,
4. only then map display strings into our DB.

Never assume a string that looks like `<id> name` is a real user-facing name.

## Entity references

Static JSON references are generally IDs rather than nested GraphQL objects.

Our adapter resolves IDs into normalized relational entities.

Example conceptual mapping:

```text
barter.taskUnlock = "<task-id>"
barter.trader = "<trader-id>"
barter.rewardItems[*].item = "<item-id>"
task.taskRequirements[*].task = "<task-id>"
```

**Important:** exact field shapes must be verified against the real fixtures captured in Phase 0.

Do not create production DTOs from this conceptual example alone.

## Domain interpretation

The product cares about trader-offer unlocks:

```text
Item <- reward of TraderOffer
TraderOffer.taskUnlock -> Task
Task.taskRequirements -> prerequisite Tasks
```

The following is not equivalent:

```text
Task reward -> Item
```

Quest rewards may be useful metadata later but are not the primary unlock relation.

## Task requirement data

Preserve at least:

- prerequisite task ID,
- required task status(es), if present,
- player level gate (`minPlayerLevel`),
- trader requirements.

Trader requirement entries may represent:

- loyalty level,
- reputation.

Preserve the source comparator such as:

- `>=`
- `<=`
- `>`
- `<`
- `=`

Do not infer requirement type from numeric ranges.

## Upstream corrections

`json.tarkov.dev` is community-maintained.
TarkovTracker maintains an optional correction overlay:

`https://github.com/tarkovtracker-org/tarkov-data-overlay`

MVP recommendation:

- do not integrate overlay before the basic pipeline works,
- keep adapter architecture compatible with a future overlay step,
- document any observed upstream error.

## Sync frequency

Recommended MVP:

- scheduled sync every 24 hours,
- manual sync after a known EFT patch/update.

Static quest/unlock data does not require minute-level refresh.

## Phase 0 fixture requirement

Before DTO implementation, capture real samples in `fixtures/`.

At minimum include:

- task with prerequisite,
- task with trader requirement,
- quest-gated money offer,
- quest-gated item barter,
- representative item,
- representative trader.

The fixture capture task is intentionally first because upstream shape is an external contract and must not be guessed.

## References

- https://json.tarkov.dev/endpoints
- https://github.com/tarkovtracker-org/TarkovTracker/blob/main/docs/SYSTEMS.md
- https://github.com/tarkovtracker-org/TarkovTracker/blob/main/docs/API.md
- https://github.com/tarkovtracker-org/tarkov-data-overlay/blob/main/docs/INTEGRATION.md
