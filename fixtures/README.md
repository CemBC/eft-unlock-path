# API Fixtures

Do not place invented JSON here.

Phase 0 must capture real, representative `json.tarkov.dev` payloads.

Recommended files:

```text
tasks-base.json
tasks-en.json
items-base.json
items-en.json
traders-base.json
traders-en.json
barters-base.json

task-with-prerequisites.json
task-with-trader-requirement.json
quest-gated-money-offer.json
quest-gated-item-barter.json
representative-item.json
representative-trader.json
```

Large upstream envelopes may be reduced to the smallest valid object(s) needed by tests, but:

- preserve real property names,
- preserve real nesting,
- preserve real ID/reference behavior,
- record source URL and capture date in a `_meta` object or adjacent note.

Production upstream DTO work should not start until these fixtures exist.
